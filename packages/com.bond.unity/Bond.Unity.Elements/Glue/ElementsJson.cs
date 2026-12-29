using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Py;

namespace Bond.Elements
{
    public static class ElementsJson
    {
        static string[] MaterialKeys => new[] { "name", "burns", "igniteAt", "fuel", "flameHeat", "heatRate", "conducts", "conductsWhenWet", "freezes", "freezeAt", "thawAt", "coldAura", "wetAura", "wet", "heat", "health" };
        static string[] TuningKeys => new[] { "giUnitsPerMeter", "heatStamp", "coldStamp", "wetStamp", "shockStamp", "chargePerShockGain", "conductReach", "downwindSeconds", "updraftSpeed", "updraftHeight", "updraftHalfWidth", "updraftDrag", "frozenFriction", "charredFriction", "historyFrames", "heatSpread", "verbs" };
        static string[] SceneKeys => new[] { "grid", "groundHalfSize", "gravity", "things", "fields", "wind", "water", "script" };

        public static List<ElementsMaterial> Materials(string json)
        {
            var root = Object(Parse(json), "materials.json");
            Known(root, new[] { "materials" }, "materials.json");
            string[] keys = MaterialKeys;
            var list = new List<ElementsMaterial>();
            foreach (object item in Array(root, "materials", "materials.json"))
            {
                var m = Object(item, "material");
                Known(m, keys, "material");
                list.Add(new ElementsMaterial
                {
                    Name = Text(m, "name"),
                    Burns = Int(m, "burns"),
                    IgniteAt = Int(m, "igniteAt"),
                    Fuel = Int(m, "fuel"),
                    FlameHeat = Int(m, "flameHeat"),
                    HeatRate = Int(m, "heatRate"),
                    Conducts = Int(m, "conducts"),
                    ConductsWhenWet = Bool(m, "conductsWhenWet"),
                    Freezes = Int(m, "freezes"),
                    FreezeAt = Int(m, "freezeAt"),
                    ThawAt = Int(m, "thawAt"),
                    ColdAura = Int(m, "coldAura"),
                    WetAura = Int(m, "wetAura"),
                    Wet = Int(m, "wet"),
                    Heat = Int(m, "heat"),
                    Health = Int(m, "health"),
                });
            }

            return list;
        }

        public static ElementsTuning Tuning(string json)
        {
            var t = Object(Parse(json), "glue.json");
            Known(t, TuningKeys, "glue.json");
            var tuning = new ElementsTuning
            {
                GiUnitsPerMeter = Float(t, "giUnitsPerMeter", 1f),
                HeatStamp = Stamp(t, "heatStamp"),
                ColdStamp = Stamp(t, "coldStamp"),
                WetStamp = Stamp(t, "wetStamp"),
                ShockStamp = Stamp(t, "shockStamp"),
                ChargePerShockGain = Int(t, "chargePerShockGain"),
                ConductReach = Float(t, "conductReach"),
                DownwindSeconds = Float(t, "downwindSeconds"),
                UpdraftSpeed = Float(t, "updraftSpeed"),
                UpdraftHeight = Float(t, "updraftHeight"),
                UpdraftHalfWidth = Float(t, "updraftHalfWidth"),
                UpdraftDrag = Float(t, "updraftDrag"),
                FrozenFriction = Float(t, "frozenFriction"),
                CharredFriction = Float(t, "charredFriction"),
                HistoryFrames = Int(t, "historyFrames"),
            };
            if (Field(t, "heatSpread") != null)
            {
                var h = Object(Field(t, "heatSpread"), "heatSpread");
                Known(h, new[] { "neighbours", "share", "decay", "windPerMps", "wetBlocks" }, "heatSpread");
                tuning.HeatSpread = new ElementsHeatSpread
                {
                    Neighbours = Int(h, "neighbours", 4),
                    Share = Float(h, "share"),
                    Decay = Float(h, "decay"),
                    WindPerMps = Float(h, "windPerMps"),
                    WetBlocks = Int(h, "wetBlocks"),
                };
            }

            foreach (object item in Array(t, "verbs", "glue.json"))
            {
                var v = Object(item, "verb");
                Known(v, new[] { "name", "channel", "maxAmount" }, "verb");
                tuning.Verbs.Add(new ElementsVerb { Name = Text(v, "name"), Channel = Text(v, "channel"), MaxAmount = Int(v, "maxAmount") });
            }

            return tuning;
        }

