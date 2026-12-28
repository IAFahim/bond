using System.Collections.Generic;
using System.IO;
using Bond.Unity.Sv;
using Sv.Unity;
using Unity.Entities;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.UIElements;

namespace Bond.Unity.SvLego
{
    public sealed class BondSvLegoPlayground : MonoBehaviour
    {
        [Header("Settings (assets a designer edits)")]
        [Tooltip("The cast, the speed, the rewind history and what the HUD starts with")]
        public BondSvLegoWorldSettings WorldSettings;
        [Tooltip("Colours and sizes of the units, rings and floor")]
        public BondSvLegoLook Look;

        [Header("Scene")]
        public UIDocument Document;
        [Tooltip("Assigned to the UIDocument at start when it has none, so the HUD always draws")]
        public PanelSettings PanelSettings;
        [Tooltip("The HUD's stylesheet: layout, sizes and colours of the panels")]
        public StyleSheet Style;
        [Tooltip("Where the unit bodies are made. Empty: under this object.")]
        public Transform UnitsRoot;
        [Tooltip("Painted in the Look's floor colour. The units, shields and marker use its material, so they also draw in a player build")]
        public Renderer Floor;
        [Tooltip("On: sv steps in SvStepSystem with Bond's systems around it. Off: this component steps it (no ECS).")]
        public bool UseEcs = true;

        [System.NonSerialized] public int Target;
        [System.NonSerialized] public int Speaker;
        [System.NonSerialized] public ushort Issuer;
        [System.NonSerialized] public int ConfidenceBp;

        const float LongestSceneWait = 60f;

        public BondSvLegoSession Session { get; private set; }
        public bool UsesEcsWorld { get; private set; }
        public BondSvLegoPanel Panel { get; private set; }

        readonly List<Transform> bodies = new List<Transform>();
        readonly List<Transform> rings = new List<Transform>();
        Transform marker;
        MaterialPropertyBlock block;
        Entity svHandle = Entity.Null, bondHandle = Entity.Null;
        World boundWorld;
        World ecs;
        bool waiting;
        float waitedSince;

        public void Bind(World world)
        {
            if (ReferenceEquals(boundWorld, world)) return;
            boundWorld = world;
            if (Session != null) ResetWorld();
            else if (started && isActiveAndEnabled) Begin();
        }

        World WorldToRunIn => boundWorld ?? World.DefaultGameObjectInjectionWorld;

        [SerializeField, HideInInspector] bool started;

        void Start()
        {
            started = true;
            Begin();
        }

        void OnEnable()
        {
            if (started) Begin();
        }

        void OnDisable()
        {
            End();
        }

        public void Begin()
        {
            if (Session != null) return;
            if (!HasEverythingAssigned()) { enabled = false; return; }
            ecs = UseEcs ? WorldToRunIn : null;
            UsesEcsWorld = ecs != null && ecs.IsCreated;
            if (UseEcs && boundWorld != null && !UsesEcsWorld)
            {
                waiting = false;
                return;
            }
            if (UsesEcsWorld && BondSvEntities.HasDriver(ecs.EntityManager))
            {
                Debug.LogError("BondSvLegoPlayground on '" + name + "': another playground already runs in world '" + ecs.Name + "'. Keep one, or turn off Use Ecs on this one.", this);
                enabled = false;
                return;
            }
            if (WaitForTheScene()) return;
            Session = new BondSvLegoSession(WorldSettings, UsesEcsWorld ? ecs : null);
            Issuer = (ushort)Mathf.Clamp(WorldSettings.Issuer, 0, BondSvLegoSession.IssuerNames.Length - 1);
            ConfidenceBp = Mathf.Clamp(WorldSettings.ConfidenceBp, 0, 10000);
            Target = Mathf.Clamp(Target, 0, Mathf.Max(0, Session.Units.Count - 1));
            Speaker = Mathf.Clamp(Speaker, 0, Mathf.Max(0, Session.Units.Count - 1));
            if (UsesEcsWorld)
            {
                EntityManager em = ecs.EntityManager;
                svHandle = SvEntities.Publish(em, Session.World, SvClock.RenderFrame);
                bondHandle = BondSvEntities.Publish(em, Session.Driver);
            }
            Session.Driver.Note(UsesEcsWorld ? "stepping through SvStepSystem in world '" + ecs.Name + "' with Bond's systems around it" : "stepping without ECS");
            BuildBodies();
            if (Document.panelSettings == null) Document.panelSettings = PanelSettings;
            Panel = new BondSvLegoPanel(this);
            Panel.Build(Document.rootVisualElement, Style);
        }

