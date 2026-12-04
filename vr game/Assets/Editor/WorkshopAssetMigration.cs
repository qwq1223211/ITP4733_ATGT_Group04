using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
public static class WorkshopAssetMigration {
    static void Move(string from,string to)
    {
        if (!AssetDatabase.IsValidFolder(from) && AssetDatabase.LoadMainAssetAtPath(from)==null) return;
        Directory.CreateDirectory(Path.GetDirectoryName(to));
        AssetDatabase.Refresh();
        string error=AssetDatabase.MoveAsset(from,to);
        if(error!="") throw new IOException(error);
    }
    [MenuItem("Tools/CarRepair/Migrate Existing Workshop Assets", true)]
    static bool HasLegacyWorkshop() => AssetDatabase.IsValidFolder("Assets/Prefabs/Shop");

    [MenuItem("Tools/CarRepair/Migrate Existing Workshop Assets")]
    public static void Migrate()
    {
        if (!HasLegacyWorkshop()) return;
        Move("Assets/Materials/Shop","Assets/CarRepair/Materials/Shop");
        Move("Assets/Textures/Shop","Assets/CarRepair/Textures/Shop");
        Move("Assets/Prefabs/Shop","Assets/CarRepair/Prefabs/Shop");
        foreach(string name in new[]{"ShopShellBuilder","ShopDressBuilder","ShopPropsBuilder","ShopExpander","ShopLayout","ShopArchDumper","ShopPreviewRenderer","ShopViewFramer"})
            Move("Assets/Editor/"+name+".cs","Assets/CarRepair/Editor/"+name+".cs");
        var scene=EditorSceneManager.OpenScene("Assets/Scenes/VR game.unity");
        if(GameObject.Find("ShopRoot")==null || !PrefabUtility.IsPartOfPrefabInstance(GameObject.Find("ShopRoot"))) throw new Exception("Lost baseline instance after migration");
        var xri=AssetDatabase.LoadMainAssetAtPath("Assets/XRI/Settings/Resources/XRDeviceSimulatorSettings.asset");
        var sim=new SerializedObject(xri);
        sim.FindProperty("m_AutomaticallyInstantiateSimulatorPrefab").boolValue=true;
        sim.FindProperty("m_AutomaticallyInstantiateInEditorOnly").boolValue=true;
        sim.FindProperty("m_SimulatorPrefab").objectReferenceValue=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Samples/XR Interaction Toolkit/3.1.2/XR Device Simulator/XRInteractionSimulator/XR Interaction Simulator.prefab");
        sim.ApplyModifiedPropertiesWithoutUndo();
        AssetDatabase.SaveAssets();
    }

}