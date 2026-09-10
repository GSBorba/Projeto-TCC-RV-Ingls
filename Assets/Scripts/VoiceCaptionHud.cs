using Oculus.Voice;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Head-locked debug caption that shows what the microphone actually captured, so voice commands
/// can be diagnosed from inside the headset instead of from adb logcat.
///
/// Two lines: the transcription Wit.ai reported (partial results shown dimmed while the user is
/// still talking, the final result in white), and a status line the command controllers push into
/// via <see cref="ShowStatus"/> to report what they did — or why they did nothing.
///
/// The whole thing builds itself at runtime and bootstraps automatically on scene load, so it
/// works with no scene authoring at all. That is deliberate: the caption exists to answer "is the
/// component even running?", so it must not depend on the same manual wiring it is meant to
/// verify.
///
/// This is diagnostic UI. Set <see cref="autoBootstrap"/>'s define off, or delete the component,
/// once the commands are reliable.
/// </summary>
public class VoiceCaptionHud : MonoBehaviour
{
    private const string LogPrefix = "[VoiceCaptionHud]";

    private static readonly Color PartialColor = new Color(0.75f, 0.78f, 0.82f);
    private static readonly Color FinalColor = Color.white;
    private static readonly Color ErrorColor = new Color(1f, 0.45f, 0.4f);
    private static readonly Color StatusColor = new Color(0.55f, 0.85f, 1f);

    /// <summary>
    /// Meters per canvas unit. A world-space canvas is authored in "pixels" and scaled down to
    /// meters. Every place that touches the canvas scale must use this, or the caption silently
    /// becomes hundreds of meters wide.
    ///
    /// At this scale the <see cref="CanvasSize"/> plate is 0.56 m x 0.20 m and the transcription's
    /// 40 px font stands 3 cm tall, which is about 1.4 degrees at the default 1.2 m viewing
    /// distance - near the comfortable floor for readable text in a headset, so shrink the plate
    /// by narrowing the rect rather than by lowering this.
    /// </summary>
    private const float MetersPerCanvasUnit = 0.00075f;

    /// <summary>
    /// Canvas rect in canvas units. 0.56 m wide at 1.2 m subtends roughly 26 degrees, about half
    /// the width of the first version, which crowded the view.
    /// </summary>
    private static readonly Vector2 CanvasSize = new Vector2(750f, 270f);

    private static VoiceCaptionHud instance;

    /// <summary>
    /// The active caption, or <see langword="null"/> if none exists. Callers should null-check
    /// rather than force one into existence, so the commands keep working without the HUD.
    /// </summary>
    public static VoiceCaptionHud Instance => instance;

    [Header("Placement")]
    [SerializeField]
    [Tooltip("Meters in front of the camera.")]
    private float distance = 1.2f;

    [SerializeField]
    [Tooltip("Meters below eye level. Negative is down; -0.40 at 1.2 m reads as roughly 18 degrees below center.")]
    private float verticalOffset = -0.40f;

    [Header("Timing")]
    [SerializeField]
    [Tooltip("Seconds a finished transcription is protected from being overwritten by the 'listening...' placeholder. Speaking again replaces it immediately.")]
    private float transcriptionHoldSeconds = 6f;

    [SerializeField]
    [Tooltip("Seconds the status line stays up before clearing.")]
    private float statusHoldSeconds = 7f;

    private Text transcriptionText;
    private Text statusText;
    private Canvas canvas;
    private Transform head;
    private AppVoiceExperience appVoiceExperience;
    private float statusExpiryTime;
    private float transcriptionHoldUntil;
    private float nextResolveAttempt;

    /// <summary>
    /// Creates the caption as soon as the scene is up, without anyone having to add it in the
    /// Editor.
    /// </summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoBootstrap()
    {
        if (instance != null)
        {
            return;
        }

        // Created with a RectTransform up front: Canvas needs one, and casting a plain Transform
        // to RectTransform in BuildCanvas would throw.
        new GameObject("VoiceCaptionHud", typeof(RectTransform)).AddComponent<VoiceCaptionHud>();
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        BuildCanvas();
    }

