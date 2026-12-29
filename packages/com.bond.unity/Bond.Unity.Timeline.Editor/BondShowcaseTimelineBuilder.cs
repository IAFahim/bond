using System.IO;
using System.Linq;
using Bond.Unity.Editor;
using Tl.Generated;
using Tl.Unity;
using UnityEditor;
using UnityEngine;
using UnityEngine.Timeline;

namespace Bond.Unity.Timeline.Editor
{
    public static class BondShowcaseTimelineBuilder
    {
        public static TimelineAsset CreateOrUpdate(string timelinePath)
        {
            var timeline = AssetDatabase.LoadAssetAtPath<TimelineAsset>(timelinePath);
            if (timeline != null) return timeline;
            if (File.Exists(timelinePath))
                throw new IOException("The showcase Timeline could not be loaded at " + timelinePath + ".");

            timeline = ScriptableObject.CreateInstance<TimelineAsset>();
            AssetDatabase.CreateAsset(timeline, timelinePath);

            timeline.editorSettings.frameRate = 60.0;
            var track = timeline.CreateTrack<TlTrack>(null, "Bond Showcase Commands");
            track.Template = new Bond_Unity_Timeline_BondCommandClip_TlData();

            AddCommandClip(track, 0.2, 0.8, "Shield Boost", BondArenaIds.VerbShield, Who.Me, 80, 120);
            CreatePresetClip(track, 1.2, 1.0, "Arm Reactive Thorns", 1).Choice =
                new BondCueChoice { PresetKey = BondPresetLibrary.PresetKey("reactive_thorns") };
            AddCommandClip(track, 2.5, 0.8, "Fireball Barrage", BondArenaIds.VerbDamagePulse, Who.Set, 45, 0);
            AddCommandClip(track, 4.0, 1.5, "Slow-Mo Surge", BondArenaIds.VerbSlowMo, Who.Me, 250, 120);

            EditorUtility.SetDirty(track);
            EditorUtility.SetDirty(timeline);
            return timeline;
        }

        [MenuItem("Bond/Create Default Showcase Timeline Copy")]
        static void CreateDefaultCopy()
        {
            BondPlaygroundBuilder.EnsureFolder("Assets", "BondPlayground");
            string path = AssetDatabase.GenerateUniqueAssetPath(
                BondPlaygroundBuilder.OutputFolder + "/BondShowcaseTimeline Default.playable");
            Selection.activeObject = CreateOrUpdate(path);
            AssetDatabase.SaveAssets();
        }

        public static void AddCommandClip(TlTrack track, double start, double duration, string displayName,
            ushort verb, Who who, int amount, int frames)
        {
            TimelineClip clip = track.CreateClip<TlClip>();
            clip.displayName = displayName;
            clip.start = start;
            clip.duration = duration;
            var data = (Bond_Unity_Timeline_BondCommandClip_TlData)((TlClip)clip.asset).Data;
            data.Action = BondCueAction.Command;
            data.Preset = 0;
            data.Verb = verb;
            data.Who = who;
            data.Amount = amount;
            data.Frames = frames;
            EditorUtility.SetDirty((Object)clip.asset);
        }

        public static void AddPresetClip(TlTrack track, double start, double duration, string displayName, ushort presetIndex)
        {
            CreatePresetClip(track, start, duration, displayName, presetIndex);
        }

        static Bond_Unity_Timeline_BondCommandClip_TlData CreatePresetClip(
            TlTrack track, double start, double duration, string displayName, ushort presetIndex)
        {
            TimelineClip clip = track.CreateClip<TlClip>();
            clip.displayName = displayName;
            clip.start = start;
            clip.duration = duration;
            var data = (Bond_Unity_Timeline_BondCommandClip_TlData)((TlClip)clip.asset).Data;
            data.Action = BondCueAction.Preset;
            data.Preset = presetIndex;
            data.Verb = 0;
            data.Who = Who.Me;
            data.Amount = 0;
            data.Frames = 0;
            EditorUtility.SetDirty((Object)clip.asset);
            return data;
        }
    }

    [CustomPropertyDrawer(typeof(BondCueChoice))]
    public sealed class BondCueChoiceDrawer : PropertyDrawer
    {
        string[] verbNames;
        int[] verbValues;
        string[] packVerbs;
        int[] packVerbValues;

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
        {
            var data = property.serializedObject.FindProperty(nameof(TlClip.Data));
            return data?.managedReferenceValue is Bond_Unity_Timeline_BondCommandClip_TlData cue &&
                cue.Action == BondCueAction.Preset
                ? 3 * EditorGUIUtility.singleLineHeight + EditorGUIUtility.standardVerticalSpacing
                : EditorGUIUtility.singleLineHeight;
        }

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            var data = property.serializedObject.FindProperty(nameof(TlClip.Data));
            if (data?.managedReferenceValue is not Bond_Unity_Timeline_BondCommandClip_TlData) return;
            var action = data.FindPropertyRelative(nameof(BondCommandClip.Action));
            if (action.intValue == (int)BondCueAction.Command)
            {
                DrawVerb(position, data.FindPropertyRelative(nameof(BondCommandClip.Verb)));
                return;
            }
            if (action.intValue == (int)BondCueAction.PackCommand)
            {
                DrawPackVerb(position, data.FindPropertyRelative(nameof(BondCommandClip.Verb)));
                return;
            }

