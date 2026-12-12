using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>
/// Builders for the runtime-made menu UI. Everything is plain <see cref="Image"/>s and legacy
/// <see cref="Text"/>, because TextMeshPro is not set up in this project (see <see cref="BuiltinFont"/>)
/// and built-in UI sprites are only reachable from the Editor, not from a build.
///
/// Layout is done with <see cref="VerticalLayoutGroup"/> plus a <see cref="LayoutElement"/> per row, so
/// pages can gain or lose rows without any hand-tuned coordinates.
/// </summary>
public static class MenuUi
{
    public static readonly Color PanelColor = new Color(0.07f, 0.06f, 0.05f, 0.96f);
    public static readonly Color SectionColor = new Color(0.12f, 0.10f, 0.08f, 1f);
    public static readonly Color AccentColor = new Color(0.86f, 0.68f, 0.36f);
    public static readonly Color TextColor = new Color(0.93f, 0.90f, 0.84f);
    public static readonly Color MutedTextColor = new Color(0.66f, 0.62f, 0.55f);
    public static readonly Color SuccessColor = new Color(0.55f, 0.85f, 0.50f);
    public static readonly Color FailureColor = new Color(0.95f, 0.45f, 0.40f);

    private static readonly Color ButtonNormal = new Color(0.22f, 0.18f, 0.14f);
    private static readonly Color ButtonHighlighted = new Color(0.36f, 0.29f, 0.20f);
    private static readonly Color ButtonPressed = new Color(0.50f, 0.39f, 0.24f);
    private static readonly Color ButtonDisabled = new Color(0.16f, 0.15f, 0.14f, 0.6f);
    private static readonly Color IndicatorBorder = new Color(0.55f, 0.47f, 0.36f);

    public static RectTransform CreateRect(string name, Transform parent)
    {
        GameObject child = new GameObject(name, typeof(RectTransform));
        child.transform.SetParent(parent, false);
        return (RectTransform)child.transform;
    }

    public static void Stretch(RectTransform rect)
    {
        SetAnchors(rect, Vector2.zero, Vector2.one);
    }

    public static void SetAnchors(RectTransform rect, Vector2 min, Vector2 max)
    {
        rect.anchorMin = min;
        rect.anchorMax = max;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        rect.localScale = Vector3.one;
    }

    /// <summary>
    /// A full-size page: an opaque plate with a vertical layout. Pages are swapped by toggling their
    /// GameObjects, so only one is ever visible.
    /// </summary>
    public static RectTransform CreatePage(string name, Transform parent, int padding = 36, float spacing = 14f)
    {
        RectTransform page = CreateRect(name, parent);
        Stretch(page);
        page.gameObject.AddComponent<Image>().color = PanelColor;
        AddVerticalLayout(page.gameObject, padding, spacing);
        return page;
    }

    public static VerticalLayoutGroup AddVerticalLayout(GameObject target, int padding, float spacing)
    {
        VerticalLayoutGroup layout = target.AddComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(padding, padding, padding, padding);
        layout.spacing = spacing;
        layout.childAlignment = TextAnchor.UpperCenter;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        return layout;
    }

    public static Text CreateText(Transform parent, string content, int fontSize, TextAnchor alignment, Color color, float height, FontStyle style = FontStyle.Normal)
    {
        RectTransform rect = CreateRect("Text", parent);
        Text text = rect.gameObject.AddComponent<Text>();
        text.font = BuiltinFont.Resolve();
        text.text = content;
        text.fontSize = fontSize;
        text.fontStyle = style;
        text.alignment = alignment;
        text.color = color;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.raycastTarget = false;
        SetHeight(rect.gameObject, height);
        return text;
    }

    /// <summary>
    /// A label that fills its parent, for use inside buttons and rows.
    /// </summary>
    public static Text CreateLabel(Transform parent, string content, int fontSize, TextAnchor alignment, Color color)
    {
        RectTransform rect = CreateRect("Label", parent);
        Stretch(rect);
        Text text = rect.gameObject.AddComponent<Text>();
        text.font = BuiltinFont.Resolve();
        text.text = content;
        text.fontSize = fontSize;
        text.alignment = alignment;
        text.color = color;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.raycastTarget = false;
        return text;
    }

    public static Button CreateButton(Transform parent, string label, float height, UnityAction onClick, int fontSize = 34)
    {
        RectTransform rect = CreateRect(label + " Button", parent);
        Image background = rect.gameObject.AddComponent<Image>();
        background.color = Color.white;

        Button button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = background;
        button.colors = ButtonColors();
        button.onClick.AddListener(onClick);

        CreateLabel(rect, label, fontSize, TextAnchor.MiddleCenter, TextColor);
        SetHeight(rect.gameObject, height);
        return button;
    }

