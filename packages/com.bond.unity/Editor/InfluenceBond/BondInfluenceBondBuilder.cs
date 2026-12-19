using System.IO;
using Bond.Influence.Playground;
using Bond.Unity.Editor;
using Bond.Unity.SvLego;
using Bond.Unity.SvLego.Editor;
using Gi.Entities.Authoring;
using Tl.Generated;
using Tl.Unity;
using Tl.Unity.Editor;
using Unity.Scenes;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Timeline;

namespace Bond.Influence.Playground.Editor
{
    public static class BondInfluenceBondBuilder
    {
        public const string Folder = BondInfluencePlaygroundBuilder.Folder + "/Bond";
        public const string ScenePath = BondInfluencePlaygroundBuilder.Folder + "/Influence Playground with Bond.unity";
        public const string ObjectsScenePath = Folder + "/Influence Bond Objects.unity";
        public const string SettingsPath = Folder + "/Influence Bond World.asset";
        public const string ScatterPath = Folder + "/Scatter.playable";
        public const string PullHardPath = Folder + "/Pull Hard.playable";
        public const string StarterRule = "When HitButton is pressed, then play_tl Scatter.";
        public const int LeaderUnit = 0;
        public const string LeaderName = "leader";
        const float CornerFromCentre = 48f;

        [MenuItem("Bond/Build Influence Playground with Bond")]
        public static void BuildAndOpen()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (File.Exists(ScenePath)) EditorSceneManager.OpenScene(ScenePath);
            else Build();
        }

        public static string Build()
        {
            if (BondInfluencePlaygroundBuilder.Build() == null) return null;
            BondSvPlaygroundBuilder.EnsureSharedAssets();
            BondPlaygroundBuilder.EnsureFolder(BondInfluencePlaygroundBuilder.Folder, "Bond");
            var settings = LoadOrCreateSettings();
            var scatter = LoadOrCreateAura(ScatterPath, -2 * BondInfluenceRules.GiGainLimit, 3.0);
            var pullHard = LoadOrCreateAura(PullHardPath, BondInfluenceRules.GiGainLimit, 6.0);
            AssetDatabase.SaveAssets();

            var profile = AssetDatabase.LoadAssetAtPath<GiProfile>(BondInfluencePlaygroundBuilder.ProfilePath);
            var crowd = AssetDatabase.LoadAssetAtPath<BondCrowdSettings>(BondInfluencePlaygroundBuilder.CrowdPath);
            var leaderPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BondInfluencePlaygroundBuilder.LeaderPrefabPath);
            BondInfluencePlaygroundBuilder.BuildObjectsScene(profile, crowd, leaderPrefab, ObjectsScenePath, leader =>
            {
                var alsoPlays = leader.AddComponent<TlAlsoPlays>();
                alsoPlays.Timelines.Add(scatter);
                alsoPlays.Timelines.Add(pullHard);
                var unit = leader.AddComponent<BondUnitAuthoring>();
                unit.WorldSettings = settings;
                unit.Unit = LeaderUnit;
            });

            GiGridEntry grid = profile.Grids[0];
            var centre = grid.Origin + new Vector2(grid.Size, grid.Size) * 0.5f;
            BondSvPlaygroundBuilder.BuildScene(ScenePath, null, SettingsPath, () => LayOut(grid, centre));
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("Bond Influence playground with Bond: built " + ScenePath + ". Press Play, click " + LeaderName + ", then Press HitButton to make the Leader scatter the crowd.");
            return ScenePath;
        }

        static BondSvLegoWorldSettings LoadOrCreateSettings()
        {
            bool fresh = !File.Exists(SettingsPath);
            var settings = (BondSvLegoWorldSettings)BondSvPlaygroundBuilder.LoadOrCreate(typeof(BondSvLegoWorldSettings), SettingsPath);
            if (!fresh) return settings;
            settings.StarterRule = StarterRule;
            settings.StepsPerSecond = BondInfluencePlaygroundBuilder.TicksPerSecond;
            BondSvLegoCastMember leader = settings.Cast[LeaderUnit];
            leader.Name = LeaderName;
            settings.Cast[LeaderUnit] = leader;
            EditorUtility.SetDirty(settings);
            return settings;
        }

        static TimelineAsset LoadOrCreateAura(string path, int gain, double seconds)
        {
            var existing = AssetDatabase.LoadAssetAtPath<TimelineAsset>(path);
            if (existing != null) return existing;
            BondPlaygroundBuilder.RequireMissingAsset(path);
            TimelineAsset timeline = TlTimelines.CreateAsset();
            AssetDatabase.CreateAsset(timeline, path);
            FillAura(timeline, gain, seconds);
            foreach (TrackAsset track in timeline.GetOutputTracks())
            {
                EditorUtility.SetDirty(track);
                foreach (TimelineClip clip in track.GetClips()) EditorUtility.SetDirty(clip.asset);
            }
            EditorUtility.SetDirty(timeline);
            return timeline;
        }

        public static void FillAura(TimelineAsset timeline, int gain, double seconds)
        {
            int ticks = (int)(seconds * BondInfluencePlaygroundBuilder.TicksPerSecond);
            var track = BondInfluencePlaygroundBuilder.Track(timeline, "Pull the crowd", new Tl_Pack_Influence_AuraClip_TlData());
            var aura = BondInfluencePlaygroundBuilder.Clip<Tl_Pack_Influence_AuraClip_TlData>(track, 0, ticks, gain < 0 ? "Push" : "Pull");
            aura.Gain = gain;
            aura.Envelope = BondInfluencePlaygroundBuilder.Curve(0f, 1f, 1f, 1f);
        }

        static void LayOut(GiGridEntry grid, Vector2 centre)
        {
            var camera = GameObject.Find("Main Camera").GetComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = grid.Size * 0.5f;
            camera.transform.position = new Vector3(centre.x, grid.Size, centre.y);
            camera.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            camera.farClipPlane = grid.Size * 2f;

            var corner = new Vector3(centre.x - CornerFromCentre, 0f, centre.y + CornerFromCentre);
            GameObject.Find("BondSvPlayground/Units").transform.position = corner;
            GameObject.Find("Floor").transform.position = corner + Vector3.up * 0.01f;

            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            Object.DestroyImmediate(ground.GetComponent<Collider>());
            ground.transform.position = new Vector3(centre.x, 0f, centre.y);
            ground.transform.localScale = new Vector3(grid.Size / 10f, 1f, grid.Size / 10f);
            ground.GetComponent<MeshRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(BondInfluencePlaygroundBuilder.GroundMaterialPath);

            var subScene = new GameObject("Influence Bond Objects").AddComponent<SubScene>();
            subScene.SceneAsset = AssetDatabase.LoadAssetAtPath<SceneAsset>(ObjectsScenePath);
            subScene.AutoLoadScene = true;
        }
    }
}
