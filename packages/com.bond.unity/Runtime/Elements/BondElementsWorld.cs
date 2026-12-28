using System;
using System.Collections.Generic;
using Bond.Elements;
using Py;
using UnityEngine;

namespace Bond.Unity.Elements
{
    [CreateAssetMenu(menuName = "Bond/Elements/World", fileName = "ElementsWorld")]
    public sealed class BondElementsWorld : ScriptableObject
    {
        [Serializable]
        public sealed class WindRow
        {
            public Vector3 Min;
            public Vector3 Max;
            [Tooltip("Wind in m/s; x is east.")]
            public Vector3 Velocity;
            [Min(0f)] public float Drag;
        }

        [Serializable]
        public sealed class WaterRow
        {
            public Vector3 Min;
            public Vector3 Max;
            [Tooltip("Height of the water surface.")]
            public float Surface;
            [Min(0f)] public float Density;
            [Min(0f)] public float LinearDrag;
            [Min(0f)] public float AngularDrag;
            public Vector3 Current;
        }

        [Serializable]
        public sealed class ScriptRow
        {
            [Min(0)] public int Frame;
            [Tooltip("light, splash or strike.")]
            public string Verb;
            [Tooltip("Scene ID of the thing to target.")]
            public string Target;
            [Min(1)] public int Amount;
        }

        [Header("Space")]
        [Tooltip("Gi grid cells per side as a power of two.")]
        [Range(5, 14)] public int GridPower;
        public float GridX;
        public float GridZ;
        [Min(1f)] public float GridSize;
        [Min(0f)] public float GroundHalfSize;
        public Vector3 Gravity;
        public List<WindRow> Wind = new List<WindRow>();
        public List<WaterRow> Water = new List<WaterRow>();
        public List<ScriptRow> Script = new List<ScriptRow>();

        public void Fill(ElementsScene scene)
        {
            GridPower = scene.GridPower; GridX = scene.GridX; GridZ = scene.GridZ; GridSize = scene.GridSize;
            GroundHalfSize = scene.GroundHalfSize; Gravity = U(scene.Gravity);
            Wind.Clear();
            foreach (WindVolume w in scene.Wind) Wind.Add(new WindRow { Min = U(w.Region.min), Max = U(w.Region.max), Velocity = U(w.Velocity), Drag = w.Drag });
            Water.Clear();
            foreach (WaterVolume w in scene.Water)
                Water.Add(new WaterRow { Min = U(w.Region.min), Max = U(w.Region.max), Surface = w.Surface, Density = w.Density, LinearDrag = w.LinearDrag, AngularDrag = w.AngularDrag, Current = U(w.Current) });
            Script.Clear();
            foreach (ElementsCommand c in scene.Script) Script.Add(new ScriptRow { Frame = c.Frame, Verb = c.Verb, Target = c.Target, Amount = c.Amount });
        }

        public ElementsScene ToScene()
        {
            var scene = new ElementsScene { GridPower = GridPower, GridX = GridX, GridZ = GridZ, GridSize = GridSize, GroundHalfSize = GroundHalfSize, Gravity = V(Gravity) };
            foreach (WindRow w in Wind)
                scene.Wind.Add(new WindVolume { Region = new Aabb(V(w.Min), V(w.Max)), Velocity = V(w.Velocity), Drag = w.Drag, Filter = Filter.Default });
            foreach (WaterRow w in Water)
                scene.Water.Add(new WaterVolume
                {
                    Region = new Aabb(V(w.Min), V(w.Max)), Up = new V3(0f, 1f, 0f), Surface = w.Surface, Density = w.Density,
                    LinearDrag = w.LinearDrag, AngularDrag = w.AngularDrag, Current = V(w.Current), Filter = Filter.Default,
                });
            foreach (ScriptRow s in Script)
                scene.Script.Add(new ElementsCommand { Frame = s.Frame, Verb = s.Verb, Target = s.Target, Amount = s.Amount });
            return scene;
        }

        static V3 V(Vector3 v) => new V3(v.x, v.y, v.z);

        static Vector3 U(V3 v) => new Vector3(v.x, v.y, v.z);
    }
}