        public bool IsWaitingForTheScene => waiting;

        bool WaitForTheScene()
        {
            bool loading = UsesEcsWorld && BondSvLegoSession.SceneIsLoading(ecs);
            if (loading && !waiting) waitedSince = Time.realtimeSinceStartup;
            if (loading && Time.realtimeSinceStartup - waitedSince > LongestSceneWait)
            {
                Debug.LogError("BondSvLegoPlayground on '" + name + "': a SubScene is still loading after " + LongestSceneWait + " seconds. Starting without it.", this);
                loading = false;
            }
            return waiting = loading;
        }

        bool HasEverythingAssigned()
        {
            var missing = new List<string>();
            if (WorldSettings == null) missing.Add("World Settings (a BondSvLegoWorldSettings asset)");
            if (Look == null) missing.Add("Look (a BondSvLegoLook asset)");
            if (Document == null) missing.Add("Document (the UIDocument for the HUD)");
            else if (Document.panelSettings == null && PanelSettings == null) missing.Add("Panel Settings (the HUD cannot draw without it)");
            if (missing.Count == 0) return true;
            Debug.LogError("BondSvLegoPlayground on '" + name + "': assign " + string.Join(", ", missing) +
                           " in the Inspector. Bond > Build Sv Lego Playground makes a scene with all of them.", this);
            return false;
        }

        public string ExportArmedRules()
        {
            if (Session == null) return "The playground is not running.";
            string path = Path.GetFullPath(Path.Combine(Directory.GetParent(Application.dataPath).FullName, WorldSettings.ArmedRulesFile ?? ""));
            if (!File.Exists(path)) return "No rules file at " + path + ": set Armed Rules File in the world settings.";
            var skipped = new List<string>();
            List<string> rows = Session.ArmedRuleRows(skipped);
            string before = File.ReadAllText(path);
            string after = BondRuleExport.AppendRows(before, rows, out int added);
            if (added > 0) File.WriteAllText(path, after);
            string said = added == 0
                ? (rows.Count == 0 ? "No armed rule to export" : "Every armed rule is already in " + path)
                : "Exported " + added + (added == 1 ? " rule" : " rules") + " to " + path + "; run bash eng/gen-unity-lego.sh to make them pack rules";
            if (skipped.Count > 0) said += " (left out: " + string.Join("; ", skipped) + ")";
            Session.Driver.Note(said);
            return said;
        }

        public void ResetWorld()
        {
            End();
            Begin();
        }

        void Update()
        {
            if (boundWorld != null && UsesEcsWorld && !ecs.IsCreated)
            {
                End();
                return;
            }
            if (Session == null && waiting) Begin();
            if (Session == null) return;
            if (!UsesEcsWorld && Session.Driver.BeforeStep(Time.deltaTime))
            {
                Session.World.Step();
                Session.Driver.AfterStep();
            }
            UpdateBodies();
            Panel?.Refresh(Time.unscaledDeltaTime);
        }

        void OnDestroy()
        {
            End();
        }

        void End()
        {
            waiting = false;
            UsesEcsWorld = false;
            if (Session == null) return;
            if (ecs != null && ecs.IsCreated)
            {
                EntityManager em = ecs.EntityManager;
                if (bondHandle != Entity.Null) BondSvEntities.Unpublish(em, bondHandle);
                if (svHandle != Entity.Null && em.Exists(svHandle)) SvEntities.Unpublish(em, svHandle);
            }
            bondHandle = svHandle = Entity.Null;
            Panel?.Clear();
            Panel = null;
            foreach (Transform t in bodies) if (t != null) Destroy(t.gameObject);
            foreach (Transform t in rings) if (t != null) Destroy(t.gameObject);
            bodies.Clear();
            rings.Clear();
            if (marker != null) Destroy(marker.gameObject);
            Session.Dispose();
            Session = null;
        }

