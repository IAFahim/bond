using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using Bond;
using Bond.Author;
using Sv;
using Sv.Rules;

namespace Bond.Gen
{
    public sealed class VerbSpec
    {
        public string Name;
        public string ToolName;
        public string Description;
        public string ParamName;
        public string WithName;
        public Recipe Recipe;
        public RiskClass Risk;
        public ushort IssuerClasses;
        public ushort WhoMask;
        public VerbFlags Flags;
        public string RecordKind;
        public string Channel;
        public string ChannelOff;
        public ShapeKind DefaultShape;
        public byte ShapeMask;
        public StatLayer Layer;
        public byte HostKind;
        public byte HostUndoKind;
        public byte HostGrant;
        public int HostArg = -1;
        public string Stat;
        public string RevokesVerb;
        public int Min;
        public int Max;
        public int DefaultAmount;
        public int MaxFrames;
        public int DefaultFrames;
        public int MaxTargets;
        public int MaxAgeFrames;
        public bool Spoken = true;
        public readonly List<CauseSpec> Causes = new List<CauseSpec>();
    }

    public readonly struct CauseSpec
    {
        public readonly EdgeKind Kind;
        public readonly string Target;
        public readonly bool AtClose;

        public CauseSpec(EdgeKind kind, string target, bool atClose)
        {
            Kind = kind;
            Target = target;
            AtClose = atClose;
        }
    }

    public readonly struct AliasSpec
    {
        public readonly NameKind Kind;
        public readonly string Spoken;
        public readonly string Target;

        public AliasSpec(NameKind kind, string spoken, string target)
        {
            Kind = kind;
            Spoken = spoken;
            Target = target;
        }
    }

    public readonly struct NamedIdSpec
    {
        public readonly string Name;
        public readonly uint Id;

        public NamedIdSpec(string name, uint id)
        {
            Name = name;
            Id = id;
        }
    }

    public sealed class BondPackConfig
    {
        public string Namespace = "Bond.Generated";
        public string CommandInterface = "ISayCommands";
        public bool IncludeRuleVerbs = true;
        public bool AutoExtractSvCauses = true;
        public int MaxSpokenVerbs;
        public ulong ConfigHash;
        public readonly ushort[] AcceptAt = new ushort[] { 0, 7500, 9000, 9500 };
        public readonly ushort[] AskAt = new ushort[] { 0, 5000, 7000, 8000 };
        public readonly byte[] IssuerClassMap = new byte[256];
        public readonly List<VerbSpec> Verbs = new List<VerbSpec>();
        public readonly List<CauseSpecWithVerb> ExtraCauses = new List<CauseSpecWithVerb>();
        public readonly List<NamedIdSpec> Inputs = new List<NamedIdSpec>();
        public readonly List<NamedIdSpec> Clips = new List<NamedIdSpec>();
        public readonly List<NamedIdSpec> Areas = new List<NamedIdSpec>();
        public readonly List<NamedIdSpec> Touches = new List<NamedIdSpec>();
        public readonly List<NamedIdSpec> Triggers = new List<NamedIdSpec>();
        public readonly List<AliasSpec> Aliases = new List<AliasSpec>();

        public readonly struct CauseSpecWithVerb
        {
            public readonly string Verb;
            public readonly CauseSpec Cause;

            public CauseSpecWithVerb(string verb, CauseSpec cause)
            {
                Verb = verb;
                Cause = cause;
            }
        }

        public static BondPackConfig Load(string speakJsonPath, string wordsJsonPath = null)
        {
            if (string.IsNullOrEmpty(speakJsonPath))
                throw new ArgumentNullException(nameof(speakJsonPath));

            string speakText = File.ReadAllText(speakJsonPath, Encoding.UTF8);
            string wordsText = !string.IsNullOrEmpty(wordsJsonPath) && File.Exists(wordsJsonPath)
                ? File.ReadAllText(wordsJsonPath, Encoding.UTF8)
                : string.Empty;

            return Parse(speakText, wordsText);
        }

