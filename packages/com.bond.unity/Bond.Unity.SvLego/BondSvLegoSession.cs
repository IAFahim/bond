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
    public struct LegoUnit
    {
        public int Slot;
        public Template Template;
        public string Name;
        public int PlaceX;
        public int PlaceY;
    }

    public sealed unsafe class BondSvLegoSession : IDisposable
    {
        public const ushort Designer = 0, Dev = 1, Player = 2, Script = 3;
        public static readonly string[] IssuerNames = { "Designer", "Dev", "Player", "Script" };

        public readonly BondGeneratedTables Tables;
        public BondSceneRuleNames Names;
        public readonly BondLoop Bond;
        public readonly SvWorld<HostKernels> World;
        public readonly BondSvDriver<HostKernels, NoHostOpHandler> Driver;
        public readonly List<LegoUnit> Units = new List<LegoUnit>();
        public readonly List<string> Verbs = new List<string>();

        readonly ushort armVerb;
        IBondSceneClips scene;
        IBondBodyPlaces bodies;
        bool disposed;

        public BondSvLegoSession(BondSvLegoWorldSettings settings, global::Unity.Entities.World sceneWorld = null)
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
                Driver.CueIssuer = Script;
                Driver.CueAdmitted = NoteCue;
                AttachOptionalBridges(sceneWorld, unitSlots, unitX, unitY, history);
                Driver.Note("Lego pack: " + Units.Count + " units, " + Verbs.Count + " verbs, " + BondGeneratedRules.Count + " pack rules, " + history + " frames of history");
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        const string TlBridge = "Bond.Unity.Sv.Tl.BondSvTlBridge, Bond.Unity.Sv.Tl";
        const string PyBridge = "Bond.Unity.Sv.Py.BondSvPyBridge, Bond.Unity.Sv.Py";
        const string GiBridge = "Bond.Unity.Sv.Gi.BondSvGiBridge, Bond.Unity.Sv.Gi";

        void AttachOptionalBridges(global::Unity.Entities.World sceneWorld, int[] unitSlots, float[] unitX, float[] unitY, int history)
        {
            var names = new List<string>(3);
            if (sceneWorld == null || !TryAttach(names, TlBridge, "CreateForScene", new object[] { sceneWorld, unitSlots, history, Settings.StepsPerSecond, (Action<string>)Driver.Note }))
                TryAttach(names, TlBridge, "Create", new object[] { unitSlots, history });
            UseSceneClips(Driver.FindBridge<IBondSceneClips>());
            if (sceneWorld == null || !TryAttach(names, GiBridge, "CreateForScene", new object[] { sceneWorld, unitSlots, unitX, unitY, history, (Action<string>)Driver.Note }))
                TryAttach(names, GiBridge, "Create", new object[] { unitSlots, unitX, unitY, history });
            TryAttach(names, "Bond.Unity.Sv.Sa.BondSvSaBridge, Bond.Unity.Sv.Sa", "Create", new object[] { unitSlots, history });
            if (Settings.PhysicsStage != null && !TryAttach(names, PyBridge, "Create", new object[] { unitSlots, unitX, unitY, history, Settings.PhysicsStage }))
                Driver.Note("no py physics: the Physics Stage is set, but the py bridge did not start (is com.iafahim.py installed?)");
            bodies = Driver.FindBridge<IBondBodyPlaces>();
            if (sceneWorld != null && Settings.PhysicsStage == null)
                Driver.ListenToScene(unitSlots);
            if (sceneWorld != null)
                TryAttach(names, "Bond.Unity.Sv.SaScene.BondSvSaSceneBridge, Bond.Unity.Sv.SaScene", "CreateForScene", new object[] { sceneWorld, unitSlots, history, Driver.Bridges, (Action<string>)Driver.Note });
            UseSceneMotions(Driver.FindBridge<IBondSceneMotions>());
            if (names.Count > 0)
                Driver.Note("host bridges: " + string.Join(", ", names));
            Driver.NameVerb = v => v < Verbs.Count ? Verbs[v] : "verb " + v;
            for (int v = 0; v < Tables.Tables.VerbCount; v++)
            {
                VerbRow* row = Tables.Tables.Verbs + v;
                if (row->Recipe != Recipe.HostOp && row->Recipe != Recipe.HostGrant) continue;
                if (!Driver.HostTakes((byte)row->HostKind))
                    Driver.Note(Verbs[v] + " does nothing here: no host bridge takes its port " + (byte)row->HostKind + " (is its package installed?)");
            }
        }

        bool TryAttach(List<string> attached, string assemblyQualifiedType, string method, object[] args)
        {
            var factory = Type.GetType(assemblyQualifiedType)?.GetMethod(method);
            if (factory == null || factory.Invoke(null, args) is not IBondHostBridge bridge) return false;
            Driver.AddBridge(bridge);
            attached.Add(bridge.Name);
            return true;
        }

        void UseSceneClips(IBondSceneClips found)
        {
            if (found == null) return;
            scene = found;
            Names = new BondSceneRuleNames(found.ClipNames);
            for (int v = 0; v < Tables.Tables.VerbCount; v++)
            {
                VerbRow* row = Tables.Tables.Verbs + v;
                if ((row->Flags & VerbFlags.AmountIsClip) == 0) continue;
                row->Min = BondSceneClips.FirstId;
                row->Max = BondSceneClips.FirstId + found.ClipNames.Count - 1;
            }
            Driver.Note(found.ClipNames.Count == 0 ? "timelines in the scene: none" : "timelines in the scene: " + string.Join(", ", found.ClipNames));
        }

        void UseSceneMotions(IBondSceneMotions found)
        {
            if (found == null) return;
            for (int v = 0; v < Tables.Tables.VerbCount; v++)
            {
                VerbRow* row = Tables.Tables.Verbs + v;
                bool namesAMotion = row->HostKind == (OpKind)BondPorts.SaPlayClip || row->HostKind == (OpKind)BondPorts.SaTransition || row->HostKind == (OpKind)BondPorts.SaStop;
                if (namesAMotion && row->Max < found.MostClips - 1) row->Max = found.MostClips - 1;
            }
            Driver.Note("SA characters in the scene: " + string.Join(", ", found.Characters));
        }

        public static bool SceneIsLoading(global::Unity.Entities.World world)
        {
            var asks = world == null ? null : Type.GetType(TlBridge)?.GetMethod("SceneIsLoading");
            return asks != null && (bool)asks.Invoke(null, new object[] { world });
        }

        public IReadOnlyList<string> SceneClips => Names.SceneClips;

        public bool TryGetSceneEntity(int unit, out global::Unity.Entities.Entity entity)
        {
            entity = default;
            return scene != null && scene.TryGetEntity(unit, out entity);
        }

        public bool HasPhysics => bodies != null;

        public bool TryGetBodyPlace(int unit, out UnityEngine.Vector3 position, out UnityEngine.Quaternion rotation)
        {
            position = default;
            rotation = UnityEngine.Quaternion.identity;
            return bodies != null && unit >= 0 && unit < Units.Count && bodies.TryGetPlace((uint)Units[unit].Slot, out position, out rotation);
        }

        public bool TakesClip(string verbName) => TryVerb(verbName, out ushort verb) && Names.TakesClip(verb);

        public readonly BondSvLegoWorldSettings Settings;

        static int WindowFor(int keepBack, int inputDelay, int maxDefer)
        {
            int need = Math.Max(256, keepBack + inputDelay + maxDefer + 2);
            int window = 8;
            while (window < need) window <<= 1;
            return window;
        }

        public uint Frame => Driver.Frame;

        public int Read(int unit, int lane) => World.Read(Units[unit].Slot, lane);

        public bool Level(int unit, Event ev) => World.Level(Units[unit].Slot, (int)ev);

        public int Health(int unit) => Read(unit, (int)Intrinsic.Health);
        public int MaxHealth(int unit) => Read(unit, (int)Stat.MaxHealth);
        public int Shield(int unit) => Read(unit, (int)Intrinsic.Shield);
        public int Power(int unit) => Read(unit, (int)Stat.Power);
        public int Thorns(int unit) => Read(unit, (int)Intrinsic.Thorns);
        public int StunTicks(int unit) => Read(unit, (int)Intrinsic.StunTicks);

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

        public bool TryVerb(string name, out ushort verb)
        {
            int i = Verbs.IndexOf(name);
            verb = (ushort)Math.Max(0, i);
            return i >= 0;
        }

        public Recipe RecipeOf(ushort verb) => Tables.Tables.Verbs[verb].Recipe;
        public RiskClass RiskOf(ushort verb) => Tables.Tables.Verbs[verb].Risk;
        public int DefaultAmountOf(ushort verb) => Tables.Tables.Verbs[verb].DefaultAmount;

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
            ctx.NoPlace = 1;
            r = Driver.Admit(ref cmd, ref ctx, issuer, confidenceBp);
            string on = cmd.Who == Who.MyTarget ? " on " + Units[Clamp(target)].Name : cmd.Who == Who.Me ? " on " + Units[Clamp(speaker)].Name : "";
            Driver.Note(IssuerNames[Math.Min(issuer, (ushort)3)] + " says " + verbName + (amount != 0 ? " " + amount : "") + (frames != 0 ? " for " + frames + " frames" : "")
                        + on + " at " + confidenceBp + " bp -> " + r.Verdict + (r.Verdict == Verdict.Accepted ? "" : " (" + r.Reason + ")"));
            if (bodies == null && BondPorts.IsPy((byte)row->HostKind))
                Driver.Note(verbName + " moves py bodies, and this session has none: install com.iafahim.py and set the world settings' Physics Stage.");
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

        public BondSvRuleCheck CheckRule(string text)
        {
            Names.ClearAmbiguity();
            BondSvRuleCheck check = BondSvRules.Check(Bond, ref Tables.Tables, ref Names, text, LaneRange);
            if (!check.Ok && Names.AmbiguousClipName is string ambiguous)
            {
                if (check.Error != TextError.UnknownName)
                {
                    var exactNames = Names;
                    exactNames.ClearAmbiguity();
                    TextResult exact = RuleText.Parse(Encoding.UTF8.GetBytes(text.Trim()), ref exactNames, out _);
                    if (exact.Error == TextError.UnknownName && exactNames.AmbiguousClipName == ambiguous)
                    {
                        check.Error = exact.Error;
                        check.ErrorPosition = exact.Position;
                    }
                }
                if (check.Error == TextError.UnknownName)
                {
                    check.Summary = "Ambiguous clip name '" + ambiguous + "': a scene timeline and an SA motion have this name. Rename the timeline to use it in a rule by name.";
                    return check;
                }
            }
            string problem = scene != null && check.Definition.EffectCount != 0 ? ClipProblem(ref check.Definition) : null;
            if (problem == null) return check;
            check.Ok = false;
            check.Error = TextError.UnknownName;
            check.Summary = problem + " " + (SceneClips.Count == 0 ? "The scene has none." : "It has: " + string.Join(", ", SceneClips) + ".");
            return check;
        }

        string ClipProblem(ref ReactorDef def)
        {
            if ((def.Edge == EdgeKind.ClipStart || def.Edge == EdgeKind.ClipEnd) && !BondPorts.IsSaClipEdge(def.EdgeId))
                if (BondSceneClips.IndexOf(def.EdgeId, SceneClips.Count) < 0) return NotInScene(def.EdgeId);
            for (int i = 0; i < def.EffectCount; i++)
            {
                Effect effect = i == 0 ? def.E0 : i == 1 ? def.E1 : i == 2 ? def.E2 : def.E3;
                if (!Names.TakesClip(effect.Verb)) continue;
                if (effect.Amount == 0) return "Say which timeline of this scene " + NameOf(NameKind.Verb, effect.Verb) + " means.";
                if (BondSceneClips.IndexOf((uint)effect.Amount, SceneClips.Count) < 0) return NotInScene((uint)effect.Amount);
            }
            return null;
        }

        string NotInScene(uint clip) => "No timeline in this scene is called " + (NameOf(NameKind.Clip, clip) ?? clip.ToString()) + ".";

        public AdmitResult ArmRule(string text, ushort issuer = Designer, int confidenceBp = 10000)
        {
            BondSvRuleCheck check = CheckRule(text);
            AdmitResult r = BondSvRules.Arm(Driver, check, armVerb, issuer, confidenceBp);
            Driver.Note("arm \"" + (check.Ok ? check.Exact : text) + "\" -> " + r.Verdict + (r.Verdict == Verdict.Accepted ? "" : " (" + (check.Ok ? r.Reason.ToString() : check.Summary) + ")"));
            return r;
        }

        public AdmitResult ArmPackRule(int index, out bool hashMatches)
        {
            hashMatches = PackRuleHash(index, out _) == BondGeneratedRules.Hashes[index];
            AdmitResult r = ArmRule(BondGeneratedRules.Texts[index]);
            Driver.Note("pack rule " + BondGeneratedRules.Names[index] + (hashMatches ? ": hash matches its row" : ": HASH DIFFERS FROM ITS ROW"));
            return r;
        }

        public ulong PackRuleHash(int index, out TextError error)
        {
            error = TextError.None;
            GeneratedRuleNames packNames = default;
            TextResult parsed = RuleText.Parse(Encoding.UTF8.GetBytes(BondGeneratedRules.Texts[index]), ref packNames, out ReactorDef def);
            if (!parsed.Ok) { error = parsed.Error; return 0; }
            return RuleForm.Hash(ref def);
        }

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

        public List<string> ArmedRuleRows(List<string> skipped)
        {
            var rows = new List<string>();
            List<ReactorDef> defs = BondSvRules.Armed(Bond, out List<uint> grants);
            for (int i = 0; i < defs.Count; i++)
            {
                ReactorDef d = defs[i];
                ulong hash = RuleForm.Hash(ref d);
                string shown = "rule " + grants[i];
                if (Array.IndexOf(BondGeneratedRules.Hashes, hash) >= 0) { skipped?.Add(shown + ": already a pack rule"); continue; }
                if (UsesSceneTimeline(ref d)) { skipped?.Add(shown + ": names a timeline of this scene, which the pack does not have"); continue; }
                if (BondRuleExport.TryWriteRow(BondRuleExport.NameFor(hash), ref d, ref Names, out string row, out string problem)) rows.Add(row);
                else skipped?.Add(shown + ": " + problem);
            }
            return rows;
        }

        bool UsesSceneTimeline(ref ReactorDef def)
        {
            if ((def.Edge == EdgeKind.ClipStart || def.Edge == EdgeKind.ClipEnd) && def.EdgeId >= BondSceneClips.FirstId) return true;
            for (int i = 0; i < def.EffectCount; i++)
            {
                Effect effect = i == 0 ? def.E0 : i == 1 ? def.E1 : i == 2 ? def.E2 : def.E3;
                if (Names.TakesClip(effect.Verb) && effect.Amount >= BondSceneClips.FirstId) return true;
            }
            return false;
        }

        public AdmitResult Revoke(uint grant)
        {
            AdmitResult r = Driver.Close(grant, Designer);
            Driver.Note("revoke grant " + grant + " -> " + r.Verdict + (r.Verdict == Verdict.Accepted ? "" : " (" + r.Reason + ")"));
            return r;
        }

        void NoteCue(BondSvCue cue, AdmitResult r)
        {
            BondCommand cmd = cue.Command;
            Driver.Note("timeline on " + UnitNameOfSlot(cue.Slot) + " says " + (NameOf(NameKind.Verb, cmd.Verb) ?? "verb " + cmd.Verb)
                        + ((cmd.Presence & Has.Amount) != 0 ? " " + cmd.Amount : "") + ((cmd.Presence & Has.Frames) != 0 ? " for " + cmd.Frames + " frames" : "")
                        + " -> " + r.Verdict + (r.Verdict == Verdict.Accepted ? "" : " (" + r.Reason + ")"));
        }

        public void Step()
        {
            Driver.AdmitCues();
            Driver.Tick();
        }

        const uint FirstFrameWithTheCast = 1;

        uint FramesAgo(int frames)
        {
            uint now = Driver.Frame;
            uint at = now > (uint)frames ? now - (uint)frames : 0u;
            return Math.Min(now, Math.Max(FirstFrameWithTheCast, at));
        }

        public bool RewindAndReplay(int frames) => Driver.Rewind(FramesAgo(frames));

        public bool GoBack(int frames)
        {
            bool ok = Driver.GoBack(FramesAgo(frames), out uint at);
            if (ok) Driver.Note("went back to frame " + at + "; running on replays what was said");
            return ok;
        }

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
