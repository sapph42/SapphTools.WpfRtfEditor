using SapphTools.WpfRtfEditor.FindReplace;
using System.Linq;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace SapphTools.WpfRtfEditor;

public partial class RtfBox : UserControl {
    private readonly FindReplaceManager _manager = new() { ShowSearchIn = false };
    private readonly WpfTextBoxAdapter _editor;
    private int _findPos;
    private bool _refreshPending;

    public int CurrentColumn {
        get;
        set {
            field = value;
            UpdateLocation();
        }
    }
    public int CurrentLine {
        get;
        set {
            field = value;
            UpdateLocation();
        }
    }
    public bool IsDataChanged { get; private set; }
    public bool IsNullOrWhiteSpace => string.IsNullOrWhiteSpace(Text);
    public bool IsUndoEnabled {
        get => RichTextControl.IsUndoEnabled;
        set => RichTextControl.IsUndoEnabled = value;
    }
    public string RichText {
        get => RichTextControl.Rtf;
        set {
            RichTextControl.Rtf = value;
            _findPos = 0;
            IsDataChanged = false;
            RefreshSelection();
        }
    }
    public string Text {
        get => RichTextControl.Text;
        set => RichTextControl.Text = value;
    }
    public event TextChangedEventHandler TextChanged {
        add => AddHandler(TextChangedEvent, value);
        remove => RemoveHandler(TextChangedEvent, value);
    }

    public static readonly RoutedUICommand SearchCommand = new("Search", nameof(SearchCommand), typeof(RtfBox));

    public static readonly RoutedEvent TextChangedEvent = TextBoxBase.TextChangedEvent.AddOwner(typeof(RtfBox));

    public RtfBox() {
        InitializeComponent();
        _editor = new(RichTextControl);
        _manager.CurrentEditor = _editor;
        CommandBindings.Add(new CommandBinding(SearchCommand, (_, _) => Search.Focus()));
        CommandBindings.Add(_manager.ReplaceBinding);
        CreateContextMenu();
        Unloaded += (_, _) => _manager.CloseWindow();
        IsDataChanged = false;
    }

    public void Clear() => RichText = string.Empty;
    public string GetRtf() => RichText;
    public void Reset() {
        Search.Clear();
        IsUndoEnabled = false;
        Clear();
        Search.IsUndoEnabled = false;
        Search.IsUndoEnabled = true;
        _manager.ReplacementText = string.Empty;
        _manager.TextToFind = string.Empty;
    }