        public static BondPackConfig Parse(string speakJson, string wordsJson = null)
        {
            var cfg = new BondPackConfig();
            for (int i = 0; i < 256; i++)
                cfg.IssuerClassMap[i] = 2;
            cfg.IssuerClassMap[0] = 0 | 0x80;
            cfg.IssuerClassMap[1] = 1 | 0x80;
            cfg.IssuerClassMap[2] = 2;
            cfg.IssuerClassMap[3] = 3 | 0x80;
            cfg.IssuerClassMap[BondIds.ReactorIssuer] = 7 | 0x80;

            ulong hash = HashUtf8((speakJson ?? string.Empty).Replace("\r\n", "\n"), Hash64.Offset);
            if (!string.IsNullOrEmpty(wordsJson))
                hash = HashUtf8(wordsJson.Replace("\r\n", "\n"), hash);
            cfg.ConfigHash = hash;

            using (JsonDocument doc = JsonDocument.Parse(speakJson))
            {
                JsonElement root = doc.RootElement;
                if (TryGetString(root, "namespace", out string ns) && !string.IsNullOrEmpty(ns))
                {
                    if (!System.Text.RegularExpressions.Regex.IsMatch(ns, "^[A-Za-z_][A-Za-z0-9_]*(\\.[A-Za-z_][A-Za-z0-9_]*)*$"))
                        throw new InvalidOperationException("namespace '" + ns + "' is not a C# namespace");
                    cfg.Namespace = ns;
                }
                if (TryGetString(root, "commandInterface", out string iface) && !string.IsNullOrEmpty(iface))
                {
                    if (!System.Text.RegularExpressions.Regex.IsMatch(iface, "^[A-Za-z_][A-Za-z0-9_]*$"))
                        throw new InvalidOperationException("commandInterface '" + iface + "' is not a C# name");
                    cfg.CommandInterface = iface;
                }
                if (TryGetBool(root, "includeRuleVerbs", out bool irv))
                    cfg.IncludeRuleVerbs = irv;
                if (TryGetBool(root, "autoExtractSvCauses", out bool aesc))
                    cfg.AutoExtractSvCauses = aesc;
                if (root.TryGetProperty("maxSpokenVerbs", out JsonElement maxSpokenEl))
                {
                    if (maxSpokenEl.ValueKind != JsonValueKind.Number || !maxSpokenEl.TryGetInt32(out int maxSpoken) || maxSpoken < 1)
                        throw new InvalidOperationException("maxSpokenVerbs must be a whole number of at least 1, not " + maxSpokenEl.GetRawText());
                    cfg.MaxSpokenVerbs = maxSpoken;
                }

                ReadThresholds(root, "acceptAt", cfg.AcceptAt);
                ReadThresholds(root, "askAt", cfg.AskAt);

                if (root.TryGetProperty("issuers", out JsonElement issuersEl) && issuersEl.ValueKind == JsonValueKind.Array)
                {
                    foreach (JsonElement item in issuersEl.EnumerateArray())
                    {
                        int id = item.GetProperty("id").GetInt32();
                        if ((uint)id >= 256u)
                            throw new InvalidOperationException("issuer id out of 0..255 range: " + id);
                        int cls = ParseIssuerClassIndex(TryGetString(item, "class", out string clsStr) ? clsStr : "Player");
                        bool trusted = TryGetBool(item, "trusted", out bool t) && t;
                        cfg.IssuerClassMap[id] = (byte)((cls & 0xF) | (trusted ? 0x80 : 0));
                    }
                }

                ReadNamedIds(root, "inputs", cfg.Inputs);
                ReadNamedIds(root, "clips", cfg.Clips);
                ReadNamedIds(root, "areas", cfg.Areas);
                ReadNamedIds(root, "touches", cfg.Touches);
                ReadNamedIds(root, "triggers", cfg.Triggers);

                if (root.TryGetProperty("verbs", out JsonElement verbsEl) && verbsEl.ValueKind == JsonValueKind.Array)
                {
                    foreach (JsonElement vEl in verbsEl.EnumerateArray())
                        cfg.Verbs.Add(ParseVerb(vEl));
                }
                RefuseMoreSpokenVerbsThanNeedleIsMeasuredOn(cfg);

                if (root.TryGetProperty("causes", out JsonElement causesEl) && causesEl.ValueKind == JsonValueKind.Array)
                {
                    foreach (JsonElement cEl in causesEl.EnumerateArray())
                    {
                        string verbName = cEl.GetProperty("verb").GetString();
                        cfg.ExtraCauses.Add(new CauseSpecWithVerb(verbName, ParseCause(cEl)));
                    }
                }
            }

            if (!string.IsNullOrEmpty(wordsJson))
            {
                using (JsonDocument wDoc = JsonDocument.Parse(wordsJson))
                {
                    JsonElement wRoot = wDoc.RootElement;
                    if (wRoot.TryGetProperty("aliases", out JsonElement aliasesEl) && aliasesEl.ValueKind == JsonValueKind.Array)
                    {
                        foreach (JsonElement aEl in aliasesEl.EnumerateArray())
                        {
                            NameKind kind = ParseNameKind(aEl.GetProperty("kind").GetString());
                            string spoken = aEl.GetProperty("spoken").GetString();
                            string target = aEl.GetProperty("target").GetString();
                            if (!string.IsNullOrEmpty(spoken) && !string.IsNullOrEmpty(target))
                                cfg.Aliases.Add(new AliasSpec(kind, spoken, target));
                        }
                    }
                    ReadNamedIds(wRoot, "inputs", cfg.Inputs);
                    ReadNamedIds(wRoot, "clips", cfg.Clips);
                    ReadNamedIds(wRoot, "areas", cfg.Areas);
                    ReadNamedIds(wRoot, "touches", cfg.Touches);
                    ReadNamedIds(wRoot, "triggers", cfg.Triggers);
                }
            }

            return cfg;
        }

