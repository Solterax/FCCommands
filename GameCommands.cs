using Dalamud.Bindings.ImGui;
using System.Numerics;

namespace FCCommands;

public sealed unsafe partial class Plugin
{
    private void ShowResets(string args)
    {
        if (!string.IsNullOrWhiteSpace(args)) { Warn("Usage: /resetin"); return; }
        var now = DateTime.UtcNow;
        var (daily, weekly) = Rules.Resets(now);
        string Countdown(DateTime next)
        {
            var span = TimeSpan.FromSeconds(Math.Ceiling((next - now).TotalSeconds));
            return (span.Days > 0 ? $"{span.Days}d " : "") +
                $"{span.Hours}h {span.Minutes}m {span.Seconds}s ({next.ToLocalTime():ddd HH:mm} local)";
        }
        Print($"Daily reset in {Countdown(daily)}");
        Print($"Weekly reset in {Countdown(weekly)}");
    }

    private readonly CancellationTokenSource guideStop = new();
    private Task<Guide>? guideTask;
    private Guide? guide;
    private bool guideOpen, itemMode;
    private string query = "", filter = "";
    private GuideHit[] results = [];
    private GuideHit? selected;
    private string[] uses = [], filtered = [];
    private int page, savedPage;
    private bool resetScroll;
    private const int PageSize = 25;

    private void SearchGuide(string command, string args)
    {
        var term = args.Trim().Trim('"');
        if (Guide.Key(term).Length == 0)
        {
            Warn(command == "/itemuses" ? "Usage: /itemuses Iron Ingot" : "Usage: /unlockwhere Sastasha");
            return;
        }
        itemMode = command == "/itemuses";
        query = term;
        guideOpen = true;
        if (guide != null) { FindMatches(); return; }
        if (guideTask == null)
        {
            var excel = data.Excel;
            var token = guideStop.Token;
            guideTask = Task.Run(() => new Guide(excel, token), token);
        }
    }

    private void FindMatches()
    {
        resetScroll = true;
        page = savedPage = 0;
        selected = null;
        results = guide!.Search(itemMode, query);
        if (itemMode && results.Length == 1) SelectItem(results[0]);
    }

    private void SelectItem(GuideHit item)
    {
        resetScroll = true;
        selected = item;
        savedPage = page;
        page = 0;
        filter = "";
        filtered = uses = guide!.Uses(item.Id).ToArray();
    }

    private void DrawGuide()
    {
        if (!guideOpen) return;
        ImGui.SetNextWindowSize(new Vector2(640, 450), ImGuiCond.FirstUseEver);
        var visible = ImGui.Begin((itemMode ? "Item uses" : "Unlock guide") + "###ExtraCommandsGuide", ref guideOpen);
        try
        {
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
            ImGui.SetNextItemWidth(-100);
            var enter = ImGui.InputText("##search", ref query, 150, ImGuiInputTextFlags.EnterReturnsTrue);
            ImGui.SameLine();
            if (ImGui.Button("Search") || enter) FindMatches();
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
                ImGui.TextUnformatted($"{item.Name} · {item.Kind} · ID {item.Id}");
                if (item.Detail.Length > 0) Wrapped(item.Detail);
                if (uses.Length == 0)
                {
                    Wrapped("No indexed recipes, exchanges, workshop projects or other supported uses found.");
                    return;
                }
                if (ImGui.InputText("Filter uses", ref filter, 100))
                {
                    filtered = uses.Where(s => s.Contains(filter.Trim(), StringComparison.OrdinalIgnoreCase)).ToArray();
                    resetScroll = true;
                    page = 0;
                }
                ImGui.TextDisabled("Exchange listings can include past events or unavailable shops.");
            }
            else if (!itemMode) ImGui.TextDisabled("Quest leads are possible starting points. Prerequisites may apply.");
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
                    if (selected != null) Wrapped(filtered[i]);
                    else if (itemMode)
                    {
                        var hit = results[i];
                        if (ImGui.Selectable($"{hit.Name} · {hit.Kind} · {hit.Id}##{i}"))
                        {
                            SelectItem(hit);
                            break;
                        }
                    }
                    else
                    {
                        var hit = results[i];
                        ImGui.TextUnformatted($"{hit.Name} · {hit.Kind}");
                        Wrapped(hit.Detail);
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