    private void OnDestroy()
    {
        if (instance == this)
        {
            instance = null;
        }

        Unsubscribe();
    }

    private void Update()
    {
        // The camera and the voice service can both come up after this HUD does, so resolution is
        // retried instead of being a one-shot in Awake.
        if (head == null || appVoiceExperience == null)
        {
            TryResolveDependencies();
        }

        if (statusText != null && statusExpiryTime > 0f && Time.time > statusExpiryTime)
        {
            statusText.text = string.Empty;
            statusExpiryTime = 0f;
        }
    }

    private void TryResolveDependencies()
    {
        // Scene-wide searches are not free, so they are rate limited rather than run every frame.
        if (Time.time < nextResolveAttempt)
        {
            return;
        }

        nextResolveAttempt = Time.time + 0.5f;

        if (head == null)
        {
            XROrigin xrOrigin = FindAnyObjectByType<XROrigin>(FindObjectsInactive.Exclude);

            if (xrOrigin != null && xrOrigin.Camera != null)
            {
                head = xrOrigin.Camera.transform;
            }
            else if (Camera.main != null)
            {
                head = Camera.main.transform;
            }

            if (head != null)
            {
                AttachToHead();
            }
        }

        if (appVoiceExperience == null)
        {
            appVoiceExperience = FindAnyObjectByType<AppVoiceExperience>(FindObjectsInactive.Exclude);

            if (appVoiceExperience != null)
            {
                Subscribe();
                ShowStatus("Voice service connected.");
            }
        }
    }

    private void AttachToHead()
    {
        transform.SetParent(head, false);
        transform.localPosition = new Vector3(0f, verticalOffset, distance);
        transform.localRotation = Quaternion.identity;

        // Not Vector3.one. Resetting to unit scale here is what turned the caption into an
        // 1100 x 400 *meter* black slab pinned to the face on the first attempt.
        transform.localScale = Vector3.one * MetersPerCanvasUnit;

        Debug.Log($"{LogPrefix} Attached to {head.name} at local {transform.localPosition}, scale {transform.localScale.x}.");
    }

    private void Subscribe()
    {
        appVoiceExperience.VoiceEvents.OnStartListening.AddListener(HandleStartListening);
        appVoiceExperience.VoiceEvents.OnPartialTranscription.AddListener(HandlePartialTranscription);
        appVoiceExperience.VoiceEvents.OnFullTranscription.AddListener(HandleFullTranscription);
        appVoiceExperience.VoiceEvents.OnError.AddListener(HandleError);
    }

    private void Unsubscribe()
    {
        if (appVoiceExperience == null)
        {
            return;
        }

        appVoiceExperience.VoiceEvents.OnStartListening.RemoveListener(HandleStartListening);
        appVoiceExperience.VoiceEvents.OnPartialTranscription.RemoveListener(HandlePartialTranscription);
        appVoiceExperience.VoiceEvents.OnFullTranscription.RemoveListener(HandleFullTranscription);
        appVoiceExperience.VoiceEvents.OnError.RemoveListener(HandleError);
    }

    private void HandleStartListening()
    {
        // ContinuousVoiceActivation restarts the microphone the instant each request finishes, so
        // without this guard the "listening..." placeholder overwrites the result within a frame
        // or two of it appearing - which is why the captured words were barely visible.
        if (IsHoldingTranscription)
        {
            return;
        }

        SetTranscription("listening...", PartialColor);
    }

    private void HandlePartialTranscription(string transcription)
    {
        // A non-empty partial means the user has started speaking again, which should take over
        // from a held result immediately. Empty partials arrive routinely between utterances and
        // must not clear anything.
        if (string.IsNullOrWhiteSpace(transcription))
        {
            return;
        }

        transcriptionHoldUntil = 0f;
        SetTranscription(transcription, PartialColor);
    }

    private void HandleFullTranscription(string transcription)
    {
        SetTranscription($"\"{transcription}\"", FinalColor);
        transcriptionHoldUntil = Time.time + transcriptionHoldSeconds;
    }

