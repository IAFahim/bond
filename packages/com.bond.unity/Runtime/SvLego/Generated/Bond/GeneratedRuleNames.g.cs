using System;
using System.Text;
using Bond;

namespace Bond.Lego
{
    public unsafe struct GeneratedRuleNames : IRuleNames
    {
        public int NameOf(NameKind kind, uint id, Span<byte> destination)
        {
            string name = null;
            switch (kind)
            {
                case NameKind.Event:
                    switch (id)
                    {
                        case 1216: name = "Stunned"; break;
                        case 1217: name = "Dead"; break;
                        case 1218: name = "LowHealth"; break;
                    }
                    break;
                case NameKind.Input:
                    switch (id)
                    {
                        case 0: name = "HitButton"; break;
                        case 1: name = "JumpButton"; break;
                    }
                    break;
                case NameKind.Clip:
                    switch (id)
                    {
                        case 1: name = "IntroClip"; break;
                        case 2: name = "LoopClip"; break;
                    }
                    break;
                case NameKind.Area:
                    switch (id)
                    {
                        case 0: name = "FireZone"; break;
                    }
                    break;
                case NameKind.Lane:
                    switch (id)
                    {
                        case 0: name = "MaxHealth"; break;
                        case 1: name = "Power"; break;
                        case 2: name = "MaxJumps"; break;
                        case 3: name = "RegenRate"; break;
                        case 4: name = "ThornsRate"; break;
                        case 5: name = "ConvertRate"; break;
                        case 6: name = "LifestealRate"; break;
                        case 7: name = "Strength"; break;
                        case 43: name = "RageBonus"; break;
                        case 8: name = "Health"; break;
                        case 9: name = "Kind"; break;
                        case 10: name = "Owner"; break;
                        case 11: name = "PoisonTicks"; break;
                        case 12: name = "RegenCard"; break;
                        case 13: name = "Shield"; break;
                        case 14: name = "Lifesteal"; break;
                        case 15: name = "Thorns"; break;
                        case 16: name = "ImmuneCharges"; break;
                        case 17: name = "ImmuneMask"; break;
                        case 18: name = "KindMask"; break;
                        case 19: name = "StunTicks"; break;
                        case 20: name = "Moves"; break;
                        case 21: name = "Jumps"; break;
                        case 22: name = "JumpsDone"; break;
                        case 23: name = "Cooldown"; break;
                        case 24: name = "Casts"; break;
                        case 25: name = "HitStreak"; break;
                        case 26: name = "CritCard"; break;
                        case 27: name = "Execute"; break;
                        case 28: name = "ReviveCharges"; break;
                        case 29: name = "Converter"; break;
                        case 30: name = "FireTaken"; break;
                        case 31: name = "RageStacks"; break;
                        case 32: name = "SnapPower"; break;
                        case 33: name = "HealPerHit"; break;
                        case 34: name = "OwnerOnlyHeal"; break;
                        case 35: name = "SniperWard"; break;
                        case 36: name = "Leech"; break;
                        case 37: name = "CoreTraining"; break;
                        case 40: name = "LeapsDone"; break;
                        case 41: name = "Fury"; break;
                        case 42: name = "CritRoll"; break;
                    }
                    break;
                case NameKind.Verb:
                    switch (id)
                    {
                        case 0: name = "hit"; break;
                        case 1: name = "heal"; break;
                        case 2: name = "fire_hit"; break;
                        case 3: name = "boost_power"; break;
                        case 4: name = "stun"; break;
                        case 5: name = "play_tl"; break;
                        case 6: name = "place_aura"; break;
                        case 7: name = "play_motion"; break;
                        case 8: name = "revoke_power"; break;
                        case 9: name = "undo"; break;
                        case 10: name = "revoke_all"; break;
                        case 11: name = "arm_reactor"; break;
                        case 12: name = "stop_tl"; break;
                        case 13: name = "stop_motion"; break;
                        case 14: name = "remove_aura"; break;
                        case 15: name = "move_aura"; break;
                        case 16: name = "set_aura_gain"; break;
                        case 17: name = "launch"; break;
                        case 18: name = "shove"; break;
                        case 19: name = "phase"; break;
                        case 20: name = "slow_time"; break;
                        case 21: name = "teleport"; break;
                        case 22: name = "pause_tl"; break;
                        case 23: name = "resume_tl"; break;
                        case 24: name = "reverse_tl"; break;
                        case 25: name = "seek_tl"; break;
                    }
                    break;
                case NameKind.Template:
                    switch (id)
                    {
                        case 1: name = "dummy"; break;
                        case 2: name = "sniper"; break;
                        case 3: name = "rifleman"; break;
                        case 4: name = "beast"; break;
                        case 5: name = "regen_low"; break;
                        case 6: name = "regen_full"; break;
                        case 7: name = "shielded"; break;
                        case 8: name = "vampire"; break;
                        case 9: name = "thorny"; break;
                        case 10: name = "ward_charges"; break;
                        case 11: name = "masked"; break;
                        case 12: name = "jumper"; break;
                        case 13: name = "caster"; break;
                        case 14: name = "crit_target"; break;
                        case 15: name = "executioner"; break;
                        case 16: name = "weakened"; break;
                        case 17: name = "phoenix"; break;
                        case 18: name = "converter"; break;
                        case 19: name = "converter_fireproof"; break;
                        case 20: name = "tank"; break;
                        case 21: name = "alchemist"; break;
                        case 22: name = "trained"; break;
                        case 23: name = "player_half"; break;
                        case 24: name = "hand"; break;
                        case 25: name = "pet"; break;
                        case 26: name = "bloodmage"; break;
                        case 27: name = "worked_example_player"; break;
                        case 28: name = "bloodmage_warded"; break;
                        case 29: name = "lucky"; break;
                    }
                    break;
                case NameKind.Touch:
                    switch (id)
                    {
                        case 0: name = "Ground"; break;
                    }
                    break;
                case NameKind.Trigger:
                    switch (id)
                    {
                        case 0: name = "Pad"; break;
                    }
                    break;
            }
            if (name == null) return -1;
            if (Encoding.UTF8.GetByteCount(name) > destination.Length) return -2;
            return Encoding.UTF8.GetBytes(name, destination);
        }

