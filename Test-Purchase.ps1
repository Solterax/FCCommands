param([string]$Sqpack)
$ErrorActionPreference = 'Stop'
$source = Get-Content (Join-Path $PSScriptRoot Purchase.cs) -Raw
$source += [Environment]::NewLine + @"
public static class PurchaseTests
{
    public static void Check()
    {
        if (Purchase.NativeLimit(99,999,false) != 999 || Purchase.NativeLimit(99,9999,false) != 999 ||
            Purchase.NativeLimit(99,150,false) != 150 || Purchase.NativeLimit(99,99,false) != 99 ||
            Purchase.NativeLimit(20,999,false) != 20 || Purchase.NativeLimit(99,999,true) != 99 ||
            Purchase.NativeLimit(999,999,false) != 999) throw new Exception("Native quantity");
        // The shop renders the price first, then sets the numeric input's cap.
        // Recreate that clamp for typing, repeated redraws and button steps.
        foreach (int typed in new[]{1,98,99,100,123,998,999})
        {
            int value = typed;
            for (int pass=0; pass<10; pass++)
            {
                int maximum = Purchase.RefreshLimit(99,999,4751,4751);
                value = Math.Min(value,maximum);
                if (value != typed || value*4 != typed*4) throw new Exception("Shop redraw changed quantity");
            }
            if (Math.Min(value+1,Purchase.RefreshLimit(99,999,4751,4751)) != Math.Min(999,typed+1) ||
                Math.Max(value-1,1) != Math.Max(typed-1,1)) throw new Exception("Button step");
        }
        if (Purchase.RefreshLimit(99,999,4751,123) != 99 || Purchase.RefreshLimit(99,999,0,0) != 99 ||
            Purchase.RefreshLimit(50,999,4751,4751) != 50 || Purchase.RefreshLimit(99,150,4751,4751) != 150 ||
            Purchase.RefreshLimit(99,1000,4751,4751) != 99) throw new Exception("Unrelated limits");
        if (Purchase.TankLimit(10155,99,11078043,100) != 999 ||
            Purchase.TankLimit(10155,99,99900,100) != 999 ||
            Purchase.TankLimit(10155,99,99899,100) != 998 ||
            Purchase.TankLimit(10155,99,9999,100) != 99 ||
            Purchase.TankLimit(10155,99,1000,0) != 0 ||
            Purchase.TankLimit(10155,50,99900,100) != 0 ||
            Purchase.TankLimit(10155,-1,99900,100) != 0 ||
            Purchase.TankLimit(4751,99,99900,100) != 0) throw new Exception("Workshop limits");
        Purchase tanks = new(new Offer(1,10155,100,"Ceruleum Tank"),new Stock(1512,11078043),999,30000);
        if (tanks.Cost != 99900 || !tanks.Matches(new(2511,10978143)) ||
            tanks.Matches(new(2511,11078043)) || tanks.Matches(new(1512,10978143))) throw new Exception("FC accounting");
        Purchase p = new(new Offer(1,5,10,"Bait"),new Stock(40,10000),999,30000);
        if (p.Cost != 9990 || !p.Matches(new(1039,10)) ||
            p.Matches(new(1039,10000)) || p.Matches(new(40,10))) throw new Exception("Payment");
    }
}
"@
Add-Type -TypeDefinition ("#nullable enable" + [Environment]::NewLine + "using System;" + [Environment]::NewLine + $source)
[FCCommands.PurchaseTests]::Check()
"Purchase tests passed"

