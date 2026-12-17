# FC Commands

Install **FC Commands** from [Solterax's Dalamud repository](https://raw.githubusercontent.com/Solterax/DalamudPlugins/main/pluginmaster.json).

- `/fcinvite First Last` invites an online character on your home world. You can append `@HomeWorld`. For distant players the plugin runs Player Search across all locations and client languages, then checks the exact full name, home world and content ID. If prompted, right-click the matching search result within 15 seconds. Confirm the invite in game. Game search limits, visibility, invite permissions and normal FC restrictions apply. The search command uses English client syntax.
- `/fcsettings` opens the leave permissions list. Log in as each character you want to add and select **Allow this character to leave**. Remove entries from any character.
- `/fcleave` requests the game's Leave Company confirmation. The plugin checks **Leave company** after verifying the prompt and checkbox text. You still choose **Yes** or **No**. If the dialog does not match, review it manually. If the FC window was on another tab, select Info and retry.

The list starts empty. Permission follows the character's content ID across name and FC changes. This only controls the plugin command. It does not block the game's own controls or prevent someone with access to settings from making changes.

## Development

Build with .NET 10 and Dalamud API 15 using `dotnet build -c Release`. Set DALAMUD_HOME to the directory containing Dalamud.dll if needed. Run `pwsh ./Test-Rules.ps1` for offline checks. The native UI paths require in-game verification after patches.


