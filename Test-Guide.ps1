param(
    [Parameter(Mandatory)][string]$Sqpack,
    [string]$DalamudDir = $env:DALAMUD_HOME
)
$d = $DalamudDir
$ErrorActionPreference='Stop'
[Reflection.Assembly]::LoadFrom("$d/Dalamud.dll") |Out-Null
[Reflection.Assembly]::LoadFrom("$d/Lumina.dll")|Out-Null
[Reflection.Assembly]::LoadFrom("$d/Lumina.Excel.dll")|Out-Null
$g=[Lumina.GameData]::new($Sqpack,[Lumina.LuminaOptions]::new())
$asm=[Reflection.Assembly]::LoadFrom("$PSScriptRoot/bin/Release/FCCommands.dll")
$guideType=$asm.GetType('FCCommands.Guide')
$flags=[Reflection.BindingFlags]'Instance,NonPublic,Public'
$guide=$guideType.GetConstructors($flags)[0].Invoke(@($g.Excel,[Threading.CancellationToken]::None))
$find=$guideType.GetMethod('Search',$flags)
$uses=$guideType.GetMethod('Uses',$flags)
foreach($case in @(@('iron ingot','Workshop'),@('iron ingot','Recipe'),@("Purple Crafters’ Scrip",'Exchange'),@('Allagan Tomestone of Poetics','Exchange'),@('Kirin Fife','Mount'),@('Fire Shard','Recipe'))){
$res=$find.Invoke($guide,@($case[0]))[0]
$lines=@($uses.Invoke($guide,@($res.Id)))
if(!($lines -match $case[1])){throw "missing $case"}
"$($res.Name) $($lines.Count)"
if($find.Invoke($guide,@([string]$res.Id))[0].Name -ne $res.Name){throw 'ID mismatch'}
}
$g.Dispose()
