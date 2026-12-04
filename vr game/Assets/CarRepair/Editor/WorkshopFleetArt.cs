using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

namespace CarRepair.Editor
{
    public static class WorkshopFleetArt
    {
        public const string Root="Assets/CarRepair/Models/WorkshopFleet/";
        const string Variants="Assets/CarRepair/Prefabs/Vehicles/";
        [Serializable] public class Part {public string name; public string[] slots;}
        [Serializable] public class Finish {public string name,atlas;public float[] color;public float rough,metal;}
        [Serializable] public class Manifest {public Part[] meshes;public Finish[] materials;}
        public static Manifest Catalog()=>JsonUtility.FromJson<Manifest>(AssetDatabase.LoadAssetAtPath<TextAsset>(Root+"manifest.json").text);
        static T Get<T>(string file) where T:Object =>AssetDatabase.LoadAssetAtPath<T>(Root+file);
        public static void SaveAsset(Object value,string file)
        {
            var old=AssetDatabase.LoadMainAssetAtPath(Root+file);
            if(old){EditorUtility.CopySerialized(value,old);EditorUtility.SetDirty(old);Object.DestroyImmediate(value);}
            else AssetDatabase.CreateAsset(value,Root+file);
        }
        static void Record(Object item)=>PrefabUtility.RecordPrefabInstancePropertyModifications(item);
        static Transform Child(Transform parent,string name)
        {
            var child=parent.Find(name);
            if(child)return child;
            child=new GameObject(name).transform;child.SetParent(parent,false);return child;
        }
        static T Component<T>(Transform part) where T:Component=>part.TryGetComponent<T>(out var c)?c:part.gameObject.AddComponent<T>();
        static void Skin(Transform part,Mesh mesh,Material[] mats)
        {
            var filter=Component<MeshFilter>(part);filter.sharedMesh=mesh;Record(filter);
            var renderer=Component<MeshRenderer>(part);renderer.sharedMaterials=mats;Record(renderer);
        }
        static void Contact(Transform body,Mesh shape)
        {
            var surface=Child(body,"Tool contact surface");surface.gameObject.layer=2;
            Component<MeshCollider>(surface).sharedMesh=shape;Component<WorkshopToolSurface>(surface);
        }
        static void Hide(Transform parent,string name)
        {
            var old=parent.Find(name);if(!old)return;
            old.gameObject.SetActive(false);Record(old.gameObject);
        }
        [MenuItem("Tools/CarRepair/Install workshop vehicle artwork")]
        public static void Install()
        {
            var catalog=Catalog();
            Material[] Mats(string key)=>catalog.meshes.Single(p=>p.name==key).slots.Select(n=>Get<Material>(n+".mat")).ToArray();
            Mesh MeshOf(string key)=>Get<Mesh>(key+".asset");
            foreach(string car in new[]{"MarlinHatch","CourierVan"})
            using(var edit=new PrefabUtility.EditPrefabContentsScope(Variants+car+"_Salvage.prefab"))
            {
                var root=edit.prefabContentsRoot.transform;
                Hide(root,"Vehicle metre frame");Hide(root,"Exposed primer");
                var artwork=Child(root,"Workshop exterior");artwork.SetAsFirstSibling();
                var panel=Child(artwork,car+" bodywork");Skin(panel,MeshOf(car),Mats(car));Contact(panel,MeshOf(car+"Contact"));
                Child(artwork,"DatumUp").localPosition=Vector3.up;Child(artwork,"DatumNose").localPosition=Vector3.forward;Child(artwork,"DatumSide").localPosition=Vector3.right;
                if(car=="CourierVan")
                {
                    var wheel=root.Find("Right rear wheel");Hide(wheel,"Vehicle metre frame");
                    var tyre=Child(wheel,"CourierServiceWheel bodywork");tyre.SetAsFirstSibling();
                    Skin(tyre,MeshOf("CourierLoadedWheel"),Mats("CourierServiceWheel"));Contact(tyre,MeshOf("CourierServiceWheel"));
                }
            }
            var fleet=AssetDatabase.LoadAssetAtPath<FleetVehicleLibrary>("Assets/CarRepair/Resources/WorkshopFleet.asset");
            fleet.loadedTyre=MeshOf("CourierLoadedWheel");fleet.roundTyre=MeshOf("CourierServiceWheel");EditorUtility.SetDirty(fleet);AssetDatabase.SaveAssets();
        }
    }
}
