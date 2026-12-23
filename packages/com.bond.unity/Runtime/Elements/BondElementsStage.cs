using System;
using System.Collections.Generic;
using Bond.Elements;
using Py;
using UnityEngine;

namespace Bond.Unity.Elements
{
    public sealed unsafe class BondElementsStage : MonoBehaviour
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
            [Tooltip("The name of a thing under this stage.")]
            public string Target;
            [Min(1)] public int Amount;
        }

        [Header("Data")]
        [Tooltip("The sv law: elements.sv.json.")]
        public TextAsset Law;
        public BondElementsMaterials Materials;
        public BondElementsTuning Tuning;

        [Header("Space")]
        [Tooltip("Gi grid cells per side as a power of two.")]
        [Range(4, 10)] public int GridPower;
        public float GridX;
        public float GridZ;
        [Min(1f)] public float GridSize;
        [Min(0f)] public float GroundHalfSize;
        public Vector3 Gravity;
        public List<WindRow> Wind = new List<WindRow>();
        public List<WaterRow> Water = new List<WaterRow>();
        public List<ScriptRow> Script = new List<ScriptRow>();
        public List<BondElementsThing> Things = new List<BondElementsThing>();

        [Header("Look")]
        public Color Flame = new Color(1f, 0.45f, 0.05f);
        public Color Ice = new Color(0.55f, 0.8f, 1f);
        public Color Spark = new Color(1f, 1f, 0.6f);
        public Color Ash = new Color(0.12f, 0.11f, 0.1f);
        [Range(0f, 1f)] public float WetShade = 0.55f;
        [Tooltip("A flat quad over the ground that shows Gi heat (red) and cold (blue).")]
        public Renderer HeatOverlay;
        [Tooltip("Field value drawn at full strength in the overlay.")]
        [Min(1f)] public float OverlayFull = 1600f;

        public ElementsSession Session { get; private set; }

        int[] rows;
        MaterialPropertyBlock block;
        Texture2D overlay;
        Color32[] pixels;
        short[] heat;
        short[] cold;
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int ColorId = Shader.PropertyToID("_Color");
        static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
        static readonly int MainTex = Shader.PropertyToID("_MainTex");

        void OnEnable()
        {
            if (Law == null || Materials == null || Tuning == null)
            {
                Debug.LogError("BondElementsStage on " + name + " needs Law (elements.sv.json), Materials and Tuning assigned in the Inspector.", this);
                enabled = false;
                return;
            }

            Session = new ElementsSession(Law.text, Materials.ToMaterials(), Tuning.ToTuning(), BuildScene());
            rows = new int[Things.Count];
            for (int i = 0; i < Things.Count; i++) rows[i] = Things[i] != null ? Session.RowOf(Things[i].name) : -1;
            block = new MaterialPropertyBlock();
            if (HeatOverlay != null)
            {
                int side = Session.FieldSide;
                overlay = new Texture2D(side, side, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                pixels = new Color32[side * side];
                heat = new short[side * side];
                cold = new short[side * side];
            }
        }

        void OnDisable()
        {
            Session?.Dispose();
            Session = null;
            if (overlay != null) Destroy(overlay);
            overlay = null;
        }

        void FixedUpdate()
        {
            Session?.Tick();
        }

        void LateUpdate()
        {
            if (Session == null) return;
            ElementsLanes ids = Session.Ids;
            bool flicker = (Session.Frame & 4) != 0;
            for (int i = 0; i < Things.Count; i++)
            {
                BondElementsThing thing = Things[i];
                int row = rows[i];
                if (thing == null || row < 0) continue;
                if (thing.Dynamic)
                {
                    Body body = Session.Py.Bodies.Ptr[Session.BodyOf(row)];
                    thing.transform.SetPositionAndRotation(new Vector3(body.Pose.pos.x, body.Pose.pos.y, body.Pose.pos.z), new Quaternion(body.Pose.rot.x, body.Pose.rot.y, body.Pose.rot.z, body.Pose.rot.w));
                }

                if (thing.Body == null) continue;
                Color c = Materials.LookOf(thing.Material);
                if (Session.Level(row, ids.BurnedOut)) c = Ash;
                if (Session.Lane(row, ids.Wet) > 0) c *= WetShade;
                if (Session.Level(row, ids.Frozen)) c = Color.Lerp(c, Ice, 0.8f);
                if (Session.Level(row, ids.OnFire)) c = Color.Lerp(c, Flame, flicker ? 0.9f : 0.7f);
                if (Session.Level(row, ids.Charged) && flicker) c = Spark;
                c.a = 1f;
                thing.Body.GetPropertyBlock(block);
                block.SetColor(BaseColor, c);
                block.SetColor(ColorId, c);
                thing.Body.SetPropertyBlock(block);
            }

            if (HeatOverlay != null && overlay != null) DrawOverlay();
        }

        void DrawOverlay()
        {
            fixed (short* h = heat) Session.CopyField(ElementsSession.HeatLayer, h);
            fixed (short* k = cold) Session.CopyField(ElementsSession.ColdLayer, k);
            float scale = 255f / OverlayFull;
            for (int i = 0; i < pixels.Length; i++)
            {
                int hot = Mathf.Clamp((int)(heat[i] * scale), 0, 255);
                int chill = Mathf.Clamp((int)(cold[i] * scale), 0, 255);
                pixels[i] = new Color32((byte)hot, (byte)(hot >> 2), (byte)chill, (byte)Mathf.Clamp(Math.Max(hot, chill) * 3 / 4, 0, 200));
            }

            overlay.SetPixels32(pixels);
            overlay.Apply(false);
            HeatOverlay.GetPropertyBlock(block);
            block.SetTexture(BaseMap, overlay);
            block.SetTexture(MainTex, overlay);
            block.SetColor(BaseColor, Color.white);
            block.SetColor(ColorId, Color.white);
            HeatOverlay.SetPropertyBlock(block);
        }

        public int CountWhere(string group, int eventIndex)
        {
            if (Session == null) return 0;
            int n = 0;
            for (int i = 0; i < Things.Count; i++)
                if (Things[i] != null && rows[i] >= 0 && (group == null || Things[i].Group == group) && Session.Level(rows[i], eventIndex)) n++;
            return n;
        }

        public ElementsScene BuildScene()
        {
            var scene = new ElementsScene { GridPower = GridPower, GridX = GridX, GridZ = GridZ, GridSize = GridSize, GroundHalfSize = GroundHalfSize, Gravity = V(Gravity) };
            foreach (BondElementsThing t in Things)
            {
                if (t == null) continue;
                Vector3 p = t.transform.position;
                scene.Things.Add(new ElementsThing
                {
                    Name = t.name, Group = t.Group, Material = t.Material, Position = V(p), HalfSize = V(t.HalfSize),
                    Body = t.Dynamic ? ElementsBody.Dynamic : ElementsBody.Static, Solid = t.Solid, Mass = t.Mass,
                });
            }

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

        public void Load(ElementsScene scene, Material look, Material overlayLook)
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
            Things.Clear();
            foreach (ElementsThing t in scene.Things)
            {
                GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = t.Name;
                go.transform.SetParent(transform, false);
                go.transform.position = U(t.Position);
                go.transform.localScale = U(t.HalfSize) * 2f;
                Collider collider = go.GetComponent<Collider>();
                if (collider != null) DestroyNow(collider);
                Renderer r = go.GetComponent<Renderer>();
                if (look != null) r.sharedMaterial = look;
                BondElementsThing thing = go.AddComponent<BondElementsThing>();
                thing.Material = t.Material; thing.Group = t.Group; thing.Dynamic = t.Body == ElementsBody.Dynamic; thing.Solid = t.Solid;
                thing.Mass = t.Mass; thing.HalfSize = U(t.HalfSize); thing.Body = r;
                Things.Add(thing);
            }

            GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "Heat overlay";
            quad.transform.SetParent(transform, false);
            quad.transform.position = new Vector3(GridX + GridSize * 0.5f, 0.25f, GridZ + GridSize * 0.5f);
            quad.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            quad.transform.localScale = new Vector3(GridSize, GridSize, 1f);
            Collider qc = quad.GetComponent<Collider>();
            if (qc != null) DestroyNow(qc);
            HeatOverlay = quad.GetComponent<Renderer>();
            if (overlayLook != null) HeatOverlay.sharedMaterial = overlayLook;
        }

        static void DestroyNow(UnityEngine.Object o)
        {
            if (Application.isPlaying) Destroy(o);
            else DestroyImmediate(o);
        }

        static V3 V(Vector3 v) => new V3(v.x, v.y, v.z);

        static Vector3 U(V3 v) => new Vector3(v.x, v.y, v.z);
    }
}
