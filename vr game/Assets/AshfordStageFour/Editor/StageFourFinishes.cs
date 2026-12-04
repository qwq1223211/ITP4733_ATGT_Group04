using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Profiling;
using UnityEngine.Rendering;

public static partial class StageZeroStudio
{
    const string Four="Assets/AshfordStageFour";
    const string FourName=Four+"/Ashford64-Stage4";
    [Serializable] class FourRecipe {
        public string name, family, @base, mask, normal;
        public float[] color;
        public float alpha=1,fresnelAlpha=.6f,roughness=.35f,normalScale=1,coatSmoothness=.94f;
    }
    [Serializable] class FourRecipeList { public FourRecipe[] entries; }
    [Serializable] class FourTexture {
        public string file,desktopFormat,androidFormat,role;
        public int width,height,mipCount,androidMaxSize;
        public bool srgb,readable,androidOverride;
        public long desktopMipBytes,desktopRuntimeObjectBytes,androidEstimatedMipBytes;
    }
    static long BlockBytes(int w,int h,int levels,int blockW,int blockH,int blockBytes)
    {
        long total=0;
        for (int i=0;i<levels;i++) {
            total+=(long)((w+blockW-1)/blockW)*((h+blockH-1)/blockH)*blockBytes;
            w=Math.Max(1,w/2); h=Math.Max(1,h/2);
        }
        return total;
    }

    static Texture2D FourTextureAsset(string file,string role)
    {
        if (string.IsNullOrEmpty(file)) return null;
        string path=Four+"/Textures/"+file;
        var imp=AssetImporter.GetAtPath(path) as TextureImporter;
        if (!imp) throw new FileNotFoundException(path);
        var normal=role=="normal"; var srgb=role=="base";
        var kind=normal?TextureImporterType.NormalMap:TextureImporterType.Default;
        // The cabin and engine colour sheets include instrument numerals and service legends.
        bool fine=srgb && (file.StartsWith("Cabin")||file.StartsWith("Engine")||file.StartsWith("Optics"));
        var format=fine?TextureImporterFormat.ASTC_4x4:TextureImporterFormat.ASTC_6x6;
        var android=imp.GetPlatformTextureSettings("Android");
        bool alphaInput=role=="mask" || file.StartsWith("Optics");
        var alpha=alphaInput?TextureImporterAlphaSource.FromInput:TextureImporterAlphaSource.None;
        if (imp.textureType!=kind || imp.sRGBTexture!=srgb || imp.isReadable || !imp.mipmapEnabled ||
            imp.wrapMode!=TextureWrapMode.Clamp || imp.filterMode!=FilterMode.Trilinear || imp.anisoLevel!=4 ||
            imp.alphaSource!=alpha || imp.npotScale!=TextureImporterNPOTScale.None ||
            !android.overridden || android.format!=format || android.maxTextureSize!=2048) {
            imp.textureType=kind; imp.sRGBTexture=srgb; imp.isReadable=false; imp.mipmapEnabled=true;
            imp.wrapMode=TextureWrapMode.Clamp; imp.filterMode=FilterMode.Trilinear; imp.anisoLevel=4;
            imp.alphaSource=alpha; imp.alphaIsTransparency=false;imp.npotScale=TextureImporterNPOTScale.None;
            android.name="Android"; android.overridden=true; android.format=format;
            android.maxTextureSize=2048; android.compressionQuality=80; imp.SetPlatformTextureSettings(android);
            imp.SaveAndReimport();
        }
        var t=AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if (!fourReport.textures.Any(x=>x.file==file)) {
            var fmt=t.graphicsFormat;
            fourReport.textures.Add(new FourTexture {
                file=file,role=role,width=t.width,height=t.height,mipCount=t.mipmapCount,readable=imp.isReadable,srgb=imp.sRGBTexture,
                desktopFormat=fmt.ToString(),desktopRuntimeObjectBytes=Profiler.GetRuntimeMemorySizeLong(t),
                desktopMipBytes=BlockBytes(t.width,t.height,t.mipmapCount,(int)GraphicsFormatUtility.GetBlockWidth(fmt),
                    (int)GraphicsFormatUtility.GetBlockHeight(fmt),(int)GraphicsFormatUtility.GetBlockSize(fmt)),
                androidOverride=android.overridden,androidFormat=android.format.ToString(),androidMaxSize=android.maxTextureSize,
                androidEstimatedMipBytes=BlockBytes(t.width,t.height,t.mipmapCount,fine?4:6,fine?4:6,16)
            });
        }
        return t;
    }

    static Material FourFinish(FourRecipe r)
    {
        var shader=Shader.Find("CarRepair/Ashford Automotive Atlas");
        if (!shader || !shader.isSupported) throw new InvalidDataException("Stage 4 URP shader missing or unsupported");
        string path=Four+"/Materials/"+r.name+".mat";
        var m=AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m=new Material(shader); AssetDatabase.CreateAsset(m,path); }
        m.shader=shader; m.shaderKeywords=Array.Empty<string>();
        var albedo=FourTextureAsset(r.@base,"base");
        var mask=FourTextureAsset(r.mask,"mask");
        var normal=FourTextureAsset(r.normal,"normal");
        bool transparent=r.name=="S4_Glazing" || r.name=="S4_LampGlass" || r.name=="S4_Reservoir";
        var c=r.color==null || r.color.Length<3?Color.white:new Color(r.color[0],r.color[1],r.color[2]);
        c.a=r.alpha; m.SetColor("_BaseColor",c);
        m.SetTexture("_BaseMap",albedo); m.SetTexture("_MetallicGlossMap",mask);m.SetTexture("_BumpMap",normal);
        m.SetFloat("_Metallic",mask?1:0);m.SetFloat("_Smoothness",mask?1:1-r.roughness);
        m.SetFloat("_BumpScale",r.normalScale);
        if (normal) m.EnableKeyword("_NORMALMAP");
        if (normal && r.name=="S4_LampGlass") m.EnableKeyword("_ASHFORD_FLUTED");
        bool coat=r.name=="S4_Coachwork";
        m.SetFloat("_ClearCoatMask",coat?1:0); m.SetFloat("_ClearCoatSmoothness",r.coatSmoothness);
        if (coat) m.EnableKeyword("_CLEARCOAT");
        m.SetFloat("_Surface",transparent?1:0);m.SetFloat("_ZWrite",transparent?0:1);
        m.SetFloat("_SrcBlend",(float)BlendMode.One);
        m.SetFloat("_DstBlend",transparent?(float)BlendMode.OneMinusSrcAlpha:(float)BlendMode.Zero);
        m.SetFloat("_Cutoff",r.fresnelAlpha);
        m.renderQueue=transparent?(int)RenderQueue.Transparent:(int)RenderQueue.Geometry;
        m.SetOverrideTag("RenderType",transparent?"Transparent":"Opaque");
        m.SetShaderPassEnabled("ShadowCaster",!transparent);m.SetShaderPassEnabled("DepthOnly",!transparent);
        m.SetShaderPassEnabled("DepthNormals",!transparent);
        if (transparent) m.EnableKeyword("_ALPHAPREMULTIPLY_ON");
        // Panes reflect the studio light panels from the environment map.
        // Punctual highlights would duplicate them as point-sized light sources.
        if (r.name=="S4_Glazing") m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
        EditorUtility.SetDirty(m);
        return m;
    }
}
