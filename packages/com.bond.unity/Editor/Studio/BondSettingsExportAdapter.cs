using Bond.Unity.Editor;
using Studio.Authoring;

namespace Bond.Studio.Editor
{
    public sealed class BondSettingsExportAdapter : IJsonExport
    {
        public string Id => "com.bond.unity.playground";
        public string DisplayName => "Bond Playground";
        public bool CanExport => BondSettingsExport.CanExport;
        public void Write(string directory) => BondSettingsExport.Write(directory);
    }
}
