using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CarRepair.Editor
{
    public static class ServiceVehicleBuilder
    {
        const string Root = "Assets/CarRepair";
        public const string PrefabPath = Root + "/Prefabs/ServiceSedan.prefab";

        const string TachometerTexturePath = Root + "/Textures/Sedan/Tachometer.png";

        [MenuItem("Tools/CarRepair/Rebuild Service Vehicle")]
        public static void Build()
        {
            Directory.CreateDirectory(Root + "/Materials/Vehicle");
            Directory.CreateDirectory(Root + "/Prefabs");
            AssetDatabase.Refresh();
            RepairWorkstationBuilder.EnsureLayers();
            ServiceSedanBackup.EnsureCreated();
            var alloy = ServiceSedanBackup.StockWheelFinish();
            ConfigureShellImporter();
            var car = new GameObject("ServiceSedan");
            try
            {
                var shell = Model("SedanShell_v2", car.transform, Vector3.zero);
                shell.name = "SedanShell";
                var hinge = Find(shell, "HoodHinge");
                var engineMount = Find(shell, "Mount_EngineBay");
                var finish = Paint();
                var glass = Glass();
                foreach (var renderer in shell.GetComponentsInChildren<Renderer>(true))
                {
                    var slots = renderer.sharedMaterials;
                    for (var i = 0; i < slots.Length; i++)
                    {
                        var source = slots[i];
                        if (source.name == "SedanExterior") slots[i] = finish;
                        else if (source.name.StartsWith("Cabin glass", StringComparison.Ordinal)) slots[i] = glass;
                        else slots[i] = ShopMaterial(source);
                    }
                    renderer.sharedMaterials = slots;
                }

                // FBX roots carry their own axis conversion. Reparent in world space.
                var engine = Model("EngineBay", car.transform, engineMount.position);
                engine.transform.SetParent(shell.transform, true);
                var cover = Find(engine, "ValveCover_Serviceable");
                var damaged = Model("ValveCover_Damaged", car.transform, cover.position);
                damaged.transform.SetPositionAndRotation(cover.position, cover.rotation);
                damaged.transform.SetParent(shell.transform, true);
                damaged.SetActive(false);
                AssignShopMaterials(engine);
                AssignShopMaterials(damaged);
                ApplyTachometerArtwork(car);
                var collision = AddChassisCollider(car, Find(shell, "BodyShell"));
                BuildWheels(car, shell, collision, alloy);
                var settings = new SerializedObject(car.AddComponent<ServiceVehicle>());
                var worn=Lit("Weathered bodywork");
                worn.CopyPropertiesFromMaterial(finish);
                worn.SetColor("_BaseColor", new Color(.10f,.12f,.16f));
                worn.SetFloat("_Smoothness",.12f);
                EditorUtility.SetDirty(worn);
                settings.FindProperty("intactFinish").objectReferenceValue = finish;
                settings.FindProperty("salvageFinish").objectReferenceValue = worn;
                settings.FindProperty("hood").objectReferenceValue = hinge;
                settings.FindProperty("serviceableCover").objectReferenceValue = cover.gameObject;
                settings.FindProperty("damagedCover").objectReferenceValue = damaged;
                var panels = shell.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                    .Where(r => r.sharedMesh != null && Enumerable.Range(0, r.sharedMesh.blendShapeCount)
                        .Any(i => r.sharedMesh.GetBlendShapeName(i).EndsWith("SalvageDamage", StringComparison.Ordinal)))
                    .ToArray();
                if (panels.Length < 2) throw new InvalidOperationException("Body and hood damage shapes missing");
                var shapes = settings.FindProperty("damagePanels");
                shapes.arraySize = panels.Length;
                for (int i=0;i<panels.Length;i++) shapes.GetArrayElementAtIndex(i).objectReferenceValue=panels[i];
                settings.ApplyModifiedPropertiesWithoutUndo();
                // The chassis is a solid volume for physics, but the hands must reach the engine inside it.
                car.layer = LayerMask.NameToLayer("Ignore Raycast");
                RepairPartsAuthoring.Configure(car);
                RepairGuidanceAuthoring.Configure(car);
                RepairOptimization.Configure(car);
                PrefabUtility.SaveAsPrefabAsset(car, PrefabPath, out bool saved);
                if (!saved) throw new IOException("Saving the service vehicle prefab failed");
                AssetDatabase.SaveAssets();
            }
            finally { Object.DestroyImmediate(car); }
        }

        static void ConfigureShellImporter()
        {
            const string path = Root + "/Models/SedanShell_v2.fbx";
            var importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (importer == null) throw new FileNotFoundException(path);
            if (Mathf.Approximately(importer.globalScale, 1f) && !importer.isReadable &&
                importer.importNormals == ModelImporterNormals.Import && importer.generateSecondaryUV &&
                importer.secondaryUVMarginMethod == ModelImporterSecondaryUVMarginMethod.Manual &&
                Mathf.Approximately(importer.secondaryUVPackMargin, 1f) &&
                importer.meshCompression == ModelImporterMeshCompression.Off && importer.importBlendShapes) return;
            importer.globalScale = 1f;
            importer.isReadable = false;
            importer.importNormals = ModelImporterNormals.Import;
            importer.generateSecondaryUV = true;
            // Fine grilles and dial legends need a narrow atlas gutter on this movable prop.
            importer.secondaryUVMarginMethod = ModelImporterSecondaryUVMarginMethod.Manual;
            importer.secondaryUVPackMargin = 1f;
            importer.meshCompression = ModelImporterMeshCompression.Off;
            importer.importBlendShapes = true;
            importer.SaveAndReimport();
        }

        static BoxCollider AddChassisCollider(GameObject car, Transform fixedBody)
        {
            var skin = fixedBody.GetComponent<SkinnedMeshRenderer>();
            var mesh = skin != null ? skin.sharedMesh : fixedBody.GetComponent<MeshFilter>().sharedMesh;
            var local = mesh.bounds;
            var toCar = car.transform.worldToLocalMatrix * fixedBody.localToWorldMatrix;
            var bounds = new Bounds(toCar.MultiplyPoint3x4(local.center), Vector3.zero);
            foreach (int x in new[] { -1, 1 })
                foreach (int y in new[] { -1, 1 })
                    foreach (int z in new[] { -1, 1 })
                        bounds.Encapsulate(toCar.MultiplyPoint3x4(local.center +
                            Vector3.Scale(local.extents, new Vector3(x, y, z))));
            const float underside = .155f, roof = 1.477f;
            var box = car.AddComponent<BoxCollider>();
            box.center = new Vector3(bounds.center.x, (underside + roof) * .5f, bounds.center.z);
            box.size = new Vector3(bounds.size.x, roof - underside, bounds.size.z);
            return box;
        }

        static void BuildWheels(GameObject car, GameObject shell, Collider chassis, Material alloy)
        {
            foreach (var corner in new[] { "FL", "FR", "RL", "RR" })
            {
                var axle = Find(shell, "Mount_Wheel_" + corner);

                var seat = new GameObject("WheelSeat_" + corner).transform;
                seat.SetParent(car.transform, false);
                seat.position = axle.position;
                var wheel = new GameObject("ServiceWheel_" + corner);
                wheel.transform.SetParent(seat, false);
                var model = Model("Wheel_" + corner, wheel.transform, seat.position);
                var collisionMesh = Find(model, "WheelCollision_" + corner);
                var mesh = collisionMesh.GetComponent<MeshFilter>().sharedMesh;
                foreach (var renderer in model.GetComponentsInChildren<MeshRenderer>())
                    if (renderer.transform == collisionMesh) renderer.enabled = false;
                    else
                    {
                        var slots = renderer.sharedMaterials;
                        for (var i = 0; i < slots.Length; i++)
                            slots[i] = slots[i].name == "Tyre rubber" ? ShopMaterial(slots[i]) : alloy;
                        renderer.sharedMaterials = slots;
                    }
                var collider = collisionMesh.gameObject.AddComponent<MeshCollider>();
                collider.sharedMesh = mesh;
                collider.convex = true;

                var body = wheel.AddComponent<Rigidbody>();
                body.mass = 14f;
                body.isKinematic = true;
                body.useGravity = false;
                var interaction = wheel.AddComponent<ServiceWheel>();
                interaction.useDynamicAttach = true;
                interaction.retainTransformParent = false;
                interaction.throwOnDetach = false;
                interaction.colliders.Clear();
                interaction.colliders.Add(collider);
                var settings = new SerializedObject(interaction);
                settings.FindProperty("mount").objectReferenceValue = seat;
                settings.FindProperty("chassis").objectReferenceValue = chassis;
                settings.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        static GameObject Model(string name, Transform parent, Vector3 position)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/Models/" + name + ".fbx");
            if (asset==null) throw new FileNotFoundException(name);
            var model=(GameObject)PrefabUtility.InstantiatePrefab(asset,parent);
            model.transform.position=position;
            return model;
        }

        static Transform Find(GameObject model,string name) =>
            model.GetComponentsInChildren<Transform>(true).Single(t=>t.name==name);

        static Material Lit(string name)
        {
            string path=Root+"/Materials/Vehicle/"+name+".mat";
            var material=AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material!=null) return material;
            material=new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(material,path);
            return material;
        }

        internal static void AssignShopMaterials(GameObject part)
        {
            foreach(var renderer in part.GetComponentsInChildren<Renderer>(true))
            {
                var mats=renderer.sharedMaterials;
                for (var i = 0; i < mats.Length; i++)
                    mats[i] = ShopMaterial(mats[i]);
                renderer.sharedMaterials=mats;
            }
        }

        static Material ShopMaterial(Material source)
        {
            var material = Lit(source.name);
            if (source.HasProperty("_BaseColor")) material.SetColor("_BaseColor", source.GetColor("_BaseColor"));
            else if (source.HasProperty("_Color")) material.SetColor("_BaseColor", source.color);
            bool metal = source.name == "Zinc plated steel" || source.name == "Cast aluminium"
                || source.name == "Oxidized casting" || source.name == "Brake rotor steel"
                || source.name == "Hub casting" || source.name == "Brake caliper"
                || source.name == "Satin aluminium";
            var metallic = metal ? .75f : .08f;
            var smoothness = metal ? .58f : .35f;
            if (source.name == "Oxidized casting" || source.name == "Tyre rubber") smoothness = .19f;
            if (source.name == "Mirror silver") { metallic = .95f; smoothness = .91f; }
            if (source.name == "Mirror cap") { metallic = .42f; smoothness = .72f; }
            switch (source.name)
            {
                case "Window brightwork": metallic = .89f; smoothness = .77f; break;
                case "Window pillar black": metallic = .20f; smoothness = .80f; break;
                case "Mirror indicator": metallic = .23f; smoothness = .83f; break;
                case "Headlamp graphite": metallic = .64f; smoothness = .82f; break;
                case "Projector crystal": metallic = .65f; smoothness = .88f; break;
                case "Daylight LED": metallic = .25f; smoothness = .81f; break;
                case "Tail lamp ruby": metallic = .40f; smoothness = .81f; break;
                case "Tail light guide": metallic = .24f; smoothness = .83f; break;
                case "Amber reflector": metallic = .31f; smoothness = .77f; break;
                case "Shell liner graphite": metallic = 0f; smoothness = .14f; break;
                case "Underbody graphite": metallic = .12f; smoothness = .31f; break;
            }
            if (source.name == "Daylight LED" || source.name == "Tail light guide")
            {
                material.EnableKeyword("_EMISSION");
                var strength = source.name == "Daylight LED" ? .8f : .42f;
                material.SetColor("_EmissionColor", material.GetColor("_BaseColor") * strength);
            }
            material.SetFloat("_Metallic", metallic);
            material.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(material);
            return material;
        }

        [MenuItem("Tools/CarRepair/Apply Tachometer Artwork")]
        static void ApplyTachometerToPrefab()
        {
            var root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                ApplyTachometerArtwork(root);
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool saved);
                if (!saved) throw new IOException("Could not save the tachometer artwork");
                AssetDatabase.SaveAssets();
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        static void ApplyTachometerArtwork(GameObject car)
        {
            var artwork = AssetDatabase.LoadAssetAtPath<Texture2D>(TachometerTexturePath);
            var dial = Find(car, "Tachometer face").GetComponent<Renderer>().sharedMaterial;
            dial.SetTexture("_BaseMap", artwork);
            dial.SetColor("_BaseColor", artwork != null ? Color.white : new Color(.055f, .064f, .070f));
            EditorUtility.SetDirty(dial);
            var legends = Find(car, "Tachometer legends").gameObject;
            legends.SetActive(artwork == null);
            if (PrefabUtility.IsPartOfPrefabInstance(legends))
                PrefabUtility.RecordPrefabInstancePropertyModifications(legends);
        }

        static Material Glass()
        {
            const string path = Root + "/Materials/Shop/M_CarGlass.mat";
            var glass = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (glass == null) throw new FileNotFoundException(path);
            glass.SetColor("_BaseColor", new Color(.20f, .32f, .36f, .19f));
            glass.SetFloat("_Surface", 1);
            glass.SetFloat("_Blend", 0);
            glass.SetFloat("_BlendModePreserveSpecular", 1);
            glass.SetFloat("_WorkflowMode", 0);
            glass.SetColor("_SpecColor", new Color(.22f, .23f, .24f));
            glass.SetFloat("_Smoothness", .92f);
            glass.SetFloat("_EnvironmentReflections", 1);
            glass.SetFloat("_SpecularHighlights", 1);
            glass.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Off);
            glass.EnableKeyword("_SPECULAR_SETUP");
            glass.DisableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            glass.DisableKeyword("_SPECULARHIGHLIGHTS_OFF");
            BaseShaderGUI.SetupMaterialBlendMode(glass);
            glass.SetShaderPassEnabled("ShadowCaster", false);
            EditorUtility.SetDirty(glass);
            return glass;
        }

        static void ConfigureClearcoatNormal(string path)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            var windows = importer.GetPlatformTextureSettings("Standalone");
            if (windows.overridden && windows.maxTextureSize == 4096 && windows.format == TextureImporterFormat.BC5
                && importer.textureType == TextureImporterType.NormalMap && importer.filterMode == FilterMode.Trilinear
                && importer.anisoLevel == 8 && importer.wrapMode == TextureWrapMode.Repeat) return;

            windows.name = "Standalone";
            windows.overridden = true;
            windows.maxTextureSize = 4096;
            windows.format = TextureImporterFormat.BC5;
            importer.textureType = TextureImporterType.NormalMap;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.anisoLevel = 8;
            importer.filterMode = FilterMode.Trilinear;
            importer.SetPlatformTextureSettings(windows);
            importer.SaveAndReimport();
        }

        static Material Paint()
        {
            const string normal = Root + "/Textures/Sedan/SedanV2_Clearcoat.png";
            if (AssetImporter.GetAtPath(normal) == null) throw new FileNotFoundException(normal);
            ConfigureClearcoatNormal(normal);
            var paint = Lit("SedanExterior");
            paint.SetColor("_BaseColor", new Color(.09f, .13f, .26f));
            paint.SetTexture("_BaseMap", null);
            paint.SetTexture("_MainTex", null);
            paint.SetTexture("_MetallicGlossMap", null);
            paint.DisableKeyword("_METALLICSPECGLOSSMAP");
            paint.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(normal));
            paint.EnableKeyword("_NORMALMAP");
            paint.SetFloat("_BumpScale", .10f);
            paint.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Off);
            paint.SetFloat("_Metallic", .30f);
            paint.SetFloat("_Smoothness", .70f);
            EditorUtility.SetDirty(paint);
            return paint;
        }
    }
}
