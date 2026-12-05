using System;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.Playables;

namespace Bond.Unity
{
    [DisallowMultipleComponent]
    public sealed unsafe class BondLockstepController : MonoBehaviour
    {
        [Header("Configuration & Presets")]
        public BondPlaygroundConfig Config;
        public BondPresetLibrary Presets;

        [Header("Optional Scene Integrations")]
        public PlayableDirector Director;
        public BondPanelController Panel;
        public Transform UnitsVisualRoot;

        [Header("Simulation Mode")]
        public bool AutoStepInPlayMode = true;
        public bool UseEcsSimulation = true;

        private BondArenaRuntime* _rt;
        private BondPlaygroundConfig _runtimeOwnedConfig;
        private BondPresetLibrary _runtimeOwnedPresets;
        private World _boundWorld;
        private Entity _singletonEntity;
        private SimulationSystemGroup _simGroup;

        private Transform[] _visualUnits;
        private Renderer[] _visualRenderers;
        private MaterialPropertyBlock _mpb;
        private uint _lastVisualFrame = uint.MaxValue;
        private ushort _confidenceBp = 10000;
        private double _stepAccum;

        public bool IsRuntimeReady => _rt != null && _rt->Initialized != 0;
        public BondArenaRuntime* RuntimePtr => _rt;

        public uint CurrentFrame => IsRuntimeReady ? _rt->CurrentFrame : 0u;
        public ulong LastStateHash => IsRuntimeReady ? _rt->LastStateHash : 0UL;
        public int LastProbeResult => IsRuntimeReady ? _rt->LastApplyProbeResult : BondBurstProbe.Unseen;
        public ushort ConfidenceBp
        {
            get => _confidenceBp;
            set => _confidenceBp = (ushort)Mathf.Clamp(value, 0, 10000);
        }

        private void OnEnable()
        {
            InitializeIfNeeded();
        }

        private void OnDisable()
        {
            DisposeRuntime();
        }

        private void OnDestroy()
        {
            DisposeRuntime();
        }

        public void InitializeIfNeeded()
        {
            if (_rt != null && _rt->Initialized != 0)
            {
                EnsureVisuals();
                return;
            }

            if (Config == null)
            {
                _runtimeOwnedConfig = BondPlaygroundConfig.CreateRuntimeDefault();
                Config = _runtimeOwnedConfig;
            }
            if (Presets == null)
            {
                _runtimeOwnedPresets = BondPresetLibrary.CreateRuntimeDefault();
                Presets = _runtimeOwnedPresets;
            }

            _confidenceBp = (ushort)Mathf.Clamp(Config.Settings.DefaultConfidenceBp, 0, 10000);
            BondArenaParams p = Config.ToUnmanagedParams();
            _rt = BondArenaRuntime.Create(p);

            if (UseEcsSimulation)
                BindToEcsWorld(World.DefaultGameObjectInjectionWorld);

            EnsureVisuals();
            SyncVisuals();
            if (Panel != null) Panel.Bind(this);
        }

        public void DisposeRuntime()
        {
            if (_boundWorld != null && _boundWorld.IsCreated)
            {
                var em = _boundWorld.EntityManager;
                if (_singletonEntity != Entity.Null && em.Exists(_singletonEntity))
                {
                    if (em.HasComponent<BondWorldState>(_singletonEntity))
                    {
                        var ws = em.GetComponentData<BondWorldState>(_singletonEntity);
                        ws.Runtime = null;
                        ws.AutoStep = 0;
                        ws.OwnedBySystem = 0;
                        em.SetComponentData(_singletonEntity, ws);
                    }
                    em.DestroyEntity(_singletonEntity);
                }
            }
            _boundWorld = null;
            _singletonEntity = Entity.Null;
            _simGroup = null;

            if (_rt != null)
            {
                BondArenaRuntime.Destroy(_rt);
                _rt = null;
            }

            ClearVisuals();

            if (_runtimeOwnedConfig != null)
            {
                if (ReferenceEquals(Config, _runtimeOwnedConfig)) Config = null;
                DestroyRuntimeObject(_runtimeOwnedConfig);
                _runtimeOwnedConfig = null;
            }
            if (_runtimeOwnedPresets != null)
            {
                if (ReferenceEquals(Presets, _runtimeOwnedPresets)) Presets = null;
                DestroyRuntimeObject(_runtimeOwnedPresets);
                _runtimeOwnedPresets = null;
            }
        }

