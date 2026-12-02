using System;
using Gi.Entities;
using Gi.Entities.Authoring;
using Gi.Entities.Editor;
using Tl;
using Tl.Generated;
using Tl.Mathematics;
using Tl.Unity;
using Tl.Unity.Editor;
using Unity.Scenes;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;
using Object = UnityEngine.Object;

namespace Bond.Influence.Playground.Editor
{
    public static class BondInfluencePlaygroundBuilder
    {
        public const string Folder = "Assets/BondInfluencePlayground";
        public const string WorldFolder = Folder + "/World";
        public const string LeaderFolder = Folder + "/Leader";
        public const string CrowdFolder = Folder + "/Crowd";
        public const string ScenePath = Folder + "/Influence Playground.unity";
        public const string ObjectsScenePath = Folder + "/Influence Playground Objects.unity";
        public const string ProfilePath = WorldFolder + "/Influence Profile.asset";
        public const string GroundMaterialPath = WorldFolder + "/Ground.mat";
        public const string LeaderPullPath = WorldFolder + "/Leader Pull.asset";
        public const string FootprintPath = WorldFolder + "/Footprint.asset";
        public const string TimelinePath = LeaderFolder + "/Leader Timeline.playable";
        public const string LeaderPrefabPath = LeaderFolder + "/Leader.prefab";
        public const string LeaderMaterialPath = LeaderFolder + "/Leader.mat";
        public const string CrowdPath = CrowdFolder + "/Crowd.asset";
        public const string FollowerPrefabPath = CrowdFolder + "/Follower.prefab";
        public const string FollowerMaterialPath = CrowdFolder + "/Follower.mat";
        const string LitShader = "Universal Render Pipeline/Lit";
        const int TicksPerSecond = 60;

        [MenuItem("Bond/Build Influence Playground")]
        public static void BuildAndOpen()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;
            EditorSceneManager.OpenScene(Build());
        }

        public static string Build()
        {
            if (Shader.Find(LitShader) == null)
                throw new InvalidOperationException("The Influence playground needs URP: install com.unity.render-pipelines.universal and assign a pipeline asset. Entities Graphics draws nothing under the Built-in pipeline.");
            MakeFolders();
            var profile = LoadOrCreateProfile();
            var crowd = LoadOrCreateCrowd(profile);
            var leader = LoadOrCreateLeader(profile);
            BuildObjectsScene(profile, crowd, leader);
            var scene = BuildMainScene(profile);
            AssetDatabase.SaveAssets();
            Debug.Log("Bond Influence playground: built " + scene + ". Open Gi > Field Window to see the field, and Window > Sequencing > Timeline with the Leader selected to edit its clips.");
            return scene;
        }

        static void MakeFolders()
        {
            foreach (var path in new[] { Folder, WorldFolder, LeaderFolder, CrowdFolder })
            {
                if (AssetDatabase.IsValidFolder(path)) continue;
                var slash = path.LastIndexOf('/');
                AssetDatabase.CreateFolder(path.Substring(0, slash), path.Substring(slash + 1));
            }
        }

        static GiProfile LoadOrCreateProfile()
        {
            var existing = AssetDatabase.LoadAssetAtPath<GiProfile>(ProfilePath);
            if (existing != null)
                return existing;

            var profile = ScriptableObject.CreateInstance<GiProfile>();
            profile.Axes = GiPlaneAxes.Xz;
            profile.Grids.Add(new GiGridEntry { Power = 7, Origin = new Vector2(-64f, -64f), Size = 128f });
            AssetDatabase.CreateAsset(profile, ProfilePath);

            var stack = new SerializedObject(profile);
            var pull = GiLayerStack.Add(stack, GiLayerKind.Persistent);
            pull.name = "Pull";
            var crowding = GiLayerStack.Add(stack, GiLayerKind.Transient);
            crowding.name = "Crowding";
            var steer = GiLayerStack.Add(stack, GiLayerKind.Sum);
            steer.name = "Steer";
            steer.First = pull;
            steer.FirstWeight = 1;
            steer.Second = crowding;
            steer.SecondWeight = -1;

            profile.Stamps.Add(CreateStamp(LeaderPullPath, GiStampShape.Cone, 40, 100));
            profile.Stamps.Add(CreateStamp(FootprintPath, GiStampShape.Box, 1, 40));
            profile.Bindings.Add(new GiBindingEntry
            {
                Kind = GiBindingKind.Gradient,
                Layer = steer,
                Gradient = GiFieldRef.Of(typeof(GiSensorGradient), nameof(GiSensorGradient.Gradient)),
            });

            foreach (var layer in profile.Layers)
                EditorUtility.SetDirty(layer);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(ProfilePath, ImportAssetOptions.ForceUpdate);
            return profile;
        }

        static GiStampAsset CreateStamp(string path, GiStampShape shape, ushort radiusOrHalfSide, sbyte value)
        {
            var stamp = ScriptableObject.CreateInstance<GiStampAsset>();
            stamp.Shape = shape;
            stamp.Radius = radiusOrHalfSide;
            stamp.Width = (ushort)(2 * radiusOrHalfSide + 1);
            stamp.Height = (ushort)(2 * radiusOrHalfSide + 1);
            stamp.Value = value;
            AssetDatabase.CreateAsset(stamp, path);
            return stamp;
        }

