using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The two speech bubbles of a conversation, floating on either side of a character's head: on the
/// player's left what the microphone heard them say, on the player's right what the character
/// answers.
///
/// The pair builds itself at runtime (see <see cref="Create"/>) so characters only need the
/// <see cref="CharacterVoiceResponder"/> component and no UI authoring. It keeps itself at its
/// anchor and turns to face the player every frame, which is also what keeps "left" and "right"
/// true from wherever the player stands. Each bubble fades in and out on its own and grows upward
/// to fit its text.
/// </summary>
public class CharacterSpeechBubble : MonoBehaviour
{
    /// <summary>
    /// Meters per canvas unit. A world-space canvas is authored in "pixels" and scaled down to
    /// meters; at this scale a bubble is 0.46 m wide and the 32 px text stands 3.2 cm tall, which is
    /// comfortably readable at conversation distance. Every place that touches the canvas scale must
    /// use this, or the bubbles silently become hundreds of meters wide.
    /// </summary>
    private const float MetersPerCanvasUnit = 0.001f;

    private const float BubbleWidth = 460f;
    private const float MinBubbleHeight = 132f;

    /// <summary>Canvas units from the character's center line to the inner edge of each bubble.</summary>
    private const float HeadGap = 200f;

    /// <summary>
    /// Degrees each bubble is turned in towards the player. Flat, the two plates sit at a glancing
    /// angle to someone standing close, which is exactly where the player stands to talk.
    /// </summary>
    private const float InwardYaw = 12f;

    private const float SidePadding = 30f;
    private const float TextTop = 70f;
    private const float TextBottom = 28f;
    private const float BorderWidth = 5f;
    private const float FadeSeconds = 0.18f;

    /// <summary>Seconds an unfinished transcription stays up if no final one ever follows it.</summary>
    private const float PartialSeconds = 4f;

    private const string ListeningText = "Listening...";

    /// <summary>
    /// Accent colors handed out to characters that have none set, in order. Chosen to stay apart
    /// from each other and from the player's neutral <see cref="PlayerAccent"/>.
    /// </summary>
    public static readonly Color[] Palette =
    {
        new Color(0.96f, 0.72f, 0.30f),
        new Color(0.92f, 0.52f, 0.72f),
        new Color(0.36f, 0.80f, 0.76f),
        new Color(0.62f, 0.84f, 0.45f),
        new Color(0.47f, 0.67f, 0.98f),
        new Color(0.98f, 0.54f, 0.44f),
    };

    private static readonly Color PlayerAccent = new Color(0.93f, 0.93f, 0.90f);
    private static readonly Color BodyBase = new Color(0.05f, 0.05f, 0.06f);
    private static readonly Color TextColor = new Color(0.97f, 0.96f, 0.94f);
    private static readonly Color MutedTextColor = new Color(0.66f, 0.68f, 0.72f);

    private static Transform sharedHead;
    private static float nextHeadSearchTime;
    private static Sprite roundedSprite;
    private static Sprite tailSprite;

    /// <summary>One of the two bubbles.</summary>
    private sealed class Panel
    {
        public RectTransform Rect;
        public CanvasGroup Group;
        public Text Label;
        public bool Visible;
        public float Alpha;
    }

    private Transform anchor;
    private Transform head;
    private Panel playerPanel;
    private Panel replyPanel;
    private float verticalOffset;
    private float replyHideTime;
    private float playerTextUntil;
    private bool playerPresent;

