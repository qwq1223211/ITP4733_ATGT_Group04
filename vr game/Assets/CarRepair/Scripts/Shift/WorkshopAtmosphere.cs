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
            try
            {
                ambientClip = BuildAmbientBed();
                uiClickClip = BuildUiClick();
                milestoneClip = BuildChime(new[] { 523.25f, 659.25f, 783.99f }, .085f, .24f, .22f);
                fanfareClip = BuildChime(new[] { 523.25f, 659.25f, 783.99f, 1046.50f }, .095f, .34f, .26f);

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
                    new GradientColorKey(SedanEngineView.Green, .55f),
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

        void OnDestroy()
        {
            if (current == this) current = null;
            if (ambientClip) Destroy(ambientClip);
            if (uiClickClip) Destroy(uiClickClip);
            if (milestoneClip) Destroy(milestoneClip);
            if (fanfareClip) Destroy(fanfareClip);
            if (particleMaterial) Destroy(particleMaterial);
        }
    }
}