    private void RtfBox_Loaded(object sender, RoutedEventArgs e) {
        _manager.OwnerWindow = Window.GetWindow(this);
        RefreshSelection();
    }
    private void RtfBox_KeyDown(object sender, KeyEventArgs e) {
        if (e.Key == Key.F3) {
            FindNext();
        } else if (e.Key == Key.Escape) {
            RichTextControl.Focus();
        } else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.F) {
            Search.Focus();
        } else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.H) {
            _manager.ShowAsReplace();
        } else if (RichTextControl.IsKeyboardFocusWithin && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && e.Key == Key.V) {
            if (Clipboard.ContainsText()) {
                RichTextControl.Selection.Text = Clipboard.GetText();
                RichTextControl.CaretPosition = RichTextControl.Selection.End;
            }
        } else {
            return;
        }
        e.Handled = true;
    }

    private void FontHeight_DropDownClosed(object sender, EventArgs e) {
        if (double.TryParse(FontHeight.SelectedItem as string, out double size)) {
            Apply(TextElement.FontSizeProperty, size * 96 / 72);
        }
    }
    private void FontType_DropDownClosed(object sender, EventArgs e) {
        if (FontType.SelectedItem is string family) {
            Apply(TextElement.FontFamilyProperty, new FontFamily(family));
        }
    }
    private void ForeColor_Selected(object sender, RoutedEventArgs e) => Apply(TextElement.ForegroundProperty, ForeColorPicker.CurrentColor);
    private void BackColor_Selected(object sender, RoutedEventArgs e) => Apply(TextElement.BackgroundProperty, BackColorPicker.CurrentColor);
    private void RichTextControl_TextChanged(object sender, TextChangedEventArgs e) {
        IsDataChanged = true;
        _findPos = 0;
        QueueRefresh();
    }
    private void RichTextControl_SelectionChanged(object sender, RoutedEventArgs e) => QueueRefresh();
    private void ToolStripButtonBold_Click(object sender, RoutedEventArgs e) => Execute(EditingCommands.ToggleBold);
    private void ToolStripButtonItalic_Click(object sender, RoutedEventArgs e) => Execute(EditingCommands.ToggleItalic);
    private void ToolStripButtonUnderline_Click(object sender, RoutedEventArgs e) => Execute(EditingCommands.ToggleUnderline);
    private void ToolStripButtonStrikethrough_Click(object sender, RoutedEventArgs e) => ToggleStrike();
    private void ToolStripButtonAlignLeft_Click(object sender, RoutedEventArgs e) => Execute(EditingCommands.AlignLeft);
    private void ToolStripButtonAlignCenter_Click(object sender, RoutedEventArgs e) => Execute(EditingCommands.AlignCenter);
    private void ToolStripButtonAlignRight_Click(object sender, RoutedEventArgs e) => Execute(EditingCommands.AlignRight);
    private void ToolStripButtonBulletList_Click(object sender, RoutedEventArgs e) => Execute(EditingCommands.ToggleBullets);
    private void ToolStripButtonIndent_Click(object sender, RoutedEventArgs e) => Execute(EditingCommands.IncreaseIndentation);
    private void ToolStripButtonIndentDelete_Click(object sender, RoutedEventArgs e) => Execute(EditingCommands.DecreaseIndentation);
    private void ToolStripButtonReplace_Click(object sender, RoutedEventArgs e) => _manager.ShowAsReplace();
    private void ToolStripButtonSearch_Click(object sender, RoutedEventArgs e) => FindNext();
    private void Search_TextChanged(object sender, TextChangedEventArgs e) {
        _findPos = 0;
        e.Handled = true;
    }
    private void Search_KeyDown(object sender, KeyEventArgs e) {
        if (e.Key == Key.Enter) {
            FindNext();
            e.Handled = true;
        }
    }

    private void Apply(DependencyProperty property, object value) {
        RichTextControl.Focus();
        RichTextControl.Selection.ApplyPropertyValue(property, value);
        RefreshSelection();
    }
    private void CreateContextMenu() {
        ContextMenu menu = new();
        void Add(string label, Action action, Func<bool?>? isChecked = null) {
            MenuItem item = new() { Header = label };
            item.Click += (_, _) => action();
            if (isChecked is not null) {
                menu.Opened += (_, _) => item.IsChecked = isChecked() == true;
            }
            menu.Items.Add(item);
        }
        menu.Items.Add(new MenuItem { Command = ApplicationCommands.Copy, CommandTarget = RichTextControl });
        menu.Items.Add(new MenuItem { Command = ApplicationCommands.Paste, CommandTarget = RichTextControl });
        menu.Items.Add(new Separator());
        Add("Bold", () => Execute(EditingCommands.ToggleBold), () => ToolStripButtonBold.IsChecked);
        Add("Italic", () => Execute(EditingCommands.ToggleItalic), () => ToolStripButtonItalic.IsChecked);
        Add("Underline", () => Execute(EditingCommands.ToggleUnderline), () => ToolStripButtonUnderline.IsChecked);
        Add("Strikethrough", ToggleStrike, () => ToolStripButtonStrikethrough.IsChecked);
        menu.Items.Add(new Separator());
        Add("Text color", () => Apply(TextElement.ForegroundProperty, ForeColorPicker.CurrentColor));
        Add("Background color", () => Apply(TextElement.BackgroundProperty, BackColorPicker.CurrentColor));
        RichTextControl.ContextMenu = menu;
    }
    private void Execute(RoutedCommand command) {
        RichTextControl.Focus();
        if (command.CanExecute(null, RichTextControl)) {
            command.Execute(null, RichTextControl);
        }
        RefreshSelection();
    }
    private void FindNext() {
        string query = Search.Text;
        if (query.Length == 0) {
            return;
        }
        string text = Text;
        int index = text.IndexOf(query, Math.Min(text.Length, _findPos), StringComparison.Ordinal);
        if (index < 0 && _findPos > 0) {
            index = text.IndexOf(query, StringComparison.Ordinal);
        }
        if (index >= 0) {
            RichTextControl.Focus();
            _editor.Select(index, query.Length);
            _findPos = index + query.Length;
        }
    }
    private bool? HasDecoration(TextDecorationLocation location) {
        object value = RichTextControl.Selection.GetPropertyValue(Inline.TextDecorationsProperty);
        return value == DependencyProperty.UnsetValue ? null :
            value is TextDecorationCollection decorations && decorations.Any(item => item.Location == location);
    }
    private bool? Matches(DependencyProperty property, object expected) {
        object value = RichTextControl.Selection.GetPropertyValue(property);
        return value == DependencyProperty.UnsetValue ? null : Equals(value, expected);
    }
    private void QueueRefresh() {
        if (_refreshPending) {
            return;
        }
        _refreshPending = true;
        Dispatcher.InvokeAsync(() => {
            _refreshPending = false;
            RefreshSelection();
        });
    }
    private void RefreshSelection() {
        TextSelection selection = RichTextControl.Selection;
        FontType.SelectedItem = (selection.GetPropertyValue(TextElement.FontFamilyProperty) as FontFamily)?.Source;
        FontHeight.SelectedItem = selection.GetPropertyValue(TextElement.FontSizeProperty) is double size
            ? (size * 72 / 96).ToString("0.##") : null;
        ToolStripButtonBold.IsChecked = Matches(TextElement.FontWeightProperty, FontWeights.Bold);
        ToolStripButtonItalic.IsChecked = Matches(TextElement.FontStyleProperty, FontStyles.Italic);
        ToolStripButtonUnderline.IsChecked = HasDecoration(TextDecorationLocation.Underline);
        ToolStripButtonStrikethrough.IsChecked = HasDecoration(TextDecorationLocation.Strikethrough);
        ToolStripButtonAlignLeft.IsChecked = Matches(Block.TextAlignmentProperty, TextAlignment.Left);
        ToolStripButtonAlignCenter.IsChecked = Matches(Block.TextAlignmentProperty, TextAlignment.Center);
        ToolStripButtonAlignRight.IsChecked = Matches(Block.TextAlignmentProperty, TextAlignment.Right);
        ToolStripButtonBulletList.IsChecked = selection.Start.Paragraph?.Parent is ListItem { Parent: List list }
            && list.MarkerStyle is TextMarkerStyle.Disc or TextMarkerStyle.Circle or TextMarkerStyle.Square;

        string prefix = new TextRange(RichTextControl.Document.ContentStart, RichTextControl.CaretPosition).Text;
        CurrentLine = 1 + prefix.Count(character => character == '\n');
        CurrentColumn = prefix.Length - prefix.LastIndexOf('\n');
    }
    private void ToggleStrike() {
        TextDecorationCollection decorations =
            (RichTextControl.Selection.GetPropertyValue(Inline.TextDecorationsProperty) as TextDecorationCollection)?.Clone() ?? [];
        if (HasDecoration(TextDecorationLocation.Strikethrough) == true) {
            decorations = [.. decorations.Where(item => item.Location != TextDecorationLocation.Strikethrough)];
        } else {
            decorations.Add(TextDecorations.Strikethrough[0]);
        }
        Apply(Inline.TextDecorationsProperty, decorations);
    }
    private void UpdateLocation() => LabelRowCol.Text = $"Row:{CurrentLine}, Col:{CurrentColumn}";
}
