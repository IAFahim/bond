#if NET
using System.IO;

namespace Bond.Elements
{
    public static class ElementsFiles
    {
        public static ElementsSession Open(string packDirectory, string sceneFile = "scene.json")
        {
            string law = File.ReadAllText(Path.Combine(packDirectory, "elements.sv.json"));
            var materials = ElementsJson.Materials(File.ReadAllText(Path.Combine(packDirectory, "materials.json")));
            var tuning = ElementsJson.Tuning(File.ReadAllText(Path.Combine(packDirectory, "glue.json")));
            var scene = ElementsJson.Scene(File.ReadAllText(Path.Combine(packDirectory, sceneFile)));
            return new ElementsSession(law, materials, tuning, scene);
        }
    }
}
#endif
