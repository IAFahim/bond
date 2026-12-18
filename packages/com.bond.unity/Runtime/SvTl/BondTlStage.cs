using System;
using System.Collections.Generic;
using System.Text;
using Bond;
using Bond.Unity.Timeline;
using Tl;
using Tl.Unity;
using Unity.Collections;
using Unity.Entities;
using Unity.Scenes;
using Playback = Tl.Unity.Playback;

namespace Bond.Unity.Sv.Tl
{
    public sealed class BondTlStage : IDisposable
    {
        const int MaxNameBytes = 255;
        const uint DefaultTicksPerSecond = 60;

        struct OwnClip
        {
            public ushort Clip;
            public global::Unity.Entities.Hash128 Asset;
        }

        sealed class Actor
        {
            public uint Slot;
            public Entity Entity;
            public OwnClip[] Clips = Array.Empty<OwnClip>();
            public ushort[] Playing = new ushort[8];
            public int PlayingCount;
        }

        struct Frame
        {
            public uint Generation;
            public Edge[] Waiting;
            public int WaitingCount;
            public BondTlVisibleState Visible;
        }

        public readonly World World;
        public readonly BondTlClock Clock;

        readonly EntityManager manager;
        readonly EntityQuery visible;
        readonly EntityQuery library;
        readonly BondTlHistory history;
        readonly BondTlHistory spare = new BondTlHistory(1);
        readonly Frame[] frames;
        readonly List<string> names = new List<string>();
        readonly Dictionary<int, Actor> actorOfUnit = new Dictionary<int, Actor>();
        readonly Dictionary<uint, Actor> actorOfSlot = new Dictionary<uint, Actor>();
        readonly List<Actor> actors = new List<Actor>();
        readonly List<Edge> waiting = new List<Edge>(16);
        readonly HashSet<ulong> told = new HashSet<ulong>();
        readonly Action<string> note;
        readonly BondTlStageGuard guard;
        Frame start;
        Frame undo;
        uint undoFrame;
        ushort[] liveIds = new ushort[16];
        ushort[] nowPlaying = new ushort[8];
        bool disposed;

        BondTlStage(World world, List<(int Unit, Entity Entity)> bound, int[] unitSlots, int historyFrames, int framesPerSecond, Action<string> note)
        {
            World = world;
            this.note = note;
            manager = world.EntityManager;
            visible = BondTlVisibleState.Query(manager);
            library = manager.CreateEntityQuery(ComponentType.ReadOnly<TimelineLibrary>());
            int window = Math.Max(8, historyFrames);
            history = new BondTlHistory(window);
            frames = new Frame[window];
            foreach ((int unit, Entity entity) in bound)
            {
                var actor = new Actor { Slot = (uint)unitSlots[unit], Entity = entity };
                actorOfUnit.Add(unit, actor);
                actorOfSlot.Add(actor.Slot, actor);
                actors.Add(actor);
            }
            uint rate = NameClips();
            foreach (Actor actor in actors) actor.PlayingCount = Collect(actor, ref actor.Playing);
            start.Generation = Generation;
            start.Visible.Capture(manager, visible);
            spare.Capture(manager, 0);
            Clock = new BondTlClock(world.GetOrCreateSystemManaged<TlSimulationGroup>(), rate, (uint)Math.Max(1, framesPerSecond), AfterTick);
            guard = world.AddSystemManaged(new BondTlStageGuard { Stage = this });
        }

        public IReadOnlyList<string> ClipNames => names;

        public uint Generation => library.IsEmptyIgnoreFilter ? 0u : library.GetSingleton<TimelineLibrary>().Generation;

