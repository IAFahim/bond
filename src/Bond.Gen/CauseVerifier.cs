using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Bond;
using Bond.Author;
using Sv;
using Sv.Host;

namespace Bond.Gen
{
    public readonly struct VerifiedEdge
    {
        public readonly ushort Verb;
        public readonly EdgeKind Kind;
        public readonly ushort EdgeId;
        public readonly bool AtClose;

        public VerifiedEdge(ushort verb, EdgeKind kind, ushort edgeId, bool atClose)
        {
            Verb = verb;
            Kind = kind;
            EdgeId = edgeId;
            AtClose = atClose;
        }
    }

    public sealed class CauseVerifyReport
    {
        public int ProbesRun;
        public int EdgesObserved;
        public readonly List<VerifiedEdge> MissingCauses = new List<VerifiedEdge>();
        public int ProbesSkipped;
        public int TemplatesLeftOut;
        public bool IsComplete { get { return MissingCauses.Count == 0 && ProbesSkipped == 0 && TemplatesLeftOut == 0; } }
    }

    public unsafe sealed class CauseVerifier
    {
        public delegate void HostProbeAction<TKernels>(FrameLoop<TKernels> loop, ref VerbRow row, int verbIndex, int targetSlot, bool open)
            where TKernels : struct, IPackKernels;
        public delegate void HostEdgeCollector(List<Edge> destination);

