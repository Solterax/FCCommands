# Extra Commands

Install **Extra Commands** from [Solterax's Dalamud repository](https://raw.githubusercontent.com/Solterax/DalamudPlugins/main/pluginmaster.json).

Existing FC Commands installations update in place. The internal ID stays FCCommands so the leave list carries over.

## Game lookups

- `/resetin` prints countdowns and local times for the standard daily reset at 15:00 UTC and Tuesday weekly reset at 08:00 UTC. Individual activities may have other timers. See [reset schedules](https://ffxiv.consolegameswiki.com/wiki/Reset).
- `/unlockwhere Sastasha` opens a searchable list of starting quests, NPCs, levels and coordinates where available. Try a job abbreviation, quest name, feature such as Island Sanctuary, or a mount such as Kirin. Some duties are inferred from quest references and marked as leads. Mount results can identify the required item even when the drop location is unknown. This is not a full prerequisite or drop database.
- `/itemuses Iron Ingot` shows recipes, company workshop totals, special-shop exchanges and supported direct uses. Item IDs also work. Choose a match, filter by result or category, and page through long lists. The shop data can include limited or historical offers. Check availability and additional requirements in game.

The first lookup builds an in-memory index from local English game data on a background thread. No lookup is sent to a website. Partial names work. Use the [feature quest list](https://ffxiv.consolegameswiki.com/wiki/Feature_Quests) for additional unlocks.

## Plugin lookup

- `/xlfind Simple Tweaks` opens settings, or the main window if the plugin has no separate settings.
- `/xlpluginversion Lifestream` prints the installed version and whether the plugin is loaded. The old /xlversion alias is registered only when available.

- `/xlwhich /li` identifies the plugin that registered the command. The leading slash on the lookup argument is optional. This never runs the command.
- `/xlcommands Lifestream` lists all currently registered commands and aliases for that plugin, including hidden registrations.
- `/xlrepo Lifestream` shows the installation feed, omitting URL credentials, query strings and fragments. Official and development plugins are identified by source type.

Command ownership depends on Dalamud 15 internal registration metadata. Built-in game commands are outside this registry.

Plugin name lookups match installed plugin names and internal IDs. Exact matches win. A partial name with several matches lists up to ten choices.

## Plugin updates

- `/xlcheck` refreshes repositories and lists eligible updates without installing.
- `/xlupdate` immediately installs eligible updates, including third-party plugins, and reports results in chat.

These commands use [Solterax XL Update](https://github.com/Solterax/XLUpdate/tree/a2767c5). Use one provider at a time. If either command is already registered, disable the Update Plugins tweak or standalone XL Update and reload Extra Commands. No other plugin is required.

The updater respects Dalamud's manual update setting for disabled plugins. It skips development plugins, pending deletions and Extra Commands itself. Update Extra Commands through `/xlplugins`. Avoid running concurrent updates across clients. If Dalamud changes its internal update API, use the built-in installer.

## Free Company

- `/fconline` lists online FC members alphabetically in local chat. It can open the Members tab to load the roster. If only part of the list is available, the count shows how many names were returned out of the reported total.

- `/fcinvite First Last` invites an online character on your home world. You can append `@HomeWorld`. For distant players the plugin runs Player Search across all locations and client languages, then checks the exact full name, home world and content ID. If prompted, right-click the matching search result within 15 seconds. The plugin waits one second after finding the matching search result before opening its menu. For both nearby and remote players, it clicks Yes only on the FC invite prompt naming the requested character. Game search limits, visibility, invite permissions and normal FC restrictions apply. The search command uses English client syntax.
- `/fcaccept` accepts a pending FC invitation on any character outside an FC. After membership is confirmed, it runs `/li fc` once. Travel requires Lifestream and an accessible FC estate. If membership takes longer than 30 seconds or you change characters, travel is cancelled.
- `/fcsettings` opens the leave permissions list. Log in as each character you want to add and select **Allow this character to leave**. Remove entries from any character.
- `/fcleave` **leaves your FC automatically** for allowed characters, including those already on the list before this update. It verifies the dialog, checks **Leave company** and clicks **Yes** without a manual confirmation. Only run it when ready to leave. The command opens the FC window if needed, selects Info automatically and waits for Leave Company to become available.

The list starts empty. Permission follows the character's content ID across name and FC changes. This only controls the plugin command. It does not block the game's own controls or prevent someone with access to settings from making changes.

## Development

Build with .NET 10 and Dalamud API 15 using `dotnet build -c Release`. Set DALAMUD_HOME to the directory containing Dalamud.dll if needed. Run `pwsh ./Test-Rules.ps1` for offline checks. The native UI paths require in-game verification after patches.
