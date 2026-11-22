using System;
using System.Collections.Generic;
using Bond.Unity.Sv;
using Sv.Unity;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;

namespace Bond.Unity.SvLego
{
    /// <summary>
    /// The designer's playground: Bond driving the real Lego sv pack in the scene. The sv world steps in
    /// <c>SvStepSystem</c>; Bond applies before it and observes after it (BondSvApplySystem, BondSvObserveSystem).
    /// Units are spheres: green to red with health, taller with power, a cyan ring while shielded, yellow while
    /// stunned, grey when dead. The HUD (BondSvLegoPanel) is where commands and rules are said.
    /// </summary>
    public sealed class BondSvLegoPlayground : MonoBehaviour
    {
        public UIDocument Document;
        [Tooltip("Used when the UIDocument has none, so the HUD always draws")]
        public PanelSettings PanelSettings;
        public StyleSheet Style;
        public Transform UnitsRoot;
        [Tooltip("Painted dark so the units stand out")]
        public Renderer Floor;
        [Tooltip("sv frames per second while running")]
        public float StepsPerSecond = 20f;
        [Tooltip("Drive sv through the ECS systems (SvStepSystem with Bond around it). Off: this component steps it.")]
        public bool UseEcs = true;
        public bool StartPaused;

        // What the designer has chosen in the HUD.
        [NonSerialized] public int Target;
        [NonSerialized] public int Speaker;
        [NonSerialized] public ushort Issuer = BondSvLegoSession.Designer;
        [NonSerialized] public int ConfidenceBp = 10000;

        public BondSvLegoSession Session { get; private set; }
        public bool UsesEcsWorld { get; private set; }
        public BondSvLegoPanel Panel { get; private set; }

        readonly List<Transform> bodies = new List<Transform>();
        readonly List<Transform> rings = new List<Transform>();
        Transform marker;
        MaterialPropertyBlock block;
        Entity svHandle = Entity.Null, bondHandle = Entity.Null;
        World ecs;

        void Start()
        {
            Begin();
        }

        /// <summary>Creates the session, publishes it to the ECS world, builds the units and the HUD. Safe to call again.</summary>
        public void Begin()
        {
            if (Session != null) return;
            Session = new BondSvLegoSession();
            Session.Driver.StepsPerSecond = StepsPerSecond;
            Session.Driver.Paused = StartPaused;
            ecs = UseEcs ? World.DefaultGameObjectInjectionWorld : null;
            UsesEcsWorld = ecs != null && ecs.IsCreated;
            if (UsesEcsWorld)
            {
                EntityManager em = ecs.EntityManager;
                svHandle = SvEntities.Publish(em, Session.World);
                bondHandle = BondSvEntities.Publish(em, Session.Driver);
            }
            Session.Driver.Note(UsesEcsWorld ? "stepping through SvStepSystem with Bond's systems around it" : "stepping without ECS");
            BuildBodies();
            if (Document != null)
            {
                if (Document.panelSettings == null && PanelSettings != null) Document.panelSettings = PanelSettings;
                if (Document.panelSettings == null) Debug.LogWarning("BondSvLegoPlayground: the UIDocument has no PanelSettings, so the HUD cannot draw. Rebuild the scene (Bond > Build Sv Lego Playground).");
                Panel = new BondSvLegoPanel(this);
                Panel.Build(Document.rootVisualElement, Style);
            }
        }

        /// <summary>Throws the world away and starts again from frame 0 with no rules armed.</summary>
        public void ResetWorld()
        {
            End();
            Begin();
        }

        void Update()
        {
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
            bodies.Clear();
            rings.Clear();
            if (marker != null) Destroy(marker.gameObject);
            Session.Dispose();
            Session = null;
        }

        // ------------------------------------------------------------------ visuals

        void BuildBodies()
        {
            Transform root = UnitsRoot != null ? UnitsRoot : transform;
            block = new MaterialPropertyBlock();
            int n = Session.Units.Count;
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2f / n;
                var pos = new Vector3(Mathf.Cos(a) * 7f, 0f, Mathf.Sin(a) * 7f);
                GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                body.name = "Unit " + i + " " + Session.Units[i].Name;
                body.transform.SetParent(root, false);
                body.transform.localPosition = pos + Vector3.up;
                bodies.Add(body.transform);

                GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                ring.name = "Shield";
                RemoveCollider(ring);
                ring.transform.SetParent(root, false);
                ring.transform.localPosition = pos + Vector3.up * 0.05f;
                ring.transform.localScale = new Vector3(2.2f, 0.04f, 2.2f);
                rings.Add(ring.transform);
            }
            if (Floor != null) Paint(Floor.transform, new Color(0.1f, 0.13f, 0.19f));
            GameObject m = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            m.name = "Target Marker";
            RemoveCollider(m);
            m.transform.SetParent(root, false);
            m.transform.localScale = new Vector3(2.8f, 0.02f, 2.8f);
            marker = m.transform;
            Paint(marker, new Color(1f, 1f, 1f, 1f));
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
                float ratio = Mathf.Clamp01(health / (float)max);
                Color c = dead ? new Color(0.25f, 0.25f, 0.28f) : Color.Lerp(new Color(0.95f, 0.2f, 0.2f), new Color(0.2f, 0.9f, 0.45f), ratio);
                if (stunned && !dead) c = Color.Lerp(c, new Color(1f, 0.9f, 0.1f), 0.65f);
                Paint(bodies[i], c);
                float height = dead ? 0.4f : Mathf.Clamp(1f + (Session.Power(i) - 10) / 60f, 0.5f, 3f);
                bodies[i].localScale = new Vector3(1.2f, height, 1.2f);
                Vector3 p = bodies[i].localPosition;
                bodies[i].localPosition = new Vector3(p.x, height, p.z);

                bool shielded = Session.Shield(i) > 0 && !dead;
                rings[i].gameObject.SetActive(shielded);
                if (shielded) Paint(rings[i], new Color(0.3f, 0.85f, 1f));
            }
            if (marker != null && Target >= 0 && Target < bodies.Count)
            {
                Vector3 p = bodies[Target].localPosition;
                marker.localPosition = new Vector3(p.x, 0.02f, p.z);
            }
        }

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
