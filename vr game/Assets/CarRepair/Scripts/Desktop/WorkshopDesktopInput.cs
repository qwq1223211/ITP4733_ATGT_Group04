using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.XR;

namespace CarRepair
{
    /// <summary>
    /// Keyboard and mouse test input for the workshop. The hand interactors and the main
    /// menu read the shipped Input System devices (XRController.leftHand / rightHand and
    /// the grip, trigger, face-button and thumbstick controls on them). This component
    /// registers one simulated controller layout with the LeftHand / RightHand usages and
    /// writes its state every frame, so the same gameplay code runs without a headset.
    /// </summary>
    [DefaultExecutionOrder(-250)]
    public sealed class WorkshopDesktopInput : MonoBehaviour
    {
        /// <summary>
        /// Set while a desktop session drives the hands. The hand interactors then treat the
        /// simulated controllers as tracked even though the Input System keeps clearing the
        /// device tracking flag, which would otherwise block every grab.
        /// </summary>
        public static bool DrivesHands { get; private set; }

        public const string LayoutName = "KeyboardTestController";

        static bool layoutRegistered;
        static bool layoutFailed;

        readonly List<XRController> hands = new List<XRController>(2);
        readonly List<InputControl> grips = new List<InputControl>(2);
        readonly List<InputControl> gripsPressed = new List<InputControl>(2);
        readonly List<InputControl> triggerComponents = new List<InputControl>(2);
        readonly List<InputControl> triggersPressed = new List<InputControl>(2);
        readonly List<InputControl> primaries = new List<InputControl>(2);
        readonly List<InputControl> secondaries = new List<InputControl>(2);
        readonly List<InputControl> sticks = new List<InputControl>(2);
        readonly List<InputControl> stickButtons = new List<InputControl>(2);

        readonly Vector3[] handPosition = new Vector3[2];
        readonly Quaternion[] handRotation = new Quaternion[2];
        readonly float[] handGrip = new float[2];
        readonly float[] handTrigger = new float[2];
        readonly bool[] handPrimary = new bool[2];
        readonly bool[] handSecondary = new bool[2];
        readonly Vector2[] handStick = new Vector2[2];

        WorkshopDesktopRig desktop;
        XRHMD headset;
        Transform headMarker;
        Vector3 headPosition;
        Quaternion headRotation = Quaternion.identity;
        bool active;
        long headEvents;

        /// <summary>True once the simulated headset has delivered its first tracked pose.</summary>
        public bool HeadTracking => headEvents > 0;

        public static bool Available
        {
            get
            {
#if USE_INPUT_SYSTEM_POSE_CONTROL
                return true;
#else
                return false;
#endif
            }
        }

        public bool Ready { get; private set; }
        /// <summary>Pose staged for each simulated hand, in the tracking space.</summary>
        public Pose[] DeviceHandPoses { get; } = new Pose[2];

        /// <summary>Takes an extra device-space hand offset from a scripted check.</summary>
        public void StageHand(int side, Vector3 devicePosition)
        {
            if (side < 0 || side > 1) return;
            DeviceHandPoses[side] = new Pose(devicePosition, DeviceHandPoses[side].rotation);
        }
        /// <summary>Unscaled time of the last hand pose the Input System actually sampled.</summary>
        public float LastHandSample { get; private set; } = float.NegativeInfinity;

        /// <summary>The staged device-space pose for one hand, used when the device stalls.</summary>
        public Vector3 DevicePositionFor(int side) => handPosition[side];

        // Automation hook: jumps a hand to a device-space point right away, bypassing the
        // staged pipeline, to verify the interaction wiring end to end.
        public void SnapHand(WorkshopPlayer player, int side, Vector3 devicePosition)
        {
            if (!player) return;
            var hand = side == 0 ? player.LeftHand : player.RightHand;
            if (!hand || !hand.parent) return;
            hand.position = hand.parent.position + hand.parent.rotation * devicePosition;
        }

