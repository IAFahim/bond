using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace Bond.Unity.Timeline
{
    [TrackColor(0.2f, 0.85f, 0.95f)]
    [TrackClipType(typeof(BondCommandClip))]
    [TrackBindingType(typeof(BondLockstepController))]
    public sealed class BondCommandTrack : TrackAsset
    {
        public override Playable CreateTrackMixer(PlayableGraph graph, GameObject go, int inputCount)
        {
            return ScriptPlayable<BondCommandMixerBehaviour>.Create(graph, inputCount);
        }
    }
}
