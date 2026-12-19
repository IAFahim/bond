using System;
using System.Collections.Generic;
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
        private Vector2 _scroll;
        private List<IBondStudioPack> _packs;
        private string[] _packNames;
        private int _pack;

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

            FindPacks();
            int chosen = EditorGUILayout.Popup(new GUIContent("Names from", "Which names the rule may use: the arena's, or a pack's generated names"), _pack, _packNames);
            if (chosen != _pack)
            {
                _pack = chosen;
                _canonicalOutput = _loopReport = _scenarioOutput = string.Empty;
            }
            IBondStudioPack pack = _pack > 0 ? _packs[_pack - 1] : null;
            if (pack == null)
                _config = (BondPlaygroundConfig)EditorGUILayout.ObjectField("Playground Config", _config, typeof(BondPlaygroundConfig), false);
            else if (pack.Rules.Count > 0)
            {
                int rule = EditorGUILayout.Popup("Load a pack rule", -1, PackRuleLabels(pack));
                if (rule >= 0)
                {
                    _ruleInput = pack.Rules[rule];
                    GUI.FocusControl(null);
                }
            }

            EditorGUILayout.Space(6f);
            EditorGUILayout.LabelField("Rule Sentence / Canonical Expression");
            _ruleInput = EditorGUILayout.TextArea(_ruleInput, GUILayout.MinHeight(46f));
            EditorGUILayout.HelpBox(pack == null
                ? "Checks this rule in the arena by itself. To check against armed rules, use Check in the Lego playground."
                : "Checks this rule against " + pack.Name + " by itself. To check against armed rules or a scene's timelines, use Check in that playground.", MessageType.Info);

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Check This Rule"))
                {
                    AnalyzeCurrentRule();
                }
                if (GUILayout.Button("Open or Build Playground Scene"))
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

        private void FindPacks()
        {
            if (_packs != null) return;
            _packs = new List<IBondStudioPack>();
            foreach (Type type in TypeCache.GetTypesDerivedFrom<IBondStudioPack>())
                if (!type.IsAbstract && type.GetConstructor(Type.EmptyTypes) != null)
                    _packs.Add((IBondStudioPack)Activator.CreateInstance(type));
            _packs.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
            _packNames = new string[_packs.Count + 1];
            _packNames[0] = "Arena (Playground Config)";
            for (int i = 0; i < _packs.Count; i++) _packNames[i + 1] = _packs[i].Name;
            _pack = Mathf.Clamp(_pack, 0, _packs.Count);
        }

        private static string[] PackRuleLabels(IBondStudioPack pack)
        {
            var labels = new string[pack.Rules.Count];
            for (int i = 0; i < labels.Length; i++) labels[i] = (i + 1) + ". " + pack.Rules[i].Replace("/", "\u2215");
            return labels;
        }

        private void AnalyzeCurrentRule()
        {
            if (_pack > 0)
            {
                BondStudioCheck check = _packs[_pack - 1].Check(_ruleInput);
                _canonicalOutput = check.Canonical ?? string.Empty;
                _loopReport = check.Report ?? string.Empty;
                _scenarioOutput = check.Scenario ?? string.Empty;
                return;
            }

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
