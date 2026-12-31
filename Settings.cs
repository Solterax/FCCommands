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
    private string? requestedCategory;
    private int settingsPage = -1;
    private static readonly string[] Pages = ["Performance", "Appearance", "Advanced"];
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

    private bool Tool(FontAwesomeIcon icon, string label, bool performance = false)
    {
        bool hit;
        using (ImRaii.PushFont(UiBuilder.IconFont))
            hit = CommandStyle.Button(Palette, icon.ToIconString());
        Tooltip(label);
        if (hit)
        {
            Open();
            requestedCategory = "Settings";
            if (performance) settingsPage = 0;
        }
        return hit;
    }

    private void Draw()
    {
        CopyPendingName();
        DrawObjectives();
        if (!open) positioning = false;
        DrawBanners();
        if (positioning) return;
        if (config.RetainerTransfer) DrawTransfer();
        if (!open && !guideOpen && !config.FriendSearch) return;
        using var style = new CommandStyle(Palette);
        DrawFriendSearch();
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
        var visible = ImGui.Begin("Utility Belt###FCCommands", ref open);
        try
        {
            TitleCollapse(ref settingsCollapse);
            if (visible) DrawTweaks();
        }
        finally
        {
            ImGui.End();
            if (!open) { leaveCandidate = 0; appearance.Cancel(); }
        }
    }

    private void DrawSettings()
    {
        if (!ImGui.BeginTabBar("##settingsSections",ImGuiTabBarFlags.FittingPolicyScroll)) return;
        try
        {
            for (int i = 0; i < Pages.Length; i++)
            {
                var select = settingsPage == i;
                if (!ImGui.BeginTabItem(Pages[i], select ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None)) continue;
                try
                {
                    if (select) settingsPage = -1;
                    if (i == 0) DrawPerformance();
                    else if (i == 1) appearance.Draw();
                    else
                    {
                        Heading("Scene tweaks");
                        Option("Show tweaks that require extra caution", config.ShowCaution, enabled =>
                        {
                            config.ShowCaution = enabled;
                            if (!enabled) config.SkipPlayerAnimations = config.SkipFade = config.SkipTurn = false;
                            SyncSceneHooks();
                        });
                        Tooltip("Reveal NPC fade, turn and player dialogue tweaks in Game. Turning this off disables them.");
                        ImGui.TextColored(Palette[Tone.Remaining], "These tweaks can interrupt dialogue.");
                        Wrapped("Enable them individually in Game. Hiding them here also switches them off.");
                    }
                }
                finally { ImGui.EndTabItem(); }
            }
        }
        finally { ImGui.EndTabBar(); }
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

    private void DrawPerformance()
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
        Heading("NPC purchases");
        Pair("Items bought",totals.Purchased.Values.Sum().ToString("N0"));
        foreach (var (key,value) in totals.Spent) Pair("Spent",$"{value:N0} {key}");
        if (ImGui.CollapsingHeader("Confirmed purchases by item"))
            foreach (var (key,value) in totals.Purchased.OrderByDescending(x=>x.Value)) Wrapped($"{key} · {value:N0}");
        if (totals.Transfers.Count > 0 && ImGui.CollapsingHeader("Retainer transfers by item"))
            foreach (var (name,count) in totals.Transfers.OrderByDescending(x=>x.Value))
                Wrapped($"{name} · {count:N0}");
        Heading("Work performed");
        var sum = totals.Sum;
        Pair("Active time",$"{sum.Milliseconds:N2} ms");
        Pair("Allocated",$"{sum.Bytes/1048576d:N2} MiB");
        Tooltip("Managed allocations on the executing thread during tracked tasks. Excludes idle frames.");
        foreach (var (task,c) in totals.Tasks.OrderBy(t=>t.Key))
            Pair(task,$"{c.Confirmed:N0}/{c.Runs:N0} successful · {c.Milliseconds:N2} ms · {c.Milliseconds/c.Runs:N3} ms avg");
        if (totals.Copies.Count > 0 && ImGui.CollapsingHeader("Item names copied"))
            foreach (var (name,count) in totals.Copies.OrderByDescending(x=>x.Value))
                Wrapped($"{name} · {count:N0}");
        if (ImGui.CollapsingHeader("Items · views and maps opened"))
            foreach (var (name,c) in totals.Items.OrderByDescending(x=>x.Value.Runs))
                Wrapped($"{name} · {c.Runs:N0} views · {c.Confirmed:N0} maps");
    }
}