        public static ElementsScene Scene(string json)
        {
            var s = Object(Parse(json), "scene.json");
            Known(s, SceneKeys, "scene.json");
            var g = Object(Field(s, "grid") ?? throw new FormatException("scene.json needs a grid"), "grid");
            Known(g, new[] { "power", "x", "z", "size" }, "grid");
            var scene = new ElementsScene
            {
                GridPower = Int(g, "power"),
                GridX = Float(g, "x"),
                GridZ = Float(g, "z"),
                GridSize = Float(g, "size"),
                GroundHalfSize = Float(s, "groundHalfSize"),
                Gravity = Vec(s, "gravity"),
            };
            if (Field(s, "fields") != null)
            {
                foreach (object item in Array(s, "fields", "scene.json"))
                {
                    var f = Object(item, "field");
                    Known(f, new[] { "name", "group", "material", "from", "count", "step", "y", "half", "body", "solid", "mass" }, "field");
                    var from = Numbers(f, "from", 2);
                    var count = Numbers(f, "count", 2);
                    int columns = FieldCount(count[0]);
                    int rows = FieldCount(count[1]);
                    float step = Float(f, "step");
                    for (int z = 0; z < rows; z++)
                        for (int x = 0; x < columns; x++)
                            scene.Things.Add(new ElementsThing
                            {
                                Name = Text(f, "name") + "." + x.ToString(CultureInfo.InvariantCulture) + "." + z.ToString(CultureInfo.InvariantCulture),
                                Group = Text(f, "group"),
                                Material = Text(f, "material"),
                                Position = new V3((float)from[0] + x * step, Float(f, "y"), (float)from[1] + z * step),
                                HalfSize = Vec(f, "half"),
                                Body = Body(f),
                                Solid = Bool(f, "solid"),
                                Mass = Float(f, "mass", 1f),
                            });
                }
            }

            if (Field(s, "things") != null)
            {
                foreach (object item in Array(s, "things", "scene.json"))
                {
                    var t = Object(item, "thing");
                    Known(t, new[] { "name", "group", "material", "at", "half", "body", "solid", "mass" }, "thing");
                    scene.Things.Add(new ElementsThing
                    {
                        Name = Text(t, "name"),
                        Group = Text(t, "group"),
                        Material = Text(t, "material"),
                        Position = Vec(t, "at"),
                        HalfSize = Vec(t, "half"),
                        Body = Body(t),
                        Solid = Bool(t, "solid"),
                        Mass = Float(t, "mass", 1f),
                    });
                }
            }

            if (Field(s, "wind") != null)
            {
                foreach (object item in Array(s, "wind", "scene.json"))
                {
                    var w = Object(item, "wind");
                    Known(w, new[] { "min", "max", "velocity", "drag" }, "wind");
                    scene.Wind.Add(new WindVolume { Region = new Aabb(Vec(w, "min"), Vec(w, "max")), Velocity = Vec(w, "velocity"), Drag = Float(w, "drag"), Filter = Filter.Default });
                }
            }

            if (Field(s, "water") != null)
            {
                foreach (object item in Array(s, "water", "scene.json"))
                {
                    var w = Object(item, "water");
                    Known(w, new[] { "min", "max", "surface", "density", "linearDrag", "angularDrag", "current" }, "water");
                    scene.Water.Add(new WaterVolume
                    {
                        Region = new Aabb(Vec(w, "min"), Vec(w, "max")),
                        Up = new V3(0f, 1f, 0f),
                        Surface = Float(w, "surface"),
                        Density = Float(w, "density"),
                        LinearDrag = Float(w, "linearDrag"),
                        AngularDrag = Float(w, "angularDrag"),
                        Current = Vec(w, "current"),
                        Filter = Filter.Default,
                    });
                }
            }

            if (Field(s, "script") != null)
            {
                foreach (object item in Array(s, "script", "scene.json"))
                {
                    var c = Object(item, "script");
                    Known(c, new[] { "frame", "verb", "target", "amount" }, "script");
                    scene.Script.Add(new ElementsCommand { Frame = Int(c, "frame"), Verb = Text(c, "verb"), Target = Text(c, "target"), Amount = Int(c, "amount") });
                }
            }

            return scene;
        }

        public static object Parse(string json)
        {
            var reader = new Reader(json);
            object value = reader.Value();
            reader.End();
            return value;
        }

        static Dictionary<string, object> Object(object value, string where) =>
            value as Dictionary<string, object> ?? throw new FormatException(where + " must be an object");

        static object Field(Dictionary<string, object> o, string name) => o.TryGetValue(name, out object v) ? v : null;

        static List<object> Array(Dictionary<string, object> o, string name, string where) =>
            Field(o, name) as List<object> ?? throw new FormatException(where + " needs an array named " + name);

        static void Known(Dictionary<string, object> o, string[] keys, string where)
        {
            foreach (string key in o.Keys)
                if (System.Array.IndexOf(keys, key) < 0) throw new FormatException(where + " has an unknown key " + key);
        }

        static string Text(Dictionary<string, object> o, string name) =>
            Field(o, name) as string ?? throw new FormatException("missing text " + name);

        static int Int(Dictionary<string, object> o, string name, int fallback = 0)
        {
            object v = Field(o, name);
            if (v == null) return fallback;
            if (!(v is double d) || d != Math.Floor(d) || d < int.MinValue || d > int.MaxValue) throw new FormatException(name + " must be a whole number");
            return (int)d;
        }

        static float Float(Dictionary<string, object> o, string name, float fallback = 0f)
        {
            object v = Field(o, name);
            if (v == null) return fallback;
            return v is double d ? (float)d : throw new FormatException(name + " must be a number");
        }