        static VerbSpec ParseVerb(JsonElement el)
        {
            var v = new VerbSpec
            {
                Name = el.GetProperty("name").GetString(),
                ToolName = TryGetString(el, "tool", out string t) ? t : null,
                Description = TryGetString(el, "description", out string d) ? d : null,
                ParamName = TryGetString(el, "paramName", out string pn) ? pn : null,
                WithName = TryGetString(el, "withName", out string wn) ? wn : null,
                Recipe = ParseRecipe(TryGetString(el, "recipe", out string r) ? r : "None"),
                Risk = ParseRisk(TryGetString(el, "risk", out string rk) ? rk : "Low"),
                IssuerClasses = ParseIssuerMask(el),
                WhoMask = ParseWhoMask(el),
                Flags = ParseVerbFlags(el),
                RecordKind = TryGetString(el, "recordKind", out string recK) ? recK : null,
                Channel = TryGetString(el, "channel", out string ch) ? ch : null,
                ChannelOff = TryGetString(el, "channelOff", out string cho) ? cho : null,
                DefaultShape = TryGetString(el, "defaultShape", out string ds) ? ParseShape(ds) : ShapeKind.Added,
                ShapeMask = ParseShapeMask(el),
                Layer = TryGetString(el, "layer", out string ly) ? ParseLayer(ly) : StatLayer.Core,
                HostKind = TryGetString(el, "hostKind", out string hk) ? ParseHostPort(hk) : (TryGetInt(el, "hostKind", out int hki) ? (byte)hki : (byte)0),
                HostUndoKind = TryGetString(el, "hostUndoKind", out string huk) ? ParseHostPort(huk) : (TryGetInt(el, "hostUndoKind", out int huki) ? (byte)huki : (byte)0),
                HostGrant = ParseHostGrant(el),
                HostArg = TryGetInt(el, "hostArg", out int ha) ? ha : -1,
                Stat = TryGetString(el, "stat", out string st) ? st : null,
                RevokesVerb = TryGetString(el, "revokesVerb", out string rv) ? rv : null,
                Min = TryGetInt(el, "min", out int min) ? min : 0,
                Max = TryGetInt(el, "max", out int max) ? max : 1000000,
                DefaultAmount = TryGetInt(el, "defaultAmount", out int da) ? da : 0,
                MaxFrames = TryGetInt(el, "maxFrames", out int mf) ? mf : 36000,
                DefaultFrames = TryGetInt(el, "defaultFrames", out int df) ? df : 0,
                MaxTargets = TryGetInt(el, "maxTargets", out int mt) ? mt : BondIds.MaxTargets,
                MaxAgeFrames = TryGetInt(el, "maxAgeFrames", out int ma) ? ma : 60,
                Spoken = !TryGetBool(el, "spoken", out bool spoken) || spoken,
            };

            if (el.TryGetProperty("causes", out JsonElement cEl) && cEl.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement item in cEl.EnumerateArray())
                    v.Causes.Add(ParseCause(item));
            }