        public static BondTlStage Create(World world, int[] unitSlots, int historyFrames, int framesPerSecond, Action<string> note)
        {
            if (world == null || !world.IsCreated || unitSlots == null) return null;
            EntityManager manager = world.EntityManager;
            using EntityQuery units = manager.CreateEntityQuery(ComponentType.ReadOnly<BondUnit>());
            using NativeArray<Entity> entities = units.ToEntityArray(Allocator.Temp);
            var bound = new List<(int Unit, Entity Entity)>(entities.Length);
            foreach (Entity entity in entities)
            {
                int unit = manager.GetComponentData<BondUnit>(entity).Index;
                if (unit < 0 || unit >= unitSlots.Length)
                {
                    Error("Bond Unit on '" + NameOf(manager, entity) + "' is unit " + unit + ", but the cast has " + unitSlots.Length + " units. Pick one of them in its Inspector. The object is left alone.");
                    continue;
                }
                int twin = bound.FindIndex(b => b.Unit == unit);
                if (twin >= 0)
                {
                    Error("Two objects are unit " + unit + ": '" + NameOf(manager, bound[twin].Entity) + "' and '" + NameOf(manager, entity) + "'. Give one of them another unit in its Bond Unit. Only the first one is used.");
                    continue;
                }
                bound.Add((unit, entity));
            }
            if (bound.Count == 0) return null;
            if (world.GetOrCreateSystemManaged<TlSimulationGroup>().RateManager is BondTlClock)
            {
                Error("another playground already runs the timelines of world '" + world.Name + "'. Keep one playground per world. This one starts without the scene's timelines.");
                return null;
            }
            bound.Sort((a, b) => a.Unit.CompareTo(b.Unit));
            return new BondTlStage(world, bound, unitSlots, historyFrames, framesPerSecond, note);
        }

        public static bool IsLoading(World world)
        {
            if (world == null || !world.IsCreated) return false;
            EntityManager manager = world.EntityManager;
            using (EntityQuery scenes = manager.CreateEntityQuery(ComponentType.ReadOnly<SceneReference>(), ComponentType.ReadOnly<RequestSceneLoaded>()))
            using (NativeArray<Entity> wanted = scenes.ToEntityArray(Allocator.Temp))
                foreach (Entity scene in wanted)
                    if (SceneSystem.GetSceneStreamingState(world.Unmanaged, scene) == SceneSystem.SceneStreamingState.Loading) return true;
            if (world.Unmanaged.GetExistingUnmanagedSystem<TlTimelineRegisterSystem>() == SystemHandle.Null) return false;
            using EntityQuery unregistered = manager.CreateEntityQuery(ComponentType.ReadOnly<TlTimelineSet>(), ComponentType.ReadOnly<TlUnregistered>());
            return !unregistered.IsEmpty;
        }

        public bool TryGetEntity(int unit, out Entity entity)
        {
            entity = Entity.Null;
            if (disposed || !actorOfUnit.TryGetValue(unit, out Actor actor) || !manager.Exists(actor.Entity)) return false;
            entity = actor.Entity;
            return true;
        }

        public void Handle(ref BondOp op, uint target)
        {
            if (disposed) return;
            uint slot = target == BondIds.NoSlot ? 0u : target;
            ushort clip = BondTlHost.TimelineOf(op);
            if (!actorOfSlot.TryGetValue(slot, out Actor actor) || !manager.Exists(actor.Entity) || !manager.HasBuffer<TimelineRequest>(actor.Entity))
            {
                Tell(slot, clip, "slot " + slot + " has no object in the scene that can play a timeline. Add a Bond Unit to an object with a Playable Director.");
                return;
            }
            ushort live = 0;
            if (clip != 0)
            {
                live = LiveIdOf(actor, clip);
                if (live == 0)
                {
                    Tell(slot, clip, "'" + NameOf(manager, actor.Entity) + "' has no timeline called " + Shown(clip) + ". Add it to Also Plays on its Playable Director.");
                    return;
                }
            }
            BondOp request = op;
            request.A = live;
            BondTlHost.Request(manager.GetBuffer<TimelineRequest>(actor.Entity), request);
        }

        public void Step(uint frame, List<Edge> outEdges)
        {
            if (disposed) return;
            Clock.Allow(frame);
            outEdges?.AddRange(waiting);
            waiting.Clear();
        }

        public void Capture(uint frame)
        {
            if (disposed) return;
            Clock.CatchUpTo(frame);
            history.Capture(manager, frame);
            Save(ref frames[frame % (uint)frames.Length]);
        }

        public bool CanRestore(uint frame) => !disposed && history.Has(frame) && frames[frame % (uint)frames.Length].Generation == Generation;

        public bool WasReplaced(uint frame) => !disposed && history.Has(frame) && frames[frame % (uint)frames.Length].Generation != Generation;

