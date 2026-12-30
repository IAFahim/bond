using System;
using System.Collections.Generic;
using Bond;
using Bond.Unity.Sv;
using Bond.Unity.Sv.Sa;
using SA;
using Sv.Bond;
using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using PortableClip = SA.Animation.ClipIndex;
using PortableClipMode = SA.Animation.ClipMode;
using PortableClipState = SA.Animation.ClipState;
using PortableMask = SA.Animation.MaskIndex;
using PortableWrap = SA.Animation.Wrap;

[assembly: UnityEngine.Scripting.AlwaysLinkAssembly]

namespace Bond.Unity.Sv.SaScene
{
    [InternalBufferCapacity(0)]
    public struct BondSaClip : IBufferElementData
    {
        public ClipState Value;
    }

    [UpdateInGroup(typeof(AnimationSystemGroup))]
    [UpdateBefore(typeof(CpuPoseSystem))]
    public partial struct BondSaClipsShownSystem : ISystem
    {
        EntityQuery charactersShowingBondClips;
        BufferTypeHandle<BondSaClip> clipsBondPlaysHandle;
        BufferTypeHandle<ClipState> clipsTheRigShowsHandle;

        public void OnCreate(ref SystemState state)
        {
            charactersShowingBondClips = state.GetEntityQuery(ComponentType.ReadOnly<BondSaClip>(), ComponentType.ReadWrite<ClipState>());
            clipsBondPlaysHandle = state.GetBufferTypeHandle<BondSaClip>(true);
            clipsTheRigShowsHandle = state.GetBufferTypeHandle<ClipState>();
            state.RequireForUpdate(charactersShowingBondClips);
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            clipsBondPlaysHandle.Update(ref state);
            clipsTheRigShowsHandle.Update(ref state);
            state.Dependency = new ShowBondClipsJob
            {
                ClipsBondPlays = clipsBondPlaysHandle,
                ClipsTheRigShows = clipsTheRigShowsHandle,
            }.ScheduleParallel(charactersShowingBondClips, state.Dependency);
        }

