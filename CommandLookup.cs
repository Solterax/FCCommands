using System.Reflection;
using Dalamud.Game.Command;
using Dalamud.Plugin;

namespace FCCommands;

public sealed unsafe partial class Plugin
{
    // API 15 stores the registering plugin ID separately from the delegate assembly.
    // Bind once per lookup so reloaded plugins and new registrations are reflected.
    private Func<string, IReadOnlyCommandInfo, string>? OwnerReader()
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        try
        {
            var manager = commands.GetType().GetField("commandManagerService", flags)?.GetValue(commands) ?? commands;
            return manager.GetType().GetMethod("GetHandlerAssemblyName", flags,
                [typeof(string), typeof(IReadOnlyCommandInfo)])?
                .CreateDelegate<Func<string, IReadOnlyCommandInfo, string>>(manager);
        }
        catch (Exception ex) when (ex is MemberAccessException or ArgumentException or AmbiguousMatchException)
        {
            return null;
        }
    }

    private void Which(string args)
    {
        var key = Rules.CommandKey(args);
        if (key == null) { Warn("Usage: /xlwhich /li"); return; }
        var entries = commands.Commands.Where(x => x.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (entries.Length == 0) { Warn($"{key} is not registered with Dalamud."); return; }
        var reader = OwnerReader();
        if (reader == null) { Warn("Command ownership is unavailable in this Dalamud version."); return; }
        foreach (var entry in entries)
        {
            var id = reader(entry.Key, entry.Value);
            if (string.IsNullOrEmpty(id))
            {
                Print($"{entry.Key} is registered without a plugin ID.");
                continue;
            }
            var owner = pi.InstalledPlugins.FirstOrDefault(p => p.InternalName.Equals(id, StringComparison.OrdinalIgnoreCase));
            Print($"{entry.Key} belongs to {owner?.Name ?? id}{(config.OwnerId ? $" ({id})" : "")}.");
        }
    }

    private void ListCommands(IExposedPlugin plugin)
    {
        var reader = OwnerReader();
        if (reader == null) { Warn("Command ownership is unavailable in this Dalamud version."); return; }
        var names = commands.Commands.Where(x =>
                string.Equals(reader(x.Key, x.Value), plugin.InternalName, StringComparison.OrdinalIgnoreCase))
            .Select(x => x.Key).Order(StringComparer.OrdinalIgnoreCase).ToArray();
        if (names.Length == 0) { Print($"No registered commands found for {plugin.Name}."); return; }
        foreach (var group in names.Chunk(Math.Clamp(config.GroupSize, 1, 15))) Print($"{plugin.Name}: {string.Join(", ", group)}");
    }
}
