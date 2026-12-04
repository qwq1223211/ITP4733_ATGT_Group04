using UnityEngine;
using System.Linq;

namespace CarRepair
{
    /// <summary>Vehicle presentation points shared by the scene and future repair interactions.</summary>
    public sealed class ServiceVehicle : MonoBehaviour
    {
        [SerializeField] Transform hood;
        [SerializeField] GameObject serviceableCover;
        [SerializeField] GameObject damagedCover;
        [SerializeField] SkinnedMeshRenderer[] damagePanels;
        [SerializeField] Material intactFinish;
        [SerializeField] Material salvageFinish;
        [SerializeField] Vector3 openHoodAngles = new Vector3(-62f, 0f, 0f);
        [SerializeField] bool hoodOpen;
        [SerializeField] bool salvage;
        [SerializeField, Range(0,100)] float hoodDent;
        [SerializeField] bool coverDamaged;
        Renderer[] paintedPanels;
        RepairTask task;
        PartSocket coverSocket;

        public bool IsHoodOpen => hoodOpen;
        public bool IsSalvage => salvage;
        public bool IsCoverDamaged => coverDamaged;

        void Awake()
        {
            task = GetComponent<RepairTask>();
            coverSocket = GetComponentInChildren<PartSocket>(true);
            if (task != null)
            {
                hoodOpen = false;
                coverDamaged = true;
                serviceableCover.SetActive(true);
                damagedCover.SetActive(true);
            }
            ApplyState();
        }

        internal void ResetValveCoverJob()
        {
            hoodOpen=false;
            coverDamaged=true;
            ApplyState();
        }

        public void SetHoodOpen(bool open)
        {
            if (hoodOpen == open) return;
            if (Application.isPlaying && task != null && !task.AllowsHood(open))
            {
                GetComponent<PartAudio>()?.PlayError();
                return;
            }
            hoodOpen = open;
            ApplyState();
            if (Application.isPlaying && task != null) task.HoodChanged(open);
        }

        public void SetCoverDamage(bool damaged)
        {
            if (Application.isPlaying && task != null && !damaged &&
                (coverSocket == null || !coverSocket.HasReplacement)) return;
            coverDamaged = damaged;
            ApplyState();
            if (Application.isPlaying && task != null && !damaged) task.TryInstallCover();
        }

        public void SetSalvage(bool damaged)
        {
            salvage = damaged;
            ApplyState();
        }

        void ApplyState()
        {
            if (hood != null)
                hood.localRotation = hoodOpen ? Quaternion.Euler(openHoodAngles) : Quaternion.identity;
            // The task owns two physical parts. Their visibility must survive hood and paint changes.
            if (!Application.isPlaying || task == null)
            {
                if (serviceableCover != null) serviceableCover.SetActive(!coverDamaged);
                if (damagedCover != null) damagedCover.SetActive(coverDamaged);
            }
            // The roof and mirror caps share the finish but do not need a damage blend shape.
            if (paintedPanels == null && intactFinish != null && salvageFinish != null)
            {
                var shell = transform.Find("SedanShell");
                var candidates = shell != null ? shell.GetComponentsInChildren<Renderer>(true) : damagePanels;
                paintedPanels = (candidates ?? System.Array.Empty<Renderer>())
                    .Where(r => r != null)
                    .Where(r => r.sharedMaterials.Any(m => m == intactFinish || m == salvageFinish))
                    .ToArray();
            }
            if (paintedPanels != null)
                foreach (var panel in paintedPanels)
                {
                    if (panel == null) continue;
                    var materials = panel.sharedMaterials;
                    for (int i = 0; i < materials.Length; i++)
                        if (materials[i] == intactFinish || materials[i] == salvageFinish)
                            materials[i] = salvage ? salvageFinish : intactFinish;
                    panel.sharedMaterials = materials;
                }
            if (damagePanels == null) return;
            foreach (var panel in damagePanels)
            {
                if (panel == null || panel.sharedMesh == null) continue;
                for (int i = 0; i < panel.sharedMesh.blendShapeCount; i++)
                    if (panel.sharedMesh.GetBlendShapeName(i).EndsWith("SalvageDamage", System.StringComparison.Ordinal))
                        panel.SetBlendShapeWeight(i, salvage ? 100f : panel.name=="HoodPanel" ? hoodDent : 0f);
            }
        }
    }
}