        static bool Bool(Dictionary<string, object> o, string name)
        {
            object v = Field(o, name);
            if (v == null) return false;
            return v is bool b ? b : throw new FormatException(name + " must be true or false");
        }

        static double[] Numbers(Dictionary<string, object> o, string name, int count)
        {
            if (!(Field(o, name) is List<object> list) || list.Count != count) throw new FormatException(name + " must be " + count + " numbers");
            var result = new double[count];
            for (int i = 0; i < count; i++) result[i] = list[i] is double d ? d : throw new FormatException(name + " must be numbers");
            return result;
        }

        static int FieldCount(double value)
        {
            if (value < 0 || value > int.MaxValue || value != Math.Floor(value))
                throw new FormatException("field count must be nonnegative whole numbers within Int32 range");
            return (int)value;
        }

        static V3 Vec(Dictionary<string, object> o, string name)
        {
            if (Field(o, name) == null) return default;
            double[] v = Numbers(o, name, 3);
            return new V3((float)v[0], (float)v[1], (float)v[2]);
        }

        static ElementsStamp Stamp(Dictionary<string, object> o, string name)
        {
            var s = Object(Field(o, name) ?? throw new FormatException("glue.json needs " + name), name);
            Known(s, new[] { "radius", "value", "per" }, name);
            return new ElementsStamp { Radius = Int(s, "radius"), Value = Int(s, "value"), Per = Int(s, "per", 1) };
        }

        static ElementsBody Body(Dictionary<string, object> o)
        {
            object b = Field(o, "body");
            if (b == null) return ElementsBody.Static;
            string text = b as string;
            if (text == "dynamic") return ElementsBody.Dynamic;
            if (text == "static") return ElementsBody.Static;
            throw new FormatException("body must be static or dynamic");
        }

        sealed class Reader
        {
            readonly string text;
            int at;

            public Reader(string text) { this.text = text; }

            public void End()
            {
                Skip();
                if (at != text.Length) throw Error("text after the end");
            }

            public object Value()
            {
                Skip();
                if (at >= text.Length) throw Error("the text ended early");
                char c = text[at];
                if (c == '{') return ObjectValue();
                if (c == '[') return ArrayValue();
                if (c == '"') return StringValue();
                if (c == 't') { Word("true"); return true; }
                if (c == 'f') { Word("false"); return false; }
                if (c == 'n') { Word("null"); return null; }
                return NumberValue();
            }

            Dictionary<string, object> ObjectValue()
            {
                var o = new Dictionary<string, object>();
                at++;
                Skip();
                if (Peek('}')) { at++; return o; }
                while (true)
                {
                    Skip();
                    if (!Peek('"')) throw Error("a key must be text");
                    string key = StringValue();
                    Skip();
                    Expect(':');
                    if (o.ContainsKey(key)) throw Error("the key " + key + " appears twice");
                    o[key] = Value();
                    Skip();
                    if (Peek(',')) { at++; continue; }
                    Expect('}');
                    return o;
                }
            }

            List<object> ArrayValue()
            {
                var list = new List<object>();
                at++;
                Skip();
                if (Peek(']')) { at++; return list; }
                while (true)
                {
                    list.Add(Value());
                    Skip();
                    if (Peek(',')) { at++; continue; }
                    Expect(']');
                    return list;
                }
            }

            string StringValue()
            {
                at++;
                var sb = new StringBuilder();
                while (true)
                {
                    if (at >= text.Length) throw Error("text is not closed");
                    char c = text[at++];
                    if (c == '"') return sb.ToString();
                    if (c != '\\') { sb.Append(c); continue; }
                    if (at >= text.Length) throw Error("text is not closed");
                    char e = text[at++];
                    switch (e)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            if (at + 4 > text.Length) throw Error("a short \\u escape");
                            sb.Append((char)int.Parse(text.Substring(at, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                            at += 4;
                            break;
                        default: throw Error("an unknown escape");
                    }
                }
            }

            double NumberValue()
            {
                int start = at;
                while (at < text.Length && "+-0123456789.eE".IndexOf(text[at]) >= 0) at++;
                if (start == at) throw Error("a value was expected");
                if (!double.TryParse(text.Substring(start, at - start), NumberStyles.Float, CultureInfo.InvariantCulture, out double d)) throw Error("a bad number");
                return d;
            }

            void Word(string word)
            {
                if (at + word.Length > text.Length || string.CompareOrdinal(text, at, word, 0, word.Length) != 0) throw Error("a value was expected");
                at += word.Length;
            }

            void Skip()
            {
                while (at < text.Length)
                {
                    char c = text[at];
                    if (c == ' ' || c == '\t' || c == '\n' || c == '\r') { at++; continue; }
                    break;
                }
            }

            bool Peek(char c) => at < text.Length && text[at] == c;

            void Expect(char c)
            {
                if (!Peek(c)) throw Error("'" + c + "' was expected");
                at++;
            }

            FormatException Error(string what)
            {
                int line = 1;
                for (int i = 0; i < at && i < text.Length; i++) if (text[i] == '\n') line++;
                return new FormatException("json line " + line + ": " + what);
            }
        }
    }
}
