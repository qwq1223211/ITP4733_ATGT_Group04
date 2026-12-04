using UnityEditor;
using UnityEngine;

namespace CarRepair.Editor
{
    static class WorkshopXrRecordingMenu
    {
        const string Path="Tools/CarRepair/Record workshop XR frame windows";
        const string Key="CarRepair.RecordWorkshopXr";
        [MenuItem(Path)]
        static void Toggle() {
            bool on=!SessionState.GetBool(Key,false);
            SessionState.SetBool(Key,on);Menu.SetChecked(Path,on);
            Debug.Log("Workshop XR recording "+(on?"enabled":"disabled")+" for the next workshop Play Mode session.");
        }
        [MenuItem(Path,true)]
        static bool Validate() {Menu.SetChecked(Path,SessionState.GetBool(Key,false));return !EditorApplication.isPlayingOrWillChangePlaymode;}
    }
}
