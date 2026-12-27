namespace FCCommands;

public sealed unsafe partial class Plugin
{
    private void Print(string message) => chat.Print("[Extra Commands] " + message);

    private void Lookup(string command, string args)
    {
        var key = Rules.Key(args);
        if (key.Length == 0) { Warn($"Usage: {command} plugin name"); return; }
        var ranked = pi.InstalledPlugins.Select(p => (Plugin: p, Rank: Rules.MatchPlugin(key, p.Name, p.InternalName)))
            .Where(x => x.Rank >= (config.Exact.Contains(command) ? 2 : 1)).OrderByDescending(x => x.Rank).ThenBy(x => x.Plugin.Name).ToArray();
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
        if (command == "/xlpluginversion")
        {
            Print($"{plugin.Name} v{plugin.Version} ({(plugin.IsLoaded ? "loaded" : "not loaded")})");
            return;
        }
        if (!plugin.IsLoaded) { Warn($"{plugin.Name} is not loaded. Check /xlplugins."); return; }
        if (command == "/xlcommands") { ListCommands(plugin); return; }
        try
        {
            if (plugin.HasConfigUi) plugin.OpenConfigUi();
            else if (config.MainFallback && plugin.HasMainUi)
            {
                Print($"{plugin.Name} has no separate settings. Opening its main window.");
                plugin.OpenMainUi();
            }
            else Warn($"{plugin.Name} has no available settings window.");
        }
        catch (Exception ex) { Warn($"Could not open {plugin.Name} ({ex.GetType().Name})."); }
    }
}
