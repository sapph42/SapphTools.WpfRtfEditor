using System.Linq;
using System.Windows.Media;

namespace SapphTools.WpfRtfEditor;

public sealed class FontList : List<string> {
    public FontList() => AddRange(Fonts.SystemFontFamilies.Select(font => font.Source).Distinct().Order(StringComparer.CurrentCultureIgnoreCase));
}
