using System.Text;

namespace FCCommands;

internal static class CommandInput
{
    // Do not decode arguments. Item links and other SeString payloads can contain
    // arbitrary bytes, and width folding belongs only on the command token.
    internal static byte[]? Correct(ReadOnlySpan<byte> line, bool trim, IEnumerable<string> game, IEnumerable<string> plugins)
    {
        int start = 0;
        if (trim)
        {
            int length;
            while ((length = Space(line[start..])) > 0) start += length;
        }
        var text = line[start..];
        if (!text.StartsWith("/"u8) && !text.StartsWith("／"u8)) return null;
        int end = 0;
        while (end < text.Length && Space(text[end..]) == 0)
        {
            if (text[end] < 0x20) return null;
            end++;
        }
        var token = Encoding.UTF8.GetString(text[..end]).ToCharArray();
        for (int i = 0; i < token.Length; i++)
            if (token[i] is >= '\uFF01' and <= '\uFF5E') token[i] = (char)(token[i] - 0xFEE0);
        if (token.Length < 2 || token[1] == '/') return null;
        string key = new(token);
        string? match = null;
        bool ambiguous = false;
        foreach (var name in game.Concat(plugins))
        {
            if (name == key) { match = name; ambiguous = false; break; }
            if (!string.Equals(key,name,StringComparison.OrdinalIgnoreCase)) continue;
            if (match != null && match != name) ambiguous = true;
            match = name;
        }
        if (match == null || ambiguous) return null;
        int separator = Space(text[end..]);
        byte[] prefix = Encoding.UTF8.GetBytes(match);
        if (start == 0 && separator != 3 && text[..end].SequenceEqual(prefix)) return null;
        var args = text[(end+separator)..];
        var result = new byte[prefix.Length + (separator > 0 ? 1 : 0) + args.Length];
        prefix.CopyTo(result,0);
        if (separator > 0) result[prefix.Length] = (byte)' ';
        args.CopyTo(result.AsSpan(result.Length-args.Length));
        return result;
    }

    private static int Space(ReadOnlySpan<byte> text) =>
        text.StartsWith(" "u8) ? 1 : text.StartsWith("\u3000"u8) ? 3 : 0;
}