        static GiLayerAsset Layer(GiProfile profile, string name)
        {
            foreach (var layer in profile.Layers)
                if (layer != null && layer.name == name)
                    return layer;
            throw new InvalidOperationException("The profile " + ProfilePath + " has no layer named '" + name + "'. Rename the layer back, or delete the profile to get the default one.");
        }

        static GiStampAsset Stamp(string path)
        {
            return AssetDatabase.LoadAssetAtPath<GiStampAsset>(path)
                   ?? throw new InvalidOperationException("The stamp " + path + " is missing. Delete the profile too to get the default world back.");
        }

        static BondCrowdSettings LoadOrCreateCrowd(GiProfile profile)
        {
            var crowd = AssetDatabase.LoadAssetAtPath<BondCrowdSettings>(CrowdPath);
            if (crowd == null)
            {
                crowd = ScriptableObject.CreateInstance<BondCrowdSettings>();
                AssetDatabase.CreateAsset(crowd, CrowdPath);
            }

            if (AssetDatabase.LoadAssetAtPath<GameObject>(FollowerPrefabPath) == null)
            {
                var follower = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                follower.name = "Follower";
                Object.DestroyImmediate(follower.GetComponent<Collider>());
                follower.transform.localScale = new Vector3(0.8f, 0.8f, 0.8f);
                follower.transform.position = new Vector3(0f, 0.8f, 0f);
                follower.GetComponent<MeshRenderer>().sharedMaterial = LoadOrCreateMaterial(FollowerMaterialPath, new Color(0.25f, 0.6f, 1f));
                var sensor = follower.AddComponent<GiSensorAuthoring>();
                sensor.Profile = profile;
                sensor.Layer = Layer(profile, "Steer");
                sensor.Gradient = true;
                sensor.Moves = true;
                var footprint = follower.AddComponent<GiSplatAuthoring>();
                footprint.Profile = profile;
                footprint.Layer = Layer(profile, "Crowding");
                footprint.Stamp = Stamp(FootprintPath);
                footprint.Gain = 1;
                footprint.Moves = true;
                follower.AddComponent<BondFollowerAuthoring>().Crowd = crowd;
                PrefabUtility.SaveAsPrefabAsset(follower, FollowerPrefabPath);
                Object.DestroyImmediate(follower);
                crowd.FollowerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(FollowerPrefabPath);
                EditorUtility.SetDirty(crowd);
            }

            return crowd;
        }

        static GameObject LoadOrCreateLeader(GiProfile profile)
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(LeaderPrefabPath);
            if (existing != null)
                return existing;

