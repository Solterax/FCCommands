using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Client.UI.Info;
using Status = FFXIVClientStructs.FFXIV.Client.UI.Info.InfoProxyCommonList.CharacterData.OnlineStatus;

namespace FCCommands;

public sealed unsafe partial class Plugin
{
    private void Print(string message) => chat.Print("[Extra Commands] " + message);

    private void Lookup(string command, string args)
    {
        var key = Rules.Key(args);
        if (key.Length == 0) { Warn($"Usage: {command} plugin name"); return; }
        var ranked = pi.InstalledPlugins.Select(p => (Plugin: p, Rank: Rules.MatchPlugin(key, p.Name, p.InternalName)))
            .Where(x => x.Rank > 0).OrderByDescending(x => x.Rank).ThenBy(x => x.Plugin.Name).ToArray();
        if (ranked.Length == 0) { Warn("No matching installed plugin."); return; }
        var matches = ranked.TakeWhile(x => x.Rank == ranked[0].Rank).Select(x => x.Plugin).ToArray();
        if (matches.Length > 1)
        {
            Print($"{matches.Length} matches. Use a more specific name or internal ID.");
            foreach (var item in matches.Take(10)) Print($"{item.Name} ({item.InternalName}) v{item.Version}");
            return;
        }
        var plugin = matches[0];
        if (command == "/xlrepo")
        {
            Print($"{plugin.Name}: {Rules.Repository(plugin.IsDev, plugin.IsThirdParty, plugin.Manifest.InstalledFromUrl)}");
            return;
        }
        if (command is "/xlversion" or "/xlpluginversion")
        {
            Print($"{plugin.Name} v{plugin.Version} ({(plugin.IsLoaded ? "loaded" : "not loaded")})");
            return;
        }
        if (!plugin.IsLoaded) { Warn($"{plugin.Name} is not loaded. Check /xlplugins."); return; }
        if (command == "/xlcommands") { ListCommands(plugin); return; }
        try
        {
            if (plugin.HasConfigUi) plugin.OpenConfigUi();
            else if (plugin.HasMainUi)
            {
                Print($"{plugin.Name} has no separate settings. Opening its main window.");
                plugin.OpenMainUi();
            }
            else Warn($"{plugin.Name} does not expose a window to Dalamud.");
        }
        catch (Exception ex) { Warn($"Could not open {plugin.Name} ({ex.GetType().Name})."); }
    }

    private sealed record RosterRequest(ulong Owner, ulong Company, long Started, bool Opened = false, bool Clicked = false);
    private RosterRequest? roster;

    private void StartRoster(string args)
    {
        if (!string.IsNullOrWhiteSpace(args)) { Warn("Usage: /fconline"); return; }
        if (pending != null || roster != null || joining != null) { Warn("An FC request is in progress."); return; }
        var id = Company();
        if (id == 0 || player.ContentId == 0 || objects.LocalPlayer == null)
        {
            Warn("No active Free Company found.");
            return;
        }
        var list = InfoProxyFreeCompanyMember.Instance();
        if (list == null) { Warn("FC roster unavailable."); return; }
        roster = new(player.ContentId, id, Environment.TickCount64);
        if (list->FreeCompanyId == id) list->RequestData();
    }

    private void PollRoster()
    {
        if (roster is not { } job) return;
        if (player.ContentId != job.Owner || Company() != job.Company || objects.LocalPlayer == null ||
            pending != null || joining != null)
        {
            roster = null;
            return;
        }
        var elapsed = Environment.TickCount64 - job.Started;
        if (elapsed < 800) return;
        var list = InfoProxyFreeCompanyMember.Instance();
        var fc = InfoProxyFreeCompany.Instance();
        if (list == null || fc == null || list->FreeCompanyId != job.Company ||
            list->EntryCount is 0 or > 512 || list->CharData == null)
        {
            if (elapsed >= 8000)
            {
                roster = null;
                Warn("FC roster unavailable. Open Members and retry /fconline.");
                return;
            }
            if (!job.Clicked && Visible("SelectYesno") == null)
            {
                var agent = AgentFreeCompany.Instance();
                if (Visible("FreeCompany") == null && !job.Opened && agent != null)
                {
                    roster = job with { Opened = true };
                    agent->Show();
                }
                else SelectTab(23, 2555, () => roster = job with { Clicked = true });
            }
            return;
        }
        const Status unavailable = Status.OfflineExd | Status.NotFound | Status.Disconnected |
            Status.WaitingForFreeCompanyApproval;
        var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (ref readonly var member in list->CharDataSpan)
        {
            if (member.ContentId == 0 || !Rules.IsOnline((ulong)member.State, (ulong)unavailable)) continue;
            var name = member.NameString;
            if (!string.IsNullOrWhiteSpace(name)) names.Add(name);
        }
        if (elapsed < 3500 && (names.Count == 0 || names.Count < fc->OnlineMembers)) return;
        roster = null;
        if (names.Count == 0) { Warn("No online names available from the FC roster."); return; }
        var partial = names.Count < fc->OnlineMembers ? $" of {fc->OnlineMembers} reported" : "";
        Print($"Online FC members ({names.Count}{partial})");
        foreach (var line in names.Chunk(6)) Print(string.Join(", ", line));
    }
}
