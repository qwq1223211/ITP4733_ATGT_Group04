using UnityEditor;

public static class ShopExpander
{
    [MenuItem("Tools/CarRepair/Expand Shop 16x12")]
    public static void Expand() => ModernWorkshop.Rebuild();
}
