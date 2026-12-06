using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Bond.Author;
using Unity.Burst;

namespace Bond.Unity
{
    /// <summary>Stable numeric identifiers shared across Bond runtime, authoring, presets, and HUD.</summary>
    public static class BondArenaIds
    {
        public const ushort VerbHit = 0;
        public const ushort VerbHeal = 1;
        public const ushort VerbShield = 2;
        public const ushort VerbThorns = 3;
        public const ushort VerbSpeed = 4;
        public const ushort VerbInvisible = 5;
        public const ushort VerbMoveTo = 6;
        public const ushort VerbSlowMo = 7;
        public const ushort VerbNuke = 8;
        public const ushort VerbRevokeShield = 9;
        public const ushort VerbRevokeAll = 10;
        public const ushort VerbDamagePulse = 11;
        public const ushort VerbAreaEnter = 12;
        public const ushort VerbAreaLeave = 13;
        public const ushort VerbArmReactor = 14;
        public const ushort VerbUndo = 15;
        public const int VerbCount = 16;

        public const ushort LaneHealth = 0;
        public const ushort LaneMaxHealth = 1;
        public const ushort LaneShield = 2;
        public const ushort LaneSpeed = 3;
        public const ushort LaneThorns = 4;
        public const ushort LanePosX = 5;
        public const ushort LanePosY = 6;
        public const ushort LaneInvuln = 7;
        public const int LaneCount = 8;

        public const ushort EventLowHealth = 0;
        public const ushort EventShielded = 1;
        public const ushort EventInvisible = 2;
        public const ushort EventEnraged = 3;
        public const int EventCount = 4;

        public const ushort InputHit = 0;
        public const ushort InputCast = 1;
        public const ushort InputTimelinePulse = 2;
        public const int InputCount = 3;

        public const ushort ClipIntro = 0;
        public const ushort ClipBarrage = 1;
        public const ushort ClipSlowMo = 2;
        public const int ClipCount = 3;

        public const ushort AreaArena = 0;
        public const ushort AreaCenter = 1;
        public const int AreaCount = 2;

        public const ushort TemplateHero = 0;
        public const ushort TemplateKnight = 1;
        public const ushort TemplateTurret = 2;
        public const int TemplateCount = 3;

        public const ushort IssuerDev = 0;
        public const ushort IssuerPlayer = 1;
        public const ushort IssuerTimeline = 2;
        public const ushort IssuerReactor = BondIds.ReactorIssuer;

        public const byte ClsIdxDesigner = 0;
        public const byte ClsIdxDev = 1;
        public const byte ClsIdxPlayer = 2;
        public const byte ClsIdxScript = 3;
        public const byte ClsIdxReactor = 7;

        public const ushort ClsDesigner = 1 << ClsIdxDesigner;
        public const ushort ClsDev = 1 << ClsIdxDev;
        public const ushort ClsPlayer = 1 << ClsIdxPlayer;
        public const ushort ClsScript = 1 << ClsIdxScript;
        public const ushort ClsReactor = 1 << ClsIdxReactor;

        public const byte FlagInvisible = 1 << 0;
        public const byte FlagInvuln = 1 << 1;
        public const byte FlagMoving = 1 << 2;

        public const byte EvBitLowHealth = 1 << 0;
        public const byte EvBitShielded = 1 << 1;
        public const byte EvBitInvisible = 1 << 2;
        public const byte EvBitEnraged = 1 << 3;
    }

    /// <summary>Verbatim [BurstDiscard] sentinel proving Burst execution never fell back to managed code.</summary>
    public static unsafe class BondBurstProbe
    {
        public const int Unseen = 0;
        public const int Burst = 1;
        public const int Managed = 2;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Mark(int* probe)
        {
            *probe = Burst;
            MarkManaged(probe);
        }

