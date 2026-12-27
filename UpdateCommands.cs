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
            chat.Print($"[Extra Commands] Usage: {command}");
            return;
        }
        if (Interlocked.Exchange(ref busy, 1) != 0)
        {
            chat.Print("[Extra Commands] Already running.");
            return;
        }
        chat.Print("[Extra Commands] Checking repositories...");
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
                Report($"Could not finish ({ex.GetBaseException().GetType().Name}). Check /xlplugins.");
            }
            finally { Interlocked.Exchange(ref busy, 0); }
        });
    }

    private void Report(string message)
    {
        if (!disposed) _ = framework.RunOnFrameworkThread(() =>
        {
            if (!disposed) chat.Print("[Extra Commands] " + message);
        });
    }

    public void Dispose()
    {
        disposed = true;
    }
}
