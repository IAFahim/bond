using System;
using System.IO;
using System.Text;
using Bond.Elements;

namespace Bond.Elements.Sample
{
    static class Program
    {
        static int Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "bench") return Bench.Run(args.Length > 1 ? args[1] : FindPacks());
            string packs = args.Length > 0 ? args[0] : FindPacks();
            int frames = args.Length > 1 ? int.Parse(args[1]) : 900;
            int every = args.Length > 2 ? int.Parse(args[2]) : 60;
            using ElementsSession session = ElementsFiles.Open(packs);
            Console.WriteLine("elements: " + session.Count + " things, wind from the west, " + frames + " frames");
            ulong[] digests = new ulong[frames + 1];
            for (int f = 0; f < frames; f++)
            {
                session.Tick();
                digests[session.Frame] = session.Digest();
                if (session.Frame % every == 0) Console.WriteLine(Line(session));
            }

            uint end = session.Frame;
            ulong before = session.Digest();
            uint back = end - 60;
            session.RewindAndReplay(back);
            ulong after = session.Digest();
            Console.WriteLine("rewind 60 frames to " + back + " and replay to " + end + ": " + Hex(before) + (before == after ? " == " : " != ") + Hex(after));
            return before == after ? 0 : 1;
        }

        static string Line(ElementsSession s)
        {
            var burning = new StringBuilder();
            int grassBurning = 0, grassBurnt = 0, grassWet = 0, frozen = 0, charged = 0, wet = 0;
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
                if (isWet && group != "pond" && group != "ice") wet++;
                if (isFrozen && group != "ice" && group != "pond") { frozen++; frozenNames.Append(frozenNames.Length > 0 ? "," : "").Append(s.NameOf(r)); }
                if (isCharged) { charged++; if (group != "pond") chargedNames.Append(chargedNames.Length > 0 ? "," : "").Append(s.NameOf(r)); }
            }

            int pondCharged = 0;
            for (int r = 0; r < s.Count; r++) if (s.GroupOf(r) == "pond" && s.Level(r, s.Ids.Charged)) pondCharged++;
            return "f" + s.Frame.ToString().PadLeft(4) + " grass burning " + grassBurning.ToString().PadLeft(3) + " burnt " + grassBurnt.ToString().PadLeft(3)
                + " | burning " + (burning.Length > 0 ? burning.ToString() : "-")
                + " | wet " + wet + " (grass " + grassWet + ")"
                + " | frozen " + (frozenNames.Length > 0 ? frozenNames.ToString() : "-")
                + " | charged " + (chargedNames.Length > 0 ? chargedNames.ToString() : "-") + (pondCharged > 0 ? " +" + pondCharged + " water" : "")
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
