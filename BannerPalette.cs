namespace FCCommands;

internal static partial class BannerPalette
{
    // RGBA. The dark end keeps the countdown and description readable.
    internal static BannerGradient Automatic(uint id) => Family(id) switch
    {
        "Doom"       => new(0xBE164FCF,0x1C092BEA),
        "Poison"     => new(0x82C83DBF,0x102F26E6),
        "Frost"      => new(0x85E4FFBF,0x153765E6),
        "Fire"       => new(0xFF702DBF,0x500E21E6),
        "Storm"      => new(0xCE91FFBF,0x342065E6),
        "Water"      => new(0x29B7F9BF,0x0C2A58E6),
        "Wind"       => new(0x62E9B3BF,0x0D3946E6),
        "Earth"      => new(0xD4A06DBF,0x3B2218E6),
        "Bleed"      => new(0xEF3147BF,0x4A0B1DE6),
        "Sleep"      => new(0x9E9DF9BF,0x24204CE6),
        "Charm"      => new(0xFF79B6BF,0x54173FE6),
        "Dark"       => new(0x9156DACF,0x180D2DE6),
        "Light"      => new(0xFFE59BBF,0x574224E6),
        "Heavy"      => new(0x638AB8BF,0x142447E6),
        "Bind"       => new(0x76A2AFBF,0x162937E6),
        "Stun"       => new(0xFADB44BF,0x513711E6),
        "Silence"    => new(0x8B8DD7BF,0x252742E6),
        "Mind"       => new(0xDE67E9BF,0x3E195AE6),
        "Healing"    => new(0x3CC6A3BF,0x14372FE6),
        "Vulnerable" => new(0xFF9E31BF,0x4D2415E6),
        "Weak"       => new(0xAE7282BF,0x362034E6),
        "Blast"      => new(0xFF5526CF,0x581518E6),
        "Mark"       => new(0xFF426FBF,0x541530E6),
        "Magic"      => new(0x9880FFBF,0x29184AE6),
        "Crimson"    => new(0xDA4156BF,0x411427E6),
        "Amber"      => new(0xED8E3BBF,0x452415E6),
        "Gold"       => new(0xEBCD50BF,0x483814E6),
        "Jade"       => new(0x6BBB58BF,0x16362BE6),
        "Teal"       => new(0x44CFC7BF,0x0B3543E6),
        "Blue"       => new(0x4AA9EEBF,0x172D57E6),
        "Indigo"     => new(0x657DF8BF,0x1D2249E6),
        "Violet"     => new(0xB176F9BF,0x311752E6),
        "Pink"       => new(0xEE6BCBBF,0x421435E6),
        _            => new(0x9BAABCBF,0x202B3DE6)
    };

    internal static BannerGradient Resolve(uint id,BannerGradient individual,BannerGradient shared,bool force) =>
        force ? shared.Over(Automatic(0)) : individual.Over(shared).Over(Automatic(id));
}