            return v;
        }

        public static bool IsSpokenTool(VerbSpec verb) => verb.Spoken && verb.Recipe != Recipe.ArmReactor;

        static void RefuseMoreSpokenVerbsThanNeedleIsMeasuredOn(BondPackConfig cfg)
        {
            if (cfg.MaxSpokenVerbs == 0) return;
            var spokenVerbs = new List<string>();
            foreach (VerbSpec verb in cfg.Verbs)
                if (IsSpokenTool(verb)) spokenVerbs.Add(verb.Name);
            if (spokenVerbs.Count > cfg.MaxSpokenVerbs)
                throw new InvalidOperationException("Needle's player tools would hold " + spokenVerbs.Count + " spoken verbs (" + string.Join(", ", spokenVerbs) +
                    "), more than maxSpokenVerbs " + cfg.MaxSpokenVerbs + ". Give the verbs a sentence should not reach \"spoken\": false; they stay in the verb table, " +
                    "rules and clips. Raise maxSpokenVerbs only after the Needle tests pass on the larger set.");
        }

        static CauseSpec ParseCause(JsonElement el)
        {
            EdgeKind kind = ParseEdgeKind(el.GetProperty("kind").GetString());
            string target = el.GetProperty("target").GetString();
            bool atClose = TryGetBool(el, "atClose", out bool ac) && ac;
            return new CauseSpec(kind, target, atClose);
        }

        static void ReadNamedIds(JsonElement root, string prop, List<NamedIdSpec> list)
        {
            if (!root.TryGetProperty(prop, out JsonElement el) || el.ValueKind != JsonValueKind.Array)
                return;
            foreach (JsonElement item in el.EnumerateArray())
            {
                string name = item.GetProperty("name").GetString();
                uint id = item.GetProperty("id").GetUInt32();
                if (id > ushort.MaxValue)
                    throw new InvalidOperationException(prop + ": '" + name + "' has id " + id + "; ids go up to " + ushort.MaxValue);
                bool exists = false;
                for (int i = 0; i < list.Count; i++)
                {
                    bool sameName = string.Equals(list[i].Name, name, StringComparison.Ordinal);
                    if (sameName && list[i].Id != id)
                        throw new InvalidOperationException(prop + ": '" + name + "' is named twice, with ids " + list[i].Id + " and " + id);
                    if (!sameName && list[i].Id == id)
                        throw new InvalidOperationException(prop + ": '" + list[i].Name + "' and '" + name + "' share id " + id);
                    exists |= sameName;
                }
                if (!exists)
                    list.Add(new NamedIdSpec(name, id));
            }
        }

        static void ReadThresholds(JsonElement root, string prop, ushort[] dst)
        {
            if (!root.TryGetProperty(prop, out JsonElement el) || el.ValueKind != JsonValueKind.Array)
                return;
            int idx = 0;
            foreach (JsonElement item in el.EnumerateArray())
            {
                if (idx >= dst.Length)
                    break;
                dst[idx++] = (ushort)Math.Clamp(item.GetInt32(), 0, 10000);
            }
        }

        static ushort ParseIssuerMask(JsonElement el)
        {
            if (!el.TryGetProperty("allowedIssuers", out JsonElement arr) || arr.ValueKind != JsonValueKind.Array)
                return 0xFFFF;
            ushort mask = 0;
            foreach (JsonElement item in arr.EnumerateArray())
            {
                string s = item.GetString();
                if (string.Equals(s, "All", StringComparison.OrdinalIgnoreCase))
                    return 0xFFFF;
                mask |= (ushort)(1u << ParseIssuerClassIndex(s));
            }
            return mask;
        }

        static int ParseIssuerClassIndex(string name)
        {
            if (string.Equals(name, "Designer", StringComparison.OrdinalIgnoreCase)) return 0;
            if (string.Equals(name, "Dev", StringComparison.OrdinalIgnoreCase)) return 1;
            if (string.Equals(name, "Player", StringComparison.OrdinalIgnoreCase)) return 2;
            if (string.Equals(name, "Script", StringComparison.OrdinalIgnoreCase)) return 3;
            if (string.Equals(name, "Reactor", StringComparison.OrdinalIgnoreCase)) return 7;
            if (int.TryParse(name, NumberStyles.Integer, CultureInfo.InvariantCulture, out int num) && num >= 0 && num < 16)
                return num;
            throw new InvalidOperationException("Unknown issuer class: " + name);
        }

