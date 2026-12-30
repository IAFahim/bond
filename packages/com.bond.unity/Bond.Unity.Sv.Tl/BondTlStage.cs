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
            public int Unit;
            public uint Slot;
            public Entity Entity;
            public OwnClip[] Clips = Array.Empty<OwnClip>();
            public ushort[] Playing = new ushort[8];
            public int PlayingCount;
            public bool Asked;
            public bool Retired;
        }

        struct Frame
        {
            public uint Generation;
            public int Objects;
            public ulong Tick;
            public ulong Owed;
            public Edge[] Waiting;
            public int WaitingCount;
            public ushort[] Playing;
            public BondTlVisibleState Visible;
        }

        public readonly World World;
        public readonly BondTlClock Clock;

        readonly EntityManager manager;
        readonly EntityQuery visible;
        readonly EntityQuery library;
        readonly EntityQuery players;
        readonly TimelineCompanionOwners companions;
        readonly BondTlHistory history;
        readonly BondTlHistory spare = new BondTlHistory(1);
        readonly BondTlHistory before = new BondTlHistory(1);
        readonly Frame[] frames;
        readonly List<string> names = new List<string>();
        readonly Dictionary<int, Actor> actorOfUnit = new Dictionary<int, Actor>();
        readonly Dictionary<uint, Actor> actorOfSlot = new Dictionary<uint, Actor>();
        readonly List<Actor> actors = new List<Actor>();
        readonly HashSet<ulong> told = new HashSet<ulong>();
        readonly Action<string> note;
        readonly SystemHandle guard;
        Frame start;
        Frame undo;
        ulong shown;
        int replays;
        List<Edge> waiting = new List<Edge>(16);
        List<Edge> later = new List<Edge>(16);
        ushort[] liveIds = new ushort[16];
        ushort[] nowPlaying = new ushort[8];
        readonly List<BondSvCue> cues = new List<BondSvCue>(8);
        ulong cuedThrough;
        bool disposed;

        BondTlStage(World world, List<(int Unit, Entity Entity)> bound, int[] unitSlots, int historyFrames, int framesPerSecond, Action<string> note)
        {
            World = world;
            this.note = note;
            manager = world.EntityManager;
            visible = BondTlVisibleState.Query(manager);
            library = manager.CreateEntityQuery(ComponentType.ReadOnly<TimelineLibrary>());
            players = manager.CreateEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Playback>() },
                Options = EntityQueryOptions.IncludeDisabledEntities | EntityQueryOptions.IncludePrefab
            });
            int window = Math.Max(8, historyFrames);
            history = new BondTlHistory(window);
            frames = new Frame[window];
            var owned = new List<Entity>(bound.Count);
            foreach ((int unit, Entity entity) in bound)
            {
                owned.Add(entity);
                var actor = new Actor { Unit = unit, Slot = (uint)unitSlots[unit], Entity = entity };
                actorOfUnit.Add(unit, actor);
                actorOfSlot.Add(actor.Slot, actor);
                actors.Add(actor);
            }
            companions = new TimelineCompanionOwners(manager, owned);
            uint rate = NameClips();
            foreach (Actor actor in actors) actor.PlayingCount = Collect(actor, ref actor.Playing);
            start.Generation = Generation;
            start.Visible.Capture(manager, visible, this);
            spare.Capture(manager, 0);
            Clock = new BondTlClock(world.GetOrCreateSystemManaged<TlSimulationGroup>(), rate, (uint)Math.Max(1, framesPerSecond), AfterTick);
            guard = BondTlStageGuard.Watch(world, this);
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
            var rateManager = world.GetOrCreateSystemManaged<TlSimulationGroup>().RateManager;
            if (rateManager is BondTlClock)
            {
                Error("another playground already runs the timelines of world '" + world.Name + "'. Keep one playground per world. This one starts without the scene's timelines.");
                return null;
            }
            if (rateManager != null)
            {
                Error("the timeline group in world '" + world.Name + "' already has a rate manager. This playground starts without the scene's timelines.");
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

        bool DrivesTimelines => !disposed && Clock.OwnsGroup;

        internal bool IsBound(int unit, Entity entity) =>
            actorOfUnit.TryGetValue(unit, out Actor actor) && actor.Entity == entity && !actor.Retired;

        bool OwnsActor(Actor actor)
        {
            if (actor.Retired || !manager.Exists(actor.Entity)) return false;
            if (manager.HasComponent<BondUnit>(actor.Entity) && manager.GetComponentData<BondUnit>(actor.Entity).Index == actor.Unit)
                return true;
            actor.Retired = true;
            return false;
        }

        public bool TryGetEntity(int unit, out Entity entity)
        {
            entity = Entity.Null;
            if (!DrivesTimelines || !actorOfUnit.TryGetValue(unit, out Actor actor) || !OwnsActor(actor)) return false;
            entity = actor.Entity;
            return true;
        }

        public void Handle(ref BondOp op, uint target)
        {
            if (!DrivesTimelines) return;
            ushort clip = BondTlHost.TimelineOf(op);
            if (target == BondIds.NoSlot)
            {
                if (IsNews(target, clip)) Tell("a rule asked for " + Shown(clip) + " but named no unit to play it on.");
                return;
            }
            if (!actorOfSlot.TryGetValue(target, out Actor actor) || !OwnsActor(actor) || !manager.HasBuffer<TimelineRequest>(actor.Entity))
            {
                if (IsNews(target, clip)) Tell("slot " + target + " has no object in the scene that can play a timeline. Add a Bond Unit to an object with a Playable Director.");
                return;
            }
            ushort live = clip == 0 ? (ushort)0 : LiveIdOf(actor, clip);
            if (clip != 0 && live == 0)
            {
                if (IsNews(target, clip)) Tell("'" + NameOf(manager, actor.Entity) + "' has no timeline called " + Shown(clip) + ". Add it to Also Plays on its Playable Director.");
                return;
            }
            BondOp request = op;
            request.A = live;
            actor.Asked = true;
            BondTlHost.Request(manager.GetBuffer<TimelineRequest>(actor.Entity), request);
        }

        public void Step(uint frame, List<Edge> outEdges)
        {
            if (!DrivesTimelines) return;
            Clock.Allow(frame);
            later.Clear();
            for (int i = 0; i < waiting.Count; i++)
                if (EndedBefore(i)) later.Add(waiting[i]);
                else outEdges?.Add(waiting[i]);
            (waiting, later) = (later, waiting);
        }

        bool EndedBefore(int at)
        {
            Edge edge = waiting[at];
            for (int i = 0; i < at; i++)
                if (waiting[i].Kind == EdgeKind.ClipEnd && waiting[i].Id == edge.Id && waiting[i].Slot == edge.Slot) return true;
            return false;
        }

        public void Capture(uint frame)
        {
            if (!DrivesTimelines) return;
            Clock.CatchUpTo(frame);
            history.Capture(manager, frame);
            Save(ref frames[frame % (uint)frames.Length]);
        }

        public bool CanRestore(uint frame) => DrivesTimelines && history.Has(frame) && SameObjects(in frames[frame % (uint)frames.Length]);

        public bool HasOtherObjects(uint frame) => DrivesTimelines && history.Has(frame) && !SameObjects(in frames[frame % (uint)frames.Length]);

        bool SameObjects(in Frame then) =>
            then.Generation == Generation && then.Objects == players.CalculateEntityCountWithoutFiltering() &&
            then.Visible.PlayersExist(manager) && BindingsUnchanged();

        bool BindingsUnchanged()
        {
            bool missing = false;
            bool unchanged = true;
            foreach (var pair in actorOfUnit)
            {
                Entity player = pair.Value.Entity;
                if (!manager.Exists(player))
                {
                    missing = true;
                    continue;
                }
                if (!OwnsActor(pair.Value)) unchanged = false;
            }
            if (!unchanged) return false;
            if (!missing) return true;
            using var units = manager.CreateEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<BondUnit>() },
                Options = EntityQueryOptions.IncludeDisabledEntities
            });
            using NativeArray<BondUnit> current = units.ToComponentDataArray<BondUnit>(Allocator.Temp);
            foreach (var unit in current)
                if (actorOfUnit.TryGetValue(unit.Index, out Actor original) && !manager.Exists(original.Entity))
                    return false;
            return true;
        }

        public bool Restore(uint frame)
        {
            if (!CanRestore(frame) || !history.Restore(manager, frame, companions)) return false;
            Load(in frames[frame % (uint)frames.Length]);
            return true;
        }

        public bool PrepareRestore(uint frame)
        {
            if (!CanRestore(frame)) return false;
            before.Capture(manager, 0);
            Save(ref undo);
            if (Restore(frame)) return true;
            CancelRestore();
            return false;
        }

        public void CancelRestore()
        {
            if (DrivesTimelines && SameObjects(in undo) && before.Restore(manager, 0, companions)) Load(in undo);
        }

        public void BeginReplay()
        {
            if (replays++ == 0) shown = Clock.Tick;
        }

        public void EndReplay()
        {
            if (--replays == 0 && DrivesTimelines) Clock.RunTo(shown);
        }

        void Save(ref Frame into)
        {
            into.Generation = Generation;
            into.Objects = players.CalculateEntityCountWithoutFiltering();
            into.Tick = Clock.Tick;
            into.Owed = Clock.Owed;
            if (into.Waiting == null || into.Waiting.Length < waiting.Count) into.Waiting = new Edge[Math.Max(8, waiting.Count * 2)];
            waiting.CopyTo(into.Waiting);
            into.WaitingCount = waiting.Count;
            int room = 0;
            foreach (Actor actor in actors)
            {
                OwnsActor(actor);
                room += 1 + actor.PlayingCount;
            }
            if (into.Playing == null || into.Playing.Length < room) into.Playing = new ushort[room + actors.Count * 2];
            int at = 0;
            foreach (Actor actor in actors)
            {
                into.Playing[at++] = (ushort)actor.PlayingCount;
                Array.Copy(actor.Playing, 0, into.Playing, at, actor.PlayingCount);
                at += actor.PlayingCount;
            }
            into.Visible.Capture(manager, visible, this);
        }

        void Load(in Frame from)
        {
            from.Visible.Restore(manager);
            waiting.Clear();
            for (int i = 0; i < from.WaitingCount; i++) waiting.Add(from.Waiting[i]);
            Clock.Set(from.Tick, from.Owed);
            int at = 0;
            foreach (Actor actor in actors)
            {
                actor.PlayingCount = from.Playing[at++];
                if (actor.Playing.Length < actor.PlayingCount) actor.Playing = new ushort[actor.PlayingCount * 2];
                Array.Copy(from.Playing, at, actor.Playing, 0, actor.PlayingCount);
                at += actor.PlayingCount;
            }
        }

        public void TakeCues(List<BondSvCue> into)
        {
            into.AddRange(cues);
            cues.Clear();
        }

        void AfterTick()
        {
            if (disposed) return;
            bool fresh = Clock.Tick > cuedThrough;
            if (fresh) cuedThrough = Clock.Tick;
            foreach (Actor actor in actors)
            {
                bool owned = OwnsActor(actor);
                if (owned) ReadCues(actor, fresh);
                int now = owned ? Collect(actor, ref nowPlaying) : 0;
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

        void ReadCues(Actor actor, bool fresh)
        {
            if (!manager.HasComponent<BondCueInbox>(actor.Entity)) return;
            BondCueInbox inbox = manager.GetComponentData<BondCueInbox>(actor.Entity);
            if (inbox.Count == 0) return;
            for (int i = 0; fresh && i < inbox.Count; i++)
            {
                BondCuePulse pulse = inbox.At(i);
                if (pulse.Direction <= 0) continue;
                if (pulse.Cue.Action == BondCueAction.PackCommand)
                    cues.Add(new BondSvCue { Slot = actor.Slot, Command = pulse.Cue.ToCommand() });
                else if (IsNews(actor.Slot, ushort.MaxValue))
                    Tell("'" + NameOf(manager, actor.Entity) + "' has a Bond/Command clip set to " + pulse.Cue.Action + ", which only the arena runs. Set its Action to Pack Command and pick a verb.");
            }
            inbox.Clear();
            manager.SetComponentData(actor.Entity, inbox);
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
                    Tell("'" + NameOf(manager, actor.Entity) + "' has a Bond Unit but no Tl timeline to play. Give it a Playable Director with a timeline made by Create > Tl > Timeline.");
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

        bool IsNews(uint slot, ushort clip) => told.Add(((ulong)slot << 16) | clip);

        void Tell(string text) => note?.Invoke("tl: " + text);

        static void Error(string text) => UnityEngine.Debug.LogError("Bond: " + text);

        static string NameOf(EntityManager manager, Entity entity)
        {
            string name = manager.GetName(entity);
            return string.IsNullOrEmpty(name) ? entity.ToString() : name;
        }

        public void Dispose()
        {
            if (disposed) return;
            BondTlStageGuard.Leave(World, guard);
            manager.CompleteAllTrackedJobs();
            if (Clock.OwnsGroup && BindingsUnchanged())
            {
                if (start.Generation != Generation || !spare.Restore(manager, 0, companions)) StopWhatWasAsked();
                start.Visible.Restore(manager);
            }
            Free();
        }

        void StopWhatWasAsked()
        {
            bool stops = false;
            foreach (Actor actor in actors)
            {
                if (!actor.Asked || !manager.Exists(actor.Entity) || !manager.HasBuffer<TimelineRequest>(actor.Entity)) continue;
                manager.GetBuffer<TimelineRequest>(actor.Entity).Add(TimelineRequest.StopAll(-1));
                stops = true;
            }
            if (!stops) return;
            Clock.RunOneMore();
            manager.CompleteAllTrackedJobs();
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
            Clock.Release();
            visible.Dispose();
            library.Dispose();
            players.Dispose();
            history.Dispose();
            spare.Dispose();
            before.Dispose();
            start.Visible.Dispose();
            undo.Visible.Dispose();
            for (int i = 0; i < frames.Length; i++) frames[i].Visible.Dispose();
        }
    }
}
