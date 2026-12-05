using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Bond.Unity
{
    public sealed unsafe class BondPanelController : MonoBehaviour
    {
        public UIDocument Document;
        [Tooltip("Used when the UIDocument has none, so the HUD always draws")]
        public PanelSettings PanelSettings;
        public VisualTreeAsset UxmlAsset;
        public StyleSheet StyleAsset;
        public BondLockstepController Controller;

        private VisualElement _root;
        private Label _lblFrame;
        private Label _lblHash;
        private Label _lblSpeed;
        private Label _lblBurst;
        private Label _lblStat;
        private Label _lblConfidence;
        private Label _lblCanonical;
        private Label _lblWords;
        private Label _lblLoopBadge;
        private TextField _txtRule;
        private SliderInt _sldConfidence;
        private SliderInt _sldRewind;
        private Button _btnConfirm;
        private Button _btnCancel;
        private Button _btnPlayPause;
        private ScrollView _listGrants;
        private ScrollView _listTrace;

        private bool _isBoundUi;
        private uint _lastUiFrame = uint.MaxValue;
        private ulong _lastUiHash = ulong.MaxValue;
        private uint _lastTraceSeq = uint.MaxValue;
        private bool _ignoreRewindSliderCallback;

        public VisualElement RootElement => _root;
        public string FrameText => _lblFrame != null ? _lblFrame.text : string.Empty;
        public string HashText => _lblHash != null ? _lblHash.text : string.Empty;
        public string StatText => _lblStat != null ? _lblStat.text : string.Empty;
        public string CanonicalText => _lblCanonical != null ? _lblCanonical.text : string.Empty;
        public string WordsText => _lblWords != null ? _lblWords.text : string.Empty;
        public string LoopBadgeText => _lblLoopBadge != null ? _lblLoopBadge.text : string.Empty;

        private void OnEnable()
        {
            // Unity 7000.0.0a20 saves a UIDocument's panel settings set from an editor script as empty; a document
            // without panel settings draws nothing, so the builder also gives this component the reference.
            if (Document != null && Document.panelSettings == null && PanelSettings != null) Document.panelSettings = PanelSettings;
            TryBindUi();
            if (Controller != null) Controller.Panel = this;
            Refresh();
        }

        private void OnDisable()
        {
            _isBoundUi = false;
            _root = null;
        }

        public void Bind(BondLockstepController controller)
        {
            Controller = controller;
            TryBindUi();
            Refresh();
        }

        public void BindToRoot(VisualElement root, BondLockstepController controller)
        {
            _root = root;
            Controller = controller;
            _isBoundUi = false;
            WireRootElements();
            Refresh();
        }

        private void TryBindUi()
        {
            if (_isBoundUi && _root != null) return;
            if (Document == null) Document = GetComponent<UIDocument>();
            if (Document != null)
            {
                if (UxmlAsset != null && Document.visualTreeAsset == null)
                    Document.visualTreeAsset = UxmlAsset;
                _root = Document.rootVisualElement;
            }
            if (_root == null) return;
            WireRootElements();
        }

        private void WireRootElements()
        {
            if (_root == null || _isBoundUi) return;
            if (StyleAsset != null && !_root.styleSheets.Contains(StyleAsset))
                _root.styleSheets.Add(StyleAsset);

            _lblFrame = _root.Q<Label>("lbl-frame");
            _lblHash = _root.Q<Label>("lbl-hash");
            _lblSpeed = _root.Q<Label>("lbl-speed");
            _lblBurst = _root.Q<Label>("lbl-burst");
            _lblStat = _root.Q<Label>("lbl-stat");
            _lblConfidence = _root.Q<Label>("lbl-confidence");
            _lblCanonical = _root.Q<Label>("lbl-canonical");
            _lblWords = _root.Q<Label>("lbl-words");
            _lblLoopBadge = _root.Q<Label>("lbl-loop-badge");
            _txtRule = _root.Q<TextField>("txt-rule");
            _sldConfidence = _root.Q<SliderInt>("sld-confidence");
            _sldRewind = _root.Q<SliderInt>("sld-rewind");
            _btnConfirm = _root.Q<Button>("btn-confirm");
            _btnCancel = _root.Q<Button>("btn-cancel");
            _btnPlayPause = _root.Q<Button>("btn-play-pause");
            _listGrants = _root.Q<ScrollView>("list-grants");
            _listTrace = _root.Q<ScrollView>("list-trace");

            BindPresetButton("btn-preset-fireball", "fireball_barrage");
            BindPresetButton("btn-preset-thorns", "reactive_thorns");
            BindPresetButton("btn-preset-shield", "low_hp_shield");
            BindPresetButton("btn-preset-slowmo", "slowmo_timeline");
            BindPresetButton("btn-preset-loop", "loop_trap_demo");
            BindPresetButton("btn-preset-rewind", "rewind_replay");

            _root.Q<Button>("btn-analyze")?.RegisterCallback<ClickEvent>(_ =>
            {
                SubmitRuleText(_txtRule != null ? _txtRule.value : string.Empty);
            });
            _root.Q<Button>("btn-hit")?.RegisterCallback<ClickEvent>(_ =>
            {
                Controller?.SubmitCommand(BondArenaIds.VerbHit, Who.MyTarget, 25, 0, GetConfidenceBp());
            });
            _btnConfirm?.RegisterCallback<ClickEvent>(_ => Controller?.ConfirmPending());
            _btnCancel?.RegisterCallback<ClickEvent>(_ => Controller?.CancelPending());

            _btnPlayPause?.RegisterCallback<ClickEvent>(_ =>
            {
                if (Controller == null) return;
                Controller.AutoStepInPlayMode = !Controller.AutoStepInPlayMode;
                if (_btnPlayPause != null) _btnPlayPause.text = Controller.AutoStepInPlayMode ? "Pause" : "Play";
            });
            _root.Q<Button>("btn-step-one")?.RegisterCallback<ClickEvent>(_ => Controller?.StepFrames(1));
            _root.Q<Button>("btn-rewind-30")?.RegisterCallback<ClickEvent>(_ => TriggerPreset("rewind_replay"));
            _root.Q<Button>("btn-reset")?.RegisterCallback<ClickEvent>(_ => Controller?.ResetArena());

            _sldConfidence?.RegisterValueChangedCallback(evt =>
            {
                if (Controller != null) Controller.ConfidenceBp = (ushort)evt.newValue;
                if (_lblConfidence != null) _lblConfidence.text = $"{evt.newValue} bp";
            });

            _sldRewind?.RegisterValueChangedCallback(evt =>
            {
                if (_ignoreRewindSliderCallback || Controller == null || !Controller.IsRuntimeReady) return;
                Controller.RewindTo((uint)evt.newValue);
            });

            _isBoundUi = true;
        }

        private void BindPresetButton(string btnName, string presetId)
        {
            _root.Q<Button>(btnName)?.RegisterCallback<ClickEvent>(_ => TriggerPreset(presetId));
        }

        public bool TriggerPreset(string presetId)
        {
            return Controller != null && Controller.TriggerPreset(presetId);
        }

        public RuleAnalysisResult SubmitRuleText(string ruleText)
        {
            if (_txtRule != null) _txtRule.value = ruleText;
            if (Controller == null) return new RuleAnalysisResult();
            return Controller.SubmitRuleText(ruleText, GetConfidenceBp(), analyzeOnly: false);
        }

        public void SetRuleInputText(string text, RuleAnalysisResult analysis)
        {
            if (_txtRule != null) _txtRule.value = text;
            if (analysis != null) ShowRuleAnalysis(analysis);
        }

        public void ShowRuleAnalysis(RuleAnalysisResult analysis, AdmitResult? admit = null)
        {
            if (analysis == null) return;
            if (_lblCanonical != null)
            {
                string prefix = admit.HasValue ? $"[{admit.Value.Verdict}] " : string.Empty;
                _lblCanonical.text = prefix + (string.IsNullOrEmpty(analysis.CanonicalText) ? analysis.LoopSummary : analysis.CanonicalText);
            }
            if (_lblWords != null) _lblWords.text = analysis.Ok ? analysis.Words : string.Empty;
            if (_lblLoopBadge != null)
            {
                _lblLoopBadge.text = analysis.LoopSummary;
                _lblLoopBadge.RemoveFromClassList("bond-loop-ok");
                _lblLoopBadge.RemoveFromClassList("bond-loop-bad");
                _lblLoopBadge.AddToClassList(analysis.HasLoop || !analysis.Ok ? "bond-loop-bad" : "bond-loop-ok");
            }
        }

        public void Refresh()
        {
            TryBindUi();
            if (Controller == null || !Controller.IsRuntimeReady) return;
            BondArenaRuntime* rt = Controller.RuntimePtr;

            bool frameOrHashChanged = _lastUiFrame != rt->CurrentFrame || _lastUiHash != rt->LastStateHash || _lastTraceSeq != rt->TraceWriteSeq;
            if (!frameOrHashChanged) return;

            _lastUiFrame = rt->CurrentFrame;
            _lastUiHash = rt->LastStateHash;
            _lastTraceSeq = rt->TraceWriteSeq;

            if (_lblFrame != null) _lblFrame.text = $"FRAME {rt->CurrentFrame}";
            if (_lblHash != null) _lblHash.text = $"HASH 0x{rt->LastStateHash:X16}";
            if (_lblSpeed != null) _lblSpeed.text = $"TIME {rt->TimeScaleBp / 1000f:0.00}x";

            if (_lblBurst != null)
            {
                int probe = rt->LastApplyProbeResult;
                _lblBurst.text = probe == BondBurstProbe.Burst ? "BURST: ON" : (probe == BondBurstProbe.Managed ? "BURST: FALLBACK" : "BURST: IDLE");
            }

            if (_lblStat != null && rt->UnitCount > 0)
            {
                BondUnitState* hero = rt->Units;
                _lblStat.text = $"HP {hero->Health}/{hero->MaxHealth} | SHD {hero->Shield} | THRN {hero->Thorns} | MODS {hero->ModCount}";
            }

            if (_btnConfirm != null)
                _btnConfirm.SetEnabled(Controller.HasPendingConfirm());
            if (_btnCancel != null)
                _btnCancel.SetEnabled(Controller.HasPendingConfirm());

            if (_sldRewind != null)
            {
                _ignoreRewindSliderCallback = true;
                int minFrame = Math.Max(0, (int)rt->CurrentFrame - BondArenaRuntime.RingHistoryCapacity + 4);
                int maxFrame = Math.Max(minFrame, (int)rt->CurrentFrame);
                _sldRewind.lowValue = minFrame;
                _sldRewind.highValue = maxFrame;
                _sldRewind.SetValueWithoutNotify((int)rt->CurrentFrame);
                _ignoreRewindSliderCallback = false;
            }

            RefreshGrants(rt);
            RefreshTrace(rt);
        }

        private void RefreshGrants(BondArenaRuntime* rt)
        {
            if (_listGrants == null) return;
            _listGrants.Clear();
            var grants = BondAuthorHelper.GetLiveGrants(rt);
            for (int i = 0; i < grants.Count; i++)
            {
                var g = grants[i];
                var row = new VisualElement();
                row.AddToClassList("bond-grant-row");

                var lbl = new Label($"#{g.GrantId} {g.Description}");
                lbl.AddToClassList("bond-grant-label");
                row.Add(lbl);

                uint gid = g.GrantId;
                var btn = new Button(() => Controller?.RevokeGrant(gid)) { text = "Revoke" };
                btn.AddToClassList("bond-revoke-btn");
                row.Add(btn);
                _listGrants.Add(row);
            }
        }

        private void RefreshTrace(BondArenaRuntime* rt)
        {
            if (_listTrace == null) return;
            _listTrace.Clear();
            var entries = BondAuthorHelper.GetRecentTrace(rt, 24);
            for (int i = 0; i < entries.Count; i++)
            {
                var e = entries[i];
                var lbl = new Label($"[f{e.Frame}] {e.Kind} {e.Verdict} {e.Text} (0x{e.StateHash:X8})");
                lbl.AddToClassList("bond-trace-label");
                _listTrace.Add(lbl);
            }
        }

        private ushort GetConfidenceBp()
        {
            if (_sldConfidence != null) return (ushort)_sldConfidence.value;
            return Controller != null ? Controller.ConfidenceBp : (ushort)10000;
        }
    }
}
