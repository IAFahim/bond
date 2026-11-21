using UnityEngine;
using UnityEngine.Playables;

namespace Bond.Unity.Timeline
{
    public sealed class BondCommandBehaviour : PlayableBehaviour
    {
        public PresetActionKind ActionKind;
        public string PresetId;
        public ushort Verb;
        public Who TargetWho;
        public int Amount;
        public int DurationFrames;
        public ushort ConfidenceBp;
        public string RuleText;
        internal bool ClipFired;
    }

    public sealed class BondCommandMixerBehaviour : PlayableBehaviour
    {
        private double _lastTime = -1.0;

        public override void OnPlayableDestroy(Playable playable)
        {
            _lastTime = -1.0;
        }

        public override void ProcessFrame(Playable playable, FrameData info, object playerData)
        {
            var controller = playerData as BondLockstepController;
            if (controller == null || !controller.IsRuntimeReady) return;

            double time = playable.GetTime();
            int inputCount = playable.GetInputCount();

            if (_lastTime >= 0.0 && time + 0.0001 < _lastTime)
            {
                // Scrubbed backward on Timeline: reset clip fired flags beyond current time and rewind controller deterministically.
                uint targetFrame = controller.SecondsToFrame(time);
                controller.RewindTo(targetFrame);
                for (int i = 0; i < inputCount; i++)
                {
                    var input = (ScriptPlayable<BondCommandBehaviour>)playable.GetInput(i);
                    float w = playable.GetInputWeight(i);
                    BondCommandBehaviour b = input.GetBehaviour();
                    if (w <= 0.0001f) b.ClipFired = false;
                }
                _lastTime = time;
                return;
            }

            _lastTime = time;

            for (int i = 0; i < inputCount; i++)
            {
                float weight = playable.GetInputWeight(i);
                var input = (ScriptPlayable<BondCommandBehaviour>)playable.GetInput(i);
                BondCommandBehaviour b = input.GetBehaviour();
                if (weight > 0.001f)
                {
                    if (!b.ClipFired)
                    {
                        b.ClipFired = true;
                        if (!string.IsNullOrEmpty(b.PresetId))
                        {
                            controller.TriggerPreset(b.PresetId);
                        }
                        else if (b.ActionKind == PresetActionKind.Rule && !string.IsNullOrEmpty(b.RuleText))
                        {
                            controller.SubmitRuleText(b.RuleText, b.ConfidenceBp, analyzeOnly: false);
                        }
                        else
                        {
                            controller.SubmitCommand(b.Verb, b.TargetWho, b.Amount, b.DurationFrames, b.ConfidenceBp);
                        }
                    }
                }
                else
                {
                    b.ClipFired = false;
                }
            }
        }
    }
}
