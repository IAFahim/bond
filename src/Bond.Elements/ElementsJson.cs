#if NET
using System;
using System.Collections.Generic;
using System.Text.Json;
using Py;

namespace Bond.Elements
{
    public static class ElementsJson
    {
        static readonly string[] MaterialKeys = { "name", "burns", "igniteAt", "fuel", "flameHeat", "heatRate", "conducts", "freezes", "freezeAt", "thawAt", "coldAura", "wetAura", "wet", "heat", "health" };
        static readonly string[] TuningKeys = { "giUnitsPerMeter", "heatStamp", "coldStamp", "wetStamp", "shockStamp", "chargePerShockGain", "conductReach", "downwindSeconds", "updraftSpeed", "updraftHeight", "updraftHalfWidth", "updraftDrag", "frozenFriction", "charredFriction", "historyFrames", "verbs" };
        static readonly string[] SceneKeys = { "grid", "groundHalfSize", "gravity", "things", "fields", "wind", "water", "script" };

        public static List<ElementsMaterial> Materials(string json)
        {
            using JsonDocument doc = Parse(json);
            var list = new List<ElementsMaterial>();
            foreach (JsonElement m in Array(doc.RootElement, "materials", "materials.json"))
            {
                Known(m, MaterialKeys, "material");
                list.Add(new ElementsMaterial
                {
                    Name = Text(m, "name"),
                    Burns = Int(m, "burns"),
                    IgniteAt = Int(m, "igniteAt"),
                    Fuel = Int(m, "fuel"),
                    FlameHeat = Int(m, "flameHeat"),
                    HeatRate = Int(m, "heatRate"),
                    Conducts = Int(m, "conducts"),
                    Freezes = Int(m, "freezes"),
                    FreezeAt = Int(m, "freezeAt"),
                    ThawAt = Int(m, "thawAt"),
                    ColdAura = Int(m, "coldAura"),
                    WetAura = Int(m, "wetAura"),
                    Wet = Int(m, "wet"),
                    Heat = Int(m, "heat"),
                    Health = Int(m, "health", 100),
                });
            }

            return list;
        }

        public static ElementsTuning Tuning(string json)
        {
            using JsonDocument doc = Parse(json);
            JsonElement t = doc.RootElement;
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
            foreach (JsonElement v in Array(t, "verbs", "glue.json"))
            {
                Known(v, new[] { "name", "channel", "maxAmount" }, "verb");
                tuning.Verbs.Add(new ElementsVerb { Name = Text(v, "name"), Channel = Text(v, "channel"), MaxAmount = Int(v, "maxAmount") });
            }

            return tuning;
        }

        public static ElementsScene Scene(string json)
        {
            using JsonDocument doc = Parse(json);
            JsonElement s = doc.RootElement;
            Known(s, SceneKeys, "scene.json");
            JsonElement g = s.GetProperty("grid");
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
            if (s.TryGetProperty("fields", out JsonElement fields))
            {
                foreach (JsonElement f in fields.EnumerateArray())
                {
                    Known(f, new[] { "name", "group", "material", "from", "count", "step", "y", "half", "body", "solid", "mass" }, "field");
                    JsonElement from = f.GetProperty("from"), count = f.GetProperty("count");
                    float step = Float(f, "step");
                    int nx = count[0].GetInt32(), nz = count[1].GetInt32();
                    for (int z = 0; z < nz; z++)
                        for (int x = 0; x < nx; x++)
                            scene.Things.Add(new ElementsThing
                            {
                                Name = Text(f, "name") + "." + x + "." + z,
                                Group = Text(f, "group"),
                                Material = Text(f, "material"),
                                Position = new V3(from[0].GetSingle() + x * step, Float(f, "y"), from[1].GetSingle() + z * step),
                                HalfSize = Vec(f, "half"),
                                Body = Body(f),
                                Solid = Bool(f, "solid"),
                                Mass = Float(f, "mass", 1f),
                            });
                }
            }

            if (s.TryGetProperty("things", out JsonElement things))
            {
                foreach (JsonElement t in things.EnumerateArray())
                {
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

            if (s.TryGetProperty("wind", out JsonElement wind))
            {
                foreach (JsonElement w in wind.EnumerateArray())
                {
                    Known(w, new[] { "min", "max", "velocity", "drag" }, "wind");
                    scene.Wind.Add(new WindVolume { Region = new Aabb(Vec(w, "min"), Vec(w, "max")), Velocity = Vec(w, "velocity"), Drag = Float(w, "drag"), Filter = Filter.Default });
                }
            }

            if (s.TryGetProperty("water", out JsonElement water))
            {
                foreach (JsonElement w in water.EnumerateArray())
                {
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

            if (s.TryGetProperty("script", out JsonElement script))
            {
                foreach (JsonElement c in script.EnumerateArray())
                {
                    Known(c, new[] { "frame", "verb", "target", "amount" }, "script");
                    scene.Script.Add(new ElementsCommand { Frame = Int(c, "frame"), Verb = Text(c, "verb"), Target = Text(c, "target"), Amount = Int(c, "amount") });
                }
            }

            return scene;
        }

        static JsonDocument Parse(string json) => JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });

        static JsonElement.ArrayEnumerator Array(JsonElement e, string name, string where)
        {
            if (!e.TryGetProperty(name, out JsonElement a) || a.ValueKind != JsonValueKind.Array) throw new FormatException(where + " needs an array named " + name);
            return a.EnumerateArray();
        }

        static void Known(JsonElement e, string[] keys, string where)
        {
            foreach (JsonProperty p in e.EnumerateObject())
                if (System.Array.IndexOf(keys, p.Name) < 0) throw new FormatException(where + " has an unknown key " + p.Name);
        }

        static string Text(JsonElement e, string name) => e.TryGetProperty(name, out JsonElement v) ? v.GetString() : throw new FormatException("missing " + name);

        static int Int(JsonElement e, string name, int fallback = 0) => e.TryGetProperty(name, out JsonElement v) ? v.GetInt32() : fallback;

        static float Float(JsonElement e, string name, float fallback = 0f) => e.TryGetProperty(name, out JsonElement v) ? v.GetSingle() : fallback;

        static bool Bool(JsonElement e, string name) => e.TryGetProperty(name, out JsonElement v) && v.GetBoolean();

        static V3 Vec(JsonElement e, string name)
        {
            if (!e.TryGetProperty(name, out JsonElement v)) return default;
            return new V3(v[0].GetSingle(), v[1].GetSingle(), v[2].GetSingle());
        }

        static ElementsStamp Stamp(JsonElement e, string name)
        {
            JsonElement s = e.GetProperty(name);
            Known(s, new[] { "radius", "value", "per" }, name);
            return new ElementsStamp { Radius = Int(s, "radius"), Value = Int(s, "value"), Per = Int(s, "per", 1) };
        }

        static ElementsBody Body(JsonElement e) => e.TryGetProperty("body", out JsonElement b) && b.GetString() == "dynamic" ? ElementsBody.Dynamic : ElementsBody.Static;
    }
}
#endif
