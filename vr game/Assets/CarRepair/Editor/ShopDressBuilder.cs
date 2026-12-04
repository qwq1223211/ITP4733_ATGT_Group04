using UnityEditor;

public static class ShopDressBuilder
{
    [MenuItem("Tools/CarRepair/Build Shop Dress")]
    public static void Build() => ModernWorkshop.Rebuild();
}
