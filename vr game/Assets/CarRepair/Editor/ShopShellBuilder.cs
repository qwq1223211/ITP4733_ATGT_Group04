using UnityEditor;

public static class ShopShellBuilder
{
    [MenuItem("Tools/CarRepair/Rebuild Shop")]
    public static void Rebuild() => ModernWorkshop.Rebuild();
    public static void BuildShell() => ModernWorkshop.Rebuild();
}
