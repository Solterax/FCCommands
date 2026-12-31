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

    internal static int BagIndex(ushort page,ushort slot) =>
        page < 4 && slot < 35 ? page * 35 + slot : -1;

    internal static bool SortReady(bool observed,long now,long settleAt,int function,int percent) =>
        observed && now >= settleAt && function < 0 && percent == 100;

    internal static bool RecentDialogue(bool sameActorsAndZone,long ageMs) =>
        sameActorsAndZone && ageMs is >= 0 and <= 4000;

    internal static bool Gesture(string key) => key is
        "event/event_add_talk" or "event/event_add_yes" or "event/event_add_no" or "event/event_add_question" or
        "event/event_talk1" or "event/event_talk2" or "event/event_talk3" or "event/event_talk4" or
        "event/event_talk5" or "event/event_talk6" or "event/event_talk_angry" or "event/event_talk_forefinger" or
        "event/event_talk_forefinger2" or "event/event_talk_demihuman" or "event/event_talk_big" or
        "event/event_talk_big2" or "event/event_talk_entreat" or "event/event_talk_finger" or
        "event/event_talk_onehand" or "event/event_talk_bothhand" or "event/event_talk_joke" or
        "event/event_talk_no" or "event/event_talk_yes" or "event/event_talk01_mid" or
        "event/event_think" or "event/event_think_pc" or "event/event_think_r_pc" or
        "event/event_spirit" or "event/event_spirit_big" or "event/event_spirit2" or "event/event_spirit3" or
        "event/event_bow" or "event/event_surprised" or "event/event_pointing_confirmation";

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
