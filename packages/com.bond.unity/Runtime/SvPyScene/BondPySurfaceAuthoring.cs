using System.Text;
using Bond.Lego;
using CollisionResponse = global::Py.CollisionResponse;
using global::Py.Unity;
using Unity.Entities;
using UnityEngine;

namespace Bond.Unity.Sv.PyScene
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PyBodyAuthoring))]
    [AddComponentMenu("Bond/Bond Py Surface")]
    public sealed class BondPySurfaceAuthoring : MonoBehaviour
    {
        [Tooltip("The trigger or touch name in the Lego rules. Use Pad with Raise Trigger Events or Ground with Collide Raise Events.")]
        public string RuleName;
    }

    public struct BondPySurface : IComponentData
    {
        public ushort Id;
        public EdgeKind Enter;
    }

#if UNITY_EDITOR
    public sealed class BondPySurfaceBaker : Baker<BondPySurfaceAuthoring>
    {
        public override void Bake(BondPySurfaceAuthoring authoring)
        {
            var body = GetComponent<PyBodyAuthoring>();
            var asset = body == null ? null : DependsOn(body.Body);
            if (asset == null)
            {
                Debug.LogError("Bond Py Surface on " + authoring.name + " needs a py Body with a Body asset.", authoring);
                return;
            }
            bool trigger = asset.Response == CollisionResponse.RaiseTriggerEvents;
            if (!trigger && asset.Response != CollisionResponse.CollideRaiseEvents)
            {
                Debug.LogError("Bond Py Surface on " + authoring.name + " needs Raise Trigger Events or Collide Raise Events on its py Body asset.", authoring);
                return;
            }

            var names = new GeneratedRuleNames();
            var kind = trigger ? NameKind.Trigger : NameKind.Touch;
            if (string.IsNullOrWhiteSpace(authoring.RuleName) ||
                !names.Find(kind, Encoding.UTF8.GetBytes(authoring.RuleName.Trim()), out uint id) || id > ushort.MaxValue)
            {
                Debug.LogError("Bond Py Surface on " + authoring.name + " needs a Lego " + kind + " name in Rule Name.", authoring);
                return;
            }
            AddComponent(GetEntity(TransformUsageFlags.None), new BondPySurface
            {
                Id = (ushort)id,
                Enter = trigger ? EdgeKind.TriggerEnter : EdgeKind.ContactEnter
            });
        }
    }
#endif
}