    /// <summary>
    /// Builds the pair of bubbles beside <paramref name="anchor"/>'s head. Both start hidden.
    /// </summary>
    /// <param name="anchor">Transform the bubbles follow, at the character's feet.</param>
    /// <param name="verticalOffset">Meters above the anchor of the bubbles' bottom edge.</param>
    /// <param name="characterName">Name written at the top of the character's bubble.</param>
    /// <param name="characterColor">Accent color of the character's bubble.</param>
    /// <returns>The new pair.</returns>
    public static CharacterSpeechBubble Create(Transform anchor, float verticalOffset, string characterName, Color characterColor)
    {
        // Created with a RectTransform up front: Canvas needs one, and casting a plain Transform to
        // RectTransform in BuildCanvas would throw.
        GameObject bubbleObject = new GameObject("Speech Bubbles (runtime)", typeof(RectTransform));
        bubbleObject.transform.SetParent(anchor, false);

        CharacterSpeechBubble bubble = bubbleObject.AddComponent<CharacterSpeechBubble>();
        bubble.anchor = anchor;
        bubble.verticalOffset = verticalOffset;
        bubble.BuildCanvas(characterName, characterColor);
        bubble.gameObject.SetActive(false);

        return bubble;
    }

    /// <summary>
    /// Shows the character's answer and hides it again after <paramref name="seconds"/>. Calling
    /// this while an answer is already up replaces it and restarts the timer.
    /// </summary>
    /// <param name="message">Text to display.</param>
    /// <param name="seconds">How long the answer stays up.</param>
    public void ShowReply(string message, float seconds)
    {
        if (replyPanel == null)
        {
            return;
        }

        SetText(replyPanel, message, TextColor, FontStyle.Normal);
        replyHideTime = Time.time + seconds;
        replyPanel.Visible = true;
        Wake();
    }

    /// <summary>
    /// Tells the pair whether the player is standing where this character hears them. While they
    /// are, the player's bubble stays up — showing a "listening" placeholder between sentences — so
    /// it is obvious the microphone is live; when they leave, it goes away.
    /// </summary>
    /// <param name="present">Whether this character is the one listening to the player.</param>
    public void SetPlayerPresent(bool present)
    {
        if (playerPanel == null || playerPresent == present)
        {
            return;
        }

        playerPresent = present;
        playerPanel.Visible = present;

        if (!present)
        {
            return;
        }

        if (Time.time >= playerTextUntil)
        {
            ShowListening();
        }

        Wake();
    }

    /// <summary>
    /// Shows a sentence the player is still in the middle of saying, dimmed.
    /// </summary>
    /// <param name="transcription">The words heard so far.</param>
    public void ShowPlayerPartial(string transcription)
    {
        if (playerPanel == null || !playerPresent)
        {
            return;
        }

        SetText(playerPanel, Capitalize(transcription), MutedTextColor, FontStyle.Normal);
        playerTextUntil = Time.time + PartialSeconds;
    }

    /// <summary>
    /// Shows a sentence the player finished saying, and keeps it up for
    /// <paramref name="seconds"/> or until they start speaking again.
    /// </summary>
    /// <param name="transcription">The finished sentence.</param>
    /// <param name="seconds">How long the sentence stays up.</param>
    public void ShowPlayerFinal(string transcription, float seconds)
    {
        if (playerPanel == null || !playerPresent)
        {
            return;
        }

        SetText(playerPanel, $"“{Capitalize(transcription)}”", TextColor, FontStyle.Normal);
        playerTextUntil = Time.time + seconds;
    }

    private void ShowListening()
    {
        SetText(playerPanel, ListeningText, MutedTextColor, FontStyle.Italic);
        playerTextUntil = 0f;
    }

    /// <summary>
    /// Turns the pair on. It is switched off entirely while both bubbles are hidden, so idle
    /// characters cost nothing per frame.
    /// </summary>
    private void Wake()
    {
        if (gameObject.activeSelf)
        {
            return;
        }

        gameObject.SetActive(true);

        // Placed immediately rather than at the next LateUpdate, so the bubbles never appear for a
        // frame at wherever they were last hidden.
        Reposition();
    }

    private void LateUpdate()
    {
        if (replyPanel.Visible && Time.time >= replyHideTime)
        {
            replyPanel.Visible = false;
        }

        if (playerPresent && playerTextUntil > 0f && Time.time >= playerTextUntil)
        {
            ShowListening();
        }

        Animate(playerPanel);
        Animate(replyPanel);

        if (playerPanel.Alpha <= 0f && replyPanel.Alpha <= 0f && !playerPanel.Visible && !replyPanel.Visible)
        {
            gameObject.SetActive(false);
            return;
        }

        Reposition();
    }