        public void BindToEcsWorld(World world)
        {
            if (_rt == null || world == null || !world.IsCreated) return;
            if (ReferenceEquals(_boundWorld, world) && _singletonEntity != Entity.Null && world.EntityManager.Exists(_singletonEntity))
                return;

            _boundWorld = world;
            var em = world.EntityManager;
            using var q = em.CreateEntityQuery(ComponentType.ReadWrite<BondWorldState>());
            if (!q.IsEmptyIgnoreFilter)
            {
                _singletonEntity = q.GetSingletonEntity();
            }
            else
            {
                _singletonEntity = em.CreateEntity(typeof(BondWorldState), typeof(BondStepRequest));
            }

            em.SetComponentData(_singletonEntity, new BondWorldState
            {
                Runtime = _rt,
                // The controller is the only stepper: Bond's systems also sit in the player loop's
                // SimulationSystemGroup, so a resting AutoStep of 1 would step the arena once per rendered
                // frame on top of the controller's fixed-dt steps (and Pause would not pause).
                AutoStep = 0,
                LastProbeResult = _rt->LastApplyProbeResult,
                LastFrame = _rt->CurrentFrame,
                LastStateHash = _rt->LastStateHash,
                LastStepNs = 0,
                OwnedBySystem = 0
            });
            em.SetComponentData(_singletonEntity, new BondStepRequest
            {
                PendingRewind = 0,
                RewindTargetFrame = 0
            });
            PopulatePresetBuffer(em, _singletonEntity, _rt, Presets);

            _simGroup = world.GetExistingSystemManaged<SimulationSystemGroup>();
        }

        public static void PopulatePresetBuffer(EntityManager em, Entity singleton, BondArenaRuntime* rt, BondPresetLibrary library)
        {
            if (!em.HasBuffer<BondPresetRow>(singleton))
                em.AddBuffer<BondPresetRow>(singleton);

            DynamicBuffer<BondPresetRow> rows = em.GetBuffer<BondPresetRow>(singleton);
            rows.Clear();
            if (library == null || library.Presets == null) return;

            var entries = library.Presets;
            for (int i = 0; i < entries.Count; i++)
            {
                BondPresetEntry entry = entries[i];
                var row = new BondPresetRow
                {
                    Kind = entry.Kind,
                    TargetWho = (Who)entry.TargetWho,
                    Verb = entry.VerbId,
                    Amount = entry.Amount,
                    Frames = entry.Frames,
                    ReactorId = -1,
                    SecondaryReactorId = -1,
                    RewindDeltaFrames = entry.RewindDeltaFrames
                };

                if (rt != null && rt->Initialized != 0 &&
                    (entry.Kind == PresetActionKind.Rule || entry.Kind == PresetActionKind.LoopTrap))
                {
                    row.Verb = BondArenaIds.VerbArmReactor;
                    row.TargetWho = Who.Me;

                    if (!string.IsNullOrWhiteSpace(entry.SecondaryRuleText))
                    {
                        var sec = BondAuthorHelper.AnalyzeRule(rt, entry.SecondaryRuleText);
                        if (sec.Ok)
                        {
                            ReactorDef secDef = sec.Definition;
                            row.SecondaryReactorId = rt->Loop.FindReactor(ref secDef);
                            if (row.SecondaryReactorId < 0) row.SecondaryReactorId = rt->Loop.DefineReactor(ref secDef);
                        }
                    }

                    if (!string.IsNullOrWhiteSpace(entry.RuleText))
                    {
                        var main = BondAuthorHelper.AnalyzeRule(rt, entry.RuleText);
                        if (main.Ok)
                        {
                            ReactorDef mainDef = main.Definition;
                            row.ReactorId = rt->Loop.FindReactor(ref mainDef);
                            if (row.ReactorId < 0) row.ReactorId = rt->Loop.DefineReactor(ref mainDef);
                        }
                    }
                }

                rows.Add(row);
            }
        }

