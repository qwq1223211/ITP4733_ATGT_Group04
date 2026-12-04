using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static partial class ModernWorkshop
{
    const string BayNoticeArt=Root+"/Textures/Shop/WorkshopBayNotice.png";
    const string BayNoticeName="Ashford bay enamel sign";

    [MenuItem("Tools/CarRepair/Apply Ashford Bay Finish")]
    public static void ApplyAshfordBayFinish()
    {
        var path=AssetDatabase.GUIDToAssetPath(ShellGuid);
        var shell=PrefabUtility.LoadPrefabContents(path);
        try
        {
            ApplyAshfordBayFinish(shell.transform);
            PrefabUtility.SaveAsPrefabAsset(shell,path,out bool saved);
            if(!saved) throw new IOException("Could not save the workshop bay.");
        }
        finally { PrefabUtility.UnloadPrefabContents(shell); }
        AssetDatabase.SaveAssets();
        if(Application.isBatchMode) EditorApplication.Exit(0);
    }

    static void ApplyAshfordBayFinish(Transform root)
    {
        // Warm painted plaster and a desaturated enamel wall base use the existing baked draw.
        var plaster=new Color32(224,207,178,255);
        var basecoat=new Color32(64,91,84,255);
        var steel=new Color32(111,121,122,255);
        SetBayColor(Finish("Ivory wall panels","D8DAD6"),plaster);
        SetBayColor(Finish("Wall base","758083"),basecoat);
        SetBayColor(Finish("Galvanised frame","768084",.55f,.39f),steel);
        var walls=root.Find("00_Architecture/Combined Workshop 00_Architecture");
        if(walls && walls.GetComponent<MeshRenderer>().sharedMaterial.GetTexture("_BaseMap") is Texture2D swatches)
        {
            var colors=swatches.GetPixels32();
            bool changed=false;
            for(int i=0;i<colors.Length;i++)
            {
                Color32 old=colors[i];
                if(SwatchMatches(old,216,218,214)) colors[i]=plaster;
                if(SwatchMatches(old,117,128,131)) colors[i]=basecoat;
                if(SwatchMatches(old,118,128,132)) colors[i]=steel;
                changed|=!colors[i].Equals(old);
            }
            if(changed)
            {
                swatches.SetPixels32(colors);
                swatches.Apply(false);
                EditorUtility.SetDirty(swatches);
            }
        }
        var lamps=root.Find("02_Lighting");
        var nose=lamps.Find("Task light 1").GetComponent<Light>();
        var flank=lamps.Find("Task light 2").GetComponent<Light>();
        nose.color=new Color32(255,243,221,255);
        flank.color=new Color32(236,247,255,255);
        var art=AssetDatabase.LoadAssetAtPath<Texture2D>(BayNoticeArt);
        if(!art) throw new FileNotFoundException("Missing Ashford bay notice artwork.",BayNoticeArt);
        var dress=root.Find("06_Dress");
        var sign=dress.Find(BayNoticeName)?.gameObject;
        if(!sign)
        {
            sign=GameObject.CreatePrimitive(PrimitiveType.Quad);
            sign.name=BayNoticeName;
            sign.transform.SetParent(dress,false);
            Object.DestroyImmediate(sign.GetComponent<Collider>());
        }
        // On the lower back wall, not in the approaches to the lift or to the workbench.
        sign.transform.localPosition=V(.88f,1.61f,5.988f);
        sign.transform.localRotation=Quaternion.identity;
        sign.transform.localScale=V(1.36f,.68f,1f);
        var enamel=Finish("Ashford bay enamel","FFFFFF",.015f,.35f);
        enamel.SetTexture("_BaseMap",art);
        EditorUtility.SetDirty(enamel);
        var panel=sign.GetComponent<MeshRenderer>();
        panel.sharedMaterial=enamel;
        panel.shadowCastingMode=ShadowCastingMode.Off;
        panel.receiveShadows=false;
        GameObjectUtility.SetStaticEditorFlags(sign,StaticEditorFlags.BatchingStatic);
    }

    static bool SwatchMatches(Color32 value,byte r,byte g,byte b) =>
        value.r==r && value.g==g && value.b==b && value.a==255;

    static void SetBayColor(Material material,Color color)
    {
        material.SetColor("_BaseColor",color);
        material.SetColor("_Color",color);
        EditorUtility.SetDirty(material);
    }
}