    /// <summary>
    /// A horizontal row of equally wide buttons, e.g. YES / NO.
    /// </summary>
    public static RectTransform CreateButtonRow(Transform parent, float height, float spacing = 20f)
    {
        RectTransform row = CreateRect("Button Row", parent);
        HorizontalLayoutGroup layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
        layout.spacing = spacing;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = true;
        SetHeight(row.gameObject, height);
        return row;
    }

    /// <summary>
    /// A "- value +" stepper. <paramref name="valueText"/> is returned so the caller can refresh it.
    /// </summary>
    public static RectTransform CreateStepper(Transform parent, string title, UnityAction onDecrease, UnityAction onIncrease, out Text valueText)
    {
        CreateText(parent, title, 30, TextAnchor.LowerLeft, MutedTextColor, 40f);

        RectTransform row = CreateButtonRow(parent, 76f);
        CreateButton(row, "-", 76f, onDecrease, 44);

        RectTransform valueBox = CreateRect("Value", row);
        valueBox.gameObject.AddComponent<Image>().color = SectionColor;
        valueText = CreateLabel(valueBox, string.Empty, 34, TextAnchor.MiddleCenter, TextColor);

        CreateButton(row, "+", 76f, onIncrease, 44);
        return row;
    }

    /// <summary>
    /// A radio option: the whole row is the hit target, with a square indicator that fills in when
    /// selected. Squares rather than circles because there is no circle sprite available at runtime.
    /// </summary>
    public static Toggle CreateRadioRow(Transform parent, string label, ToggleGroup group, float height, Action<bool> onChanged)
    {
        RectTransform row = CreateRect(label + " Option", parent);
        Image background = row.gameObject.AddComponent<Image>();
        background.color = Color.white;

        RectTransform box = CreateRect("Indicator", row);
        box.anchorMin = box.anchorMax = new Vector2(0f, 0.5f);
        box.pivot = new Vector2(0f, 0.5f);
        box.sizeDelta = new Vector2(28f, 28f);
        box.anchoredPosition = new Vector2(22f, 0f);
        Image boxImage = box.gameObject.AddComponent<Image>();
        boxImage.color = IndicatorBorder;
        boxImage.raycastTarget = false;

        // Dark hole inside the border, so an unselected option reads as an empty box.
        RectTransform hole = CreateRect("Hole", box);
        SetAnchors(hole, Vector2.zero, Vector2.one);
        hole.offsetMin = new Vector2(3f, 3f);
        hole.offsetMax = new Vector2(-3f, -3f);
        Image holeImage = hole.gameObject.AddComponent<Image>();
        holeImage.color = PanelColor;
        holeImage.raycastTarget = false;

        RectTransform inner = CreateRect("Fill", box);
        SetAnchors(inner, Vector2.zero, Vector2.one);
        inner.offsetMin = new Vector2(6f, 6f);
        inner.offsetMax = new Vector2(-6f, -6f);
        Image fill = inner.gameObject.AddComponent<Image>();
        fill.color = AccentColor;
        fill.raycastTarget = false;

        Text text = CreateLabel(row, label, 30, TextAnchor.MiddleLeft, TextColor);
        text.rectTransform.offsetMin = new Vector2(70f, 0f);

        Toggle toggle = row.gameObject.AddComponent<Toggle>();
        toggle.targetGraphic = background;
        toggle.graphic = fill;
        toggle.colors = RowColors();
        toggle.isOn = false;
        toggle.group = group;
        toggle.onValueChanged.AddListener(isOn => onChanged(isOn));

        SetHeight(row.gameObject, height);
        return toggle;
    }

    public static void CreateSeparator(Transform parent)
    {
        RectTransform line = CreateRect("Separator", parent);
        Image image = line.gameObject.AddComponent<Image>();
        image.color = new Color(AccentColor.r, AccentColor.g, AccentColor.b, 0.35f);
        image.raycastTarget = false;
        SetHeight(line.gameObject, 2f);
    }

    public static void CreateSpacer(Transform parent, float height)
    {
        RectTransform spacer = CreateRect("Spacer", parent);
        LayoutElement element = SetHeight(spacer.gameObject, height);
        element.flexibleHeight = 1f;
    }

    public static LayoutElement SetHeight(GameObject target, float height)
    {
        LayoutElement element = target.GetComponent<LayoutElement>();

        if (element == null)
        {
            element = target.AddComponent<LayoutElement>();
        }

        element.minHeight = height;
        element.preferredHeight = height;
        return element;
    }

    private static ColorBlock ButtonColors()
    {
        ColorBlock colors = ColorBlock.defaultColorBlock;
        colors.normalColor = ButtonNormal;
        colors.highlightedColor = ButtonHighlighted;
        colors.selectedColor = ButtonNormal;
        colors.pressedColor = ButtonPressed;
        colors.disabledColor = ButtonDisabled;
        colors.fadeDuration = 0.08f;
        return colors;
    }

    private static ColorBlock RowColors()
    {
        ColorBlock colors = ButtonColors();
        colors.normalColor = SectionColor;
        colors.selectedColor = SectionColor;
        return colors;
    }
}