        // Temporary diagnostics: reports whether the hands end the frame on the staged pose.
        int verifyFrame = -1;
        public void VerifyHands(WorkshopPlayer player, int frame)
        {
            if (frame == verifyFrame || player == null) return;
            verifyFrame = frame;
            if (frame % 60 != 0) return;
            var hand = player.RightHand;
            if (!hand || !hand.parent) return;
            Vector3 want = hand.parent.TransformPoint(DeviceHandPoses[1].position);
            Debug.Log("hand check | staged=" + DeviceHandPoses[1].position + " want=" + want + " actual=" + hand.position + " off=" + (hand.position - want).magnitude.ToString("0.000"));
        }

        // Updates run in the dynamic update with unscaled timestamps, so the workshop slowing
        // or pausing the game clock never stalls the keyboard or the simulated controllers.
        static readonly InputSettings.UpdateMode EventUpdateMode = InputSettings.UpdateMode.ProcessEventsInDynamicUpdate;

        public void Setup(WorkshopDesktopRig rig)
        {
            desktop = rig;
            InputSystem.settings.updateMode = EventUpdateMode;
            if (!Available)
            {
                Debug.LogWarning("Keyboard test: XR support is disabled in this project, so simulated controllers cannot be created.");
                return;
            }
            if (!RegisterLayout())
            {
                Debug.LogWarning("Keyboard test: the simulated controller layout could not be registered.");
                return;
            }
            active = true;
            RemoveStale();
            DrivesHands = true;
            AddController("Keyboard test left controller", 0);
            AddController("Keyboard test right controller", 1);
            headset = InputSystem.AddDevice<XRHMD>("Keyboard test headset");
            headMarker = new GameObject("Keyboard test eye").transform;
            desktop.TrackPose(headMarker);
            InputSystem.onEvent += Write;
            Ready = hands.Count == 2 && hands[0].added && hands[1].added;
            if (!Ready) Debug.LogWarning("Keyboard test: the simulated controllers were not registered.");
            else Debug.Log("Keyboard test input ready | left=" + hands[0].path + " | right=" + hands[1].path);
        }

        // A play mode restart keeps the Input System alive, so devices left over from the
        // previous run are removed before new ones are added.
        static void RemoveStale()
        {
            foreach (var device in InputSystem.devices.ToArray())
            {
                if (device == null) continue;
                if (device.path.StartsWith("/Keyboard test") || device.path.StartsWith("/probe ")) InputSystem.RemoveDevice(device);
            }
        }

        static bool RegisterLayout()
        {
            if (layoutRegistered) return true;
            if (layoutFailed) return false;
            try
            {
                if (InputSystem.LoadLayout(LayoutName) == null)
                {
                    var parsed = UnityEngine.InputSystem.Layouts.InputControlLayout.FromJson(LayoutJson);
                    if (parsed == null || parsed.name != LayoutName) throw new System.InvalidOperationException("Layout JSON was rejected.");
                    InputSystem.RegisterLayoutOverride(LayoutJson, LayoutName);
                }
                layoutRegistered = true;
            }
            catch (System.Exception error)
            {
                layoutFailed = true;
                Debug.LogWarning("Keyboard test: " + error.Message);
            }
            return layoutRegistered;
        }

        static string Control(string name, string layout, string usage) =>
            "{ \"name\": \"" + name + "\", \"layout\": \"" + layout + "\", \"usage\": \"" + usage + "\", \"alias\": \"\", " +
            "\"useStateFrom\": \"\", \"offset\": 4294967295, \"bit\": 4294967295, \"sizeInBits\": 0, \"format\": \"\", " +
            "\"arraySize\": 0, \"usages\": [], \"aliases\": [], \"parameters\": \"\", \"processors\": \"\", \"displayName\": \"\", " +
            "\"shortDisplayName\": \"\", \"noisy\": false, \"dontReset\": false, \"synthetic\": false, \"defaultState\": \"\", " +
            "\"minValue\": \"\", \"maxValue\": \"\" }";