    private static void Animate(Panel panel)
    {
        panel.Alpha = Mathf.MoveTowards(panel.Alpha, panel.Visible ? 1f : 0f, Time.unscaledDeltaTime / FadeSeconds);
        panel.Group.alpha = panel.Alpha;

        // The pivot is the corner nearest the character's head, so this small pop reads as the
        // bubble coming out of whoever is speaking.
        panel.Rect.localScale = Vector3.one * Mathf.Lerp(0.86f, 1f, Mathf.SmoothStep(0f, 1f, panel.Alpha));
    }

    private void Reposition()
    {
        if (anchor == null)
        {
            return;
        }

        transform.position = anchor.position + Vector3.up * verticalOffset;

        if (head == null)
        {
            head = ResolveHead();
        }

        if (head == null)
        {
            return;
        }

        // A world-space canvas is readable from the side its local -Z looks at, so pointing forward
        // *away* from the player is what turns the text towards them. Yaw only: bubbles that pitch
        // to follow the player's head height read as tilted and unstable.
        Vector3 awayFromPlayer = transform.position - head.position;
        awayFromPlayer.y = 0f;

        if (awayFromPlayer.sqrMagnitude > 0.0001f)
        {
            transform.rotation = Quaternion.LookRotation(awayFromPlayer, Vector3.up);
        }
    }

    /// <summary>
    /// Finds the player's head. The XR camera can come up after the characters do, so this is
    /// retried from <see cref="Reposition"/> instead of being resolved once at creation.
    /// </summary>
    public static Transform ResolveHead()
    {
        if (sharedHead != null)
        {
            return sharedHead;
        }

        // Scene-wide searches are not free, so they are rate limited rather than run every frame by
        // every character.
        if (Time.time < nextHeadSearchTime)
        {
            return null;
        }

        nextHeadSearchTime = Time.time + 0.5f;

        XROrigin xrOrigin = FindAnyObjectByType<XROrigin>(FindObjectsInactive.Exclude);

        if (xrOrigin != null && xrOrigin.Camera != null)
        {
            sharedHead = xrOrigin.Camera.transform;
        }
        else if (Camera.main != null)
        {
            sharedHead = Camera.main.transform;
        }

        return sharedHead;
    }

    private void BuildCanvas(string characterName, Color characterColor)
    {
        Canvas canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;

        RectTransform canvasRect = (RectTransform)transform;
        canvasRect.sizeDelta = new Vector2((HeadGap + BubbleWidth) * 2f, MinBubbleHeight);
        canvasRect.pivot = new Vector2(0.5f, 0f);
        canvasRect.localScale = Vector3.one * MetersPerCanvasUnit;

        // Deliberately no GraphicRaycaster: these are passive captions, and adding one would let
        // them swallow the XRI ray interactors' hits on everything behind them.

        // Seen from the readable side, the canvas' -X is the viewer's left.
        playerPanel = BuildPanel("Player Bubble", "YOU", PlayerAccent, -1f);
        replyPanel = BuildPanel("Character Bubble", characterName.ToUpperInvariant(), characterColor, 1f);
    }

    /// <summary>
    /// Builds one bubble: a rounded plate outlined in its accent color, a name on top, the text
    /// below, and a tail pointing at the character's head.
    /// </summary>
    /// <param name="side">-1 for the viewer's left of the head, 1 for their right.</param>
    private Panel BuildPanel(string objectName, string title, Color accent, float side)
    {
        accent.a = 1f;

        RectTransform rect = CreateRect(objectName, transform);
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0f);

