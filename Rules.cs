namespace FCCommands;

internal static class Rules
{
    internal static bool CanGrantLeave(ulong id, ulong candidate, bool ctrl, bool clicked)
        => id != 0 && id == candidate && ctrl && clicked;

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

    internal const uint InfoNode = 27;
    internal const uint InfoText = 2558;

    internal static bool IsTabLabel(string label, string expected)
        => !string.IsNullOrWhiteSpace(expected) &&
            string.Equals(label.Trim(), expected.Trim(), StringComparison.OrdinalIgnoreCase);

    internal const int SearchDelayMs = 1000;

    internal static bool IsInvitePrompt(string prompt, string? name, string template, string prefix)
    {
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(template) ||
            !template.StartsWith(prefix, StringComparison.Ordinal)) return false;
        var expected = template.Insert(prefix.Length, name);
        return string.Equals(Normalize(prompt), Normalize(expected), StringComparison.OrdinalIgnoreCase);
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

    internal static string? Inviter(string first, string second)
    {
        foreach (var value in new[] { first, second })
        {
            var name = value.Trim();
            if (System.Text.RegularExpressions.Regex.IsMatch(name, @"\A[A-Za-z'-]{2,15} [A-Za-z'-]{2,15}\z"))
                return name;
        }
        return null;
    }

    internal enum JoinAction { Wait, Travel, Cancel }

    internal sealed class JoinWait(ulong owner, long started)
    {
        private ulong joined;
        private long readyAt;

        internal JoinAction Poll(ulong current, ulong company, long now)
        {
            if (current == 0 || current != owner || now - started >= 30000 ||
                (joined != 0 && joined != company)) return JoinAction.Cancel;
            if (company == 0) return JoinAction.Wait;
            if (joined == 0)
            {
                joined = company;
                readyAt = now + 1500;
            }
            return now >= readyAt ? JoinAction.Travel : JoinAction.Wait;
        }
    }

    internal static string Key(string input) =>
        System.Text.RegularExpressions.Regex.Replace(input.Trim().Trim('"'), @"[\s_-]+", "");

    internal static int MatchPlugin(string key, string display, string id)
    {
        if (key.Length == 0) return 0;
        var name = Key(display);
        var internalName = Key(id);
        const StringComparison comparison = StringComparison.OrdinalIgnoreCase;
        if (name.Equals(key, comparison) || internalName.Equals(key, comparison)) return 2;
        return name.Contains(key, comparison) || internalName.Contains(key, comparison) ? 1 : 0;
    }

    internal static string? CommandKey(string input)
    {
        var name = input.Trim();
        if (name.Length == 0 || name == "/" || System.Text.RegularExpressions.Regex.IsMatch(name, @"\s"))
            return null;
        return name.StartsWith('/') ? name : "/" + name;
    }

    internal static string Repository(bool dev, bool thirdParty, string? source)
    {
        if (dev) return "Local development plugin";
        if (!thirdParty) return "Official Dalamud repository";
        if (!Uri.TryCreate(source, UriKind.Absolute, out var url) || url.Scheme is not ("http" or "https"))
            return "Third-party repository (URL unavailable)";
        return url.GetComponents(UriComponents.SchemeAndServer | UriComponents.Path, UriFormat.UriEscaped);
    }

    internal static (DateTime Daily, DateTime Weekly) Resets(DateTime utc)
    {
        var daily = utc.Date.AddHours(15);
        var weekly = utc.Date.AddDays(((int)DayOfWeek.Tuesday - (int)utc.DayOfWeek + 7) % 7).AddHours(8);
        return (daily <= utc ? daily.AddDays(1) : daily, weekly <= utc ? weekly.AddDays(7) : weekly);
    }
}
