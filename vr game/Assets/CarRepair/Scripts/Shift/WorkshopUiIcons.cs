using System;
using System.Collections.Generic;
using UnityEngine;

namespace CarRepair
{
    public enum UiIcon
    {
        None,
        Play,
        Settings,
        Exit,
        Globe,
        Back,
        Close,
        Check,
        ChevronRight,
        Turn,
        Hand,
        Belt,
        DropTool,
        VolumeOn,
        VolumeOff,
        Haptics,
        Tips,
        Eye,
        Video,
        Wrench,
        Car,
        Shop,
        Station,
        Gamepad,
        Reset,
        Recall,
        Plus,
        Minus,
        Pause,
        Spark
    }

    /// <summary>Analytic SDF vector icon rasterizer (SF Symbols / Lucide style) for razor-sharp VR UI icons.</summary>
    public static class WorkshopUiIcons
    {
        const int Size = 96;
        const float Stroke = 0.088f;
        static readonly Dictionary<UiIcon, Texture2D> Cache = new Dictionary<UiIcon, Texture2D>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            foreach (var tex in Cache.Values)
                if (tex) UnityEngine.Object.Destroy(tex);
            Cache.Clear();
        }

        public static Texture2D Get(UiIcon icon)
        {
            if (icon == UiIcon.None) return null;
            if (Cache.TryGetValue(icon, out var existing) && existing) return existing;
            var tex = Bake(icon);
            Cache[icon] = tex;
            return tex;
        }

