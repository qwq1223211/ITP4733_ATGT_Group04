using System;
using UnityEngine;
using UnityEngine.XR;

namespace CarRepair
{
    /// <summary>Opt-in workshop runtime telemetry for PC XR or Android. No pose coordinates or device IDs are logged.</summary>
    public sealed class WorkshopFieldCheck : MonoBehaviour
    {
        readonly WorkshopXrTimings timing = new WorkshopXrTimings();
        WorkshopShift shift;
        string last;
        float nextStatus;

        public static void Attach(WorkshopShift owner)
        {
            var args = Environment.GetCommandLineArgs();
            bool record = Array.IndexOf(args, "-workshop-playtest") >= 0;
#if UNITY_EDITOR
            record |= UnityEditor.SessionState.GetBool("CarRepair.RecordWorkshopXr", false);
#endif
            if (!record) return;
            var field = owner.gameObject.AddComponent<WorkshopFieldCheck>();
            field.shift = owner;
        }

        void Update()
        {
            if (!shift || !shift.Player) return;
            var player = shift.Player;
            if (Time.unscaledTime >= nextStatus)
            {
                nextStatus = Time.unscaledTime + .4f;
                string state = shift.Station + " | " + shift.Objective + " | XR " + XRSettings.isDeviceActive +
                    " | left " + player.HandOperational(player.LeftHand) + " | right " + player.HandOperational(player.RightHand) +
                    " | paused " + shift.Paused + " | " + shift.View;
                if (last != state) { Debug.Log("Workshop field | " + state); last = state; }
            }
            timing.Sample(shift);
        }
    }
}
