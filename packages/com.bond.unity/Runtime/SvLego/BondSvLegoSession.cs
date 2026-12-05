using System;
using System.Collections.Generic;
using System.Text;
using Bond;
using Bond.Lego;
using Bond.Unity.Sv;
using LegoPackSv;
using Sv.Host;
using Sv.Unity;

namespace Bond.Unity.SvLego
{
    /// <summary>A unit of the playground cast: an sv slot spawned from a Lego template.</summary>
    public struct LegoUnit
    {
        public int Slot;
        public Template Template;
        public string Name;
        public int PlaceX;
        public int PlaceY;
    }

    /// <summary>
    /// Bond driving the real Lego sv pack: the generated Lego kernels (sv's HostEmitter.Unity), the generated Bond
    /// tables and rule names (Bond.Gen), and a cast of units. Everything a designer does in the playground is a
    /// method here: say a command, press an input, type and arm a rule, arm a pack rule, confirm, rewind. The
    /// MonoBehaviour adds the scene and the HUD; tests use this class directly.
    /// </summary>
    public sealed unsafe class BondSvLegoSession : IDisposable
    {
        public const ushort Designer = 0, Dev = 1, Player = 2, Script = 3;
        public static readonly string[] IssuerNames = { "Designer", "Dev", "Player", "Script" };

        public readonly BondGeneratedTables Tables;
        public GeneratedRuleNames Names;
        public readonly BondLoop Bond;
        public readonly SvWorld<HostKernels> World;
        public readonly BondSvDriver<HostKernels, NoHostOpHandler> Driver;
        public readonly List<LegoUnit> Units = new List<LegoUnit>();
        public readonly List<string> Verbs = new List<string>();

        readonly ushort armVerb;
        bool disposed;

