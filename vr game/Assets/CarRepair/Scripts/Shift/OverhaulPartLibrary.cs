using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CarRepair
{
    /// <summary>
    /// Loads Blender-authored high-detail automotive repair FBX assemblies from Resources/OverhaulParts
    /// and binds indoor-calibrated satin PBR materials so every new part matches Ashford64 studio quality.
    /// </summary>
    internal static class OverhaulPartLibrary
    {
        static readonly Dictionary<string, Material> extraMaterials = new Dictionary<string, Material>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetCaches() => extraMaterials.Clear();

        static Material ExtraMat(string key, Color color, float metallic, float smoothness, Color? emission = null)
        {
            if (extraMaterials.TryGetValue(key, out var m) && m) return m;
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            m = new Material(shader) { name = "Overhaul PBR / " + key };
            m.color = color;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (emission.HasValue && m.HasProperty("_EmissionColor"))
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission.Value);
            }
            extraMaterials[key] = m;
            return m;
        }

        public static Material CaliperRed => ExtraMat("CaliperRed", new Color32(198, 38, 30, 255), .30f, .72f);
        public static Material WornPadMat => ExtraMat("WornPad", new Color32(58, 48, 44, 255), .12f, .18f);
        public static Material NewCeramicPadMat => ExtraMat("NewCeramicPad", new Color32(42, 152, 146, 255), .24f, .60f);
        public static Material FrictionMat => ExtraMat("FrictionMat", new Color32(46, 48, 52, 255), .06f, .16f);
        public static Material MicrofiberClothMat => ExtraMat("MicrofiberCloth", new Color32(226, 162, 62, 255), .0f, .12f);
        public static Material GreenZoneMat => ExtraMat("GreenZone", new Color32(58, 198, 118, 255), .06f, .55f);
        public static Material OxidizedBurnMat => ExtraMat("OxidizedBurn", new Color32(68, 54, 42, 255), .22f, .24f);
        public static Material OilSheenMat => ExtraMat("OilSheen", new Color32(42, 34, 24, 255), .10f, .88f);
        public static Material TrimVinylMat => ExtraMat("TrimVinyl", new Color32(48, 52, 55, 255), .04f, .28f);
        public static Material TailRubyGlow => ExtraMat("TailRubyGlow", new Color32(220, 32, 28, 255), .05f, .75f, new Color(2.1f, .14f, .10f));
        public static Material TailDimOff => ExtraMat("TailDimOff", new Color32(62, 18, 18, 255), .08f, .62f);
        public static Material DashRedGlow => ExtraMat("DashRedGlow", new Color32(236, 56, 44, 255), .0f, .5f, new Color(1.5f, .18f, .12f));
        public static Material DashAmberGlow => ExtraMat("DashAmberGlow", new Color32(246, 174, 46, 255), .0f, .5f, new Color(1.3f, .76f, .14f));
        public static Material DashGreenGlow => ExtraMat("DashGreenGlow", new Color32(72, 224, 132, 255), .0f, .5f, new Color(.22f, 1.2f, .46f));
        public static Material DashOffMat => ExtraMat("DashOff", new Color32(28, 32, 34, 255), .05f, .30f);
        public static Material ScreenOledMat => ExtraMat("ScreenOled", new Color32(14, 20, 26, 255), .08f, .24f);
        public static Material BezelCncMat => ExtraMat("BezelCnc", new Color32(36, 42, 48, 255), .62f, .64f);
        public static Material SignCyanGlow => ExtraMat("SignCyanGlow", new Color32(52, 224, 242, 255), .12f, .60f, new Color(.22f, 1.35f, 1.50f));
        public static Material SignGoldGlow => ExtraMat("SignGoldGlow", new Color32(248, 198, 82, 255), .45f, .65f, new Color(1.35f, .96f, .32f));

        public static GameObject SpawnUiHardware(string assetName, Transform parent, Vector3 localPos = default,
            Quaternion? localRot = null, float uniformScale = 1f, bool castShadows = true)
        {
            var prefab = Resources.Load<GameObject>("WorkshopUI/" + assetName);
            if (!prefab) return null;
            var go = Object.Instantiate(prefab, parent, false);
            go.name = assetName;
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot ?? Quaternion.identity;
            go.transform.localScale = Vector3.one * uniformScale;
            ApplyPbrMaterials(go, castShadows);
            StripColliders(go);
            return go;
        }

        /// <summary>
        /// Instantiates a Blender FBX asset from Resources/OverhaulParts/<assetName>, strips stray colliders,
        /// and binds clean URP satin PBR materials. Returns null if not yet imported so callers can degrade safely.
        /// </summary>
        public static GameObject Spawn(string assetName, Transform parent, Vector3 localPos = default,
            Quaternion? localRot = null, float uniformScale = 1f, bool castShadows = true)
        {
            var prefab = Resources.Load<GameObject>("OverhaulParts/" + assetName);
            if (!prefab) return null;
            var go = Object.Instantiate(prefab, parent, false);
            go.name = assetName;
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot ?? Quaternion.identity;
            go.transform.localScale = Vector3.one * uniformScale;
            ApplyPbrMaterials(go, castShadows);
            StripColliders(go);
            return go;
        }

        public static void ApplyPbrMaterials(GameObject root, bool castShadows = true)
        {
            if (!root) return;
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                var src = r.sharedMaterials;
                if (src == null || src.Length == 0) continue;
                var dst = new Material[src.Length];
                for (int i = 0; i < src.Length; i++)
                {
                    string n = src[i] ? src[i].name : "";
                    dst[i] = ResolveMaterial(n, src[i]);
                }
                r.sharedMaterials = dst;
                r.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            }
        }

        static Material ResolveMaterial(string name, Material fallback)
        {
            if (name.Contains("ChromeSteel")) return WorkshopToolModels.ChromeSteel;
            if (name.Contains("BrushedAlloy")) return WorkshopToolModels.BrushedAlloy;
            if (name.Contains("DarkGunmetal")) return WorkshopToolModels.DarkGunmetal;
            if (name.Contains("MatteRubber")) return WorkshopToolModels.MatteRubber;
            if (name.Contains("MachinedBrass")) return WorkshopToolModels.MachinedBrass;
            if (name.Contains("AnodizedTeal")) return WorkshopToolModels.AnodizedTeal;
            if (name.Contains("SafetyOrange")) return WorkshopToolModels.SafetyOrange;
            if (name.Contains("DialFace")) return WorkshopToolModels.DialFace;
            if (name.Contains("DialNeedle")) return WorkshopToolModels.DialNeedle;
            if (name.Contains("CaliperRed")) return CaliperRed;
            if (name.Contains("WornPad")) return WornPadMat;
            if (name.Contains("NewCeramicPad")) return NewCeramicPadMat;
            if (name.Contains("FrictionMat")) return FrictionMat;
            if (name.Contains("MicrofiberCloth")) return MicrofiberClothMat;
            if (name.Contains("TrimVinyl")) return TrimVinylMat;
            if (name.Contains("GreenZone")) return GreenZoneMat;
            if (name.Contains("ScreenGlass")) return ScreenOledMat;
            if (name.Contains("BezelAnodized")) return BezelCncMat;
            if (name.Contains("SignNeonCyan")) return SignCyanGlow;
            if (name.Contains("SignBacklitGold") || name.Contains("TitaniumGold")) return SignGoldGlow;
            return fallback ? fallback : WorkshopToolModels.DarkGunmetal;
        }

        public static void StripColliders(GameObject root)
        {
            if (!root) return;
            foreach (var col in root.GetComponentsInChildren<Collider>(true))
            {
                col.enabled = false;
                Object.Destroy(col);
            }
        }

        public static Transform FindDeep(Transform root, string exactName)
        {
            if (!root) return null;
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == exactName) return t;
            return null;
        }
    }
}
