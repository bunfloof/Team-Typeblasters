// HudStyle.cs
// ---------------------------------------------------------------------------
// The HUD's sci-fi look in one place, so every readout matches the robots and
// the words: dark see-through plates, a thin bright line along their bottom,
// small corner ticks, segmented bars, and Chakra Petch (the word font, SIL
// OFL 1.1, Assets/Fonts) for every number and heading.
//
//   HudStyle.UseDisplayFont(text);                    // Chakra Petch, thin outline
//   HudStyle.AccentLine(rect, color);                 // a thin line along the bottom
//   HudStyle.CornerTicks(rect, color);                // four small corner brackets
//   HudStyle.Segments(barRect, count, color);         // thin separators across a bar
//   HudStyle.Notch(barRect, share, color);            // one taller mark at share (0..1)
//   HudStyle.Label("HEALTH")                          // a dim, spaced small heading
// ---------------------------------------------------------------------------
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public static class HudStyle
{
    public static readonly Color Plate = new Color(0.02f, 0.035f, 0.06f, 0.72f);
    public static readonly Color Accent = new Color(0.35f, 0.9f, 1f);          // the HUD's cyan
    public static readonly Color Dim = new Color(0.7f, 0.82f, 0.9f);           // small headings ("WAVE", "SCORE", "COMBO")
    public static readonly Color Heading = new Color(0.86f, 0.94f, 1f);        // the HEALTH / ENERGY labels
    public static readonly Color BarBack = new Color(0.05f, 0.07f, 0.1f, 0.9f);
    public static readonly Color HealthGood = new Color(0.36f, 1f, 0.58f);
    public static readonly Color HealthLow = new Color(1f, 0.3f, 0.22f);
    public static readonly Color DamageLag = new Color(1f, 0.85f, 0.85f, 0.85f); // the part of the bar just lost

    private static TMP_FontAsset font;
    private static bool fontLoaded;
    private static Material outlined;

    // Chakra Petch (null if the asset is missing: the text keeps its font).
    public static TMP_FontAsset Font
    {
        get
        {
            if (!fontLoaded)
            {
                font = Resources.Load<TMP_FontAsset>("Fonts/WordFont SDF");
                fontLoaded = true;
            }
            return font;
        }
    }

    // The display font with a thin black outline (readable over the scene).
    public static void UseDisplayFont(TMP_Text text)
    {
        if (text == null || Font == null)
        {
            return;
        }
        text.font = Font;
        text.fontStyle = FontStyles.Normal; // italic semi-bold already
        if (outlined == null)
        {
            outlined = new Material(Font.material);
            outlined.EnableKeyword(ShaderUtilities.Keyword_Outline);
            outlined.SetFloat(ShaderUtilities.ID_OutlineWidth, 0.18f);
            outlined.SetColor(ShaderUtilities.ID_OutlineColor, new Color(0f, 0f, 0f, 0.9f));
        }
        text.fontSharedMaterial = outlined;
    }

    // "WAVE" in small dim spaced letters, as rich text before a value.
    public static string Label(string heading)
    {
        return "<size=62%><color=#" + ColorUtility.ToHtmlStringRGB(Dim) + "><cspace=0.08em>" + heading + "</cspace></color></size> ";
    }

    // A thin line along the bottom edge of rect.
    public static Image AccentLine(RectTransform rect, Color color, float thickness = 3f)
    {
        Image line = NewImage("Accent Line", rect, color);
        RectTransform r = line.rectTransform;
        r.anchorMin = new Vector2(0f, 0f);
        r.anchorMax = new Vector2(1f, 0f);
        r.pivot = new Vector2(0.5f, 0f);
        r.anchoredPosition = Vector2.zero;
        r.sizeDelta = new Vector2(0f, thickness);
        return line;
    }

    // Small L-shaped brackets in the four corners of rect.
    public static void CornerTicks(RectTransform rect, Color color, float length = 12f, float thickness = 2f)
    {
        for (int corner = 0; corner < 4; corner++)
        {
            Vector2 anchor = new Vector2(corner % 2, corner / 2);
            Vector2 inward = new Vector2(anchor.x == 0f ? 1f : -1f, anchor.y == 0f ? 1f : -1f);
            Tick(rect, anchor, new Vector2(length, thickness), inward);
            Tick(rect, anchor, new Vector2(thickness, length), inward);
        }

        void Tick(RectTransform parent, Vector2 anchor, Vector2 size, Vector2 inward)
        {
            Image tick = NewImage("Corner", parent, color);
            RectTransform r = tick.rectTransform;
            r.anchorMin = r.anchorMax = anchor;
            r.pivot = anchor;
            r.anchoredPosition = new Vector2(inward.x * -2f, inward.y * -2f); // just outside the edge
            r.sizeDelta = size;
        }
    }

    // count - 1 thin separators across a bar, so it reads as cells.
    public static void Segments(RectTransform bar, int count, Color color, float thickness = 2f)
    {
        for (int i = 1; i < count; i++)
        {
            Notch(bar, i / (float)count, color, thickness, 0f);
        }
    }

    // One vertical mark at share (0..1) of a bar's length; overhang makes it
    // stick out above and below the bar (a cost marker).
    public static Image Notch(RectTransform bar, float share, Color color, float thickness = 2f, float overhang = 3f)
    {
        Image notch = NewImage("Notch", bar, color);
        RectTransform r = notch.rectTransform;
        r.anchorMin = new Vector2(share, 0f);
        r.anchorMax = new Vector2(share, 1f);
        r.pivot = new Vector2(0.5f, 0.5f);
        r.anchoredPosition = Vector2.zero;
        r.sizeDelta = new Vector2(thickness, overhang * 2f);
        return notch;
    }

    public static Image NewImage(string name, Transform parent, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        Image image = go.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }
}
