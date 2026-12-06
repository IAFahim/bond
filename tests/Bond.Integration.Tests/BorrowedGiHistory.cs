using System;
using Sv.Bond;

namespace Bond.Integration.Tests
{
    sealed class BorrowedGiHistory : IGiWorldHistory, IDisposable
    {
        struct Image
        {
            public uint Frame;
            public byte[] Bytes;
            public int Count;
        }

        readonly Image[] images;
        byte? prepared;
        public byte World { get; private set; }
        public bool RefusePreparation { get; set; }

        public BorrowedGiHistory(byte world, int capacity)
        {
            World = world;
            images = new Image[capacity];
        }

        public bool Capture(uint frame, byte world)
        {
            if (world != World) throw new InvalidOperationException("Bond and the owner must agree on the live Gi world");
            Gi.World.Process(world);
            int size = Gi.World.SnapshotSize(world);
            ref Image image = ref images[frame % (uint)images.Length];
            image.Frame = frame;
            image.Count = 0;
            if (size == 0) return false;
            if (image.Bytes == null || image.Bytes.Length < size)
                image.Bytes = new byte[size];
            return Gi.World.TrySnapshot(world, image.Bytes, out image.Count);
        }

        public bool PrepareRestore(uint frame, out byte restoredWorld)
        {
            restoredWorld = 0;
            if (RefusePreparation) return false;
            ref Image image = ref images[frame % (uint)images.Length];
            if (image.Count == 0 || image.Frame != frame) return false;
            restoredWorld = Gi.World.New();
            if (!Gi.World.TryRestore(restoredWorld, image.Bytes.AsSpan(0, image.Count)))
            {
                Gi.World.Free(restoredWorld);
                return false;
            }
            prepared = restoredWorld;
            return true;
        }

        public void CommitRestore()
        {
            byte old = World;
            World = prepared.Value;
            prepared = null;
            Gi.World.Free(old);
        }

        public void CancelRestore()
        {
            if (!prepared.HasValue) return;
            Gi.World.Free(prepared.Value);
            prepared = null;
        }

        public void Dispose()
        {
            CancelRestore();
            Gi.World.Free(World);
        }
    }
}
