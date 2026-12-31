using System.Collections;
using System.Reflection;
using Dalamud.Plugin;

namespace XLUpdate;

internal static class Updater
{
    private const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
    internal static object Service(string type)
    {
        var asm = typeof(IDalamudPlugin).Assembly;
        var service = asm.GetType("Dalamud.Service`1", true)!.MakeGenericType(asm.GetType(type, true)!);
        return service.GetMethod("Get", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
            Type.EmptyTypes)!.Invoke(null, null) ?? throw new InvalidOperationException(type);
    }

    private static object Read(object target, string name) =>
        target.GetType().GetProperty(name, Flags)?.GetValue(target)
        ?? throw new MissingMemberException(target.GetType().Name, name);

    internal static async Task Run(object manager, object config, string host, bool install,
        Func<bool> stopped, Func<string,Task> report)
    {
        var type = manager.GetType();
        await (Task)type.GetMethod("ReloadAllReposAsync", Flags, Type.EmptyTypes)!.Invoke(manager, null)!;
        if (stopped()) return;
        foreach (var repo in (IEnumerable)Read(manager, "Repos"))
            if ((bool)Read(repo, "IsEnabled") && Read(repo, "State").ToString() != "Success")
            {
                await report("Some repositories failed to refresh. Results may be incomplete.");
                break;
            }

        var includeDisabled = (bool)Read(config, "UpdateDisabledPluginsOnManualUpdate");
        var property = type.GetProperty("UpdatablePlugins", Flags)!;
        var item = property.PropertyType.GetGenericArguments().Single();
        var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(item))!;
        var deferred = false;
        var lines = new List<string>();
        foreach (var update in (IEnumerable)Read(manager, "UpdatablePlugins"))
        {
            var plugin = Read(update, "InstalledPlugin");
            if ((bool)Read(plugin, "IsDev") || (bool)Read(Read(plugin, "Manifest"), "ScheduledForDeletion")
                || (!includeDisabled && !(bool)Read(plugin, "IsWantedByAnyProfile"))) continue;
            var name = Read(plugin, "Name");
            if (string.Equals(Read(plugin, "InternalName").ToString(), host, StringComparison.OrdinalIgnoreCase))
            {
                lines.Add($"{name} hosts these commands. Update it separately via /xlplugins.");
                deferred = true;
                continue;
            }
            if (!install) lines.Add($"{name} -> {Read(update, "EffectiveVersion")}");
            list.Add(update);
        }
        foreach (var line in lines)
        {
            if (stopped()) return;
            await report(line);
        }
        if (stopped()) return;
        if (list.Count == 0)
        {
            await report(deferred ? "No other eligible updates." : "No eligible updates found.");
            return;
        }
        if (!install)
        {
            // Every line has reached the framework thread before the summary.
            await Task.Delay(200);
            if (stopped()) return;
            await report($"{list.Count} available. Use /xlupdate to install.");
            return;
        }

        // Match the manual installer contract. Stop before making changes if that contract changes.
        var method = type.GetMethods(Flags).Single(m => m.Name == "UpdatePluginsAsync" &&
            m.GetParameters() is [var updates, var dry, var auto, var progress] &&
            updates.ParameterType == typeof(ICollection<>).MakeGenericType(item) &&
            dry.Name == "dryRun" && dry.ParameterType == typeof(bool) &&
            auto.Name == "autoUpdate" && auto.ParameterType == typeof(bool) &&
            progress.Name == "progress" && progress.HasDefaultValue);
        if (stopped()) return;
        await report($"Installing {list.Count} update(s)...");
        if (stopped()) return;
        var task = (Task)method.Invoke(manager, [list, false, false, null])!;
        await task;
        var success = 0;
        foreach (var result in (IEnumerable)Read(task, "Result"))
        {
            var status = Read(result, "Status").ToString();
            var plugin = Read(result, "AffectedPlugin");
            if (status == "Success") success++;
            await report($"{Read(plugin, "Name")}: {status}");
        }
        await report($"Updated {success} of {list.Count}." + (success == list.Count ? "" : " Check /xlplugins."));
    }
}