        public static CauseVerifyReport Verify<TKernels>(
            HostPack pack,
            ref BondTables tables,
            IReadOnlyList<EmittedCause> declaredCauses,
            int[] templateIds = null,
            HostProbeAction<TKernels> hostOpProbe = null,
            HostEdgeCollector hostEdgeCollector = null,
            int stepsPerProbe = 8)
            where TKernels : struct, IPackKernels
        {
            var report = new CauseVerifyReport();
            var declaredSet = new HashSet<(int verb, EdgeKind kind, ushort id, bool atClose)>();
            if (declaredCauses != null)
            {
                for (int i = 0; i < declaredCauses.Count; i++)
                {
                    EmittedCause c = declaredCauses[i];
                    declaredSet.Add((c.VerbIndex, c.Kind, c.EdgeId, c.AtClose));
                }
            }

            var missingSet = new HashSet<(int verb, EdgeKind kind, ushort id, bool atClose)>();
            int templateCount = pack.Templates > 0 ? pack.Templates : 1;
            int[] testTemplates;
            if (templateIds != null && templateIds.Length > 0)
            {
                testTemplates = templateIds;
            }
            else
            {
                testTemplates = new int[templateCount];
                for (int i = 0; i < templateCount; i++) testTemplates[i] = i;
            }
            if (stepsPerProbe < 1) stepsPerProbe = 1;
            var seen = new HashSet<int>(testTemplates);
            for (int i = 0; i < templateCount; i++)
                if (!seen.Contains(i)) report.TemplatesLeftOut++;

            var options = new HostOptions { Workers = 1 };
            using (var loop = new FrameLoop<TKernels>(pack, options))
            {
                int[] slots = new int[testTemplates.Length];
                for (int i = 0; i < testTemplates.Length; i++)
                    slots[i] = loop.Spawn(testTemplates[i]);
                while (loop.World.Epoch <= 1u)
                    loop.Step(); // Flush spawn-time events and advance past epoch 1 so Rewind keeps spawned slots live

                uint baseEpoch = loop.World.Epoch;

                fixed (BondTables* pTables = &tables)
                {
                    static void CollectObserved(
                        FrameLoop<TKernels> loop,
                        BondTables* pTables,
                        HashSet<(int verb, EdgeKind kind, ushort id, bool atClose)> declaredSet,
                        HashSet<(int verb, EdgeKind kind, ushort id, bool atClose)> missingSet,
                        CauseVerifyReport report,
                        int verbIdx,
                        in VerbRow row,
                        bool atClose,
                        List<Edge> extraEdges)
                    {
                        int evCount = loop.EventCount;
                        HostEvent* evs = loop.Events;
                        for (int e = 0; e < evCount; e++)
                        {
                            EdgeKind kind = evs[e].Entered ? EdgeKind.EventEnter : EdgeKind.EventLeave;
                            ushort id = (ushort)evs[e].Event;
                            RecordEdge(pTables, declaredSet, missingSet, report, verbIdx, in row, kind, id, atClose);
                        }
                        if (extraEdges != null)
                        {
                            for (int e = 0; e < extraEdges.Count; e++)
                                RecordEdge(pTables, declaredSet, missingSet, report, verbIdx, in row, extraEdges[e].Kind, extraEdges[e].Id, atClose);
                        }
                    }

                    static void RecordEdge(
                        BondTables* pTables,
                        HashSet<(int verb, EdgeKind kind, ushort id, bool atClose)> declaredSet,
                        HashSet<(int verb, EdgeKind kind, ushort id, bool atClose)> missingSet,
                        CauseVerifyReport report,
                        int verbIdx,
                        in VerbRow row,
                        EdgeKind kind,
                        ushort id,
                        bool atClose)
                    {
                        if (kind == EdgeKind.None) return;
                        report.EdgesObserved++;

                        // Check both the exact declared list AND the compiled VerbRow bitmask (when CausesKnown)
                        bool inExactList = declaredSet.Count > 0
                            ? declaredSet.Contains((verbIdx, kind, id, atClose))
                            : true;

                        ulong bit = RuleForm.EdgeBit(ref *pTables, kind, id);
                        ulong mask = atClose ? row.CausesAtClose : row.Causes;
                        bool inMask = (row.Flags & VerbFlags.CausesKnown) == 0 || (mask & bit) != 0;

                        if (!inExactList || !inMask)
                        {
                            if (missingSet.Add((verbIdx, kind, id, atClose)))
                                report.MissingCauses.Add(new VerifiedEdge((ushort)verbIdx, kind, id, atClose));
                        }
                    }

                    var hostEdges = new List<Edge>(16);

                    for (int vIdx = 0; vIdx < pTables->VerbCount; vIdx++)
                    {
                        VerbRow row = pTables->Verbs[vIdx];
                        if (row.Recipe != Recipe.Send &&
                            row.Recipe != Recipe.StatGrant &&
                            row.Recipe != Recipe.FlagGrant &&
                            row.Recipe != Recipe.HostGrant &&
                            row.Recipe != Recipe.HostOp)
                            continue;

                        int[] probeAmounts = BuildProbeAmounts(in row);

                        for (int sIdx = 0; sIdx < slots.Length; sIdx++)
                        {
                            int targetSlot = slots[sIdx];
                            int sourceSlot = slots[(sIdx + 1) % slots.Length];

                            for (int aIdx = 0; aIdx < probeAmounts.Length; aIdx++)
                            {
                                int amount = probeAmounts[aIdx];
                                if ((row.Recipe == Recipe.HostOp || row.Recipe == Recipe.HostGrant) && hostOpProbe == null)
                                {
                                    report.ProbesSkipped++;
                                    continue;
                                }
                                report.ProbesRun++;

                                loop.Rewind(baseEpoch);

                                uint grantSource = 0x200000u | 1u;

                                if (row.Recipe == Recipe.Send)
                                {
                                    loop.Send(targetSlot, sourceSlot, row.RecordKind, row.Channel, amount, 1, Origin.Direct);
                                    for (int step = 0; step < stepsPerProbe; step++)
                                    {
                                        loop.Step();
                                        CollectObserved(loop, pTables, declaredSet, missingSet, report, vIdx, in row, false, null);
                                    }
                                }
                                else if (row.Recipe == Recipe.StatGrant)
                                {
                                    ShapeKind shape = (ShapeKind)row.DefaultShape;
                                    StatLayer layer = (StatLayer)row.Layer;
                                    StatOp add = StatOp.Add(targetSlot, row.A, shape, amount, unchecked((int)grantSource), layer: layer);
                                    loop.Modify(in add);
                                    for (int step = 0; step < stepsPerProbe; step++)
                                    {
                                        loop.Step();
                                        CollectObserved(loop, pTables, declaredSet, missingSet, report, vIdx, in row, false, null);
                                    }

                                    StatOp rem = StatOp.RemoveSource(targetSlot, unchecked((int)grantSource));
                                    loop.Modify(in rem);
                                    for (int step = 0; step < stepsPerProbe; step++)
                                    {
                                        loop.Step();
                                        CollectObserved(loop, pTables, declaredSet, missingSet, report, vIdx, in row, true, null);
                                    }
                                }
                                else if (row.Recipe == Recipe.FlagGrant)
                                {
                                    loop.Send(targetSlot, sourceSlot, row.RecordKind, row.Channel, amount == 0 ? 1 : amount, 1, Origin.Direct);
                                    for (int step = 0; step < stepsPerProbe; step++)
                                    {
                                        loop.Step();
                                        CollectObserved(loop, pTables, declaredSet, missingSet, report, vIdx, in row, false, null);
                                    }

                                    if (row.ChannelOff != 0)
                                    {
                                        loop.Send(targetSlot, sourceSlot, row.RecordKind, row.ChannelOff, 1, 1, Origin.Direct);
                                        for (int step = 0; step < stepsPerProbe; step++)
                                        {
                                            loop.Step();
                                            CollectObserved(loop, pTables, declaredSet, missingSet, report, vIdx, in row, true, null);
                                        }
                                    }
                                }
                                else if (row.Recipe == Recipe.HostOp || row.Recipe == Recipe.HostGrant)
                                {
                                    if (hostOpProbe != null)
                                    {
                                        hostEdges.Clear();
                                        hostOpProbe(loop, ref row, vIdx, targetSlot, true);
                                        for (int step = 0; step < stepsPerProbe; step++)
                                        {
                                            loop.Step();
                                            hostEdgeCollector?.Invoke(hostEdges);
                                            CollectObserved(loop, pTables, declaredSet, missingSet, report, vIdx, in row, false, hostEdges);
                                            hostEdges.Clear();
                                        }

                                        if (row.Recipe == Recipe.HostGrant)
                                        {
                                            hostEdges.Clear();
                                            hostOpProbe(loop, ref row, vIdx, targetSlot, false);
                                            for (int step = 0; step < stepsPerProbe; step++)
                                            {
                                                loop.Step();
                                                hostEdgeCollector?.Invoke(hostEdges);
                                                CollectObserved(loop, pTables, declaredSet, missingSet, report, vIdx, in row, true, hostEdges);
                                                hostEdges.Clear();
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }

            return report;
        }

        static int[] BuildProbeAmounts(in VerbRow row)
        {
            if (row.Recipe == Recipe.FlagGrant)
                return new[] { 1 };

            var list = new List<int>(4);
            void Add(int val)
            {
                if (!list.Contains(val))
                    list.Add(val);
            }

            if (row.Min < row.Max)
            {
                Add(row.Max);
                Add(row.Min);
                Add(row.DefaultAmount);
                int mid = (int)(((long)row.Min + row.Max) / 2);
                if (mid != 0) Add(mid);
                if (row.Min < 0 && row.Max > 0) Add(-row.Max / 2);
            }
            else
            {
                Add(row.DefaultAmount != 0 ? row.DefaultAmount : 1);
            }

            return list.ToArray();
        }
    }
}
