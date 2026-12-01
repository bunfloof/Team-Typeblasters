// ResultsPanelStyle.cs
// ---------------------------------------------------------------------------
// Gives the "You survived" and "You died" panels the look of the menu (see
// StartPanelStyle, MenuArt): a cream title with a red shadow, FOUR numbers on
// terminal tiles (Score, Accuracy, Best combo, Time), the slanted START-style
// block for the main button and a terminal button for the second one.
//
// It only changes how things LOOK. The panel objects, their buttons and their
// scripts stay the ones of the scene; HUD.ShowResults calls Apply every time it
// shows a panel (the look is built the first time, the numbers are refreshed
// every time).
// ---------------------------------------------------------------------------
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class ResultsPanelStyle : MonoBehaviour
{
    private static readonly Color Ink = new Color(0.03f, 0.04f, 0.08f);
    private static readonly Color Cream = new Color(0.93f, 0.91f, 0.87f);
    private static readonly Color TitleRed = new Color(0.87f, 0.15f, 0.16f);
    private static readonly Color TileFace = new Color(0.07f, 0.055f, 0.10f, 0.94f);
    private static readonly Color LabelGrey = new Color(0.62f, 0.60f, 0.62f);

    private const float TileHeight = 150f;
    private const float TileGap = 24f;
    private const float TileY = 115f;

    private readonly TMP_Text[] values = new TMP_Text[4];

    // won: true for "You survived". The numbers are the run's (see HUD.ShowResults).
    public static void Apply(GameObject panel, TMP_Text message, int score, string accuracy, int bestCombo, string time)
    {
        if (panel == null) return;
        ResultsPanelStyle style = panel.GetComponent<ResultsPanelStyle>();
        if (style == null)
        {
            style = panel.AddComponent<ResultsPanelStyle>();
            style.Build(panel.transform, message);
        }
        style.values[0].text = score.ToString();
        style.values[1].text = accuracy;
        style.values[2].text = "x" + bestCombo;
        style.values[3].text = time;

        // the title may have been renamed since (REACHED WAVE n): the shadow follows it
        Transform title = panel.transform.Find("Title");
        Transform shadow = panel.transform.Find("Title Shadow");
        if (title != null && shadow != null)
        {
            shadow.GetComponent<TMP_Text>().text = title.GetComponent<TMP_Text>().text;
        }
    }

    private void Build(Transform root, TMP_Text message)
    {
        // title
        Transform titleTransform = root.Find("Title");
        if (titleTransform != null)
        {
            TMP_Text title = titleTransform.GetComponent<TMP_Text>();
            title.fontStyle = FontStyles.Bold | FontStyles.UpperCase;
            title.enableAutoSizing = true;
            title.fontSizeMin = 36f;
            title.fontSizeMax = 100f;
            title.characterSpacing = 4f;
            MenuArt.Style(title, 0.24f, Ink);
            title.color = Cream;

            GameObject shadowObject = Instantiate(title.gameObject, root);
            shadowObject.name = "Title Shadow";
            TMP_Text shadow = shadowObject.GetComponent<TMP_Text>();
            shadow.color = TitleRed;
            MenuArt.Style(shadow, 0.32f, Ink);
            shadow.rectTransform.anchoredPosition = ((RectTransform)titleTransform).anchoredPosition + new Vector2(8f, -9f);
            shadow.rectTransform.SetSiblingIndex(titleTransform.GetSiblingIndex());
        }

        // the four numbers
        float[] widths = { 400f, 290f, 290f, 290f };
        string[] names = { "SCORE", "ACCURACY", "BEST COMBO", "TIME" };
        float total = TileGap * 3f;
        for (int i = 0; i < 4; i++) total += widths[i];
        float x = -total * 0.5f;
        for (int i = 0; i < 4; i++)
        {
            values[i] = BuildTile(root, names[i], x + widths[i] * 0.5f, widths[i], i == 0);
            x += widths[i] + TileGap;
        }

        // the text under the tiles keeps the extra lines (personal best, "continue from wave")
        if (message != null)
        {
            message.enableAutoSizing = true;
            message.fontSizeMin = 20f;
            message.fontSizeMax = 34f;
            message.fontStyle = FontStyles.Bold;
            MenuArt.Style(message, 0.1f, Ink);
            message.color = Cream;
            RectTransform rect = message.rectTransform;
            rect.anchoredPosition = new Vector2(0f, -10f);
            rect.sizeDelta = new Vector2(1600f, 110f);
        }

        // the buttons: the first (replay / restart) is the yellow-less block, the other is a terminal button
        foreach (Button button in root.GetComponentsInChildren<Button>(true))
        {
            bool primary = button.name == "Button";
            StartPanelStyle.StyleButton(button, primary);
        }

        Transform hint = root.Find("Enter Hint");
        if (hint != null)
        {
            TMP_Text hintText = hint.GetComponent<TMP_Text>();
            if (hintText != null)
            {
                MenuArt.Style(hintText, 0.12f, Ink);
                hintText.color = new Color(0.62f, 0.60f, 0.62f);
            }
        }
    }

    // One terminal tile: pale outline, dark face, a small grey label over a big number.
    private static TMP_Text BuildTile(Transform root, string label, float x, float width, bool big)
    {
        RectTransform tile = Ui.Rect(root, "Stat " + label);
        Ui.Place(tile, Ui.Centre, Ui.Centre, new Vector2(x, TileY), new Vector2(width, TileHeight));

        Image outline = Ui.Panel(tile, "Outline", Cream);
        outline.sprite = MenuArt.RoundedBox(8);
        outline.type = Image.Type.Sliced;
        Ui.Stretch(outline.rectTransform);

        Image face = Ui.Panel(tile, "Face", TileFace);
        face.sprite = MenuArt.RoundedBox(6);
        face.type = Image.Type.Sliced;
        Ui.Stretch(face.rectTransform, 4f, 4f, 4f, 4f);

        TMP_Text name = Ui.Caps(Ui.Label(tile, "Label", label, 26f, FontStyles.Bold), 5f);
        MenuArt.Style(name, 0f, Ink);
        name.color = LabelGrey;
        Ui.Place(name.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -14f), new Vector2(width - 20f, 36f));

        TMP_Text value = Ui.Label(tile, "Value", "", big ? 80f : 62f, FontStyles.Bold);
        MenuArt.Style(value, 0.1f, Ink);
        value.color = Color.white;
        value.enableAutoSizing = true;
        value.fontSizeMin = 24f;
        value.fontSizeMax = big ? 80f : 62f;
        Ui.Place(value.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 14f), new Vector2(width - 24f, 90f));

        if (big)
        {
            // a short red bar under the score: the one touch of colour
            Image bar = Ui.Panel(tile, "Red Bar", TitleRed);
            Ui.Place(bar.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 14f), new Vector2(width - 60f, 6f));
        }
        return value;
    }
}
