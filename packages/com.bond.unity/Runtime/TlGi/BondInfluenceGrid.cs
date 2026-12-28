using Gi;
using Gi.Entities;
using Tl.Pack.Influence;
using Tl.Unity;
using UnityEngine;

namespace Bond.Influence
{
    [ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(TlAura), typeof(TlMark))]
    [AddComponentMenu("Bond/Influence Grid")]
    public sealed class BondInfluenceGrid : MonoBehaviour
    {
        public TlDirector Director;
        public Vector2 Origin = new Vector2(-32, -32);
        [Range(-16, 16)] public int OwnGain;
        [Range(1, 32)] public int Width = 1;

        TlAura aura;
        TlMark marks;
        World.Token token;
        byte grid, layer, stamp;
        World.SourceId emitter;
        BondMarksSentToGi sent;
        int published = -1;
        int pending = -1;
        int expire;
        Emission emission;
        Vector3 position;

        void OnEnable()
        {
            aura = GetComponent<TlAura>();
            marks = GetComponent<TlMark>();
            BondInfluenceRules.TryMarkToSend(marks.Current, ref sent, out _, out _);
            marks.MarksChanged += Changed;
            if (Director == null)
                Director = GetComponentInParent<TlDirector>();
        }

        void OnDisable()
        {
            if (marks != null)
                marks.MarksChanged -= Changed;
            Clear();
        }

        void Clear()
        {
            if (token.IsValid && World.Revision(token.WorldId) == token.RevisionAtCapture)
                World.Free(token.WorldId);
            token = default;
            sent = default;
            published = pending = -1;
            expire = 0;
        }

        void Open()
        {
            GiHostMemory.InstallBeforeGiIsTouched();
            var world = World.New();
            token = World.Capture(world);
            grid = Gi.Grid.New(world, 6, Origin.x, Origin.y, 64f);
            layer = Layer.New(world);
            var width = (ushort)Mathf.Clamp(Width, 1, 32);
            stamp = Stamp.Box(world, width, width, 1);
            var pos = transform.position;
            emitter = World.Place(world, layer, pos.x, pos.z, stamp, 0);
        }

        void Changed(int tick)
        {
            if (tick < 0)
            {
                Clear();
                return;
            }
            if (pending >= 0 && pending < tick)
                Publish(pending);
            pending = tick;
            emission = marks.Current;
            position = transform.position;
        }

        void Publish(int tick)
        {
            if (!token.IsValid)
                Open();
            var world = token.WorldId;
            if (tick == published)
                return;
            while (published + 1 < tick && published < expire)
            {
                World.Process(world);
                published++;
            }
            if (pending == tick)
            {
                if (BondInfluenceRules.TryMarkToSend(emission, ref sent, out var gain, out var ticks))
                {
                    var pulse = World.Place(world, layer, position.x, position.z, stamp, gain);
                    World.Fade(world, pulse, 0, ticks);
                    World.Expire(world, pulse, ticks);
                    expire = Mathf.Max(expire, tick + ticks);
                }
                pending = -1;
            }
            var pos = transform.position;
            World.Move(world, emitter, pos.x, pos.z);
            World.SetGain(world, emitter, BondInfluenceRules.GiGainWithTimeline(
                BondInfluenceRules.GiGainFromTimeline(OwnGain), aura.GainAt(tick)));
            World.Process(world);
            published = tick;
        }

        public short Sample(Vector3 point)
        {
            if (!isActiveAndEnabled || Director == null || Director.Tick < 0)
                return 0;
            var tick = Director.Tick;
            if (pending >= 0 && pending < tick)
                Publish(pending);
            Publish(tick);
            return World.QueryAt(token.WorldId, grid, layer, point.x, point.z);
        }
    }
}