        // Pivoting on the bottom corner nearest the head makes the bubble grow up and outwards as
        // its text gets longer, never over the character's face.
        rect.pivot = new Vector2(side < 0f ? 1f : 0f, 0f);
        rect.anchoredPosition = new Vector2(side * HeadGap, 0f);
        rect.sizeDelta = new Vector2(BubbleWidth, MinBubbleHeight);
        rect.localRotation = Quaternion.Euler(0f, side * InwardYaw, 0f);

        CanvasGroup group = rect.gameObject.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        group.interactable = false;
        group.blocksRaycasts = false;

        // The tail is drawn first so the plate's outline covers where the two meet. Its sprite
        // points down and to the right, which suits the left bubble; the right one mirrors it.
        Image tail = CreateImage("Tail", rect, TailSprite(), accent);
        RectTransform tailRect = tail.rectTransform;
        tailRect.anchorMin = tailRect.anchorMax = new Vector2(side < 0f ? 1f : 0f, 0f);
        tailRect.pivot = new Vector2(1f, 1f);
        tailRect.sizeDelta = new Vector2(46f, 40f);
        tailRect.anchoredPosition = new Vector2(side * 40f, 8f);
        tailRect.localScale = new Vector3(-side, 1f, 1f);

        Image outline = CreateImage("Outline", rect, RoundedSprite(), accent);
        outline.type = Image.Type.Sliced;
        Stretch(outline.rectTransform, 0f, 0f, 0f, 0f);

        // Passthrough and a lit scene both put arbitrary bright content behind the text, so the
        // plate is close to opaque; a little of the accent in it ties the body to its outline.
        Color bodyColor = Color.Lerp(BodyBase, accent, 0.10f);
        bodyColor.a = 0.94f;

        Image body = CreateImage("Body", rect, RoundedSprite(), bodyColor);
        body.type = Image.Type.Sliced;

        // Shrinks the corner radius by the border's width, so the outline keeps the same thickness
        // around the corners as along the edges.
        body.pixelsPerUnitMultiplier = 1.18f;
        Stretch(body.rectTransform, BorderWidth, BorderWidth, BorderWidth, BorderWidth);

        Text titleText = CreateText("Name", rect, 23, accent);
        titleText.text = title;
        titleText.fontStyle = FontStyle.Bold;
        titleText.alignment = TextAnchor.MiddleLeft;
        titleText.horizontalOverflow = HorizontalWrapMode.Overflow;
        RectTransform titleRect = titleText.rectTransform;
        titleRect.anchorMin = new Vector2(0f, 1f);
        titleRect.anchorMax = new Vector2(1f, 1f);
        titleRect.pivot = new Vector2(0.5f, 1f);
        titleRect.offsetMin = new Vector2(SidePadding, -56f);
        titleRect.offsetMax = new Vector2(-SidePadding, -16f);

        Image divider = CreateImage("Divider", rect, null, new Color(accent.r, accent.g, accent.b, 0.35f));
        RectTransform dividerRect = divider.rectTransform;
        dividerRect.anchorMin = new Vector2(0f, 1f);
        dividerRect.anchorMax = new Vector2(1f, 1f);
        dividerRect.pivot = new Vector2(0.5f, 1f);
        dividerRect.offsetMin = new Vector2(SidePadding, -61f);
        dividerRect.offsetMax = new Vector2(-SidePadding, -58f);

        Text label = CreateText("Text", rect, 32, TextColor);
        label.alignment = TextAnchor.UpperLeft;
        label.horizontalOverflow = HorizontalWrapMode.Wrap;
        label.verticalOverflow = VerticalWrapMode.Overflow;
        label.lineSpacing = 1.05f;
        Stretch(label.rectTransform, SidePadding, TextBottom, SidePadding, TextTop);

        rect.gameObject.SetActive(true);

