$ErrorActionPreference = 'Stop'
$source = Get-Content (Join-Path $PSScriptRoot Rules.cs) -Raw
Add-Type -TypeDefinition ("#nullable enable`nusing System;`nusing System.Collections.Generic;`n" + $source + @"

public static class RuleTests
{
    public static void Run()
    {
        if (Rules.SearchCommand("Aaa O'brien@World","World",out var full) != "/search surname \"O'brien\" JA EN FR DE"
            || full != "Aaa O'brien") throw new Exception("surname search");
        if (Rules.SearchCommand("Abc-def Ghi","World",out _) != "/search forename \"Abc-def\" JA EN FR DE")
            throw new Exception("forename search");
        foreach (var invalid in new[] {"First", "Aaa Bbb@Other", "Ab Cd@World@World", "Ab Cd\n/echo", "Ab <t>", "Ab Cd Extra", "Ab \"Cd\"/sea"})
            if (Rules.SearchCommand(invalid, "World", out _) != null) throw new Exception(invalid);
        if (!Rules.IsTabLabel(" INFO ", "Info") || Rules.IsTabLabel("", "") ||
            Rules.IsTabLabel("Members", "Info") || Rules.IsTabLabel("Info", "Rank"))
            throw new Exception("FC Info tab selection");
        int Rank(string input) => Rules.MatchPlugin(Rules.Key(input), "Utility Belt", "FCCommands");
        if (Rank("  utility-belt ") != 2 || Rank("fccommands") != 2 ||
            Rank("\"Utility Be\"") != 1 || Rank("missing") != 0 || Rank("  ") != 0)
            throw new Exception("Plugin lookup ranking");
        if (Rules.CommandKey("li") != "/li" || Rules.CommandKey(" /li ") != "/li" ||
            Rules.CommandKey("/li fc") != null || Rules.CommandKey("/") != null ||
            Rules.CommandKey("") != null) throw new Exception("Command lookup");
        const string feed = "https://example.org/plugins/feed.json";
        if (Rules.Repository(false, true, feed) != feed ||
            Rules.Repository(false, true, "https://u:pass@example.org/plugins/feed.json?secret=abc#frag") != feed ||
            !Rules.Repository(true, false, null).StartsWith("Local") ||
            !Rules.Repository(false, false, null).StartsWith("Official") ||
            !Rules.Repository(false, true, null).Contains("unavailable"))
            throw new Exception("Repository display");
        var tuesday = new DateTime(2026, 12, 22, 8, 0, 0, DateTimeKind.Utc);
        if (Rules.Resets(tuesday.AddSeconds(-1)).Weekly != tuesday ||
            Rules.Resets(tuesday).Weekly != tuesday.AddDays(7) ||
            Rules.Resets(tuesday).Daily != tuesday.AddHours(7) ||
            Rules.Resets(tuesday.AddHours(7)).Daily != tuesday.AddHours(31) ||
            Rules.Resets(tuesday.AddDays(4)).Weekly != tuesday.AddDays(7))
            throw new Exception("Daily or weekly reset boundary");
        const string invite = "Invite  to your free company?";
        bool Confirm(string prompt) => Rules.IsInvitePrompt(prompt, "first last", invite, "Invite ");
        if (Rules.SearchDelayMs != 1000 || !Confirm("Invite First Last to your free company?")
            || Confirm("Invite First Lastname to your free company?")
            || Confirm("Invite First Last to your party?")
            || Confirm("Leave the free company?")
            || Confirm("Invite Other Player to your free company?")
            || !Rules.IsInvitePrompt("First Last in die Freie Gesellschaft einladen?", "First Last",
                " in die Freie Gesellschaft einladen?", ""))
            throw new Exception("Invite confirmation");
        const string question = "Leave the free company? Your retainer will remain on estate grounds.";
        const string label = "Leave company.";
        bool Match(params string[] values) => Rules.IsLeaveDialog(values, question, label);
        if (!Match(question.Replace("will remain","will\nremain"), label)
            || !Match("Yes", "No", "placeholder", question, "Leave\u00a0company.\u200b")
            || !Match(question, "Leave Company")
            || Match("Discharge a member?", label)
            || Match(question, "Discharge from company.")
            || Match(question, "Do not leave company.")
            || Match(label) || Match(question)
            || Rules.IsLeaveDialog(new[] { "" }, "", "")) throw new Exception("Leave dialog validation");
        for (var mask = 0; mask < 32; ++mask)
        {
            var allowed = Rules.CanConfirm(123, 8, (mask & 1) != 0 ? 123 : 456,
                (ushort)((mask & 2) != 0 ? 8 : 9), (mask & 4) != 0, (mask & 8) != 0, (mask & 16) != 0);
            if (allowed != (mask == 31)) throw new Exception("Confirmation guard " + mask);
        }
        const string purchase = "Purchase despite being unable to equip.";
        if (!Rules.ContainsText(new[]{"OK","Cancel",purchase},purchase) ||
            Rules.ContainsText(new[]{"Leave company.","OK"},purchase))
            throw new Exception("Shop checkbox label");
        if (Rules.CanConfirm(0, 0, 0, 0, true, true, true)) throw new Exception("Unarmed confirmation");
        if (Rules.Inviter("", "") != null || Rules.Inviter("","Aaa O'brien") != "Aaa O'brien"
            || Rules.Inviter("First Last", "Other Text") != "First Last") throw new Exception("Invitation name");
        var wait = new Rules.JoinWait(42, 0);
        if (wait.Poll(42, 0, 100) != Rules.JoinAction.Wait ||
            wait.Poll(42, 123, 500) != Rules.JoinAction.Wait ||
            wait.Poll(42, 123, 1999) != Rules.JoinAction.Wait ||
            wait.Poll(42, 123, 2000) != Rules.JoinAction.Travel ||
            wait.Poll(42, 124, 2100) != Rules.JoinAction.Cancel ||
            wait.Poll(42, 0, 2100) != Rules.JoinAction.Cancel ||
            wait.Poll(43, 123, 2100) != Rules.JoinAction.Cancel ||
            wait.Poll(0, 123, 2100) != Rules.JoinAction.Cancel ||
            new Rules.JoinWait(42, 0).Poll(42, 0, 30000) != Rules.JoinAction.Cancel)
            throw new Exception("Travel sequencing");
        for (int bits = 0; bits < 8; bits++)
        {
            bool result = Rules.CanGrantLeave(42, (bits & 1) != 0 ? 42UL : 0UL,
                (bits & 2) != 0, (bits & 4) != 0);
            if (result != (bits == 7)) throw new Exception("Leave permission confirmation");
        }
        if (Rules.CanGrantLeave(43, 42, true, true) || Rules.CanGrantLeave(0, 0, true, true))
            throw new Exception("Wrong character confirmation");
        var list = new Dictionary<ulong,string>();
        if (Rules.Allowed(42, list) || Rules.Allowed(42, null)) throw new Exception("default deny");
        list[42] = "Aaa Bbb@World";
        list[0] = "Invalid";
        if (!Rules.Allowed(42, list) || Rules.Allowed(43, list) || Rules.Allowed(0, list)) throw new Exception("identity");
        list.Remove(42);
        if (Rules.Allowed(42, list)) throw new Exception("revocation");
        foreach (var name in new[] {"aaa bbb", " Aaa Bbb@world ", "\"Aaa Bbb\""})
            if (!Rules.Matches(name,"Aaa Bbb","World")) throw new Exception(name);
        foreach (var name in new[] {"Aaa", "Aaa Bbb@Other", "", "Aaa Bbb Extra"})
            if (Rules.Matches(name,"Aaa Bbb","World")) throw new Exception(name);
    }
}
"@)
[FCCommands.RuleTests]::Run()
"Invitation, travel, dialog, permission, search and name checks passed"