        public bool Restore(uint frame)
        {
            if (!CanRestore(frame) || !history.Restore(manager, frame)) return false;
            Load(in frames[frame % (uint)frames.Length], frame);
            return true;
        }

        public bool PrepareRestore(uint frame, uint now)
        {
            if (!CanRestore(frame)) return false;
            undoFrame = now;
            Clock.CatchUpTo(now);
            history.Capture(manager, now);
            Save(ref undo);
            return Restore(frame);
        }

        public void CancelRestore()
        {
            if (history.Restore(manager, undoFrame)) Load(in undo, undoFrame);
        }

        void Save(ref Frame into)
        {
            into.Generation = Generation;
            if (into.Waiting == null || into.Waiting.Length < waiting.Count) into.Waiting = new Edge[Math.Max(8, waiting.Count * 2)];
            waiting.CopyTo(into.Waiting);
            into.WaitingCount = waiting.Count;
            into.Visible.Capture(manager, visible);
        }

        void Load(in Frame from, uint frame)
        {
            from.Visible.Restore(manager);
            waiting.Clear();
            for (int i = 0; i < from.WaitingCount; i++) waiting.Add(from.Waiting[i]);
            Clock.Set(frame);
            foreach (Actor actor in actors) actor.PlayingCount = Collect(actor, ref actor.Playing);
        }

        void AfterTick()
        {
            if (disposed) return;
            foreach (Actor actor in actors)
            {
                int now = Collect(actor, ref nowPlaying);
                ushort[] was = actor.Playing;
                int b = 0, a = 0;
                while (b < actor.PlayingCount || a < now)
                {
                    if (a >= now || (b < actor.PlayingCount && was[b] < nowPlaying[a])) waiting.Add(new Edge(EdgeKind.ClipEnd, was[b++], actor.Slot));
                    else if (b >= actor.PlayingCount || nowPlaying[a] < was[b]) waiting.Add(new Edge(EdgeKind.ClipStart, nowPlaying[a++], actor.Slot));
                    else { a++; b++; }
                }
                actor.Playing = nowPlaying;
                actor.PlayingCount = now;
                nowPlaying = was;
            }
        }

        int Collect(Actor actor, ref ushort[] into)
        {
            if (actor.Clips.Length == 0 || !manager.Exists(actor.Entity) || !manager.HasBuffer<Playback>(actor.Entity)) return 0;
            int live = BondTlWorld.CollectPlayingSorted(manager.GetBuffer<Playback>(actor.Entity, true), ref liveIds);
            if (into.Length < live) into = new ushort[Math.Max(live, into.Length * 2)];
            DynamicBuffer<TlTimelineSet> set = manager.GetBuffer<TlTimelineSet>(actor.Entity, true);
            int count = 0;
            for (int i = 0; i < live; i++)
            {
                ushort clip = ClipOf(actor, set, liveIds[i]);
                if (clip == 0) continue;
                int at = count++;
                for (; at > 0 && into[at - 1] > clip; at--) into[at] = into[at - 1];
                into[at] = clip;
            }
            return count;
        }

        static ushort ClipOf(Actor actor, DynamicBuffer<TlTimelineSet> set, ushort live)
        {
            for (int i = 0; i < set.Length; i++)
            {
                if (set[i].Id != live || !set[i].Blob.IsCreated) continue;
                global::Unity.Entities.Hash128 asset = set[i].Blob.Value.Asset;
                foreach (OwnClip own in actor.Clips)
                    if (own.Asset == asset) return own.Clip;
            }
            return 0;
        }

        ushort LiveIdOf(Actor actor, ushort clip)
        {
            foreach (OwnClip own in actor.Clips)
            {
                if (own.Clip != clip) continue;
                DynamicBuffer<TlTimelineSet> set = manager.GetBuffer<TlTimelineSet>(actor.Entity, true);
                for (int i = 0; i < set.Length; i++)
                    if (set[i].Blob.IsCreated && set[i].Blob.Value.Asset == own.Asset) return set[i].Id;
            }
            return 0;
        }