        static ushort ParseWhoMask(JsonElement el)
        {
            if (!el.TryGetProperty("who", out JsonElement arr) || arr.ValueKind != JsonValueKind.Array)
                return (ushort)(1u << (int)Who.MyTarget);
            ushort mask = 0;
            foreach (JsonElement item in arr.EnumerateArray())
            {
                string s = item.GetString();
                if (string.Equals(s, "AllStandard", StringComparison.OrdinalIgnoreCase) || string.Equals(s, "All", StringComparison.OrdinalIgnoreCase))
                {
                    mask |= (ushort)((1u << (int)Who.Me) | (1u << (int)Who.MyTarget) | (1u << (int)Who.Aimed)
                        | (1u << (int)Who.LastAttacker) | (1u << (int)Who.Named) | (1u << (int)Who.Selection)
                        | (1u << (int)Who.Set));
                    continue;
                }
                if (string.Equals(s, "Me", StringComparison.OrdinalIgnoreCase)) mask |= (ushort)(1u << (int)Who.Me);
                else if (string.Equals(s, "MyTarget", StringComparison.OrdinalIgnoreCase)) mask |= (ushort)(1u << (int)Who.MyTarget);
                else if (string.Equals(s, "Aimed", StringComparison.OrdinalIgnoreCase) || string.Equals(s, "MyAimed", StringComparison.OrdinalIgnoreCase)) mask |= (ushort)(1u << (int)Who.Aimed);
                else if (string.Equals(s, "LastAttacker", StringComparison.OrdinalIgnoreCase)) mask |= (ushort)(1u << (int)Who.LastAttacker);
                else if (string.Equals(s, "Named", StringComparison.OrdinalIgnoreCase) || string.Equals(s, "WhoNamed", StringComparison.OrdinalIgnoreCase)) mask |= (ushort)(1u << (int)Who.Named);
                else if (string.Equals(s, "Selection", StringComparison.OrdinalIgnoreCase)) mask |= (ushort)(1u << (int)Who.Selection);
                else if (string.Equals(s, "Set", StringComparison.OrdinalIgnoreCase) || string.Equals(s, "WhoSet", StringComparison.OrdinalIgnoreCase)) mask |= (ushort)(1u << (int)Who.Set);
                else if (string.Equals(s, "None", StringComparison.OrdinalIgnoreCase)) mask |= (ushort)(1u << (int)Who.None);
                else throw new InvalidOperationException("Unknown Who value: " + s);
            }
            return mask;
        }

        static VerbFlags ParseVerbFlags(JsonElement el)
        {
            if (!el.TryGetProperty("flags", out JsonElement arr) || arr.ValueKind != JsonValueKind.Array)
                return VerbFlags.None;
            VerbFlags f = VerbFlags.None;
            foreach (JsonElement item in arr.EnumerateArray())
            {
                string s = item.GetString();
                if (string.Equals(s, "NeedsTarget", StringComparison.OrdinalIgnoreCase)) f |= VerbFlags.NeedsTarget;
                else if (string.Equals(s, "ClampAmount", StringComparison.OrdinalIgnoreCase)) f |= VerbFlags.ClampAmount;
                else if (string.Equals(s, "SourceIsSpeaker", StringComparison.OrdinalIgnoreCase)) f |= VerbFlags.SourceIsSpeaker;
                else if (string.Equals(s, "WithPlace", StringComparison.OrdinalIgnoreCase)) f |= VerbFlags.WithPlace;
                else if (string.Equals(s, "OwnOnly", StringComparison.OrdinalIgnoreCase)) f |= VerbFlags.OwnOnly;
                else if (string.Equals(s, "AmountAsHostId", StringComparison.OrdinalIgnoreCase)) f |= VerbFlags.AmountAsHostId;
                else if (string.Equals(s, "AmountIsClip", StringComparison.OrdinalIgnoreCase)) f |= VerbFlags.AmountIsClip;
                else if (string.Equals(s, "EndsItself", StringComparison.OrdinalIgnoreCase)) f |= VerbFlags.EndsItself;
                else if (string.Equals(s, "WithIsOpAmount", StringComparison.OrdinalIgnoreCase)) f |= VerbFlags.WithIsOpAmount;
                else if (string.Equals(s, "CausesKnown", StringComparison.OrdinalIgnoreCase)) f |= VerbFlags.CausesKnown;
                else throw new InvalidOperationException("Unknown VerbFlags value: " + s);
            }
            return f;
        }

