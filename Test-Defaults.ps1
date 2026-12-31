param([string]$Build = 'bin/Release')
$ErrorActionPreference = 'Stop'
[Reflection.Assembly]::LoadFrom("$env:DALAMUD_HOME/Dalamud.dll") | Out-Null
[Reflection.Assembly]::LoadFrom("$env:DALAMUD_HOME/FFXIVClientStructs.dll") | Out-Null
$asm = [Reflection.Assembly]::LoadFrom("$PSScriptRoot/$Build/FCCommands.dll")
$flags = [Reflection.BindingFlags]'Static,NonPublic'
$commands = $asm.GetType('FCCommands.Plugin').GetField('descriptions',$flags).GetValue($null)
$type = $asm.GetType('FCCommands.Config')
if ([Activator]::CreateInstance($type).RetainerTransfer) {throw 'Transfer must start disabled'}
$factory = $type.GetMethod('ForInstall',$flags)
$fresh = $factory.Invoke($null,@($null,$commands.Keys))
$show=$type.GetMethod('ShowCommand',[Reflection.BindingFlags]'Instance,NonPublic')
$legacy = [Activator]::CreateInstance($type)
foreach ($cfg in $fresh,$legacy) {
    $visible=@($commands.Keys | Where-Object { $show.Invoke($cfg,@([string]$_)) })
    if (($visible | Sort-Object) -join ',' -ne '/utility,/utilitybelt') {throw 'Installer command list'}
}
[void]$legacy.ListedCommands.Add('/resetin')
if (!$show.Invoke($legacy,@('/resetin')) -or $legacy.Disabled.Count) {throw 'Listing changed command registration'}
"Only /utility and /utilitybelt listed by default on new and existing installs"
$active = @($commands.Keys | Where-Object { !$fresh.Disabled.Contains($_) })
if (($active | Sort-Object) -join ',' -ne '/extracommands,/fcsettings,/utility,/utilitybelt' -or
    $fresh.FriendSearch -or $fresh.Banners -or $fresh.Objectives -or $fresh.Mismatch -or $fresh.SkipNpcPurchases -or $fresh.VeryEasy -or
    $fresh.ShowCaution -or $fresh.SkipPlayerAnimations -or $fresh.SkipEmote -or $fresh.SkipFade -or $fresh.SkipTurn -or
    $fresh.CopyItemName -or $fresh.BetterCommandInput -or $fresh.TrimCommandSpaces -or $fresh.ShopTools) { throw 'Unexpected first install defaults' }
if ($fresh.BannerBackgroundOpacity -ne 100 -or $fresh.BannerOpacity -ne 100 -or $fresh.BannerGlass -or $fresh.BannerBlur -ne 55 -or $fresh.BannerOrder -ne 0 -or $fresh.ForceBannerDefault -or !$fresh.BannerIcons -or $fresh.BannerGradients.Count) {throw 'Expected theme defaults'}
[Reflection.Assembly]::LoadFrom("$env:DALAMUD_HOME/Newtonsoft.Json.dll") | Out-Null
$settings = [Newtonsoft.Json.JsonConvert]::DeserializeObject('{"BannerGradients":{"":{"Start":4294967295,"End":12345},"Poison":{"Start":0,"End":null}}}', $type)
if ($settings.BannerBackgroundOpacity -ne 100 -or $settings.BannerOpacity -ne 100) {throw 'Legacy opacity default'}
$settings.BannerOpacity = 37
$settings.BannerBackgroundOpacity = 0
$json = [Newtonsoft.Json.JsonConvert]::SerializeObject($settings)
if ([Newtonsoft.Json.JsonConvert]::DeserializeObject($json,$type).BannerOpacity -ne 37) {throw 'Saved opacity'}
if ([Newtonsoft.Json.JsonConvert]::DeserializeObject($json,$type).BannerBackgroundOpacity -ne 0) {throw 'Saved background opacity'}
$saved = [Newtonsoft.Json.JsonConvert]::DeserializeObject($json,$type).BannerGradients
$gradient = $asm.GetType('FCCommands.BannerGradient')
$over = $gradient.GetMethod('Over',[Reflection.BindingFlags]'Instance,NonPublic')
$effective = $over.Invoke($saved['Poison'],@($saved['']))
if ($effective.Start -ne 0 -or $effective.End -ne 12345 -or $saved[''].Start -ne [uint32]::MaxValue) { throw 'Gradient fallback or persistence' }
foreach ($c in [uint32]0,[uint32]::MaxValue,[uint32]4278255744) {
    $rgba = $gradient.GetMethod('Colour',$flags).Invoke($null,@($c))
    if ($gradient.GetMethod('Pack',$flags).Invoke($null,@($rgba)) -ne $c) { throw 'RGBA round trip' }
}
"Gradient save, inheritance and RGBA checks passed"
$palette = $asm.GetType('FCCommands.BannerPalette')
$resolve = $palette.GetMethod('Resolve',$flags)
$auto = $palette.GetMethod('Automatic',$flags)
$blank = [Activator]::CreateInstance($gradient)
$poison = $auto.Invoke($null,@([uint32]18))
$heavy = $auto.Invoke($null,@([uint32]14))
$vuln = $auto.Invoke($null,@([uint32]202))
if ($poison.Start -eq $heavy.Start -or $heavy.Start -eq $vuln.Start) { throw 'Automatic colours' }
$forced = $resolve.Invoke($null,@([uint32]18,$saved['Poison'],$saved[''],$true))
$restored = $resolve.Invoke($null,@([uint32]18,$saved['Poison'],$saved[''],$false))
if (!$forced.Equals($saved['']) -or !$restored.Equals($effective)) {throw 'Force and restore'}
foreach ($force in $false,$true) {
    $a=$resolve.Invoke($null,@([uint32]18,$blank,$blank,$force))
    $b=$resolve.Invoke($null,@([uint32]14,$blank,$blank,$force))
    if ($a.Equals($b) -ne $force) {throw 'Force without shared colours'}
}
"Automatic, forced and restored banner gradients passed"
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
