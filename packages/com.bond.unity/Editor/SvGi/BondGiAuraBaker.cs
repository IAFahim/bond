using System.Collections.Generic;
using Gi.Entities;
using Unity.Entities;
using UnityEngine;

namespace Bond.Unity.Sv.Gi.Editor
{
    public sealed class BondGiAuraBaker : Baker<BondGiAuraAuthoring>
    {
        public override void Bake(BondGiAuraAuthoring authoring)
        {
            DependsOn(authoring.Profile);
            DependsOn(authoring.Layer);
            DependsOn(authoring.Stamp);
            var missing = new List<string>();
            int layer = authoring.Profile == null ? -1 : authoring.Profile.LayerIndex(authoring.Layer);
            int stamp = authoring.Profile == null ? -1 : authoring.Profile.StampIndex(authoring.Stamp);
            if (authoring.Profile == null) missing.Add("Profile (the Gi profile on this SubScene's Gi Profile Authoring)");
            else
            {
                if (layer < 0) missing.Add(authoring.Layer == null ? "Layer (a Persistent layer of the profile)" : "a Layer that is in the profile's stack");
                if (stamp < 0) missing.Add(authoring.Stamp == null ? "Stamp (one on the profile's Stamps list)" : "a Stamp that is on the profile's Stamps list");
            }
            if (missing.Count > 0)
            {
                Debug.LogError("Bond Gi Aura on '" + authoring.name + "': assign " + string.Join(", ", missing) + ". place_aura goes to bond's own hidden field until then.", authoring);
                return;
            }
            if (!GiSourceCheck.TryEmitter(authoring.Layer.Kind, authoring.Gain, out string error))
            {
                Debug.LogError("Bond Gi Aura on '" + authoring.name + "': " + error + " Pick a Persistent layer and a Gain from -16 to 16.", authoring);
                return;
            }
            AddComponent(GetEntity(TransformUsageFlags.None), new BondGiAura
            {
                Layer = new GiLayerKey((byte)layer),
                Stamp = new GiStampKey((byte)stamp),
                Gain = (sbyte)authoring.Gain,
                AreaThreshold = (short)Mathf.Clamp(authoring.AreaThreshold, 1, short.MaxValue),
            });
        }
    }
}
