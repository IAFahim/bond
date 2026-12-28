using System.Collections.Generic;
using Bond.Elements;
using Py;
using UnityEngine;

namespace Bond.Unity.Elements
{
    public sealed unsafe class BondElementsStage : MonoBehaviour
    {
        [Header("Data")]
        [Tooltip("The sv law: elements.sv.json.")]
        public TextAsset Law;
        public BondElementsMaterials Materials;
        public BondElementsTuning Tuning;
        public BondElementsWorld World;
        public BondElementsPresentation Presentation;
        public List<BondElementsThing> Things = new List<BondElementsThing>();
        [Tooltip("A quad that shows heat and cold from Gi.")]
        public Renderer HeatOverlay;

        public ElementsSession Session { get; private set; }

        int[] rows;
        MaterialPropertyBlock block;
        Texture2D overlay;
        Color32[] pixels;
        short[] heat;
        short[] cold;
        int baseColor;
        int colorId;
        int baseMap;
        int mainTex;

        void OnEnable()
        {
            if (Law == null || Materials == null || Tuning == null || World == null || Presentation == null)
            {
                Debug.LogError("BondElementsStage on " + name + " needs Law (elements.sv.json), Materials, Tuning, World and Presentation assigned in the Inspector.", this);
                enabled = false;
                return;
            }

            if (Presentation.FlickerFrames < 1 || Presentation.OverlayFull <= 0)
            {
                Debug.LogError("Assign positive Flicker Frames and Overlay Full in Elements Presentation.", this);
                enabled = false;
                return;
            }

            baseColor = Shader.PropertyToID("_BaseColor");
            colorId = Shader.PropertyToID("_Color");
            baseMap = Shader.PropertyToID("_BaseMap");
            mainTex = Shader.PropertyToID("_MainTex");
            Session = new ElementsSession(Law.text, Materials.ToMaterials(), Tuning.ToTuning(), BuildScene());
            rows = new int[Things.Count];
            for (int i = 0; i < Things.Count; i++) rows[i] = Things[i] != null ? Session.RowOf(Things[i].SceneId) : -1;
            block = new MaterialPropertyBlock();
            if (HeatOverlay != null)
            {
                PlaceOverlay(HeatOverlay.transform);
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
            if (rows.Length != Things.Count)
            {
                Debug.LogError("The list of things changed during play. Restart the stage to load the new list.", this);
                enabled = false;
                return;
            }

            ElementsLanes ids = Session.Ids;
            bool flicker = (Session.Frame / (uint)Presentation.FlickerFrames & 1) != 0;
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
                if (Session.Level(row, ids.BurnedOut)) c = Presentation.Ash;
                if (Session.Lane(row, ids.Wet) > 0) c *= Presentation.WetShade;
                if (Session.Level(row, ids.Frozen)) c = Color.Lerp(c, Presentation.Ice, Presentation.IceMix);
                if (Session.Level(row, ids.OnFire)) c = Color.Lerp(c, Presentation.Flame, flicker ? Presentation.FlameHigh : Presentation.FlameLow);
                if (Session.Level(row, ids.Charged) && flicker) c = Presentation.Spark;
                c.a = 1f;
                thing.Body.GetPropertyBlock(block);
                block.SetColor(baseColor, c);
                block.SetColor(colorId, c);
                thing.Body.SetPropertyBlock(block);
            }

            if (HeatOverlay != null && overlay != null) DrawOverlay();
        }

        void DrawOverlay()
        {
            fixed (short* h = heat) Session.CopyField(ElementsSession.HeatLayer, h);
            fixed (short* k = cold) Session.CopyField(ElementsSession.ColdLayer, k);
            float scale = 1f / Presentation.OverlayFull;
            for (int i = 0; i < pixels.Length; i++)
            {
                Color hot = Presentation.Hot * Mathf.Clamp01(heat[i] * scale);
                Color chill = Presentation.Cold * Mathf.Clamp01(cold[i] * scale);
                pixels[i] = hot + chill;
            }

            overlay.SetPixels32(pixels);
            overlay.Apply(false);
            HeatOverlay.GetPropertyBlock(block);
            block.SetTexture(baseMap, overlay);
            block.SetTexture(mainTex, overlay);
            block.SetColor(baseColor, Color.white);
            block.SetColor(colorId, Color.white);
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
            ElementsScene scene = World.ToScene();
            foreach (BondElementsThing t in Things)
            {
                if (t == null) continue;
                Vector3 p = t.transform.position;
                scene.Things.Add(new ElementsThing
                {
                    Name = t.SceneId, Group = t.Group, Material = t.Material, Position = V(p), HalfSize = V(t.transform.localScale * 0.5f),
                    Body = t.Dynamic ? ElementsBody.Dynamic : ElementsBody.Static, Solid = t.Solid, Mass = t.Mass,
                });
            }

            return scene;
        }

        public void Load(ElementsScene scene, UnityEngine.Material look, UnityEngine.Material overlayLook)
        {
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
                thing.SceneId = t.Name;
                thing.Material = t.Material; thing.Group = t.Group; thing.Dynamic = t.Body == ElementsBody.Dynamic; thing.Solid = t.Solid;
                thing.Mass = t.Mass; thing.Body = r;
                Things.Add(thing);
            }

            GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "Heat overlay";
            quad.transform.SetParent(transform, false);
            PlaceOverlay(quad.transform);
            Collider qc = quad.GetComponent<Collider>();
            if (qc != null) DestroyNow(qc);
            HeatOverlay = quad.GetComponent<Renderer>();
            if (overlayLook != null) HeatOverlay.sharedMaterial = overlayLook;
        }

        void PlaceOverlay(Transform surface)
        {
            float half = World.GridSize / (1 << World.GridPower) * 0.5f;
            surface.position = new Vector3(World.GridX - half + World.GridSize * 0.5f, Presentation.OverlayHeight, World.GridZ - half + World.GridSize * 0.5f);
            surface.rotation = Quaternion.Euler(90f, 0f, 0f);
            surface.localScale = new Vector3(World.GridSize, World.GridSize, 1f);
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
