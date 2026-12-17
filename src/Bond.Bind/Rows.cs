namespace Bond.Bind
{
    public enum Conversion : byte
    {
        Linear = 0,
        Reciprocal = 1,
    }

    public enum FlagFrom : byte
    {
        IntLane = 0,
        Bytes = 1,
        Bits = 2,
    }

    public enum FlagInto : byte
    {
        Words = 0,
        Bits = 1,
    }

    public unsafe struct LaneToFloatRow
    {
        public IntSource Source;
        public int* Map;
        public float* Target;
        public int TargetStride;
        public ulong* Members;
        public ulong* Dirty;
        public float Scale;
        public float Offset;
        public float Min;
        public float Max;
        public Conversion Conversion;
        public bool Gated;
        internal int* Shadow;
        internal ulong* Seen;

        public static LaneToFloatRow Linear(IntSource source, float* target, ulong* members, float scale, float offset = 0f)
        {
            return new LaneToFloatRow
            {
                Source = source,
                Target = target,
                Members = members,
                Scale = scale,
                Offset = offset,
                Min = float.MinValue,
                Max = float.MaxValue,
                Conversion = Conversion.Linear,
                Gated = true,
            };
        }

        public static LaneToFloatRow Reciprocal(IntSource source, float* target, ulong* members, float scale)
        {
            return new LaneToFloatRow
            {
                Source = source,
                Target = target,
                Members = members,
                Scale = scale,
                Min = 0f,
                Max = float.MaxValue,
                Conversion = Conversion.Reciprocal,
                Gated = true,
            };
        }
    }

    public unsafe struct FlagSelectRow
    {
        public FlagFrom From;
        public IntSource Lane;
        public int Threshold;
        public byte* Bytes;
        public int ByteStride;
        public ulong* SourceBits;
        public FlagInto Into;
        public uint* Words;
        public int WordStride;
        public uint Mask;
        public uint On;
        public uint Off;
        public ulong* TargetBits;
        public ulong* Members;
        public ulong* Changed;
        public int* Map;

        public static FlagSelectRow LaneIntoWords(IntSource lane, int threshold, uint* words, uint mask, uint on, uint off, ulong* members)
        {
            return new FlagSelectRow { From = FlagFrom.IntLane, Lane = lane, Threshold = threshold, Into = FlagInto.Words, Words = words, Mask = mask, On = on, Off = off, Members = members };
        }

        public static FlagSelectRow BytesIntoWords(byte* bytes, int stride, uint* words, uint mask, uint on, uint off, ulong* members)
        {
            return new FlagSelectRow { From = FlagFrom.Bytes, Bytes = bytes, ByteStride = stride, Into = FlagInto.Words, Words = words, Mask = mask, On = on, Off = off, Members = members };
        }

        public static FlagSelectRow BitsIntoWords(ulong* bits, uint* words, uint mask, uint on, uint off, ulong* members)
        {
            return new FlagSelectRow { From = FlagFrom.Bits, SourceBits = bits, Into = FlagInto.Words, Words = words, Mask = mask, On = on, Off = off, Members = members };
        }

        public static FlagSelectRow LaneIntoBits(IntSource lane, int threshold, ulong* targetBits, ulong* members)
        {
            return new FlagSelectRow { From = FlagFrom.IntLane, Lane = lane, Threshold = threshold, Into = FlagInto.Bits, TargetBits = targetBits, Members = members };
        }

        public static FlagSelectRow BytesIntoBits(byte* bytes, int stride, ulong* targetBits, ulong* members)
        {
            return new FlagSelectRow { From = FlagFrom.Bytes, Bytes = bytes, ByteStride = stride, Into = FlagInto.Bits, TargetBits = targetBits, Members = members };
        }

        public static FlagSelectRow BitsIntoBits(ulong* bits, ulong* targetBits, ulong* members)
        {
            return new FlagSelectRow { From = FlagFrom.Bits, SourceBits = bits, Into = FlagInto.Bits, TargetBits = targetBits, Members = members };
        }
    }

    public unsafe struct AddScaledRow
    {
        public FloatSource X;
        public FloatSource Y;
        public FloatSource Z;
        public float* TargetX;
        public float* TargetY;
        public float* TargetZ;
        public int TargetStride;
        public float K;
        public ulong* Members;
        public int* Map;

        public static AddScaledRow Vector3(FloatSource x, FloatSource y, FloatSource z, float* targetX, float* targetY, float* targetZ, float k, ulong* members)
        {
            return new AddScaledRow { X = x, Y = y, Z = z, TargetX = targetX, TargetY = targetY, TargetZ = targetZ, K = k, Members = members };
        }

        public static AddScaledRow PlaneXZ(FloatSource planeX, FloatSource planeY, float* targetX, float* targetZ, float k, ulong* members)
        {
            return new AddScaledRow { X = planeX, Z = planeY, TargetX = targetX, TargetZ = targetZ, K = k, Members = members };
        }
    }

    public unsafe struct BindRows
    {
        public LaneToFloatRow* Lanes;
        public int LaneCount;
        public FlagSelectRow* Flags;
        public int FlagCount;
        public AddScaledRow* Adds;
        public int AddCount;
        public int Capacity;
        public int Chunks;
        public bool Scalar;
        public long Touched;
    }
}
