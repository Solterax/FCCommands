$ErrorActionPreference = 'Stop'
$source = Get-Content (Join-Path $PSScriptRoot ExtraRules.cs) -Raw
$source += [Environment]::NewLine + @'
public static class ExtraTests
{
    public static void Check()
    {
        foreach (var key in new[]{"talk_bothhand","think","talk2","talk6","add_yes","spirit","talk_forefinger"})
            Assert(ExtraRules.Gesture("event/event_"+key),key);
        foreach (var key in new[]{"normal/walk","normal/idle","event/event_talk6_extra","facial/pose/satisfied","speak/shout_middle",""})
            Assert(!ExtraRules.Gesture(key),key);
        Assert(ExtraRules.RecentDialogue(true,1000),"same dialogue");
        Assert(!ExtraRules.RecentDialogue(false,0) && !ExtraRules.RecentDialogue(true,4001),"changed NPC or stale line");
        Assert(ExtraRules.BagIndex(0,0)==0 && ExtraRules.BagIndex(3,34)==139,"bag range");
        Assert(ExtraRules.BagIndex(4,0)<0 && ExtraRules.BagIndex(0,35)<0,"invalid bag coordinates");
        Assert(ExtraRules.SortReady(true,500,500,-1,100),"completed sort");
        Assert(!ExtraRules.SortReady(false,500,500,-1,100),"stale sort");
        Assert(!ExtraRules.SortReady(true,499,500,-1,100),"settling");
        Assert(!ExtraRules.SortReady(true,500,500,0,100) && !ExtraRules.SortReady(true,500,500,-1,99),"busy sorter");
        static void Assert(bool ok,string reason) { if(!ok) throw new Exception(reason); }
        Assert(ExtraRules.MatchesFriend(["ean","omega"],"Jean Doe","Omega"),"combined search");
        Assert(ExtraRules.MatchesFriend(["OME"],"Jean Doe","Omega"),"world search");
        Assert(!ExtraRules.MatchesFriend(["Jean","Alpha"],"Jean Doe","Omega"),"wrong world");
        Assert(ExtraRules.CoversSearch(16,87,345,44,74,19,218,156),"friend menu overlap");
        Assert(ExtraRules.CoversSearch(16,87,345,44,350,120,100,100),"submenu corner");
        Assert(!ExtraRules.CoversSearch(16,87,345,44,361,87,100,100),"adjacent menu");
        Assert(!ExtraRules.CoversSearch(16,87,345,44,74,145,218,156),"menu below");
        Assert(ExtraRules.CoversSearch(16,87,345,44,0,0,0,0),"menu sizing");
        ExtraRules.FriendRow a = new(101,2,1), b = new(202,3,2);
        Assert(!ExtraRules.FriendRowsChanged([a,b],[a,b]),"stable friend list");
        Assert(ExtraRules.FriendRowsChanged([a,b],[b,a]),"online-first reorder");
        Assert(ExtraRules.FriendRowsChanged([a,b],[a]),"removed friend");
        Assert(ExtraRules.FriendRowsChanged([a],[a with { Group=2 }]),"changed group");
        Assert(ExtraRules.FriendRowsChanged([b],[b with { World=5 }]),"changed world");
        string[] labels = ["Normal","Easy","Very Easy "];
        Assert(ExtraRules.DifficultyOffered(["Normal","Easy","Very Easy"],labels),"offered");
        Assert(!ExtraRules.DifficultyOffered(["Normal"],labels),"first attempt");
        Assert(!ExtraRules.DifficultyOffered(["Normal","Easy","Resume"],labels),"resume point");
        Assert(ExtraRules.ShopOwner(9,8,7,true),"active gil shop with indirect parent");
        Assert(!ExtraRules.ShopOwner(9,8,7,false),"unrelated owner");
        Assert(ExtraRules.ShopOwner(9,7,7,false),"direct host");
        Assert(ExtraRules.PlaybackChanged(true,0,0,[0],[0]),"initial snapshot");
        Assert(!ExtraRules.PlaybackChanged(false,0,0,[8092,604],[8092,604]),"unchanged frame");
        Assert(ExtraRules.PlaybackChanged(false,0,0,[8092,604],[4799,604]),"playback without emote");
        Assert(ExtraRules.PlaybackChanged(false,263,0,[8092],[8092]),"emote ended");
        Assert(!ExtraRules.RepeatTrace(1499,0) && ExtraRules.RepeatTrace(1500,0),"repeat throttle");
        Assert(ExtraRules.SkipBlock(true,true,false,false,true)=="scheduled cutscene","scheduler");
        Assert(ExtraRules.SkipBlock(true,false,false,false,false)=="no occupied interaction flag","missing interaction");
        const string boots = "pair of bronze sollerets";
        const string buy = "Purchase 1 pair of bronze sollerets for 268 gil?";
        Assert(ExtraRules.GilPurchase(buy,1,268,boots),"logged bronze sollerets");
        Assert(ExtraRules.GilPurchase("Purchase 999 chicken eggs for 4,995 gil?",999,5,"chicken eggs"),"logged bulk");
        Assert(!ExtraRules.GilPurchase(buy,2,134,boots) && !ExtraRules.GilPurchase(buy,1,267,boots)
            && !ExtraRules.GilPurchase(buy,1,268,"bronze ingot"),"changed quantity, price or item");
        foreach (var other in new[]{buy.Replace("gil","company credits"),buy.Replace("gil","gil (10 gil fee included)"),buy.Replace("Purchase","Sell"),"Leave company?"})
            Assert(!ExtraRules.GilPurchase(other,1,268,boots),"unrelated prompt");
        const string current = "You cannot currently equip this item. Proceed with the transaction?";
        const string alternate = "You currently cannot equip this item. Proceed with the transaction?";
        Assert(ExtraRules.TemporaryWarning(current.Replace(". ",".\n"),current,alternate),"temporary");
        Assert(ExtraRules.TemporaryWarning(alternate,current,alternate),"alternate");
        Assert(ExtraRules.TemporaryWarning(current,"","",current.Replace(". ",".\n")),"gil shop warning");
        foreach (var prompt in new[]{"","You will never be able to equip this item. Proceed with the transaction?","Purchase for gil?",current+" extra","Leave the free company?"})
            Assert(!ExtraRules.TemporaryWarning(prompt,current,alternate),"unrelated prompt");
        for (int mask=0;mask<32;mask++)
            Assert(ExtraRules.PlayerDialogue((mask&1)!=0,(mask&2)!=0,(mask&4)!=0,(mask&8)!=0,(mask&16)!=0)==(mask==23),"player scope");
        for (int mask=0;mask<32;mask++)
            Assert((ExtraRules.SkipBlock((mask&1)!=0,(mask&2)!=0,(mask&4)!=0,(mask&8)!=0,(mask&16)!=0)==null)==(mask==3),"scene guard");
    }
}
'@
Add-Type -TypeDefinition ("#nullable enable`nusing System; using System.Linq;" + [Environment]::NewLine + $source)
[FCCommands.ExtraTests]::Check()
$rows = Get-Content (Join-Path $PSScriptRoot Tweaks.cs) -Raw
foreach ($key in 'friends','transfer','banners','objectives','emotes','playerAnimations','turn','fade','easy','mismatch','purchase','shop') {
    if (!$rows.Contains('"' + $key + '" => "') -or !($rows.Contains('","' + $key + '","') -or $rows.Contains('Row("' + $key + '","'))) { throw "Missing row or hover description for $key" }
}
if ($rows -notmatch '(?s)Option\("##enable".*?Tooltip\(hint\);.*?CollapsingHeader\(title.*?Tooltip\(hint\);') { throw 'Missing hover target' }
'Friend, scene, retry, shop and hover checks passed'

# Compare display order before filtering. Every filtered subset keeps this order.
$display = foreach ($line in $rows.Split([char]10)) {
    if ($line -match 'BeginRow\("([^"]+)"') { $section=$Matches[1] }
    if ($line -match 'if \(Row\("[^"]+","([^"]+)"') { "$section|$($Matches[1])" }
    if ($line -match 'Extra\("([^"]+)","[^"]+","([^"]+)"') { "$($Matches[1])|$($Matches[2])" }
    if ($line -match 'Group\("([^"]+)",') {
        $section=$Matches[1]
        foreach ($command in [regex]::Matches($line,'"/([^"]+)"')) { "$section|$($command.Groups[1].Value)" }
    }
}
if ($display.Count -lt 22 -or ($display -join ',') -ne (($display | Sort-Object) -join ',')) {
    throw "Check alphabetical order of tweaks and commands: $display"
}
"$($display.Count) tweaks and commands in alphabetical order"
