using System;
using Tl;
using Tl.Unity;
using Unity.Collections.LowLevel.Unsafe;
using UnityEngine;

namespace Bond.Unity.Timeline
{
    [ExecuteAlways, DisallowMultipleComponent, AddComponentMenu("Tl/Bond/Command")]
    public sealed unsafe class TlBondCommand : TlBinding<BondCommandClip>, ITlTickEnd
    {
        [Tooltip("The private arena for this actor uses these units, verb limits and rules.")]
        public BondPlaygroundConfig Config;
        [Tooltip("Optional library for Preset clips.")]
        public BondPresetLibrary Presets;
        [Min(0), Tooltip("Local unit slot for My Target and Aimed. Slot zero is Me.")]
        public int TargetSlot;

        TlDirector owner;
        BondArenaRuntime* arena;
        BondPresetRow[] rows = Array.Empty<BondPresetRow>();
        bool restart;

        public override ITlTickEnd TickEnd => this;
        public string BindingIssue { get; private set; }
        public AdmitResult LastResult { get; private set; }
        public int Health => Unit(0).Health;
        public int TimeScaleBp => arena == null ? 1000 : arena->TimeScaleBp;

        public BondUnitState Unit(int slot)
        {
            if (arena != null && !restart && (uint)slot < (uint)arena->UnitCount)
                return arena->Units[slot];

            if (!Config) return default;
            var settings = Config.ToUnmanagedParams();
            if ((uint)slot >= (uint)settings.UnitCount) return default;
            return new BondUnitState { Health = settings.InitialHp, MaxHealth = settings.MaxHp };
        }

        public bool TryBeginTicks(TlDirector director, uint rate)
        {
            if (owner && owner != director) return false;
            owner = director;
            return true;
        }

        bool Ready()
        {
            if (!Config)
            {
                BindingIssue = "Assign a Bond Playground Config.";
                return false;
            }
            if (arena != null && !restart) return true;
            var settings = Config.ToUnmanagedParams();
            if (arena != null && UnsafeUtility.MemCmp(&arena->Params, &settings, sizeof(BondArenaParams)) != 0)
            {
                BondArenaRuntime.Destroy(arena);
                arena = null;
            }
            if (arena == null)
                arena = BondArenaRuntime.Create(settings);
            else
                BondArenaRuntime.RestartSimulation(arena);
            restart = false;
            int count = Presets ? Presets.Presets.Count : 0;
            if (rows.Length != count) rows = new BondPresetRow[count];
            for (int i = 0; i < count; i++)
                rows[i] = BondLockstepController.BuildPresetRow(arena, Presets.Presets[i]);
            return true;
        }

        protected override void Apply(in BondCommandClip clip, int tick, int within, int length)
        {
            if (within != 0 || !Ready()) return;
            var frame = new Frame<TlNoSettings<BondCommandClip>, BondCommandClip>(
                default, in clip, (ushort)tick, (ushort)length, 0, 0, FrameFlags.ClipStart);
            var pulse = BondCommandTrack.Cue(new TlFrame<BondCommandClip>(in frame));
            var context = BondContext.Empty(arena->Loop.NextFrame);
            context.Speaker = 0;
            context.Target = context.Aimed = (uint)TargetSlot < (uint)arena->UnitCount
                ? (uint)TargetSlot : BondIds.NoSlot;
            context.SetMask = (ushort)arena->SelectionMaskId;
            if (context.Target != BondIds.NoSlot)
            {
                context.Selection[0] = context.Target;
                context.SelectionCount = 1;
            }

            if (pulse.Cue.Action == BondCueAction.Command)
                Admit(pulse.Cue.ToCommand(), ref context);
            else if (pulse.Cue.Action == BondCueAction.Preset)
                AdmitPreset(in pulse.Cue, ref context);
            else
                BindingIssue = "Pack Command requires a Bond SV Timeline stage. Use Command or Preset on an arena actor.";
        }

        void AdmitPreset(in BondCommandClip cue, ref BondContext context)
        {
            int index = cue.Preset;
            if (cue.Choice.PresetKey != 0)
            {
                index = -1;
                for (int i = 0; i < rows.Length; i++)
                {
                    if (rows[i].PresetKey != cue.Choice.PresetKey) continue;
                    if (index >= 0)
                    {
                        BindingIssue = "The preset key matches multiple entries in this library.";
                        return;
                    }
                    index = i;
                }
            }
            if ((uint)index >= (uint)rows.Length)
            {
                BindingIssue = "Assign the Bond Preset Library containing this preset.";
                return;
            }
            var row = rows[index];
            switch (row.Kind)
            {
                case PresetActionKind.Command:
                case PresetActionKind.SlowMoTimeline:
                    var command = new BondCommandClip
                    {
                        Verb = row.Verb, Who = row.TargetWho, Amount = row.Amount, Frames = row.Frames
                    };
                    Admit(command.ToCommand(), ref context);
                    break;
                case PresetActionKind.Rule:
                case PresetActionKind.LoopTrap:
                    if (row.SecondaryReactorId >= 0) Arm(row.SecondaryReactorId, ref context);
                    if (row.ReactorId >= 0) Arm(row.ReactorId, ref context);
                    else BindingIssue = "Check the rule text in the assigned preset library.";
                    break;
                default:
                    BindingIssue = "Use the Timeline playhead to rewind this actor.";
                    break;
            }
        }

        void Arm(int reactor, ref BondContext context)
        {
            var command = new BondCommand
            {
                Verb = BondArenaIds.VerbArmReactor, Who = Who.Me, Presence = Has.Arg0, Arg0 = (uint)reactor
            };
            Admit(command, ref context);
        }

        void Admit(BondCommand command, ref BondContext context)
        {
            LastResult = arena->Loop.Admit(ref command, ref context, BondArenaIds.IssuerTimeline, 10000, context.SubmitFrame);
        }

        public void EndTick(TlDirector director, int tick, uint rate)
        {
            if (owner != director || !isActiveAndEnabled || !Ready()) return;
            arena->StepPreApply();
            arena->StepUnits();
            arena->StepPostObserve();
        }

        public override void ResetState()
        {
            restart = true;
            BindingIssue = null;
            LastResult = default;
        }

        public void ResetTicks(TlDirector director)
        {
            if (owner == director) ResetState();
        }

        public void ReleaseTicks(TlDirector director)
        {
            if (owner != director) return;
            owner = null;
            ReleaseArena();
        }

        void ReleaseArena()
        {
            BondArenaRuntime.Destroy(arena);
            arena = null;
            ResetState();
        }

        void OnDisable() => ReleaseArena();
    }
}
