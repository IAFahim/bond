using System;
using System.IO;
using System.Text;

namespace Bond.Elements.Sample
{
    static class Program
    {
        static int Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "bench") return Bench.Run(args.Length > 1 ? args[1] : FindPacks());
            string packs = args.Length > 0 ? args[0] : FindPacks();
            int frames = 900, every = 60;
            if ((args.Length > 1 && !int.TryParse(args[1], out frames)) ||
                (args.Length > 2 && !int.TryParse(args[2], out every)) || frames < 1 || every < 1 || args.Length > 3)
            {
                Console.Error.WriteLine("Usage: Elements [pack folder] [positive frame count] [positive print interval]");
                return 2;
            }

            using ElementsSession session = ElementsFiles.Open(packs);
            Console.WriteLine("elements: " + session.Count + " things, " + frames + " frames");
            int depth = Math.Min(Math.Min(60, frames), session.History);
            ulong[] replay = new ulong[depth];
            for (int f = 0; f < frames; f++)
            {
                session.Tick();
                if (f >= frames - depth) replay[f - (frames - depth)] = session.Digest();
                if (session.Frame % every == 0 || session.Frame == frames) Console.WriteLine(Line(session));
            }

            if (depth == 0)
            {
                Console.WriteLine("rewind disabled by historyFrames");
                return 0;
            }

            uint end = session.Frame;
            uint back = end - (uint)depth;
            session.Rewind(back);
            ulong after = 0;
            for (int i = 0; i < depth; i++)
            {
                session.Tick();
                after = session.Digest();
                if (after != replay[i])
                {
                    Console.Error.WriteLine("replay mismatch at frame " + session.Frame + ": " + Hex(replay[i]) + " != " + Hex(after));
                    return 1;
                }
            }

            Console.WriteLine("rewind " + depth + " frames to " + back + " and replay to " + end + ": " + Hex(replay[depth - 1]) + " == " + Hex(after));
            return 0;
        }

        static string Line(ElementsSession s)
        {
            var burning = new StringBuilder();
            int grassBurning = 0, grassBurnt = 0, grassWet = 0, grassCharged = 0, pondCharged = 0;
            var wet = new StringBuilder();
            var frozenNames = new StringBuilder();
            var chargedNames = new StringBuilder();
            for (int r = 0; r < s.Count; r++)
            {
                string group = s.GroupOf(r);
                bool onFire = s.Level(r, s.Ids.OnFire);
                bool burnt = s.Level(r, s.Ids.BurnedOut);
                bool isWet = s.Lane(r, s.Ids.Wet) > 0;
                bool isFrozen = s.Level(r, s.Ids.Frozen);
                bool isCharged = s.Level(r, s.Ids.Charged);
                if (group == "grass")
                {
                    if (onFire) grassBurning++;
                    if (burnt) grassBurnt++;
                    if (isWet) grassWet++;
                }
                else if (onFire) burning.Append(burning.Length > 0 ? "," : "").Append(s.NameOf(r));
                if (isWet && group != "grass" && group != "pond" && group != "ice") wet.Append(wet.Length > 0 ? "," : "").Append(s.NameOf(r));
                if (isFrozen && group != "ice" && group != "pond") frozenNames.Append(frozenNames.Length > 0 ? "," : "").Append(s.NameOf(r));
                if (isCharged && group == "pond") pondCharged++;
                else if (isCharged && group == "grass") grassCharged++;
                else if (isCharged) chargedNames.Append(chargedNames.Length > 0 ? "," : "").Append(s.NameOf(r));
            }

            return "f" + s.Frame.ToString().PadLeft(4) + " grass burning " + grassBurning.ToString().PadLeft(3) + " burnt " + grassBurnt.ToString().PadLeft(3)
                + " | burning " + (burning.Length > 0 ? burning.ToString() : "-")
                + " | wet " + (wet.Length > 0 ? wet.ToString() : "-") + " (grass " + grassWet + ")"
                + " | frozen " + (frozenNames.Length > 0 ? frozenNames.ToString() : "-")
                + " | charged " + (chargedNames.Length > 0 ? chargedNames.ToString() : "-")
                + (grassCharged > 0 ? " +" + grassCharged + " grass" : "") + (pondCharged > 0 ? " +" + pondCharged + " water" : "")
                + " | " + Hex(s.Digest());
        }

        static string Hex(ulong v) => v.ToString("x16");

        internal static string FindPacks()
        {
            string dir = AppContext.BaseDirectory;
            for (int i = 0; i < 8 && dir != null; i++)
            {
                string candidate = Path.Combine(dir, "packs", "elements");
                if (Directory.Exists(candidate)) return candidate;
                dir = Path.GetDirectoryName(dir.TrimEnd(Path.DirectorySeparatorChar));
            }

            throw new DirectoryNotFoundException("packs/elements not found; pass its path as the first argument");
        }
    }
}
