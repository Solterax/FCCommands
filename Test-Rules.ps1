$ErrorActionPreference = 'Stop'
$source = Get-Content (Join-Path $PSScriptRoot Rules.cs) -Raw
Add-Type -TypeDefinition ("#nullable enable`nusing System;`nusing System.Collections.Generic;`n" + $source + @"

public static class RuleTests
{
    public static void Run()
    {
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
"Permission and name checks passed"
