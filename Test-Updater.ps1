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
        public List<Update> UpdatablePlugins { get; } = [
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
                install, () => stopped, text => { messages.Add(text); return Task.CompletedTask; }).GetAwaiter().GetResult();
            var expected = !install || stopped ? "" : disabled ? "Disabled,Normal" : "Normal";
            if (m.Refreshes != 1 || string.Join(",",m.Applied) != expected) throw new Exception("Selection");
            if (!install && !stopped && !messages.Contains("Normal -> 1.2")) throw new Exception("Preview");
        }
        var four = new Manager();
        four.UpdatablePlugins.Clear();
        foreach (var name in new[]{"A","B","C","D"}) four.UpdatablePlugins.Add(new(new(name)));
        var output = new List<string>();
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var check = Updater.Run(four,new { UpdateDisabledPluginsOnManualUpdate=false },"FCCommands",false,
            () => false,async text => { if (text=="C -> 1.2") await gate.Task; output.Add(text); });
        if (output.Count != 2 || check.IsCompleted) throw new Exception("Unordered dispatch");
        gate.SetResult(true);
        check.GetAwaiter().GetResult();
        if (!output.SequenceEqual(new[]{"A -> 1.2","B -> 1.2","C -> 1.2","D -> 1.2","4 available. Use /xlupdate to install."}))
            throw new Exception("Summary was not last");
    }
}
"@)
[XLUpdate.UpdateTests]::Run()
"Update checks and delayed four-item summary passed"
