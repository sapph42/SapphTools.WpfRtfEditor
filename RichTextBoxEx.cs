using SapphTools.SecureIO;
using SapphTools.WpfRtfEditor.FindReplace;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Documents;
using System.Windows.Media;


namespace SapphTools.WpfRtfEditor;

public class RichTextBoxEx : RichTextBox {
    private TextRange Contents => new(Document.ContentStart, Document.ContentEnd);
    public string Rtf {
        get => Serialize(Contents);
        set {
            if (string.IsNullOrEmpty(value)) {
                Clear();
                return;
            }
            Document = ReadDocument(value, out _);
            CaretPosition = Document.ContentStart;
        }
    }
    public string Text {
        get => ((RichTextBox)this).Text;
        set => Contents.Text = value;
    }
    public RtfColor TextColor { get; set; } = RtfColor.Black;
    public RtfColor HiglightColor { get; set; } = RtfColor.White;

    public RichTextBoxEx() => DataObject.AddPastingHandler(this, OnPasting);
    public RichTextBoxEx(RtfColor textColor) : this() => TextColor = textColor;
    public RichTextBoxEx(RtfColor textColor, RtfColor highlightColor) : this(textColor) => HiglightColor = highlightColor;

    public void Clear() => Document = new();
    public void AppendRtf(string rtf) => InsertRtf(rtf, true);
    public void InsertRtf(string rtf) => InsertRtf(rtf, false);
    private void InsertRtf(string rtf, bool append) {
        FlowDocument document = ReadDocument(rtf, out string cleaned);
        if (!HasText(document)) {
            return;
        }
        if (append) {
            CaretPosition = Document.ContentEnd;
        }
        Encoding encoding = GetEncoding();
        int length = encoding.GetByteCount(cleaned);
        byte[] encoded = [];
        using SecureBuffer buffer = new(length);
        try {
            encoded = encoding.GetBytes(cleaned);
            buffer.WriteSpan(0, encoded);
        } finally {
            CryptographicOperations.ZeroMemory(encoded);
        }
        using UnmanagedMemoryStream stream = new(buffer, 0, checked((long)buffer.ByteLength));
        Selection.Load(stream, DataFormats.Rtf);
        CaretPosition = Selection.End;
    }

