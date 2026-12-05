using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace CarRepair
{
    /// <summary>
    /// The workshop computer: a screen that lists repair tools and sells them for the
    /// workshop wallet. Point a controller ray at <see cref="screen"/> and pull the
    /// trigger (or poke/hold it) to buy the highlighted tool. Bought tools go straight
    /// onto the <see cref="ShopShelf"/> as grabbable objects.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ShopComputer : MonoBehaviour
    {
        [Header("Screen")]
        [SerializeField, Tooltip("Collider the controller ray hits to buy a tool.")]
        internal BoxCollider screen;
        [SerializeField, Tooltip("Hit area over the on-screen RESET button.")]
        internal BoxCollider resetButton;
        [SerializeField] TMP_Text walletLabel;
        [SerializeField] TMP_Text headingLabel;
        [SerializeField] TMP_Text toolNameLabel;
        [SerializeField] TMP_Text priceLabel;
        [SerializeField] TMP_Text descriptionLabel;
        [SerializeField] TMP_Text actionLabel;
        [SerializeField] TMP_Text statusLabel;
        [SerializeField] TMP_Text resetLabel;

        [Header("Shelf")]
        [SerializeField] ShopShelf shelf;

        const bool DebugAreas = false;
        const float StatusSeconds = 2.5f;
        const float HeldRepeat = .5f;

        static readonly Color32 Ink = new Color32(14, 24, 28, 255);
        static readonly Color32 Accent = new Color32(224, 159, 62, 255);
        static readonly Color32 Ready = new Color32(126, 214, 148, 255);
        static readonly Color32 Unaffordable = new Color32(226, 118, 96, 255);
        static readonly Color32 Used = new Color32(158, 168, 166, 255);
        static readonly Color32 Paper = new Color32(234, 224, 200, 255);

        int index;
        float statusUntil;
        float heldUntil;
        string statusText;

        readonly List<XRBaseInteractor> hovering = new List<XRBaseInteractor>();

        public ShopTool Current => ShopToolCatalog.Tools.Count == 0 ? null : ShopToolCatalog.Tools[index];

        void Start()
        {
            StartCoroutine(RefreshHitAreas());
        }

        /// <summary>
        /// XRI gathers an interactable's colliders in its own Awake/OnEnable. The hit areas are
        /// built at edit time by the shop builder, so re-enable them once the scene is running
        /// to make sure the controller ray can resolve them.
        /// </summary>
        System.Collections.IEnumerator RefreshHitAreas()
        {
            yield return null;
            foreach (var area in GetComponentsInChildren<XRSimpleInteractable>(true))
            {
                if (area == null) continue;
                area.interactionLayers = 1;
                area.gameObject.layer = 0;
                SeedColliders(area);
                if (DebugAreas)
                    Debug.Log("[Shop] " + area.name + " colliders=" + area.colliders.Count);
            }
        }

        /// <summary>
        /// XRI gathers an interactable's colliders in its own OnEnable. The hit areas are built
        /// at edit time by the shop builder and that gather does not always run for them, which
        /// leaves the controller ray without a target. Seed the list explicitly.
        /// </summary>
        static void SeedColliders(XRSimpleInteractable area)
        {
            if (area == null) return;
            if (area.colliders.Count > 0) return;
            var field = typeof(XRBaseInteractable).GetField("m_Colliders",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (field == null) return;
            var list = field.GetValue(area) as System.Collections.Generic.List<Collider>;
            if (list == null)
            {
                list = new System.Collections.Generic.List<Collider>();
                field.SetValue(area, list);
            }
            foreach (var c in area.GetComponentsInChildren<Collider>(true))
                if (!list.Contains(c)) list.Add(c);
        }

        void OnEnable()
        {
            ShopWallet.Changed += Refresh;
            WorkshopLocale.Changed += Refresh;
            Refresh();
        }

        void OnDisable()
        {
            ShopWallet.Changed -= Refresh;
            WorkshopLocale.Changed -= Refresh;
            hovering.Clear();
        }

        void Update()
        {
            if (hovering.Count > 0 && Time.unscaledTime > heldUntil)
            {
                hovering.RemoveAll(interactor => !interactor);
                if (hovering.Count > 0 && IsPressed(hovering[0]))
                {
                    heldUntil = Time.unscaledTime + HeldRepeat;
                    Buy();
                }
            }

            if (!string.IsNullOrEmpty(statusText) && Time.unscaledTime > statusUntil)
            {
                statusText = null;
                PaintStatus(null);
            }
        }

        static bool IsPressed(XRBaseInteractor interactor) =>
            interactor != null && interactor.isHoverActive && interactor.hasSelection;

        /// <summary>Buys the highlighted tool. Shared by the screen, the BUY key and the controller guard.</summary>
        public void OnScreenSelect(SelectEnterEventArgs args)
        {
            heldUntil = Time.unscaledTime + HeldRepeat;
            Buy();
        }

        public void OnResetSelect(SelectEnterEventArgs args) => ResetShop();

        public void OnPrevKeySelect(SelectEnterEventArgs args) => Cycle(-1);

        public void OnNextKeySelect(SelectEnterEventArgs args) => Cycle(1);

        public void OnScreenHoverEnter(HoverEnterEventArgs args)
        {
            if (args.interactorObject is XRBaseInteractor interactor && !hovering.Contains(interactor))
                hovering.Add(interactor);
        }

        public void OnScreenHoverExit(HoverExitEventArgs args)
        {
            if (args.interactorObject is XRBaseInteractor interactor) hovering.Remove(interactor);
        }
        /// <summary>Buys the highlighted tool, or explains why it cannot be bought.</summary>
        public bool Buy()
        {
            var tool = Current;
            if (tool == null) return false;
            if (ShopWallet.Owns(tool.Id))
            {
                Flash(tool.Name + " " + WorkshopLocale.Tr("is already on the shelf.", "已经在货架上了。"), Used);
                return false;
            }
            if (!ShopWallet.TryBuy(tool))
            {
                Flash(WorkshopLocale.Tr("Not enough money for ", "钱不够买 ") + tool.Name + ".", Unaffordable);
                return false;
            }
            if (shelf) shelf.Stock(tool);
            Flash(tool.Name + " " + WorkshopLocale.Tr("added to the shelf.", "已放到货架上。"), Ready);
            return true;
        }

        /// <summary>Puts every bought tool back and refunds the money.</summary>
        public void ResetShop()
        {
            foreach (var tool in ShopToolCatalog.Tools)
            {
                if (!ShopWallet.Owns(tool.Id)) continue;
                if (shelf) shelf.Unstock(tool.Id);
                ShopWallet.Refund(tool);
            }
            Flash(WorkshopLocale.Tr("Shop reset. Money refunded.", "商店已重置，钱已退回。"), Accent);
        }

        /// <summary>Selects the next product, wrapping around.</summary>
        public void Cycle(int step)
        {
            int count = ShopToolCatalog.Tools.Count;
            if (count == 0) return;
            index = ((index + step) % count + count) % count;
            Refresh();
        }

        void Flash(string message, Color32 color)
        {
            statusText = message;
            statusUntil = Time.unscaledTime + StatusSeconds;
            PaintStatus(color);
        }

        void PaintStatus(Color32? color)
        {
            if (!statusLabel) return;
            statusLabel.text = statusText ?? WorkshopLocale.Tr("Point at the screen and pull the trigger.", "瞄准屏幕，扣扳机即可购买。");
            statusLabel.color = color ?? Paper;
        }

        /// <summary>Rebuilds every label from the current wallet and product.</summary>
        public void Refresh()
        {
            var tool = Current;
            if (walletLabel) walletLabel.text = "$ " + ShopWallet.Balance;
            if (headingLabel) headingLabel.text = WorkshopLocale.Tr("TOOL STORE", "工具商店");

            if (tool != null)
            {
                bool owned = ShopWallet.Owns(tool.Id);
                bool affordable = ShopWallet.Balance >= tool.Price;
                if (toolNameLabel) toolNameLabel.text = tool.Name;
                if (descriptionLabel) descriptionLabel.text = tool.Description;
                if (priceLabel)
                {
                    priceLabel.text = owned ? WorkshopLocale.Tr("SOLD", "已售出") : "$ " + tool.Price;
                    priceLabel.color = owned ? Used : affordable ? Ready : Unaffordable;
                }
                if (actionLabel)
                {
                    actionLabel.text = owned
                        ? WorkshopLocale.Tr("ON SHELF", "已在货架")
                        : affordable
                            ? WorkshopLocale.Tr("BUY", "购买")
                            : WorkshopLocale.Tr("NEED MORE MONEY", "钱不够");
                    actionLabel.color = owned ? Used : affordable ? Ink : Unaffordable;
                }
                if (statusText == null) PaintStatus(affordable || owned ? (Color32?)null : Unaffordable);
            }

            if (resetLabel) resetLabel.text = WorkshopLocale.Tr("RESET", "重置");
        }
    }
}
