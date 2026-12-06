using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

namespace CarRepair
{
    /// <summary>
    /// Procedural 1984 workshop environment dressing (wainscoting, oil drums, tyre stack, rolling tool chest,
    /// air compressor, bay bollards, wall clock, shop signage, desk monitor/props, and an interactive radio).
    /// All static geometry is combined into 5 material batches with ShadowCastingMode.Off to keep VR draw calls minimal.
    /// </summary>
    public sealed class WorkshopDecor : MonoBehaviour
    {
        static readonly Color Slate = new Color32(41, 49, 53, 255);
        static readonly Color Crimson = new Color32(158, 52, 44, 255);
        static readonly Color Teal = new Color32(54, 134, 128, 255);
        static readonly Color Amber = new Color32(224, 166, 62, 255);
        static readonly Color Steel = new Color32(188, 196, 196, 255);

        WorkshopShift shop;
        readonly Dictionary<Color, List<CombineInstance>> batches = new Dictionary<Color, List<CombineInstance>>();
        readonly List<Mesh> combinedMeshes = new List<Mesh>();
        Mesh boxMesh, cylMesh;
        Transform hourHand, minuteHand, secondHand;
        Renderer radioDialRenderer;
        TextMeshPro radioTag, priceBoardText;
        AudioSource radioAudio;
        AudioClip radioClip;
        bool radioOn = true;

        public void Build(WorkshopShift owner = null)
        {
            shop = owner;
            AcquirePrimitives();
            BuildBackWallArchitecture();
            BuildBackLeftToolCorner();
            BuildBackRightServiceCorner();
            BuildBayPerimeterGrounding();
            BuildServiceDeskProps();
            BuildWallSignageAndClock();
            BuildInteractiveRadio();
            FlushBatches();
            WorkshopLocale.Changed += RefreshLocale;
            RefreshLocale();
        }

        internal void RefreshProgress() => RefreshLocale();

        void AcquirePrimitives()
        {
            var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
            boxMesh = b.GetComponent<MeshFilter>().sharedMesh;
            Destroy(b);
            var c = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            cylMesh = c.GetComponent<MeshFilter>().sharedMesh;
            Destroy(c);
        }

        void Add(Mesh mesh, Vector3 pos, Quaternion rot, Vector3 scale, Color color)
        {
            if (!batches.TryGetValue(color, out var list))
                batches[color] = list = new List<CombineInstance>();
            list.Add(new CombineInstance
            {
                mesh = mesh,
                transform = transform.worldToLocalMatrix * Matrix4x4.TRS(pos, rot, scale)
            });
        }

        void Box(Vector3 pos, Vector3 size, Color color, Quaternion? rot = null) =>
            Add(boxMesh, pos, rot ?? Quaternion.identity, size, color);

        void Cyl(Vector3 pos, float diameter, float height, Color color, Quaternion? rot = null) =>
            Add(cylMesh, pos, rot ?? Quaternion.identity, new Vector3(diameter, height * .5f, diameter), color);

        void BuildBackWallArchitecture()
        {
            // Industrial dado wainscoting + dual vintage workshop stripes along the wide back wall (z = 5.99).
            Box(new Vector3(0f, .56f, 5.99f), new Vector3(15.6f, 1.12f, .05f), Slate);
            Box(new Vector3(0f, 1.14f, 5.98f), new Vector3(15.6f, .06f, .06f), Teal);
            Box(new Vector3(0f, 1.21f, 5.98f), new Vector3(15.6f, .035f, .06f), Amber);

            // Side wall lower trim stripes so left & right walls tie visually into the back wall.
            Box(new Vector3(7.94f, 1.14f, 0f), new Vector3(.05f, .06f, 11.8f), Teal);
            Box(new Vector3(7.94f, 1.21f, 0f), new Vector3(.05f, .035f, 11.8f), Amber);
            Box(new Vector3(-7.94f, 1.14f, -3.2f), new Vector3(.05f, .06f, 5.2f), Teal);

            // Overhead steel pipe conduit below the back wall window + architectural steel wall pilasters.
            Cyl(new Vector3(0f, 1.92f, 5.94f), .045f, 15.2f, Steel, Quaternion.Euler(0, 0, 90f));
            foreach (float px in new[] { -6.1f, -3.05f, 3.05f, 6.1f })
                Box(new Vector3(px, 2.2f, 5.98f), new Vector3(.14f, 4.4f, .09f), Slate);
            // Warm teal accent framing directly under the 01 / SERVICE BAY window sill.
            Box(new Vector3(0f, 2.04f, 5.95f), new Vector3(5.85f, .06f, .06f), Teal);
            Box(new Vector3(0f, 3.88f, 5.95f), new Vector3(5.85f, .06f, .06f), Amber);
        }

