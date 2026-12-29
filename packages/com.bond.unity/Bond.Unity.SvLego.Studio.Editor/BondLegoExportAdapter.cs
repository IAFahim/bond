using Bond.Unity.SvLego.Editor;
using Studio.Authoring;

namespace Bond.Studio.Editor
{
    public sealed class BondLegoExportAdapter : IJsonExport
    {
        public string Id => "com.bond.unity.lego-world";
        public string DisplayName => "Bond Lego World";
        public bool CanExport => BondLegoExport.CanExport;
        public void Write(string directory) => BondLegoExport.Write(directory);
    }

    public sealed class BondArmedExportAdapter : IJsonExport
    {
        public string Id => "com.bond.unity.armed-rules";
        public string DisplayName => "Bond Armed Rules";
        public bool CanExport => BondArmedExport.CanExport;
        public void Write(string directory) => BondArmedExport.Write(directory);
    }
}
