using System;
using Unity.Core;
using Unity.Entities;

namespace Bond.Unity.Sv.Tl
{
    public sealed class BondTlClock : IRateManager
    {
        readonly uint ticksPerSecond;
        readonly uint framesPerSecond;
        readonly ComponentSystemGroup group;
        readonly IRateManager before;
        readonly Action ticked;
        bool running;
        bool released;

        public BondTlClock(ComponentSystemGroup group, uint ticksPerSecond, uint framesPerSecond, Action ticked)
        {
            this.group = group ?? throw new ArgumentNullException(nameof(group));
            this.ticked = ticked;
            this.ticksPerSecond = Math.Max(1u, ticksPerSecond);
            this.framesPerSecond = Math.Max(1u, framesPerSecond);
            Timestep = 1f / this.ticksPerSecond;
            before = group.RateManager;
            group.RateManager = this;
        }

        public float Timestep { get; set; }

        internal bool OwnsGroup => !released && ReferenceEquals(group.RateManager, this);

        public ulong Tick { get; private set; }

        public ulong Owed { get; private set; }

        public ulong TicksBefore(uint frame) => (ulong)frame * ticksPerSecond / framesPerSecond;

        public void Allow(uint frame)
        {
            Owed = TicksBefore(frame + 1);
            if (Tick < Owed) RunOne();
        }

        public void CatchUpTo(uint frame)
        {
            Owed = TicksBefore(frame);
            while (Tick < Owed) RunOne();
        }

        public void RunTo(ulong tick)
        {
            while (Tick < Owed && Tick < tick) RunOne();
        }

        public void RunOneMore()
        {
            Owed = Tick + 1;
            RunOne();
        }

        public void Set(ulong tick, ulong owed)
        {
            Tick = tick;
            Owed = owed;
        }

        void RunOne()
        {
            if (!OwnsGroup)
            {
                Owed = Tick;
                return;
            }
            ulong tick = Tick;
            group.Update();
            if (Tick == tick) Tick = tick + 1;
        }

        public bool ShouldGroupUpdate(ComponentSystemGroup updating)
        {
            if (running)
            {
                updating.World.PopTime();
                running = false;
                ticked?.Invoke();
                return false;
            }
            if (Tick >= Owed) return false;
            Tick++;
            updating.World.PushTime(new TimeData(Tick / (double)ticksPerSecond, 1f / ticksPerSecond));
            running = true;
            return true;
        }

        public void Release()
        {
            if (released) return;
            released = true;
            if (ReferenceEquals(group.RateManager, this)) group.RateManager = before;
        }
    }
}