        uint NameClips()
        {
            uint rate = 0;
            var found = new List<(Actor Actor, string Name, global::Unity.Entities.Hash128 Asset)>();
            var distinct = new SortedSet<string>(StringComparer.Ordinal);
            foreach (Actor actor in actors)
            {
                if (!manager.HasBuffer<TlTimelineSet>(actor.Entity))
                {
                    Tell(actor.Slot, 0, "'" + NameOf(manager, actor.Entity) + "' has a Bond Unit but no Tl timeline to play. Give it a Playable Director with a timeline made by Create > Tl > Timeline.");
                    continue;
                }
                DynamicBuffer<TlTimelineSet> set = manager.GetBuffer<TlTimelineSet>(actor.Entity, true);
                for (int i = 0; i < set.Length; i++)
                {
                    if (!set[i].Blob.IsCreated) continue;
                    ref TlTimelineBlob blob = ref set[i].Blob.Value;
                    if (rate == 0) rate = blob.TickRate;
                    string name = TlTimelineBlobs.NameOf(ref blob);
                    global::Unity.Entities.Hash128 asset = blob.Asset;
                    if (!IsSayable(name))
                    {
                        Error("The timeline '" + name + "' on '" + NameOf(manager, actor.Entity) + "' has a name a rule cannot say. Rename the asset without quotes or line breaks, to at most " + MaxNameBytes + " bytes.");
                        continue;
                    }
                    int twin = found.FindIndex(f => f.Actor == actor && f.Name == name);
                    if (twin >= 0)
                    {
                        if (found[twin].Asset != asset)
                            Error("'" + NameOf(manager, actor.Entity) + "' has two different timelines called '" + name + "'. Rename one of them: a rule would not know which one to play. The first one is used.");
                        continue;
                    }
                    found.Add((actor, name, asset));
                    distinct.Add(name);
                }
            }
            foreach (string name in distinct)
                if (names.Count < BondSceneClips.MaxClips) names.Add(name);
            foreach (Actor actor in actors)
            {
                var own = new List<OwnClip>();
                foreach ((Actor by, string name, global::Unity.Entities.Hash128 asset) in found)
                {
                    int index = by == actor ? names.IndexOf(name) : -1;
                    if (index >= 0) own.Add(new OwnClip { Clip = (ushort)(BondSceneClips.FirstId + index), Asset = asset });
                }
                actor.Clips = own.ToArray();
            }
            return rate == 0 ? DefaultTicksPerSecond : rate;
        }

        static bool IsSayable(string name)
        {
            if (string.IsNullOrEmpty(name) || Encoding.UTF8.GetByteCount(name) > MaxNameBytes) return false;
            foreach (char c in name)
                if (c < ' ' || c == '"') return false;
            return true;
        }

        string Shown(ushort clip)
        {
            int index = BondSceneClips.IndexOf(clip, names.Count);
            return index >= 0 ? "'" + names[index] + "'" : "number " + clip;
        }

        void Tell(uint slot, ushort clip, string text)
        {
            if (told.Add(((ulong)slot << 16) | clip)) note?.Invoke("tl: " + text);
        }

        static void Error(string text) => UnityEngine.Debug.LogError("Bond: " + text);

        static string NameOf(EntityManager manager, Entity entity)
        {
            string name = manager.GetName(entity);
            return string.IsNullOrEmpty(name) ? entity.ToString() : name;
        }

        public void Dispose()
        {
            if (disposed) return;
            guard.Stage = null;
            World.DestroySystemManaged(guard);
            manager.CompleteAllTrackedJobs();
            Clock.Release();
            if (start.Generation == Generation && spare.Restore(manager, 0)) start.Visible.Restore(manager);
            else
                foreach (Actor actor in actors)
                    if (manager.Exists(actor.Entity) && manager.HasBuffer<TimelineRequest>(actor.Entity))
                        manager.GetBuffer<TimelineRequest>(actor.Entity).Add(TimelineRequest.StopAll(-1));
            Free();
        }

        internal void WorldCloses()
        {
            if (disposed) return;
            manager.CompleteAllTrackedJobs();
            Free();
        }

        void Free()
        {
            disposed = true;
            visible.Dispose();
            library.Dispose();
            history.Dispose();
            spare.Dispose();
            start.Visible.Dispose();
            undo.Visible.Dispose();
            for (int i = 0; i < frames.Length; i++) frames[i].Visible.Dispose();
        }
    }
}
