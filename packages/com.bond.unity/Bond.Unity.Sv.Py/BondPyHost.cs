using System;
using System.Collections.Generic;
using Bond;
using Bond.Unity.Sv;
using Py;
using Sv.Bond;
using UnityEngine;
using Pose = global::Py.Pose;
using PyWorld = global::Py.World;

[assembly: UnityEngine.Scripting.AlwaysLinkAssembly]

namespace Bond.Unity.Sv.Py
{
    [UnityEngine.Scripting.Preserve]
    public sealed unsafe class BondSvPyBridge : IBondBodyPlaces
    {
        public readonly PyBridgeState State;

        public BondSvPyBridge(PyBridgeState state)
        {
            State = state ?? throw new ArgumentNullException(nameof(state));
        }

        public string Name => "com.iafahim.py";

        [UnityEngine.Scripting.Preserve]
        public static IBondHostBridge Create(int[] unitSlots, float[] unitX, float[] unitY, int historyFrames, ScriptableObject stage)
        {
            if (!(stage is BondPyStageSettings settings))
            {
                Debug.LogError("Bond py bridge: the world settings' Physics Stage is " + (stage == null ? "empty" : "a " + stage.GetType().Name) + "; assign a BondPyStageSettings asset (Create > Bond > Py Stage Settings).", stage);
                return null;
            }
            List<string> problems = settings.Problems();
            if (problems.Count > 0)
            {
                Debug.LogError("Bond py bridge: " + settings.name + ": " + string.Join(" ", problems) + " No py physics this run.", settings);
                return null;
            }

            int units = unitSlots == null ? 0 : Math.Min(unitSlots.Length, Math.Min(unitX?.Length ?? 0, unitY?.Length ?? 0));
            int slots = 64;
            for (int i = 0; i < units; i++)
                if (unitSlots[i] + 1 > slots) slots = unitSlots[i] + 1;
            var state = PyBridgeState.WithOwnWorld(
                capacity: Math.Max(settings.BodyCapacity, units + 2),
                slots: slots,
                maxAnchors: Math.Max(1, settings.Anchors.Count),
                snapshotWindow: Math.Max(64, historyFrames + 16));
            try
            {
                Build(state, settings, unitSlots, unitX, unitY, units);
            }
            catch
            {
                state.Dispose();
                throw;
            }
            return new BondSvPyBridge(state);
        }

        static void Build(PyBridgeState state, BondPyStageSettings settings, int[] unitSlots, float[] unitX, float[] unitY, int units)
        {
            PyWorld* world = state.World;
            world->Gravity = V(settings.Gravity);

            int groundShape = world->Shapes.AddBox(default, new V3(settings.GroundHalfSize.x, 0.5f, settings.GroundHalfSize.y), Q.Identity);
            int ground = world->AddStatic(groundShape, new Pose(Q.Identity, new V3(0f, -0.5f, 0f)), Filter.Default);
            if (settings.GroundTouch >= 0) state.SetTouch(ground, (ushort)settings.GroundTouch);

            if (settings.PadTrigger >= 0)
            {
                int padShape = world->Shapes.AddBox(default, V(settings.PadHalfSize), Q.Identity);
                int pad = world->AddStatic(padShape, new Pose(Q.Identity, V(settings.PadCentre)), Filter.Default);
                state.AddTrigger(pad, (ushort)settings.PadTrigger);
            }

            int unitShape = world->Shapes.AddBox(default, V(settings.UnitHalfSize), Q.Identity);
            for (int i = 0; i < units; i++)
            {
                float x = (unitX[i] - settings.CentrePlace) * settings.MetresPerPlace;
                float z = (unitY[i] - settings.CentrePlace) * settings.MetresPerPlace;
                int body = world->AddDynamic(unitShape, new Pose(Q.Identity, new V3(x, settings.UnitHalfSize.y, z)), settings.UnitMass, Filter.Default);
                state.BindSlot((uint)unitSlots[i], body);
            }

            for (int a = 0; a < settings.Anchors.Count; a++)
                state.SetAnchor((ushort)a, new Pose(Q.Identity, V(settings.Anchors[a])));
        }

        static V3 V(Vector3 v) => new V3(v.x, v.y, v.z);

        public bool TryGetPlace(uint slot, out Vector3 position, out Quaternion rotation)
        {
            position = default;
            rotation = Quaternion.identity;
            int body = State.BodyOf(slot);
            if (body < 0) return false;
            Pose pose = State.World->Bodies.Ptr[body].Pose;
            position = new Vector3(pose.pos.x, pose.pos.y, pose.pos.z);
            rotation = new Quaternion(pose.rot.x, pose.rot.y, pose.rot.z, pose.rot.w);
            return true;
        }

        public void Handle(ref BondOp op, uint target)
        {
            if (BondPorts.IsPy((byte)op.Kind)) State.Handle(ref op, target);
        }

        public void CaptureSnapshot(uint frame) => State.CaptureSnapshot(frame);

        public void Step(uint frame, float deltaTime, List<Edge> outEdges) => State.Step(deltaTime, outEdges);

        public bool RestoreSnapshot(uint frame) => State.RestoreSnapshot(frame);

        public bool CanRestore(uint frame) => State.CanRestore(frame);

        public string RestoreRefusal => State.RestoreRefusal;

        public void Dispose() => State.Dispose();
    }
}