            var key = property.FindPropertyRelative(nameof(BondCueChoice.PresetKey));
            var legacy = data.FindPropertyRelative(nameof(BondCommandClip.Preset));
            var library = LibraryFor(property.serializedObject.targetObject);
            var entries = library?.Presets;
            var popup = new Rect(position.x, position.y, position.width, EditorGUIUtility.singleLineHeight);
            var help = new Rect(position.x, popup.yMax + EditorGUIUtility.standardVerticalSpacing, position.width,
                2 * EditorGUIUtility.singleLineHeight);
            if (entries == null)
            {
                EditorGUI.HelpBox(position, "Open the Timeline from a Bond Playground Rig with a Preset Library assigned.", MessageType.Info);
                return;
            }

            var keys = entries.Select(entry => BondPresetLibrary.PresetKey(entry.Id)).ToArray();
            var labels = new System.Collections.Generic.List<string> { "Choose a preset" };
            var choices = new System.Collections.Generic.List<int> { -1 };
            int selected = 0;
            int legacyChoice = 0;
            for (int i = 0; i < entries.Count; i++)
            {
                if (keys[i] == 0 || System.Array.IndexOf(keys, keys[i]) != System.Array.LastIndexOf(keys, keys[i]))
                    continue;
                if (keys[i] == key.longValue) selected = labels.Count;
                if (i == legacy.intValue) legacyChoice = labels.Count;
                labels.Add(string.IsNullOrWhiteSpace(entries[i].Label) ? entries[i].Id : entries[i].Label + " (" + entries[i].Id + ")");
                choices.Add(i);
            }

            bool canBindLegacy = key.longValue == 0 && legacyChoice != 0;
            int choice = EditorGUI.Popup(popup, "Preset by Name", selected, labels.ToArray());
            if (choice > 0 && choice != selected)
            {
                key.longValue = keys[choices[choice]];
                legacy.intValue = choices[choice];
                return;
            }
            if (canBindLegacy)
            {
                EditorGUI.HelpBox(help, "Saved index points to " + labels[legacyChoice] +
                    ". Choose it by name before reordering the library.", MessageType.Info);
                return;
            }
            if (selected == 0)
                EditorGUI.HelpBox(help, "This clip’s preset is missing. Choose a preset.", MessageType.Warning);
            else if (!string.IsNullOrWhiteSpace(entries[choices[selected]].Subtitle))
                EditorGUI.HelpBox(help, entries[choices[selected]].Subtitle, MessageType.None);
        }

        void DrawVerb(Rect position, SerializedProperty verb)
        {
            if (verbNames == null)
            {
                var fields = typeof(BondArenaIds).GetFields()
                    .Where(field => field.IsLiteral && field.FieldType == typeof(ushort) && field.Name.StartsWith("Verb", System.StringComparison.Ordinal))
                    .OrderBy(field => (ushort)field.GetRawConstantValue()).ToArray();
                verbNames = fields.Select(field => ObjectNames.NicifyVariableName(field.Name.Substring(4))).ToArray();
                verbValues = fields.Select(field => (int)(ushort)field.GetRawConstantValue()).ToArray();
            }
            EditorGUI.BeginChangeCheck();
            int choice = EditorGUI.IntPopup(position, "Verb by Name", verb.intValue, verbNames, verbValues);
            if (EditorGUI.EndChangeCheck()) verb.intValue = choice;
        }

        void DrawPackVerb(Rect position, SerializedProperty verb)
        {
            if (packVerbs == null)
            {
                packVerbs = TypeCache.GetTypesDerivedFrom<IBondCueVerbs>()
                    .Where(type => !type.IsAbstract && type.GetConstructor(System.Type.EmptyTypes) != null)
                    .Select(type => (IBondCueVerbs)System.Activator.CreateInstance(type))
                    .OrderBy(verbs => verbs.PackName, System.StringComparer.Ordinal).FirstOrDefault()?.Verbs.ToArray() ?? new string[0];
                packVerbValues = Enumerable.Range(0, packVerbs.Length).ToArray();
            }
            if (packVerbs.Length == 0)
            {
                EditorGUI.HelpBox(position, "No sv pack is installed. Install sv to pick a pack verb.", MessageType.Info);
                return;
            }
            EditorGUI.BeginChangeCheck();
            int choice = EditorGUI.IntPopup(position, "Pack Verb by Name", verb.intValue, packVerbs, packVerbValues);
            if (EditorGUI.EndChangeCheck()) verb.intValue = choice;
        }

        static BondPresetLibrary LibraryFor(Object clip)
        {
            string clipPath = AssetDatabase.GetAssetPath(clip);
            if (string.IsNullOrEmpty(clipPath)) return null;
            var timeline = AssetDatabase.LoadAssetAtPath<TimelineAsset>(clipPath);
            if (timeline == null) return null;

            BondPresetLibrary library = null;
            foreach (var controller in Object.FindObjectsByType<BondLockstepController>(FindObjectsInactive.Include))
            {
                if (controller.Director == null || controller.Director.playableAsset != timeline || controller.Presets == null)
                    continue;
                if (library != null && library != controller.Presets) return null;
                library = controller.Presets;
            }
            if (library != null) return library;
            return clipPath == BondPlaygroundBuilder.TimelinePath
                ? AssetDatabase.LoadAssetAtPath<BondPresetLibrary>(BondPlaygroundBuilder.PresetsPath)
                : null;
        }
    }
}