    private static Encoding GetEncoding() => Encoding.GetEncoding(Encoding.UTF8.CodePage,
        EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
    private static byte[] Encode(string rtf) => Encoding.GetEncoding(Encoding.UTF8.CodePage,
        EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback).GetBytes(rtf);

    private static string Serialize(TextRange content) {
        using MemoryStream stream = new();
        try {
            content.Save(stream, DataFormats.Rtf);
            return Encoding.UTF8.GetString(stream.GetBuffer(), 0, (int)stream.Length);
        } finally {
            CryptographicOperations.ZeroMemory(stream.GetBuffer());
        }
    }

    private static bool HasText(FlowDocument document) =>
        new TextRange(document.ContentStart, document.ContentEnd).Text is not ("" or "\r\n");

    private static FlowDocument ReadDocument(string rtf, out string cleaned) {
        cleaned = RtfContent.WithoutMedia(rtf);
        FlowDocument document = new();
        using MemoryStream stream = new(Encode(cleaned));
        new TextRange(document.ContentStart, document.ContentEnd).Load(stream, DataFormats.Rtf);

        // Collect first, then unwrap from the inside out so nested tables and
        // links are resolved before reading the text of their containing cell.
        Stack<TextElement> elements = new();
        for (TextPointer? position = document.ContentStart; position is not null;
             position = position.GetNextContextPosition(LogicalDirection.Forward)) {
            if (position.GetPointerContext(LogicalDirection.Forward) == TextPointerContext.ElementStart &&
                position.GetAdjacentElement(LogicalDirection.Forward) is TextElement element &&
                element is Table or Hyperlink or InlineUIContainer or BlockUIContainer or AnchoredBlock) {
                elements.Push(element);
            }
        }
        if (elements.Count > 0) {
            foreach (TextElement element in elements) {
                Flatten(element);
            }
            cleaned = Serialize(new TextRange(document.ContentStart, document.ContentEnd));
        }
        return document;
    }

    private static string VisibleText(TextElement element) =>
        new TextRange(element.ContentStart, element.ContentEnd).Text.TrimEnd('\r', '\n');

    private static void Flatten(TextElement element) {
        switch (element) {
            case Table table:
                BlockCollection blocks = table.SiblingBlocks;
                foreach (TableRowGroup group in table.RowGroups) {
                    foreach (TableRow row in group.Rows) {
                        string text = string.Join("\t", row.Cells.Select(cell => VisibleText(cell)));
                        blocks.InsertBefore(table, new Paragraph(new Run(text)));
                    }
                }
                blocks.Remove(table);
                break;
            case Hyperlink link:
                InlineCollection siblings = link.SiblingInlines;
                while (link.Inlines.FirstInline is Inline child) {
                    link.Inlines.Remove(child);
                    siblings.InsertBefore(link, child);
                }
                siblings.Remove(link);
                break;
            case AnchoredBlock anchor:
                anchor.SiblingInlines.InsertBefore(anchor, new Run(VisibleText(anchor)));
                anchor.SiblingInlines.Remove(anchor);
                break;
            case InlineUIContainer inline:
                inline.SiblingInlines.Remove(inline);
                break;
            case BlockUIContainer block:
                block.SiblingBlocks.Remove(block);
                break;
        }
    }

    private static void OnPasting(object sender, DataObjectPastingEventArgs e) {
        // WPF normally prefers XamlPackage, which can carry embedded controls.
        IDataObject source = e.SourceDataObject;
        if (source.GetDataPresent(DataFormats.Rtf, false) && source.GetData(DataFormats.Rtf, false) is string rtf) {
            try {
                FlowDocument document = ReadDocument(rtf, out string cleaned);
                if (HasText(document)) {
                    e.DataObject = new DataObject(DataFormats.Rtf, cleaned);
                    e.FormatToApply = DataFormats.Rtf;
                    return;
                }
            } catch (Exception ex) when (ex is NotSupportedException or ArgumentException or IOException or FormatException) {
                // Keep readable text when the rich representation is unsupported.
            }
        }
        if (source.GetData(DataFormats.UnicodeText) is string { Length: > 0 } text) {
            e.DataObject = new DataObject(DataFormats.UnicodeText, text);
            e.FormatToApply = DataFormats.UnicodeText;
        } else {
            e.CancelCommand();
        }
    }

    public void AppendTextAsRtf(string text) => AppendTextAsRtf(text, FontFamily, TextColor, HiglightColor);
    public void AppendTextAsRtf(string text, FontFamily family) => AppendTextAsRtf(text, family, TextColor);
    public void AppendTextAsRtf(string text, FontFamily family, RtfColor foreground) => AppendTextAsRtf(text, family, foreground, HiglightColor);
    public void AppendTextAsRtf(string text, FontFamily family, RtfColor foreground, RtfColor background) {
        CaretPosition = Document.ContentEnd;
        InsertTextAsRtf(text, family, foreground, background);
    }
    public void InsertTextAsRtf(string text) => InsertTextAsRtf(text, FontFamily, TextColor, HiglightColor);
    public void InsertTextAsRtf(string text, FontFamily family) => InsertTextAsRtf(text, family, TextColor);
    public void InsertTextAsRtf(string text, FontFamily family, RtfColor foreground) => InsertTextAsRtf(text, family, foreground, HiglightColor);
    public void InsertTextAsRtf(string text, FontFamily family, RtfColor foreground, RtfColor background) {
        using IDisposable change = DeclareChangeBlock();
        TextRange range = new(Selection.Start, Selection.End) { Text = text };
        range.ApplyPropertyValue(TextElement.FontFamilyProperty, family);
        range.ApplyPropertyValue(TextElement.ForegroundProperty, BrushFor(foreground));
        range.ApplyPropertyValue(TextElement.BackgroundProperty, BrushFor(background));
        CaretPosition = range.End;
    }
    private static SolidColorBrush BrushFor(RtfColor color) => new((Color)ColorConverter.ConvertFromString(color.ToString()));
}
