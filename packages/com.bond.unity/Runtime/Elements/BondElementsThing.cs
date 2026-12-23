using UnityEngine;

namespace Bond.Unity.Elements
{
    public sealed class BondElementsThing : MonoBehaviour
    {
        [Tooltip("A row name in the stage's materials asset.")]
        public string Material;
        [Tooltip("A label the stage counts by, such as grass or crate.")]
        public string Group;
        [Tooltip("Moves with physics (crates, scraps). Off for ground tiles, posts and ice.")]
        public bool Dynamic;
        [Tooltip("Static things only: other bodies collide with it. Off for grass and water tiles.")]
        public bool Solid;
        [Tooltip("Mass in kg for a dynamic thing.")]
        [Min(0.01f)] public float Mass = 1f;
        [Tooltip("Half the box size in meters.")]
        public Vector3 HalfSize = new Vector3(0.5f, 0.5f, 0.5f);
        [Tooltip("The renderer the stage tints.")]
        public Renderer Body;
    }
}
