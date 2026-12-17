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
}