        void BuildBackLeftToolCorner()
        {
            // Classic 5-drawer red rolling mechanic chest (right of the left locker, clearly visible on arrival).
            var cab = new Vector3(-3.65f, 0f, 5.18f);
            Box(cab + new Vector3(0f, .52f, 0f), new Vector3(.92f, .90f, .50f), Crimson);
            Box(cab + new Vector3(0f, .98f, 0f), new Vector3(.95f, .04f, .53f), Slate);
            for (int d = 0; d < 5; d++)
            {
                float y = .18f + d * .165f;
                Box(cab + new Vector3(0f, y, -.258f), new Vector3(.80f, .125f, .02f), Crimson);
                Box(cab + new Vector3(0f, y + .035f, -.272f), new Vector3(.74f, .022f, .016f), Steel);
            }
            foreach (float sx in new[] { -.38f, .38f })
                foreach (float sz in new[] { -.18f, .18f })
                    Cyl(cab + new Vector3(sx, .045f, sz), .085f, .05f, Slate, Quaternion.Euler(0, 0, 90f));

            // Top tool chest & oil bottles on top of the roll-cab.
            Box(cab + new Vector3(-.22f, 1.14f, .04f), new Vector3(.38f, .28f, .30f), Slate);
            Box(cab + new Vector3(-.22f, 1.29f, .04f), new Vector3(.16f, .03f, .03f), Steel);
            Box(cab + new Vector3(.20f, 1.12f, -.04f), new Vector3(.12f, .24f, .08f), Amber);
            Box(cab + new Vector3(.35f, 1.11f, .02f), new Vector3(.11f, .22f, .08f), Teal);

            // Stacked spare parts cartons beside the roll-cab.
            var stack = new Vector3(-2.72f, 0f, 5.34f);
            Box(stack + new Vector3(0f, .20f, 0f), new Vector3(.56f, .40f, .44f), Amber);
            Box(stack + new Vector3(0f, .20f, -.225f), new Vector3(.22f, .07f, .01f), Steel);
            Box(stack + new Vector3(.04f, .56f, .02f), new Vector3(.44f, .32f, .38f), Amber, Quaternion.Euler(0, 14f, 0));
        }

        void BuildBackRightServiceCorner()
        {
            // Stack of 3 spare tyres filling the open right-rear floor visible in arrival view.
            var tyres = new Vector3(2.85f, 0f, 5.30f);
            for (int i = 0; i < 3; i++)
            {
                float y = .12f + i * .235f;
                float ox = i == 2 ? .03f : 0f;
                Cyl(tyres + new Vector3(ox, y, 0f), .64f, .22f, Slate);
                Cyl(tyres + new Vector3(ox, y + .005f, 0f), .36f, .225f, Steel);
            }

            // Twin 200L oil drums (teal & crimson with steel stiffening ribs).
            BuildOilDrum(new Vector3(3.66f, 0f, 5.18f), Teal);
            BuildOilDrum(new Vector3(4.36f, 0f, 5.30f), Crimson);

            // Industrial red horizontal air compressor right beside the oil drums.
            var comp = new Vector3(5.05f, 0f, 4.98f);
            Cyl(comp + new Vector3(0f, .36f, 0f), .34f, .82f, Crimson, Quaternion.Euler(0, 0, 90f));
            foreach (float sx in new[] { -.28f, .28f })
            {
                Box(comp + new Vector3(sx, .11f, 0f), new Vector3(.08f, .22f, .34f), Slate);
                Cyl(comp + new Vector3(sx, .08f, -.20f), .16f, .05f, Slate, Quaternion.Euler(90f, 0, 0));
            }
            Box(comp + new Vector3(-.12f, .62f, 0f), new Vector3(.26f, .22f, .22f), Slate);
            Cyl(comp + new Vector3(.18f, .64f, 0f), .18f, .24f, Steel, Quaternion.Euler(0, 0, 90f));
            Cyl(comp + new Vector3(.04f, .78f, -.10f), .09f, .04f, Amber, Quaternion.Euler(90f, 0, 0));
        }

        void BuildOilDrum(Vector3 basePos, Color paint)
        {
            Cyl(basePos + new Vector3(0f, .44f, 0f), .56f, .88f, paint);
            Cyl(basePos + new Vector3(0f, .30f, 0f), .58f, .035f, Steel);
            Cyl(basePos + new Vector3(0f, .58f, 0f), .58f, .035f, Steel);
            Cyl(basePos + new Vector3(0f, .87f, 0f), .58f, .03f, Slate);
            Cyl(basePos + new Vector3(.14f, .90f, -.08f), .07f, .04f, Amber);
        }

