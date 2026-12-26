using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using System.Numerics;

namespace FCCommands;

public sealed partial class Config
{
    public Dictionary<string,int> Colours { get; set; } = new();
    public Dictionary<string,Dictionary<string,int>> CustomThemes { get; set; } = new();
    public string? ActiveThemeName { get; set; }
    private Theme? saved;
    internal Theme SavedPalette => saved ??= new(Colours);
    internal Theme? PreviewPalette;
    internal void StoreTheme(Theme theme, string? name, Dictionary<string,Dictionary<string,int>> library)
    {
        Colours = theme.Export();
        ActiveThemeName = name;
        CustomThemes = new(library, StringComparer.OrdinalIgnoreCase);
        saved = new(Colours);
        PreviewPalette = null;
    }
}

public sealed unsafe partial class Plugin
{
    private readonly ActivityHistory activity;
    private readonly AppearanceEditor appearance;
    private Theme Palette => config.PreviewPalette ?? config.SavedPalette;
    private bool focusSettings;
    private int requestedTab = -1;
    private bool? settingsCollapse, guideCollapse;
    private long copied;
    private static float Unit => ImGui.GetFontSize();

    private static void Tooltip(string text)
    {
        if (ImGui.IsItemHovered()) ImGui.SetTooltip(text);
    }

    private static void TitleCollapse(ref bool? next)
    {
        var offset = ImGui.GetMousePos() - ImGui.GetWindowPos();
        if (ImGui.IsMouseClicked(ImGuiMouseButton.Right) && ImGui.IsWindowHovered() &&
            offset.X >= 0 && offset.X < ImGui.GetWindowWidth() && offset.Y >= 0 && offset.Y < ImGui.GetFrameHeight())
            next = !ImGui.IsWindowCollapsed();
    }

    private void Tool(FontAwesomeIcon icon, string label, int target)
    {
        bool hit;
        using (ImRaii.PushFont(UiBuilder.IconFont))
            hit = CommandStyle.Button(Palette, icon.ToIconString());
        Tooltip(label);
        if (hit) { Open(); requestedTab = target; }
    }

