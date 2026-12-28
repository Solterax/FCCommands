param([string]$Sqpack)
$ErrorActionPreference='Stop'
$source=Get-Content "$PSScriptRoot/BannerRules.cs" -Raw
Add-Type -TypeDefinition ("using System;" + [Environment]::NewLine + $source.Replace("internal","public"))
$t=[FCCommands.BannerRules]
if (!$t::Show(2,5,$false) -or $t::Show(1,5,$true) -or $t::Show(2,0,$false) -or !$t::Show(2,0,$true)) {throw 'filter'}
if ($t::Stacks(8,258) -ne 2 -or $t::Stacks(0,42) -ne 0 -or $t::Timer(61) -ne '1:01') {throw 'stacks or timers'}
$v=[Numerics.Vector2]
foreach ($screen in $v::new(1280,720),$v::new(1920,1080),$v::new(3840,2160)) {
    foreach ($scale in .5,1,2) {
        foreach ($anchor in $v::Zero,$v::One,$v::new(-1,5),$t::Default,$v::new(.33,.51)) {
            $half=$v::new(28,10.77)*[single](8.5*$scale)
            $c=$t::Center($anchor,$screen,$half*[single]2)
            if ($c.X -lt $half.X -or $c.Y -lt $half.Y -or $c.X -gt ($screen-$half).X -or $c.Y -gt ($screen-$half).Y) {throw 'edge clamp'}
            if ($v::Distance($c*[single]2,$t::Center($c/$screen,$screen*[single]2,$half*[single]2)) -gt .01) {throw 'position'}
        }
    }
}
[Reflection.Assembly]::LoadFrom("$env:DALAMUD_HOME/Lumina.dll")|Out-Null
[Reflection.Assembly]::LoadFrom("$env:DALAMUD_HOME/Lumina.Excel.dll")|Out-Null
$g=[Lumina.GameData]::new($Sqpack,[Lumina.LuminaOptions]::new())
try {
    $sheet=$g.Excel.GetSheet[Lumina.Excel.Sheets.Status]([Lumina.Data.Language]::English)
    foreach($id in 18,202,14) {
        $row=$sheet.GetRow($id)
        if ($row.StatusCategory -ne 2 -or !$row.Icon -or !$row.Description.ExtractText() -or ($id -eq 202 -and $row.MaxStacks -lt 2)) {throw "Invalid sample $id"}
        $row.Name.ExtractText()
    }
} finally { $g.Dispose() }
"Banner placement, scale, timers, stacks and status filters passed"
