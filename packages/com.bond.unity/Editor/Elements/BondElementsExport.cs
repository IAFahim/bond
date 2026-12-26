using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Bond.Elements;
using Bond.Unity.Editor;
using UnityEditor;
using UnityEngine;

namespace Bond.Unity.Elements.Editor
{
    public static class BondElementsExport
    {
        static BondElementsStage Selected => BondSettingsExport.SelectedComponent<BondElementsStage>();
        public static bool CanExport => !EditorApplication.isPlayingOrWillChangePlaymode && Selected != null;

        public static void Write(string directory) =>
            BondSettingsExport.Publish(directory, "stage.json", Stage(Selected));

        [MenuItem("CONTEXT/BondElementsStage/Export Bond JSON...")]
        static void Export(MenuCommand command)
        {
            var stage = (BondElementsStage)command.context;
            BondSettingsExport.ChooseFile("stage", () => Stage(stage));
        }

        public static string Stage(BondElementsStage stage)
        {
            if (stage == null || EditorApplication.isPlayingOrWillChangePlaymode || stage.Session != null)
                throw new ArgumentException("Select an Elements Stage in Edit mode to export its starting positions.");
            if (!stage.Law || !stage.Materials || !stage.World || !stage.Tuning || !stage.Presentation)
                throw new ArgumentException("Assign Law, Materials, Tuning, World and Presentation on the Elements Stage.");
            if (stage.Things == null || stage.Things.Count == 0 || stage.Things.Any(t => !t || !t.Body))
                throw new ArgumentException("Assign at least one thing and a body renderer for every thing.");
            if (stage.Materials.Rows == null || stage.Materials.Rows.Any(r => r == null) ||
                stage.Tuning.Verbs == null || stage.Tuning.Verbs.Any(v => v == null) ||
                stage.World.Script == null || stage.World.Script.Any(c => c == null) ||
                stage.World.Wind == null || stage.World.Wind.Any(w => w == null) ||
                stage.World.Water == null || stage.World.Water.Any(w => w == null))
                throw new ArgumentException("Repair missing material, verb, script, wind or water entries.");
            foreach (var wind in stage.World.Wind)
                if (!Box(wind.Min, wind.Max) || wind.Drag < 0)
                    throw new ArgumentException("Check wind bounds and nonnegative drag.");
            foreach (var water in stage.World.Water)
                if (!Box(water.Min, water.Max) || water.Density < 0 || water.LinearDrag < 0 || water.AngularDrag < 0)
                    throw new ArgumentException("Check water bounds, density and drag.");
            var materials = stage.Materials.ToMaterials();
            var tuning = stage.Tuning.ToTuning();
            var scene = stage.BuildScene();
            var look = stage.Presentation;
            if (look.FlickerFrames < 1 || look.OverlayFull < 1 || look.WetShade < 0 || look.WetShade > 1 ||
                look.IceMix < 0 || look.IceMix > 1 || look.FlameLow < 0 || look.FlameLow > 1 || look.FlameHigh < 0 || look.FlameHigh > 1)
                throw new ArgumentException("Use positive Flicker Frames and Overlay Full and keep shade and mix values between 0 and 1.");
            Validate(stage.Law.text, materials, tuning, scene);

            var layout = new
            {
                grid = new { power = scene.GridPower, x = scene.GridX, z = scene.GridZ, size = scene.GridSize },
                scene.GroundHalfSize, gravity = Vec(scene.Gravity),
                things = scene.Things.Select(t => new
                {
                    t.Name, group = t.Group ?? "", t.Material, at = Vec(t.Position), half = Vec(t.HalfSize),
                    body = t.Body == ElementsBody.Dynamic ? "dynamic" : "static", t.Solid, t.Mass
                }),
                wind = stage.World.Wind.Select(w => new { min = Vec(w.Min), max = Vec(w.Max), velocity = Vec(w.Velocity), w.Drag }),
                water = stage.World.Water.Select(w => new
                {
                    min = Vec(w.Min), max = Vec(w.Max), w.Surface, w.Density, w.LinearDrag, w.AngularDrag, current = Vec(w.Current)
                }),
                scene.Script
            };
            return BondSettingsExport.Json(new
            {
                version = 1,
                lawSha256 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(stage.Law.text))),
                materials = new { materials },
                glue = tuning,
                scene = layout,
                appearance = new
                {
                    flame = Tint(look.Flame), ice = Tint(look.Ice), spark = Tint(look.Spark), ash = Tint(look.Ash), look.WetShade,
                    look.IceMix, look.FlameLow, look.FlameHigh, look.FlickerFrames, hot = Tint(look.Hot),
                    cold = Tint(look.Cold), look.OverlayFull, look.OverlayHeight,
                    overlay = stage.HeatOverlay != null,
                    palette = stage.Materials.Rows.Select(m => new { m.Name, look = Tint(m.Look) })
                }
            });
        }

        static object Tint(Color c) => new { c.r, c.g, c.b, c.a };
        static float[] Vec(Vector3 v) => new[] { v.x, v.y, v.z };
        static float[] Vec(Py.V3 v) => new[] { v.x, v.y, v.z };

        static bool Box(Vector3 min, Vector3 max) => min.x < max.x && min.y < max.y && min.z < max.z;

        static void Validate(string law, List<ElementsMaterial> materials, ElementsTuning tuning, ElementsScene scene)
        {
            if (string.IsNullOrWhiteSpace(law)) throw new ArgumentException("Assign a nonempty Elements law.");
            if (scene.GridPower < 5 || scene.GridPower > 14 || scene.GridSize < 1 || scene.GroundHalfSize < 0)
                throw new ArgumentException("Use grid power 5 to 14, size at least 1 and nonnegative ground half-size.");
            if (tuning.GiUnitsPerMeter < 0.25f || tuning.ConductReach < 0 || tuning.ChargePerShockGain < 1 ||
                tuning.HistoryFrames < 0 || tuning.HistoryFrames > BondConfig.Default.KeepBack)
                throw new ArgumentException("Check Gi scale, conduction reach, charge per shock and history in Tuning.");
            foreach (var stamp in new[] { tuning.HeatStamp, tuning.ColdStamp, tuning.WetStamp, tuning.ShockStamp })
                if (stamp.Radius < 0 || stamp.Radius > 128 || stamp.Radius > 0 && (stamp.Value < 1 || stamp.Value > 127 || stamp.Per < 1))
                    throw new ArgumentException("Use stamp radius 0 to 128, value 1 to 127 and positive Per for enabled stamps.");
            var spread = tuning.HeatSpread;
            if (spread != null && (spread.Neighbours != 4 && spread.Neighbours != 8 || spread.Share < 0 || spread.Share > 0.25f ||
                spread.Decay < 0 || spread.Decay > 1 || spread.WindPerMps < 0 || spread.WindPerMps > 0.2f || spread.WetBlocks < 0))
                throw new ArgumentException("Check Heat Spread shares, decay, wind and wet blocks. Choose 4 or 8 neighbours.");
            ElementsSession.ValidateHeatSpread(tuning, scene);
            if (tuning.DownwindSeconds < 0 || tuning.UpdraftSpeed < 0 || tuning.UpdraftHeight < 0 || tuning.UpdraftHalfWidth < 0 ||
                tuning.UpdraftDrag < 0 || tuning.FrozenFriction < 0 || tuning.FrozenFriction > 1 ||
                tuning.CharredFriction < 0 || tuning.CharredFriction > 1)
                throw new ArgumentException("Use nonnegative wind settings and friction between zero and one.");

            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var material in materials)
            {
                if (string.IsNullOrWhiteSpace(material.Name) || !names.Add(material.Name))
                    throw new ArgumentException("Give each material a unique name: " + material.Name);
                if (material.Health < 0 || material.Wet < 0 || material.Wet > 1000 || material.Fuel < 0 ||
                    (uint)material.Burns > 1 || (uint)material.Conducts > 1 || (uint)material.Freezes > 1 ||
                    (uint)material.FlameHeat > 16 || (uint)material.HeatRate > 16 || (uint)material.ColdAura > 16 || (uint)material.WetAura > 16)
                    throw new ArgumentException("Check the material limits on " + material.Name);
                if (material.Freezes != 0 && material.ThawAt <= material.FreezeAt || material.Burns != 0 && material.Fuel <= 0)
                    throw new ArgumentException("Check the thaw point and fuel on " + material.Name);
            }
            foreach (var volume in scene.Water)
                if (volume.Surface < volume.Region.min.y || volume.Surface > volume.Region.max.y)
                    throw new ArgumentException("Set the water surface within its bounds.");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var thing in scene.Things)
            {
                if (string.IsNullOrWhiteSpace(thing.Name) || !ids.Add(thing.Name))
                    throw new ArgumentException("Give each thing a unique Scene ID: " + thing.Name);
                if (!names.Contains(thing.Material))
                    throw new ArgumentException($"Assign a known material to '{thing.Name}'.");
                if (thing.Mass < 0.01f || thing.HalfSize.x <= 0 || thing.HalfSize.y <= 0 || thing.HalfSize.z <= 0)
                    throw new ArgumentException($"Use positive scale and a mass of at least 0.01 kg for '{thing.Name}'.");
            }
            using var pack = ElementsPack.Compose(law, materials).Compile();
            var verbs = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var verb in tuning.Verbs)
            {
                if (string.IsNullOrWhiteSpace(verb.Name) || !verbs.TryAdd(verb.Name, verb.MaxAmount) || verb.MaxAmount < 1)
                    throw new ArgumentException("Give each script verb a unique name and a positive maximum: " + verb.Name);
                if (string.IsNullOrWhiteSpace(verb.Channel))
                    throw new ArgumentException("Assign a channel for " + verb.Name);
                pack.Channel(verb.Channel);
            }
            foreach (var step in scene.Script)
            {
                if (step.Target == null || !ids.Contains(step.Target))
                    throw new ArgumentException("Unknown script target: " + step.Target);
                if (step.Frame < 0 || step.Verb == null || !verbs.TryGetValue(step.Verb, out int limit) || step.Amount < 1 || step.Amount > limit)
                    throw new ArgumentException($"Check frame, verb and amount for '{step.Verb}' on '{step.Target}'.");
            }
        }
    }
}