    private void HandleError(string error, string message)
    {
        // Held results outrank errors: with continuous activation, silent listening cycles end in
        // routine timeout errors that would otherwise wipe the words the user is reading.
        if (IsHoldingTranscription)
        {
            return;
        }

        SetTranscription($"error [{error}]: {message}", ErrorColor);
    }

    private bool IsHoldingTranscription => Time.time < transcriptionHoldUntil;

    private void SetTranscription(string text, Color color)
    {
        if (transcriptionText == null)
        {
            return;
        }

        transcriptionText.text = text;
        transcriptionText.color = color;
    }

    /// <summary>
    /// Shows a line under the transcription describing what the app did with it. Safe to call when
    /// no HUD exists — see <see cref="Report"/>.
    /// </summary>
    /// <param name="message">The message to display.</param>
    public void ShowStatus(string message)
    {
        if (statusText == null)
        {
            return;
        }

        statusText.text = message;
        statusText.color = StatusColor;
        statusExpiryTime = Time.time + statusHoldSeconds;
    }

    /// <summary>
    /// Pushes a status line to the caption if one exists, and mirrors it to the log either way.
    /// Command controllers should call this rather than touching <see cref="Instance"/> directly,
    /// so they keep working when the HUD is absent.
    /// </summary>
    /// <param name="message">The message to display and log.</param>
    public static void Report(string message)
    {
        Debug.Log($"{LogPrefix} {message}");

        if (instance != null)
        {
            instance.ShowStatus(message);
        }
    }

    private void BuildCanvas()
    {
        canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;

        RectTransform canvasRect = (RectTransform)transform;
        canvasRect.sizeDelta = CanvasSize;
        canvasRect.localScale = Vector3.one * MetersPerCanvasUnit;

        // Deliberately no GraphicRaycaster: this is a passive caption, and adding one would let it
        // swallow the XRI ray interactors' UI hits on everything behind it.

        GameObject panel = CreateChild("Panel", transform);
        Image background = panel.AddComponent<Image>();

        // Passthrough puts arbitrary bright real-world content behind the text, so the caption
        // needs its own backing plate to stay legible.
        background.color = new Color(0f, 0f, 0f, 0.55f);
        StretchToParent((RectTransform)panel.transform);

        transcriptionText = CreateText("Transcription", panel.transform, 40, TextAnchor.LowerCenter);
        SetAnchors((RectTransform)transcriptionText.transform, new Vector2(0.02f, 0.44f), new Vector2(0.98f, 0.96f));
        transcriptionText.text = "waiting for the voice service...";
        transcriptionText.color = PartialColor;

        statusText = CreateText("Status", panel.transform, 32, TextAnchor.UpperCenter);
        SetAnchors((RectTransform)statusText.transform, new Vector2(0.02f, 0.04f), new Vector2(0.98f, 0.42f));
        statusText.text = string.Empty;
    }

    private static GameObject CreateChild(string name, Transform parent)
    {
        GameObject child = new GameObject(name, typeof(RectTransform));
        child.transform.SetParent(parent, false);
        return child;
    }

    private static Text CreateText(string name, Transform parent, int fontSize, TextAnchor alignment)
    {
        GameObject textObject = CreateChild(name, parent);
        Text text = textObject.AddComponent<Text>();
        text.font = ResolveFont();
        text.fontSize = fontSize;
        text.alignment = alignment;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.raycastTarget = false;
        return text;
    }

    /// <summary>
    /// Finds a usable built-in font. TextMeshPro is not set up in this project (no TMP Settings and
    /// no essential resources imported), so the caption uses legacy UI.Text with the same built-in
    /// font the sample scene's own labels use, which is therefore already in the build.
    /// </summary>
    private static Font ResolveFont()
    {
        return BuiltinFont.Resolve();
    }

    private static void StretchToParent(RectTransform rect)
    {
        SetAnchors(rect, Vector2.zero, Vector2.one);
    }

    private static void SetAnchors(RectTransform rect, Vector2 min, Vector2 max)
    {
        rect.anchorMin = min;
        rect.anchorMax = max;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        rect.localScale = Vector3.one;
    }
}