        public bool Find(NameKind kind, ReadOnlySpan<byte> name, out uint id)
        {
            if (name.IsEmpty) { id = 0u; return false; }
            ulong h;
            fixed (byte* p = name) h = Hash64.Bytes(p, name.Length, Hash64.Offset);
            switch (kind)
            {
                case NameKind.Event:
                    switch (h)
                    {
                        case 0xF4BD33955F5EF284UL: id = 1216u; return true;
                        case 0xD049237343C44E47UL: id = 1217u; return true;
                        case 0x939D30600A137173UL: id = 1218u; return true;
                    }
                    break;
                case NameKind.Input:
                    switch (h)
                    {
                        case 0x241586281F834CD2UL: id = 0u; return true;
                        case 0x23FD4D42EC327D59UL: id = 1u; return true;
                    }
                    break;
                case NameKind.Clip:
                    switch (h)
                    {
                        case 0x0819336A9F581B0FUL: id = 1u; return true;
                        case 0xDE1747066948D38DUL: id = 2u; return true;
                    }
                    break;
                case NameKind.Area:
                    switch (h)
                    {
                        case 0x4355DFDCED562C13UL: id = 0u; return true;
                    }
                    break;
                case NameKind.Lane:
                    switch (h)
                    {
                        case 0xBB263A876FE46B5BUL: id = 0u; return true;
                        case 0x053EB89714FE5C46UL: id = 1u; return true;
                        case 0x6B76FBEF9C6A8A26UL: id = 2u; return true;
                        case 0x590DDD8577CBB6E8UL: id = 3u; return true;
                        case 0xF55790997B43CAC9UL: id = 4u; return true;
                        case 0x9C92CA8574584FFAUL: id = 5u; return true;
                        case 0xCB5188092E8DA500UL: id = 6u; return true;
                        case 0x82C21ACDBCD6E830UL: id = 7u; return true;
                        case 0xD700FBEF09116803UL: id = 43u; return true;
                        case 0xBAF0A7C417E388AFUL: id = 8u; return true;
                        case 0x70AF97DE3AD8FB23UL: id = 9u; return true;
                        case 0xB971DEBC37BF0B54UL: id = 10u; return true;
                        case 0x3A207FA38C41B861UL: id = 11u; return true;
                        case 0x67C2710F791FAF10UL: id = 12u; return true;
                        case 0x516FA640D794DED0UL: id = 13u; return true;
                        case 0x279D3FA6F3B9A3B2UL: id = 14u; return true;
                        case 0xE994DDBC593F46E3UL: id = 15u; return true;
                        case 0x2C0C14A9FC5DB1D1UL: id = 16u; return true;
                        case 0x85AE20267B7EC2ECUL: id = 17u; return true;
                        case 0x243A56E7DD6B07D7UL: id = 18u; return true;
                        case 0x43C9FD52F8675D71UL: id = 19u; return true;
                        case 0xE386D7F96B1AE085UL: id = 20u; return true;
                        case 0x67DDA0932D40183AUL: id = 21u; return true;
                        case 0x01442308D753C502UL: id = 22u; return true;
                        case 0x8B59DB90BE866528UL: id = 23u; return true;
                        case 0x651C6AA175499C07UL: id = 24u; return true;
                        case 0xB96E755ACC4D1980UL: id = 25u; return true;
                        case 0x534A464CF5A07547UL: id = 26u; return true;
                        case 0xC4FDECCF14BE5378UL: id = 27u; return true;
                        case 0x5577B77A8AB2961DUL: id = 28u; return true;
                        case 0x0E9F57DA888C252FUL: id = 29u; return true;
                        case 0x66D37C20CD053F6CUL: id = 30u; return true;
                        case 0xACCB68ACA7169665UL: id = 31u; return true;
                        case 0xEE4251DE28944E1EUL: id = 32u; return true;
                        case 0x016D8008569AFF2BUL: id = 33u; return true;
                        case 0xC99BF907D7BD55B0UL: id = 34u; return true;
                        case 0xF542C94C3F6F4638UL: id = 35u; return true;
                        case 0x3AD6AD1A97ED08F6UL: id = 36u; return true;
                        case 0xE56CB7401BCFC594UL: id = 37u; return true;
                        case 0x9859C38C5CBDA8B0UL: id = 40u; return true;
                        case 0xB1196684DC9A64A1UL: id = 41u; return true;
                        case 0x0B454AD6C5CE1E16UL: id = 42u; return true;
                        case 0x08BA4807B55E9CC5UL: id = 8u; return true;
                    }
                    break;
                case NameKind.Verb:
                    switch (h)
                    {
                        case 0x33732819300680AAUL: id = 0u; return true;
                        case 0x0A8F1ACC5F9A199BUL: id = 1u; return true;
                        case 0x4405B850C5373F03UL: id = 2u; return true;
                        case 0x06754B3BF2B93FEAUL: id = 3u; return true;
                        case 0xAF4164191DCFC1C1UL: id = 4u; return true;
                        case 0x6AEA4B761FCEB604UL: id = 5u; return true;
                        case 0x12F3FD89B03A700AUL: id = 6u; return true;
                        case 0xA6317C837239A51EUL: id = 7u; return true;
                        case 0x68ED73AD36D810ADUL: id = 8u; return true;
                        case 0x64BDE8E4857ADF2FUL: id = 9u; return true;
                        case 0x0A1B0E8256AD613FUL: id = 10u; return true;
                        case 0x1F05A85A27649468UL: id = 11u; return true;
                        case 0xB95E7378C4F91A66UL: id = 12u; return true;
                        case 0x036E5AD51C63FC1CUL: id = 13u; return true;
                        case 0x4BFDE98D40D37E85UL: id = 14u; return true;
                        case 0x7A39ED04121E8922UL: id = 15u; return true;
                        case 0xB63187B893053893UL: id = 16u; return true;
                        case 0x15B5B769B706FD66UL: id = 17u; return true;
                        case 0xF69E5448F78C55FEUL: id = 18u; return true;
                        case 0xFF4D966BC22ED3B8UL: id = 19u; return true;
                        case 0xCADAD1B5C223D5E4UL: id = 20u; return true;
                        case 0x5A1A856AA0CFD6BEUL: id = 21u; return true;
                        case 0xF221A4552CF77A1EUL: id = 22u; return true;
                        case 0x7902412F3750B5B7UL: id = 23u; return true;
                        case 0x8085DD71F7047646UL: id = 24u; return true;
                        case 0x66DFF6B815936702UL: id = 25u; return true;
                        case 0x703AEED8FAA1A0EFUL: id = 0u; return true;
                    }
                    break;
                case NameKind.Template:
                    switch (h)
                    {
                        case 0xAE7A92F300881B9BUL: id = 1u; return true;
                        case 0x243FE107269BF016UL: id = 2u; return true;
                        case 0xB373C46C6D9C00B3UL: id = 3u; return true;
                        case 0x67E69D5E4A29C2BCUL: id = 4u; return true;
                        case 0x3397CAD70023CDFFUL: id = 5u; return true;
                        case 0x0F6F6685D894D87AUL: id = 6u; return true;
                        case 0x902933E410272F71UL: id = 7u; return true;
                        case 0x0264530B6AA5B24DUL: id = 8u; return true;
                        case 0x049314A881E8CE01UL: id = 9u; return true;
                        case 0x76ABF8C24B4AC279UL: id = 10u; return true;
                        case 0x2D16AF20687DA5E0UL: id = 11u; return true;
                        case 0x7E774F06F16C9BFEUL: id = 12u; return true;
                        case 0xD9BACA4B59A46439UL: id = 13u; return true;
                        case 0x925938C00B3423A7UL: id = 14u; return true;
                        case 0x95903C3A582DBFC6UL: id = 15u; return true;
                        case 0x2A55D70B1C1D9C3FUL: id = 16u; return true;
                        case 0xB21F93FDEE8424CCUL: id = 17u; return true;
                        case 0x65D9E0B7991948CFUL: id = 18u; return true;
                        case 0xF2FF5262027B1D32UL: id = 19u; return true;
                        case 0xD93453EF07844029UL: id = 20u; return true;
                        case 0xB86932367654497BUL: id = 21u; return true;
                        case 0xECF2C67CF0A8B3A0UL: id = 22u; return true;
                        case 0x7DF6E8661361350CUL: id = 23u; return true;
                        case 0x2E2C94CC740BF3E0UL: id = 24u; return true;
                        case 0x77BC7019566A8B7EUL: id = 25u; return true;
                        case 0x9523F3B01501BF21UL: id = 26u; return true;
                        case 0x1A2CF3718E428C1CUL: id = 27u; return true;
                        case 0xC97F70F725993AADUL: id = 28u; return true;
                        case 0xC2F4E5935187402BUL: id = 29u; return true;
                    }
                    break;
                case NameKind.Touch:
                    switch (h)
                    {
                        case 0x9F71713287FB245EUL: id = 0u; return true;
                    }
                    break;
                case NameKind.Trigger:
                    switch (h)
                    {
                        case 0x8DD38019F42FBA0AUL: id = 0u; return true;
                    }
                    break;
            }
            id = 0u;
            return false;
        }

        public bool TakesClip(uint verb)
        {
            switch (verb)
            {
                case 5:
                case 12:
                case 22:
                case 23:
                case 24:
                case 25:
                    return true;
                default:
                    return false;
            }
        }
    }
}