            var leader = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            leader.name = "Leader";
            Object.DestroyImmediate(leader.GetComponent<Collider>());
            leader.transform.localScale = new Vector3(1.5f, 1.5f, 1.5f);
            leader.GetComponent<MeshRenderer>().sharedMaterial = LoadOrCreateMaterial(LeaderMaterialPath, new Color(1f, 0.55f, 0.1f));
            var emitter = leader.AddComponent<GiEmitterAuthoring>();
            emitter.Profile = profile;
            emitter.Layer = Layer(profile, "Pull");
            emitter.Stamp = Stamp(LeaderPullPath);
            emitter.Gain = 0;
            emitter.Moves = true;
            var director = leader.AddComponent<PlayableDirector>();
            director.playableAsset = LoadOrCreateTimeline(profile.Grids[0]);
            director.playOnAwake = true;
            var prefab = PrefabUtility.SaveAsPrefabAsset(leader, LeaderPrefabPath);
            Object.DestroyImmediate(leader);
            return prefab;
        }

        static TimelineAsset LoadOrCreateTimeline(GiGridEntry grid)
        {
            var existing = AssetDatabase.LoadAssetAtPath<TimelineAsset>(TimelinePath);
            if (existing != null)
                return existing;

            var secondsPerSide = 12;
            var ticksPerSide = secondsPerSide * TicksPerSecond;
            var ticksPerLap = 4 * ticksPerSide;
            var timeline = TlTimelines.CreateAsset();
            AssetDatabase.CreateAsset(timeline, TimelinePath);
            timeline.durationMode = TimelineAsset.DurationMode.FixedLength;
            timeline.fixedDuration = ticksPerLap / (double)TicksPerSecond;
            TlInspectorModel.SetSettings(timeline, TlEnd.Loop, null, 0);

            var centre = grid.Origin + new Vector2(grid.Size, grid.Size) * 0.5f;
            var half = grid.Size * 0.2f;
            var height = 1.5f;
            var corners = new[]
            {
                new float3(centre.x - half, height, centre.y - half),
                new float3(centre.x + half, height, centre.y - half),
                new float3(centre.x + half, height, centre.y + half),
                new float3(centre.x - half, height, centre.y + half),
            };
            var walk = Track(timeline, "Walk the square", new Tl_Pack_Motion_MoveClip_TlData());
            for (var side = 0; side < corners.Length; side++)
            {
                var step = Clip<Tl_Pack_Motion_MoveClip_TlData>(walk, side * ticksPerSide, (side + 1) * ticksPerSide, "Side " + (side + 1));
                step.From = corners[side];
                step.To = corners[(side + 1) % corners.Length];
                step.Ease = Curve(0f, 0f, 1f, 1f);
            }

            var pull = Clip<Tl_Pack_Influence_AuraClip_TlData>(Track(timeline, "Pull the crowd", new Tl_Pack_Influence_AuraClip_TlData()), 0, 3 * ticksPerSide, "Pull");
            pull.Gain = BondInfluenceRules.GiGainLimit;
            pull.Envelope = Curve(0f, 0f, 0.1f, 1f, 0.9f, 1f, 1f, 0f);

            var marks = Track(timeline, "Leave marks", new Tl_Pack_Influence_MarkClip_TlData());
            for (var side = 0; side < corners.Length; side++)
            {
                var middleOfSide = side * ticksPerSide + ticksPerSide / 2;
                var mark = Clip<Tl_Pack_Influence_MarkClip_TlData>(marks, middleOfSide, middleOfSide + TicksPerSecond / 6, "Mark");
                mark.Gain = BondInfluenceRules.GiGainLimit;
                mark.Ticks = 10 * TicksPerSecond;
            }

            foreach (var track in timeline.GetOutputTracks())
            {
                EditorUtility.SetDirty(track);
                foreach (var clip in track.GetClips())
                    EditorUtility.SetDirty(clip.asset);
            }

            EditorUtility.SetDirty(timeline);
            AssetDatabase.SaveAssets();
            return timeline;
        }

        static TlTrack Track(TimelineAsset timeline, string name, TlClipData template)
        {
            var track = timeline.CreateTrack<TlTrack>(null, name);
            track.Template = template;
            return track;
        }

        static T Clip<T>(TlTrack track, int startTick, int endTick, string name) where T : TlClipData
        {
            var clip = track.CreateClip<TlClip>();
            clip.displayName = name;
            clip.start = startTick / (double)TicksPerSecond;
            clip.duration = (endTick - startTick) / (double)TicksPerSecond;
            EditorUtility.SetDirty(clip.asset);
            return (T)((TlClip)clip.asset).Data;
        }

        static AnimationCurve Curve(params float[] timeValuePairs)
        {
            var keys = new Keyframe[timeValuePairs.Length / 2];
            for (var i = 0; i < keys.Length; i++)
                keys[i] = new Keyframe(timeValuePairs[2 * i], timeValuePairs[2 * i + 1]);
            var curve = new AnimationCurve(keys);
            for (var i = 0; i < keys.Length; i++)
            {
                AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.Linear);
                AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.Linear);
            }

            return curve;
        }

        static Material LoadOrCreateMaterial(string path, Color colour)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null)
                return existing;
            var material = new Material(Shader.Find(LitShader)) { color = colour };
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        static void BuildObjectsScene(GiProfile profile, BondCrowdSettings crowd, GameObject leaderPrefab)
        {
            var grid = profile.Grids[0];
            var centre = grid.Origin + new Vector2(grid.Size, grid.Size) * 0.5f;
            var objects = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            new GameObject("Gi Profile").AddComponent<GiProfileAuthoring>().Profile = profile;
            var spawner = new GameObject("Crowd").AddComponent<BondCrowdSpawnerAuthoring>();
            spawner.transform.position = new Vector3(centre.x, 0f, centre.y);
            spawner.Crowd = crowd;
            var leader = (GameObject)PrefabUtility.InstantiatePrefab(leaderPrefab, objects);
            leader.transform.position = new Vector3(centre.x, leader.transform.position.y, centre.y);
            EditorSceneManager.SaveScene(objects, ObjectsScenePath);
        }

        static string BuildMainScene(GiProfile profile)
        {
            var grid = profile.Grids[0];
            var centre = grid.Origin + new Vector2(grid.Size, grid.Size) * 0.5f;
            var main = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var camera = Camera.main;
            camera.orthographic = true;
            camera.orthographicSize = grid.Size * 0.5f;
            camera.transform.position = new Vector3(centre.x, grid.Size, centre.y);
            camera.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            camera.farClipPlane = grid.Size * 2f;
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            Object.DestroyImmediate(ground.GetComponent<Collider>());
            ground.transform.position = new Vector3(centre.x, 0f, centre.y);
            ground.transform.localScale = new Vector3(grid.Size / 10f, 1f, grid.Size / 10f);
            ground.GetComponent<MeshRenderer>().sharedMaterial = LoadOrCreateMaterial(GroundMaterialPath, new Color(0.16f, 0.17f, 0.19f));
            new GameObject("Tl Panel").AddComponent<TlPanel>();
            var host = new GameObject("Influence Playground Objects");
            var subScene = host.AddComponent<SubScene>();
            subScene.SceneAsset = AssetDatabase.LoadAssetAtPath<SceneAsset>(ObjectsScenePath);
            subScene.AutoLoadScene = true;
            EditorSceneManager.SaveScene(main, ScenePath);
            return ScenePath;
        }
    }
}
