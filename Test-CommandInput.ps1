$ErrorActionPreference = 'Stop'
$source = Get-Content (Join-Path $PSScriptRoot CommandInput.cs) -Raw
$source += [Environment]::NewLine + @"
public static class InputTests
{
    public static void Check()
    {
        string[] native = ["/say","/s","/tell","/ac","/wave","/p"];
        string[] plugins = ["/utility","/xlplugins","/fcinvite","/MyPlugin","/Case","/case"];
        byte[]? Fix(byte[] raw,bool trim) => CommandInput.Correct(raw,trim,native,plugins);
        void Test(string input,string? expected=null,bool trim=false)
        {
            var bytes = Fix(Encoding.UTF8.GetBytes(input),trim);
            string? got = bytes == null ? null : Encoding.UTF8.GetString(bytes);
            if (got != expected) throw new Exception(input+" => "+got);
        }
        Test("/UTILITY","/utility");
        Test("/UtILitY","/utility");
        Test("/utility");
        Test("/ＵTiＬｉＴY　Keep Case","/utility Keep Case");
        Test("/XlPlugins","/xlplugins");
        Test("/FcInvite First Last","/fcinvite First Last");
        Test("／utility","/utility");
        Test("／ＵＴＩＬＩＴＹ","/utility");
        Test("/MYPLUGIN　ＡＢＣ  Test","/MyPlugin ＡＢＣ  Test");
        Test(" /S  HELLO");
        Test(" 　／Ｓ  HELLO","/s  HELLO",true);
        Test("/ＡＣ Sprint","/ac Sprint");
        Test("/TELL First Last@World /UTILITY","/tell First Last@World /UTILITY");
        Test("/say Hi"); Test("/CASE"); Test("/Case"); Test("/utiltiy"); Test("/"); Test("//s");
        Test("Hello /UTILITY",null,true); Test("   ",null,true); Test(""); Test("　Hello",null,true);
        byte[] payload = [2,39,4,255,1,3];
        byte[] link = [.."/P "u8,..payload];
        if (!Fix(link,false)!.SequenceEqual(new byte[]{47,112,32}.Concat(payload))) throw new Exception("Changed link");
    }
}
"@
Add-Type -TypeDefinition ("#nullable enable`nusing System; using System.Collections.Generic; using System.Linq;`n" + $source)
[FCCommands.InputTests]::Check()
'Command input checks passed'
