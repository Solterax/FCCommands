using Dalamud.Game.Command;
using Dalamud.Plugin.Services;

namespace XLUpdate;

internal sealed class Commands : IDisposable
{
    private readonly IChatGui chat;
    private readonly IFramework framework;
    private readonly string host;
    private volatile bool disposed;
    private int busy;

    public Commands(IChatGui chat, IFramework framework, string host)
    {
        this.chat = chat;
        this.framework = framework;
        this.host = host;
    }

    internal void Handle(string command, string args)
    {
        if (disposed) return;
        if (!string.IsNullOrWhiteSpace(args))
        {
            chat.Print($"[Utility Belt] Usage: {command}");
            return;
        }
        if (Interlocked.Exchange(ref busy, 1) != 0)
        {
            chat.Print("[Utility Belt] Already running.");
            return;
        }
        chat.Print("[Utility Belt] Checking repositories...");
        _ = Task.Run(async () =>
        {
            try
            {
                await Updater.Run(Updater.Service("Dalamud.Plugin.Internal.PluginManager"),
                    Updater.Service("Dalamud.Configuration.Internal.DalamudConfiguration"),
                    host, command == "/xlupdate", () => disposed, Report);
            }
            catch (Exception ex)
            {
                await Report($"Could not finish ({ex.GetBaseException().GetType().Name}). Check /xlplugins.");
            }
            finally { Interlocked.Exchange(ref busy, 0); }
        });
    }

    private Task Report(string message)
    {
        if (disposed) return Task.CompletedTask;
        return framework.RunOnFrameworkThread(() =>
        {
            if (!disposed) chat.Print("[Utility Belt] " + message);
        });
    }

    public void Dispose()
    {
        disposed = true;
    }
}
