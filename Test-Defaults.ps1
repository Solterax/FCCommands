param([string]$Build = 'bin/Release')
$ErrorActionPreference = 'Stop'
[Reflection.Assembly]::LoadFrom("$env:DALAMUD_HOME/Dalamud.dll") | Out-Null
[Reflection.Assembly]::LoadFrom("$env:DALAMUD_HOME/FFXIVClientStructs.dll") | Out-Null
$asm = [Reflection.Assembly]::LoadFrom("$PSScriptRoot/$Build/FCCommands.dll")
$flags = [Reflection.BindingFlags]'Static,NonPublic'
$commands = $asm.GetType('FCCommands.Plugin').GetField('descriptions',$flags).GetValue($null)
$type = $asm.GetType('FCCommands.Config')
$factory = $type.GetMethod('ForInstall',$flags)
$fresh = $factory.Invoke($null,@($null,$commands.Keys))
$active = @($commands.Keys | Where-Object { !$fresh.Disabled.Contains($_) })
if (($active | Sort-Object) -join ',' -ne '/extracommands,/fcsettings,/utility,/utilitybelt' -or
    $fresh.FriendSearch -or $fresh.Banners -or $fresh.Objectives -or $fresh.Mismatch -or $fresh.SkipNpcPurchases -or $fresh.VeryEasy -or
    $fresh.ShowCaution -or $fresh.SkipEmote -or $fresh.SkipFade -or $fresh.SkipTurn -or
    $fresh.CopyItemName -or $fresh.BetterCommandInput -or $fresh.TrimCommandSpaces -or $fresh.ShopTools) { throw 'Unexpected first install defaults' }
$existing = [Activator]::CreateInstance($type)
$existing.ShopTools = $true
$existing.Characters.Add(42,'Example')
$loaded = $factory.Invoke($null,@($existing,$commands.Keys))
if ($loaded.Disabled.Count -or !$loaded.ShopTools -or !$loaded.Multiple -or
    $loaded.Characters[[ulong]42] -ne 'Example') { throw 'Existing choices changed' }
$existing.Multiple = $false
if ($factory.Invoke($null,@($existing,$commands.Keys)).ShopTools) { throw 'Opted-out Bulk Buy was enabled' }
[void]$fresh.Disabled.Remove('/itemuses')
$loaded = $factory.Invoke($null,@($fresh,$commands.Keys))
if ($loaded.Disabled.Contains('/itemuses') -or !$loaded.Disabled.Contains('/xlupdate')) { throw 'Selection reset' }
"Passed first install, existing settings and selective opt-in checks"