        public BondSvLegoSession(BondSvLegoWorldSettings settings)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings), "a BondSvLegoWorldSettings asset");
            try
            {
                Settings = settings;
                int capacity = settings.EntityCapacity;
                int history = Math.Max(BondSvLegoWorldSettings.MinHistoryFrames, Math.Min(BondSvLegoWorldSettings.MaxHistoryFrames, settings.HistoryFrames));
                Tables = new BondGeneratedTables();
                Names = default;
                BondConfig cfg = BondConfig.Default;
                cfg.KeepBack = history;
                cfg.InputDelay = 0;
                cfg.Window = WindowFor(history, cfg.InputDelay, cfg.MaxDefer);
                cfg.ChunkCount = capacity / BondSvLegoWorldSettings.SlotsPerSvChunk;
                Bond = BondLoop.Create(cfg, Tables.Tables);
                World = PackWorld.Create(new HostOptions { EntityCapacity = capacity, FramesPerEpoch = 1, RingEpochs = 2 * history });
                Driver = new BondSvDriver<HostKernels, NoHostOpHandler>(Bond, World);
                Driver.StepsPerSecond = settings.StepsPerSecond;
                Driver.Paused = settings.StartPaused;

                for (int v = 0; v < Tables.Tables.VerbCount; v++) Verbs.Add(NameOf(NameKind.Verb, (uint)v));
                armVerb = (ushort)Verbs.IndexOf("arm_reactor");
                int castCount = Math.Max(1, settings.Cast.Count);
                int[] unitSlots = new int[settings.Cast.Count];
                float[] unitX = new float[settings.Cast.Count];
                float[] unitY = new float[settings.Cast.Count];
                for (int i = 0; i < settings.Cast.Count; i++)
                {
                    BondSvLegoCastMember member = settings.Cast[i];
                    int slot = World.Spawn((int)member.Template);
                    double angle = i * Math.PI * 2.0 / castCount;
                    int px = (int)Math.Round(32.0 + Math.Cos(angle) * 8.0);
                    int py = (int)Math.Round(32.0 + Math.Sin(angle) * 8.0);
                    unitSlots[i] = slot;
                    unitX[i] = px;
                    unitY[i] = py;
                    Units.Add(new LegoUnit { Slot = slot, Template = member.Template, Name = member.ShownName, PlaceX = px, PlaceY = py });
                    Bond.Names.Add(Hash64.Name(Encoding.UTF8.GetBytes(member.ShownName)), (uint)slot);
                }
                AttachOptionalBridges(unitSlots, unitX, unitY, history);
                Driver.Note("Lego pack: " + Units.Count + " units, " + Verbs.Count + " verbs, " + BondGeneratedRules.Count + " pack rules, " + history + " frames of history");
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        void AttachOptionalBridges(int[] unitSlots, float[] unitX, float[] unitY, int history)
        {
            var names = new List<string>(3);
            TryAttach(names, "Bond.Unity.Sv.Tl.BondSvTlBridge, Bond.Unity.Sv.Tl", new object[] { unitSlots, history });
            TryAttach(names, "Bond.Unity.Sv.Gi.BondSvGiBridge, Bond.Unity.Sv.Gi", new object[] { unitSlots, unitX, unitY, history });
            TryAttach(names, "Bond.Unity.Sv.Sa.BondSvSaBridge, Bond.Unity.Sv.Sa", new object[] { unitSlots, history });
            if (names.Count > 0)
                Driver.Note("host bridges: " + string.Join(", ", names));
        }

        void TryAttach(List<string> attached, string assemblyQualifiedType, object[] args)
        {
            Type t = Type.GetType(assemblyQualifiedType);
            if (t == null) return;
            var factory = t.GetMethod("Create");
            if (factory == null) return;
            if (factory.Invoke(null, args) is IBondHostBridge bridge)
            {
                Driver.AddBridge(bridge);
                attached.Add(bridge.Name);
            }
        }

        public readonly BondSvLegoWorldSettings Settings;

        static int WindowFor(int keepBack, int inputDelay, int maxDefer)
        {
            int need = Math.Max(256, keepBack + inputDelay + maxDefer + 2);
            int window = 8;
            while (window < need) window <<= 1;
            return window;
        }

        public uint Frame => Driver.Frame;

        // ------------------------------------------------------------------ reading the world

        public int Read(int unit, int lane) => World.Read(Units[unit].Slot, lane);

        public bool Level(int unit, Event ev) => World.Level(Units[unit].Slot, (int)ev);

        public int Health(int unit) => Read(unit, (int)Intrinsic.Health);
        public int MaxHealth(int unit) => Read(unit, (int)Stat.MaxHealth);
        public int Shield(int unit) => Read(unit, (int)Intrinsic.Shield);
        public int Power(int unit) => Read(unit, (int)Stat.Power);
        public int Thorns(int unit) => Read(unit, (int)Intrinsic.Thorns);
        public int StunTicks(int unit) => Read(unit, (int)Intrinsic.StunTicks);

        /// <summary>The value ranges the rule checks use to make test cases and to prove a rule can fire.</summary>
        public static (long lo, long hi)? LaneRange(ushort lane)
        {
            switch (lane)
            {
                case (ushort)Intrinsic.Health: return (0, 100000);
                case (ushort)Stat.MaxHealth: return (1, 100000);
                case (ushort)Intrinsic.Shield: return (0, 100000);
                case (ushort)Stat.Power: return (-1000, 100000);
                default: return null;
            }
        }

        // ------------------------------------------------------------------ commands

        public bool TryVerb(string name, out ushort verb)
        {
            int i = Verbs.IndexOf(name);
            verb = (ushort)Math.Max(0, i);
            return i >= 0;
        }

        public Recipe RecipeOf(ushort verb) => Tables.Tables.Verbs[verb].Recipe;
        public RiskClass RiskOf(ushort verb) => Tables.Tables.Verbs[verb].Risk;
        public int DefaultAmountOf(ushort verb) => Tables.Tables.Verbs[verb].DefaultAmount;

        /// <summary>
        /// Says a verb: on the target unit when the verb allows a target, else on the speaker, else on no one.
        /// amount and frames of 0 mean "not said" (the verb's defaults apply). The verdict goes to the trace.
        /// </summary>
        public AdmitResult Say(string verbName, int target, int amount, int frames, ushort issuer, int confidenceBp, int speaker = 0)
        {
            AdmitResult r = default;
            if (!TryVerb(verbName, out ushort verb)) { r.Verdict = Verdict.Rejected; r.Reason = Reason.UnknownVerb; return r; }
            if (Units.Count == 0) { r.Verdict = Verdict.Rejected; r.Reason = Reason.NoTarget; return r; }
            VerbRow* row = Tables.Tables.Verbs + verb;
            var cmd = new BondCommand { Verb = verb };
            if ((row->WhoMask & (1 << (int)Who.MyTarget)) != 0) cmd.Who = Who.MyTarget;
            else if ((row->WhoMask & (1 << (int)Who.Me)) != 0) cmd.Who = Who.Me;
            else cmd.Who = Who.None;
            if (amount != 0) { cmd.Amount = amount; cmd.Presence |= Has.Amount; }
            if (frames != 0) { cmd.Frames = frames; cmd.Presence |= Has.Frames; }
            if (row->Recipe == Recipe.RevokeAll) { cmd.Arg0 = issuer; cmd.Presence |= Has.Arg0; }

            var ctx = BondContext.Empty(Driver.Frame);
            ctx.Speaker = (uint)Units[Clamp(speaker)].Slot;
            ctx.Target = (uint)Units[Clamp(target)].Slot;
            ctx.Aimed = ctx.Target;
            if ((row->Flags & VerbFlags.WithPlace) != 0)
            {
                LegoUnit targetUnit = Units[Clamp(target)];
                ctx.PlaceX = targetUnit.PlaceX;
                ctx.PlaceY = targetUnit.PlaceY;
            }
            r = Driver.Admit(ref cmd, ref ctx, issuer, confidenceBp);
            string on = cmd.Who == Who.MyTarget ? " on " + Units[Clamp(target)].Name : cmd.Who == Who.Me ? " on " + Units[Clamp(speaker)].Name : "";
            Driver.Note(IssuerNames[Math.Min(issuer, (ushort)3)] + " says " + verbName + (amount != 0 ? " " + amount : "") + (frames != 0 ? " for " + frames + " frames" : "")
                        + on + " at " + confidenceBp + " bp -> " + r.Verdict + (r.Verdict == Verdict.Accepted ? "" : " (" + r.Reason + ")"));
            return r;
        }

        public AdmitResult SayAt(string verbName, int target, int placeX, int placeY, ushort issuer, int confidenceBp, int speaker = 0)
        {
            AdmitResult r = default;
            if (!TryVerb(verbName, out ushort verb)) { r.Verdict = Verdict.Rejected; r.Reason = Reason.UnknownVerb; return r; }
            if (Units.Count == 0) { r.Verdict = Verdict.Rejected; r.Reason = Reason.NoTarget; return r; }
            VerbRow* row = Tables.Tables.Verbs + verb;
            var cmd = new BondCommand { Verb = verb };
            if ((row->WhoMask & (1 << (int)Who.MyTarget)) != 0) cmd.Who = Who.MyTarget;
            else if ((row->WhoMask & (1 << (int)Who.Me)) != 0) cmd.Who = Who.Me;
            else cmd.Who = Who.None;
            var ctx = BondContext.Empty(Driver.Frame);
            ctx.Speaker = (uint)Units[Clamp(speaker)].Slot;
            ctx.Target = (uint)Units[Clamp(target)].Slot;
            ctx.Aimed = ctx.Target;
            ctx.PlaceX = placeX;
            ctx.PlaceY = placeY;
            r = Driver.Admit(ref cmd, ref ctx, issuer, confidenceBp);
            Driver.Note(IssuerNames[Math.Min(issuer, (ushort)3)] + " says " + verbName + " at (" + placeX + "," + placeY + ") -> " + r.Verdict);
            return r;
        }

        public AdmitResult Confirm(ushort issuer)
        {
            AdmitResult r = Driver.Confirm(issuer);
            Driver.Note(IssuerNames[Math.Min(issuer, (ushort)3)] + " confirms -> " + r.Verdict + (r.Verdict == Verdict.Accepted ? "" : " (" + r.Reason + ")"));
            return r;
        }

        public void Cancel(ushort issuer)
        {
            Bond.CancelPending(issuer);
            Driver.Note(IssuerNames[Math.Min(issuer, (ushort)3)] + " cancels the pending command");
        }

        public bool HasPending(ushort issuer) => Bond.HasPending(issuer, Driver.Frame);

        /// <summary>An input edge (HitButton, JumpButton) on a unit, for the frame that runs next.</summary>
        public bool PressInput(string input, int unit)
        {
            if (Units.Count == 0 || !Names.Find(NameKind.Input, Encoding.UTF8.GetBytes(input), out uint id)) return false;
            Driver.InjectInput((ushort)id, (uint)Units[Clamp(unit)].Slot);
            Driver.Note("input " + input + " on " + Units[Clamp(unit)].Name);
            return true;
        }

        public List<string> InputNames()
        {
            var list = new List<string>();
            for (uint id = 0; id < 64; id++)
            {
                string n = NameOf(NameKind.Input, id);
                if (n != null) list.Add(n);
            }
            return list;
        }

        // ------------------------------------------------------------------ rules

        public BondSvRuleCheck CheckRule(string text)
        {
            return BondSvRules.Check(Bond, ref Tables.Tables, ref Names, text, LaneRange);
        }

        public AdmitResult ArmRule(string text, ushort issuer = Designer, int confidenceBp = 10000)
        {
            BondSvRuleCheck check = CheckRule(text);
            AdmitResult r = BondSvRules.Arm(Driver, check, armVerb, issuer, confidenceBp);
            Driver.Note("arm \"" + (check.Ok ? check.Exact : text) + "\" -> " + r.Verdict + (r.Verdict == Verdict.Accepted ? "" : " (" + (check.Ok ? r.Reason.ToString() : check.Summary) + ")"));
            return r;
        }

        /// <summary>Arms a rule of the pack's rules.bond.json, and checks that the armed rule has the row's hash.</summary>
        public AdmitResult ArmPackRule(int index, out bool hashMatches)
        {
            hashMatches = PackRuleHash(index, out _) == BondGeneratedRules.Hashes[index];
            AdmitResult r = ArmRule(BondGeneratedRules.Texts[index]);
            if (r.Verdict == Verdict.Accepted && BondGeneratedRules.OffTexts[index] != null)
                r = ArmRule(BondGeneratedRules.OffTexts[index]);
            Driver.Note("pack rule " + BondGeneratedRules.Names[index] + (hashMatches ? ": hash matches its row" : ": HASH DIFFERS FROM ITS ROW"));
            return r;
        }

        /// <summary>The RuleSet hash of a pack rule as this build parses it (both reactors for a "while" row).</summary>
        public ulong PackRuleHash(int index, out TextError error)
        {
            error = TextError.None;
            TextResult on = RuleText.Parse(Encoding.UTF8.GetBytes(BondGeneratedRules.Texts[index]), ref Names, out ReactorDef def);
            if (!on.Ok) { error = on.Error; return 0; }
            ulong hash = RuleForm.Hash(ref def);
            string off = BondGeneratedRules.OffTexts[index];
            if (off == null) return hash;
            TextResult o = RuleText.Parse(Encoding.UTF8.GetBytes(off), ref Names, out ReactorDef offDef);
            if (!o.Ok) { error = o.Error; return 0; }
            return Hash64.Mix(hash ^ (RuleForm.Hash(ref offDef) * Hash64.Prime));
        }

        /// <summary>The rules armed now: the grant that holds each one, and its exact text.</summary>
        public List<(uint Grant, string Text)> ArmedRules()
        {
            var result = new List<(uint, string)>();
            List<ReactorDef> defs = BondSvRules.Armed(Bond, out List<uint> grants);
            for (int i = 0; i < defs.Count; i++)
            {
                ReactorDef d = defs[i];
                result.Add((grants[i], BondSvRules.Text(ref d, ref Names)));
            }
            return result;
        }

        /// <summary>Takes a grant back (an armed rule, a power): the designer may close any grant.</summary>
        public AdmitResult Revoke(uint grant)
        {
            AdmitResult r = Driver.Close(grant, Designer);
            Driver.Note("revoke grant " + grant + " -> " + r.Verdict + (r.Verdict == Verdict.Accepted ? "" : " (" + r.Reason + ")"));
            return r;
        }

        // ------------------------------------------------------------------ time

        /// <summary>One frame now, without the ECS systems (Step while paused, and tests).</summary>
        public void Step() => Driver.Tick();

        public bool RewindAndReplay(int frames)
        {
            uint now = Driver.Frame;
            return Driver.Rewind(now > (uint)frames ? now - (uint)frames : 0u);
        }

        public bool GoBack(int frames)
        {
            uint now = Driver.Frame;
            bool ok = Driver.GoBack(now > (uint)frames ? now - (uint)frames : 0u, out uint at);
            if (ok) Driver.Note("went back to frame " + at + "; running on replays what was said");
            return ok;
        }

        // ------------------------------------------------------------------ pieces

        public string UnitNameOfSlot(uint slot)
        {
            foreach (LegoUnit u in Units) if ((uint)u.Slot == slot) return u.Name;
            return "slot " + slot;
        }

        public int UnitOfSlot(uint slot)
        {
            for (int i = 0; i < Units.Count; i++) if ((uint)Units[i].Slot == slot) return i;
            return -1;
        }

        int Clamp(int unit) => Units.Count == 0 ? 0 : unit < 0 ? 0 : unit >= Units.Count ? Units.Count - 1 : unit;

        public string NameOf(NameKind kind, uint id)
        {
            Span<byte> buffer = stackalloc byte[256];
            int n = Names.NameOf(kind, id, buffer);
            return n < 0 ? null : Encoding.UTF8.GetString(buffer.Slice(0, n));
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Driver?.Dispose();
            World?.Dispose();
            Bond.Dispose();
            Tables?.Dispose();
        }
    }
}
