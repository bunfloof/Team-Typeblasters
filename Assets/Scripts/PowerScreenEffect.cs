// PowerScreenEffect.cs
// ---------------------------------------------------------------------------
// What the screen does while a timed power is on, always only at the EDGES
// so the fight in the middle stays completely clear:
//
//   FREEZE (Powers.IsFrozen)   a thin band of light blue frost with a fine
//                              crystalline grain, and a few small snowflakes
//                              drifting down inside it.
//   FRENZY (Powers.IsFrenzy)   a thin band of red-orange heat that pulses
//                              like a heartbeat, and small embers rising
//                              inside it.
//
// Each also gets a TIMER under the combo plate (top-centre): the power's icon
// and name, the seconds left, and a bar that empties - in the HUD's sci-fi
// style (dark plate, thin coloured line). Two timers stack if both are on.
//
// The edge effects sit just UNDER the enemy words (no word is ever covered);
// the timers sit in the readout layer with the combo plate. Nothing takes
// clicks. Textures are made in code. Game time: it holds still while paused.
//
// HUD creates it once: PowerScreenEffect.Create(wordLayer, readoutLayer);
// ---------------------------------------------------------------------------
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class PowerScreenEffect : MonoBehaviour
{
    private static readonly Color Ice = new Color(0.72f, 0.9f, 1f);
    private static readonly Color Heat = new Color(1f, 0.28f, 0.12f);
    private static readonly Color PlateColor = new Color(0.02f, 0.035f, 0.06f, 0.78f);

    private const float FadeInSeconds = 0.25f;
    private const float FadeOutSeconds = 0.6f;
    private const float EdgeBand = 0.05f;        // the edge effect reaches this share of the screen width in

    private const float TimerTop = 84f;          // canvas units below the top edge (just under the combo plate)
    private static readonly Vector2 TimerSize = new Vector2(300f, 40f);
    private const float TimerGap = 6f;

    private Mode freeze, frenzy;

    // One power's look: its edge layer (with particles) and its timer.
    private sealed class Mode
    {
        public RectTransform Edge;               // full-screen, under the words
        public CanvasGroup EdgeGroup;
        public Image EdgeImage;
        public readonly List<Particle> Particles = new List<Particle>();
        public RectTransform Timer;              // in the readout layer
        public CanvasGroup TimerGroup;
        public RectTransform TimerFill;
        public TMP_Text TimerSeconds;
        public float Amount;                     // 0 = off, 1 = fully on
        public bool WasOn;
        public bool Rising;                      // embers rise, snow falls
    }

    private sealed class Particle
    {
        public RectTransform Rect;
        public Image Image;
        public Vector2 Position;                 // normalised 0..1 across the screen
        public float Speed, Sway, Phase, Spin, Alpha;
    }

    public static PowerScreenEffect Create(RectTransform wordLayer, RectTransform readoutLayer)
    {
        if (wordLayer == null || readoutLayer == null)
        {
            return null;
        }
        var go = new GameObject("Power Screen Effect", typeof(RectTransform));
        var effect = go.AddComponent<PowerScreenEffect>();
        var root = (RectTransform)go.transform;
        root.SetParent(wordLayer.parent, false);
        Stretch(root);
        root.SetSiblingIndex(wordLayer.GetSiblingIndex()); // just under the words

        effect.freeze = effect.BuildMode(root, readoutLayer, "Freeze", Ice, EdgeSprite(true), 0.42f,
            HudIcons.Get(HudIcons.Icon.Freeze), Palette.FreezeCrate, false, 12);
        effect.frenzy = effect.BuildMode(root, readoutLayer, "Frenzy", Heat, EdgeSprite(false), 0.38f,
            HudIcons.Get(HudIcons.Icon.Frenzy), Palette.WeaponFrenzy, true, 14);
        return effect;
    }

    private Mode BuildMode(RectTransform root, RectTransform readoutLayer, string name, Color edgeColor, Sprite edgeSprite,
        float edgeAlpha, Sprite icon, Color accent, bool rising, int particleCount)
    {
        Mode mode = new Mode { Rising = rising };

        // The edge layer.
        mode.Edge = NewRect(name + " Edge", root);
        Stretch(mode.Edge);
        mode.EdgeGroup = mode.Edge.gameObject.AddComponent<CanvasGroup>();
        mode.EdgeGroup.blocksRaycasts = false;
        mode.EdgeImage = NewImage("Edge", mode.Edge, new Color(edgeColor.r, edgeColor.g, edgeColor.b, edgeAlpha));
        Stretch(mode.EdgeImage.rectTransform);
        mode.EdgeImage.sprite = edgeSprite;
        Sprite particleSprite = rising ? EmberSprite() : icon;
        for (int i = 0; i < particleCount; i++)
        {
            Image image = NewImage("Particle", mode.Edge, Color.white);
            image.sprite = particleSprite;
            image.rectTransform.anchorMin = image.rectTransform.anchorMax = Vector2.zero;
            Particle particle = new Particle { Rect = image.rectTransform, Image = image };
            Respawn(particle, rising, true, accent);
            mode.Particles.Add(particle);
        }
        mode.Edge.gameObject.SetActive(false);

        // The timer: [icon] NAME ............ 3.2s
        //            ===========-------------------  (the bar empties)
        mode.Timer = NewRect(name + " Timer", readoutLayer);
        mode.Timer.anchorMin = mode.Timer.anchorMax = new Vector2(0.5f, 1f);
        mode.Timer.pivot = new Vector2(0.5f, 1f);
        mode.Timer.sizeDelta = TimerSize;
        mode.TimerGroup = mode.Timer.gameObject.AddComponent<CanvasGroup>();
        mode.TimerGroup.blocksRaycasts = false;
        Image plate = mode.Timer.gameObject.AddComponent<Image>();
        plate.color = PlateColor;
        plate.raycastTarget = false;

        Image iconImage = NewImage("Icon", mode.Timer, accent);
        iconImage.sprite = icon;
        Place(iconImage.rectTransform, new Vector2(0f, 0.5f), new Vector2(12f, 4f), new Vector2(22f, 22f));

        TMP_Text label = NewText("Name", mode.Timer, name.ToUpperInvariant(), 22f, accent);
        label.alignment = TextAlignmentOptions.Left;
        Place(label.rectTransform, new Vector2(0f, 0.5f), new Vector2(42f, 4f), new Vector2(160f, 28f));

        mode.TimerSeconds = NewText("Seconds", mode.Timer, "", 22f, Color.white);
        mode.TimerSeconds.alignment = TextAlignmentOptions.Right;
        mode.TimerSeconds.rectTransform.anchorMin = mode.TimerSeconds.rectTransform.anchorMax = new Vector2(1f, 0.5f);
        mode.TimerSeconds.rectTransform.pivot = new Vector2(1f, 0.5f);
        mode.TimerSeconds.rectTransform.anchoredPosition = new Vector2(-12f, 4f);
        mode.TimerSeconds.rectTransform.sizeDelta = new Vector2(90f, 28f);

        RectTransform track = NewImage("Track", mode.Timer, new Color(1f, 1f, 1f, 0.12f)).rectTransform;
        track.anchorMin = new Vector2(0f, 0f);
        track.anchorMax = new Vector2(1f, 0f);
        track.pivot = new Vector2(0.5f, 0f);
        track.offsetMin = new Vector2(10f, 5f);
        track.offsetMax = new Vector2(-10f, 9f);
        Image fill = NewImage("Fill", track, accent);
        mode.TimerFill = fill.rectTransform;
        mode.TimerFill.anchorMin = Vector2.zero;
        mode.TimerFill.anchorMax = Vector2.one;
        mode.TimerFill.offsetMin = mode.TimerFill.offsetMax = Vector2.zero;

        mode.Timer.gameObject.SetActive(false);
        return mode;
    }

    private void LateUpdate()
    {
        bool playing = GameManager.Instance != null && GameManager.Instance.State == GameState.Playing;
        Tick(freeze, playing && Powers.IsFrozen, Powers.FreezeTimeLeft, Powers.FreezeDuration, 0f, Palette.FreezeCrate);
        // The heat pulses like a heartbeat (two quick beats a second).
        float beat = Mathf.Pow(Mathf.Abs(Mathf.Sin(Time.time * Mathf.PI * 1.2f)), 6f);
        Tick(frenzy, playing && Powers.IsFrenzy, Powers.FrenzyTimeLeft, Powers.FrenzyDuration, beat, Palette.WeaponFrenzy);

        // Stack the timers that are showing, top-down.
        float y = -TimerTop;
        foreach (Mode mode in new[] { freeze, frenzy })
        {
            if (mode != null && mode.Timer.gameObject.activeSelf)
            {
                mode.Timer.anchoredPosition = new Vector2(0f, y);
                y -= TimerSize.y + TimerGap;
            }
        }
    }

    private void Tick(Mode mode, bool on, float timeLeft, float duration, float pulse, Color accent)
    {
        if (mode == null)
        {
            return;
        }
        if (on && !mode.WasOn)
        {
            foreach (Particle particle in mode.Particles)
            {
                Respawn(particle, mode.Rising, true, accent);
            }
        }
        mode.WasOn = on;

        float dt = Time.deltaTime;
        mode.Amount = Mathf.MoveTowards(mode.Amount, on ? 1f : 0f, dt / (on ? FadeInSeconds : FadeOutSeconds));
        bool visible = mode.Amount > 0f;
        if (mode.Edge.gameObject.activeSelf != visible)
        {
            mode.Edge.gameObject.SetActive(visible);
        }
        bool timerVisible = visible && (on || timeLeft > 0f || mode.Amount > 0.05f);
        if (mode.Timer.gameObject.activeSelf != timerVisible)
        {
            mode.Timer.gameObject.SetActive(timerVisible);
        }
        if (!visible)
        {
            return;
        }

        mode.EdgeGroup.alpha = mode.Amount * (0.75f + 0.25f * pulse);
        mode.TimerGroup.alpha = mode.Amount;
        float share = duration > 0f ? Mathf.Clamp01(timeLeft / duration) : 0f;
        mode.TimerFill.anchorMax = new Vector2(share, 1f);
        mode.TimerSeconds.text = on ? timeLeft.ToString("0.0") + "s" : "";

        Vector2 size = mode.Edge.rect.size;
        foreach (Particle particle in mode.Particles)
        {
            particle.Position.y += (mode.Rising ? 1f : -1f) * particle.Speed * dt;
            particle.Phase += dt;
            if (particle.Position.y < -0.05f || particle.Position.y > 1.05f)
            {
                Respawn(particle, mode.Rising, false, accent);
            }
            float x = particle.Position.x + Mathf.Sin(particle.Phase * 1.3f) * particle.Sway;
            particle.Rect.anchoredPosition = new Vector2(x * size.x, particle.Position.y * size.y);
            particle.Rect.localEulerAngles = new Vector3(0f, 0f, mode.Rising ? 45f : particle.Phase * particle.Spin);
            if (mode.Rising)
            {
                // Embers flicker and burn out as they rise.
                float flicker = 0.7f + 0.3f * Mathf.Sin(particle.Phase * 17f + particle.Spin);
                Color c = particle.Image.color;
                c.a = particle.Alpha * flicker * Mathf.Clamp01(1.2f - particle.Position.y);
                particle.Image.color = c;
            }
        }
    }

    // A new particle inside the edge band (left or right), at any height when
    // the power starts, else just past the bottom (embers) or top (snow).
    private static void Respawn(Particle particle, bool rising, bool anywhere, Color accent)
    {
        float side = Random.value < 0.5f ? Random.Range(0.005f, EdgeBand * 0.8f) : Random.Range(1f - EdgeBand * 0.8f, 0.995f);
        float y = anywhere ? Random.Range(0f, 1f) : (rising ? Random.Range(-0.04f, -0.01f) : Random.Range(1.01f, 1.05f));
        particle.Position = new Vector2(side, y);
        particle.Speed = rising ? Random.Range(0.1f, 0.22f) : Random.Range(0.05f, 0.11f);
        particle.Sway = Random.Range(0.004f, 0.015f);
        particle.Phase = Random.Range(0f, 10f);
        particle.Spin = Random.Range(-40f, 40f);
        float size = rising ? Random.Range(5f, 10f) : Random.Range(10f, 20f);
        particle.Rect.sizeDelta = Vector2.one * size;
        particle.Alpha = Random.Range(0.45f, 0.8f);
        Color color = rising ? Color.Lerp(new Color(1f, 0.85f, 0.35f), accent, Random.value) : Color.white;
        color.a = rising ? particle.Alpha : Random.Range(0.35f, 0.6f);
        particle.Image.color = color;
    }

    // ---- Textures ----

    private static Sprite frostSprite, heatSprite, emberSprite;

    // The edge band: icy with a fine grain (frost), or a smooth glow (heat),
    // EdgeBand of the width in (half again in the corners), clear elsewhere.
    private static Sprite EdgeSprite(bool frost)
    {
        Sprite cached = frost ? frostSprite : heatSprite;
        if (cached != null)
        {
            return cached;
        }
        const int w = 512, h = 288;
        Texture2D texture = new Texture2D(w, h, TextureFormat.RGBA32, false);
        texture.wrapMode = TextureWrapMode.Clamp;
        Color32[] pixels = new Color32[w * h];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float dx = Mathf.Min(x, w - 1 - x) / (float)w;
                float dy = Mathf.Min(y, h - 1 - y) / (float)w;
                float edge = Mathf.Min(dx, dy);
                float corner = Mathf.Clamp01(1f - Mathf.Max(dx, dy) / (EdgeBand * 2.5f));
                float band = EdgeBand * (frost ? 1f + 0.5f * corner : 1f + 0.4f * corner);
                float t = Mathf.Clamp01(edge / band);          // 0 at the edge, 1 where the band ends
                float a = 1f - t * t * (3f - 2f * t);           // smoothstep
                a *= a;
                if (frost)
                {
                    float grain = 0.6f * Hash(x / 2, y / 2) + 0.4f * Hash(x / 5 + 101, y / 5 + 57);
                    a *= 0.7f + 0.3f * grain;
                }
                pixels[y * w + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a * 0.9f) * 255f));
            }
        }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, w, h), new Vector2(0.5f, 0.5f), 100f);
        if (frost) frostSprite = sprite; else heatSprite = sprite;
        return sprite;
    }

    // A soft round spark (shown turned 45 degrees, it reads as a glowing ember).
    private static Sprite EmberSprite()
    {
        if (emberSprite != null)
        {
            return emberSprite;
        }
        const int s = 32;
        Texture2D texture = new Texture2D(s, s, TextureFormat.RGBA32, false);
        Color32[] pixels = new Color32[s * s];
        for (int y = 0; y < s; y++)
        {
            for (int x = 0; x < s; x++)
            {
                float u = (x + 0.5f) / s * 2f - 1f, v = (y + 0.5f) / s * 2f - 1f;
                float a = Mathf.Clamp01(1f - (Mathf.Abs(u) + Mathf.Abs(v))); // a diamond, soft
                pixels[y * s + x] = new Color32(255, 255, 255, (byte)(a * a * 255f));
            }
        }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        emberSprite = Sprite.Create(texture, new Rect(0f, 0f, s, s), new Vector2(0.5f, 0.5f), 100f);
        return emberSprite;
    }

    private static float Hash(int x, int y)
    {
        unchecked
        {
            int n = x * 374761393 + y * 668265263;
            n = (n ^ (n >> 13)) * 1274126177;
            return ((n ^ (n >> 16)) & 0xFFFF) / 65535f;
        }
    }

    // ---- UI helpers ----

    private static RectTransform NewRect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        return rect;
    }

    private static Image NewImage(string name, Transform parent, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        Image image = go.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private static TMP_Text NewText(string name, Transform parent, string text, float size, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        TextMeshProUGUI label = go.GetComponent<TextMeshProUGUI>();
        HudStyle.UseDisplayFont(label);
        label.text = text;
        label.fontSize = size;
        label.color = color;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.raycastTarget = false;
        return label;
    }

    private static void Place(RectTransform rect, Vector2 anchor, Vector2 position, Vector2 size)
    {
        rect.anchorMin = rect.anchorMax = anchor;
        rect.pivot = anchor;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }
}
