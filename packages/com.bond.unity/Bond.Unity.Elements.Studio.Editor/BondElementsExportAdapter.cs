using Bond.Unity.Elements.Editor;
using Studio.Authoring;

namespace Bond.Studio.Editor
{
    public sealed class BondElementsExportAdapter : IJsonExport
    {
        public string Id => "com.bond.unity.elements";
        public string DisplayName => "Bond Elements Stage";
        public bool CanExport => BondElementsExport.CanExport;
        public void Write(string directory) => BondElementsExport.Write(directory);
    }
}
