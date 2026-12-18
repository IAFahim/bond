using Bond.Unity.Sv;
using Unity.Entities;
using UnityEngine;

namespace Bond.Unity.SvLego.Editor
{
    public sealed class BondUnitBaker : Baker<BondUnitAuthoring>
    {
        public override void Bake(BondUnitAuthoring authoring)
        {
            DependsOn(authoring.WorldSettings);
            if (authoring.WorldSettings == null)
            {
                Debug.LogError("Bond Unit on '" + authoring.name + "' has no World Settings: assign the Bond world settings asset the playground uses. Rules cannot play this object's timelines.", authoring);
                return;
            }
            int cast = authoring.WorldSettings.Cast.Count;
            if (authoring.Unit < 0 || authoring.Unit >= cast)
            {
                Debug.LogError("Bond Unit on '" + authoring.name + "' is unit " + authoring.Unit + ", but the cast of '" + authoring.WorldSettings.name + "' has " + cast + " units. Pick one of them in the Inspector.", authoring);
                return;
            }
            AddComponent(GetEntity(TransformUsageFlags.Dynamic), new BondUnit { Index = authoring.Unit });
        }
    }
}