        static byte ParseShapeMask(JsonElement el)
        {
            if (!el.TryGetProperty("shapeMask", out JsonElement arr) || arr.ValueKind != JsonValueKind.Array)
                return 1 << (int)ShapeKind.Added;
            byte m = 0;
            foreach (JsonElement item in arr.EnumerateArray())
                m |= (byte)(1 << (int)ParseShape(item.GetString()));
            return m;
        }

        static ShapeKind ParseShape(string s)
        {
            if (string.Equals(s, "Added", StringComparison.OrdinalIgnoreCase) || string.Equals(s, "Add", StringComparison.OrdinalIgnoreCase)) return ShapeKind.Added;
            if (string.Equals(s, "Additive", StringComparison.OrdinalIgnoreCase)) return ShapeKind.Additive;
            if (string.Equals(s, "Multi", StringComparison.OrdinalIgnoreCase)) return ShapeKind.Multi;
            if (string.Equals(s, "Cap", StringComparison.OrdinalIgnoreCase)) return ShapeKind.Cap;
            throw new InvalidOperationException("Unknown ShapeKind: " + s);
        }

        static StatLayer ParseLayer(string s)
        {
            if (string.Equals(s, "Core", StringComparison.OrdinalIgnoreCase)) return StatLayer.Core;
            if (string.Equals(s, "External", StringComparison.OrdinalIgnoreCase)) return StatLayer.External;
            throw new InvalidOperationException("Unknown StatLayer: " + s);
        }

        static Recipe ParseRecipe(string s)
        {
            if (Enum.TryParse<Recipe>(s, true, out Recipe r))
                return r;
            throw new InvalidOperationException("Unknown Recipe: " + s);
        }

        static RiskClass ParseRisk(string s)
        {
            if (Enum.TryParse<RiskClass>(s, true, out RiskClass r))
                return r;
            throw new InvalidOperationException("Unknown RiskClass: " + s);
        }

        static EdgeKind ParseEdgeKind(string s)
        {
            if (Enum.TryParse<EdgeKind>(s, true, out EdgeKind k))
                return k;
            throw new InvalidOperationException("Unknown EdgeKind: " + s);
        }

        static NameKind ParseNameKind(string s)
        {
            if (Enum.TryParse<NameKind>(s, true, out NameKind k))
                return k;
            throw new InvalidOperationException("Unknown NameKind: " + s);
        }

        public static bool BondHandlesPort(byte port)
        {
            return port >= BondPorts.CustomFirst
                || BondPorts.IsTl(port)
                || (port >= BondPorts.GiPlace && port <= BondPorts.GiSetGain)
                || (port >= BondPorts.SaPlayClip && port <= BondPorts.SaSetSpeed)
                || (port >= BondPorts.PyImpulse && port <= BondPorts.PyTeleport);
        }