        [BurstCompile]
        struct ShowBondClipsJob : IJobChunk
        {
            [ReadOnly] public BufferTypeHandle<BondSaClip> ClipsBondPlays;
            public BufferTypeHandle<ClipState> ClipsTheRigShows;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                var clipsBondPlaysPerEntity = chunk.GetBufferAccessorRO(ref ClipsBondPlays);
                var clipsTheRigShowsPerEntity = chunk.GetBufferAccessor(ref ClipsTheRigShows);
                var entities = new ChunkEntityEnumerator(useEnabledMask, chunkEnabledMask, chunk.Count);
                while (entities.NextEntityIndex(out int entityInChunk))
                {
                    var clipsBondPlays = clipsBondPlaysPerEntity[entityInChunk];
                    var clipsTheRigShows = clipsTheRigShowsPerEntity[entityInChunk];
                    clipsTheRigShows.Clear();
                    for (int i = 0; i < clipsBondPlays.Length; i++)
                        clipsTheRigShows.Add(clipsBondPlays[i].Value);
                }
            }
        }
    }

    [UnityEngine.Scripting.Preserve]
    public sealed class BondSvSaSceneBridge : IBondSceneMotions
    {
        const int MaxClipsPlayingAtOnce = 8;

        sealed class Character
        {
            public int Unit;
            public uint Slot;
            public Entity Entity;
            public int ClipCount;
            public float TimeScale;
            public SaBridgeState Clips;
            public ClipState[] ShownBeforeBond;
            public bool Gone;
        }

        readonly World world;
        readonly EntityManager manager;
        readonly List<Character> characters;
        readonly Dictionary<uint, Character> characterOfSlot = new Dictionary<uint, Character>();
        readonly List<string> characterNames = new List<string>();
        readonly List<Edge> edgesOfOneCharacter = new List<Edge>(16);
        readonly HashSet<ulong> told = new HashSet<ulong>();
        readonly Action<string> note;
        bool disposed;

        BondSvSaSceneBridge(World world, List<Character> characters, Action<string> note)
        {
            this.world = world;
            manager = world.EntityManager;
            this.characters = characters;
            this.note = note;
            foreach (Character character in characters)
            {
                characterOfSlot.Add(character.Slot, character);
                characterNames.Add("unit " + character.Unit + " (" + character.ClipCount + (character.ClipCount == 1 ? " clip)" : " clips)"));
                MostClips = Math.Max(MostClips, character.ClipCount);
            }
        }

        public string Name => "com.sa.unity";

        public int MostClips { get; }

        public IReadOnlyList<string> Characters => characterNames;

        [UnityEngine.Scripting.Preserve]
        public static IBondHostBridge CreateForScene(World world, int[] unitSlots, int historyFrames, IReadOnlyList<IBondHostBridge> attached, Action<string> note)
        {
            if (world == null || !world.IsCreated || unitSlots == null) return null;
            EntityManager manager = world.EntityManager;
            var characters = new List<Character>();
            using (EntityQuery rigs = manager.CreateEntityQuery(
                       ComponentType.ReadOnly<BondUnit>(), ComponentType.ReadOnly<Rig>(),
                       ComponentType.ReadOnly<ClipAsset>(), ComponentType.ReadOnly<ClipState>()))
            using (NativeArray<Entity> entities = rigs.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity entity in entities)
                {
                    int unit = manager.GetComponentData<BondUnit>(entity).Index;
                    if (unit < 0 || unit >= unitSlots.Length) continue;
                    Character twin = characters.Find(c => c.Unit == unit);
                    if (twin != null)
                    {
                        note?.Invoke("two SA characters are unit " + unit + ": '" + NameOf(manager, twin.Entity) + "' and '" + NameOf(manager, entity) + "'. Give one of them another unit in its Bond Unit. Only the first one plays motions.");
                        continue;
                    }
                    characters.Add(Bind(manager, entity, unit, (uint)unitSlots[unit], historyFrames));
                }
            }
            if (characters.Count == 0) return null;
            characters.Sort((a, b) => a.Unit.CompareTo(b.Unit));

            BondSvSaBridge standIn = null;
            if (attached != null)
                for (int i = 0; i < attached.Count && standIn == null; i++)
                    standIn = attached[i] as BondSvSaBridge;
            foreach (Character character in characters)
                standIn?.PlayElsewhere(character.Slot);

            var bridge = new BondSvSaSceneBridge(world, characters, note);
            foreach (Character character in characters)
            {
                manager.AddBuffer<BondSaClip>(character.Entity);
                bridge.Show(character);
            }
            return bridge;
        }

        static Character Bind(EntityManager manager, Entity entity, int unit, uint slot, int historyFrames)
        {
            DynamicBuffer<ClipAsset> clipAssets = manager.GetBuffer<ClipAsset>(entity, true);
            var durations = new float[Math.Min(clipAssets.Length, ushort.MaxValue - 1)];
            for (int i = 0; i < durations.Length; i++)
                durations[i] = clipAssets[i].Value.IsCreated ? clipAssets[i].Value.Value.Duration : 0f;

            var character = new Character
            {
                Unit = unit,
                Slot = slot,
                Entity = entity,
                ClipCount = durations.Length,
                TimeScale = manager.HasComponent<TimeScale>(entity) ? manager.GetComponentData<TimeScale>(entity).Value : 1f,
                Clips = new SaBridgeState(durations, trackedEntities: 1, maxStatesPerEntity: MaxClipsPlayingAtOnce, snapshotWindow: Math.Max(64, historyFrames + 16)),
            };

            DynamicBuffer<ClipState> shown = manager.GetBuffer<ClipState>(entity, true);
            character.ShownBeforeBond = shown.AsNativeArray().ToArray();
            Span<PortableClipState> row = character.Clips.StatesOf(0);
            ref int playing = ref character.Clips.CountRef(0);
            playing = Math.Min(shown.Length, row.Length);
            for (int i = 0; i < playing; i++)
                row[i] = ToBond(shown[i]);
            return character;
        }

        static PortableClipState ToBond(in ClipState shown) => new PortableClipState
        {
            Clip = new PortableClip(shown.Clip.Index),
            Layer = shown.Layer,
            Mode = (PortableClipMode)shown.Mode,
            Mask = new PortableMask(shown.Mask.Index),
            Wrap = (PortableWrap)shown.Wrap,
            Synced = shown.Synced ? (byte)1 : (byte)0,
            MirrorFlag = shown.Mirror ? 1u : 0u,
            Phase = shown.Phase,
            Speed = shown.Speed,
            Weight = shown.Weight,
            Fade = shown.Fade,
            FadeRate = shown.FadeRate
        };

        static ClipState ToShown(in PortableClipState played, ReadOnlySpan<ClipAsset> clipAssets, ReadOnlySpan<MaskAsset> maskAssets) => new ClipState
        {
            Clip = played.Clip.IsNone ? ClipId.None : Names.ClipAt(clipAssets, played.Clip.Value),
            Layer = played.Layer,
            Mode = (ClipMode)played.Mode,
            Mask = played.Mask.Is(PortableMask.Full) ? MaskId.Full : Names.MaskAt(maskAssets, played.Mask.Value),
            Wrap = (Wrap)played.Wrap,
            Synced = played.Synced != 0,
            Mirror = played.MirrorFlag != 0,
            Phase = played.Phase,
            Speed = played.Speed,
            Weight = played.Weight,
            Fade = played.Fade,
            FadeRate = played.FadeRate
        };

        public SaBridgeState ClipsOf(int unit)
        {
            foreach (Character character in characters)
                if (character.Unit == unit) return character.Clips;
            return null;
        }

        public bool TryGetEntity(int unit, out Entity entity)
        {
            foreach (Character character in characters)
                if (character.Unit == unit)
                {
                    entity = character.Entity;
                    return true;
                }
            entity = Entity.Null;
            return false;
        }

        public void Handle(ref BondOp op, uint target)
        {
            if (!BondPorts.IsSa((byte)op.Kind) || !characterOfSlot.TryGetValue(target, out Character character)) return;
            bool namesAClip = op.Kind == (OpKind)BondPorts.SaPlayClip || op.Kind == (OpKind)BondPorts.SaTransition || op.Kind == (OpKind)BondPorts.SaStop;
            if (namesAClip && op.A >= character.ClipCount)
            {
                TellOnce(character, op.A, "unit " + character.Unit + " has no motion " + op.A + ": '" + NameOf(manager, character.Entity) + "' has " + character.ClipCount + ClipsItHas(character.ClipCount) + ". Bond leaves it as it is.");
                return;
            }
            var motion = new SaMotionBridge(character.Clips);
            motion.Handle(ref op, 0);
        }

        public void CaptureSnapshot(uint frame)
        {
            foreach (Character character in characters) character.Clips.CaptureSnapshot(frame);
        }

        public void Step(uint frame, float deltaTime, List<Edge> outEdges)
        {
            foreach (Character character in characters)
            {
                edgesOfOneCharacter.Clear();
                character.Clips.Step(deltaTime * character.TimeScale, edgesOfOneCharacter);
                foreach (Edge edge in edgesOfOneCharacter)
                    outEdges?.Add(new Edge(edge.Kind, BondPorts.SaClipEdge(edge.Id), character.Slot));
                Show(character);
            }
        }

        public bool CanRestore(uint frame)
        {
            foreach (Character character in characters)
                if (!character.Clips.CanRestore(frame)) return false;
            return true;
        }

        public bool RestoreSnapshot(uint frame)
        {
            bool restored = true;
            foreach (Character character in characters)
            {
                restored &= character.Clips.RestoreSnapshot(frame);
                Show(character);
            }
            return restored;
        }

        void Show(Character character)
        {
            if (character.Gone || disposed) return;
            if (!world.IsCreated || !manager.Exists(character.Entity) || !manager.HasBuffer<BondSaClip>(character.Entity))
            {
                character.Gone = true;
                note?.Invoke("unit " + character.Unit + "'s SA character was removed; its motions are no longer shown");
                return;
            }
            ReadOnlySpan<ClipAsset> clipAssets = manager.GetBuffer<ClipAsset>(character.Entity, true).AsNativeArray().AsReadOnlySpan();
            ReadOnlySpan<MaskAsset> maskAssets = manager.HasBuffer<MaskAsset>(character.Entity)
                ? manager.GetBuffer<MaskAsset>(character.Entity, true).AsNativeArray().AsReadOnlySpan()
                : ReadOnlySpan<MaskAsset>.Empty;
            DynamicBuffer<BondSaClip> shown = manager.GetBuffer<BondSaClip>(character.Entity);
            Span<PortableClipState> row = character.Clips.StatesOf(0);
            int playing = character.Clips.CountOf(0);
            shown.ResizeUninitialized(playing);
            for (int i = 0; i < playing; i++)
                shown[i] = new BondSaClip { Value = ToShown(row[i], clipAssets, maskAssets) };
        }

        static string ClipsItHas(int count) => count == 0 ? " clips" : count == 1 ? " clip (0)" : " clips (0 to " + (count - 1) + ")";

        void TellOnce(Character character, ushort clip, string text)
        {
            if (told.Add(((ulong)character.Slot << 16) | clip)) note?.Invoke(text);
        }

        static string NameOf(EntityManager manager, Entity entity)
        {
            string name = manager.GetName(entity);
            return string.IsNullOrEmpty(name) ? entity.ToString() : name;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (!world.IsCreated) return;
            foreach (Character character in characters)
            {
                if (!manager.Exists(character.Entity)) continue;
                if (manager.HasBuffer<BondSaClip>(character.Entity)) manager.RemoveComponent<BondSaClip>(character.Entity);
                if (!manager.HasBuffer<ClipState>(character.Entity)) continue;
                DynamicBuffer<ClipState> shown = manager.GetBuffer<ClipState>(character.Entity);
                shown.Clear();
                foreach (ClipState before in character.ShownBeforeBond) shown.Add(before);
            }
        }
    }
}