        static Texture2D Bake(UiIcon icon)
        {
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, true, false)
            {
                name = "UiIcon_" + icon,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                anisoLevel = 4
            };
            var pixels = new Color32[Size * Size];
            float aa = 2.6f / Size;
            for (int y = 0; y < Size; y++)
            {
                float py = ((y + 0.5f) / Size) * 2f - 1f;
                for (int x = 0; x < Size; x++)
                {
                    float px = ((x + 0.5f) / Size) * 2f - 1f;
                    float d = Sample(icon, new Vector2(px, py));
                    float a = Mathf.Clamp01(0.5f - d / aa);
                    byte ab = (byte)Mathf.RoundToInt(a * 255f);
                    pixels[y * Size + x] = new Color32(255, 255, 255, ab);
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(true, true);
            return tex;
        }

        static float Sample(UiIcon icon, Vector2 p)
        {
            switch (icon)
            {
                case UiIcon.Play:
                    return SdRoundedTriangle(p - new Vector2(0.06f, 0f), 0.54f, 0.09f);

                case UiIcon.Settings:
                {
                    float ring = Mathf.Abs(p.magnitude - 0.36f) - Stroke * 0.95f;
                    float angle = Mathf.Atan2(p.y, p.x);
                    float sector = Mathf.PI / 3f;
                    float a = Mathf.Repeat(angle + sector * 0.5f, sector) - sector * 0.5f;
                    Vector2 rp = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * p.magnitude;
                    float tooth = SdRoundBox(rp - new Vector2(0.57f, 0f), new Vector2(0.14f, 0.105f), 0.045f);
                    float outer = Mathf.Min(ring, tooth);
                    float hole = 0.20f - p.magnitude;
                    return Mathf.Max(outer, hole);
                }

                case UiIcon.Exit:
                {
                    float door = Mathf.Min(
                        Mathf.Min(SdSegment(p, new Vector2(-0.56f, 0.58f), new Vector2(0.05f, 0.58f)),
                                  SdSegment(p, new Vector2(-0.56f, -0.58f), new Vector2(0.05f, -0.58f))),
                        SdSegment(p, new Vector2(-0.56f, -0.58f), new Vector2(-0.56f, 0.58f)));
                    float arrow = Mathf.Min(
                        SdSegment(p, new Vector2(-0.10f, 0f), new Vector2(0.62f, 0f)),
                        Mathf.Min(SdSegment(p, new Vector2(0.32f, 0.28f), new Vector2(0.62f, 0f)),
                                  SdSegment(p, new Vector2(0.32f, -0.28f), new Vector2(0.62f, 0f))));
                    return Mathf.Min(door, arrow) - Stroke;
                }

                case UiIcon.Globe:
                {
                    float outer = Mathf.Abs(p.magnitude - 0.64f) - Stroke * 0.85f;
                    float horiz = Mathf.Max(Mathf.Abs(p.y) - Stroke * 0.72f, p.magnitude - 0.64f);
                    float ell = Mathf.Abs(new Vector2(p.x * 1.95f, p.y).magnitude - 0.64f) - Stroke * 0.72f;
                    float lat = Mathf.Min(
                        Mathf.Max(Mathf.Abs(p.y - 0.30f) - Stroke * 0.62f, p.magnitude - 0.62f),
                        Mathf.Max(Mathf.Abs(p.y + 0.30f) - Stroke * 0.62f, p.magnitude - 0.62f));
                    return Mathf.Min(Mathf.Min(outer, horiz), Mathf.Min(ell, lat));
                }

                case UiIcon.Back:
                    return Mathf.Min(
                        SdSegment(p, new Vector2(-0.54f, 0f), new Vector2(0.58f, 0f)),
                        Mathf.Min(SdSegment(p, new Vector2(-0.10f, 0.42f), new Vector2(-0.54f, 0f)),
                                  SdSegment(p, new Vector2(-0.10f, -0.42f), new Vector2(-0.54f, 0f)))) - Stroke;

                case UiIcon.Close:
                    return Mathf.Min(
                        SdSegment(p, new Vector2(-0.46f, -0.46f), new Vector2(0.46f, 0.46f)),
                        SdSegment(p, new Vector2(-0.46f, 0.46f), new Vector2(0.46f, -0.46f))) - Stroke;

                case UiIcon.Check:
                    return Mathf.Min(
                        SdSegment(p, new Vector2(-0.52f, -0.02f), new Vector2(-0.14f, -0.40f)),
                        SdSegment(p, new Vector2(-0.14f, -0.40f), new Vector2(0.56f, 0.38f))) - Stroke * 1.15f;

                case UiIcon.ChevronRight:
                    return Mathf.Min(
                        SdSegment(p, new Vector2(-0.20f, 0.44f), new Vector2(0.28f, 0f)),
                        SdSegment(p, new Vector2(-0.20f, -0.44f), new Vector2(0.28f, 0f))) - Stroke;

                case UiIcon.Turn:
                {
                    float ang = Mathf.Atan2(p.y, p.x);
                    bool gap = ang > 0.25f && ang < 1.35f;
                    float arc = gap ? 1f : Mathf.Abs(p.magnitude - 0.52f) - Stroke;
                    float head = Mathf.Min(
                        SdSegment(p, new Vector2(0.14f, 0.52f), new Vector2(-0.08f, 0.72f)),
                        SdSegment(p, new Vector2(0.14f, 0.52f), new Vector2(-0.08f, 0.30f))) - Stroke;
                    return Mathf.Min(arc, head);
                }

                case UiIcon.Hand:
                {
                    float palm = SdRoundBox(p - new Vector2(0f, -0.18f), new Vector2(0.36f, 0.30f), 0.14f);
                    float f1 = SdSegment(p, new Vector2(-0.26f, 0.08f), new Vector2(-0.26f, 0.50f)) - 0.075f;
                    float f2 = SdSegment(p, new Vector2(-0.08f, 0.10f), new Vector2(-0.08f, 0.62f)) - 0.075f;
                    float f3 = SdSegment(p, new Vector2(0.10f, 0.10f), new Vector2(0.10f, 0.56f)) - 0.075f;
                    float f4 = SdSegment(p, new Vector2(0.28f, 0.06f), new Vector2(0.28f, 0.42f)) - 0.07f;
                    float thumb = SdSegment(p, new Vector2(-0.34f, -0.18f), new Vector2(-0.56f, 0.08f)) - 0.075f;
                    float shape = Mathf.Min(Mathf.Min(palm, thumb), Mathf.Min(Mathf.Min(f1, f2), Mathf.Min(f3, f4)));
                    return Mathf.Abs(shape + 0.02f) - 0.065f;
                }

                case UiIcon.Belt:
                {
                    float strap = Mathf.Abs(SdRoundBox(p, new Vector2(0.68f, 0.22f), 0.08f)) - Stroke * 0.85f;
                    float buckle = Mathf.Abs(SdRoundBox(p, new Vector2(0.22f, 0.30f), 0.06f)) - Stroke * 0.9f;
                    float pin = SdSegment(p, new Vector2(-0.18f, 0f), new Vector2(0.06f, 0f)) - Stroke * 0.85f;
                    return Mathf.Min(strap, Mathf.Min(buckle, pin));
                }

                case UiIcon.DropTool:
                {
                    float arrow = Mathf.Min(
                        SdSegment(p, new Vector2(0f, 0.58f), new Vector2(0f, -0.18f)),
                        Mathf.Min(SdSegment(p, new Vector2(-0.26f, 0.08f), new Vector2(0f, -0.18f)),
                                  SdSegment(p, new Vector2(0.26f, 0.08f), new Vector2(0f, -0.18f)))) - Stroke;
                    float tray = Mathf.Min(
                        SdSegment(p, new Vector2(-0.54f, -0.52f), new Vector2(0.54f, -0.52f)),
                        Mathf.Min(SdSegment(p, new Vector2(-0.54f, -0.52f), new Vector2(-0.54f, -0.26f)),
                                  SdSegment(p, new Vector2(0.54f, -0.52f), new Vector2(0.54f, -0.26f)))) - Stroke;
                    return Mathf.Min(arrow, tray);
                }

                case UiIcon.VolumeOn:
                {
                    float box = SdRoundBox(p - new Vector2(-0.46f, 0f), new Vector2(0.14f, 0.18f), 0.04f);
                    float cone = SdSegment(p, new Vector2(-0.34f, 0.14f), new Vector2(-0.04f, 0.42f)) - Stroke * 0.85f;
                    float cone2 = SdSegment(p, new Vector2(-0.34f, -0.14f), new Vector2(-0.04f, -0.42f)) - Stroke * 0.85f;
                    float coneBack = SdSegment(p, new Vector2(-0.04f, -0.42f), new Vector2(-0.04f, 0.42f)) - Stroke * 0.85f;
                    float wave1 = (p.x > 0.05f && Mathf.Abs(p.y) < p.x * 1.1f) ? Mathf.Abs((p - new Vector2(0.02f, 0f)).magnitude - 0.30f) - Stroke * 0.85f : 1f;
                    float wave2 = (p.x > 0.18f && Mathf.Abs(p.y) < p.x * 1.15f) ? Mathf.Abs((p - new Vector2(0.02f, 0f)).magnitude - 0.56f) - Stroke * 0.85f : 1f;
                    return Mathf.Min(Mathf.Min(box, Mathf.Min(cone, cone2)), Mathf.Min(coneBack, Mathf.Min(wave1, wave2)));
                }

                case UiIcon.VolumeOff:
                {
                    float box = SdRoundBox(p - new Vector2(-0.46f, 0f), new Vector2(0.14f, 0.18f), 0.04f);
                    float cone = SdSegment(p, new Vector2(-0.34f, 0.14f), new Vector2(-0.04f, 0.42f)) - Stroke * 0.85f;
                    float cone2 = SdSegment(p, new Vector2(-0.34f, -0.14f), new Vector2(-0.04f, -0.42f)) - Stroke * 0.85f;
                    float coneBack = SdSegment(p, new Vector2(-0.04f, -0.42f), new Vector2(-0.04f, 0.42f)) - Stroke * 0.85f;
                    float x1 = SdSegment(p, new Vector2(0.18f, -0.24f), new Vector2(0.62f, 0.24f)) - Stroke * 0.9f;
                    float x2 = SdSegment(p, new Vector2(0.18f, 0.24f), new Vector2(0.62f, -0.24f)) - Stroke * 0.9f;
                    return Mathf.Min(Mathf.Min(box, Mathf.Min(cone, cone2)), Mathf.Min(coneBack, Mathf.Min(x1, x2)));
                }

                case UiIcon.Haptics:
                {
                    float body = Mathf.Abs(SdRoundBox(p, new Vector2(0.24f, 0.48f), 0.08f)) - Stroke * 0.85f;
                    float l1 = SdSegment(p, new Vector2(-0.46f, -0.24f), new Vector2(-0.46f, 0.24f)) - Stroke * 0.8f;
                    float l2 = SdSegment(p, new Vector2(-0.66f, -0.14f), new Vector2(-0.66f, 0.14f)) - Stroke * 0.8f;
                    float r1 = SdSegment(p, new Vector2(0.46f, -0.24f), new Vector2(0.46f, 0.24f)) - Stroke * 0.8f;
                    float r2 = SdSegment(p, new Vector2(0.66f, -0.14f), new Vector2(0.66f, 0.14f)) - Stroke * 0.8f;
                    return Mathf.Min(body, Mathf.Min(Mathf.Min(l1, l2), Mathf.Min(r1, r2)));
                }

                case UiIcon.Tips:
                {
                    float bulb = Mathf.Abs((p - new Vector2(0f, 0.18f)).magnitude - 0.36f) - Stroke * 0.85f;
                    float b1 = SdSegment(p, new Vector2(-0.18f, -0.34f), new Vector2(0.18f, -0.34f)) - Stroke * 0.85f;
                    float b2 = SdSegment(p, new Vector2(-0.12f, -0.54f), new Vector2(0.12f, -0.54f)) - Stroke * 0.85f;
                    return Mathf.Min(bulb, Mathf.Min(b1, b2));
                }

                case UiIcon.Eye:
                {
                    float upper = Mathf.Abs(p.y - (0.36f - 0.82f * p.x * p.x)) - Stroke * 0.8f;
                    float lower = Mathf.Abs(p.y + (0.36f - 0.82f * p.x * p.x)) - Stroke * 0.8f;
                    float lid = Mathf.Max(Mathf.Min(upper, lower), Mathf.Abs(p.x) - 0.66f);
                    float iris = Mathf.Abs(p.magnitude - 0.22f) - Stroke * 0.85f;
                    return Mathf.Min(lid, iris);
                }

                case UiIcon.Video:
                {
                    float frame = Mathf.Abs(SdRoundBox(p, new Vector2(0.64f, 0.44f), 0.10f)) - Stroke * 0.85f;
                    float play = SdRoundedTriangle(p - new Vector2(0.04f, 0f), 0.24f, 0.04f);
                    return Mathf.Min(frame, play);
                }

                case UiIcon.Wrench:
                {
                    Vector2 q = Rotate(p, -0.785398f);
                    float shaft = SdSegment(q, new Vector2(-0.56f, 0f), new Vector2(0.28f, 0f)) - 0.10f;
                    float head = (q - new Vector2(0.42f, 0f)).magnitude - 0.26f;
                    float notch = SdRoundBox(q - new Vector2(0.56f, 0f), new Vector2(0.18f, 0.11f), 0.04f);
                    return Mathf.Min(shaft, Mathf.Max(head, -notch));
                }

                case UiIcon.Car:
                {
                    float body = Mathf.Abs(SdRoundBox(p - new Vector2(0f, -0.06f), new Vector2(0.64f, 0.20f), 0.08f)) - Stroke * 0.8f;
                    float cabin = Mathf.Abs(SdRoundBox(p - new Vector2(0f, 0.22f), new Vector2(0.38f, 0.16f), 0.09f)) - Stroke * 0.8f;
                    float w1 = (p - new Vector2(-0.36f, -0.28f)).magnitude - 0.13f;
                    float w2 = (p - new Vector2(0.36f, -0.28f)).magnitude - 0.13f;
                    return Mathf.Min(Mathf.Min(body, cabin), Mathf.Min(w1, w2));
                }

                case UiIcon.Shop:
                {
                    float bag = Mathf.Abs(SdRoundBox(p - new Vector2(0f, -0.10f), new Vector2(0.48f, 0.42f), 0.08f)) - Stroke * 0.85f;
                    float handle = p.y > 0.24f
                        ? Mathf.Abs((p - new Vector2(0f, 0.24f)).magnitude - 0.24f) - Stroke * 0.85f
                        : 1f;
                    return Mathf.Min(bag, handle);
                }

                case UiIcon.Station:
                {
                    float pin = Mathf.Abs((p - new Vector2(0f, 0.18f)).magnitude - 0.36f) - Stroke * 0.85f;
                    float dot = (p - new Vector2(0f, 0.18f)).magnitude - 0.13f;
                    float stem = Mathf.Min(
                        SdSegment(p, new Vector2(-0.28f, -0.04f), new Vector2(0f, -0.60f)),
                        SdSegment(p, new Vector2(0.28f, -0.04f), new Vector2(0f, -0.60f))) - Stroke * 0.85f;
                    return Mathf.Min(Mathf.Min(pin, dot), stem);
                }

                case UiIcon.Gamepad:
                {
                    float shell = Mathf.Abs(SdRoundBox(p, new Vector2(0.64f, 0.36f), 0.22f)) - Stroke * 0.85f;
                    float dpad = Mathf.Min(
                        SdSegment(p, new Vector2(-0.42f, 0f), new Vector2(-0.14f, 0f)),
                        SdSegment(p, new Vector2(-0.28f, -0.14f), new Vector2(-0.28f, 0.14f))) - Stroke * 0.72f;
                    float b1 = (p - new Vector2(0.24f, 0.08f)).magnitude - 0.08f;
                    float b2 = (p - new Vector2(0.42f, -0.08f)).magnitude - 0.08f;
                    return Mathf.Min(Mathf.Min(shell, dpad), Mathf.Min(b1, b2));
                }

                case UiIcon.Reset:
                case UiIcon.Recall:
                {
                    float ang = Mathf.Atan2(p.y, p.x);
                    bool gap = ang > 0.55f && ang < 1.50f;
                    float arc = gap ? 1f : Mathf.Abs(p.magnitude - 0.50f) - Stroke * 0.9f;
                    float head = Mathf.Min(
                        SdSegment(p, new Vector2(0.10f, 0.50f), new Vector2(0.32f, 0.66f)),
                        SdSegment(p, new Vector2(0.10f, 0.50f), new Vector2(0.30f, 0.28f))) - Stroke * 0.9f;
                    return Mathf.Min(arc, head);
                }

                case UiIcon.Plus:
                    return Mathf.Min(
                        SdSegment(p, new Vector2(-0.46f, 0f), new Vector2(0.46f, 0f)),
                        SdSegment(p, new Vector2(0f, -0.46f), new Vector2(0f, 0.46f))) - Stroke;

                case UiIcon.Minus:
                    return SdSegment(p, new Vector2(-0.46f, 0f), new Vector2(0.46f, 0f)) - Stroke;

                case UiIcon.Pause:
                    return Mathf.Min(
                        SdRoundBox(p - new Vector2(-0.24f, 0f), new Vector2(0.11f, 0.46f), 0.05f),
                        SdRoundBox(p - new Vector2(0.24f, 0f), new Vector2(0.11f, 0.46f), 0.05f));

                case UiIcon.Spark:
                {
                    float s1 = SdSegment(p, new Vector2(-0.56f, 0f), new Vector2(0.56f, 0f)) - Stroke * 0.85f;
                    float s2 = SdSegment(p, new Vector2(0f, -0.56f), new Vector2(0f, 0.56f)) - Stroke * 0.85f;
                    float s3 = SdSegment(p, new Vector2(-0.34f, -0.34f), new Vector2(0.34f, 0.34f)) - Stroke * 0.65f;
                    float s4 = SdSegment(p, new Vector2(-0.34f, 0.34f), new Vector2(0.34f, -0.34f)) - Stroke * 0.65f;
                    return Mathf.Min(Mathf.Min(s1, s2), Mathf.Min(s3, s4));
                }

                default:
                    return 1f;
            }
        }

        static Vector2 Rotate(Vector2 v, float rad)
        {
            float c = Mathf.Cos(rad), s = Mathf.Sin(rad);
            return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
        }

        static float SdSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 pa = p - a, ba = b - a;
            float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Mathf.Max(Vector2.Dot(ba, ba), 1e-5f));
            return (pa - ba * h).magnitude;
        }

        static float SdRoundBox(Vector2 p, Vector2 b, float r)
        {
            Vector2 q = new Vector2(Mathf.Abs(p.x), Mathf.Abs(p.y)) - b + new Vector2(r, r);
            return Mathf.Min(Mathf.Max(q.x, q.y), 0f) + new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f)).magnitude - r;
        }

        static float SdRoundedTriangle(Vector2 p, float r, float round)
        {
            // Right-pointing equilateral play triangle
            Vector2 a = new Vector2(-0.58f * r, 0.82f * r);
            Vector2 b = new Vector2(-0.58f * r, -0.82f * r);
            Vector2 c = new Vector2(0.84f * r, 0f);
            float d0 = SdSegment(p, a, b);
            float d1 = SdSegment(p, b, c);
            float d2 = SdSegment(p, c, a);
            float edge = Mathf.Min(d0, Mathf.Min(d1, d2));
            bool inside = Cross(b - a, p - a) >= 0f && Cross(c - b, p - b) >= 0f && Cross(a - c, p - c) >= 0f;
            return (inside ? -edge : edge) - round;
        }

        static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
    }
}