        public static byte ParseHostPort(string name)
        {
            if (string.Equals(name, "TlStart", StringComparison.OrdinalIgnoreCase)) return BondPorts.TlStart;
            if (string.Equals(name, "TlStop", StringComparison.OrdinalIgnoreCase)) return BondPorts.TlStop;
            if (string.Equals(name, "TlPause", StringComparison.OrdinalIgnoreCase)) return BondPorts.TlPause;
            if (string.Equals(name, "TlResume", StringComparison.OrdinalIgnoreCase)) return BondPorts.TlResume;
            if (string.Equals(name, "TlSeek", StringComparison.OrdinalIgnoreCase)) return BondPorts.TlSeek;
            if (string.Equals(name, "TlReverse", StringComparison.OrdinalIgnoreCase)) return BondPorts.TlReverse;
            if (string.Equals(name, "TlSetSpeed", StringComparison.OrdinalIgnoreCase)) return BondPorts.TlSetSpeed;
            if (string.Equals(name, "TlReset", StringComparison.OrdinalIgnoreCase)) return BondPorts.TlReset;
            if (string.Equals(name, "GiPlace", StringComparison.OrdinalIgnoreCase)) return BondPorts.GiPlace;
            if (string.Equals(name, "GiMove", StringComparison.OrdinalIgnoreCase)) return BondPorts.GiMove;
            if (string.Equals(name, "GiRemove", StringComparison.OrdinalIgnoreCase)) return BondPorts.GiRemove;
            if (string.Equals(name, "GiStamp", StringComparison.OrdinalIgnoreCase)) return BondPorts.GiStamp;
            if (string.Equals(name, "GiSetGain", StringComparison.OrdinalIgnoreCase)) return BondPorts.GiSetGain;
            if (string.Equals(name, "SaPlayClip", StringComparison.OrdinalIgnoreCase)) return BondPorts.SaPlayClip;
            if (string.Equals(name, "SaTransition", StringComparison.OrdinalIgnoreCase)) return BondPorts.SaTransition;
            if (string.Equals(name, "SaStop", StringComparison.OrdinalIgnoreCase)) return BondPorts.SaStop;
            if (string.Equals(name, "SaSetSpeed", StringComparison.OrdinalIgnoreCase)) return BondPorts.SaSetSpeed;
            if (string.Equals(name, "KernelSetParam", StringComparison.OrdinalIgnoreCase)) return BondPorts.KernelSetParam;
            if (string.Equals(name, "KernelTrigger", StringComparison.OrdinalIgnoreCase)) return BondPorts.KernelTrigger;
            if (string.Equals(name, "WireControl", StringComparison.OrdinalIgnoreCase)) return BondPorts.WireControl;
            if (string.Equals(name, "PyImpulse", StringComparison.OrdinalIgnoreCase)) return BondPorts.PyImpulse;
            if (string.Equals(name, "PySetEnable", StringComparison.OrdinalIgnoreCase)) return BondPorts.PySetEnable;
            if (string.Equals(name, "PySetLayer", StringComparison.OrdinalIgnoreCase)) return BondPorts.PySetLayer;
            if (string.Equals(name, "PyJointOpen", StringComparison.OrdinalIgnoreCase)) return BondPorts.PyJointOpen;
            if (string.Equals(name, "PyJointClose", StringComparison.OrdinalIgnoreCase)) return BondPorts.PyJointClose;
            if (string.Equals(name, "PySetTimeScale", StringComparison.OrdinalIgnoreCase)) return BondPorts.PySetTimeScale;
            if (string.Equals(name, "PyTeleport", StringComparison.OrdinalIgnoreCase)) return BondPorts.PyTeleport;
            if (byte.TryParse(name, NumberStyles.Integer, CultureInfo.InvariantCulture, out byte port) && port >= (byte)OpKind.HostFirst)
                return port;
            throw new InvalidOperationException("Unknown host port: " + name);
        }

        static byte ParseHostGrant(JsonElement el)
        {
            if (TryGetBool(el, "hostGrant", out bool hg))
                return hg ? (byte)OpKind.HostFirst : (byte)0;
            if (TryGetString(el, "hostGrant", out string s))
                return ParseHostPort(s);
            return 0;
        }

        static unsafe ulong HashUtf8(string s, ulong seed)
        {
            if (string.IsNullOrEmpty(s)) return seed;
            byte[] b = Encoding.UTF8.GetBytes(s);
            fixed (byte* p = b) return Hash64.Bytes(p, b.Length, seed);
        }

        static bool TryGetString(JsonElement el, string name, out string value)
        {
            if (el.TryGetProperty(name, out JsonElement p) && p.ValueKind == JsonValueKind.String)
            {
                value = p.GetString();
                return true;
            }
            value = null;
            return false;
        }

        static bool TryGetBool(JsonElement el, string name, out bool value)
        {
            if (el.TryGetProperty(name, out JsonElement p) && (p.ValueKind == JsonValueKind.True || p.ValueKind == JsonValueKind.False))
            {
                value = p.GetBoolean();
                return true;
            }
            value = false;
            return false;
        }

        static bool TryGetInt(JsonElement el, string name, out int value)
        {
            if (el.TryGetProperty(name, out JsonElement p) && p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out value))
                return true;
            value = 0;
            return false;
        }
    }
}