        public uint SecondsToFrame(double seconds)
        {
            if (!IsRuntimeReady || _rt->Params.FixedDeltaTime <= 0f) return 0u;
            double fps = 1.0 / _rt->Params.FixedDeltaTime;
            long f = (long)Math.Round(seconds * fps);
            return f <= 0 ? 0u : (uint)f;
        }

        private void Update()
        {
            if (!Application.isPlaying || !IsRuntimeReady || !AutoStepInPlayMode) return;

            float dt = _rt->Params.FixedDeltaTime > 0f ? _rt->Params.FixedDeltaTime : (1f / 60f);
            _stepAccum += Time.unscaledDeltaTime;
            int subSteps = 0;
            while (_stepAccum >= dt && subSteps < 4)
            {
                _stepAccum -= dt;
                StepSingleFrameInternal();
                subSteps++;
            }

            if (_lastVisualFrame != _rt->CurrentFrame)
            {
                SyncVisuals();
            }
            if (Panel != null) Panel.Refresh();
        }

        public void StepFrames(int count)
        {
            InitializeIfNeeded();
            for (int i = 0; i < count; i++)
                StepSingleFrameInternal();
            SyncVisuals();
            if (Panel != null) Panel.Refresh();
        }

        private void StepSingleFrameInternal()
        {
            if (!IsRuntimeReady) return;
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();

            if (UseEcsSimulation && _boundWorld != null && _boundWorld.IsCreated)
            {
                EnsureEcsSystemsRegistered();
                var em = _boundWorld.EntityManager;
                if (_singletonEntity != Entity.Null && em.Exists(_singletonEntity))
                {
                    var ws = em.GetComponentData<BondWorldState>(_singletonEntity);
                    ws.Runtime = _rt;
                    ws.AutoStep = 1;
                    em.SetComponentData(_singletonEntity, ws);

                    _simGroup?.Update();

                    ws = em.GetComponentData<BondWorldState>(_singletonEntity);
                    ws.AutoStep = 0; // back to rest: only this explicit group update may step (see BindToEcsWorld)
                    ws.LastStepNs = (ulong)ElapsedNs(t0);
                    em.SetComponentData(_singletonEntity, ws);
                    return;
                }
            }

            // Direct Burst job path (still compiles via Burst without managed fallback!)
            _rt->LastApplyProbeResult = BondBurstProbe.Unseen;
            var apply = new BondApplyStepJob { Runtime = _rt };
            JobHandle h = apply.Schedule();
            var step = new BondStepUnitsJob { Runtime = _rt };
            h = step.Schedule(h);
            var obs = new BondObserveStepJob { Runtime = _rt };
            h = obs.Schedule(h);
            h.Complete();
        }

        private void EnsureEcsSystemsRegistered()
        {
            if (_boundWorld == null || !_boundWorld.IsCreated) return;
            if (_simGroup == null) _simGroup = _boundWorld.GetExistingSystemManaged<SimulationSystemGroup>();
            if (_simGroup == null) _simGroup = _boundWorld.CreateSystemManaged<SimulationSystemGroup>();
            var pre = _boundWorld.GetOrCreateSystem<BondPreStepSystem>();
            var post = _boundWorld.GetOrCreateSystem<BondPostStepSystem>();
            _simGroup.AddSystemToUpdateList(pre);
            _simGroup.AddSystemToUpdateList(post);
            _simGroup.SortSystems();
        }

        public AdmitResult SubmitCommand(ushort verb, Who targetWho, int amount, int frames, ushort confidenceBp)
        {
            InitializeIfNeeded();
            BondCommand cmd = default;
            cmd.Verb = verb;
            cmd.Who = targetWho;
            if (amount != 0)
            {
                cmd.Presence |= Has.Amount;
                cmd.Amount = amount;
            }
            if (frames != 0)
            {
                cmd.Presence |= Has.Frames;
                cmd.Frames = frames;
            }

            BondContext ctx = BondContext.Empty(_rt->CurrentFrame);
            ctx.Speaker = 0;
            ctx.Target = 0;
            ctx.Aimed = (uint)Mathf.Min(1, _rt->UnitCount - 1);
            ctx.SetMask = (ushort)_rt->SelectionMaskId;

            AdmitResult admit = _rt->Loop.Admit(ref cmd, ref ctx, BondArenaIds.IssuerPlayer, confidenceBp, _rt->CurrentFrame);
            _rt->LastStateHash = BondArenaRuntime.ComputeWorldHash(_rt);

            string verbLabel = ResolveVerbLabel(verb);
            BondArenaRuntime.RecordTrace(_rt, BondTraceKind.Command, admit.Verdict, admit.Reason, admit.FirstGrant, _rt->LastStateHash,
                $"{verbLabel} {targetWho} amt={amount} f={frames}");
            if (Panel != null) Panel.Refresh();
            return admit;
        }

