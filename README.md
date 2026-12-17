# FC Commands

Install **FC Commands** from [Solterax's Dalamud repository](https://raw.githubusercontent.com/Solterax/DalamudPlugins/main/pluginmaster.json).

- `/fcinvite First Last` starts an invitation for a nearby, targetable player. Include `@HomeWorld` if names overlap. Normal game restrictions apply.
- `/fcsettings` opens the leave permissions list. Log in as each character you want to add and select **Allow this character to leave**. Remove entries from any character.
- `/fcleave` requests the game's Leave Company confirmation. Check the prompt and choose whether to proceed. If the FC window was on another tab, select Info and retry.

The list starts empty. Permission follows the character's content ID across name and FC changes. This only controls the plugin command. It does not block the game's own controls or prevent someone with access to settings from making changes.

## Development

Build with .NET 10 and Dalamud API 15 using `dotnet build -c Release`. Set DALAMUD_HOME to the directory containing Dalamud.dll if needed. Run `pwsh ./Test-Rules.ps1` for offline checks. The native UI paths require in-game verification after patches.
