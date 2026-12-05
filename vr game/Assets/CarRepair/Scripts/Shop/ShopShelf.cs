using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace CarRepair
{
    /// <summary>
    /// The rack next to the shop computer. Every bought tool is placed here as a real
    /// grabbable object, so the player can lift it off the shelf and carry it away.
    /// </summary>
    public sealed class ShopShelf : MonoBehaviour
    {
        [SerializeField] TextMeshPro title;
        [SerializeField] TextMeshPro count;

        readonly Dictionary<string, GameObject> stocked = new Dictionary<string, GameObject>();
        Transform rack;
        bool subscribed;

        void Awake()
        {
            rack = transform;
            ShopWallet.Changed += Refresh;
            subscribed = true;
        }

        void OnDestroy()
        {
            if (subscribed) ShopWallet.Changed -= Refresh;
        }

        void LateUpdate()
        {
            // Safety net: whatever the wallet owns should physically be on the rack.
            foreach (var tool in ShopToolCatalog.Tools)
            {
                if (!ShopWallet.Owns(tool.Id)) continue;
                if (stocked.TryGetValue(tool.Id, out var art) && art) continue;
                Stock(tool);
            }
        }

        /// <summary>Adds the tool to the shelf if it is not there yet.</summary>
        public GameObject Stock(ShopTool tool)
        {
            if (tool == null) return null;
            if (stocked.TryGetValue(tool.Id, out var existing) && existing) return existing;

            // Register before laying out the slot so slot numbering and the slot grid stay in step.
            stocked[tool.Id] = null;
            var slot = NextSlot();
            var art = ShopToolArt.Build(tool, slot);
            art.transform.localPosition = Vector3.zero;

            var grab = WorkshopProps.Grab(art, OnReleased);
            grab.CanGrab = () => true;

            // Name plate sits flat behind the tool on the shelf board. TMP renderers on a
            // grabbable part must stay small, so the label gets its own tiny scale.
            var label = WorkshopProps.Label(art.transform, tool.Name, new Vector3(0f, .002f, -.085f), .055f);
            WorkshopLocale.Apply(label);
            label.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            label.fontSize = 2f;
            label.rectTransform.sizeDelta = new Vector2(3.2f, .8f);
            label.transform.localScale = Vector3.one * .022f;
            label.color = new Color32(192, 180, 154, 255);
            stocked[tool.Id] = art;
            Refresh();
            return art;
        }

        public void Unstock(string toolId)
        {
            if (!stocked.TryGetValue(toolId, out var art)) return;
            stocked.Remove(toolId);
            if (art) Destroy(art);
            Refresh();
        }

        void OnReleased(WorkshopGrab grab)
        {
            if (grab == null) return;
            var body = grab.GetComponent<Rigidbody>();
            if (body == null) return;
            // Kinematic grabs keep the pose on release; make sure nothing drifts.
            body.velocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }

        Transform NextSlot()
        {
            var slot = new GameObject("Shelf slot " + (stocked.Count + 1)).transform;
            slot.SetParent(rack, false);
            // Slots run left to right along the rack, one per bought tool.
            slot.localPosition = new Vector3(-.56f + (stocked.Count % 4) * .372f, .02f + (stocked.Count / 4) * .20f, 0f);
            return slot;
        }

        void Refresh()
        {
            if (title)
            {
                title.text = WorkshopLocale.Tr("BOUGHT TOOLS", "已购工具");
                WorkshopLocale.Apply(title);
            }
            if (!count) return;
            count.text = WorkshopLocale.Tr("On shelf ", "货架 ") + stocked.Count + " / " + ShopToolCatalog.Tools.Count;
            WorkshopLocale.Apply(count);
        }
    }
}
