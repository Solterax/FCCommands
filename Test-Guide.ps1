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
$guide=$guideType.GetConstructors($flags)[0].Invoke(@($g,[Threading.CancellationToken]::None))
$find=$guideType.GetMethod('Search',$flags)
$uses=$guideType.GetMethod('Uses',$flags)
foreach($case in @(@('iron ingot','Workshop'),@('iron ingot','Recipe'),@("Purple Crafters’ Scrip",'Exchange'),@('Allagan Tomestone of Poetics','Exchange'),@('Kirin Fife','Mount'),@('Fire Shard','Recipe'))){
$res=$find.Invoke($guide,@($case[0]))[0]
$lines=@($uses.Invoke($guide,@($res.Id)))
if(!($lines -match $case[1])){throw "missing $case"}
"$($res.Name) $($lines.Count)"
if($find.Invoke($guide,@([string]$res.Id))[0].Name -ne $res.Name){throw 'ID mismatch'}
}
$destinations=$guideType.GetMethod('Traders',$flags)
foreach($case in @(@("Darksteel Ingot","Talan","Mor Dhona"),@("Allagan Tomestone of Poetics","Auriana","Mor Dhona"),@("Skybuilders' Scrip","Enie","The Firmament"),@("Bicolor Gemstone","Siulmet","Lakeland"))){
    $hit=$find.Invoke($guide,@($case[0]))[0]
    $rows=@($uses.Invoke($guide,@($hit.Id)))
    $places=@(foreach($row in $rows){$destinations.Invoke($guide,@([string]$row))})
    $target=$places | Where-Object { $_.Name -eq $case[1] -and $_.Zone -eq $case[2] } | Select-Object -First 1
    if(!$target -or !$target.MapId -or !$target.Territory -or !$target.Position){throw "Missing merchant for $case"}
    "$($case[0]) -> $($target.Name) $($target.Zone) $($target.Coordinates)"
}
if($destinations.Invoke($guide,@('Recipe · unknown')).Length){throw "Invalid merchant"}
$g.Dispose()
