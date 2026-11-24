using UnityEngine;

namespace Bond.Unity.SvLego
{
    [CreateAssetMenu(menuName = "Bond/Sv Lego Needle Settings", fileName = "BondSvLegoNeedle")]
    public sealed class BondSvNeedleSettings : ScriptableObject
    {
        [Tooltip("The Needle model: a file in Assets/StreamingAssets. 'bash eng/needle-unity.sh' in the bond repo puts needle3.cact there.")]
        public string ModelFile = "needle3.cact";
        [Tooltip("Threads Needle works on. 2 keeps the Editor smooth; up to 4 answers faster on a big machine.")]
        [Range(1, 4)] public int Threads = 2;
        [Tooltip("The sentence in the words box at start")]
        public string StarterSentence = "hit the beast for 30";
    }
}
