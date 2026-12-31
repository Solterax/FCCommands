using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace FCCommands;

internal readonly record struct WorkSample(long Started, long Bytes)
{
    internal Counter Measure(bool confirmed) => new(1,confirmed ? 1 : 0,Stopwatch.GetElapsedTime(Started).TotalMilliseconds,
        Math.Max(0,GC.GetAllocatedBytesForCurrentThread() - Bytes));
    internal static WorkSample Start() => new(Stopwatch.GetTimestamp(), GC.GetAllocatedBytesForCurrentThread());
}

internal readonly record struct Counter(long Runs, long Confirmed, double Milliseconds, long Bytes)
{
    internal Counter Plus(Counter b) => new(Runs + b.Runs, Confirmed + b.Confirmed,
        Milliseconds + b.Milliseconds, Bytes + b.Bytes);
}

internal sealed class Totals
{
    public Dictionary<string,Counter> Tasks { get; set; } = new();
    public Dictionary<string,Counter> Items { get; set; } = new();
    public Dictionary<string,long> Copies { get; set; } = new();
    public Dictionary<string,long> Purchased { get; set; } = new();
    public Dictionary<string,long> Spent { get; set; } = new();
    public Dictionary<string,long> Transfers { get; set; } = new();
    public List<double> MapTimes { get; set; } = new();

    internal void Merge(Totals delta)
    {
        foreach (var (key, value) in delta.Tasks) Tasks[key] = Tasks.GetValueOrDefault(key).Plus(value);
        foreach (var (key, value) in delta.Items) Items[key] = Items.GetValueOrDefault(key).Plus(value);
        foreach (var (key,value) in delta.Copies) Copies[key] = Copies.GetValueOrDefault(key)+value;
        foreach (var (key,value) in delta.Purchased) Purchased[key] = Purchased.GetValueOrDefault(key)+value;
        foreach (var (key,value) in delta.Spent) Spent[key] = Spent.GetValueOrDefault(key)+value;
        foreach (var (key,value) in delta.Transfers) Transfers[key] = Transfers.GetValueOrDefault(key)+value;
        MapTimes.AddRange(delta.MapTimes);
        if (MapTimes.Count > 20) MapTimes.RemoveRange(0, MapTimes.Count - 20);
    }

    internal Counter Sum => Tasks.Values.Aggregate(default(Counter), (a,b) => a.Plus(b));
    internal string Trend()
    {
        if (MapTimes.Count == 0) return "No map requests";
        var recent = MapTimes.TakeLast(10).Average();
        var prior = MapTimes.Count == 20 ? $" · prior 10 {MapTimes.Take(10).Average():F2} ms" : "";
        return $"Last {Math.Min(MapTimes.Count,10)} map calls {recent:F2} ms{prior}";
    }

    internal string Report(string period)
    {
        var sb = new StringBuilder($"Utility Belt {typeof(Totals).Assembly.GetName().Version} | {period}\n");
        sb.AppendLine($"Active task time {Sum.Milliseconds:F2} ms | Thread allocations {Sum.Bytes:N0} bytes");
        sb.AppendLine("Task | Runs | Confirmed | Active ms | Mean ms | Allocated bytes");
        foreach (var (name,c) in Tasks.OrderByDescending(x=>x.Value.Runs))
            sb.AppendLine($"{name} | {c.Runs} | {c.Confirmed} | {c.Milliseconds:F3} | {c.Milliseconds/Math.Max(1,c.Runs):F3} | {c.Bytes}");
        sb.AppendLine(Trend());
        foreach (var (key,value) in Transfers) sb.AppendLine($"Transfer | {key} | {value}");
        foreach (var (key,value) in Copies) sb.AppendLine($"Copied | {key} | {value}");
        foreach (var (key,value) in Purchased) sb.AppendLine($"Bought | {key} | {value}");
        foreach (var (key,value) in Spent) sb.AppendLine($"Spent | {key} | {value}");
        sb.AppendLine("Item | Views | Maps opened");
        foreach (var (name,c) in Items.OrderByDescending(x=>x.Value.Runs))
            sb.AppendLine($"{name} | {c.Runs} | {c.Confirmed}");
        return sb.ToString();
    }
}