        static readonly string LayoutJson =
            "{ \"name\": \"" + LayoutName + "\", \"extend\": \"XRController\", \"extendMultiple\": [], \"format\": \"\", " +
            "\"beforeRender\": \"\", \"runInBackground\": \"\", \"commonUsages\": [], \"displayName\": \"Keyboard test controller\", " +
            "\"description\": \"\", \"type\": \"\", \"variant\": \"\", \"isGenericTypeOfDevice\": true, \"hideInUI\": false, \"controls\": [" +
            Control("grip", "Axis", "Grip") + ", " +
            Control("gripPressed", "Button", "") + ", " +
            Control("trigger", "Axis", "Trigger") + ", " +
            Control("triggerPressed", "Button", "") + ", " +
            Control("primaryButton", "Button", "") + ", " +
            Control("secondaryButton", "Button", "") + ", " +
            Control("menu", "Button", "") + ", " +
            Control("primary2DAxis", "Vector2", "Primary2DAxis") + ", " +
            Control("primary2DAxisClick", "Button", "") + "] }";

        void AddController(string name, int side)
        {
            var device = InputSystem.AddDevice<XRController>(name);
            InputSystem.SetDeviceUsage(device, side == 0 ? CommonUsages.LeftHand : CommonUsages.RightHand);
            hands.Add(device);
            grips.Add(device.TryGetChildControl<AxisControl>("grip"));
            gripsPressed.Add(device.TryGetChildControl<ButtonControl>("gripPressed"));
            triggerComponents.Add(device.TryGetChildControl<AxisControl>("trigger"));
            triggersPressed.Add(device.TryGetChildControl<ButtonControl>("triggerPressed"));
            primaries.Add(device.TryGetChildControl<ButtonControl>("primaryButton"));
            secondaries.Add(device.TryGetChildControl<ButtonControl>("secondaryButton"));
            sticks.Add(device.TryGetChildControl<Vector2Control>("primary2DAxis"));
            stickButtons.Add(device.TryGetChildControl<ButtonControl>("primary2DAxisClick"));
        }

        public void Remove()
        {
            active = false;
            Ready = false;
            DrivesHands = false;
            InputSystem.onEvent -= Write;
            foreach (var device in hands) if (device != null && device.added) InputSystem.RemoveDevice(device);
            hands.Clear();
            if (headset != null && headset.added) InputSystem.RemoveDevice(headset);
            headset = null;
            if (headMarker) Destroy(headMarker.gameObject);
            headMarker = null;
            grips.Clear(); gripsPressed.Clear(); triggerComponents.Clear(); triggersPressed.Clear();
            primaries.Clear(); secondaries.Clear(); sticks.Clear(); stickButtons.Clear();
        }

        void Drive()
        {
            if (!desktop) return;
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            // 1 / 2 select the hand the mouse steers; without a raised hand the mouse clicks nothing.
            int activeHand = keyboard == null ? -1 : keyboard.digit1Key.isPressed ? 0 : keyboard.digit2Key.isPressed ? 1 : -1;
            bool click = mouse != null && mouse.leftButton.isPressed;
            bool triggerKey = keyboard != null && keyboard.spaceKey.isPressed;
            bool gripKey = keyboard != null && keyboard.xKey.isPressed;
            bool helpKey = keyboard != null && keyboard.rKey.isPressed;
            bool panelKey = keyboard != null && keyboard.gKey.isPressed;
            Vector2 stick = Vector2.zero;
            if (keyboard != null)
            {
                if (keyboard.upArrowKey.isPressed) stick.y += 1f;
                if (keyboard.downArrowKey.isPressed) stick.y -= 1f;
                if (keyboard.rightArrowKey.isPressed) stick.x += 1f;
                if (keyboard.leftArrowKey.isPressed) stick.x -= 1f;
            }
            // The scripted pose and buttons are staged here and applied to every state event
            // for the simulated devices in Write, which is where Input System lets events change.
            for (int side = 0; side < hands.Count; side++)
            {
                var anchor = side == 0 ? desktop.LeftHand : desktop.RightHand;
                bool selected = activeHand == side;
                bool held = selected && (click || desktop.HandClosed(side));
                bool resting = !desktop.Aiming;
                handPosition[side] = resting ? desktop.RestDevicePosition(side) : desktop.ToDevicePosition(anchor.position);
                handRotation[side] = desktop.ToDeviceRotation(anchor.rotation);
                // The stored pose is re-applied after the XR processors run, so the keyboard and
                // mouse pose always wins over the sampled device state.
                DeviceHandPoses[side] = new Pose(handPosition[side], handRotation[side]);
                bool pressed = triggerKey || (selected && mouse != null && mouse.rightButton.isPressed);
                bool gripDown = held || gripKey;
                handGrip[side] = gripDown ? 1f : 0f;
                handTrigger[side] = pressed ? 1f : 0f;
                handPrimary[side] = helpKey;
                handSecondary[side] = panelKey;
                handStick[side] = stick;
            }
            headRotation = headMarker ? headMarker.localRotation : Quaternion.identity;
            headPosition = headMarker ? headMarker.localPosition : Vector3.zero;
            for (int side = 0; side < hands.Count; side++) Send(hands[side]);
            if (headset != null) Send(headset);
        }

