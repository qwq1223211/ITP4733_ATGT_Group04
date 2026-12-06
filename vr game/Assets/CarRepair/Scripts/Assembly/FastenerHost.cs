using System;
using System.Collections.Generic;
using UnityEngine;

namespace CarRepair
{
    /// <summary>
    /// Centralized per-vehicle ratchet fastener host: manages all SocketFastener instances across a ticket,
    /// drives smart auto-direction & trigger-assist sampling once per frame, and exposes group queries.
    /// </summary>
    public sealed class FastenerHost
    {
        readonly WorkshopShift shift;
        readonly PartAudio audio;
        readonly List<SocketFastener> fasteners = new List<SocketFastener>();
        readonly RatchetStroke stroke = new RatchetStroke();
        SocketFastener engaged;

        public IReadOnlyList<SocketFastener> All => fasteners;
        public SocketFastener Engaged => engaged;
        public event Action<SocketFastener> FastenerTurned;

        public FastenerHost(WorkshopShift owner, PartAudio sound)
        {
            shift = owner;
            audio = sound;
        }

        public SocketFastener AddHexBolt(Transform parent, string name, Vector3 localPos, Quaternion localRot,
            bool startTight, Action onChanged = null, Mesh customHeadMesh = null, Vector3? headLocalScale = null,
            int maxSteps = 2)
        {
            var boltState = new MechanicalBolt(startTight, () => onChanged?.Invoke(), maxSteps);
            var sf = new SocketFastener(parent, name, localPos, boltState);
            sf.Socket.localRotation = localRot;
            if (customHeadMesh)
            {
                var mf = sf.Head.GetComponent<MeshFilter>();
                if (mf) mf.sharedMesh = customHeadMesh;
            }
            if (headLocalScale.HasValue)
                sf.Head.localScale = headLocalScale.Value;
            fasteners.Add(sf);
            return sf;
        }

        public SocketFastener AddExistingMeshBolt(Transform socketAnchor, Transform existingVisual,
            bool startTight, Action onChanged = null, bool hideWhenFullyLoose = false, int maxSteps = 2)
        {
            var boltState = new MechanicalBolt(startTight, () => onChanged?.Invoke(), maxSteps);
            var sf = new SocketFastener(socketAnchor, existingVisual, boltState, hideWhenFullyLoose);
            fasteners.Add(sf);
            return sf;
        }

        public void Register(SocketFastener fastener)
        {
            if (fastener != null && !fasteners.Contains(fastener))
                fasteners.Add(fastener);
        }

        public void Tick()
        {
            if (shift == null || shift.Paused || shift.PanelOpen || shift.Player == null || shift.Player.Suspended)
            {
                Disengage();
                return;
            }
            for (int i = 0; i < fasteners.Count; i++)
                fasteners[i]?.RefreshBreathingHalo();
            SocketFastener.SampleTool(shift, fasteners, ref engaged, stroke, audio, f => FastenerTurned?.Invoke(f));
        }

        public void Disengage()
        {
            SocketFastener.Disengage(ref engaged, stroke);
        }

        public static bool AllLoose(IReadOnlyList<SocketFastener> group)
        {
            if (group == null) return true;
            for (int i = 0; i < group.Count; i++)
                if (group[i] != null && !group[i].IsLoose) return false;
            return true;
        }

        public static bool AllTight(IReadOnlyList<SocketFastener> group)
        {
            if (group == null) return true;
            for (int i = 0; i < group.Count; i++)
                if (group[i] != null && !group[i].IsTight) return false;
            return true;
        }

        public static SocketFastener FirstIncomplete(IReadOnlyList<SocketFastener> group, bool wantLoose)
        {
            if (group == null) return null;
            for (int i = 0; i < group.Count; i++)
            {
                var f = group[i];
                if (f == null) continue;
                if (wantLoose && !f.IsLoose) return f;
                if (!wantLoose && !f.IsTight) return f;
            }
            return null;
        }

        public static void SyncGroupDirection(IReadOnlyList<SocketFastener> group, bool enabled, bool shouldLoosen, Func<bool, bool> allowsTurn = null)
        {
            if (group == null) return;
            for (int i = 0; i < group.Count; i++)
            {
                var f = group[i];
                if (f == null) continue;
                f.Enabled = enabled;
                f.SuggestedLoosen = shouldLoosen;
                if (allowsTurn != null) f.AllowsTurn = allowsTurn;
            }
        }
    }
}