        void BuildBayPerimeterGrounding()
        {
            // 3 perimeter safety bollards set wide at the far bay corners (well clear of the service desk, cart, wash rack & walk path).
            Vector3[] corners =
            {
                new Vector3(-3.65f, 0f, 3.85f),
                new Vector3(3.65f, 0f, 3.85f),
                new Vector3(3.65f, 0f, -3.55f)
            };
            foreach (var c in corners)
            {
                Cyl(c + new Vector3(0f, .025f, 0f), .22f, .05f, Slate);
                Cyl(c + new Vector3(0f, .34f, 0f), .10f, .64f, Amber);
                Cyl(c + new Vector3(0f, .54f, 0f), .106f, .09f, Slate);
                Cyl(c + new Vector3(0f, .22f, 0f), .106f, .09f, Slate);
            }

            // Anti-fatigue rubber work mats at the desk and nose approach + flat bay drip tray under the car.
            Box(new Vector3(-2.85f, .004f, -3.72f), new Vector3(1.15f, .008f, .72f), Slate);
            Box(new Vector3(0f, .004f, -3.65f), new Vector3(1.55f, .008f, .68f), Slate);
            Box(new Vector3(0f, .005f, -.65f), new Vector3(.95f, .010f, 1.35f), Slate);
        }

        void BuildServiceDeskProps()
        {
            // Physical retro-industrial terminal frame, keyboard, mouse, coffee mug & stack of manuals on ServiceDesk.
            var desk = new Vector3(-2.85f, 1.03f, -2.88f);
            // Monitor pedestal + angled housing sitting behind the interactive overlay space.
            Box(desk + new Vector3(0f, .02f, .16f), new Vector3(.30f, .03f, .20f), Slate);
            Box(desk + new Vector3(0f, .13f, .18f), new Vector3(.08f, .22f, .07f), Slate);
            Box(desk + new Vector3(0f, .30f, .15f), new Vector3(.62f, .38f, .06f), Slate);
            Box(desk + new Vector3(0f, .30f, .118f), new Vector3(.56f, .32f, .01f), Teal);
            // Keyboard & mouse on desk surface.
            Box(desk + new Vector3(-.04f, .016f, -.08f), new Vector3(.42f, .024f, .14f), Steel, Quaternion.Euler(6f, 0, 0));
            Box(desk + new Vector3(.26f, .015f, -.08f), new Vector3(.065f, .024f, .105f), Slate);
            // Mechanic coffee mug & stacked service binder on the side of the desk.
            Cyl(desk + new Vector3(-.44f, .052f, -.04f), .078f, .104f, Crimson);
            Box(desk + new Vector3(.46f, .024f, .05f), new Vector3(.22f, .048f, .28f), Amber, Quaternion.Euler(0, -12f, 0));
            Box(desk + new Vector3(.45f, .064f, .06f), new Vector3(.21f, .032f, .26f), Teal, Quaternion.Euler(0, -4f, 0));
        }

        void BuildWallSignageAndClock()
        {
            // Framed service menu & shop motto board on the right back wall (fills empty beige space cleanly).
            var boardPos = new Vector3(4.25f, 2.45f, 5.95f);
            Box(boardPos, new Vector3(1.62f, 1.04f, .04f), Slate);
            Box(boardPos + new Vector3(0f, .44f, -.025f), new Vector3(1.52f, .08f, .02f), Amber);
            Box(boardPos + new Vector3(0f, -.44f, -.025f), new Vector3(1.52f, .04f, .02f), Teal);
            priceBoardText = WorkshopProps.Label(transform, "", boardPos + new Vector3(0f, -.02f, -.03f), .075f);
            priceBoardText.rectTransform.sizeDelta = new Vector2(1.42f / priceBoardText.transform.localScale.x, .82f / priceBoardText.transform.localScale.y);
            priceBoardText.alignment = TextAlignmentOptions.Center;
            priceBoardText.color = Color.white;
            WorkshopLocale.Apply(priceBoardText);

            // Vintage circular wall clock on the left back wall (x = -4.25, y = 2.65, z = 5.95).
            var clockPos = new Vector3(-4.25f, 2.65f, 5.95f);
            Cyl(clockPos, .62f, .06f, Slate, Quaternion.Euler(90f, 0, 0));
            Cyl(clockPos + new Vector3(0f, 0f, -.032f), .54f, .012f, Steel, Quaternion.Euler(90f, 0, 0));
            for (int h = 0; h < 12; h++)
            {
                float a = h * 30f * Mathf.Deg2Rad;
                var tickPos = clockPos + new Vector3(Mathf.Sin(a) * .22f, Mathf.Cos(a) * .22f, -.042f);
                Box(tickPos, new Vector3(h % 3 == 0 ? .022f : .012f, h % 3 == 0 ? .055f : .032f, .01f),
                    h % 3 == 0 ? Crimson : Slate, Quaternion.Euler(0, 0, -h * 30f));
            }
            var clockRoot = WorkshopProps.Node(transform, "Workshop wall clock", clockPos + new Vector3(0f, 0f, -.048f)).transform;
            hourHand = MakeClockHand(clockRoot, "Hour hand", .14f, .018f, Slate);
            minuteHand = MakeClockHand(clockRoot, "Minute hand", .20f, .013f, Slate);
            secondHand = MakeClockHand(clockRoot, "Second hand", .21f, .007f, Crimson);
        }