        // Inactive devices do not send state events on their own, so one state event per frame
        // carries the staged values for each simulated device.
        static void Send(InputDevice device)
        {
            if (device == null || !device.added) return;
            using (StateEvent.From(device, out var eventPtr)) InputSystem.QueueEvent(eventPtr);
        }

        // Input events are stamped with the unscaled clock, so a stalled game clock never
        // freezes the simulated controllers.
        void FixedUpdate()
        {
            if (!active) return;
            Drive();
        }

        void Update()
        {
            if (!active) return;
            // The stage is written by the event handler, so it is refreshed right before the
            // events go out to be applied in the same update.
            if (desktop) desktop.SyncPose();
            Drive();
            // Inactive devices stop reporting once they look disconnected, so one idle state
            // event per frame keeps the simulated controllers alive and refreshed.
            foreach (var hand in hands) Send(hand);
            if (headset != null) Send(headset);
            // The tracking flags live in the device base state and the XR pipeline keeps
            // clearing them, so every state event is rewritten while it is processed.
            foreach (var hand in hands) Send(hand);
            if (headset != null) Send(headset);
        }

        void Write(InputEventPtr eventPtr, InputDevice device)
        {
            if (!active) return;
            int side = hands.IndexOf(device as XRController);
            if (side >= 0)
            {
                LastHandSample = Time.unscaledTime;
                WriteValue(eventPtr, hands[side].isTracked, 1f);
                WriteValue(eventPtr, hands[side].trackingState, 3f);
                WriteValue(eventPtr, hands[side].devicePosition, handPosition[side]);
                WriteValue(eventPtr, hands[side].deviceRotation, handRotation[side]);
                WriteValue(eventPtr, grips[side], handGrip[side]);
                WriteValue(eventPtr, triggerComponents[side], handTrigger[side]);
                WriteValue(eventPtr, gripsPressed[side], handGrip[side]);
                WriteValue(eventPtr, triggersPressed[side], handTrigger[side]);
                WriteValue(eventPtr, primaries[side], handPrimary[side]);
                WriteValue(eventPtr, secondaries[side], handSecondary[side]);
                WriteValue(eventPtr, sticks[side], handStick[side]);
                WriteValue(eventPtr, stickButtons[side], false);
            }
            headEvents++;
            if (device == headset)
            {
                WriteValue(eventPtr, headset.isTracked, 1f);
                WriteValue(eventPtr, headset.trackingState, 3f);
                WriteValue(eventPtr, headset.devicePosition, headPosition);
                WriteValue(eventPtr, headset.deviceRotation, headRotation);
            }
        }

        static void WriteValue(InputEventPtr eventPtr, InputControl control, float value)
        {
            if (control != null) InputControlExtensions.WriteValueFromObjectIntoEvent(control, eventPtr, value);
        }

        static void WriteValue(InputEventPtr eventPtr, InputControl control, bool value)
        {
            if (control != null) InputControlExtensions.WriteValueFromObjectIntoEvent(control, eventPtr, value ? 1f : 0f);
        }

        static void WriteValue(InputEventPtr eventPtr, InputControl control, Vector2 value)
        {
            if (control != null) InputControlExtensions.WriteValueFromObjectIntoEvent(control, eventPtr, value);
        }

        static void WriteValue(InputEventPtr eventPtr, InputControl control, Vector3 value)
        {
            if (control != null) InputControlExtensions.WriteValueFromObjectIntoEvent(control, eventPtr, value);
        }

        static void WriteValue(InputEventPtr eventPtr, InputControl control, Quaternion value)
        {
            if (control != null) InputControlExtensions.WriteValueFromObjectIntoEvent(control, eventPtr, value);
        }

    }
}
