using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using UnityEngine;

namespace CarRepair.Editor
{
    // The live scene nests this shop prefab. Place the final car on the wheel tracks
    // so that opening the scene and starting the first ticket show the same vehicle.
    public static class AshfordWorkshopPlacement
    {
        const string Shell="Assets/CarRepair/Prefabs/Shop/ShopShell.prefab";

        [MenuItem("Tools/CarRepair/Show first-ticket Ashford")]
        static void Show()
        {
            var scene=SceneManager.GetSceneByPath(WorkshopShiftBuild.ScenePath);
            if(!scene.isLoaded)
            {
                if(EditorApplication.isPlaying || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                scene=EditorSceneManager.OpenScene(WorkshopShiftBuild.ScenePath);
            }
            foreach(var root in scene.GetRootGameObjects())
            {
                var car=root.GetComponentInChildren<AshfordServiceCar>();
                if(!car) continue;
                Selection.activeGameObject=car.gameObject;
                var view=SceneView.lastActiveSceneView;
                if(view)
                {
                    view.orthographic=false;
                    var focus=car.Frame.TransformPoint(new Vector3(0,.73f,.04f));
                    var direction=car.Frame.TransformDirection(new Vector3(2.55f,-1.40f,-4.55f));
                    view.LookAtDirect(focus,Quaternion.LookRotation(direction,Vector3.up),2.70f);
                    view.Repaint();
                }
                return;
            }
        }

        [MenuItem("Tools/CarRepair/Place first-ticket Ashford in workshop")]
        public static void Install()
        {
            var root=PrefabUtility.LoadPrefabContents(Shell);
            try
            {
                if(!Configure(root))return;
                PrefabUtility.SaveAsPrefabAsset(root,Shell,out bool saved);
                if(!saved)throw new InvalidOperationException("Could not save first-ticket workshop placement.");
            }
            finally {PrefabUtility.UnloadPrefabContents(root);}
        }

        internal static bool Configure(GameObject root)
        {
            var prefab=FleetVehicleLibrary.Load().firstSedan;
            var old=root.GetComponentInChildren<ServiceVehicle>(true);
            if(!old) throw new InvalidOperationException("Workshop lacks its return-ticket sedan.");
            var existing=root.GetComponentInChildren<AshfordServiceCar>(true);
            var position=old.transform.position + Vector3.down*AshfordServiceCar.TrackOffset;
            if(existing && PrefabUtility.GetCorrespondingObjectFromSource(existing.gameObject)==prefab
                && existing.gameObject.activeSelf && !old.gameObject.activeSelf
                && Vector3.Distance(existing.transform.position,position)<.00001f
                && Quaternion.Angle(existing.transform.rotation,old.transform.rotation)<.001f) return false;
            if(existing && PrefabUtility.GetCorrespondingObjectFromSource(existing.gameObject)!=prefab)
                throw new InvalidOperationException("The parked Ashford is bound to a different prefab.");
            GameObject car=existing?existing.gameObject:
                (GameObject)PrefabUtility.InstantiatePrefab(prefab,old.transform.parent);
            car.name="Ashford64 - First ticket";
            car.transform.SetPositionAndRotation(position,old.transform.rotation);
            car.SetActive(true);
            if(!existing)car.AddComponent<AshfordServiceCar>();
            old.gameObject.SetActive(false);
            PrefabUtility.RecordPrefabInstancePropertyModifications(car);
            PrefabUtility.RecordPrefabInstancePropertyModifications(car.transform);
            PrefabUtility.RecordPrefabInstancePropertyModifications(old.gameObject);
            return true;
        }
    }
}