        return new Panel { Rect = rect, Group = group, Label = label };
    }

    /// <summary>
    /// Writes a bubble's text and resizes the bubble to fit it.
    /// </summary>
    private static void SetText(Panel panel, string message, Color color, FontStyle style)
    {
        panel.Label.text = message;
        panel.Label.color = color;
        panel.Label.fontStyle = style;

        // The label's width is fixed by the bubble's, so its preferred height is known right away,
        // without waiting for a layout pass.
        float height = Mathf.Max(MinBubbleHeight, TextTop + panel.Label.preferredHeight + TextBottom);
        panel.Rect.sizeDelta = new Vector2(BubbleWidth, height);
    }

    /// <summary>
    /// Speech-to-text returns sentences in lower case; a capital first letter makes them read as
    /// something that was said rather than as raw recognizer output.
    /// </summary>
    private static string Capitalize(string text)
    {
        text = text.Trim();

        return text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text.Substring(1);
    }

    private static RectTransform CreateRect(string name, Transform parent)
    {
        GameObject child = new GameObject(name, typeof(RectTransform));
        child.transform.SetParent(parent, false);
        return (RectTransform)child.transform;
    }

    private static Image CreateImage(string name, Transform parent, Sprite sprite, Color color)
    {
        Image image = CreateRect(name, parent).gameObject.AddComponent<Image>();
        image.sprite = sprite;
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private static Text CreateText(string name, Transform parent, int fontSize, Color color)
    {
        Text text = CreateRect(name, parent).gameObject.AddComponent<Text>();
        text.font = BuiltinFont.Resolve();
        text.fontSize = fontSize;
        text.color = color;
        text.raycastTarget = false;
        return text;
    }

    private static void Stretch(RectTransform rect, float left, float bottom, float right, float top)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(left, bottom);
        rect.offsetMax = new Vector2(-right, -top);
        rect.localScale = Vector3.one;
    }

    /// <summary>
    /// A white rounded square, nine-sliced so it stretches to any bubble size with its corners
    /// intact. Drawn in code because the project has no UI art of its own and the built-in UI
    /// sprites are Editor-only resources.
    /// </summary>
    private static Sprite RoundedSprite()
    {
        if (roundedSprite != null)
        {
            return roundedSprite;
        }

        const int Size = 64;
        const float Radius = 26f;

        Color32[] pixels = new Color32[Size * Size];

        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                Vector2 point = new Vector2(x + 0.5f, y + 0.5f);
                Vector2 nearestCenter = new Vector2(
                    Mathf.Clamp(point.x, Radius, Size - Radius),
                    Mathf.Clamp(point.y, Radius, Size - Radius));

                // One pixel of falloff across the edge is what antialiases the corners.
                float coverage = Mathf.Clamp01(Radius - Vector2.Distance(point, nearestCenter) + 0.5f);
                pixels[y * Size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(coverage * 255f));
            }
        }

        const float Border = 28f;
        roundedSprite = BuildSprite(pixels, Size, new Vector4(Border, Border, Border, Border));

        return roundedSprite;
    }

    /// <summary>
    /// A white right triangle with its point at the bottom right: the bubble's tail.
    /// </summary>
    private static Sprite TailSprite()
    {
        if (tailSprite != null)
        {
            return tailSprite;
        }

        const int Size = 48;

        Color32[] pixels = new Color32[Size * Size];

        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                // Distance past the diagonal running from the top left to the bottom right corner.
                float pastDiagonal = (x + 0.5f + y + 0.5f - Size) / 1.41421356f;
                float coverage = Mathf.Clamp01(pastDiagonal + 0.5f);
                pixels[y * Size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(coverage * 255f));
            }
        }

        tailSprite = BuildSprite(pixels, Size, Vector4.zero);

        return tailSprite;
    }

    private static Sprite BuildSprite(Color32[] pixels, int size, Vector4 border)
    {
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,

            // The sprites are shared by every character and cached statically, so they must outlive
            // the scene that happened to create them (the menu's "Restart" reloads it).
            hideFlags = HideFlags.HideAndDontSave,
        };

        texture.SetPixels32(pixels);
        texture.Apply(false, true);

        Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
        sprite.hideFlags = HideFlags.HideAndDontSave;

        return sprite;
    }
}
