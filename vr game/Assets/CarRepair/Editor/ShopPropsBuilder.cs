using UnityEditor;

public static class ShopPropsBuilder
{
    [MenuItem("Tools/CarRepair/Build Shop Props")]
    public static void Build() => ModernWorkshop.Rebuild();
}
