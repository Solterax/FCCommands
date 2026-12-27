$ErrorActionPreference = 'Stop'
$source = Get-Content (Join-Path $PSScriptRoot Purchase.cs) -Raw
$source += [Environment]::NewLine + @"
public static class PurchaseTests
{
    public static void Check()
    {
        Stock stock = new(40,1000,10000);
        if (Purchase.Check(100,true,stock,10,out int top) != null || top != 60 ||
            Purchase.Check(100,false,stock,10,out int flat) != null || flat != 100 ||
            Purchase.Check(40,true,stock,10,out _) == null ||
            Purchase.Check(0,false,stock,10,out _) == null ||
            Purchase.Check(1001,false,stock,1,out _) == null ||
            Purchase.Check(999,false,stock,int.MaxValue,out _) == null) throw new Exception("Quantity");
        Offer item = new(1,2,3,4,5,1,10,999,"Bait","gil");
        Purchase p = new(item,stock,999,false,99) { Pending=0, Confirmed=false, Next=0, Deadline=0 };
        if (p.Batch != 99 || p.Cost != 9990 || !p.Matches(new(139,901,9010),99) ||
            p.Matches(new(139,901,10000),99) || p.Matches(new(40,1000,9010),99)) throw new Exception("Payment");
        p.Done = 990;
        if (p.Batch != 9) throw new Exception("Remainder");
        const string template = "Purchase   for  gil?";
        if (!Purchase.IsGilPrompt(template,"Purchase 99 baits for 1,980 gil?",1980) ||
            Purchase.IsGilPrompt(template,"Purchase 99 baits for 1,980 gil?",980) ||
            Purchase.IsGilPrompt(template,"Leave the free company?",1980) ||
            !Purchase.IsGilPrompt("  für  Gil kaufen?","99 Köder für 1.980 Gil kaufen?",1980))
            throw new Exception("Dialog");
    }
}
"@
Add-Type -TypeDefinition ("#nullable enable" + [Environment]::NewLine + "using System;" + [Environment]::NewLine + $source)
[FCCommands.PurchaseTests]::Check()
"Purchase tests passed"