internal sealed class ActivityHistory : IDisposable
{
    private readonly string path;
    private readonly object gate = new();
    private Totals session = new(), disk = new(), delta = new();
    private Totals? sending;
    private Task<Totals>? writer;
    private long next = Environment.TickCount64 + 30000;
    internal string? Error { get; private set; }

    internal ActivityHistory(string directory)
    {
        path = Path.Combine(directory,"activity-totals.json");
        try { disk = Read(); } catch (Exception ex) { Error = ex.Message; }
    }

    private Totals Read()
    {
        try
        {
            var data = JsonSerializer.Deserialize<Totals>(File.ReadAllText(path));
            return data is { Tasks: not null, Items: not null, Copies: not null, Purchased: not null, Spent: not null, Transfers: not null, MapTimes: not null } ? data :
                throw new InvalidDataException("Invalid activity file");
        }
        catch (FileNotFoundException) { return new(); }
        catch (DirectoryNotFoundException) { return new(); }
    }

    internal void Record(string task, WorkSample start, bool confirmed, string? item = null)
    {
        RecordCost(task,start.Measure(confirmed),item);
    }

    internal void RecordCost(string task,Counter cost,string? item = null,int transferred = 0)
    {
        bool confirmed = cost.Confirmed > 0;
        lock (gate)
        {
            Add(session);
            Add(delta);
        }
        void Add(Totals totals)
        {
            totals.Tasks[task] = totals.Tasks.GetValueOrDefault(task).Plus(cost);
            if (task == "Trader map")
            {
                if (totals.MapTimes.Count >= 20) totals.MapTimes.RemoveAt(0);
                totals.MapTimes.Add(cost.Milliseconds);
            }
            if (transferred > 0 && item != null && confirmed)
            {
                string key = $"{task} · {item}";
                totals.Transfers[key] = totals.Transfers.GetValueOrDefault(key)+transferred;
            }
            else if (item != null && task == "Copy item name")
            {
                if (confirmed) totals.Copies[item] = totals.Copies.GetValueOrDefault(item)+1;
            }
            else if (item != null)
            {
                var old = totals.Items.GetValueOrDefault(item);
                totals.Items[item] = old.Plus(new(task == "Item view" ? 1 : 0,
                    task == "Trader map" && confirmed ? 1 : 0,0,0));
            }
        }
    }

    internal void Bought(string item,string currency,int count,long paid)
    {
        lock (gate)
        {
            Add(session);
            Add(delta);
        }
        void Add(Totals t)
        {
            t.Purchased[item] = t.Purchased.GetValueOrDefault(item)+count;
            t.Spent[currency] = t.Spent.GetValueOrDefault(currency)+paid;
        }
    }

    internal Totals Snapshot(bool all)
    {
        var result = new Totals();
        lock (gate)
        {
            if (all)
            {
                result.Merge(disk);
                if (sending != null) result.Merge(sending);
                result.Merge(delta);
            }
            else result.Merge(session);
        }
        return result;
    }

    internal void ResetSession() { lock (gate) session = new(); }

    // Only the framework thread moves a batch into or out of the writer.
    internal void Tick()
    {
        if (writer?.IsCompleted == true) Collect();
        if (Environment.TickCount64 < next || writer != null) return;
        next = Environment.TickCount64 + 30000;
        Checkpoint();
    }

    private void Checkpoint()
    {
        Totals batch;
        lock (gate)
        {
            if (delta.Tasks.Count == 0 && delta.Purchased.Count == 0) return;
            sending = batch = delta;
            delta = new();
        }
        writer = Task.Run(() =>
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    using var guard = File.Open(path + ".lock",FileMode.OpenOrCreate,FileAccess.Write,FileShare.None);
                    var current = Read();
                    current.Merge(batch);
                    File.WriteAllText(path + ".tmp",JsonSerializer.Serialize(current));
                    File.Move(path + ".tmp",path,true);
                    return current;
                }
                catch (IOException) when (attempt < 9) { Thread.Sleep(40); }
            }
        });
    }

    private void Collect()
    {
        if (writer == null) return;
        try { disk = writer.GetAwaiter().GetResult(); Error = null; }
        catch (Exception ex)
        {
            lock (gate) { sending!.Merge(delta); delta = sending; }
            Error = ex.Message;
        }
        finally { writer = null; sending = null; }
    }
    public void Dispose() { Collect(); Checkpoint(); Collect(); }
}