    private void Draw()
    {
        if (!open && !guideOpen) return;
        using var style = new CommandStyle(Palette);
        DrawGuide();
        if (!open) return;
        if (objects.LocalPlayer == null || player.ContentId != leaveCandidate) leaveCandidate = 0;
        if (focusSettings)
        {
            ImGui.SetNextWindowFocus();
            settingsCollapse = false;
            focusSettings = false;
        }
        if (settingsCollapse is { } collapsed) ImGui.SetNextWindowCollapsed(collapsed);
        settingsCollapse = null;
        var available = ImGui.GetMainViewport().WorkSize;
        ImGui.SetNextWindowSize(Vector2.Min(new Vector2(53,34)*Unit,available*.95f), ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowSizeConstraints(Vector2.Min(new Vector2(28,16)*Unit,available),available);
        var visible = ImGui.Begin("Extra Commands###FCCommands", ref open);
        try
        {
            TitleCollapse(ref settingsCollapse);
            if (!visible || !ImGui.BeginTabBar("##extraTabs")) return;
            try
            {
                Tab("Commands",0,DrawCommands);
                Tab("Activity",1,DrawActivity);
                Tab("Appearance",2,appearance.Draw);
                requestedTab = -1;
            }
            finally { ImGui.EndTabBar(); }
        }
        finally
        {
            ImGui.End();
            if (!open) { leaveCandidate = 0; appearance.Cancel(); }
        }
    }

    private void Tab(string name, int index, Action body)
    {
        if (!ImGui.BeginTabItem(name, requestedTab == index ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None)) return;
        try { body(); }
        finally { ImGui.EndTabItem(); }
    }

    private void Heading(string label)
    {
        ImGui.Spacing();
        ImGui.TextColored(Palette[Tone.Heading],label);
        ImGui.Separator();
    }

    private void Pair(string label, string value)
    {
        ImGui.TextColored(Palette[Tone.Reward], label);
        if (ImGui.GetContentRegionAvail().X > Unit * 30) ImGui.SameLine(Unit * 14);
        Wrapped(value);
    }

    private void DrawCommands()
    {
        Heading("Item uses");
        Pair("/itemuses Item", "Recipes, workshops and exchanges. Click Map to flag a trader.");
        Pair("/resetin", "Daily and weekly countdowns");
        Heading("Free Company");
        ImGui.TextColored(Palette[Tone.Remaining], "/fcleave confirms Yes automatically.");
        DrawPermissions();
        if (ImGui.CollapsingHeader("Invites and travel"))
        {
            Pair("/fcinvite First Last", "Invite a player on your home world");
            Pair("/fcaccept", "Join and run /li fc");
        }
        if (ImGui.CollapsingHeader("Plugin lookup and updates"))
        {
            Pair("/xlwhich /command","Identify the registering plugin");
            Pair("/xlcommands Name","List registered commands");
            Pair("/xlrepo Name","Show installation source");
            Pair("/xlfind Name","Open settings");
            Pair("/xlpluginversion Name","Show the installed version");
            Pair("/xlcheck","Preview updates");
            Pair("/xlupdate","Install eligible updates");
            ImGui.TextDisabled("Update Extra Commands separately through /xlplugins.");
        }
    }

    private void DrawActivity()
    {
        if (activity.Error != null) Wrapped("Local statistics error: " + activity.Error);
        if (!ImGui.BeginTabBar("##period")) return;
        try
        {
            foreach (var period in new[]{"Session","All time"})
            {
                if (!ImGui.BeginTabItem(period)) continue;
                try { DrawPeriod(period); }
                finally { ImGui.EndTabItem(); }
            }
        }
        finally { ImGui.EndTabBar(); }
    }

    private void DrawPeriod(string period)
    {
        var all = period == "All time";
        var totals = activity.Snapshot(all);
        if (CommandStyle.Button(Palette,"Copy report"))
        {
            ImGui.SetClipboardText(totals.Report(period));
            copied = Environment.TickCount64 + 2000;
        }
        if (!all)
        {
            ImGui.SameLine();
            using (ImRaii.Disabled(!ImGui.GetIO().KeyCtrl))
                if (CommandStyle.Button(Palette,"Reset session (Ctrl+click)")) { activity.ResetSession(); return; }
        }
        if (copied > Environment.TickCount64) ImGui.TextColored(Palette[Tone.Met],"Report copied");
        if (all) ImGui.TextDisabled("All characters on this installation, including this session.");
        var maps = totals.Tasks.GetValueOrDefault("Trader map");
        Heading("Trader maps");
        Pair("Opened", maps.Runs == 0 ? "No requests yet" : $"{maps.Confirmed:N0} / {maps.Runs:N0} ({(double)maps.Confirmed/maps.Runs:P0})");
        if (maps.Runs > 0) CommandStyle.Progress(Palette,(float)maps.Confirmed/maps.Runs,new(-1, Unit*.55f));
        ImGui.TextDisabled(totals.Trend());
        Heading("Work performed");
        var sum = totals.Sum;
        Pair("Active time",$"{sum.Milliseconds:N2} ms");
        Pair("Allocated",$"{sum.Bytes/1048576d:N2} MiB");
        Tooltip("Managed allocations on the executing thread during tracked tasks. Excludes idle frames.");
        foreach (var (task,c) in totals.Tasks.OrderBy(t=>t.Key))
            Pair(task,$"{c.Confirmed:N0}/{c.Runs:N0} successful · {c.Milliseconds:N2} ms · {c.Milliseconds/c.Runs:N3} ms avg");
        if (ImGui.CollapsingHeader("Items · views and maps opened"))
            foreach (var (name,c) in totals.Items.OrderByDescending(x=>x.Value.Runs))
                Wrapped($"{name} · {c.Runs:N0} views · {c.Confirmed:N0} maps");
    }
}
