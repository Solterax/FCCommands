$ErrorActionPreference = 'Stop'
$root = Join-Path ([IO.Path]::GetTempPath()) ("extra-test-" + [Guid]::NewGuid())
$source = Get-Content (Join-Path $PSScriptRoot ActivityHistory.cs) -Raw
$source += [Environment]::NewLine + @"
public static class ActivityTest
{
    public static void Check(string dir)
    {
        var a = new ActivityHistory(dir);
        var b = new ActivityHistory(dir);
        for (int i = 0; i < 24; i++)
            a.Record("Trader map", WorkSample.Start(), i % 2 == 0, "Test");
        if (a.Snapshot(false).MapTimes.Count != 20) throw new Exception("Unbounded samples");
        a.Bought("Bait","gil",99,990);
        b.Bought("Bait","gil",9,90);
        a.ResetSession();
        if (a.Snapshot(false).Purchased.Count != 0 || a.Snapshot(true).Purchased["Bait"] != 99) throw new Exception("Order reset");
        if (a.Snapshot(false).Sum.Runs != 0 || a.Snapshot(true).Sum.Confirmed != 12) throw new Exception("Reset");
        b.Record("Item view", WorkSample.Start(), true, "Test");
        Task.WaitAll(Task.Run(a.Dispose), Task.Run(b.Dispose));
        using var c = new ActivityHistory(dir);
        var all = c.Snapshot(true);
        if (all.Purchased["Bait"] != 108 || all.Spent["gil"] != 1080) throw new Exception("Purchase merge");
        if (all.Items["Test"].Confirmed != 12 || all.Items["Test"].Runs != 1 || all.Sum.Runs != 25 || all.MapTimes.Count != 20)
            throw new Exception("Merge failed");
        c.Record("Item search", WorkSample.Start(), true);
        c.Record("Copy item name", WorkSample.Start(), true, "Mineral Water");
        c.Record("Copy item name", WorkSample.Start(), false, "Failed");
        c.ResetSession();
        if (c.Snapshot(false).Copies.Count != 0) throw new Exception("Copy reset");
        c.Dispose();
        c.Dispose();
        using var d = new ActivityHistory(dir);
        var persisted = d.Snapshot(true);
        if (persisted.Copies.Count != 1 || persisted.Copies["Mineral Water"] != 1 ||
            persisted.Items.ContainsKey("Mineral Water") || !persisted.Report("Test").Contains("Copied | Mineral Water | 1"))
            throw new Exception("Copy accounting");
        if (d.Snapshot(true).Sum.Runs != 28 || !d.Snapshot(true).Report("Test").Contains("Trader map"))
            throw new Exception("Duplicate deltas");
        d.RecordCost("Retainer deposit",new Counter(1,1,2,7),"Water",42);
        d.ResetSession();
        if (d.Snapshot(false).Transfers.Count != 0 || !d.Snapshot(true).Report("Test").Contains("Retainer deposit · Water | 42"))
            throw new Exception("Retainer transfer accounting");
        d.Dispose();
        using (var check = new ActivityHistory(dir))
            if (check.Snapshot(true).Transfers.Values.Single() != 42) throw new Exception("Transfer checkpoint");
        File.WriteAllText(Path.Combine(dir,"activity-totals.json"),"invalid");
        using var failed = new ActivityHistory(dir);
        if (failed.Error == null) throw new Exception("Read error not surfaced");
    }
}
"@
Add-Type -TypeDefinition ("#nullable enable`nusing System; using System.IO; using System.Linq; using System.Collections.Generic; using System.Threading; using System.Threading.Tasks;`n" + $source)
try { [FCCommands.ActivityTest]::Check($root); "Activity tests passed" }
finally {
    foreach ($file in 'activity-totals.json','activity-totals.json.lock','activity-totals.json.tmp') {
        $path = Join-Path $root $file
        if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path }
    }
    if (Test-Path -LiteralPath $root) { [IO.Directory]::Delete($root) }
}
