namespace FCCommands;

internal static class ExtraRules
{
    internal readonly record struct FriendRow(ulong Id, ushort World, int Group);
    internal static bool FriendRowsChanged(ReadOnlySpan<FriendRow> previous, ReadOnlySpan<FriendRow> current) =>
        !previous.SequenceEqual(current);

    internal static bool CoversSearch(float x,float y,float width,float height,
        float menuX,float menuY,float menuWidth,float menuHeight) =>
        menuWidth <= 0 || menuHeight <= 0 ||
        (x < menuX+menuWidth && x+width > menuX && y < menuY+menuHeight && y+height > menuY);

    internal static bool MatchesFriend(string[] terms,string name,string world) =>
        terms.All(t => name.Contains(t,StringComparison.OrdinalIgnoreCase) || world.Contains(t,StringComparison.OrdinalIgnoreCase));

    internal static bool GilPurchase(string prompt, int quantity, int price, string name)
    {
        if (quantity is < 1 or > 999 || price <= 0 || string.IsNullOrWhiteSpace(name)) return false;
        long total = (long)quantity * price;
        if (total > 999_999_999) return false;
        var expected = FormattableString.Invariant($"Purchase {quantity} {name} for {total:N0} gil?");
        return string.Join(" ",prompt.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries)) == expected;
    }

    internal static bool ShopOwner(ushort parent, ushort host, ushort shop, bool activeGilShop) =>
        activeGilShop || parent == 0 || parent == shop || host == shop;

    internal static bool TemporaryWarning(string prompt, string current, string alternate, string gil = "")
    {
        static string Normalize(string s) => string.Join(" ",s.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries));
        var text = Normalize(prompt);
        return text.Length != 0 && (text == Normalize(current) || text == Normalize(alternate) || text == Normalize(gil));
    }

    internal static bool DifficultyOffered(string[] options, string[] expected) =>
        options.Length == 3 && expected.Length == 3 && expected.All(s => !string.IsNullOrWhiteSpace(s)) &&
        options.Select(s => s.Trim()).SequenceEqual(expected.Select(s => s.Trim()));

    internal static bool PlayerDialogue(bool enabled,bool local,bool npcScene,bool combat,bool allowedWait) =>
        enabled && local && npcScene && !combat && allowedWait;

    internal const int TraceLimit = 96;
    internal static bool RepeatTrace(long now,long last) => now-last >= 1500;
    internal static bool PlaybackChanged(bool initial,ushort previous,ushort current,
        ReadOnlySpan<ushort> before,ReadOnlySpan<ushort> after) =>
        initial || previous != current || !before.SequenceEqual(after);

    internal static string? SkipBlock(bool eligible,bool interaction,bool cinematic,bool loading,bool activeScene) =>
        !eligible ? "actor or option excluded" : loading ? "loading" : cinematic ? "cinematic flag" :
        activeScene ? "scheduled cutscene" : !interaction ? "no occupied interaction flag" : null;
}
