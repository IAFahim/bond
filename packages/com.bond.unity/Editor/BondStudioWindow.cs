using System;
using UnityEditor;
using UnityEngine;

namespace Bond.Unity.Editor
{
    public sealed unsafe class BondStudioWindow : EditorWindow
    {
        private string _ruleInput = "WHEN input Hit IF Health < 50% of MaxHealth THEN Shield 80 for 60 frames";
        private string _canonicalOutput = string.Empty;
        private string _loopReport = string.Empty;
        private string _scenarioOutput = string.Empty;
        private BondPlaygroundConfig _config;
        private BondPresetLibrary _presets;
        private Vector2 _scroll;

        [MenuItem("Bond/Bond Studio")]
        public static void ShowWindow()
        {
            var win = GetWindow<BondStudioWindow>("Bond Studio");
            win.minSize = new Vector2(540f, 420f);
            win.Show();
        }

        private void OnGUI()
        {
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            EditorGUILayout.LabelField("Bond Lockstep & Rule Studio", EditorStyles.boldLabel);
            EditorGUILayout.Space(4f);

            _config = (BondPlaygroundConfig)EditorGUILayout.ObjectField("Playground Config", _config, typeof(BondPlaygroundConfig), false);
            _presets = (BondPresetLibrary)EditorGUILayout.ObjectField("Preset Library", _presets, typeof(BondPresetLibrary), false);

            EditorGUILayout.Space(6f);
            EditorGUILayout.LabelField("Rule Sentence / Canonical Expression");
            _ruleInput = EditorGUILayout.TextArea(_ruleInput, GUILayout.MinHeight(46f));

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Analyze & Check Loops"))
                {
                    AnalyzeCurrentRule();
                }
                if (GUILayout.Button("Build Playground Scene & Assets"))
                {
                    EditorApplication.delayCall += BondPlaygroundBuilder.BuildBatch;
                }
            }

            if (!string.IsNullOrEmpty(_canonicalOutput))
            {
                EditorGUILayout.HelpBox($"Canonical Form:\n{_canonicalOutput}", MessageType.Info);
            }
            if (!string.IsNullOrEmpty(_loopReport))
            {
                MessageType mt = _loopReport.Contains("LOOP") || _loopReport.Contains("error") ? MessageType.Warning : MessageType.Info;
                EditorGUILayout.HelpBox(_loopReport, mt);
            }
            if (!string.IsNullOrEmpty(_scenarioOutput))
            {
                EditorGUILayout.HelpBox(_scenarioOutput, MessageType.None);
            }

            EditorGUILayout.EndScrollView();
        }

        private void AnalyzeCurrentRule()
        {
            BondPlaygroundConfig tempConfig = null;
            BondArenaRuntime* rt = null;
            try
            {
                var cfg = _config != null ? _config : (tempConfig = BondPlaygroundConfig.CreateRuntimeDefault());
                rt = BondArenaRuntime.Create(cfg.ToUnmanagedParams());
                var result = BondAuthorHelper.AnalyzeRule(rt, _ruleInput);
                _canonicalOutput = result.Ok && result.Words.Length > 0 ? result.CanonicalText + "\n" + result.Words : result.CanonicalText;
                _loopReport = result.LoopSummary;
                _scenarioOutput = result.Ok
                    ? $"CanFire={result.CanFire} | MC/DC Boundary Scenarios={result.ScenarioCount} | LongestChain={result.LongestChain}"
                    : $"ParseError={result.ParseError} @ byte {result.ErrorPosition}";
            }
            finally
            {
                if (rt != null) BondArenaRuntime.Destroy(rt);
                if (tempConfig != null) DestroyImmediate(tempConfig);
            }
        }
    }
}
