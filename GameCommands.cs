using Dalamud.Bindings.ImGui;
using System.Numerics;
using Dalamud.Game.Gui.ContextMenu;

namespace FCCommands;

public sealed unsafe partial class Plugin
{
    private void ShowResets(string args)
    {
        if (!string.IsNullOrWhiteSpace(args)) { Warn("Usage: /resetin"); return; }
        var timer = WorkSample.Start();
        var now = DateTime.UtcNow;
        var (daily, weekly) = Rules.Resets(now);
        string Countdown(DateTime next)
        {
            var span = TimeSpan.FromSeconds(Math.Ceiling((next - now).TotalSeconds));
            return (span.Days > 0 ? $"{span.Days}d " : "") +
                $"{span.Hours}h {span.Minutes}m {span.Seconds}s ({(config.Utc ? next : next.ToLocalTime()):ddd HH:mm} {(config.Utc ? "UTC" : "local")})";
        }
        Print($"Daily reset in {Countdown(daily)}");
        Print($"Weekly reset in {Countdown(weekly)}");
        activity.Record("Reset times", timer, true);
    }

    private readonly CancellationTokenSource guideStop = new();
    private Task<Guide>? guideTask;
    private Guide? guide;
    private bool guideOpen, focusGuide;
    private string query = "", filter = "";
    private GuideHit[] results = [];
    private GuideHit? selected;
    private string[] uses = [], filtered = [];
    private int page, savedPage;
    private bool resetScroll;
    private const int PageSize = 25;

    private void OnItemMenu(IMenuOpenedArgs args)
    {
        if (!Enabled("/itemuses") || !config.ItemMenu || args.Target is not MenuTargetInventory { TargetItem: { } item }) return;
        // Capture the base ID before the inventory slot or mouse target can change.
        var id = item.BaseItemId;
        if (id == 0) return;
        args.AddMenuItem(new MenuItem
        {
            Name = "Item Uses",
            PrefixChar = 'E',
            OnClicked = _ => SearchGuide(id.ToString(System.Globalization.CultureInfo.InvariantCulture))
        });
    }

    private void SearchGuide(string args)
    {
        if (!Enabled("/itemuses")) return;
        var term = args.Trim().Trim('"');
        if (Guide.Key(term).Length == 0)
        {
            Warn("Usage: /itemuses Iron Ingot");
            return;
        }
        query = term;
        guideOpen = focusGuide = true;
        if (guide != null) { FindMatches(); return; }
        if (guideTask == null)
        {
            var game = data.GameData;
            var token = guideStop.Token;
            guideTask = Task.Run(() =>
            {
                var timer = WorkSample.Start();
                var result = new Guide(game, token);
                activity.Record("Index build",timer,true);
                return result;
            }, token);
        }
    }

    private void FindMatches()
    {
        resetScroll = true;
        page = savedPage = 0;
        selected = null;
        var timer = WorkSample.Start();
        results = guide!.Search(query);
        activity.Record("Item search",timer,results.Length > 0);
        if (results.Length == 1) SelectItem(results[0]);
    }

    private void SelectItem(GuideHit item)
    {
        resetScroll = true;
        selected = item;
        savedPage = page;
        page = 0;
        filter = "";
        var timer = WorkSample.Start();
        filtered = uses = guide!.Uses(item.Id).ToArray();
        activity.Record("Item view",timer,true,item.Name);
        expanded = -1;
        mappedOnly = config.MapsOnly;
        if (mappedOnly) FilterUses();
        mapError = "";
    }

    private int expanded = -1;
    private bool mappedOnly;
    private string mapError = "";

    private void FilterUses()
    {
        var term = filter.Trim();
        filtered = uses.Where(offer =>
        {
            var places = guide!.Traders(offer);
            return (!mappedOnly || places.Length != 0) &&
                (offer.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                 places.Any(t => t.Label.Contains(term, StringComparison.OrdinalIgnoreCase)));
        }).ToArray();
        expanded = -1;
        resetScroll = true;
        page = 0;
    }

    private void DrawOffer(string offer, int index)
    {
        if (!offer.StartsWith("Exchange · ",StringComparison.Ordinal)) { Wrapped(offer); return; }
        ImGui.PushID(index);
        try
        {
            Wrapped(offer["Exchange · ".Length..]);
            var places = guide!.Traders(offer);
            if (places.Length == 0) { ImGui.TextDisabled("No verified trader location"); return; }
            var search = filter.Trim();
            if (places.Length > 1 && search.Length > 0)
                places = places.OrderByDescending(t => t.Label.Contains(search,StringComparison.OrdinalIgnoreCase)).ToArray();
            DrawMap(places[0],0);
            if (places.Length <= 1) return;
            if (ImGui.SmallButton(expanded == index ? "Hide other traders" : $"+ {places.Length-1} other traders"))
                expanded = expanded == index ? -1 : index;
            if (expanded == index)
                for (int i = 1; i < places.Length; i++) DrawMap(places[i],i);
        }
        finally { ImGui.PopID(); }
    }

