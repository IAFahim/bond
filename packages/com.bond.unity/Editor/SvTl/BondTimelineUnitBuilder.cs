using System;
using System.IO;
using Bond.Unity.Editor;
using Bond.Unity.SvLego;
using Bond.Unity.SvLego.Editor;
using Tl.Generated;
using Tl.Mathematics;
using Tl.Pack.Motion;
using Tl.Unity;
using Tl.Unity.Editor;
using Unity.Scenes;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;
using Object = UnityEngine.Object;

namespace Bond.Unity.Sv.Tl.Editor
{
    public static class BondTimelineUnitBuilder
    {
        public const string Folder = "Assets/BondTimelineUnit";
        public const string ScenePath = Folder + "/Bond Timeline Unit.unity";
        public const string ObjectsScenePath = Folder + "/Bond Timeline Unit Objects.unity";
        public const string SettingsPath = Folder + "/Bond Timeline Unit World.asset";
        public const string RetreatPath = Folder + "/Retreat.playable";
        public const string ReturnPath = Folder + "/Return.playable";
        public const string MaterialPath = Folder + "/Beast.mat";
        public const string StarterRule = "When HitButton is pressed, if Health is below 50% of MaxHealth, then play_tl Retreat.";
        public const int BeastUnit = 2;
        static readonly float3 Home = new float3(0f, 1f, 0f);
        static readonly float3 Away = new float3(0f, 1f, 6f);

        [MenuItem("Bond/Build Timeline Unit Playground")]
        public static void BuildAndOpen()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (File.Exists(ScenePath)) EditorSceneManager.OpenScene(ScenePath);
            else Build();
        }

        public static void Build()
        {
            BondSvPlaygroundBuilder.EnsureSharedAssets();
            BondPlaygroundBuilder.EnsureFolder("Assets", "BondTimelineUnit");
            bool fresh = !File.Exists(SettingsPath);
            var settings = (BondSvLegoWorldSettings)BondSvPlaygroundBuilder.LoadOrCreate(typeof(BondSvLegoWorldSettings), SettingsPath);
            if (fresh)
            {
                settings.StarterRule = StarterRule;
                EditorUtility.SetDirty(settings);
            }
            TimelineAsset retreat = LoadOrCreateMove(RetreatPath, Home, Away, 1.5, new Rgba(1f, 0.35f, 0.2f, 1f));
            TimelineAsset back = LoadOrCreateMove(ReturnPath, Away, Home, 1.0, new Rgba(0.3f, 0.8f, 1f, 1f));
            AssetDatabase.SaveAssets();
            BuildObjects(settings, retreat, back);
            BondSvPlaygroundBuilder.BuildScene(ScenePath, null, SettingsPath, () =>
            {
                var subScene = new GameObject("Bond Timeline Unit Objects").AddComponent<SubScene>();
                subScene.SceneAsset = AssetDatabase.LoadAssetAtPath<SceneAsset>(ObjectsScenePath);
                subScene.AutoLoadScene = true;
            });
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        static void BuildObjects(BondSvLegoWorldSettings settings, TimelineAsset retreat, TimelineAsset back)
        {
            var objects = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            GameObject beast = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            beast.name = "Beast";
            Object.DestroyImmediate(beast.GetComponent<Collider>());
            beast.transform.position = new Vector3(Home.x, Home.y, Home.z);
            beast.GetComponent<MeshRenderer>().sharedMaterial = LoadOrCreateMaterial();
            var director = beast.AddComponent<PlayableDirector>();
            director.playOnAwake = false;
            director.playableAsset = retreat;
            beast.AddComponent<TlAlsoPlays>().Timelines.Add(back);
            var unit = beast.AddComponent<BondUnitAuthoring>();
            unit.WorldSettings = settings;
            unit.Unit = BeastUnit;
            if (!EditorSceneManager.SaveScene(objects, ObjectsScenePath)) throw new IOException("Could not save " + ObjectsScenePath);
        }

        static Material LoadOrCreateMaterial()
        {
            var existing = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (existing != null) return existing;
            BondPlaygroundBuilder.RequireMissingAsset(MaterialPath);
            var material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = new Color(0.85f, 0.7f, 0.3f) };
            AssetDatabase.CreateAsset(material, MaterialPath);
            return material;
        }

        static TimelineAsset LoadOrCreateMove(string path, float3 from, float3 to, double seconds, Rgba tint)
        {
            var existing = AssetDatabase.LoadAssetAtPath<TimelineAsset>(path);
            if (existing != null) return existing;
            BondPlaygroundBuilder.RequireMissingAsset(path);
            TimelineAsset timeline = TlTimelines.CreateAsset();
            AssetDatabase.CreateAsset(timeline, path);
            FillMove(timeline, from, to, seconds);
            var paint = AddClip<Tl_Pack_Motion_TintClip_TlData>(timeline, "Tint", new Tl_Pack_Motion_TintClip_TlData(), seconds);
            paint.From = tint;
            paint.To = new Rgba(0.85f, 0.7f, 0.3f, 1f);
            paint.Ease = AnimationCurve.Linear(0f, 0f, 1f, 1f);
            foreach (TrackAsset track in timeline.GetOutputTracks())
            {
                EditorUtility.SetDirty(track);
                foreach (TimelineClip clip in track.GetClips()) EditorUtility.SetDirty(clip.asset);
            }
            EditorUtility.SetDirty(timeline);
            return timeline;
        }

        public static void FillMove(TimelineAsset timeline, float3 from, float3 to, double seconds)
        {
            var move = AddClip<Tl_Pack_Motion_MoveClip_TlData>(timeline, "Move", new Tl_Pack_Motion_MoveClip_TlData(), seconds);
            move.From = from;
            move.To = to;
            move.Ease = AnimationCurve.Linear(0f, 0f, 1f, 1f);
        }

        static T AddClip<T>(TimelineAsset timeline, string name, TlClipData template, double seconds) where T : TlClipData
        {
            var track = timeline.CreateTrack<TlTrack>(null, name);
            track.Template = template;
            TimelineClip clip = track.CreateClip<TlClip>();
            clip.displayName = name;
            clip.start = 0;
            clip.duration = seconds;
            return (T)((TlClip)clip.asset).Data;
        }
    }
}
