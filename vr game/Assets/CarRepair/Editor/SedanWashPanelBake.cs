using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace CarRepair.Editor
{
    public static class SedanWashPanelBake
    {
        const string PrefabPath="Assets/CarRepair/Prefabs/Vehicles/ServiceSedan_Salvage.prefab";
        const string Folder="Assets/CarRepair/Resources/FirstSedanWashPanels";

        [MenuItem("Tools/CarRepair/Bake first sedan wash panels")]
        public static void BakeAshford()
        {
            string root=Directory.GetParent(Application.dataPath).FullName;
            var start=new System.Diagnostics.ProcessStartInfo {
                FileName="blender",WorkingDirectory=root,UseShellExecute=false,CreateNoWindow=true,
                Arguments="-b \"ArtSource/CarRepair/AshfordStageFour/Ashford64-Stage4.blend\" --python-exit-code 1 "+
                    "-P \"ArtSource/CarRepair/AshfordService/bake_wash.py\""
            };
            using (var process=System.Diagnostics.Process.Start(start))
            {
                process.WaitForExit();
                if (process.ExitCode!=0) throw new InvalidOperationException("Ashford wash bake failed, exit "+process.ExitCode);
            }
            const string file="Assets/CarRepair/Resources/AshfordWash.ashfordwash";
            AssetDatabase.ImportAsset(file,ImportAssetOptions.ForceSynchronousImport);
            if (!AssetDatabase.LoadAssetAtPath<AshfordWashGeometry>(file))
                throw new InvalidDataException("The rebaked Ashford wash asset was not imported.");
        }

        // RoundlampInstall still owns its earlier skinned-panel assets.
        [MenuItem("Tools/CarRepair/Bake legacy Roundlamp wash panels")]
        public static void Run()
        {
            Directory.CreateDirectory(Folder);
            AssetDatabase.Refresh();
            var car=PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                var skins=car.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                foreach(var skin in skins.Where(s=>s.name=="BodyShell" || s.name=="HoodPanel" ||
                    s.name=="TrunkPanel" || s.name.StartsWith("Door_",StringComparison.Ordinal)))
                {
                    var mesh=new Mesh {name=skin.name};
                    skin.BakeMesh(mesh,false);
                    mesh.RecalculateBounds();
                    if(mesh.vertexCount==0 || mesh.bounds.size.sqrMagnitude<.000001f)
                        throw new InvalidOperationException("Empty wash geometry for "+skin.name);
                    var path=Folder+"/"+skin.name+".asset";
                    var existing=AssetDatabase.LoadAssetAtPath<Mesh>(path);
                    if(existing)
                    {
                        EditorUtility.CopySerialized(mesh,existing);
                        UnityEngine.Object.DestroyImmediate(mesh);
                    }
                    else AssetDatabase.CreateAsset(mesh,path);
                }
                AssetDatabase.SaveAssets();
            }
            finally { PrefabUtility.UnloadPrefabContents(car); }
        }
    }
}
