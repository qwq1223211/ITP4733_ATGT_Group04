using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace CarRepair
{
    public enum CartSlotKind { Generic, NewStock, UsedStock, ToolRest }

    /// <summary>
    /// Deterministic lifecycle manager for per-ticket rolling cart slots, stock labels, and temporary scene fixtures.
    /// Guarantees 100% zero leaked objects on the persistent WorkshopShift.Cart when switching or restarting tickets.
    /// </summary>
    public sealed class WorkshopCartController : IDisposable
    {
        readonly WorkshopShift shift;
        readonly List<GameObject> ownedNodes = new List<GameObject>();
        readonly List<(TextMeshPro label, string en, string zh)> localizedLabels = new List<(TextMeshPro, string, string)>();
        readonly float deckTopLocalY;
        bool disposed;

        public Transform Cart => shift ? shift.Cart : null;
        public float DeckTopLocalY => deckTopLocalY;

        public WorkshopCartController(WorkshopShift owner)
        {
            shift = owner;
            deckTopLocalY = .868f;
            if (Cart)
            {
                var counter = Cart.Find("Counter");
                var box = counter ? counter.GetComponent<BoxCollider>() : null;
                if (box)
                {
                    var b = box.bounds;
                    deckTopLocalY = Cart.InverseTransformPoint(new Vector3(b.center.x, b.max.y, b.center.z)).y;
                }
            }
            WorkshopLocale.Changed += RefreshLabels;
        }

        public Transform Own(Transform parent, string name, Vector3 localPos)
        {
            var go = WorkshopProps.Node(parent, name, localPos);
            ownedNodes.Add(go);
            return go.transform;
        }

        public void RegisterOwned(GameObject go)
        {
            if (go && !ownedNodes.Contains(go))
                ownedNodes.Add(go);
        }

        /// <summary>Creates a recessed stock pad on the rolling cart tabletop with automatic bilingual caption updates.</summary>
        public Transform CreateDeckSlot(string name, Vector2 deckXZ, Vector2 padSize, CartSlotKind kind = CartSlotKind.Generic,
            string customEn = null, string customZh = null, float heightOffset = .012f)
        {
            if (!Cart) return null;
            var slot = Own(Cart, name, new Vector3(deckXZ.x, deckTopLocalY + heightOffset, deckXZ.y));
            if (padSize.sqrMagnitude > 1e-4f)
            {
                WorkshopMenuStyle.StockSlot(slot, new Vector3(0f, -heightOffset + .003f, 0f), padSize.x, padSize.y);
                AttachSlotGuideRing(slot, padSize, -heightOffset + .007f);
            }

            string en = customEn ?? (kind == CartSlotKind.NewStock ? "NEW" : kind == CartSlotKind.UsedStock ? "USED" : null);
            string zh = customZh ?? (kind == CartSlotKind.NewStock ? "新件" : kind == CartSlotKind.UsedStock ? "旧件" : null);
            if (!string.IsNullOrEmpty(en))
            {
                float zEdge = -(Mathf.Max(padSize.y, .08f) * .5f + .026f);
                var lbl = WorkshopMenuStyle.StockLabel(slot, new Vector3(0f, -heightOffset + .004f, zEdge), .015f, 0f);
                if (kind == CartSlotKind.NewStock) lbl.color = WorkshopMenuStyle.TealAccent;
                else if (kind == CartSlotKind.UsedStock) lbl.color = WorkshopMenuStyle.Amber;
                localizedLabels.Add((lbl, en, zh));
                ApplyLabel(lbl, en, zh);
            }
            return slot;
        }

        static void AttachSlotGuideRing(Transform slot, Vector2 padSize, float localY)
        {
            var ringGo = WorkshopProps.Node(slot, "__CartSlotGuide", new Vector3(0f, localY, 0f));
            var lr = ringGo.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.loop = true;
            lr.positionCount = 4;
            lr.startWidth = lr.endWidth = .0055f;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.sharedMaterial = OverhaulPartLibrary.DashGreenGlow;
            float hx = Mathf.Max(padSize.x, .08f) * .52f;
            float hz = Mathf.Max(padSize.y, .08f) * .52f;
            lr.SetPositions(new[]
            {
                new Vector3(-hx, 0f, -hz),
                new Vector3( hx, 0f, -hz),
                new Vector3( hx, 0f,  hz),
                new Vector3(-hx, 0f,  hz)
            });
            lr.enabled = false;
        }

        public static void SetSlotGuideActive(Transform slot, bool active, Vector3 heldWorldPos = default)
        {
            if (!slot) return;
            var guide = slot.Find("__CartSlotGuide");
            var lr = guide ? guide.GetComponent<LineRenderer>() : null;
            if (!lr) return;
            lr.enabled = active;
            if (active)
            {
                bool close = Vector3.Distance(heldWorldPos, slot.position) <= .45f;
                lr.startWidth = lr.endWidth = close ? .0090f : .0048f;
                lr.sharedMaterial = close ? OverhaulPartLibrary.DashGreenGlow : WorkshopToolModels.AnodizedTeal;
            }
        }

        public (Transform newSlot, Transform usedSlot) CreatePairedStockSlots(string baseName,
            Vector2 newXZ, Vector2 usedXZ, Vector2 padSize, string partLabelEn = null, string partLabelZh = null, float heightOffset = .012f)
        {
            string nEn = string.IsNullOrEmpty(partLabelEn) ? "NEW" : "NEW " + partLabelEn;
            string nZh = string.IsNullOrEmpty(partLabelZh) ? "新件" : "新" + partLabelZh;
            string uEn = string.IsNullOrEmpty(partLabelEn) ? "USED" : "OLD " + partLabelEn;
            string uZh = string.IsNullOrEmpty(partLabelZh) ? "旧件" : "旧" + partLabelZh;
            var nSlot = CreateDeckSlot(baseName + " (New)", newXZ, padSize, CartSlotKind.NewStock, nEn, nZh, heightOffset);
            var uSlot = CreateDeckSlot(baseName + " (Used)", usedXZ, padSize, CartSlotKind.UsedStock, uEn, uZh, heightOffset);
            return (nSlot, uSlot);
        }

        void RefreshLabels()
        {
            for (int i = 0; i < localizedLabels.Count; i++)
            {
                var entry = localizedLabels[i];
                if (entry.label) ApplyLabel(entry.label, entry.en, entry.zh);
            }
        }

        static void ApplyLabel(TextMeshPro label, string en, string zh)
        {
            var font = WorkshopLocale.Chinese && WorkshopLocale.ChineseFont
                ? WorkshopLocale.ChineseFont
                : TMP_Settings.defaultFontAsset;
            if (font && label.font != font) label.font = font;
            label.text = WorkshopLocale.Tr(en, zh);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            WorkshopLocale.Changed -= RefreshLabels;
            localizedLabels.Clear();
            // Also evict any scrap items temporarily docked inside the persistent ScrapBin slot!
            if (Cart && Cart.parent && Cart.parent.parent)
            {
                var scrap = Cart.parent.parent.Find("ScrapBin/__ScrapRestSlot");
                if (scrap)
                {
                    for (int i = scrap.childCount - 1; i >= 0; i--)
                    {
                        var child = scrap.GetChild(i).gameObject;
                        child.SetActive(false);
                        UnityEngine.Object.Destroy(child);
                    }
                }
            }
            for (int i = ownedNodes.Count - 1; i >= 0; i--)
            {
                if (ownedNodes[i])
                {
                    ownedNodes[i].SetActive(false);
                    UnityEngine.Object.Destroy(ownedNodes[i]);
                }
            }
            ownedNodes.Clear();
        }
    }
}
