using System;
using System.Linq;
using UnityEngine;

namespace CarRepair.Models
{
    /// <summary>Art inspection for the closed, supported and disassembled engine bay.</summary>
    public sealed class StageThreeDisplay : MonoBehaviour
    {
        public enum Pose { Closed, Supported, Removed, CoolingInspection }

        [Serializable] struct Part
        {
            public Renderer renderer;
            public Vector3 position;
            public Quaternion rotation;
        }

        [SerializeField] Part[] parts;
        [SerializeField] Pose currentPose;
        [SerializeField, Range(0, 1)] float wiperSweep;
        [SerializeField] bool lampLatchReleased;
        public Pose CurrentPose => currentPose;
        public float WiperSweep => wiperSweep;
        public bool LampLatchReleased => lampLatchReleased;

        public void Bind(Transform geometry)
        {
            parts = geometry.GetComponentsInChildren<MeshRenderer>(true).Select(r => new Part {
                renderer = r, position = r.transform.localPosition, rotation = r.transform.localRotation
            }).ToArray();
            Show(Pose.Closed);
        }

        public void Show(Pose pose)
        {
            currentPose = pose;
            lampLatchReleased = pose == Pose.Removed;
            Apply();
        }

        public void Sweep(float fraction)
        {
            wiperSweep = Mathf.Clamp01(fraction);
            Apply();
        }

        public void ReleaseLampLatch(bool released)
        {
            lampLatchReleased = released || currentPose == Pose.Removed;
            Apply();
        }

        void Apply()
        {
            if (parts == null) return;
            foreach (var part in parts) {
                var r = part.renderer;
                var t = r.transform;
                t.SetLocalPositionAndRotation(part.position, part.rotation);
                bool supported = currentPose != Pose.Closed;
                bool removed = currentPose == Pose.Removed;
                string group = t.name;
                bool alternate = group == "HarnessLoose" || group == "BatteryClampsLoose";
                bool connected = group == "HarnessConnected" || group == "BatteryClamps";
                r.enabled = (!alternate || removed) && (!connected || !removed);
                var pivot = transform.InverseTransformPoint(t.position);
                var shift = Vector3.zero;
                var axis = Vector3.right;
                float degrees = 0;
                if (group == "HoodMoving" && supported) {
                    degrees = -62; shift = new Vector3(0,.008f,.100f);
                } else if (group == "HoodRelease" && supported) {
                    shift = Vector3.forward * .025f;
                } else if (currentPose == Pose.CoolingInspection) {
                    switch (group) {
                        case "Radiator": shift = new Vector3(1.22f,.60f,.03f); break;
                        case "RadiatorCap": shift = new Vector3(1.22f,.75f,.03f); break;
                        case "RadiatorUpperStays": shift = new Vector3(.04f,.57f,.66f); break;
                        case "RadiatorOverflowHose": shift = new Vector3(.77f,.34f,.31f); break;
                        case "RadiatorUpperHose": shift = new Vector3(-.30f,.28f,.28f); break;
                        case "RadiatorLowerHose": shift = new Vector3(.41f,.37f,.24f); break;
                        case "HeatShield": shift = new Vector3(.95f,.32f,.27f); degrees = -52; break;
                        case "ShieldNut": shift = new Vector3(.95f,.42f,.27f); break;
                    }
                } else if (removed) {
                    switch (group) {
                        case "AirboxLid": degrees = -105; break;
                        case "AirboxClipLeft":
                        case "AirboxClipRight": degrees = 65; break;
                        case "LampPlug": shift = new Vector3(.093f,0,-.013f); break;
                        case "AirFilter": shift = new Vector3(-.80f,.31f,.12f); degrees = 45; break;
                        case "HeatShield": shift = new Vector3(.95f,.32f,.27f); degrees = -52; break;
                        case "ShieldNut": shift = new Vector3(.95f,.42f,.27f); break;
                        case "Battery": shift = new Vector3(1.01f,.26f,-.19f); break;
                        case "BatteryRetainer": shift = new Vector3(.38f,.28f,.07f); break;
                        case "ValveCover": shift = new Vector3(-1.18f,.34f,-.52f); degrees = -55; break;
                        case "ValveBolt1":
                        case "ValveBolt2":
                        case "ValveBolt3":
                        case "ValveBolt4": shift = new Vector3(-1.18f,.50f,-.52f); break;
                    }
                }
                Motion(group, supported, removed, ref pivot, ref axis, ref degrees, ref shift);
                if (degrees == 0 && shift == Vector3.zero) continue;
                var parent = t.parent;
                var framePoint = transform.InverseTransformPoint(t.position);
                t.position = transform.TransformPoint(pivot + Quaternion.AngleAxis(degrees, axis) * (framePoint-pivot) + shift);
                // The FBX may have a reflected parent frame after the authoring axes are normalized.
                var localAxis = parent.InverseTransformVector(transform.TransformDirection(axis)).normalized *
                                Mathf.Sign(parent.localToWorldMatrix.determinant);
                t.localRotation = Quaternion.AngleAxis(degrees, localAxis) * part.rotation;
            }
        }

        void Motion(string group, bool supported, bool removed, ref Vector3 pivot, ref Vector3 axis, ref float degrees, ref Vector3 shift)
        {
            if (group == "LampPlugLatch" && lampLatchReleased) {
                var extraction = new Vector3(.093f,0,-.013f);
                axis = Vector3.Cross(Vector3.up,extraction.normalized);
                degrees = 8;
                if (removed) shift = extraction;
            }
            if (group == "HoodPropRod" && supported) {
                pivot = new Vector3(.620f,.848f,1.060f);
                axis = Vector3.left; degrees = 69.3771433f;
            }
            bool primary = group == "Wiper16Arm" || group == "Wiper16Blade";
            bool companion = group == "WiperCompanionArm" || group == "WiperCompanionBlade";
            if (primary || companion) {
                pivot = primary ? new Vector3(.169f,1.014f,.858f) : new Vector3(-.474f,1.012f,.858f);
                axis = new Vector3(primary ? .015f : -.016f,.754f,.657f).normalized;
                degrees = 73 * wiperSweep;
                if (removed && group == "Wiper16Blade") shift = new Vector3(.65f,.29f,-.05f);
            }
        }
    }
}