        void BuildBodies()
        {
            Transform root = UnitsRoot != null ? UnitsRoot : transform;
            block = new MaterialPropertyBlock();
            int count = Session.Units.Count;
            for (int i = 0; i < count; i++)
            {
                float angle = i * Mathf.PI * 2f / count;
                var groundPosition = new Vector3(Mathf.Cos(angle) * Look.RingRadius, 0f, Mathf.Sin(angle) * Look.RingRadius);
                if (Session.TryGetSceneEntity(i, out _)) bodies.Add(null);
                else
                {
                    GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                    body.name = "Unit " + i + " " + Session.Units[i].Name;
                    UseFloorMaterial(body);
                    body.transform.SetParent(root, false);
                    body.transform.localPosition = groundPosition + Vector3.up;
                    bodies.Add(body.transform);
                }

                GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                ring.name = "Shield " + i;
                UseFloorMaterial(ring);
                RemoveCollider(ring);
                ring.transform.SetParent(root, false);
                ring.transform.localPosition = groundPosition + Vector3.up * 0.05f;
                ring.transform.localScale = new Vector3(Look.ShieldRingSize, 0.04f, Look.ShieldRingSize);
                rings.Add(ring.transform);
            }
            if (Floor != null) Paint(Floor.transform, Look.Floor);
            GameObject m = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            m.name = "Target Marker";
            UseFloorMaterial(m);
            RemoveCollider(m);
            m.transform.SetParent(root, false);
            m.transform.localScale = new Vector3(Look.TargetMarkerSize, 0.02f, Look.TargetMarkerSize);
            marker = m.transform;
            Paint(marker, Look.TargetMarker);
        }

        void UseFloorMaterial(GameObject go)
        {
            if (Floor != null && Floor.sharedMaterial != null) go.GetComponent<Renderer>().sharedMaterial = Floor.sharedMaterial;
        }

        static void RemoveCollider(GameObject go)
        {
            var c = go.GetComponent<Collider>();
            if (c != null) Destroy(c);
        }

        void UpdateBodies()
        {
            for (int i = 0; i < bodies.Count; i++)
            {
                int health = Session.Health(i), max = Mathf.Max(1, Session.MaxHealth(i));
                bool dead = Session.Level(i, LegoPackSv.Event.Dead) || health <= 0;
                bool stunned = Session.Level(i, LegoPackSv.Event.Stunned) || Session.StunTicks(i) > 0;
                if (bodies[i] != null)
                {
                    Paint(bodies[i], Look.BodyColour(health / (float)max, stunned, dead));
                    float height = Look.BodyHeight(Session.Power(i), dead);
                    bodies[i].localScale = new Vector3(Look.BodyWidth, height, Look.BodyWidth);
                    if (Session.TryGetBodyPlace(i, out Vector3 place, out Quaternion turn))
                    {
                        bodies[i].localPosition = place;
                        bodies[i].localRotation = turn;
                        rings[i].localPosition = new Vector3(place.x, 0.05f, place.z);
                    }
                    else
                    {
                        Vector3 p = bodies[i].localPosition;
                        bodies[i].localPosition = new Vector3(p.x, height, p.z);
                    }
                }
                else if (TryGetGround(i, out Vector3 under)) rings[i].position = under + Vector3.up * 0.05f;

                bool shielded = Session.Shield(i) > 0 && !dead;
                rings[i].gameObject.SetActive(shielded);
                if (shielded) Paint(rings[i], Look.Shield);
            }
            if (marker != null && TryGetGround(Target, out Vector3 ground)) marker.position = ground + Vector3.up * 0.02f;
        }

        public bool TryGetGround(int unit, out Vector3 ground)
        {
            ground = default;
            if (unit < 0 || unit >= bodies.Count) return false;
            float floor = rings[unit].parent.position.y;
            if (bodies[unit] != null)
            {
                Vector3 at = bodies[unit].position;
                ground = new Vector3(at.x, floor, at.z);
                return true;
            }
            if (!Session.TryGetSceneEntity(unit, out Entity entity) || !ecs.EntityManager.HasComponent<LocalToWorld>(entity)) return false;
            var place = ecs.EntityManager.GetComponentData<LocalToWorld>(entity).Position;
            ground = new Vector3(place.x, floor, place.z);
            return true;
        }

        public Color BodyColourOf(int unit)
        {
            if (BodyOf(unit) == null) return Color.clear;
            bodies[unit].GetComponent<Renderer>().GetPropertyBlock(block);
            return block.GetColor("_BaseColor");
        }

        public Transform BodyOf(int unit) => unit >= 0 && unit < bodies.Count ? bodies[unit] : null;

        void Paint(Transform t, Color c)
        {
            var r = t.GetComponent<Renderer>();
            if (r == null) return;
            r.GetPropertyBlock(block);
            block.SetColor("_BaseColor", c);
            block.SetColor("_Color", c);
            r.SetPropertyBlock(block);
        }
    }
}