        public RuleAnalysisResult SubmitRuleText(string ruleText, ushort confidenceBp, bool analyzeOnly)
        {
            InitializeIfNeeded();
            if (analyzeOnly)
            {
                var analysis = BondAuthorHelper.AnalyzeRule(_rt, ruleText);
                if (Panel != null) Panel.ShowRuleAnalysis(analysis);
                return analysis;
            }

            AdmitResult admit = BondAuthorHelper.ArmRule(_rt, ruleText, BondArenaIds.IssuerPlayer, confidenceBp, out var result);
            if (Panel != null)
            {
                Panel.ShowRuleAnalysis(result, admit);
                Panel.Refresh();
            }
            return result;
        }

        public AdmitResult ConfirmPending()
        {
            InitializeIfNeeded();
            AdmitResult admit = _rt->Loop.Confirm(BondArenaIds.IssuerPlayer, _rt->CurrentFrame);
            _rt->LastStateHash = BondArenaRuntime.ComputeWorldHash(_rt);
            BondArenaRuntime.RecordTrace(_rt, BondTraceKind.Command, admit.Verdict, admit.Reason, admit.FirstGrant, _rt->LastStateHash, "Confirm");
            if (Panel != null) Panel.Refresh();
            return admit;
        }

        public bool CancelPending()
        {
            InitializeIfNeeded();
            bool had = _rt->Loop.HasPending(BondArenaIds.IssuerPlayer, _rt->CurrentFrame);
            _rt->Loop.CancelPending(BondArenaIds.IssuerPlayer);
            _rt->LastStateHash = BondArenaRuntime.ComputeWorldHash(_rt);
            BondArenaRuntime.RecordTrace(_rt, BondTraceKind.Info, had ? Verdict.Accepted : Verdict.Rejected, Reason.None, 0, _rt->LastStateHash, "CancelPending");
            if (Panel != null) Panel.Refresh();
            return had;
        }

        public bool HasPendingConfirm()
        {
            return IsRuntimeReady && _rt->Loop.HasPending(BondArenaIds.IssuerPlayer, _rt->CurrentFrame);
        }

        public AdmitResult RevokeGrant(uint grantId)
        {
            InitializeIfNeeded();
            AdmitResult admit = _rt->Loop.Close(grantId, BondArenaIds.IssuerDev, _rt->CurrentFrame);
            _rt->LastStateHash = BondArenaRuntime.ComputeWorldHash(_rt);
            BondArenaRuntime.RecordTrace(_rt, BondTraceKind.Command, admit.Verdict, admit.Reason, grantId, _rt->LastStateHash, $"Revoke #{grantId}");
            if (Panel != null) Panel.Refresh();
            return admit;
        }

        public bool RewindTo(uint targetFrame)
        {
            InitializeIfNeeded();
            int ok = 0;
            var job = new BondRewindJob
            {
                Runtime = _rt,
                TargetFrame = targetFrame,
                Success = &ok
            };
            job.Schedule().Complete();
            bool success = ok != 0;
            if (success && _boundWorld != null && _boundWorld.IsCreated && _singletonEntity != Entity.Null && _boundWorld.EntityManager.Exists(_singletonEntity))
            {
                var ws = _boundWorld.EntityManager.GetComponentData<BondWorldState>(_singletonEntity);
                ws.LastFrame = _rt->CurrentFrame;
                ws.LastStateHash = _rt->LastStateHash;
                _boundWorld.EntityManager.SetComponentData(_singletonEntity, ws);
            }
            if (success)
            {
                BondArenaRuntime.RecordTrace(_rt, BondTraceKind.Rewind, Verdict.Accepted, Reason.None, targetFrame, _rt->LastStateHash, $"Rewind -> f{targetFrame}");
                SyncVisuals();
                if (Panel != null) Panel.Refresh();
            }
            return success;
        }

