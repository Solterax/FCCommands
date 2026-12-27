param([Parameter(Mandatory)][string]$Sqpack,[string]$Build='bin/Release')
$ErrorActionPreference='Stop'
$d=$env:DALAMUD_HOME
[Reflection.Assembly]::LoadFrom("$d/Lumina.dll")|Out-Null
[Reflection.Assembly]::LoadFrom("$d/Lumina.Excel.dll")|Out-Null
$game=[Lumina.GameData]::new($Sqpack,[Lumina.LuminaOptions]::new())
try {
    $assembly=[Reflection.Assembly]::LoadFrom("$PSScriptRoot/$Build/FCCommands.dll")
    $rules=$assembly.GetType("FCCommands.AreaTargets")
    $flags=[Reflection.BindingFlags]'Static,NonPublic'
    $row=$rules.GetMethod('QuestRow',$flags).Invoke($null,@([uint16]5171))
    $match=$rules.GetMethod('Matches',$flags)
    $en=[Lumina.Data.Language]::English
    $quest=$game.Excel.GetSheet[Lumina.Excel.Sheets.Quest]($en).GetRow($row)
    $levels=$game.Excel.GetSheet[Lumina.Excel.Sheets.Level]($en)
    $circle=$levels.GetRow(10801460)
    $ring=$levels.GetRow(10801459)
    $id=$ring.Object.RowId
    $owner=$game.Excel.GetSheet[Lumina.Excel.Sheets.EObj]($en).GetRow($id).Data.RowId
    $name=$game.Excel.GetSheet[Lumina.Excel.Sheets.EObjName]($en).GetRow($id).Singular.ExtractText()
    if ($row -ne 70707 -or $name -ne 'heirloom ring' -or $id -ne 2014345 -or $owner -ne $row -or
        $circle.Type -ne 51 -or $circle.Object.RowId -ne 0 -or $ring.Territory.RowId -ne 1186 -or
        $circle.Territory.RowId -ne 1186) {throw 'Unexpected quest data'}
    $center=[System.Numerics.Vector3]::new($circle.X,$circle.Y,$circle.Z)
    $point=[System.Numerics.Vector3]::new($ring.X,$ring.Y,$ring.Z)
    function Test-AreaMatch([byte]$step,[uint32]$objectId,[uint32]$questId,[System.Numerics.Vector3]$position) {
        $match.Invoke($null,@($quest,$step,$objectId,$questId,$position,$center,[single]$circle.Radius))
    }
    if (!(Test-AreaMatch 1 $id $owner $point)) {throw 'Heirloom Ring missed'}
    if ((Test-AreaMatch 255 $id $owner $point) -or (Test-AreaMatch 1 2000001 70000 $point) -or
        (Test-AreaMatch 1 $id $owner ([System.Numerics.Vector3]::Zero))) {throw 'Unrelated target matched'}
    "$($quest.Name.ExtractText()) - $name matched at $point, excluded on return step and outside the area"
} finally { $game.Dispose() }
