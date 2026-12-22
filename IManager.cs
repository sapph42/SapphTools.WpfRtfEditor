using SapphTools.WpfRtfEditor.FindReplace;

namespace SapphTools.WpfRtfEditor;

internal interface IManager {
    bool CaseSensitive { get; set; }
    IEditor ConvertEditor(object o);
    object CurrentEditor { get; set; }
    System.Collections.IEnumerable Editors { get; set; }
    string ReplacementText { get; set; }
    FindReplaceManager.SearchScope SearchIn { get; set; }
    bool SearchUp { get; set; }
    string TextToFind { get; set; }
    bool UseRegEx { get; set; }
    bool UseWildcards { get; set; }
    bool WholeWord { get; set; }
}