        public (bool Ok, ulong HashBefore, ulong HashAfter, uint RewoundFrom, uint RewoundTo) TriggerRewindAndReplay(int deltaFrames)
        {
            InitializeIfNeeded();
            uint cur = _rt->CurrentFrame;
            if (cur == 0) return (false, _rt->LastStateHash, _rt->LastStateHash, 0, 0);

            int steps = Mathf.Clamp(deltaFrames, 1, (int)cur);
            uint target = cur - (uint)steps;
            ulong hashBefore = _rt->LastStateHash;

            if (!RewindTo(target))
                return (false, hashBefore, _rt->LastStateHash, cur, target);

            StepFrames(steps);
            ulong hashAfter = _rt->LastStateHash;
            BondArenaRuntime.RecordTrace(_rt, BondTraceKind.Rewind, Verdict.Accepted, Reason.None, target, hashAfter,
                hashBefore == hashAfter ? $"Parity OK (f{target}->f{cur})" : $"Hash diff @f{cur}");
            if (Panel != null) Panel.Refresh();
            return (hashBefore == hashAfter, hashBefore, hashAfter, cur, target);
        }

        public void ResetArena()
        {
            DisposeRuntime();
            InitializeIfNeeded();
        }

        public bool TriggerPreset(string presetId)
        {
            InitializeIfNeeded();
            if (Presets == null || !Presets.TryFindById(presetId, out var entry)) return false;

            switch (entry.Kind)
            {
                case PresetActionKind.Command:
                    SubmitCommand(entry.VerbId, (Who)entry.TargetWho, entry.Amount, entry.Frames, entry.ConfidenceBp);
                    return true;

                case PresetActionKind.Rule:
                case PresetActionKind.LoopTrap:
                {
                    // LoopTrap: the secondary rule is armed first at full confidence, so the primary closes
                    // a causal cycle. Its confidence sits below AcceptAt for the arm verb, so it waits for
                    // confirm with the loop shown, instead of arming silently.
                    if (!string.IsNullOrWhiteSpace(entry.SecondaryRuleText))
                    {
                        var secondary = SubmitRuleText(entry.SecondaryRuleText, 10000, analyzeOnly: false);
                        if (!secondary.Ok) return false;
                        if (HasPendingConfirm()) ConfirmPending();
                        StepFrames(1);
                    }
                    var analysis = SubmitRuleText(entry.RuleText, entry.ConfidenceBp, analyzeOnly: false);
                    if (Panel != null)
                        Panel.SetRuleInputText(entry.RuleText, analysis);
                    return analysis.Ok;   // false when the preset text does not parse
                }

                case PresetActionKind.RewindDemo:
                    if (CurrentFrame < 5) StepFrames(15);
                    TriggerRewindAndReplay(entry.RewindDeltaFrames);
                    return true;

                case PresetActionKind.SlowMoTimeline:
                {
                    // A host grant: the SlowMo verb lowers to BondPorts.TlSetSpeed at open and TlReset at
                    // close, which set and restore the arena's TimeScaleBp (Amount is per mille, 250 = 0.25x).
                    AdmitResult admit = SubmitCommand(entry.VerbId, (Who)entry.TargetWho, entry.Amount, entry.Frames, entry.ConfidenceBp);
                    return admit.Verdict == Verdict.Accepted;
                }

                default:
                    return false;
            }
        }

        private string ResolveVerbLabel(ushort verb)
        {
            return verb switch
            {
                BondArenaIds.VerbHit => "Hit",
                BondArenaIds.VerbHeal => "Heal",
                BondArenaIds.VerbShield => "Shield",
                BondArenaIds.VerbThorns => "Thorns",
                BondArenaIds.VerbSpeed => "Speed",
                BondArenaIds.VerbInvisible => "Invisible",
                BondArenaIds.VerbMoveTo => "MoveTo",
                BondArenaIds.VerbSlowMo => "SlowMo",
                BondArenaIds.VerbNuke => "Nuke",
                BondArenaIds.VerbRevokeShield => "RevokeShield",
                BondArenaIds.VerbRevokeAll => "RevokeAll",
                BondArenaIds.VerbDamagePulse => "FireballBarrage",
                _ => $"Verb#{verb}"
            };
        }

