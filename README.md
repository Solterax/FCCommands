# Utility Belt

Install **Utility Belt** from [Solterax's Dalamud repository](https://raw.githubusercontent.com/Solterax/DalamudPlugins/main/pluginmaster.json).

Extra Commands and FC Commands update in place. The internal ID stays FCCommands to preserve your settings, activity history and leave permissions.

## Tweaks

Open `/utility`, `/utilitybelt` or the Dalamud settings gear. Search all tweaks or browse **All**, **Enabled** and the category tabs. Hover over a command or its checkbox for a short description. Check a row to register it and expand its title to change settings. New installations start with all tweaks off. Updates preserve saved choices, including leave permissions. Disabling a command releases its name immediately. The original `/extracommands` and `/fcsettings` shortcuts stay available.

## Retainer Transfer

Disable the standalone Retainer Transfer in `/xlplugins`, then enable **Game > Retainer Transfer** in `/utility`. Utility Belt hides its controls while the standalone plugin is loaded. On first enable it imports the standalone crystal preference when available.

Open **Entrust or withdraw items** in either retainer layout. Ctrl-click **Deposit all** to sort your bags using the game sorter, then deposit in display order. When there are no pending sort conditions, Utility Belt requests ascending item ID. If the sort cannot be confirmed within eight seconds the deposit stops. Ctrl-click **Withdraw all** to move items the other way without sorting. **Include crystals** applies to both directions.

Click **Pause** to stop issuing moves. A submitted move can still finish. Ctrl-click again to start from the current inventory. Only the four main bag pages, seven retainer pages and optional crystals are included. Closing the window or changing retainers stops the run. Stacks that cannot fit remain in place.

## Social and game tweaks

- **Social** includes the Free Company commands. Friends List Search adds a search field beside the open Friends List. Combine parts of a character name and home world, such as `Keen Omega`. The filter follows list refreshes and online-first sorting. Clear the field or close the list to reset it.
- **Game > Highlight Quest Objectives** shows nearby active quest markers. Choose a range, names, distance and tracked-only filtering. In search areas, a ring and arrow mark loaded, targetable quest objects. The area marker remains when no matching object is available.
- **Game > Very Easy Solo Quest Battles** selects Very Easy once when the game presents all three options. Choose a different difficulty if desired and press Proceed yourself.
- **NPC shops > Skip NPC Purchase Confirmations** is off by default. It clicks OK for English gil purchase prompts matching the active NPC shop item, quantity and total, including Bulk Buy. It works independently of mismatch warnings.
- **NPC shops > Skip Job and Level Mismatch Warnings** checks the purchase box when shown and confirms temporary equipment warnings. This can spend currency. Permanent restrictions remain visible.
- **Game > Skip Player Animations in NPC Dialogue** skips recognised local player gestures, emote waits and turn and gaze waits during ordinary NPC interactions. Reveal it in Settings > Advanced. It excludes other players, combat, movement, fades and cinematics. With scene tweaks active, search XIVLauncher's dalamud.log for `Dialogue trace`, `Dialogue wait` and `Dialogue skip`. Traces compare changes in local player and NPC emotes and timeline slots with the scene task queue and wait decisions. A selected NPC is labelled separately when the scene NPC cannot be resolved. Repeated decisions are throttled and traces stop after 96 detail lines per interaction. A frame sample can miss brief events.
- **Game > Skip NPC Emotes** skips recognised NPC gestures and emote waits during ordinary interactions. Gesture playback and action waits require recent ordinary dialogue with the same NPC. If the scene target is missing, the NPC selected during Talk must still match. General timers such as WaitForTime are preserved even when a gesture is suppressed. It leaves cinematics and player emotes alone.
- **Settings > Advanced** reveals two optional Game tweaks for NPC fade waits and turn or gaze waits. Hiding them disables both. They can cause overlapping dialogue. Switch them off if an interaction stalls.

## Copy Item Name

Enable **Copy Item Name** under **Game** in `/utility`. Right-click an inventory item and choose **Copy Item Name** to copy plain text in the client language. This also works in supported chat, crafting, gathering, shop and market menus when the item can be identified. **Confirm copies in chat** is optional. Item Uses can stay disabled.

## Better Command Input

Open `/utility` and select **Game > Better Command Input**. This optional tweak recognizes game commands, short aliases and registered Dalamud commands. For example, `／ＵＴＩＬＩＴＹ` opens settings and `/FcInvite First Last` becomes `/fcinvite First Last` when that command is enabled. Arguments, including item links, are preserved. Unknown commands and ambiguous case matches pass through unchanged.

**Remove leading spaces before commands** is off by default. Enabling it makes recognized commands after ordinary or full-width spaces execute as commands. All existing command permissions still apply.

## Debuff Banners

In `/utility` open Game and expand Debuff Banners. Choose Position banners to drag a sample group, even when disabled. Default returns the examples to the right of centre. Lock position anchors the top of the first example. Further banners stack below it. Rows that do not fit below the anchor stay hidden. The game’s status icon appears before each debuff name. Turn off **Show debuff icons** to hide it. The bottom sparkle moves right to left as each timer runs down. The line starts full when a debuff is first seen or refreshed. Untimed effects have no moving timer. Live banners ignore clicks and leave the native HUD intact. Order defaults to arrival order. Choose Shortest first or Longest first to sort by remaining time before the banner limit is applied. Untimed effects appear last in either timed mode.

Debuffs start with automatic colours based on their effect or icon. **Force all debuffs to use my default** applies the saved All banners gradient everywhere, using slate for unset colours. Switch it off to restore individual gradients. No overrides are deleted.

Adjust **Overall opacity (%)** from 0 to 100 in settings or Position banners. This fades the whole banner without changing the saved gradient. **Background opacity (%)** further fades only the gradient and frosted glass. Set it to zero for a clear background with visible text, icons and timers. Lock position saves both values.

Enable **Frosted glass background** to blur the scene behind each banner. Adjust **Blur strength (%)** and use **Position banners** to preview the effect. Glass softens the gradient without changing saved colours. It is off by default and can increase GPU usage.

Under **Banner gradients**, choose **All banners** or search for a debuff. Start controls the left colour and End controls the right. Each supports opacity. Preview the result and select **Save gradient** before switching selections. Individual colours override the shared gradient. Reset one end to inherit it, or use Default and save to clear both overrides. Effects sharing the same display name use the same gradient.

## NPC shops

Open **NPC shops** in `/utility` and enable **Bulk Buy**. Enter up to 999 directly in an eligible gil shop's quantity box. Use the native + and - buttons to adjust the quantity by one. Check the quantity and cost before selecting the item if you enabled automatic purchase confirmations. For example, 999 Mineral Water at 4 gil each costs 3,996 gil. No shopping overlay opens.

The tweak expands a standard 99 limit up to the item stack size or 999, whichever is smaller. It leaves lower limits, unique items, buyback, selling, special exchange windows and the Market Board alone. Disabling it restores the original quantity controls.

## Game lookups

- `/resetin` prints countdowns and local times for the standard daily reset at 15:00 UTC and Tuesday weekly reset at 08:00 UTC. Individual activities may have other timers. See [reset schedules](https://ffxiv.consolegameswiki.com/wiki/Reset).
- `/itemuses Iron Ingot` shows recipes, company workshop totals, special-shop exchanges and supported direct uses. Item IDs also work. Right-click an inventory item and choose **Item Uses** to look up its base item directly. Choose **Map** beside an exchange to flag the trader on the in-game map. Expand **other traders** for alternative locations. Filter by NPC, zone, result or category, or tick **Maps only** to hide entries without a known location. The shop data can include limited or historical offers. Check availability and additional requirements in game.
- Open `/utility` and select **Settings** for **Performance** and **Appearance**. Preview, save or share themes and review session and all-time searches, item views and map opens. Totals are stored locally across characters. Ctrl-click to reset the session while keeping all-time totals.

The first lookup builds an in-memory index from local English game data on a background thread. No lookup is sent to a website. Partial names work.

## Plugin lookup

- `/xlfind Simple Tweaks` opens settings, or the main window if the plugin has no separate settings.
- `/xlpluginversion Lifestream` prints the installed version and whether the plugin is loaded.

- `/xlwhich /li` identifies the plugin that registered the command. The leading slash on the lookup argument is optional. This never runs the command.
- `/xlcommands Lifestream` lists all currently registered commands and aliases for that plugin, including hidden registrations.
- `/xlrepo Lifestream` shows the installation feed, omitting URL credentials, query strings and fragments. Official and development plugins are identified by source type.

Command ownership depends on Dalamud 15 internal registration metadata. Built-in game commands are outside this registry.

Plugin name lookups match installed plugin names and internal IDs. Exact matches win. A partial name with several matches lists up to ten choices.

## Plugin updates

- `/xlcheck` refreshes repositories and lists eligible updates without installing.
- `/xlupdate` immediately installs eligible updates, including third-party plugins, and reports results in chat.

These commands use [Solterax XL Update](https://github.com/Solterax/XLUpdate/tree/a2767c5). Use one provider at a time. If either command is already registered, disable the Update Plugins tweak or standalone XL Update and select **Conflict · retry** beside the affected command. No other plugin is required.

The updater respects Dalamud's manual update setting for disabled plugins. It skips development plugins, pending deletions and Utility Belt itself. Update Utility Belt through `/xlplugins`. Avoid running concurrent updates across clients. If Dalamud changes its internal update API, use the built-in installer.

## Social - Free Company


- `/fcinvite First Last` invites an online character on your home world. You can append `@HomeWorld`. For distant players the plugin runs Player Search across all locations and client languages, then checks the exact full name, home world and content ID. If prompted, right-click the matching search result within 15 seconds. The plugin waits one second by default after finding the matching search result before opening its menu. For both nearby and remote players, it clicks Yes only on the FC invite prompt naming the requested character. Game search limits, visibility, invite permissions and normal FC restrictions apply. The search command uses English client syntax.
- `/fcaccept` accepts a pending FC invitation on any character outside an FC. After membership is confirmed, it runs `/li fc` once. Travel requires Lifestream and an accessible FC estate. If membership takes longer than 30 seconds or you change characters, travel is cancelled.
- `/fcsettings` opens the leave permissions list. Log in as each character you want to add and tick **Allow this character to leave**, then hold **Ctrl** and click **Confirm leave permission**. The checkbox alone grants nothing. Closing settings or switching character clears the pending choice. Remove entries from any character.
- `/fcleave` **leaves your FC automatically** for allowed characters, including those already on the list before this update. It verifies the dialog, checks **Leave company** and clicks **Yes** without a manual confirmation. Only run it when ready to leave. The command opens the FC window if needed, selects Info automatically and waits for Leave Company to become available.

The list starts empty. Permission follows the character's content ID across name and FC changes. This only controls the plugin command. It does not block the game's own controls or prevent someone with access to settings from making changes.

## Development

Build with .NET 10 and Dalamud API 15 using `dotnet build -c Release`. Set DALAMUD_HOME to the directory containing Dalamud.dll if needed. Run `pwsh ./Test-Rules.ps1` for offline checks. The native UI paths require in-game verification after patches.
