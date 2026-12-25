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
foreach($case in @(@('Sastasha','Baderon'),@('DNC','Shall We Dance'),@('Kirin','Kirin Fife'),@('Ocean Fishing','All the Fish in the Sea'),@('Eureka','And We Shall Call It Eureka'),@('the Dying Gasp','Shadowbringers'),@('Gold Saucer','well-heeled youth'),@('Island Sanct','Seeking Sanctuary'))){
$res=$find.Invoke($guide,@($false,$case[0]))
if(!($res.Detail -match $case[1])){throw "wrong match $case"}
$res[0].Detail
}
foreach($case in @(@('iron ingot','Workshop'),@('iron ingot','Recipe'),@("Purple Crafters’ Scrip",'Exchange'),@('Allagan Tomestone of Poetics','Exchange'),@('Kirin Fife','Mount'),@('Fire Shard','Recipe'))){
$res=$find.Invoke($guide,@($true,$case[0]))[0]
$lines=@($uses.Invoke($guide,@($res.Id)))
if(!($lines -match $case[1])){throw "missing $case"}
"$($res.Name) $($lines.Count)"
if($find.Invoke($guide,@($true,[string]$res.Id))[0].Name -ne $res.Name){throw 'ID mismatch'}
}
$g.Dispose()