if ($Sqpack) {
    $d = $env:DALAMUD_HOME
    [Reflection.Assembly]::LoadFrom("$d/Lumina.dll") | Out-Null
    [Reflection.Assembly]::LoadFrom("$d/Lumina.Excel.dll") | Out-Null
    $game = [Lumina.GameData]::new($Sqpack,[Lumina.LuminaOptions]::new())
    try {
        $shop = $game.GetFile[Lumina.Data.Files.UldFile]('ui/uld/Shop.uld')
        $list = $shop.WidgetData.Nodes | Where-Object NodeId -eq 16
        $listData = $shop.Components | Where-Object Id -eq $list.NodeType
        $renderer = $shop.Components | Where-Object Id -eq ($listData.Nodes | Where-Object NodeId -eq 5).NodeType
        $box = $renderer.Nodes | Where-Object NodeId -eq 4
        $numeric = $shop.Components | Where-Object Id -eq $box.NodeType
        if ($numeric.Type -ne 'NumericInput' -or $box.Node.ComponentNodeData.Max -ne 99 -or
            $box.W -ne 70 -or $box.X -ne 277 -or ($renderer.Nodes | Where-Object NodeId -eq 3).W -ne 250) {
            throw 'Unexpected gil shop quantity layout'
        }
        $text = $numeric.Nodes | Where-Object NodeId -eq 5
        $plus = $numeric.Nodes | Where-Object NodeId -eq 7
        $minus = $numeric.Nodes | Where-Object NodeId -eq 6
        $hit = $numeric.Nodes | Where-Object NodeId -eq 9
        $source = Get-Content (Join-Path $PSScriptRoot NativeShop.cs) -Raw
        $extra = [int]([regex]::Match($source,'const int Extra = ([0-9]+)').Groups[1].Value)
        $delta = $box.W - ($numeric.Nodes | Where-Object NodeId -eq 1).W
        if ($text.NodeType -ne 3 -or $hit.NodeType -ne 8 -or $text.W + $delta + $extra -lt 36 -or
            $text.X + $text.W -gt $plus.X -or $plus.X -ge $minus.X -or $box.X - $extra -le 27) {
            throw 'Unexpected three-digit input layout'
        }
        "Three-digit text area: $($text.W+$delta+$extra) layout units"
        if ($box.Node.ComponentNodeData.Add -ne 1 -or $box.Clip -or
            $source -notmatch 'new uint\[\] \{ 4, 5, 8, 9 \}' -or
            $source -match 'field->Set(Width|XFloat)|input->Data.Add\s*=') {
            throw 'Native step or button layout changed'
        }
        $firstButton = [Math]::Min([int]$plus.X,[int]$minus.X) + $delta
        $hitLeft = $hit.X - $extra
        $hitRight = $hitLeft + [Math]::Min([int]($hit.W+$delta+$extra),[int]($firstButton-$hitLeft))
        foreach ($button in $plus,$minus) {
            $buttonLayout = $shop.Components | Where-Object Id -eq $button.NodeType
            $collision = $buttonLayout.Nodes | Where-Object NodeType -eq 8
            if (!$collision -or $hitRight -gt ($button.X+$delta+$collision.X) -or $collision.W -le 0) {
                throw 'Number entry overlaps a native button'
            }
        }
        if ($hitRight -lt ($text.X+$text.W+$delta) -or $hitLeft -gt ($text.X-$extra)) {
            throw 'Number entry no longer covers the digits'
        }
        "Native + and - targets clear of numeric input, step size 1"
        $item = $game.Excel.GetSheet[Lumina.Excel.Sheets.Item]([Lumina.Data.Language]::English).GetRow(4751)
        if ($item.Name.ExtractText() -ne 'Mineral Water' -or $item.StackSize -ne 999 -or $item.IsUnique -or
            $item.IsCollectable -or $item.PriceMid * 999 -ne 3996) { throw 'Mineral Water data changed' }
        "Shop.uld quantity layout and Mineral Water data passed"
        $tank = $game.Excel.GetSheet[Lumina.Excel.Sheets.Item]([Lumina.Data.Language]::English).GetRow(10155)
        $ui = $game.Repositories['ffxiv'].Categories[[byte]6][0]
        $entry = $ui.IndexHashTableEntries[[uint64]12109127352557622203UL]
        $fc = $ui.GetFile[Lumina.Data.Files.UldFile]($entry.DataFileId,$entry.Offset)
        $fcList = $fc.WidgetData.Nodes | Where-Object NodeId -eq 27
        $numeric = $fc.Components | Where-Object Type -eq NumericInput
        $row = $fc.Components | Where-Object { $_.Type -eq 'ListItem' -and ($_.Nodes | Where-Object NodeId -eq 5).NodeType -eq $numeric.Id }
        $rank = $row.Nodes | Where-Object NodeId -eq 4
        $field = $row.Nodes | Where-Object NodeId -eq 5
        if ($tank.StackSize -ne 999 -or $tank.Name.ExtractText() -ne 'Ceruleum Tank' -or
            ($fc.Components | Where-Object Id -eq $fcList.NodeType).Type -ne 'List' -or
            $field.W -ne 70 -or $field.X -ne 260 -or $rank.X -ne 224 -or
            ($numeric.Nodes | Where-Object NodeId -eq 5).W -ne 62) { throw 'Workshop layout changed' }
        "Credit Exchange quantity field, rank and Ceruleum Tank data passed"
    } finally { $game.Dispose() }
}
