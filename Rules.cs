namespace FCCommands;

internal static class Rules
{
    internal static bool Allowed(ulong id, Dictionary<ulong, string>? list)
        => id != 0 && list?.ContainsKey(id) == true;

    internal static bool Matches(string input, string name, string world)
    {
        var query = input.Trim().Trim('"');
        return query.Equals(name, StringComparison.OrdinalIgnoreCase)
            || query.Equals($"{name}@{world}", StringComparison.OrdinalIgnoreCase);
    }

    internal static string? SearchCommand(string input, string world, out string name)
    {
        name = input.Trim().Trim('"');
        var parts = name.Split('@');
        if (parts.Length > 2 || parts.Length == 2 &&
            !parts[1].Equals(world, StringComparison.OrdinalIgnoreCase)) return null;
        name = parts[0];
        var words = name.Split(' ');
        if (words.Length != 2 || name.Length > 21 ||
            Array.Exists(words, word => word.Length is < 2 or > 15 ||
                !System.Text.RegularExpressions.Regex.IsMatch(word, @"\A[A-Za-z'-]+\z"))) return null;
        // Player Search accepts one name filter. Use the more specific part.
        var filter = words[0].Length > words[1].Length ? "forename" : "surname";
        var term = filter == "forename" ? words[0] : words[1];
        return $"/search {filter} \"{term}\" JA EN FR DE";
    }

    private static string Normalize(string s)
    {
        var plain = System.Text.RegularExpressions.Regex.Replace(s, @"[\p{Cf}\u00AD]", "");
        return string.Join(" ", plain.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            .TrimEnd('.', '。');
    }

    internal static bool ContainsText(IEnumerable<string> texts, string expected)
    {
        var key = Normalize(expected);
        if (key.Length == 0) return false;
        foreach (var text in texts)
            if (string.Equals(Normalize(text), key, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    internal static bool IsLeaveDialog(IEnumerable<string> texts, string expectedPrompt, string expectedLabel)
        => ContainsText(texts, expectedPrompt) && ContainsText(texts, expectedLabel);

    internal static bool CanConfirm(nint original, ushort originalId, nint current, ushort currentId,
        bool isChecked, bool yesVisible, bool yesEnabled)
        => original != 0 && current == original && originalId == currentId &&
            isChecked && yesVisible && yesEnabled;
}
