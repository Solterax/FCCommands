using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.System.String;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.Shell;
using Lumina.Excel.Sheets;

namespace FCCommands;

public sealed partial class Config
{
    public bool BetterCommandInput { get; set; }
    public bool TrimCommandSpaces { get; set; }
}

public sealed unsafe partial class Plugin
{
    private readonly IGameInteropProvider interop;
    private Hook<ShellCommandModule.Delegates.ExecuteCommandInner>? inputHook;
    private readonly HashSet<string> nativeCommands = new(StringComparer.Ordinal);

    private void SetCommandInput(bool enabled)
    {
        config.BetterCommandInput = false;
        try
        {
            if (!enabled) { inputHook?.Disable(); return; }
            nativeCommands.Clear();
            foreach (var row in data.GetExcelSheet<TextCommand>())
            {
                Add(row.Command.ExtractText());
                Add(row.ShortCommand.ExtractText());
                Add(row.Alias.ExtractText());
                Add(row.ShortAlias.ExtractText());
            }
            inputHook ??= interop.HookFromAddress<ShellCommandModule.Delegates.ExecuteCommandInner>(
                ShellCommandModule.MemberFunctionPointers.ExecuteCommandInner, ProcessInput);
            inputHook.Enable();
            config.BetterCommandInput = true;
        }
        catch (Exception ex) { Warn($"Better Command Input unavailable ({ex.GetType().Name})."); }

        void Add(string name)
        {
            if (name.Length > 1 && name[0] == '/') nativeCommands.Add(name);
        }
    }

    // Handle typed input at shell dispatch, before native and Dalamud command lookup.
    private void ProcessInput(ShellCommandModule* shell, Utf8String* line, UIModule* ui)
    {
        var original = inputHook!.Original;
        byte[]? corrected = null;
        if (config.BetterCommandInput && line != null)
        {
            try
            {
                var bytes = line->AsSpan();
                if (!bytes.IsEmpty && bytes[0] is 0x2F or 0xEF or 0x20 or 0xE3)
                {
                    var timer = WorkSample.Start();
                    corrected = CommandInput.Correct(bytes,config.TrimCommandSpaces,nativeCommands,commands.Commands.Keys);
                    if (corrected != null) activity.Record("Commands corrected",timer,true);
                }
            }
            catch { /* Keep any completed correction if statistics fail. */ }
        }
        // Call the original exactly once, including if another handler fails.
        if (corrected == null) { original(shell,line,ui); return; }
        var replacement = new Utf8String(corrected.AsSpan());
        try { original(shell,&replacement,ui); }
        finally { replacement.Dtor(); }
    }
}
