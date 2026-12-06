using UnityEngine;

namespace CarRepair
{
    /// <summary>Synthesized workshop room tone, tactile UI clicks, milestone chimes, and celebration sparks.</summary>
    public sealed class WorkshopAtmosphere : MonoBehaviour
    {
        const int SampleRate = 22050;
        const float BaseAmbientVolume = .072f;
        const float PausedAmbientVolume = .024f;

        static WorkshopAtmosphere current;
        static bool soundEnabled = true;

        AudioSource ambientSource, sfxSource;
        AudioClip ambientClip, uiClickClip, milestoneClip, fanfareClip;
        AudioClip newOrderClip, purchaseClip, shutterClip, ratchetClip, hoodClunkClip, coolantClip;
        AudioClip engineArrivalClip, engineHealthyClip, toolDropClip, forcePullClip;
        ParticleSystem celebrationFx;
        Material particleMaterial;
        float ambientVolume = BaseAmbientVolume;

        public static bool SoundEnabled
        {
            get => soundEnabled;
            set
            {
                soundEnabled = value;
                if (current && current.ambientSource)
                {
                    if (value && !current.ambientSource.isPlaying) current.ambientSource.Play();
                    else if (!value && current.ambientSource.isPlaying) current.ambientSource.Pause();
                }
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatic()
        {
            current = null;
            soundEnabled = true;
        }

        void Awake()
        {
            current = this;
            soundEnabled = WorkshopSettings.SoundEnabled;
            try
            {
                ambientClip = BuildAmbientBed();
                uiClickClip = BuildUiClick();
                milestoneClip = BuildChime(new[] { 523.25f, 659.25f, 783.99f }, .085f, .24f, .22f);
                fanfareClip = BuildChime(new[] { 523.25f, 659.25f, 783.99f, 1046.50f }, .095f, .34f, .26f);
                newOrderClip = BuildChime(new[] { 783.99f, 1046.50f }, .09f, .22f, .20f);
                purchaseClip = BuildChime(new[] { 659.25f, 880.00f, 1318.51f }, .075f, .26f, .24f);
                shutterClip = BuildShutterTransition();
                ratchetClip = BuildRatchetClick();
                hoodClunkClip = BuildHoodClunk();
                coolantClip = BuildCoolantFlow();
                engineArrivalClip = BuildEngineArrival();
                engineHealthyClip = BuildEngineStartHealthy();
                toolDropClip = BuildToolDrop();
                forcePullClip = BuildForcePull();

                ambientSource = gameObject.AddComponent<AudioSource>();
                ambientSource.clip = ambientClip;
                ambientSource.loop = true;
                ambientSource.playOnAwake = false;
                ambientSource.spatialBlend = 0f;
                ambientSource.ignoreListenerPause = true;
                ambientSource.volume = soundEnabled ? BaseAmbientVolume : 0f;
                if (soundEnabled) ambientSource.Play();

                sfxSource = gameObject.AddComponent<AudioSource>();
                sfxSource.playOnAwake = false;
                sfxSource.spatialBlend = 0f;
                sfxSource.ignoreListenerPause = true;
            }
            catch
            {
                // Headless or audio-disabled environments safely stay silent.
            }

            BuildCelebrationParticles();
        }

        void Update()
        {
            if (!ambientSource) return;
            float target = !soundEnabled ? 0f : Time.timeScale < .1f ? PausedAmbientVolume : BaseAmbientVolume;
            ambientVolume = Mathf.MoveTowards(ambientVolume, target, Time.unscaledDeltaTime * .25f);
            ambientSource.volume = ambientVolume;
        }

        public static void PlayUiClick()
        {
            if (!soundEnabled || !current || !current.sfxSource || !current.uiClickClip) return;
            current.sfxSource.pitch = Random.Range(.94f, 1.06f);
            current.sfxSource.PlayOneShot(current.uiClickClip, .28f);
        }

        public static void PlayToolDrop(float impactSpeed = 1f)
        {
            if (!soundEnabled || !current || !current.sfxSource || !current.toolDropClip) return;
            current.sfxSource.pitch = Random.Range(.88f, 1.12f);
            float vol = Mathf.Clamp(impactSpeed * .24f, .14f, .44f);
            current.sfxSource.PlayOneShot(current.toolDropClip, vol);
        }

        public static void PlayForcePull()
        {
            if (!soundEnabled || !current || !current.sfxSource || !current.forcePullClip) return;
            current.sfxSource.pitch = Random.Range(.96f, 1.06f);
            current.sfxSource.PlayOneShot(current.forcePullClip, .32f);
        }

        public static void CelebrateStep(Vector3 worldPosition)
        {
            if (!current) return;
            if (soundEnabled && current.sfxSource && current.milestoneClip)
            {
                current.sfxSource.pitch = Random.Range(.98f, 1.03f);
                current.sfxSource.PlayOneShot(current.milestoneClip, .42f);
            }
            current.Burst(worldPosition, 18, .95f);
        }

        public static void CelebrateHandover(Vector3 worldPosition)
        {
            if (!current) return;
            if (soundEnabled && current.sfxSource && current.fanfareClip)
            {
                current.sfxSource.pitch = 1f;
                current.sfxSource.PlayOneShot(current.fanfareClip, .55f);
            }
            current.Burst(worldPosition, 34, 1.35f);
        }

        public static void PlayNewOrder()
        {
            if (!soundEnabled || !current || !current.sfxSource || !current.newOrderClip) return;
            current.sfxSource.pitch = 1f;
            current.sfxSource.PlayOneShot(current.newOrderClip, .34f);
        }

        public static void PlayPurchase(Vector3 worldPosition)
        {
            if (!current) return;
            if (soundEnabled && current.sfxSource && current.purchaseClip)
            {
                current.sfxSource.pitch = 1f;
                current.sfxSource.PlayOneShot(current.purchaseClip, .44f);
            }
            current.Burst(worldPosition, 22, 1.05f);
        }

        public static void PlayShutterTransition()
        {
            if (!soundEnabled || !current || !current.sfxSource || !current.shutterClip) return;
            current.sfxSource.pitch = Random.Range(.95f, 1.04f);
            current.sfxSource.PlayOneShot(current.shutterClip, .28f);
        }

        public static void PlayRatchetClick()
        {
            if (!soundEnabled || !current || !current.sfxSource || !current.ratchetClip) return;
            current.sfxSource.pitch = Random.Range(.92f, 1.10f);
            current.sfxSource.PlayOneShot(current.ratchetClip, .38f);
        }

        public static void PlayHoodClunk()
        {
            if (!soundEnabled || !current || !current.sfxSource || !current.hoodClunkClip) return;
            current.sfxSource.pitch = Random.Range(.94f, 1.04f);
            current.sfxSource.PlayOneShot(current.hoodClunkClip, .42f);
        }

        public static void PlayCoolantFlow()
        {
            if (!soundEnabled || !current || !current.sfxSource || !current.coolantClip) return;
            current.sfxSource.pitch = Random.Range(.95f, 1.06f);
            current.sfxSource.PlayOneShot(current.coolantClip, .32f);
        }

        public static void PlayEngineArrival()
        {
            if (!soundEnabled || !current || !current.sfxSource || !current.engineArrivalClip) return;
            current.sfxSource.pitch = 1f;
            current.sfxSource.PlayOneShot(current.engineArrivalClip, .28f);
        }

        public static void PlayEngineStartHealthy()
        {
            if (!soundEnabled || !current || !current.sfxSource || !current.engineHealthyClip) return;
            current.sfxSource.pitch = 1f;
            current.sfxSource.PlayOneShot(current.engineHealthyClip, .34f);
        }

        void Burst(Vector3 worldPosition, int count, float speedScale)
        {
            if (!celebrationFx) return;
            celebrationFx.transform.position = worldPosition;
            var main = celebrationFx.main;
            main.startSpeed = new ParticleSystem.MinMaxCurve(.35f * speedScale, 1.05f * speedScale);
            celebrationFx.Emit(count);
        }

        void BuildCelebrationParticles()
        {
            var host = new GameObject("Workshop celebration sparks");
            host.transform.SetParent(transform, false);
            celebrationFx = host.AddComponent<ParticleSystem>();
            var main = celebrationFx.main;
            main.playOnAwake = false;
            main.loop = false;
            main.useUnscaledTime = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.42f, .72f);
            main.startSize = new ParticleSystem.MinMaxCurve(.008f, .018f);
            main.gravityModifier = .35f;
            main.maxParticles = 96;
            var colors = new Gradient();
            colors.SetKeys(
                new[]
                {
                    new GradientColorKey(WorkshopMenuStyle.Amber, 0f),
                    new GradientColorKey(WorkshopMenuStyle.SuccessGreen, .55f),
                    new GradientColorKey(WorkshopMenuStyle.Paper, 1f)
                },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            main.startColor = new ParticleSystem.MinMaxGradient(colors) { mode = ParticleSystemGradientMode.RandomColor };

            var emission = celebrationFx.emission;
            emission.enabled = false;

            var shape = celebrationFx.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = .06f;

            var sizeOverLife = celebrationFx.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0f));

            var renderer = host.GetComponent<ParticleSystemRenderer>();
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Universal Render Pipeline/Unlit");
            if (shader)
            {
                particleMaterial = new Material(shader) { name = "Workshop spark particle" };
                particleMaterial.SetColor("_BaseColor", Color.white);
                renderer.sharedMaterial = particleMaterial;
            }
            else renderer.sharedMaterial = WorkshopProps.Finish(WorkshopMenuStyle.Amber);
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        static AudioClip BuildAmbientBed()
        {
            const float seconds = 6f;
            int count = Mathf.RoundToInt(SampleRate * seconds);
            var raw = new float[count];
            var rng = new System.Random(1984);
            float brown = 0f;
            for (int i = 0; i < count; i++)
            {
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                brown = Mathf.Clamp(brown * .985f + white * .06f, -1f, 1f);
                float t = i / (float)SampleRate;
                float hum = Mathf.Sin(2f * Mathf.PI * 55f * t) * .055f + Mathf.Sin(2f * Mathf.PI * 110f * t) * .025f;
                float swell = .78f + .22f * Mathf.Sin(2f * Mathf.PI * t / seconds);
                raw[i] = (brown * .55f + hum) * swell;
            }
            // Crossfade the seam over 0.35 s for an imperceptible loop.
            int seam = Mathf.RoundToInt(SampleRate * .35f);
            for (int i = 0; i < seam; i++)
            {
                float w = i / (float)seam;
                int tail = count - seam + i;
                raw[i] = Mathf.Lerp(raw[tail], raw[i], w);
            }
            var clip = AudioClip.Create("Workshop ambient room tone", count, 1, SampleRate, false);
            clip.SetData(raw, 0);
            return clip;
        }

        static AudioClip BuildUiClick()
        {
            const float seconds = .024f;
            int count = Mathf.RoundToInt(SampleRate * seconds);
            var data = new float[count];
            var rng = new System.Random(4733);
            float prev = 0f;
            int fadeIn = Mathf.Max(1, Mathf.RoundToInt(SampleRate * .002f));
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)SampleRate;
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                prev = prev * .62f + noise * .38f;
                float tone = Mathf.Sin(2f * Mathf.PI * 980f * t) * .45f;
                float env = Mathf.Exp(-t * 140f) * Mathf.Min(1f, i / (float)fadeIn);
                if (i > count - fadeIn) env *= (count - i) / (float)fadeIn;
                data[i] = (prev * .55f + tone) * env;
            }
            var clip = AudioClip.Create("Workshop UI click", count, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        static AudioClip BuildChime(float[] frequencies, float stepSeconds, float noteDuration, float gain)
        {
            float total = (frequencies.Length - 1) * stepSeconds + noteDuration + .02f;
            int count = Mathf.RoundToInt(SampleRate * total);
            var data = new float[count];
            int attack = Mathf.Max(1, Mathf.RoundToInt(SampleRate * .006f));
            int release = Mathf.Max(1, Mathf.RoundToInt(SampleRate * .012f));
            for (int n = 0; n < frequencies.Length; n++)
            {
                int start = Mathf.RoundToInt(n * stepSeconds * SampleRate);
                int length = Mathf.RoundToInt(noteDuration * SampleRate);
                float freq = frequencies[n];
                for (int i = 0; i < length && start + i < count; i++)
                {
                    float t = i / (float)SampleRate;
                    float env = Mathf.Exp(-t * 7.5f) * Mathf.Min(1f, i / (float)attack);
                    if (i > length - release) env *= (length - i) / (float)release;
                    float wave = Mathf.Sin(2f * Mathf.PI * freq * t) * .78f +
                        Mathf.Sin(2f * Mathf.PI * freq * 2f * t) * .16f +
                        Mathf.Sin(2f * Mathf.PI * freq * 3f * t) * .06f;
                    data[start + i] = Mathf.Clamp(data[start + i] + wave * env * gain, -1f, 1f);
                }
            }
            var clip = AudioClip.Create("Workshop milestone chime", count, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        static AudioClip BuildShutterTransition()
        {
            const float seconds = .28f;
            int count = Mathf.RoundToInt(SampleRate * seconds);
            var data = new float[count];
            var rng = new System.Random(7123);
            float lp = 0f;
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)SampleRate;
                float u = i / (float)count;
                float env = Mathf.Sin(u * Mathf.PI);
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = lp * .84f + noise * .16f;
                float hum = Mathf.Sin(2f * Mathf.PI * (140f + 90f * u) * t) * .22f;
                data[i] = Mathf.Clamp((lp * .75f + hum) * env * .72f, -1f, 1f);
            }
            var clip = AudioClip.Create("Workshop shutter transition", count, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        static AudioClip BuildRatchetClick()
        {
            const float seconds = .026f;
            int count = Mathf.RoundToInt(SampleRate * seconds);
            var data = new float[count];
            var rng = new System.Random(9012);
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)SampleRate;
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                float ping = Mathf.Sin(2f * Mathf.PI * 2650f * t) * .55f + Mathf.Sin(2f * Mathf.PI * 4120f * t) * .28f;
                float env = Mathf.Exp(-t * 170f);
                data[i] = Mathf.Clamp((ping + noise * .32f) * env, -1f, 1f);
            }
            var clip = AudioClip.Create("Ratchet pawl click", count, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        static AudioClip BuildHoodClunk()
        {
            const float seconds = .15f;
            int count = Mathf.RoundToInt(SampleRate * seconds);
            var data = new float[count];
            var rng = new System.Random(3344);
            float lp = 0f;
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)SampleRate;
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = lp * .91f + noise * .09f;
                float thud = Mathf.Sin(2f * Mathf.PI * (92f * Mathf.Exp(-t * 14f) + 46f) * t) * .78f;
                float latch = Mathf.Sin(2f * Mathf.PI * 640f * t) * Mathf.Exp(-t * 95f) * .32f;
                float env = Mathf.Exp(-t * 24f);
                data[i] = Mathf.Clamp((thud + lp * .4f) * env + latch, -1f, 1f);
            }
            var clip = AudioClip.Create("Hood latch clunk", count, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        static AudioClip BuildCoolantFlow()
        {
            const float seconds = .36f;
            int count = Mathf.RoundToInt(SampleRate * seconds);
            var data = new float[count];
            var rng = new System.Random(5566);
            float lp = 0f, prev = 0f;
            for (int i = 0; i < count; i++)
            {
                float u = i / (float)count;
                float t = i / (float)SampleRate;
                float env = Mathf.Sin(u * Mathf.PI) * (.72f + .28f * Mathf.Sin(2f * Mathf.PI * 11f * t));
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = lp * .76f + noise * .24f;
                float band = lp - prev * .62f;
                prev = lp;
                data[i] = Mathf.Clamp(band * env * 1.15f, -1f, 1f);
            }
            var clip = AudioClip.Create("Coolant flow", count, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        static AudioClip BuildEngineArrival()
        {
            const float seconds = .72f;
            int count = Mathf.RoundToInt(SampleRate * seconds);
            var data = new float[count];
            var rng = new System.Random(2211);
            float phase = 0f, lp = 0f;
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)SampleRate;
                float u = i / (float)count;
                float freq = Mathf.Lerp(64f, 28f, u) + Mathf.Sin(2f * Mathf.PI * 6.5f * t) * 4.5f;
                phase += 2f * Mathf.PI * freq / SampleRate;
                float engine = Mathf.Sin(phase) * .58f + Mathf.Sin(phase * 2f) * .28f + Mathf.Sin(phase * 3f) * .12f;
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = lp * .88f + noise * .12f;
                float sputter = .65f + .35f * Mathf.Sin(2f * Mathf.PI * 9f * t);
                float env = Mathf.Min(1f, u * 10f) * (1f - u) * sputter;
                data[i] = Mathf.Clamp((engine * .78f + lp * .32f) * env, -1f, 1f);
            }
            var clip = AudioClip.Create("Engine arrival idle down", count, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        static AudioClip BuildEngineStartHealthy()
        {
            const float seconds = 1.25f;
            int count = Mathf.RoundToInt(SampleRate * seconds);
            var data = new float[count];
            var rng = new System.Random(8844);
            float phase = 0f, lp = 0f;
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)SampleRate;
                float sample;
                if (t < .34f)
                {
                    // Rhythmic starter crank before ignition catches.
                    float crank = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(2f * Mathf.PI * 5.8f * t)), 1.6f);
                    float whine = Mathf.Sin(2f * Mathf.PI * (210f + 40f * crank) * t) * .34f;
                    float thump = Mathf.Sin(2f * Mathf.PI * 58f * t) * .48f;
                    sample = (whine + thump) * (.35f + .65f * crank) * .72f;
                }
                else
                {
                    // Crisp ignition catch, smooth rev up, then warm idle fade-out.
                    float r = (t - .34f) / (seconds - .34f);
                    float rpm = r < .32f ? Mathf.Lerp(54f, 118f, r / .32f) : Mathf.Lerp(118f, 52f, (r - .32f) / .68f);
                    phase += 2f * Mathf.PI * rpm / SampleRate;
                    float purr = Mathf.Sin(phase) * .56f + Mathf.Sin(phase * 2f) * .30f + Mathf.Sin(phase * 3f) * .14f;
                    float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                    lp = lp * .90f + noise * .10f;
                    float env = Mathf.Min(1f, r * 14f) * Mathf.Clamp01((1f - r) * 1.45f);
                    sample = (purr * .82f + lp * .22f) * env;
                }
                data[i] = Mathf.Clamp(sample, -1f, 1f);
            }
            var clip = AudioClip.Create("Healthy engine startup rev", count, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        static AudioClip BuildToolDrop()
        {
            const float seconds = .11f;
            int count = Mathf.RoundToInt(SampleRate * seconds);
            var data = new float[count];
            var rng = new System.Random(6204);
            float lp = 0f;
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)SampleRate;
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = lp * .82f + noise * .18f;
                float ring = Mathf.Sin(2f * Mathf.PI * 1180f * t) * .38f + Mathf.Sin(2f * Mathf.PI * 1890f * t) * .22f;
                float thud = Mathf.Sin(2f * Mathf.PI * 165f * t) * .52f;
                float env = Mathf.Exp(-t * 42f);
                data[i] = Mathf.Clamp((ring * Mathf.Exp(-t * 28f) + thud + lp * .38f) * env, -1f, 1f);
            }
            var clip = AudioClip.Create("Tool floor clank", count, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        static AudioClip BuildForcePull()
        {
            const float seconds = .18f;
            int count = Mathf.RoundToInt(SampleRate * seconds);
            var data = new float[count];
            var rng = new System.Random(3907);
            float phase = 0f, lp = 0f;
            for (int i = 0; i < count; i++)
            {
                float u = i / (float)count;
                float freq = Mathf.Lerp(320f, 940f, u * u);
                phase += 2f * Mathf.PI * freq / SampleRate;
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = lp * .86f + noise * .14f;
                float env = Mathf.Sin(u * Mathf.PI) * .72f;
                data[i] = Mathf.Clamp((Mathf.Sin(phase) * .52f + lp * .34f) * env, -1f, 1f);
            }
            var clip = AudioClip.Create("Force pull whoosh", count, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        void OnDestroy()
        {
            if (current == this) current = null;
            if (ambientClip) Destroy(ambientClip);
            if (uiClickClip) Destroy(uiClickClip);
            if (milestoneClip) Destroy(milestoneClip);
            if (fanfareClip) Destroy(fanfareClip);
            if (newOrderClip) Destroy(newOrderClip);
            if (purchaseClip) Destroy(purchaseClip);
            if (shutterClip) Destroy(shutterClip);
            if (ratchetClip) Destroy(ratchetClip);
            if (hoodClunkClip) Destroy(hoodClunkClip);
            if (coolantClip) Destroy(coolantClip);
            if (engineArrivalClip) Destroy(engineArrivalClip);
            if (engineHealthyClip) Destroy(engineHealthyClip);
            if (toolDropClip) Destroy(toolDropClip);
            if (forcePullClip) Destroy(forcePullClip);
            if (particleMaterial) Destroy(particleMaterial);
        }
    }
}
