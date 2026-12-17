using System;
using System.Globalization;
using System.Text;

namespace Bond.Bind
{
    public sealed unsafe class BindTable : IDisposable
    {
        public readonly int Capacity;
        public readonly int PaddedCapacity;
        public readonly int Chunks;
        readonly int maxLanes;
        readonly int maxFlags;
        readonly int maxAdds;
        BindRows* rows;
        readonly string[] laneNames;
        readonly string[] flagNames;
        readonly string[] addNames;

        public BindTable(int capacity, int maxLanes = 16, int maxFlags = 16, int maxAdds = 16)
        {
            if (capacity < 1) throw new ArgumentOutOfRangeException(nameof(capacity));
            if (maxLanes < 0 || maxFlags < 0 || maxAdds < 0) throw new ArgumentOutOfRangeException(nameof(maxLanes));
            Capacity = capacity;
            Chunks = Bits.Words(capacity);
            PaddedCapacity = Chunks << 6;
            this.maxLanes = maxLanes;
            this.maxFlags = maxFlags;
            this.maxAdds = maxAdds;
            rows = (BindRows*)BindMemory.Alloc(sizeof(BindRows));
            rows->Lanes = (LaneToFloatRow*)BindMemory.Alloc((long)Math.Max(1, maxLanes) * sizeof(LaneToFloatRow));
            rows->Flags = (FlagSelectRow*)BindMemory.Alloc((long)Math.Max(1, maxFlags) * sizeof(FlagSelectRow));
            rows->Adds = (AddScaledRow*)BindMemory.Alloc((long)Math.Max(1, maxAdds) * sizeof(AddScaledRow));
            rows->Capacity = capacity;
            rows->Chunks = Chunks;
            laneNames = new string[Math.Max(1, maxLanes)];
            flagNames = new string[Math.Max(1, maxFlags)];
            addNames = new string[Math.Max(1, maxAdds)];
        }

        public BindRows* Rows
        {
            get
            {
                if (rows == null) throw new ObjectDisposedException(nameof(BindTable));
                return rows;
            }
        }

        public bool Scalar
        {
            get => Rows->Scalar;
            set => Rows->Scalar = value;
        }

        public long Touched => Rows->Touched;

        public int LaneCount => Rows->LaneCount;

        public int FlagCount => Rows->FlagCount;

        public int AddCount => Rows->AddCount;

        public int AddLane(LaneToFloatRow row, string name = null)
        {
            BindRows* r = Rows;
            if (r->LaneCount >= maxLanes) throw new InvalidOperationException("the table holds " + maxLanes + " lane rows");
            if (row.Source.IsEmpty) throw new ArgumentException("a lane row needs a source");
            if (row.Target == null) throw new ArgumentException("a lane row needs a target");
            if (row.Members == null) throw new ArgumentException("a lane row needs members");
            if (!(row.Min <= row.Max)) throw new ArgumentException("a lane row needs Min <= Max");
            if (row.TargetStride != 0 && row.TargetStride < sizeof(float)) throw new ArgumentException("a lane row's target stride is 0 (dense) or at least 4 bytes");
            row.Shadow = row.Gated ? (int*)BindMemory.Alloc((long)PaddedCapacity * sizeof(int)) : null;
            row.Seen = row.Gated ? (ulong*)BindMemory.Alloc((long)Chunks * sizeof(ulong)) : null;
            r->Lanes[r->LaneCount] = row;
            laneNames[r->LaneCount] = name;
            return r->LaneCount++;
        }

        public int AddFlag(FlagSelectRow row, string name = null)
        {
            BindRows* r = Rows;
            if (r->FlagCount >= maxFlags) throw new InvalidOperationException("the table holds " + maxFlags + " flag rows");
            if (row.Members == null) throw new ArgumentException("a flag row needs members");
            if (row.From == FlagFrom.IntLane && row.Lane.IsEmpty) throw new ArgumentException("a flag row from a lane needs the lane");
            if (row.From == FlagFrom.Bytes && (row.Bytes == null || row.ByteStride < 1)) throw new ArgumentException("a flag row from bytes needs bytes and a stride");
            if (row.From == FlagFrom.Bits && row.SourceBits == null) throw new ArgumentException("a flag row from bits needs the bits");
            if (row.Into == FlagInto.Words && row.Words == null) throw new ArgumentException("a flag row into words needs the words");
            if (row.WordStride != 0 && row.WordStride < sizeof(uint)) throw new ArgumentException("a flag row's word stride is 0 (dense) or at least 4 bytes");
            if (row.Into == FlagInto.Bits && row.TargetBits == null) throw new ArgumentException("a flag row into bits needs the bits");
            r->Flags[r->FlagCount] = row;
            flagNames[r->FlagCount] = name;
            return r->FlagCount++;
        }

        public int AddVector(AddScaledRow row, string name = null)
        {
            BindRows* r = Rows;
            if (r->AddCount >= maxAdds) throw new InvalidOperationException("the table holds " + maxAdds + " add rows");
            if (row.Members == null) throw new ArgumentException("an add row needs members");
            if (row.TargetStride != 0 && row.TargetStride < sizeof(float)) throw new ArgumentException("an add row's target stride is 0 (dense) or at least 4 bytes");
            bool any = (!row.X.IsEmpty && row.TargetX != null) || (!row.Y.IsEmpty && row.TargetY != null) || (!row.Z.IsEmpty && row.TargetZ != null);
            if (!any) throw new ArgumentException("an add row needs at least one source with a target");
            r->Adds[r->AddCount] = row;
            addNames[r->AddCount] = name;
            return r->AddCount++;
        }