        [BurstDiscard]
        private static void MarkManaged(int* probe)
        {
            *probe = Managed;
        }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public unsafe struct BondUnitState
    {
        public const int MaxUnitMods = 16;

        public uint Id;
        public ushort Template;
        public byte Team;
        public byte Alive;

        public int Health;
        public int MaxHealth;
        public int BaseSpeed;
        public int Shield;
        public int ShieldAbsorbed;
        public int Thorns;
        public int Speed;

        public int PosX;
        public int PosY;
        public int TargetX;
        public int TargetY;
        public int VelX;
        public int VelY;

        public uint LastAttacker;
        public byte Flags;
        public byte EventMask;
        public byte AreaMask;
        public byte HitFlash;

        public byte HealFlash;
        public byte ShieldFlash;
        public byte ModCount;
        public byte _pad;

        public fixed uint ModGrant[MaxUnitMods];
        public fixed ushort ModLane[MaxUnitMods];
        public fixed int ModAmount[MaxUnitMods];
        internal int InvisibleGrants;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct BondSnapshotMeta
    {
        public uint Frame;
        public int TimeScaleBp;
        public uint EdgeCount;
        public ulong WorldHash;
        public byte Valid;
        public byte _p0;
        public byte _p1;
        public byte _p2;
    }

    public enum BondTraceKind : byte
    {
        Info = 0,
        Command = 1,
        Rule = 2,
        Rewind = 3,
        Host = 4,
        Rejected = 5,
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public unsafe struct BondTraceEntry
    {
        public const int MaxTextBytes = 96;
        public uint Frame;
        public uint Value;
        public BondTraceKind Kind;
        public byte Verdict;
        public byte Reason;
        public byte Length;
        public ulong StateHash;
        public fixed byte Text[MaxTextBytes];
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct BondNameEntry
    {
        public NameKind Kind;
        public byte _pad0;
        public ushort Offset;
        public ushort Length;
        public ushort _pad1;
        public uint Id;
    }

    public unsafe struct BondArenaRuleNames : IRuleNames
    {
        public BondNameEntry* Entries;
        public byte* Chars;
        public int Count;

        public int NameOf(NameKind kind, uint id, Span<byte> destination)
        {
            for (int i = 0; i < Count; i++)
            {
                BondNameEntry* e = Entries + i;
                if (e->Kind == kind && e->Id == id)
                {
                    int len = e->Length;
                    if (len > destination.Length) return -1;
                    byte* src = Chars + e->Offset;
                    for (int k = 0; k < len; k++) destination[k] = src[k];
                    return len;
                }
            }
            return -1;
        }

        public bool Find(NameKind kind, ReadOnlySpan<byte> name, out uint id)
        {
            id = 0;
            if (name.IsEmpty) return false;
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < Count; i++)
                {
                    BondNameEntry* e = Entries + i;
                    if (e->Kind != kind || e->Length != name.Length) continue;
                    byte* src = Chars + e->Offset;
                    bool match = true;
                    for (int k = 0; k < name.Length; k++)
                    {
                        byte a = src[k];
                        byte b = name[k];
                        if (pass == 0)
                        {
                            if (a != b) { match = false; break; }
                        }
                        else
                        {
                            if (ToLowerAscii(a) != ToLowerAscii(b)) { match = false; break; }
                        }
                    }
                    if (match)
                    {
                        id = e->Id;
                        return true;
                    }
                }
            }
            return false;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static byte ToLowerAscii(byte c)
        {
            return (c >= (byte)'A' && c <= (byte)'Z') ? (byte)(c + 32) : c;
        }
    }

    public unsafe struct BondArenaReader : IStateReader
    {
        public BondUnitState* Units;
        public int UnitCount;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int Read(uint slot, ushort lane)
        {
            if (slot >= (uint)UnitCount) return 0;
            BondUnitState* u = Units + slot;
            switch (lane)
            {
                case BondArenaIds.LaneHealth: return u->Health;
                case BondArenaIds.LaneMaxHealth: return u->MaxHealth;
                case BondArenaIds.LaneShield: return u->Shield;
                case BondArenaIds.LaneSpeed: return u->Speed;
                case BondArenaIds.LaneThorns: return u->Thorns;
                case BondArenaIds.LanePosX: return u->PosX;
                case BondArenaIds.LanePosY: return u->PosY;
                case BondArenaIds.LaneInvuln: return (u->Flags & BondArenaIds.FlagInvuln) != 0 ? 1 : 0;
                default: return 0;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool Level(uint slot, ushort eventId)
        {
            if (slot >= (uint)UnitCount || eventId >= BondArenaIds.EventCount) return false;
            return (Units[slot].EventMask & (1 << eventId)) != 0;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int TemplateOf(uint slot)
        {
            return slot < (uint)UnitCount ? Units[slot].Template : -1;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public uint Template(uint slot)
        {
            return slot < (uint)UnitCount ? Units[slot].Template : 0u;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool InArea(uint slot, ushort area)
        {
            if (slot >= (uint)UnitCount || area >= 8) return false;
            return (Units[slot].AreaMask & (1u << area)) != 0;
        }
    }

    public unsafe struct BondArenaSink : IOpSink
    {
        public BondArenaRuntime* Runtime;

        public void Op(ref BondOp op)
        {
            BondArenaRuntime* rt = Runtime;
            if (op.Kind >= OpKind.HostFirst)
            {
                HandleHostOp(rt, ref op);
                return;
            }
            uint target = op.Target;
            if (target < (uint)rt->UnitCount)
                ApplyUnitOp(rt, ref op, target);
        }

        public void MaskedOp(ref BondOp op, ulong* words, int chunkCount)
        {
            BondArenaRuntime* rt = Runtime;
            if (op.Kind >= OpKind.HostFirst)
            {
                HandleHostOp(rt, ref op);
                return;
            }
            for (int chunk = 0; chunk < chunkCount; chunk++)
            {
                ulong w = words[chunk];
                while (w != 0)
                {
                    int bit = Bits.Tzcnt(w);
                    w &= w - 1;
                    uint slot = (uint)(chunk * 64 + bit);
                    if (slot < (uint)rt->UnitCount)
                        ApplyUnitOp(rt, ref op, slot);
                }
            }
        }

        private static void HandleHostOp(BondArenaRuntime* rt, ref BondOp op)
        {
            bool undo = (op.Flags & OpFlags.Undo) != 0;
            rt->LastHostOpKind = (byte)op.Kind;
            rt->LastHostOpArg = (uint)op.Amount;
            rt->HostOpCount++;

            if ((byte)op.Kind == BondPorts.TlSetSpeed)
            {
                int scale = undo ? 1000 : (op.Amount < 50 ? 50 : (op.Amount > 4000 ? 4000 : op.Amount));
                rt->TimeScaleBp = scale;
            }
            else if ((byte)op.Kind == BondPorts.TlReset)
            {
                rt->TimeScaleBp = 1000;
            }
            else if ((byte)op.Kind == BondPorts.KernelTrigger && op.Verb == BondArenaIds.VerbMoveTo)
            {
                uint target = op.Target;
                if (target < (uint)rt->UnitCount)
                {
                    BondUnitState* u = rt->Units + target;
                    u->TargetX = op.A;
                    u->TargetY = op.B;
                    u->Flags |= BondArenaIds.FlagMoving;
                }
            }
        }

        private static void ApplyUnitOp(BondArenaRuntime* rt, ref BondOp op, uint target)
        {
            BondUnitState* u = rt->Units + target;
            bool derived = (op.Flags & OpFlags.Derived) != 0;

            switch (op.Kind)
            {
                case OpKind.Send:
                    ApplySendVerb(rt, u, ref op, target, derived);
                    break;

                case OpKind.StatAdd:
                    AddUnitMod(u, op.Grant, (ushort)op.A, op.Amount);
                    BondArenaRuntime.RecomputeUnitLanes(u);
                    if ((ushort)op.A == BondArenaIds.LaneShield) u->ShieldFlash = 14;
                    break;

                case OpKind.StatRemoveSource:
                    RemoveUnitMod(u, op.Grant);
                    BondArenaRuntime.RecomputeUnitLanes(u);
                    break;
            }
        }

        private static void ApplySendVerb(BondArenaRuntime* rt, BondUnitState* u, ref BondOp op, uint target, bool derived)
        {
            switch (op.Verb)
            {
                case BondArenaIds.VerbHit:
                {
                    if ((u->Flags & BondArenaIds.FlagInvuln) != 0) break;
                    int dmg = op.Amount > 0 ? op.Amount : 0;
                    int absorbed = u->Shield < dmg ? u->Shield : dmg;
                    u->ShieldAbsorbed += absorbed;
                    int hpLoss = dmg - absorbed;
                    if (hpLoss > 0)
                    {
                        u->Health = u->Health > hpLoss ? u->Health - hpLoss : 0;
                    }
                    BondArenaRuntime.RecomputeUnitLanes(u);
                    u->HitFlash = 14;
                    if (op.Source < (uint)rt->UnitCount) u->LastAttacker = op.Source;
                    if (!derived)
                    {
                        rt->PushEdge(new Edge(EdgeKind.Input, BondArenaIds.InputHit, target, op.Source));
                    }
                    break;
                }

                case BondArenaIds.VerbNuke:
                case BondArenaIds.VerbDamagePulse:
                {
                    if ((u->Flags & BondArenaIds.FlagInvuln) != 0) break;
                    int dmg = op.Amount > 0 ? op.Amount : 0;
                    u->Health = u->Health > dmg ? u->Health - dmg : 0;
                    u->HitFlash = 18;
                    if (op.Source < (uint)rt->UnitCount) u->LastAttacker = op.Source;
                    break;
                }

                case BondArenaIds.VerbInvisible:
                    if ((op.Flags & OpFlags.Undo) == 0) u->InvisibleGrants++;
                    else if (u->InvisibleGrants > 0) u->InvisibleGrants--;
                    if (u->InvisibleGrants > 0) u->Flags |= BondArenaIds.FlagInvisible;
                    else u->Flags &= unchecked((byte)~BondArenaIds.FlagInvisible);
                    break;

                case BondArenaIds.VerbHeal:
                {
                    int heal = op.Amount > 0 ? op.Amount : 0;
                    int next = u->Health + heal;
                    u->Health = next > u->MaxHealth ? u->MaxHealth : next;
                    u->HealFlash = 14;
                    if (!derived)
                    {
                        rt->PushEdge(new Edge(EdgeKind.Input, BondArenaIds.InputCast, target, op.Source));
                    }
                    break;
                }

                case BondArenaIds.VerbAreaEnter:
                {
                    ushort area = (ushort)(op.Amount < 0 ? 0 : op.Amount);
                    if (area < 8)
                    {
                        byte bit = (byte)(1 << area);
                        if ((u->AreaMask & bit) == 0)
                        {
                            u->AreaMask |= bit;
                            rt->PushEdge(new Edge(EdgeKind.AreaEnter, area, target, 0));
                        }
                    }
                    break;
                }

                case BondArenaIds.VerbAreaLeave:
                {
                    ushort area = (ushort)(op.Amount < 0 ? 0 : op.Amount);
                    if (area < 8)
                    {
                        byte bit = (byte)(1 << area);
                        if ((u->AreaMask & bit) != 0)
                        {
                            u->AreaMask &= unchecked((byte)~bit);
                            rt->PushEdge(new Edge(EdgeKind.AreaLeave, area, target, 0));
                        }
                    }
                    break;
                }
            }
        }

        private static void AddUnitMod(BondUnitState* u, uint grantId, ushort lane, int amount)
        {
            for (int i = 0; i < u->ModCount; i++)
            {
                if (u->ModGrant[i] == grantId)
                {
                    u->ModLane[i] = lane;
                    u->ModAmount[i] = amount;
                    return;
                }
            }
            if (u->ModCount >= BondUnitState.MaxUnitMods) return;
            int idx = u->ModCount++;
            u->ModGrant[idx] = grantId;
            u->ModLane[idx] = lane;
            u->ModAmount[idx] = amount;
        }

        private static void RemoveUnitMod(BondUnitState* u, uint grantId)
        {
            for (int i = 0; i < u->ModCount; i++)
            {
                if (u->ModGrant[i] == grantId)
                {
                    int last = u->ModCount - 1;
                    u->ModGrant[i] = u->ModGrant[last];
                    u->ModLane[i] = u->ModLane[last];
                    u->ModAmount[i] = u->ModAmount[last];
                    u->ModCount = (byte)last;
                    return;
                }
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct BondArenaRuntime
    {
        public const int DefaultHistoryFrames = 512;
        public const int TraceCapacity = 256;
        public const int NameCharsCapacity = 2048;

        public BondArenaParams Params;
        public BondConfig Config;
        public BondTables Tables;
        public BondLoop Loop;

        public VerbRow* Verbs;
        public uint* CausedEdges;
        public byte* IssuerClasses;

        public BondUnitState* Units;
        public BondUnitState* Snapshots;
        public BondSnapshotMeta* SnapshotMetas;
        public BondTraceEntry* TraceEntries;

        public Edge* EdgeScratch;
        public Edge* EdgeSortScratch;
        public BondNameEntry* NameEntries;
        public byte* NameChars;

        public int UnitCount;
        public int EdgeScratchCap;
        public int EdgeScratchCount;
        public int NameCount;
        public int NameCharBytes;
        public int HistoryFrames;

        public uint CurrentFrame;
        public int TimeScaleBp;
        public ulong LastStateHash;
        public ulong LastFrameNs;
        public ulong TotalFrameNs;
        public ulong FrameSamples;
        public uint HeroSlot;
        public uint SelectionMaskId;
        public uint LastHostOpArg;
        public byte LastHostOpKind;
        public byte LastFrameResult;
        public byte LastObserveResult;
        public int LastApplyProbeResult;
        public byte Initialized;

        public uint HostOpCount;
        public uint TraceWriteSeq;

        public static BondArenaRuntime* Create(BondArenaParams p)
        {
            BondArenaRuntime* rt = (BondArenaRuntime*)Mem.Alloc(sizeof(BondArenaRuntime));
            rt->Params = p;
            rt->UnitCount = p.UnitCount < 1 ? 1 : (p.UnitCount > 256 ? 256 : p.UnitCount);
            rt->EdgeScratchCap = 4096;

            BondConfig cfg = BondConfig.Default;
            int history = p.RingHistoryFrames >= 64 && p.RingHistoryFrames <= 4096 && (p.RingHistoryFrames & (p.RingHistoryFrames - 1)) == 0 ? p.RingHistoryFrames : DefaultHistoryFrames;
            rt->HistoryFrames = history;
            cfg.Window = history;
            cfg.KeepBack = history / 2;
            cfg.MaxDefer = 16;
            cfg.JournalOps = 16384;
            cfg.DerivedOps = 16384;
            cfg.MaxOpsPerFrame = 4096;
            cfg.MaxDerivedPerFrame = 4096;
            cfg.Grants = p.LedgerCapacity >= 64 ? p.LedgerCapacity : 1024;
            cfg.ReactorDefs = p.ReactorCapacity >= 16 ? p.ReactorCapacity : 128;
            cfg.ReactorArms = cfg.ReactorDefs * 2;
            cfg.Masks = 256;
            cfg.ChunkCount = (rt->UnitCount + 63) / 64;
            if (cfg.ChunkCount < 1) cfg.ChunkCount = 1;
            cfg.MaxDepth = (byte)(p.DepthCap > 0 ? p.DepthCap : 4);
            cfg.DepthFrames = 4;
            cfg.RateBurst = 0;
            cfg.RatePer1024Frames = 0;
            cfg.ConfirmFrames = 300;
            rt->Config = cfg;

            rt->Verbs = (VerbRow*)Mem.Alloc((long)BondArenaIds.VerbCount * sizeof(VerbRow));
            rt->IssuerClasses = (byte*)Mem.Alloc(BondIds.IssuerSlots);
            rt->CausedEdges = (uint*)Mem.Alloc(64L * sizeof(uint));
            rt->Units = (BondUnitState*)Mem.Alloc((long)rt->UnitCount * sizeof(BondUnitState));
            rt->Snapshots = (BondUnitState*)Mem.Alloc((long)history * rt->UnitCount * sizeof(BondUnitState));
            rt->SnapshotMetas = (BondSnapshotMeta*)Mem.Alloc((long)history * sizeof(BondSnapshotMeta));
            rt->TraceEntries = (BondTraceEntry*)Mem.Alloc((long)TraceCapacity * sizeof(BondTraceEntry));
            rt->EdgeScratch = (Edge*)Mem.Alloc((long)rt->EdgeScratchCap * sizeof(Edge));
            rt->EdgeSortScratch = (Edge*)Mem.Alloc((long)rt->EdgeScratchCap * sizeof(Edge));
            rt->NameEntries = (BondNameEntry*)Mem.Alloc(64L * sizeof(BondNameEntry));
            rt->NameChars = (byte*)Mem.Alloc(NameCharsCapacity);

            InitIssuers(rt->IssuerClasses);
            InitVerbs(rt->Verbs, ref p);

            BondTables tables = default;
            tables.Verbs = rt->Verbs;
            tables.VerbCount = BondArenaIds.VerbCount;
            tables.AcceptAt[0] = 7000;
            tables.AcceptAt[1] = 8500;
            tables.AcceptAt[2] = 9500;
            tables.AcceptAt[3] = 10000;
            tables.AskAt[0] = 4500;
            tables.AskAt[1] = 6000;
            tables.AskAt[2] = 6500;
            tables.AskAt[3] = 9000;
            tables.IssuerClass = rt->IssuerClasses;
            tables.PackHash = 0xB0AD7A51B0AD0001UL;
            tables.BondHash = 0xB0AD7A51B0AD0002UL;
            uint[] causedKeys = InitCauses(rt->Verbs);
            for (int i = 0; i < causedKeys.Length; i++) rt->CausedEdges[i] = causedKeys[i];
            tables.CausedEdges = rt->CausedEdges;
            tables.CausedEdgeCount = causedKeys.Length;
            InitNames(rt);
            rt->Tables = tables;

            rt->Loop = BondLoop.Create(cfg, tables);
            RegisterSpokenNames(rt);

            InitUnits(rt);
            rt->SelectionMaskId = BuildTeamSelectionMask(rt, team: 1);
            rt->CurrentFrame = 0;
            rt->TimeScaleBp = 1000;
            rt->LastStateHash = ComputeWorldHash(rt);
            SaveSnapshot(rt, 0);
            rt->Initialized = 1;
            return rt;
        }

        public static void Destroy(BondArenaRuntime* rt)
        {
            if (rt == null) return;
            rt->Initialized = 0;
            rt->Loop.Dispose();
            Mem.Free(rt->Verbs);
            Mem.Free(rt->IssuerClasses);
            Mem.Free(rt->CausedEdges);
            Mem.Free(rt->Units);
            Mem.Free(rt->Snapshots);
            Mem.Free(rt->SnapshotMetas);
            Mem.Free(rt->TraceEntries);
            Mem.Free(rt->EdgeScratch);
            Mem.Free(rt->EdgeSortScratch);
            Mem.Free(rt->NameEntries);
            Mem.Free(rt->NameChars);
            Mem.Free(rt);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public BondArenaRuleNames GetRuleNames()
        {
            BondArenaRuleNames n;
            n.Entries = NameEntries;
            n.Chars = NameChars;
            n.Count = NameCount;
            return n;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void PushEdge(Edge e)
        {
            if (EdgeScratchCount < EdgeScratchCap)
                EdgeScratch[EdgeScratchCount++] = e;
        }

        public void AppendTrace(BondTraceKind kind, uint frame, byte verdict, byte reason, uint value, ulong hash, ReadOnlySpan<byte> utf8)
        {
            int idx = (int)(TraceWriteSeq & (TraceCapacity - 1));
            TraceWriteSeq++;
            BondTraceEntry* entry = TraceEntries + idx;
            entry->Frame = frame;
            entry->Value = value;
            entry->Kind = kind;
            entry->Verdict = verdict;
            entry->Reason = reason;
            entry->StateHash = hash;
            int len = utf8.Length > BondTraceEntry.MaxTextBytes ? BondTraceEntry.MaxTextBytes : utf8.Length;
            entry->Length = (byte)len;
            for (int i = 0; i < len; i++) entry->Text[i] = utf8[i];
        }

        public static void RecordTrace(BondArenaRuntime* rt, BondTraceKind kind, Verdict verdict, Reason reason, uint value, ulong hash, string text)
        {
            if (rt == null || rt->Initialized == 0) return;
            Span<byte> scratch = stackalloc byte[BondTraceEntry.MaxTextBytes];
            int len = 0;
            if (!string.IsNullOrEmpty(text))
            {
                int max = text.Length < BondTraceEntry.MaxTextBytes ? text.Length : BondTraceEntry.MaxTextBytes;
                for (int i = 0; i < max; i++)
                {
                    char c = text[i];
                    scratch[len++] = c < 128 ? (byte)c : (byte)'?';
                }
            }
            rt->AppendTrace(kind, rt->CurrentFrame, (byte)verdict, (byte)reason, value, hash, scratch.Slice(0, len));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void RecomputeUnitLanes(BondUnitState* u)
        {
            int modShield = 0;
            int modThorns = 0;
            int modSpeed = 0;
            for (int i = 0; i < u->ModCount; i++)
            {
                ushort lane = u->ModLane[i];
                int amt = u->ModAmount[i];
                if (lane == BondArenaIds.LaneShield) modShield += amt;
                else if (lane == BondArenaIds.LaneThorns) modThorns += amt;
                else if (lane == BondArenaIds.LaneSpeed) modSpeed += amt;
            }
            if (modShield <= 0)
            {
                u->ShieldAbsorbed = 0;
                u->Shield = 0;
            }
            else
            {
                int rem = modShield - u->ShieldAbsorbed;
                u->Shield = rem > 0 ? rem : 0;
            }
            u->Thorns = modThorns > 0 ? modThorns : 0;
            int spd = u->BaseSpeed + modSpeed;
            u->Speed = spd < 10 ? 10 : spd;
        }

        public void StepPreApply()
        {
            EdgeScratchCount = 0;
            BondArenaSink sink;
            fixed (BondArenaRuntime* self = &this)
            {
                sink.Runtime = self;
                LastFrameResult = (byte)Loop.Apply(CurrentFrame, ref sink);
            }
        }

        public void StepUnits()
        {
            int dtNum = (int)(Params.FixedDeltaTime * 1000.0f);
            if (dtNum < 1) dtNum = 16;
            int dtScaled = (dtNum * TimeScaleBp) / 1000;
            if (dtScaled < 1 && TimeScaleBp > 0) dtScaled = 1;
            int arenaMm = (int)(Params.ArenaHalfExtent * 1000.0f);
            if (arenaMm < 1000) arenaMm = 12000;
            int lowHpPct = Params.LowHealthThresholdPercent > 0 ? Params.LowHealthThresholdPercent : 25;

            uint f = CurrentFrame;
            for (int i = 0; i < UnitCount; i++)
            {
                BondUnitState* u = Units + i;
                if (u->HitFlash > 0) u->HitFlash--;
                if (u->HealFlash > 0) u->HealFlash--;
                if (u->ShieldFlash > 0) u->ShieldFlash--;

                if ((u->Flags & BondArenaIds.FlagMoving) != 0)
                {
                    int dx = u->TargetX - u->PosX;
                    int dy = u->TargetY - u->PosY;
                    int absDx = dx < 0 ? -dx : dx;
                    int absDy = dy < 0 ? -dy : dy;
                    int step = (u->Speed * dtScaled) / 100;
                    if (step < 1) step = 1;
                    if (absDx + absDy <= step)
                    {
                        u->PosX = u->TargetX;
                        u->PosY = u->TargetY;
                        u->VelX = 0;
                        u->VelY = 0;
                        u->Flags &= unchecked((byte)~BondArenaIds.FlagMoving);
                    }
                    else
                    {
                        int dist = absDx + absDy;
                        int vx = (dx * step) / dist;
                        int vy = (dy * step) / dist;
                        u->PosX += vx;
                        u->PosY += vy;
                        u->VelX = vx;
                        u->VelY = vy;
                    }
                }
                else
                {
                    // Deterministic bounded gentle patrol sway on non-hero enemies so TimeScale slows visibly.
                    if (i > 0 && (f & 15u) == 0u)
                    {
                        int dir = ((f >> 4) + (uint)i) % 4u < 2u ? 1 : -1;
                        int sway = dir * ((u->Speed * dtScaled) / 600);
                        int nx = u->PosX + sway;
                        if (nx > -arenaMm && nx < arenaMm) u->PosX = nx;
                    }
                    u->VelX = 0;
                    u->VelY = 0;
                }

                // Evaluate edge threshold transitions deterministically
                byte prevEv = u->EventMask;
                byte nextEv = 0;
                if (u->Health * 100 <= u->MaxHealth * lowHpPct)
                    nextEv |= BondArenaIds.EvBitLowHealth;
                if (u->Shield > 0)
                    nextEv |= BondArenaIds.EvBitShielded;
                if ((u->Flags & BondArenaIds.FlagInvisible) != 0)
                    nextEv |= BondArenaIds.EvBitInvisible;
                if (u->Thorns > 0)
                    nextEv |= BondArenaIds.EvBitEnraged;

                EmitTransitionEdge(prevEv, nextEv, BondArenaIds.EvBitLowHealth, BondArenaIds.EventLowHealth, (uint)i);
                EmitTransitionEdge(prevEv, nextEv, BondArenaIds.EvBitShielded, BondArenaIds.EventShielded, (uint)i);
                EmitTransitionEdge(prevEv, nextEv, BondArenaIds.EvBitInvisible, BondArenaIds.EventInvisible, (uint)i);
                EmitTransitionEdge(prevEv, nextEv, BondArenaIds.EvBitEnraged, BondArenaIds.EventEnraged, (uint)i);
                u->EventMask = nextEv;

                // Center zone automatic edge check
                bool inCenter = u->PosX > -4000 && u->PosX < 4000 && u->PosY > -4000 && u->PosY < 4000;
                bool wasCenter = (u->AreaMask & (1 << BondArenaIds.AreaCenter)) != 0;
                if (inCenter && !wasCenter)
                {
                    u->AreaMask |= (byte)(1 << BondArenaIds.AreaCenter);
                    PushEdge(new Edge(EdgeKind.AreaEnter, BondArenaIds.AreaCenter, (uint)i, 0));
                }
                else if (!inCenter && wasCenter)
                {
                    u->AreaMask &= unchecked((byte)~(1 << BondArenaIds.AreaCenter));
                    PushEdge(new Edge(EdgeKind.AreaLeave, BondArenaIds.AreaCenter, (uint)i, 0));
                }
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void EmitTransitionEdge(byte prevEv, byte nextEv, byte bit, ushort eventId, uint slot)
        {
            bool was = (prevEv & bit) != 0;
            bool now = (nextEv & bit) != 0;
            if (!was && now) PushEdge(new Edge(EdgeKind.EventEnter, eventId, slot, 0));
            else if (was && !now) PushEdge(new Edge(EdgeKind.EventLeave, eventId, slot, 0));
        }

        public void StepPostObserve()
        {
            uint frame = CurrentFrame;
            if (EdgeScratchCount > 1)
                Edges.Sort(EdgeScratch, EdgeScratchCount, EdgeSortScratch);

            fixed (BondArenaRuntime* self = &this)
            {
                BondArenaReader reader;
                reader.Units = Units;
                reader.UnitCount = UnitCount;
                LastObserveResult = (byte)Loop.Observe(frame, EdgeScratch, EdgeScratchCount, ref reader);

                uint completedFrame = frame + 1;
                CurrentFrame = completedFrame;
                LastStateHash = ComputeWorldHash(self);
                SaveSnapshot(self, completedFrame);
            }
        }

        public uint OldestRewindFrame => CurrentFrame > (uint)Config.KeepBack ? CurrentFrame - (uint)Config.KeepBack : 0u;

        public bool RewindTo(uint targetFrame)
        {
            fixed (BondArenaRuntime* self = &this)
            {
                if (targetFrame < OldestRewindFrame) return false;
                int slot = (int)(targetFrame & (uint)(HistoryFrames - 1));
                BondSnapshotMeta* meta = SnapshotMetas + slot;
                if (meta->Valid == 0 || meta->Frame != targetFrame) return false;
                if (!Loop.Rewind(targetFrame)) return false;

                Mem.Copy(Units, Snapshots + (long)slot * UnitCount, (long)UnitCount * sizeof(BondUnitState));
                CurrentFrame = targetFrame;
                TimeScaleBp = meta->TimeScaleBp;
                LastStateHash = meta->WorldHash;
                EdgeScratchCount = 0;
                return true;
            }
        }

        public static void SaveSnapshot(BondArenaRuntime* rt, uint frame)
        {
            int slot = (int)(frame & (uint)(rt->HistoryFrames - 1));
            Mem.Copy(rt->Snapshots + (long)slot * rt->UnitCount, rt->Units, (long)rt->UnitCount * sizeof(BondUnitState));
            BondSnapshotMeta* meta = rt->SnapshotMetas + slot;
            meta->Frame = frame;
            meta->TimeScaleBp = rt->TimeScaleBp;
            meta->EdgeCount = (uint)rt->EdgeScratchCount;
            meta->WorldHash = rt->LastStateHash;
            meta->Valid = 1;
        }

        public static ulong ComputeWorldHash(BondArenaRuntime* rt)
        {
            ulong h = rt->Loop.StateHash();
            h = Hash64.Mix(h ^ (ulong)rt->CurrentFrame);
            h = Hash64.Mix(h ^ (ulong)(uint)rt->TimeScaleBp);
            for (int i = 0; i < rt->UnitCount; i++)
            {
                BondUnitState* u = rt->Units + i;
                ulong uh = Hash64.Mix(u->Id);
                uh = Hash64.Mix(uh ^ (ulong)(uint)u->Health);
                uh = Hash64.Mix(uh ^ (ulong)(uint)u->Shield);
                uh = Hash64.Mix(uh ^ (ulong)(uint)u->ShieldAbsorbed);
                uh = Hash64.Mix(uh ^ (ulong)(uint)u->Thorns);
                uh = Hash64.Mix(uh ^ (ulong)(uint)u->Speed);
                uh = Hash64.Mix(uh ^ ((ulong)(uint)u->PosX << 32 | (uint)u->PosY));
                uh = Hash64.Mix(uh ^ ((ulong)u->Flags | ((ulong)u->EventMask << 8) | ((ulong)u->AreaMask << 16) | ((ulong)u->ModCount << 24)));
                h = Hash64.Mix(h ^ uh);
            }
            return h;
        }

        private static void InitIssuers(byte* classes)
        {
            // One class per issuer (low 4 bits). Bit 7 marks a trusted issuer: it skips the confidence gate
            // and may close grants (BondLoop.Close), which the dev console's revoke button needs.
            classes[BondArenaIds.IssuerDev] = (byte)(BondArenaIds.ClsIdxDev | 0x80);
            classes[BondArenaIds.IssuerPlayer] = BondArenaIds.ClsIdxPlayer;
            classes[BondArenaIds.IssuerTimeline] = BondArenaIds.ClsIdxScript;
            classes[BondIds.ReactorIssuer] = BondArenaIds.ClsIdxReactor;
        }

        private static void InitVerbs(VerbRow* v, ref BondArenaParams p)
        {
            ushort allCls = (ushort)(BondArenaIds.ClsDesigner | BondArenaIds.ClsDev | BondArenaIds.ClsPlayer | BondArenaIds.ClsScript | BondArenaIds.ClsReactor);
            ushort whoTarget = unchecked((ushort)((1 << (int)Who.Me) | (1 << (int)Who.MyTarget) | (1 << (int)Who.Aimed) | (1 << (int)Who.LastAttacker) | (1 << (int)Who.Selection) | (1 << (int)Who.Named) | (1 << (int)Who.Set)));
            ushort whoAny = unchecked((ushort)(whoTarget | (1 << (int)Who.None)));
            int maxT = p.VerbMaxTargets > 0 ? p.VerbMaxTargets : VerbSpecSettings.DefaultVerbMaxTargets;
            int maxF = p.VerbMaxFrames > 0 ? p.VerbMaxFrames : 600;

            SetVerb(v + BondArenaIds.VerbHit, Recipe.Send, RiskClass.Low, allCls, whoTarget,
                VerbFlags.NeedsTarget | VerbFlags.CausesKnown,
                min: p.HitMin, max: p.HitMax, defAmt: p.HitDefault, maxFrames: 0, defFrames: 0, maxTargets: maxT);

            SetVerb(v + BondArenaIds.VerbHeal, Recipe.Send, RiskClass.Low, allCls, whoTarget,
                VerbFlags.NeedsTarget | VerbFlags.CausesKnown,
                min: p.HealMin, max: p.HealMax, defAmt: p.HealDefault, maxFrames: 0, defFrames: 0, maxTargets: maxT);

            SetVerb(v + BondArenaIds.VerbShield, Recipe.StatGrant, RiskClass.Low, allCls, whoTarget,
                VerbFlags.NeedsTarget | VerbFlags.CausesKnown,
                min: p.ShieldMin, max: p.ShieldMax, defAmt: p.ShieldDefault, maxFrames: maxF, defFrames: p.ShieldDefaultFrames, maxTargets: maxT,
                a: BondArenaIds.LaneShield);

            SetVerb(v + BondArenaIds.VerbThorns, Recipe.StatGrant, RiskClass.Low, allCls, whoTarget,
                VerbFlags.NeedsTarget | VerbFlags.CausesKnown,
                min: p.ThornsMin, max: p.ThornsMax, defAmt: p.ThornsDefault, maxFrames: maxF, defFrames: p.ThornsDefaultFrames, maxTargets: maxT,
                a: BondArenaIds.LaneThorns);

            SetVerb(v + BondArenaIds.VerbSpeed, Recipe.StatGrant, RiskClass.Low, allCls, whoTarget,
                VerbFlags.NeedsTarget | VerbFlags.CausesKnown,
                min: p.SpeedMin, max: p.SpeedMax, defAmt: p.SpeedDefault, maxFrames: maxF, defFrames: p.SpeedDefaultFrames, maxTargets: maxT,
                a: BondArenaIds.LaneSpeed);

            SetVerb(v + BondArenaIds.VerbInvisible, Recipe.FlagGrant, RiskClass.Medium, allCls, whoTarget,
                VerbFlags.NeedsTarget | VerbFlags.CausesKnown,
                min: 0, max: 1, defAmt: 1, maxFrames: maxF, defFrames: p.InvisibleDefaultFrames, maxTargets: maxT);

            SetVerb(v + BondArenaIds.VerbMoveTo, Recipe.HostOp, RiskClass.Low, allCls, whoTarget,
                VerbFlags.NeedsTarget | VerbFlags.CausesKnown | VerbFlags.WithPlace,
                min: 0, max: 1000, defAmt: 0, maxFrames: 0, defFrames: 0, maxTargets: maxT,
                hostKind: BondPorts.KernelTrigger);

            SetVerb(v + BondArenaIds.VerbSlowMo, Recipe.HostGrant, RiskClass.Low, allCls, whoAny,
                VerbFlags.CausesKnown,
                min: p.SlowMoMin, max: p.SlowMoMax, defAmt: p.SlowMoScaleBp, maxFrames: maxF, defFrames: p.SlowMoFrames, maxTargets: 1,
                hostKind: BondPorts.TlSetSpeed, hostUndo: BondPorts.TlReset);

            SetVerb(v + BondArenaIds.VerbNuke, Recipe.Send, RiskClass.Low, allCls, whoTarget,
                VerbFlags.NeedsTarget | VerbFlags.CausesKnown,
                min: p.NukeMin, max: p.NukeMax, defAmt: p.NukeDefault, maxFrames: 0, defFrames: 0, maxTargets: maxT);

            SetVerb(v + BondArenaIds.VerbRevokeShield, Recipe.Revoke, RiskClass.Low,
                (ushort)(BondArenaIds.ClsDesigner | BondArenaIds.ClsDev | BondArenaIds.ClsPlayer | BondArenaIds.ClsScript), whoTarget,
                VerbFlags.NeedsTarget | VerbFlags.CausesKnown,
                min: 0, max: 1, defAmt: 0, maxFrames: 0, defFrames: 0, maxTargets: maxT,
                revokesVerb: BondArenaIds.VerbShield);

            SetVerb(v + BondArenaIds.VerbRevokeAll, Recipe.RevokeAll, RiskClass.Low,
                (ushort)(BondArenaIds.ClsDesigner | BondArenaIds.ClsDev | BondArenaIds.ClsPlayer | BondArenaIds.ClsScript), whoAny,
                VerbFlags.CausesKnown,
                min: 0, max: 1, defAmt: 0, maxFrames: 0, defFrames: 0, maxTargets: maxT);

            SetVerb(v + BondArenaIds.VerbDamagePulse, Recipe.Send, RiskClass.Low, allCls, whoTarget,
                VerbFlags.NeedsTarget | VerbFlags.CausesKnown,
                min: 1, max: 500, defAmt: 15, maxFrames: 0, defFrames: 0, maxTargets: maxT);

            SetVerb(v + BondArenaIds.VerbAreaEnter, Recipe.Send, RiskClass.Low, allCls, whoTarget,
                VerbFlags.NeedsTarget | VerbFlags.CausesKnown,
                min: 0, max: 7, defAmt: BondArenaIds.AreaCenter, maxFrames: 0, defFrames: 0, maxTargets: maxT);

            SetVerb(v + BondArenaIds.VerbAreaLeave, Recipe.Send, RiskClass.Low, allCls, whoTarget,
                VerbFlags.NeedsTarget | VerbFlags.CausesKnown,
                min: 0, max: 7, defAmt: BondArenaIds.AreaCenter, maxFrames: 0, defFrames: 0, maxTargets: maxT);

            SetVerb(v + BondArenaIds.VerbArmReactor, Recipe.ArmReactor, RiskClass.Medium,
                (ushort)(BondArenaIds.ClsDesigner | BondArenaIds.ClsDev | BondArenaIds.ClsPlayer | BondArenaIds.ClsScript), whoAny,
                VerbFlags.CausesKnown,
                min: 0, max: 1, defAmt: 0, maxFrames: maxF, defFrames: 0, maxTargets: 1);

            SetVerb(v + BondArenaIds.VerbUndo, Recipe.Undo, RiskClass.Low,
                (ushort)(BondArenaIds.ClsDesigner | BondArenaIds.ClsDev | BondArenaIds.ClsPlayer | BondArenaIds.ClsScript), whoAny,
                VerbFlags.CausesKnown,
                min: 0, max: 1, defAmt: 0, maxFrames: 0, defFrames: 0, maxTargets: 1);
        }

        private static void SetVerb(
            VerbRow* r, Recipe recipe, RiskClass risk, ushort issuers, ushort whoMask, VerbFlags flags,
            int min, int max, int defAmt, int maxFrames, int defFrames, int maxTargets,
            ushort a = 0, byte hostKind = 0, byte hostUndo = 0, ushort revokesVerb = BondIds.AnyVerb)
        {
            *r = default;
            r->Recipe = recipe;
            r->Risk = risk;
            r->IssuerClasses = issuers;
            r->WhoMask = whoMask;
            r->Flags = flags;
            r->Min = min;
            r->Max = max;
            r->DefaultAmount = defAmt;
            r->MaxFrames = maxFrames;
            r->DefaultFrames = defFrames;
            r->MaxTargets = maxTargets;
            r->A = a;
            r->HostKind = (OpKind)hostKind;
            r->HostUndoKind = (OpKind)hostUndo;
            r->RevokesVerb = revokesVerb;
            // The arena applies a stat grant as a flat add (AddUnitMod) and never reads the shape, so the
            // only shape it implements is sv's Added (0). It is the one allowed shape and the default: a
            // typed command without Arg0 and a rule effect without "with N" (Arg0 0) both lower to it.
            r->ShapeMask = 1 << 0;
            r->DefaultShape = 0;
        }

        /// <summary>Which edges each verb can raise. Bond.Author's Loops.Fill turns the list into
        /// VerbRow.Causes / CausesAtClose (Revoke, RevokeAll and Undo inherit close causes automatically)
        /// and returns the sorted edge keys that BondTables.CausedEdges must hold. Managed: Create only.</summary>
        private static uint[] InitCauses(VerbRow* verbs)
        {
            var causes = new List<Cause>
            {
                new Cause(BondArenaIds.VerbHit, EdgeKind.EventEnter, BondArenaIds.EventLowHealth),
                new Cause(BondArenaIds.VerbNuke, EdgeKind.EventEnter, BondArenaIds.EventLowHealth),
                new Cause(BondArenaIds.VerbDamagePulse, EdgeKind.EventEnter, BondArenaIds.EventLowHealth),
                new Cause(BondArenaIds.VerbHeal, EdgeKind.EventLeave, BondArenaIds.EventLowHealth),
                new Cause(BondArenaIds.VerbShield, EdgeKind.EventEnter, BondArenaIds.EventShielded),
                new Cause(BondArenaIds.VerbShield, EdgeKind.EventLeave, BondArenaIds.EventShielded, atClose: true),
                new Cause(BondArenaIds.VerbInvisible, EdgeKind.EventEnter, BondArenaIds.EventInvisible),
                new Cause(BondArenaIds.VerbInvisible, EdgeKind.EventLeave, BondArenaIds.EventInvisible, atClose: true),
                new Cause(BondArenaIds.VerbAreaEnter, EdgeKind.AreaEnter, BondArenaIds.AreaCenter),
                new Cause(BondArenaIds.VerbAreaLeave, EdgeKind.AreaLeave, BondArenaIds.AreaCenter),
            };
            Loops.Fill(verbs, BondArenaIds.VerbCount, causes);
            return Loops.CausedEdges(causes);
        }

        private static void InitNames(BondArenaRuntime* rt)
        {
            rt->NameCount = 0;
            rt->NameCharBytes = 0;

            AddRuleName(rt, NameKind.Event, BondArenaIds.EventLowHealth, "LowHealth");
            AddRuleName(rt, NameKind.Event, BondArenaIds.EventShielded, "Shielded");
            AddRuleName(rt, NameKind.Event, BondArenaIds.EventInvisible, "Invisible");
            AddRuleName(rt, NameKind.Event, BondArenaIds.EventEnraged, "Enraged");

            AddRuleName(rt, NameKind.Input, BondArenaIds.InputHit, "Hit");
            AddRuleName(rt, NameKind.Input, BondArenaIds.InputCast, "Cast");
            AddRuleName(rt, NameKind.Input, BondArenaIds.InputTimelinePulse, "TimelinePulse");

            AddRuleName(rt, NameKind.Clip, BondArenaIds.ClipIntro, "Intro");
            AddRuleName(rt, NameKind.Clip, BondArenaIds.ClipBarrage, "Barrage");
            AddRuleName(rt, NameKind.Clip, BondArenaIds.ClipSlowMo, "SlowMo");

            AddRuleName(rt, NameKind.Area, BondArenaIds.AreaArena, "Arena");
            AddRuleName(rt, NameKind.Area, BondArenaIds.AreaCenter, "Center");

            AddRuleName(rt, NameKind.Lane, BondArenaIds.LaneHealth, "Health");
            AddRuleName(rt, NameKind.Lane, BondArenaIds.LaneMaxHealth, "MaxHealth");
            AddRuleName(rt, NameKind.Lane, BondArenaIds.LaneShield, "Shield");
            AddRuleName(rt, NameKind.Lane, BondArenaIds.LaneSpeed, "Speed");
            AddRuleName(rt, NameKind.Lane, BondArenaIds.LaneThorns, "Thorns");
            AddRuleName(rt, NameKind.Lane, BondArenaIds.LanePosX, "PosX");
            AddRuleName(rt, NameKind.Lane, BondArenaIds.LanePosY, "PosY");
            AddRuleName(rt, NameKind.Lane, BondArenaIds.LaneInvuln, "Invuln");

            AddRuleName(rt, NameKind.Verb, BondArenaIds.VerbHit, "Hit");
            AddRuleName(rt, NameKind.Verb, BondArenaIds.VerbHeal, "Heal");
            AddRuleName(rt, NameKind.Verb, BondArenaIds.VerbShield, "Shield");
            AddRuleName(rt, NameKind.Verb, BondArenaIds.VerbThorns, "Thorns");
            AddRuleName(rt, NameKind.Verb, BondArenaIds.VerbSpeed, "Speed");
            AddRuleName(rt, NameKind.Verb, BondArenaIds.VerbInvisible, "Invisible");
            AddRuleName(rt, NameKind.Verb, BondArenaIds.VerbMoveTo, "MoveTo");
            AddRuleName(rt, NameKind.Verb, BondArenaIds.VerbSlowMo, "SlowMo");
            AddRuleName(rt, NameKind.Verb, BondArenaIds.VerbNuke, "Nuke");
            AddRuleName(rt, NameKind.Verb, BondArenaIds.VerbRevokeShield, "RevokeShield");
            AddRuleName(rt, NameKind.Verb, BondArenaIds.VerbRevokeAll, "RevokeAll");
            AddRuleName(rt, NameKind.Verb, BondArenaIds.VerbDamagePulse, "DamagePulse");
            AddRuleName(rt, NameKind.Verb, BondArenaIds.VerbAreaEnter, "AreaEnter");
            AddRuleName(rt, NameKind.Verb, BondArenaIds.VerbAreaLeave, "AreaLeave");
            AddRuleName(rt, NameKind.Verb, BondArenaIds.VerbArmReactor, "ArmReactor");
            AddRuleName(rt, NameKind.Verb, BondArenaIds.VerbUndo, "Undo");

            AddRuleName(rt, NameKind.Template, BondArenaIds.TemplateHero, "Hero");
            AddRuleName(rt, NameKind.Template, BondArenaIds.TemplateKnight, "Knight");
            AddRuleName(rt, NameKind.Template, BondArenaIds.TemplateTurret, "Turret");
        }

        private static void AddRuleName(BondArenaRuntime* rt, NameKind kind, uint id, string asciiName)
        {
            if (rt->NameCount >= 64) return;
            int len = asciiName.Length;
            if (rt->NameCharBytes + len > NameCharsCapacity) return;
            ushort off = (ushort)rt->NameCharBytes;
            for (int i = 0; i < len; i++)
                rt->NameChars[off + i] = (byte)asciiName[i];
            rt->NameCharBytes += len;
            BondNameEntry* e = rt->NameEntries + rt->NameCount++;
            e->Kind = kind;
            e->Id = id;
            e->Offset = off;
            e->Length = (ushort)len;
        }

        private static void RegisterSpokenNames(BondArenaRuntime* rt)
        {
            AddSpokenUnit(rt, "hero", 0);
            AddSpokenUnit(rt, "vanguard", 1);
            AddSpokenUnit(rt, "sentinel", 2);
            AddSpokenUnit(rt, "turret", 3);
        }

        private static void AddSpokenUnit(BondArenaRuntime* rt, string name, uint slot)
        {
            if (slot >= (uint)rt->UnitCount || string.IsNullOrEmpty(name)) return;
            int len = name.Length < 64 ? name.Length : 64;
            Span<byte> buf = stackalloc byte[len];
            for (int i = 0; i < len; i++) buf[i] = (byte)name[i];
            ulong hash = Hash64.Name(buf);
            rt->Loop.Names.Add(hash, slot);
        }

        private static void InitUnits(BondArenaRuntime* rt)
        {
            int count = rt->UnitCount;
            uint rng = rt->Params.UnitSeed != 0 ? rt->Params.UnitSeed : 0x9E3779B9u;
            int maxHp = rt->Params.MaxHp > 0 ? rt->Params.MaxHp : 100;
            int initHp = rt->Params.InitialHp > 0 ? rt->Params.InitialHp : maxHp;
            int baseSpd = rt->Params.BaseMoveSpeed > 0 ? rt->Params.BaseMoveSpeed : 100;
            int extentMm = (int)(rt->Params.ArenaHalfExtent * 750.0f);
            if (extentMm < 2000) extentMm = 8000;

            for (int i = 0; i < count; i++)
            {
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                BondUnitState* u = rt->Units + i;
                *u = default;
                u->Id = (uint)i;
                u->Template = i == 0 ? BondArenaIds.TemplateHero : (ushort)((i % 3 == 0) ? BondArenaIds.TemplateTurret : BondArenaIds.TemplateKnight);
                u->Team = (byte)(i == 0 ? 0 : 1);
                u->Alive = 1;
                u->Health = initHp;
                u->MaxHealth = maxHp;
                u->BaseSpeed = baseSpd;
                u->Speed = baseSpd;
                if (i == 0)
                {
                    u->PosX = 0;
                    u->PosY = 0;
                }
                else
                {
                    // Ring + staggered radial offset inside arena
                    int ring = (i - 1) % 8;
                    int radial = 3500 + ((i - 1) / 8) * 2200 + (int)(rng % 900u);
                    if (radial > extentMm) radial = extentMm;
                    int sx = (ring == 0 || ring == 1 || ring == 7) ? 1 : ((ring == 3 || ring == 4 || ring == 5) ? -1 : 0);
                    int sy = (ring == 1 || ring == 2 || ring == 3) ? 1 : ((ring == 5 || ring == 6 || ring == 7) ? -1 : 0);
                    u->PosX = (sx * radial * 707) / 1000;
                    u->PosY = (sy * radial * 707) / 1000;
                }
                u->AreaMask = (byte)(1 << BondArenaIds.AreaArena);
                if (u->PosX > -4000 && u->PosX < 4000 && u->PosY > -4000 && u->PosY < 4000)
                    u->AreaMask |= (byte)(1 << BondArenaIds.AreaCenter);
            }
            rt->HeroSlot = 0;
        }

        private static uint BuildTeamSelectionMask(BondArenaRuntime* rt, byte team)
        {
            ushort mask = rt->Loop.Masks.Acquire();
            if (mask == BondIds.NoMask) return BondIds.NoMask;
            ulong* words = rt->Loop.Masks.Words(mask);
            for (int i = 0; i < rt->UnitCount; i++)
            {
                if (rt->Units[i].Team == team)
                    words[i >> 6] |= 1UL << (i & 63);
            }
            return mask;
        }
    }
}
