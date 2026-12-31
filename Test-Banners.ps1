param([string]$Sqpack)
$ErrorActionPreference='Stop'
$source=Get-Content "$PSScriptRoot/BannerRules.cs" -Raw
Add-Type -TypeDefinition ("using System;" + [Environment]::NewLine + $source.Replace("internal","public"))
$t=[FCCommands.BannerRules]
if (!$t::Show(2,5,$false) -or $t::Show(1,5,$true) -or $t::Show(2,0,$false) -or !$t::Show(2,0,$true)) {throw 'filter'}
if ($t::Stacks(8,258) -ne 2 -or $t::Stacks(0,42) -ne 0 -or $t::Timer(61) -ne '1:01') {throw 'stacks or timers'}
foreach ($mode in 0,1,2) {
    $items=@(@{id=1;end=130},@{id=2;end=0},@{id=3;end=110},@{id=4;end=110},@{id=5;end=150})
    $expected=@('12345','34152','51342')[$mode]
    $sorted=$items | Sort-Object {$t::OrderKey($mode,$_.end,$_.id,$_.id)}
    if (($sorted.id -join '') -ne $expected) {throw "Banner order $mode"}
    $items[2].end=160
    $first=($items | Sort-Object {$t::OrderKey($mode,$_.end,$_.id,$_.id)} | Select-Object -First 1).id
    if ($first -ne @(1,4,3)[$mode]) {throw "Refresh and limit $mode"}
}
"Arrival, shortest, longest, ties, untimed, refresh and limit passed"
foreach ($mode in 0,1,2) {
    $rows=[Collections.Generic.List[int]]::new([int[]](3,9,1,8,2))
    $scratch=[Collections.Generic.List[int]]::new()
    $t::SortActive[int]($rows,$scratch,[Predicate[int]]{param($i) $i -lt 8},[Comparison[int]]{
        param($a,$b)
        $t::OrderKey($mode,$a,$a,$a).CompareTo($t::OrderKey($mode,$b,$b,$b))
    })
    if (($rows -join '') -ne @('19283','19283','39281')[$mode]) {throw "Fading rows moved in mode $mode"}
}
if ($t::Slot(.09) -ne 1 -or $t::Fade(.18) -ne 0 -or $t::Slot(.18) -ne 1 -or
    [Math]::Abs($t::Slot(.28)-.5) -gt .001 -or $t::Slot(.38) -ne 0) {throw 'Gap closed before fade or incomplete slide'}
"Fixed fade slots and delayed gap closure passed"
if ($t::Opacity(-1,1) -ne 0 -or $t::Opacity(0,1) -ne 0 -or $t::Opacity(50,.5) -ne .25 -or
    $t::Opacity(100,.75) -ne .75 -or $t::Opacity(101,1) -ne 1) {throw 'Banner opacity and fades'}
if ($t::GlassStrength(55,0) -ne 0 -or $t::GlassStrength(110,1) -ne 1 -or
    [Math]::Abs($t::GlassStrength(60,.5)-.3) -gt .001) {throw 'Banner blur clamp and fade'}
$duration=$t::Span(0,0,115,100)
if ($duration -ne 15 -or $t::Span(115,15,115.03,105) -ne 15 -or $t::Span(115,15,120,110) -ne 10) {throw 'initial, jitter or refresh'}
if ($t::Fraction(15,15) -ne 1 -or $t::Fraction(7.5,15) -ne .5 -or $t::Fraction(-1,15) -ne 0 -or $t::Fraction(1,0) -ne 0) {throw 'timer travel'}
if ($t::Fraction(5,15) -ge $t::Fraction(5,10) -or $t::Span(115,15,0,110) -ne 0) {throw 'independent and untimed effects'}
$v=[Numerics.Vector2]
foreach ($screen in $v::new(1280,720),$v::new(1920,1080),$v::new(3840,2160)) {
    foreach ($scale in .5,1,2) {
        foreach ($anchor in $v::Zero,$v::One,$v::new(-1,5),$t::Default,$v::new(.33,.51)) {
            $half=$v::new(28,10.77)*[single](8.5*$scale)
            $c=$t::Center($anchor,$screen,$half*[single]2)
            $size=$half*[single]2
            $saved=$t::FromCenter($anchor,$screen,$size)
            $preview=$t::Top($saved,$screen,$size)
            if ([Math]::Abs($preview.Y-($c.Y-$half.Y)) -gt .01) {throw 'Legacy top moved'}
            foreach ($rows in 1,2,3) {
                $live=$t::Top($saved,$screen,$v::new($size.X,$size.Y*$rows/3))
                if ($v::Distance($live,$preview) -gt .01) {throw 'First row shifted'}
            }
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
        $i=[int]$row.Icon
        $path='ui/icon/{0:D6}/{1:D6}.tex' -f ($i-($i%1000)),$i
        $tex=$g.GetFile[Lumina.Data.Files.TexFile]($path)
        if (!$tex.Header.Width -or !$tex.Header.Height) {throw "Missing icon $path"}
        foreach ($scale in .5,1,2) {
            $s=17*$scale
            foreach ($h in (2.2*$s),(3.24*$s)) {
                $factor=[Math]::Min(1.7*$s/$tex.Header.Width,[Math]::Min(2.2*$s,$h-.45*$s)/$tex.Header.Height)
                if (2.8*$s-$tex.Header.Width*$factor -lt 0 -or $tex.Header.Height*$factor -ge $h) {throw 'Icon outside banner'}
            }
        }
        "$($row.Name.ExtractText()) icon $i checked"
    }
} finally { $g.Dispose() }
"Banner placement, scale, timers, stacks and status filters passed"