        public ref LaneToFloatRow Lane(int index)
        {
            BindRows* r = Rows;
            if ((uint)index >= (uint)r->LaneCount) throw new ArgumentOutOfRangeException(nameof(index));
            return ref r->Lanes[index];
        }

        public ref FlagSelectRow Flag(int index)
        {
            BindRows* r = Rows;
            if ((uint)index >= (uint)r->FlagCount) throw new ArgumentOutOfRangeException(nameof(index));
            return ref r->Flags[index];
        }

        public ref AddScaledRow Vector(int index)
        {
            BindRows* r = Rows;
            if ((uint)index >= (uint)r->AddCount) throw new ArgumentOutOfRangeException(nameof(index));
            return ref r->Adds[index];
        }

        public void Reprime()
        {
            BindRows* r = Rows;
            for (int i = 0; i < r->LaneCount; i++)
                if (r->Lanes[i].Seen != null) BindMemory.Clear(r->Lanes[i].Seen, (long)Chunks * sizeof(ulong));
        }

        public string Describe()
        {
            BindRows* r = Rows;
            var text = new StringBuilder();
            text.Append("bind table: ").Append(Capacity.ToString("N0", CultureInfo.InvariantCulture)).Append(" bodies in ").Append(Chunks).Append(" chunks of 64, rows run in this order\n");
            for (int i = 0; i < r->LaneCount; i++)
            {
                LaneToFloatRow* row = r->Lanes + i;
                text.Append("lane ").Append(i).Append(' ').Append(laneNames[i] ?? "(no name)").Append(": target = ");
                string scaled = "lane" + (row->Map != null ? "[map]" : "") + " * " + Number(row->Scale);
                text.Append(row->Conversion == Conversion.Reciprocal ? "1 / (" + scaled + "), 0 when not above 0" : scaled + " + " + Number(row->Offset));
                if (row->TargetStride != 0) text.Append(" into a field every ").Append(row->TargetStride).Append(" B");
                text.Append(", clamped to [").Append(Number(row->Min)).Append(", ").Append(Number(row->Max)).Append(']');
                text.Append(row->Gated ? ", written only when the lane changed" : ", written every run");
                text.Append(row->Dirty != null ? ", marks dirty bits" : "");
                text.Append(", members ").Append(Members(row->Members)).Append('\n');
            }
            for (int i = 0; i < r->FlagCount; i++)
            {
                FlagSelectRow* row = r->Flags + i;
                text.Append("flag ").Append(i).Append(' ').Append(flagNames[i] ?? "(no name)").Append(": on when ");
                string at = row->Map != null ? "[map]" : "";
                if (row->From == FlagFrom.IntLane) text.Append("lane").Append(at).Append(" >= ").Append(row->Threshold);
                else if (row->From == FlagFrom.Bytes) text.Append("byte").Append(at).Append(" (stride ").Append(row->ByteStride).Append(") != 0");
                else text.Append("source bit").Append(at).Append(" is set");
                if (row->Into == FlagInto.Words)
                    text.Append("; word").Append(row->WordStride != 0 ? " (every " + row->WordStride + " B)" : "").Append(" bits 0x").Append(row->Mask.ToString("X8")).Append(" become 0x").Append((row->On & row->Mask).ToString("X8")).Append(" when on, 0x").Append((row->Off & row->Mask).ToString("X8")).Append(" when off");
                else
                    text.Append("; target bit follows it");
                text.Append(row->Changed != null ? ", marks changed bits" : "");
                text.Append(", members ").Append(Members(row->Members)).Append('\n');
            }
            for (int i = 0; i < r->AddCount; i++)
            {
                AddScaledRow* row = r->Adds + i;
                text.Append("vector ").Append(i).Append(' ').Append(addNames[i] ?? "(no name)").Append(':');
                bool first = true;
                Component(text, "x", row->X, row->TargetX, row->K, row->Map != null, ref first);
                Component(text, "y", row->Y, row->TargetY, row->K, row->Map != null, ref first);
                Component(text, "z", row->Z, row->TargetZ, row->K, row->Map != null, ref first);
                if (row->TargetStride != 0) text.Append(", targets every ").Append(row->TargetStride).Append(" B");
                text.Append(", members ").Append(Members(row->Members)).Append('\n');
            }
            return text.ToString();
        }

        static void Component(StringBuilder text, string axis, FloatSource source, float* target, float k, bool mapped, ref bool first)
        {
            if (source.IsEmpty || target == null) return;
            text.Append(first ? " " : ", ").Append(axis).Append(" += source").Append(mapped ? "[map]" : "").Append(source.IsDense ? "" : " (stride " + source.Stride + " B)").Append(" * ").Append(Number(k));
            first = false;
        }

        string Members(ulong* words)
        {
            long count = 0;
            for (int c = 0; c < Chunks; c++) count += Bits.Count(words[c]);
            return count.ToString("N0", CultureInfo.InvariantCulture);
        }

        static string Number(float value)
        {
            if (value == float.MaxValue) return "max";
            if (value == float.MinValue) return "min";
            return value.ToString("R", CultureInfo.InvariantCulture);
        }

        public void Run()
        {
            BindRun.Run(Rows);
        }

        public void Dispose()
        {
            if (rows == null) return;
            for (int i = 0; i < rows->LaneCount; i++)
            {
                BindMemory.Free(rows->Lanes[i].Shadow);
                BindMemory.Free(rows->Lanes[i].Seen);
            }
            BindMemory.Free(rows->Lanes);
            BindMemory.Free(rows->Flags);
            BindMemory.Free(rows->Adds);
            BindMemory.Free(rows);
            rows = null;
        }
    }
}
