using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// A line of text floating over a character's head, used to show what the character answers.
///
/// The bubble builds itself at runtime (see <see cref="Create"/>) so characters only need the
/// <see cref="CharacterVoiceResponder"/> component and no UI authoring, keeps itself above its
/// anchor, and turns to face the player every frame. It is hidden whenever nothing is being said.
/// </summary>
public class CharacterSpeechBubble : MonoBehaviour
{
    /// <summary>
    /// Meters per canvas unit. A world-space canvas is authored in "pixels" and scaled down to
    /// meters; at this scale <see cref="CanvasSize"/> is a 0.80 m x 0.26 m plate and the 46 px font
    /// stands 4.6 cm tall, which is comfortably readable at conversation distance. Every place that
    /// touches the canvas scale must use this, or the bubble silently becomes hundreds of meters
    /// wide.
    /// </summary>
    private const float MetersPerCanvasUnit = 0.001f;

    private static readonly Vector2 CanvasSize = new Vector2(800f, 260f);

    private static Transform sharedHead;
    private static float nextHeadSearchTime;

    private Transform anchor;
    private Transform head;
    private Text label;
    private float verticalOffset;
    private float hideTime;

    /// <summary>
    /// Builds a bubble above <paramref name="anchor"/>. It starts hidden.
    /// </summary>
    /// <param name="anchor">Transform the bubble follows, at the character's feet.</param>
    /// <param name="verticalOffset">Meters above the anchor the bubble floats.</param>
    /// <returns>The new bubble.</returns>
    public static CharacterSpeechBubble Create(Transform anchor, float verticalOffset)
    {
        // Created with a RectTransform up front: Canvas needs one, and casting a plain Transform to
        // RectTransform in BuildCanvas would throw.
        GameObject bubbleObject = new GameObject("Speech Bubble (runtime)", typeof(RectTransform));
        bubbleObject.transform.SetParent(anchor, false);

        CharacterSpeechBubble bubble = bubbleObject.AddComponent<CharacterSpeechBubble>();
        bubble.anchor = anchor;
        bubble.verticalOffset = verticalOffset;
        bubble.BuildCanvas();
        bubble.gameObject.SetActive(false);

        return bubble;
    }

    /// <summary>
    /// Shows a message and hides it again after <paramref name="seconds"/>. Calling this while a
    /// message is already up replaces it and restarts the timer.
    /// </summary>
    /// <param name="message">Text to display.</param>
    /// <param name="seconds">How long the message stays up.</param>
    public void Show(string message, float seconds)
    {
        if (label == null)
        {
            return;
        }

        label.text = message;
        hideTime = Time.time + seconds;

        gameObject.SetActive(true);

        // Placed immediately rather than at the next LateUpdate, so the bubble never appears for a
        // frame at wherever it was last hidden.
        Reposition();
    }

    /// <summary>Hides the bubble right away.</summary>
    public void Hide()
    {
        gameObject.SetActive(false);
    }

    private void LateUpdate()
    {
        if (Time.time >= hideTime)
        {
            Hide();
            return;
        }

        Reposition();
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
        // *away* from the player is what turns the text towards them. Yaw only: a bubble that
        // pitches to follow the player's head height reads as tilted and unstable.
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

    private void BuildCanvas()
    {
        Canvas canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;

        RectTransform canvasRect = (RectTransform)transform;
        canvasRect.sizeDelta = CanvasSize;
        canvasRect.localScale = Vector3.one * MetersPerCanvasUnit;

        // Deliberately no GraphicRaycaster: this is a passive caption, and adding one would let it
        // swallow the XRI ray interactors' hits on everything behind it.

        GameObject panelObject = new GameObject("Panel", typeof(RectTransform));
        panelObject.transform.SetParent(transform, false);

        Image background = panelObject.AddComponent<Image>();

        // Passthrough and a lit scene both put arbitrary bright content behind the text, so the
        // bubble needs its own backing plate to stay legible.
        background.color = new Color(0f, 0f, 0f, 0.72f);
        background.raycastTarget = false;
        StretchToParent((RectTransform)panelObject.transform);

        GameObject labelObject = new GameObject("Text", typeof(RectTransform));
        labelObject.transform.SetParent(panelObject.transform, false);

        label = labelObject.AddComponent<Text>();
        label.font = BuiltinFont.Resolve();
        label.fontSize = 46;
        label.alignment = TextAnchor.MiddleCenter;
        label.horizontalOverflow = HorizontalWrapMode.Wrap;
        label.verticalOverflow = VerticalWrapMode.Overflow;
        label.color = Color.white;
        label.raycastTarget = false;

        RectTransform labelRect = (RectTransform)labelObject.transform;
        labelRect.anchorMin = new Vector2(0.04f, 0.06f);
        labelRect.anchorMax = new Vector2(0.96f, 0.94f);
        labelRect.offsetMin = Vector2.zero;
        labelRect.offsetMax = Vector2.zero;
        labelRect.localScale = Vector3.one;
    }

    private static void StretchToParent(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        rect.localScale = Vector3.one;
    }
}