        static Transform MakeClockHand(Transform parent, string name, float length, float width, Color color)
        {
            var pivot = WorkshopProps.Node(parent, name, Vector3.zero).transform;
            var bar = WorkshopProps.Box(pivot, "Needle", new Vector3(0f, length * .42f, 0f), new Vector3(width, length, .006f), color);
            bar.GetComponent<Collider>().enabled = false;
            bar.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            return pivot;
        }

        void BuildInteractiveRadio()
        {
            // Retro mechanic radio resting on the corner of the ServiceDesk so players can toggle chill workshop music.
            var pos = new Vector3(-3.32f, 1.11f, -2.78f);
            var host = WorkshopProps.Node(transform, "Workshop vintage radio", pos).transform;
            var radioRot = Quaternion.Euler(0f, 18f, 0f);
            host.localRotation = radioRot;
            var body = WorkshopProps.Box(host, "Radio chassis", Vector3.zero, new Vector3(.26f, .15f, .11f), Teal);
            body.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            WorkshopProps.Button(body, ToggleRadio);

            // Batch the static grill and antenna into the combined decor meshes to save draw calls.
            Box(pos + radioRot * new Vector3(-.05f, -.01f, -.058f), new Vector3(.12f, .095f, .008f), Slate, radioRot);
            Cyl(pos + radioRot * new Vector3(.09f, .19f, .03f), .006f, .26f, Steel, radioRot);

            var dial = WorkshopProps.Box(host, "Tuner dial", new Vector3(.068f, .022f, -.058f), new Vector3(.085f, .036f, .008f), radioOn ? Amber : Slate);
            dial.GetComponent<Collider>().enabled = false;
            dial.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            radioDialRenderer = dial.GetComponent<Renderer>();

            radioTag = WorkshopProps.Label(host, "", new Vector3(0f, .115f, -.03f), .016f);
            radioTag.color = Amber;
            WorkshopLocale.Apply(radioTag);

            try
            {
                radioClip = BuildGarageRadioLoop();
                radioAudio = host.gameObject.AddComponent<AudioSource>();
                radioAudio.clip = radioClip;
                radioAudio.loop = true;
                radioAudio.playOnAwake = false;
                radioAudio.spatialBlend = .75f;
                radioAudio.minDistance = 1.5f;
                radioAudio.maxDistance = 12f;
                radioAudio.volume = .048f;
                if (radioOn && WorkshopAtmosphere.SoundEnabled) radioAudio.Play();
            }
            catch { }
        }

        void ToggleRadio()
        {
            radioOn = !radioOn;
            if (radioDialRenderer) radioDialRenderer.sharedMaterial = WorkshopProps.Finish(radioOn ? Amber : Slate);
            if (radioAudio)
            {
                if (radioOn && WorkshopAtmosphere.SoundEnabled && !(shop && shop.Paused)) radioAudio.Play();
                else radioAudio.Stop();
            }
            RefreshLocale();
        }

