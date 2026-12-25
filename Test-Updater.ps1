$ErrorActionPreference = 'Stop'
$source = Get-Content (Join-Path $PSScriptRoot Updater.cs) -Raw
$source = $source.Replace('using Dalamud.Plugin;', '').Replace('typeof(IDalamudPlugin)', 'typeof(Updater)')
Add-Type -TypeDefinition ("#nullable enable`nusing System; using System.Linq;`nusing System.Collections.Generic;`nusing System.Threading.Tasks;`n" + $source + @"

public static class UpdateTests
{
    record Plugin(string InternalName, bool IsDev = false, bool ScheduledForDeletion = false, bool IsWantedByAnyProfile = true)
    {
        public string Name => InternalName;
        public Plugin Manifest => this;
    }
    record Update(Plugin InstalledPlugin, string EffectiveVersion = "1.2");
    record Result(Plugin AffectedPlugin, string Status = "Success");
    class Manager
    {
        public object[] Repos => [];
        public List<Update> UpdatablePlugins => [
            new(new("FCCommands")), new(new("Dev", true)), new(new("Removed", false, true)),
            new(new("Disabled", false, false, false)), new(new("Normal"))];
        public int Refreshes;
        public List<string> Applied = [];
        public Task ReloadAllReposAsync() { Refreshes++; return Task.CompletedTask; }
        public Task<List<Result>> UpdatePluginsAsync(ICollection<Update> updates, bool dryRun, bool autoUpdate, object? progress = null)
        {
            if (dryRun || autoUpdate) throw new Exception("Wrong update flags");
            List<Result> results = [];
            foreach (var u in updates) { Applied.Add(u.InstalledPlugin.Name); results.Add(new(u.InstalledPlugin)); }
            return Task.FromResult(results);
        }
    }
    public static void Run()
    {
        foreach (bool disabled in new[]{false,true})
        foreach (bool install in new[]{false,true})
        foreach (bool stopped in new[]{false,true})
        {
            var m = new Manager();
            var messages = new List<string>();
            Updater.Run(m, new { UpdateDisabledPluginsOnManualUpdate = disabled }, "FCCommands",
                install, () => stopped, messages.Add).GetAwaiter().GetResult();
            var expected = !install || stopped ? "" : disabled ? "Disabled,Normal" : "Normal";
            if (m.Refreshes != 1 || string.Join(",",m.Applied) != expected) throw new Exception("Selection");
            if (!install && !stopped && !messages.Contains("Normal -> 1.2")) throw new Exception("Preview");
        }
    }
}
"@)
[XLUpdate.UpdateTests]::Run()
"Eight simulated update checks passed"
