using System;
using System.IO;
using System.Linq;
using CarRepair.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

public static partial class ModernWorkshop
{
    [MenuItem("Tools/CarRepair/Bake stationary workshop geometry")]
    public static void BakeStationaryWorkshop()
    {
        string path=AssetDatabase.GUIDToAssetPath(ShellGuid);
        var shell=PrefabUtility.LoadPrefabContents(path);
        try
        {
            ConfigureStationaryWorkshop(shell.transform);
            PrefabUtility.SaveAsPrefabAsset(shell,path,out bool saved);
            if(!saved) throw new IOException("Could not save "+path);
        }
        finally { PrefabUtility.UnloadPrefabContents(shell); }
        AssetDatabase.SaveAssets();
    }

    static bool ActiveUnder(Transform item,Transform section)
    {
        for(var current=item;current && current!=section;current=current.parent)
            if(!current.gameObject.activeSelf) return false;
        return true;
    }

    static void ConfigureStationaryWorkshop(Transform shell)
    {
        var bay=shell.Find("05_Props/CarBay");
        foreach(string path in new[]{"Repair Task Panel","Repair target marker","Repair parts cart/Old cover tray","Repair parts cart/New cover tray"})
            if(bay.Find(path) is Transform retired && retired) retired.gameObject.SetActive(false);
        ParkLiftArms(shell.Find("05_Props/CarBay/VehicleLift"));
        foreach(string name in new[]{"00_Architecture","01_Openings","02_Lighting","03_Details","06_Dress"})
            BakeSection(shell.Find(name),name,name=="00_Architecture" || name=="01_Openings");
        var furniture=shell.Find("05_Props");
        foreach(string name in new[]{"Workbench","West stock cabinet","PartsCabinet","PartsRack","SupplyReturn","AirService","ServiceDesk","EngineStand","ScrapBin"})
            BakeSection(furniture.Find(name),name,false);
    }

    static void BakeSection(Transform section,string name,bool retainMainShadows)
    {
        if(!section || section.Find("Combined Workshop "+name)) return;
        var eligible=section.GetComponentsInChildren<MeshRenderer>(true).Where(r=>r.enabled && ActiveUnder(r.transform,section)
            && !r.GetComponentInParent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRBaseInteractable>()
            && !r.GetComponentInParent<Rigidbody>() && !r.GetComponent<Animator>()
            && r.GetComponent<MeshFilter>() && r.GetComponent<MeshFilter>().sharedMesh).ToArray();
        foreach(var r in eligible)
        {
            var b=r.bounds;
            if(name=="06_Dress" && b.max.y<.12f && b.size.magnitude<.23f && !r.GetComponent<Collider>())
            {
                r.enabled=false;
                PrefabUtility.RecordPrefabInstancePropertyModifications(r);
                Debug.Log("Removed loose floor decoration: "+r.name);
                continue;
            }
            if(!retainMainShadows || b.size.magnitude<.42f)
            {
                r.shadowCastingMode=ShadowCastingMode.Off;
                PrefabUtility.RecordPrefabInstancePropertyModifications(r);
            }
        }
        var opaque=eligible.Where(r=>r.enabled && !PreserveFurnitureRenderer(r.name)
            && r.sharedMaterials.Length==r.GetComponent<MeshFilter>().sharedMesh.subMeshCount
            && r.sharedMaterials.All(m=>m && m.renderQueue<(int)RenderQueue.Transparent)).ToArray();
        RepairOptimization.MergeWorkshopSection(section,"Workshop "+name,opaque,retainMainShadows);
        Debug.Log("Workshop stationary bake | "+name+" | "+opaque.Length+" source renderers");
    }

    // Screen graphics are supplied separately by the workshop display and must keep their original surface.
    static bool PreserveFurnitureRenderer(string name) => name.IndexOf("screen",StringComparison.OrdinalIgnoreCase)>=0;

    static void ParkLiftArms(Transform lift)
    {
        if(!lift || lift.Find("Stowed lift arms")) return;
        var previous=lift.Find("Combined Lift fixed hardware");
        if(previous)
        {
            Object.DestroyImmediate(previous.gameObject);
            // The earlier bake retained its source nodes. Recover the moving pad carrier and adjuster from them.
            foreach(var renderer in lift.GetComponentsInChildren<MeshRenderer>(true))
            {
                renderer.gameObject.SetActive(true);
                renderer.enabled=true;
                PrefabUtility.RecordPrefabInstancePropertyModifications(renderer.gameObject);
                PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
            }
        }
        bool Moving(string item)=>new[]{"Arm sleeve","Telescoping arm","Adjuster","Pad carrier","Lift pad"}
            .Any(prefix=>item.StartsWith(prefix,StringComparison.Ordinal));
        var pieces=lift.GetComponentsInChildren<MeshRenderer>(true);
        foreach(var part in pieces.Where(r=>Moving(r.name)))
        {
            var center=lift.InverseTransformPoint(part.bounds.center);
            float side=Mathf.Sign(center.x), end=Mathf.Sign(center.z);
            var pivot=new Vector3(side*1.242f,center.y,end*.082f);
            // Swing the nested sleeve and pad together, along the outside edge of the track.
            var angle=side*end*56f;
            var rotation=Quaternion.AngleAxis(angle,lift.up);
            var worldPivot=lift.TransformPoint(pivot);
            part.transform.RotateAround(worldPivot,lift.up,angle);
            PrefabUtility.RecordPrefabInstancePropertyModifications(part.transform);
        }
        new GameObject("Stowed lift arms").transform.SetParent(lift,false);
        RepairOptimization.MergeWorkshopSection(lift,"Workshop lift fixed hardware",
            pieces.Where(r=>!Moving(r.name) && !r.GetComponent<Collider>()),true);
    }
}