        private void EnsureVisuals()
        {
            if (_rt == null || UnitsVisualRoot == null) return;
            if (!Application.isPlaying) return;

            int count = _rt->UnitCount;
            if (_visualUnits != null && _visualUnits.Length == count) return;
            ClearVisuals();

            _mpb ??= new MaterialPropertyBlock();
            _visualUnits = new Transform[count];
            _visualRenderers = new Renderer[count];
            Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

            for (int i = 0; i < count; i++)
            {
                BondUnitState* u = _rt->Units + i;
                PrimitiveType prim = i == 0 ? PrimitiveType.Capsule : (u->Team == 1 ? PrimitiveType.Sphere : PrimitiveType.Cube);
                GameObject go = GameObject.CreatePrimitive(prim);
                go.name = i == 0 ? "Hero" : $"Unit_{i:00}";
                go.transform.SetParent(UnitsVisualRoot, false);
                var col = go.GetComponent<Collider>();
                if (col != null) Destroy(col);
                Renderer r = go.GetComponent<Renderer>();
                if (r != null && litShader != null)
                {
                    r.sharedMaterial = new Material(litShader);
                }
                _visualUnits[i] = go.transform;
                _visualRenderers[i] = r;
            }
        }

        private void SyncVisuals()
        {
            if (_rt == null || _visualUnits == null) return;
            _lastVisualFrame = _rt->CurrentFrame;
            int count = Mathf.Min(_rt->UnitCount, _visualUnits.Length);
            _mpb ??= new MaterialPropertyBlock();

            for (int i = 0; i < count; i++)
            {
                Transform t = _visualUnits[i];
                if (t == null) continue;
                BondUnitState* u = _rt->Units + i;
                float x = u->PosX / 1000f;
                float z = u->PosY / 1000f;
                float hpRatio = u->MaxHealth > 0 ? Mathf.Clamp01(u->Health / (float)u->MaxHealth) : 0f;
                float hitScale = u->HitFlash > 0 ? 1.28f : (u->Shield > 0 ? 1.15f : 1.0f);
                float baseScale = i == 0 ? 1.1f : 0.72f;
                t.localPosition = new Vector3(x, baseScale * 0.5f, z);
                t.localScale = Vector3.one * (baseScale * hitScale * Mathf.Lerp(0.55f, 1.05f, hpRatio));

                Renderer r = _visualRenderers[i];
                if (r != null)
                {
                    Color c;
                    if (u->HitFlash > 0) c = new Color(1f, 0.28f, 0.22f);
                    else if (u->HealFlash > 0) c = new Color(0.25f, 1f, 0.58f);
                    else if (u->Shield > 0) c = new Color(0.22f, 0.86f, 1f);
                    else if (u->Thorns > 0) c = new Color(1f, 0.65f, 0.18f);
                    else c = u->Team == 0 ? new Color(0.25f, 0.72f, 1f) : new Color(0.92f, 0.35f, 0.48f);

                    _mpb.SetColor("_BaseColor", c);
                    _mpb.SetColor("_Color", c);
                    r.SetPropertyBlock(_mpb);
                }
            }
        }

        private void ClearVisuals()
        {
            if (_visualUnits != null)
            {
                for (int i = 0; i < _visualUnits.Length; i++)
                {
                    if (_visualUnits[i] != null)
                        DestroyRuntimeObject(_visualUnits[i].gameObject);
                }
                _visualUnits = null;
                _visualRenderers = null;
            }
            _lastVisualFrame = uint.MaxValue;
        }

        private static long ElapsedNs(long startTicks)
        {
            long delta = System.Diagnostics.Stopwatch.GetTimestamp() - startTicks;
            return (long)(delta * (1_000_000_000.0 / System.Diagnostics.Stopwatch.Frequency));
        }

        private static void DestroyRuntimeObject(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }
    }
}
