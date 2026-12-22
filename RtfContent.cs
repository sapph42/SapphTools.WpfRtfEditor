using System.Text;

namespace SapphTools.WpfRtfEditor;

internal static class RtfContent {
    // Remove pictures and objects before WPF attempts to decode their payloads.
    // RTF strings map bytes one-to-one, so \bin counts are also string offsets.
    internal static string WithoutMedia(string rtf) {
        StringBuilder? output = null;
        int start = 0;
        int depth = 0;
        int skipDepth = 0;
        for (int index = 0; index < rtf.Length;) {
            char current = rtf[index++];
            if (current == '{') {
                depth++;
                if (skipDepth == 0 && IsMediaGroup(rtf.AsSpan(index))) {
                    output ??= new();
                    output.Append(rtf, start, index - start - 1);
                    skipDepth = depth;
                }
            } else if (current == '}') {
                if (skipDepth != 0 && depth == skipDepth) {
                    start = index;
                    skipDepth = 0;
                }
                depth--;
            } else if (current == '\\' && index < rtf.Length) {
                if (!char.IsAsciiLetter(rtf[index])) {
                    index++;
                    continue;
                }
                int word = index;
                while (index < rtf.Length && char.IsAsciiLetter(rtf[index])) {
                    index++;
                }
                if (rtf.AsSpan(word, index - word) is "bin") {
                    int number = index;
                    while (index < rtf.Length && char.IsAsciiDigit(rtf[index])) {
                        index++;
                    }
                    if (int.TryParse(rtf.AsSpan(number, index - number), out int count)) {
                        if (index < rtf.Length && rtf[index] == ' ') {
                            index++;
                        }
                        index += Math.Min(count, rtf.Length - index);
                    }
                }
            }
        }
        // Avoid truncating the entry on an unbalanced group.
        return output is null || skipDepth != 0 ? rtf : output.Append(rtf, start, rtf.Length - start).ToString();
    }

    private static bool IsMediaGroup(ReadOnlySpan<char> group) {
        group = group.TrimStart();
        if (group.StartsWith(@"\*")) {
            group = group[2..].TrimStart();
        }
        if (group.IsEmpty || group[0] != '\\') {
            return false;
        }
        int end = 1;
        while (end < group.Length && char.IsAsciiLetter(group[end])) {
            end++;
        }
        return group[1..end] is "pict" or "object" or "objdata" or "shppict" or "nonshppict";
    }
}
