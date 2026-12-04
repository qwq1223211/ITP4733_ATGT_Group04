using CarRepair;
using UnityEditor;
using UnityEngine;

namespace CarRepair.Editor
{
    [CustomEditor(typeof(ServiceVehicle))]
    public sealed class ServiceVehicleInspector : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            var car=(ServiceVehicle)target;
            EditorGUI.BeginChangeCheck();
            bool open=EditorGUILayout.Toggle("Open hood",car.IsHoodOpen);
            bool damaged=EditorGUILayout.Toggle("Damaged valve cover",car.IsCoverDamaged);
            bool salvage=EditorGUILayout.Toggle("Salvage bodywork",car.IsSalvage);
            if (!EditorGUI.EndChangeCheck()) return;
            Undo.RegisterFullObjectHierarchyUndo(car.gameObject,"Change vehicle condition");
            car.SetHoodOpen(open);
            car.SetCoverDamage(damaged);
            car.SetSalvage(salvage);
            PrefabUtility.RecordPrefabInstancePropertyModifications(car);
            EditorUtility.SetDirty(car);
        }
    }
}

