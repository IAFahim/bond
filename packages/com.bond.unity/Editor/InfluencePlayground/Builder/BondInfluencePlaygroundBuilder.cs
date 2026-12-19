using System;
using System.IO;
using Bond.Unity.Editor;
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
        public const int TicksPerSecond = 60;

        [MenuItem("Bond/Build Influence Playground")]
        public static void BuildAndOpen()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;
            if (File.Exists(ScenePath))
            {
                BondPlaygroundBuilder.InstallDesignerGuide(Folder);
                EditorSceneManager.OpenScene(ScenePath);
            }
            else
                Build();
        }

        [MenuItem("Bond/Edit Crowd Settings")]
        static void EditCrowdSettings()
        {
            var crowd = AssetDatabase.LoadAssetAtPath<BondCrowdSettings>(CrowdPath);
            if (crowd != null) Selection.activeObject = crowd;
            else EditorUtility.DisplayDialog("Crowd Settings", "Use Bond > Rebuild Influence Playground… to create the missing Crowd settings.", "OK");
        }

        [MenuItem("Bond/Rebuild Influence Playground…")]
        static void Rebuild()
        {
            string[] paths = BondPlaygroundBuilder.ChooseRebuildPaths(ScenePath, ObjectsScenePath);
            if (paths != null) BuildScenes(paths[0], paths[1], true);
        }

        public static string Build()
        {
            return File.Exists(ScenePath) ? ScenePath : BuildScenes(ScenePath, ObjectsScenePath, !File.Exists(ObjectsScenePath));
        }

        static string BuildScenes(string scenePath, string objectsPath, bool buildObjects)
        {
            var profile = AssetDatabase.LoadAssetAtPath<GiProfile>(ProfilePath);
            var crowd = AssetDatabase.LoadAssetAtPath<BondCrowdSettings>(CrowdPath);
            var follower = AssetDatabase.LoadAssetAtPath<GameObject>(FollowerPrefabPath);
            var leader = AssetDatabase.LoadAssetAtPath<GameObject>(LeaderPrefabPath);
            string problem = profile == null ? null : ValidateProfile(profile,
                (crowd == null || crowd.FollowerPrefab == null) && follower == null, leader == null);
            if (problem == null && Shader.Find(LitShader) == null)
                problem = "The Influence playground needs URP. Install com.unity.render-pipelines.universal and assign a pipeline asset.";
            if (problem != null)
            {
                if (Application.isBatchMode) Debug.LogError(problem);
                else EditorUtility.DisplayDialog("Influence Playground", problem, "OK");
                return null;
            }

            MakeFolders();
            profile ??= CreateProfile();
            var steer = SteeringLayer(profile);
            crowd = LoadOrCreateCrowd(crowd, follower, profile, steer);
            leader ??= CreateLeader(profile, steer.First);
            if (buildObjects) BuildObjectsScene(profile, crowd, leader, objectsPath);
            BuildMainScene(profile, scenePath, objectsPath);
            BondPlaygroundBuilder.InstallDesignerGuide(Folder);
            AssetDatabase.SaveAssets();
            Debug.Log("Bond Influence playground: built " + scenePath + ". Open Gi > Field Window to see the field, and Window > Sequencing > Timeline with the Leader selected to edit its clips.");
            return scenePath;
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

        static string ValidateProfile(GiProfile profile, bool needsFollower, bool needsLeader)
        {
            if (profile.Grids == null || profile.Grids.Count == 0)
                return "Influence Profile needs a grid. Select the profile and add one under Grids.";
            var issues = profile.Check();
            if (issues.Count > 0)
                return "Select Influence Profile and fix " + issues[0] + ".";
            if (!needsFollower && !needsLeader) return null;

            var steer = SteeringLayer(profile);
            if (steer == null)
                return "To recreate a prefab, select Influence Profile and assign a layer to the binding for Gi Sensor Gradient.";
            if (needsLeader && (steer.First == null || steer.First.Kind != GiLayerKind.Persistent))
                return "To recreate the Leader prefab, assign its persistent pull layer as the steering layer’s first input.";
            if (needsFollower && (steer.Second == null || steer.Second.Kind != GiLayerKind.Transient))
                return "To recreate the Follower prefab, assign its transient crowding layer as the steering layer’s second input.";
            if (needsLeader && profile.StampIndex(AssetDatabase.LoadAssetAtPath<GiStampAsset>(LeaderPullPath)) < 0)
                return "To recreate the Leader prefab, add the Leader Pull asset to Stamps on Influence Profile.";
            if (needsFollower && profile.StampIndex(AssetDatabase.LoadAssetAtPath<GiStampAsset>(FootprintPath)) < 0)
                return "To recreate the Follower prefab, add the Footprint asset to Stamps on Influence Profile.";
            return null;
        }

        static GiProfile CreateProfile()
        {
            BondPlaygroundBuilder.RequireMissingAsset(ProfilePath);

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

            profile.Stamps.Add(LoadOrCreateStamp(LeaderPullPath, GiStampShape.Cone, 40, 100));
            profile.Stamps.Add(LoadOrCreateStamp(FootprintPath, GiStampShape.Box, 1, 40));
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

        static GiStampAsset LoadOrCreateStamp(string path, GiStampShape shape, ushort radiusOrHalfSide, sbyte value)
        {
            var existing = AssetDatabase.LoadAssetAtPath<GiStampAsset>(path);
            if (existing != null) return existing;
            BondPlaygroundBuilder.RequireMissingAsset(path);
            var stamp = ScriptableObject.CreateInstance<GiStampAsset>();
            stamp.Shape = shape;
            stamp.Radius = radiusOrHalfSide;
            stamp.Width = (ushort)(2 * radiusOrHalfSide + 1);
            stamp.Height = (ushort)(2 * radiusOrHalfSide + 1);
            stamp.Value = value;
            AssetDatabase.CreateAsset(stamp, path);
            return stamp;
        }

        static GiLayerAsset SteeringLayer(GiProfile profile)
        {
            foreach (var binding in profile.Bindings)
                if (binding.Kind == GiBindingKind.Gradient &&
                    binding.Gradient.Field == nameof(GiSensorGradient.Gradient) &&
                    Type.GetType(binding.Gradient.Type ?? string.Empty) == typeof(GiSensorGradient))
                    return binding.Layer;
            return null;
        }

        static BondCrowdSettings LoadOrCreateCrowd(BondCrowdSettings crowd, GameObject prefab, GiProfile profile, GiLayerAsset steer)
        {
            if (crowd == null)
            {
                BondPlaygroundBuilder.RequireMissingAsset(CrowdPath);
                crowd = ScriptableObject.CreateInstance<BondCrowdSettings>();
                AssetDatabase.CreateAsset(crowd, CrowdPath);
            }

            if (crowd.FollowerPrefab != null && crowd.FollowerPrefab != prefab) return crowd;
            if (prefab == null)
            {
                BondPlaygroundBuilder.RequireMissingAsset(FollowerPrefabPath);
                var follower = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                follower.name = "Follower";
                Object.DestroyImmediate(follower.GetComponent<Collider>());
                follower.transform.localScale = new Vector3(0.8f, 0.8f, 0.8f);
                follower.transform.position = new Vector3(0f, 0.8f, 0f);
                follower.GetComponent<MeshRenderer>().sharedMaterial = LoadOrCreateMaterial(FollowerMaterialPath, new Color(0.25f, 0.6f, 1f));
                var sensor = follower.AddComponent<GiSensorAuthoring>();
                sensor.Profile = profile;
                sensor.Layer = steer;
                sensor.Gradient = true;
                sensor.Moves = true;
                var footprint = follower.AddComponent<GiSplatAuthoring>();
                footprint.Profile = profile;
                footprint.Layer = steer.Second;
                footprint.Stamp = AssetDatabase.LoadAssetAtPath<GiStampAsset>(FootprintPath);
                footprint.Gain = 1;
                footprint.Moves = true;
                follower.AddComponent<BondFollowerAuthoring>().Crowd = crowd;
                prefab = PrefabUtility.SaveAsPrefabAsset(follower, FollowerPrefabPath);
                Object.DestroyImmediate(follower);
            }

            if (prefab == null) throw new IOException("Could not save " + FollowerPrefabPath);
            if (crowd.FollowerPrefab == null)
            {
                Undo.RecordObject(crowd, "Assign Follower Prefab");
                crowd.FollowerPrefab = prefab;
                EditorUtility.SetDirty(crowd);
            }
            var authoring = prefab.GetComponent<BondFollowerAuthoring>();
            if (authoring != null && authoring.Crowd == null)
            {
                var serialized = new SerializedObject(authoring);
                serialized.FindProperty(nameof(BondFollowerAuthoring.Crowd)).objectReferenceValue = crowd;
                serialized.ApplyModifiedProperties();
                PrefabUtility.SavePrefabAsset(prefab);
            }

            return crowd;
        }

        static GameObject CreateLeader(GiProfile profile, GiLayerAsset pull)
        {
            BondPlaygroundBuilder.RequireMissingAsset(LeaderPrefabPath);

            var leader = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            leader.name = "Leader";
            Object.DestroyImmediate(leader.GetComponent<Collider>());
            leader.transform.localScale = new Vector3(1.5f, 1.5f, 1.5f);
            leader.GetComponent<MeshRenderer>().sharedMaterial = LoadOrCreateMaterial(LeaderMaterialPath, new Color(1f, 0.55f, 0.1f));
            var emitter = leader.AddComponent<GiEmitterAuthoring>();
            emitter.Profile = profile;
            emitter.Layer = pull;
            emitter.Stamp = AssetDatabase.LoadAssetAtPath<GiStampAsset>(LeaderPullPath);
            emitter.Gain = 0;
            emitter.Moves = true;
            var director = leader.AddComponent<PlayableDirector>();
            director.playableAsset = LoadOrCreateTimeline(profile.Grids[0]);
            director.playOnAwake = true;
            var prefab = PrefabUtility.SaveAsPrefabAsset(leader, LeaderPrefabPath);
            Object.DestroyImmediate(leader);
            if (prefab == null) throw new IOException("Could not save " + LeaderPrefabPath);
            return prefab;
        }

        static TimelineAsset LoadOrCreateTimeline(GiGridEntry grid)
        {
            var existing = AssetDatabase.LoadAssetAtPath<TimelineAsset>(TimelinePath);
            if (existing != null)
                return existing;
            BondPlaygroundBuilder.RequireMissingAsset(TimelinePath);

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

        public static TlTrack Track(TimelineAsset timeline, string name, TlClipData template)
        {
            var track = timeline.CreateTrack<TlTrack>(null, name);
            track.Template = template;
            return track;
        }

        public static T Clip<T>(TlTrack track, int startTick, int endTick, string name) where T : TlClipData
        {
            var clip = track.CreateClip<TlClip>();
            clip.displayName = name;
            clip.start = startTick / (double)TicksPerSecond;
            clip.duration = (endTick - startTick) / (double)TicksPerSecond;
            EditorUtility.SetDirty(clip.asset);
            return (T)((TlClip)clip.asset).Data;
        }

        public static AnimationCurve Curve(params float[] timeValuePairs)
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
            BondPlaygroundBuilder.RequireMissingAsset(path);
            var material = new Material(Shader.Find(LitShader)) { color = colour };
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        public static void BuildObjectsScene(GiProfile profile, BondCrowdSettings crowd, GameObject leaderPrefab, string objectsPath, Action<GameObject> dressLeader = null)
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
            dressLeader?.Invoke(leader);
            if (!EditorSceneManager.SaveScene(objects, objectsPath))
                throw new IOException("Could not save " + objectsPath);
        }

        static void BuildMainScene(GiProfile profile, string scenePath, string objectsPath)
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
            subScene.SceneAsset = AssetDatabase.LoadAssetAtPath<SceneAsset>(objectsPath);
            subScene.AutoLoadScene = true;
            if (!EditorSceneManager.SaveScene(main, scenePath))
                throw new IOException("Could not save " + scenePath);
        }
    }
}
