using Dalamud.Game.Command;
using Dalamud.Plugin.Services;

namespace XLUpdate;

internal sealed class Commands : IDisposable
{
    private readonly ICommandManager commands;
    private readonly IChatGui chat;
    private readonly IFramework framework;
    private readonly string host;
    private readonly List<string> registered = [];
    private volatile bool disposed;
    private int busy;

    public Commands(ICommandManager commands, IChatGui chat, IFramework framework, string host)
    {
        this.commands = commands;
        this.chat = chat;
        this.framework = framework;
        this.host = host;
        if (commands.Commands.ContainsKey("/xlcheck") || commands.Commands.ContainsKey("/xlupdate"))
        {
            chat.PrintError("[Extra Commands] Update commands already registered. Disable the other XL Update provider and reload Extra Commands to switch.");
            return;
        }
        Register("/xlcheck", "List available plugin updates without installing.");
        Register("/xlupdate", "Install available plugin updates except the command host.");
    }

    private void Register(string name, string help)
    {
        if (commands.AddHandler(name, new CommandInfo(Handle) { HelpMessage = help }))
            registered.Add(name);
        else chat.PrintError($"[Extra Commands] {name} is already registered. Enable only one copy.");
    }

    private void Handle(string command, string args)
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
        foreach (var name in registered) commands.RemoveHandler(name);
        registered.Clear();
    }
}
