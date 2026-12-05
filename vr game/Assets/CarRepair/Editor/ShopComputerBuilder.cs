using System.IO;
using CarRepair;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public static class ShopComputerBuilder
{
    const string ScenePath = "Assets/Scenes/VR game.unity";
    const string DeskPath = "05_Props/ServiceDesk";

    // ------------------------------------------------------------------ screen text layout (metres, local to the panel)
    static readonly Vector4 Heading = new Vector4(-.318f, .150f, .330f, .032f);
    static readonly Vector4 Wallet = new Vector4(-.318f, .112f, .330f, .028f);
    static readonly Vector4 Product = new Vector4(-.318f, .058f, .330f, .046f);
    static readonly Vector4 Price = new Vector4(-.238f, .014f, .170f, .034f);
    static readonly Vector4 Action = new Vector4(.092f, .014f, .148f, .034f);
    static readonly Vector4 Description = new Vector4(-.318f, -.030f, .330f, .046f);
    static readonly Vector4 Status = new Vector4(-.318f, -.090f, .330f, .036f);
    static readonly Vector4 Prev = new Vector4(-.340f, -.160f, .090f, .040f);
    static readonly Vector4 Next = new Vector4(-.244f, -.160f, .090f, .040f);
    static readonly Vector4 Confirm = new Vector4(-.130f, -.160f, .200f, .040f);
    static readonly Vector4 Reset = new Vector4(.252f, -.160f, .120f, .040f);

    static readonly Color32 ScreenInk = new Color32(10, 19, 23, 255);
    static readonly Color32 BezelInk = new Color32(28, 31, 33, 255);
    static readonly Color32 Amber = new Color32(224, 159, 62, 255);
    static readonly Color32 Paper = new Color32(232, 236, 232, 255);
    static readonly Color32 Muted = new Color32(158, 172, 176, 255);
    static readonly Color32 KeyFace = new Color32(38, 46, 50, 255);

    [MenuItem("Tools/CarRepair/Build Shop Computer")]
    public static void Build()
    {
        var scene = SceneManager.GetActiveScene();
        if (scene.path != ScenePath)
            throw new System.InvalidOperationException("Open " + ScenePath + " before building the shop computer.");

        var desk = GameObject.Find(DeskPath);
        if (desk == null) throw new System.InvalidOperationException("Could not find " + DeskPath);

        var legacyScreen = FindDeep(desk.transform, "Screen");
        if (legacyScreen == null) throw new System.InvalidOperationException("The service desk has no Screen mesh.");

        // The desk model's own screen is replaced by the shop interface. Disable the renderer
        // as well as the object so its mesh can never Z-fight with the new screen.
        foreach (var renderer in legacyScreen.GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
        legacyScreen.gameObject.SetActive(false);

        // The printed work-order card that ships with the desk sits directly in front of the
        // new screen, so it is hidden; the desk still shows its clipboard and ticket stock.
        var ticketText = FindDeep(desk.transform, "Work order");
        if (ticketText != null) ticketText.gameObject.SetActive(false);

        var monitor = NewChild(desk.transform, "ShopComputer", legacyScreen.position, legacyScreen.rotation);
        monitor.transform.localScale = Vector3.one;

        var panel = NewChild(monitor.transform, "Screen panel", Vector3.zero, Quaternion.identity);
        panel.transform.localPosition = Vector3.zero;

        // ---- screen surface -------------------------------------------------------------------
        // Layer the screen along its depth axis with clear gaps. Anything closer than a few
        // millimetres Z-fights in VR, which reads as a flickering screen.
        Surface(panel.transform, "Screen surface", new Vector3(0f, 0f, 0f), new Vector3(.676f, .394f, .004f), ScreenInk);
        Surface(panel.transform, "Screen top rule", new Vector3(0, .178f, -.008f), new Vector3(.676f, .006f, .002f), Amber);
        Surface(panel.transform, "Screen bottom rule", new Vector3(0, -.178f, -.008f), new Vector3(.676f, .006f, .002f), BezelInk);

        // Cells are in metres on the screen plane: (left, bottom, width, height).
        var heading = Label(panel.transform, "Heading", Heading, .026f, Paper, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, true);
        var wallet = Label(panel.transform, "Wallet", Wallet, .024f, Amber, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, true);
        var product = Label(panel.transform, "Product", Product, .032f, Paper, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, false);
        var price = Label(panel.transform, "Price", Price, .030f, Paper, TextAlignmentOptions.MidlineRight, FontStyles.Bold, false);
        var action = Label(panel.transform, "Action", Action, .020f, ScreenInk, TextAlignmentOptions.Center, FontStyles.Bold, false);
        var description = Label(panel.transform, "Description", Description, .015f, Muted, TextAlignmentOptions.TopLeft, FontStyles.Normal, false);
        var status = Label(panel.transform, "Status", Status, .015f, Paper, TextAlignmentOptions.TopLeft, FontStyles.Normal, false);

        // Action reads as a key: paint its backing, then draw the label on top of it.
        var actionKey = Surface(panel.transform, "Buy key", new Vector3(Action.x + Action.z * .5f, Action.y + Action.w * .5f, -.028f),
            new Vector3(Action.z, Action.w, .002f), Amber);
        actionKey.transform.SetSiblingIndex(action.transform.GetSiblingIndex());
        action.transform.localPosition += Vector3.back * .004f;

        // ---- clickable areas ------------------------------------------------------------------
        // Areas are children of the monitor, positioned in its local space (the panel faces -Z).
        // The screen area only covers the product readout above the keys, and sits *behind*
        // the key hit boxes so a ray aimed at a key always reaches the key first.
        var screenHit = NewChild(monitor.transform, "Screen hit area", Vector3.zero, Quaternion.identity).AddComponent<BoxCollider>();
        screenHit.transform.localPosition = new Vector3(0f, .056f, .020f);
        screenHit.transform.localRotation = Quaternion.identity;
        screenHit.size = new Vector3(.676f, .230f, .028f);
        screenHit.center = Vector3.zero;
        screenHit.isTrigger = true;

        var prevLabel = Key(panel.transform, "Prev key", Prev, "<", Paper, TextAlignmentOptions.Center);
        var nextLabel = Key(panel.transform, "Next key", Next, ">", Paper, TextAlignmentOptions.Center);
        var buyLabel = Key(panel.transform, "Buy button", Confirm, "BUY", ScreenInk, TextAlignmentOptions.Center);
        var resetLabel = Key(panel.transform, "Reset button", Reset, "RST", Paper, TextAlignmentOptions.Center);

        var prevHit = HitBox(monitor.transform, prevLabel.transform, Prev, "Prev hit");
        var nextHit = HitBox(monitor.transform, nextLabel.transform, Next, "Next hit");
        var buyHit = HitBox(monitor.transform, buyLabel.transform, Confirm, "Buy hit");
        var resetHit = HitBox(monitor.transform, resetLabel.transform, Reset, "Reset hit");

        var computer = monitor.AddComponent<ShopComputer>();
        // Fields are assigned through SerializedObject by name so the builder only needs the
        // public API of ShopComputer, never its private serialised fields.
        var serialised = new SerializedObject(computer);
        Set(serialised, "screen", screenHit);
        Set(serialised, "resetButton", resetHit);
        Set(serialised, "walletLabel", wallet);
        Set(serialised, "headingLabel", heading);
        Set(serialised, "toolNameLabel", product);
        Set(serialised, "priceLabel", price);
        Set(serialised, "descriptionLabel", description);
        Set(serialised, "actionLabel", action);
        Set(serialised, "statusLabel", status);
        Set(serialised, "resetLabel", resetLabel);
        serialised.ApplyModifiedPropertiesWithoutUndo();

        // The workshop hand interactor fires a push button through its Pressed callback, which
        // covers both a nearby hand touch and a pointing-ray trigger press.
        Simple(screenHit).Pressed = () => computer.Buy();
        Simple(buyHit).Pressed = () => computer.Buy();
        Simple(prevHit).Pressed = () => computer.Cycle(-1);
        Simple(nextHit).Pressed = () => computer.Cycle(1);
        Simple(resetHit).Pressed = computer.ResetShop;

        // ---- shelf ----------------------------------------------------------------------------
        var shelfRoot = BuildShelf(scene);
        Set(new SerializedObject(computer), "shelf", shelfRoot, apply: true);

        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save " + ScenePath);
        AssetDatabase.SaveAssets();
        Debug.Log("Shop computer ready on the service desk. Bought tools appear on the Shelf next to it.");
    }

    static ShopShelf BuildShelf(Scene scene)
    {
        var existing = GameObject.Find("ShopRoot/05_Props/ShopShelf");
        if (existing != null) Object.DestroyImmediate(existing);

        Transform props = null;
        foreach (var root in scene.GetRootGameObjects())
            if (root.name == "ShopRoot") props = root.transform.Find("05_Props");
        if (props == null) throw new System.InvalidOperationException("ShopRoot/05_Props is missing.");

        var shelfGo = new GameObject("ShopShelf");
        shelfGo.transform.SetParent(props, false);
        shelfGo.transform.localPosition = new Vector3(-.86f, 1.196f, -2.860f);
        shelfGo.transform.localRotation = Quaternion.Euler(-9f, 0f, 0f);

        Surface(shelfGo.transform, "Shelf board",
            new Vector3(0, -.026f, 0), new Vector3(1.280f, .020f, .200f), new Color32(52, 77, 84, 255));
        Surface(shelfGo.transform, "Shelf riser",
            new Vector3(0, -.115f, .086f), new Vector3(1.280f, .170f, .016f), new Color32(38, 58, 63, 255));
        Surface(shelfGo.transform, "Shelf lip",
            new Vector3(0, -.010f, -.096f), new Vector3(1.280f, .030f, .012f), new Color32(224, 159, 62, 255));
        foreach (float x in new[] { -.632f, .632f })
            Surface(shelfGo.transform, "Shelf end " + x,
                new Vector3(x, -.068f, 0), new Vector3(.012f, .110f, .200f), new Color32(38, 58, 63, 255));

        var title = Label(shelfGo.transform, "Shelf title", new Vector4(-.620f, .142f, .600f, .054f),
            3.2f, Paper, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, true);
        title.text = "BOUGHT TOOLS";
        var count = Label(shelfGo.transform, "Shelf count", new Vector4(-.620f, .088f, .600f, .044f),
            2.6f, Amber, TextAlignmentOptions.MidlineLeft, FontStyles.Normal, true);
        count.text = "On shelf 0 / 8";

        var shelf = shelfGo.AddComponent<ShopShelf>();
        var shelfFields = new SerializedObject(shelf);
        Set(shelfFields, "title", title);
        Set(shelfFields, "count", count, apply: true);

        // The two captions sit on the riser behind the shelf so they read from the bench side.
        title.transform.localPosition = new Vector3(-.620f, -.020f, .072f);
        count.transform.localPosition = new Vector3(-.620f, -.072f, .072f);
        title.transform.localRotation = count.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        title.fontSize = 3f;
        count.fontSize = 2.4f;
        title.rectTransform.sizeDelta = new Vector2(4.8f, .9f);
        count.rectTransform.sizeDelta = new Vector2(4.8f, .8f);
        title.transform.localScale = count.transform.localScale = Vector3.one * .026f;
        return shelf;
    }

    // ---------------------------------------------------------------------------------------------
    /// <summary>Assigns one serialised field by name, keeping the editor builder decoupled.</summary>
    static void Set(SerializedObject target, string field, Object value, bool apply = false)
    {
        var property = target.FindProperty(field);
        if (property == null)
        {
            Debug.LogWarning("ShopComputerBuilder: no serialised field named '" + field + "'.");
            return;
        }
        property.objectReferenceValue = value;
        if (apply) target.ApplyModifiedPropertiesWithoutUndo();
    }

    static Transform FindDeep(Transform root, string name)
    {
        foreach (var child in root.GetComponentsInChildren<Transform>(true))
            if (child.name == name) return child;
        return null;
    }

    static GameObject NewChild(Transform parent, string name, Vector3 worldPosition, Quaternion worldRotation)
    {
        var child = new GameObject(name);
        child.transform.SetParent(parent, true);
        child.transform.SetPositionAndRotation(worldPosition, worldRotation);
        child.transform.localScale = Vector3.one;
        return child;
    }

    /// <summary>A flat interface plate facing the player (the desk's -Z).</summary>
    static GameObject Surface(Transform parent, string name, Vector3 localPosition, Vector3 size, Color32 color)
    {
        var plate = GameObject.CreatePrimitive(PrimitiveType.Cube);
        plate.name = name;
        plate.transform.SetParent(parent, false);
        plate.transform.localRotation = Quaternion.identity;
        plate.transform.localPosition = localPosition;
        plate.transform.localScale = size;
        Object.DestroyImmediate(plate.GetComponent<BoxCollider>());
        plate.GetComponent<MeshRenderer>().sharedMaterial = WorkshopProps.Finish(color);
        return plate;
    }

    /// <summary>
    /// Builds a world-space caption. TMP resets RectTransform and scale on the object it is
    /// added to, so the TextMeshPro lives on an inner "Text" child and an outer holder carries
    /// the placement and the world-space scale for the requested cell.
    /// </summary>
    static TextMeshPro Label(Transform parent, string name, Vector4 cell, float typeSize, Color32 color,
                             TextAlignmentOptions alignment, FontStyles style, bool localised)
    {
        var holder = new GameObject(name);
        holder.transform.SetParent(parent, false);
        var host = new GameObject("Text");
        host.transform.SetParent(holder.transform, false);

        var label = host.AddComponent<TextMeshPro>();
        label.font = TMP_Settings.defaultFontAsset;
        // Give TMP real copy up front: an empty TMP can inherit stale glyph state in the editor.
        label.text = name;
        label.fontSize = 4f;
        label.fontStyle = style;
        label.alignment = alignment;
        label.color = color;
        label.raycastTarget = false;
        // Auto-sizing would resize the rect behind our back; keep the box fixed instead.
        label.enableAutoSizing = false;
        label.overflowMode = TextOverflowModes.Overflow;
        label.enableWordWrapping = false;

        var rect = label.rectTransform;
        bool leftAligned = alignment == TextAlignmentOptions.MidlineLeft || alignment == TextAlignmentOptions.TopLeft;
        rect.pivot = new Vector2(
            alignment == TextAlignmentOptions.MidlineRight ? 1f : leftAligned ? 0f : .5f, .5f);

        holder.transform.localPosition = new Vector3(
            leftAligned ? cell.x : cell.x + cell.z * .5f,
            cell.y + cell.w * .5f, -.042f);
        holder.transform.localRotation = Quaternion.identity;

        // Measured from TMP: a glyph at fontSize N is about 0.145 * N TMP units tall.
        // With the holder at metresPerUnit, the visible height is 0.145 * N * metresPerUnit.
        if (localised) WorkshopLocale.Apply(label);
        const float metresPerUnit = .01f;
        const float glyphHeightPerPoint = .145f;
        holder.transform.localScale = Vector3.one * metresPerUnit;
        label.fontSize = Mathf.Clamp(typeSize / (glyphHeightPerPoint * metresPerUnit), 1f, 400f);
        var textRect = label.rectTransform;
        textRect.sizeDelta = new Vector2(cell.z / metresPerUnit, cell.w / metresPerUnit);
        return label;
    }

    /// <summary>
    /// Re-applies a caption's scale if anything in between reset it, logging when it had to.
    /// </summary>
    static void Verify(Vector3 textScale, Transform transform)
    {
        if (transform.localScale != textScale)
        {
            Debug.LogWarning("[Shop] Caption " + transform.name + " scale drifted (" +
                             transform.localScale.ToString("F4") + "), restored to " + textScale.ToString("F4"));
            transform.localScale = textScale;
        }
    }

    static TextMeshPro Key(Transform parent, string name, Vector4 cell, string caption, Color32 ink, TextAlignmentOptions alignment)
    {
        // Keys sit a clear 10 mm in front of the screen plate to avoid Z-fighting.
        Surface(parent, name + " face", new Vector3(cell.x + cell.z * .5f, cell.y + cell.w * .5f, -.028f),
            new Vector3(cell.z, cell.w, .002f), KeyFace);
        var label = Label(parent, name + " label", cell, .022f, ink, alignment, FontStyles.Bold, true);
        label.text = caption;
        return label;
    }

    static BoxCollider HitBox(Transform parent, Transform label, Vector4 cell, string name)
    {
        var hit = NewChild(parent, name, label.position, label.rotation).AddComponent<BoxCollider>();
        hit.size = new Vector3(cell.z, cell.w, .050f);
        // Push the key hit boxes toward the player so they are always the closest surface.
        hit.center = new Vector3(0, 0, -.010f);
        hit.isTrigger = true;
        return hit;
    }

    /// <summary>
    /// The workshop runs its own <see cref="WorkshopHandInteractor"/>. It only ever targets
    /// <see cref="WorkshopPushButton"/> (for both the nearby hand and the pointing ray), so the
    /// shop's hit areas have to be push buttons too, not plain interactables.
    /// </summary>
    static WorkshopPushButton Simple(BoxCollider area)
    {
        // Match the rest of the workshop: physical interactables live on Default.
        var host = area.gameObject;
        host.layer = 0;

        // Stop the object while the interaction component is added so its Awake/OnEnable
        // run with the collider already present; that is what registers it with the manager.
        bool wasActive = host.activeSelf;
        host.SetActive(false);

        if (!host.TryGetComponent<WorkshopPushButton>(out var button))
            button = host.AddComponent<WorkshopPushButton>();
        button.interactionLayers = 1;

        if (!host.TryGetComponent<XRPokeFilter>(out var poke))
            poke = host.AddComponent<XRPokeFilter>();
        poke.pokeCollider = area;

        host.SetActive(wasActive);
        return button;
    }
}