    private void DrawMap(Trader trader, int index)
    {
        var hit = CommandStyle.Button(Palette,$"Map##trader{index}");
        Tooltip($"Flag {trader.Name} in {trader.Zone} {trader.Coordinates} on the in-game map.");
        ImGui.SameLine();
        ImGui.PushStyleColor(ImGuiCol.Text,Palette[Tone.Reward]);
        try { Wrapped(trader.Label); }
        finally { ImGui.PopStyleColor(); }
        if (!hit) return;
        var timer = WorkSample.Start();
        var opened = false;
        try { opened = gui.OpenMapWithMapLink(trader.Territory, trader.MapId, trader.Position); }
        catch (Exception ex) { Warn($"Map unavailable ({ex.GetType().Name})."); }
        activity.Record("Trader map",timer,opened,selected!.Name);
        mapError = opened ? "" : $"Could not open the map for {trader.Label}.";
    }

    private void DrawGuide()
    {
        if (!guideOpen) return;
        if (focusGuide)
        {
            guideCollapse = false;
            ImGui.SetNextWindowFocus();
            focusGuide = false;
        }
        if (guideCollapse is { } collapsed) ImGui.SetNextWindowCollapsed(collapsed);
        guideCollapse = null;
        var available = ImGui.GetMainViewport().WorkSize;
        ImGui.SetNextWindowSize(Vector2.Min(new Vector2(42,31)*Unit,available*.95f), ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowSizeConstraints(Vector2.Min(new Vector2(26,18)*Unit,available),available);
        var visible = ImGui.Begin("Item uses###ExtraCommandsGuide", ref guideOpen);
        try
        {
            TitleCollapse(ref guideCollapse);
            if (!visible) return;
            if (guide == null)
            {
                if (guideTask == null || !guideTask.IsCompleted)
                {
                    ImGui.TextUnformatted("Reading local game data...");
                    return;
                }
                if (!guideTask.IsCompletedSuccessfully)
                {
                    Warn($"Game data unavailable ({guideTask.Exception?.GetBaseException().Message}).");
                    guideTask = null;
                    guideOpen = false;
                    return;
                }
                guide = guideTask.Result;
                FindMatches();
            }
            Tool(Dalamud.Interface.FontAwesomeIcon.Cog,"Extra Commands settings",0);
            ImGui.SameLine();
            Tool(Dalamud.Interface.FontAwesomeIcon.History,"Activity history and performance",1);
            ImGui.SameLine();
            ImGui.SetNextItemWidth(-Unit * 5.5f);
            var enter = ImGui.InputText("##search", ref query, 150, ImGuiInputTextFlags.EnterReturnsTrue);
            ImGui.SameLine();
            if (CommandStyle.Button(Palette,"Search") || enter) FindMatches();
            if (results.Length == 0)
            {
                ImGui.TextUnformatted("No match. Try a shorter English name.");
                return;
            }
            if (selected is { } item)
            {
                if (results.Length > 1 && ImGui.SmallButton("Back to matches"))
                {
                    selected = null;
                    resetScroll = true;
                    page = savedPage;
                    return;
                }
                Heading(item.Name);
                ImGui.TextDisabled($"{item.Kind} · ID {item.Id}");
                if (item.Detail.Length > 0 && ImGui.CollapsingHeader("Description")) Wrapped(item.Detail);
                if (uses.Length == 0)
                {
                    Wrapped("No indexed recipes, exchanges, workshop projects or other supported uses found.");
                    return;
                }
                ImGui.SetNextItemWidth(-Unit * 9);
                bool changed = ImGui.InputTextWithHint("##filter","Filter uses, traders or zones",ref filter,100);
                ImGui.SameLine();
                if (ImGui.Checkbox("Maps only",ref mappedOnly) || changed) FilterUses();
                Tooltip("Only show exchanges with a known trader position.");
                if (mapError.Length > 0) Wrapped(mapError);
                ImGui.TextDisabled("Some offers may be historical or seasonal.");
            }
            var total = selected != null ? filtered.Length : results.Length;
            var pages = Math.Max(1, (total + PageSize - 1) / PageSize);
            ImGui.TextUnformatted($"{total} results  ·  Page {page + 1} of {pages}");
            if (page > 0) { ImGui.SameLine(); if (ImGui.SmallButton("Previous")) { page--; resetScroll = true; } }
            if (page + 1 < pages) { ImGui.SameLine(); if (ImGui.SmallButton("Next")) { page++; resetScroll = true; } }
            ImGui.Separator();
            ImGui.BeginChild("GuideResults", Vector2.Zero);
            try
            {
                if (resetScroll) { ImGui.SetScrollY(0); resetScroll = false; }
                for (var i = page * PageSize; i < Math.Min(total, (page + 1) * PageSize); i++)
                {
                    if (selected != null) DrawOffer(filtered[i],i);
                    else
                    {
                        var hit = results[i];
                        if (ImGui.Selectable($"{hit.Name} · {hit.Kind} · {hit.Id}##{i}"))
                        {
                            SelectItem(hit);
                            break;
                        }
                    }
                    ImGui.Separator();
                }
            }
            finally { ImGui.EndChild(); }
        }
        finally { ImGui.End(); }
    }

    private static void Wrapped(string value)
    {
        ImGui.PushTextWrapPos(0);
        ImGui.TextUnformatted(value);
        ImGui.PopTextWrapPos();
    }
}