        static AudioClip BuildGarageRadioLoop()
        {
            const int rate = 22050;
            const float bpm = 96f;
            float beat = 60f / bpm;
            float seconds = beat * 16f; // 4-bar warm chill electric-piano loop
            int count = Mathf.RoundToInt(rate * seconds);
            var data = new float[count];
            float[][] chords =
            {
                new[] { 196.00f, 246.94f, 293.66f, 369.99f }, // Gmaj7
                new[] { 164.81f, 196.00f, 246.94f, 293.66f }, // Em7
                new[] { 130.81f, 196.00f, 246.94f, 329.63f }, // Cmaj7
                new[] { 146.83f, 220.00f, 261.63f, 329.63f }, // D9sus
            };
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)rate;
                int bar = Mathf.Clamp((int)(t / (beat * 4f)), 0, 3);
                float barT = t - bar * beat * 4f;
                float beatT = t % beat;
                var chord = chords[bar];
                float pad = 0f;
                for (int n = 0; n < chord.Length; n++)
                    pad += Mathf.Sin(2f * Mathf.PI * chord[n] * t) * .16f + Mathf.Sin(2f * Mathf.PI * chord[n] * 2f * t) * .03f;
                float chordEnv = Mathf.Min(1f, barT * 14f) * Mathf.Exp(-barT * .72f);
                float bass = Mathf.Sin(2f * Mathf.PI * (chord[0] * .5f) * t) * Mathf.Exp(-beatT * 4.5f) * .24f;
                data[i] = Mathf.Clamp(pad * chordEnv + bass, -1f, 1f) * .65f;
            }
            var clip = AudioClip.Create("Garage vintage radio", count, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        void FlushBatches()
        {
            int idx = 0;
            foreach (var pair in batches)
            {
                var mesh = new Mesh { name = "Workshop decor batch " + (++idx) };
                mesh.CombineMeshes(pair.Value.ToArray(), true, true, false);
                mesh.RecalculateBounds();
                combinedMeshes.Add(mesh);
                var go = WorkshopProps.Node(transform, mesh.name, Vector3.zero);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = WorkshopProps.Finish(pair.Key);
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
            batches.Clear();
        }

        void RefreshLocale()
        {
            if (priceBoardText)
            {
                WorkshopLocale.Apply(priceBoardText);
                var run = shop ? shop.Run : null;
                string c0 = run != null && run.HasDelivered(0) ? "✓" : "○";
                string c1 = run != null && run.HasDelivered(1) ? "✓" : "○";
                string c2 = run != null && run.HasDelivered(2) ? "✓" : "○";
                int earned = run != null ? run.TotalEarned : 0;
                int up = run != null ? run.UpgradedCount : 0;
                int done = run != null ? run.CompletedCount : 0;
                priceBoardText.text = WorkshopLocale.Tr(
                    $"ASHFORD GARAGE · SHIFT GOALS\n{c0} Sedan ${ShiftRun.BasePayouts[0]}   {c1} Executive ${ShiftRun.BasePayouts[1]}   {c2} Fleet ${ShiftRun.BasePayouts[2]}\n\nCars {done}/3   Earned ${earned}/${ShiftRun.RevenueGoalTarget}   Upgrades {up}/{ShiftRun.UpgradeGoalTarget}",
                    $"阿什福德车库 · 今日班次目标\n{c0} 经典轿车 ${ShiftRun.BasePayouts[0]}   {c1} 行政版 ${ShiftRun.BasePayouts[1]}   {c2} 商用版 ${ShiftRun.BasePayouts[2]}\n\n修车 {done}/3   营收 ${earned}/${ShiftRun.RevenueGoalTarget}   升级 {up}/{ShiftRun.UpgradeGoalTarget}");
            }
            if (radioTag)
            {
                WorkshopLocale.Apply(radioTag);
                radioTag.text = radioOn
                    ? WorkshopLocale.Tr("RADIO ON", "收音机：开")
                    : WorkshopLocale.Tr("RADIO OFF", "收音机：关");
            }
        }

        void Update()
        {
            if (hourHand)
            {
                var now = System.DateTime.Now;
                float sec = now.Second + now.Millisecond * .001f;
                float min = now.Minute + sec / 60f;
                float hr = (now.Hour % 12) + min / 60f;
                secondHand.localRotation = Quaternion.Euler(0f, 0f, -sec * 6f);
                minuteHand.localRotation = Quaternion.Euler(0f, 0f, -min * 6f);
                hourHand.localRotation = Quaternion.Euler(0f, 0f, -hr * 30f);
            }
            if (radioAudio && radioOn)
            {
                bool shouldPlay = WorkshopAtmosphere.SoundEnabled && !(shop && shop.Paused);
                if (!shouldPlay && radioAudio.isPlaying) radioAudio.Pause();
                else if (shouldPlay && !radioAudio.isPlaying) radioAudio.Play();
            }
        }

        void OnDestroy()
        {
            WorkshopLocale.Changed -= RefreshLocale;
            for (int i = 0; i < combinedMeshes.Count; i++)
                if (combinedMeshes[i]) Destroy(combinedMeshes[i]);
            if (radioClip) Destroy(radioClip);
        }
    }
}
