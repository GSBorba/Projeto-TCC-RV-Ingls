using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;
#if ENABLE_VR
using UnityEngine.XR.Hands;
#endif

/// <summary>
/// The in-game menu: restart the level, return to the start, settings (volume and camera height),
/// the investigation board, and quit.
///
/// Opened and closed with the left controller's menu button, the left-hand menu gesture when using
/// hand tracking, or Escape in the Editor. It appears in front of the player and lazily follows them
/// while open: it holds still for small head movements, so it can be pointed at with the XRI ray
/// interactors (a head-locked menu would move away from the ray every time the player looks at a
/// button), and glides back in front of the player once they walk or turn past a threshold.
///
/// It builds itself at runtime and bootstraps on every scene load, so no scene authoring is needed and it comes back after a restart.
/// </summary>
public class GameMenu : MonoBehaviour
{
    private const string LogPrefix = "[GameMenu]";

    /// <summary>
    /// Meters per canvas unit. At 0.001 the 720 x 960 canvas is 0.72 m x 0.96 m, and 30 px text is
    /// 3 cm tall - about 1.6 degrees at the default distance, comfortably readable in a headset.
    /// </summary>
    private const float MetersPerCanvasUnit = 0.001f;

    private static readonly Vector2 CanvasSize = new Vector2(720f, 960f);

    private static GameMenu instance;

    [SerializeField]
    [Tooltip("Meters in front of the player's head where the menu opens.")]
    private float distance = 1.1f;

    [SerializeField]
    [Tooltip("Meters below eye level for the menu's center.")]
    private float verticalOffset = -0.15f;

    [SerializeField]
    [Tooltip("Meters the menu may drift from its spot in front of the player before it starts following.")]
    private float followDistanceThreshold = 0.35f;

    [SerializeField]
    [Tooltip("Degrees the player may turn away from the menu before it starts following.")]
    private float followAngleThreshold = 35f;

    [SerializeField]
    [Tooltip("How quickly the menu catches up once it follows. Higher is snappier.")]
    private float followSmoothing = 6f;

    private PlayerRigControls rig;
    private readonly List<GameObject> pages = new List<GameObject>();

    private Canvas canvas;
    private GameObject mainPage;
    private GameObject settingsPage;
    private InvestigationBoard board;
    private readonly ConfirmDialog confirmDialog = new ConfirmDialog();
    private Text volumeText;
    private Text heightText;
    private InputAction toggleAction;
    private Transform head;
    private float nextResolveAttempt;
    private bool handMenuWasPressed;
    private bool isFollowing;

    public static GameMenu Instance => instance;

    public bool IsOpen => canvas != null && canvas.enabled;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void RegisterBootstrap()
    {
        // AfterSceneLoad only runs for the first scene of the session; the menu must also come back
        // after "Restart", which reloads the scene, so it hooks sceneLoaded instead.
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        SceneManager.sceneLoaded += HandleSceneLoaded;
    }

    private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (instance == null)
        {
            new GameObject("GameMenu", typeof(RectTransform)).AddComponent<GameMenu>();
        }
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;

        // Created here, not in a field initializer: it reads PlayerPrefs, which Unity forbids during
        // MonoBehaviour construction.
        rig = new PlayerRigControls();
        BuildCanvas();
        SetOpen(false);

        toggleAction = new InputAction("Toggle Menu", InputActionType.Button);
        toggleAction.AddBinding("<XRController>{LeftHand}/{MenuButton}");
        toggleAction.AddBinding("<Keyboard>/escape");
        toggleAction.Enable();
    }

    private void OnDestroy()
    {
        if (instance == this)
        {
            instance = null;
        }

        toggleAction?.Dispose();
    }

    private void Update()
    {
        if (head == null)
        {
            TryResolveHead();
        }

        if (toggleAction.WasPressedThisFrame() || HandMenuGesturePressed())
        {
            Toggle();
        }
    }

    private void LateUpdate()
    {
        rig.ApplyHeight();

        if (IsOpen)
        {
            FollowHead();
        }
    }

    /// <summary>
    /// Lazy follow: starts moving only once the menu is clearly out of place (the player walked,
    /// teleported, snap-turned or looked away), then eases in front of them and stops again, so it
    /// stays still while they aim at it.
    /// </summary>
    private void FollowHead()
    {
        if (!TryGetTargetPose(out Vector3 targetPosition, out Quaternion targetRotation))
        {
            return;
        }

        float offset = Vector3.Distance(transform.position, targetPosition);
        float angle = Quaternion.Angle(transform.rotation, targetRotation);

        if (!isFollowing)
        {
            isFollowing = offset > followDistanceThreshold || angle > followAngleThreshold;

            if (!isFollowing)
            {
                return;
            }
        }

        // Frame-rate independent exponential easing.
        float t = 1f - Mathf.Exp(-followSmoothing * Time.unscaledDeltaTime);
        transform.SetPositionAndRotation(
            Vector3.Lerp(transform.position, targetPosition, t),
            Quaternion.Slerp(transform.rotation, targetRotation, t));

        if (offset < 0.01f && angle < 1f)
        {
            isFollowing = false;
        }
    }

    private void TryResolveHead()
    {
        if (Time.time < nextResolveAttempt)
        {
            return;
        }

        nextResolveAttempt = Time.time + 0.5f;

        if (rig.TryBind() && rig.Origin.Camera != null)
        {
            head = rig.Origin.Camera.transform;
        }
        else if (Camera.main != null)
        {
            head = Camera.main.transform;
        }

        if (head != null)
        {
            // TrackedDeviceGraphicRaycaster needs the event camera to turn ray hits into UI events.
            canvas.worldCamera = head.GetComponent<Camera>();
        }
    }

    /// <summary>
    /// The Meta hand-tracking "menu" system gesture (left palm up, pinch). Reported through the aim
    /// flags of the XR Hands Meta aim device, which only exists while hands are being tracked.
    /// </summary>
    private bool HandMenuGesturePressed()
    {
#if ENABLE_VR
        MetaAimHand hand = MetaAimHand.left;
        bool pressed = hand != null && hand.added
            && ((ulong)hand.aimFlags.ReadValue() & (ulong)MetaAimFlags.MenuPressed) != 0;
        bool edge = pressed && !handMenuWasPressed;
        handMenuWasPressed = pressed;
        return edge;
#else
        return false;
#endif
    }

    public void Toggle()
    {
        if (IsOpen)
        {
            SetOpen(false);
        }
        else
        {
            Open();
        }
    }

    public void Open()
    {
        PlaceInFrontOfHead();
        ShowPage(mainPage);
        SetOpen(true);
    }

    public void Close()
    {
        SetOpen(false);
    }

    private void SetOpen(bool open)
    {
        // Disabling the Canvas (not the GameObject) keeps Update running so the menu button can
        // reopen it, and removes it from UI raycasts while closed.
        canvas.enabled = open;
        GetComponent<TrackedDeviceGraphicRaycaster>().enabled = open;
    }

    private void PlaceInFrontOfHead()
    {
        if (head == null)
        {
            TryResolveHead();
        }

        if (TryGetTargetPose(out Vector3 position, out Quaternion rotation))
        {
            transform.SetPositionAndRotation(position, rotation);
            isFollowing = false;
        }
    }

    private bool TryGetTargetPose(out Vector3 position, out Quaternion rotation)
    {
        position = default;
        rotation = default;

        if (head == null)
        {
            return false;
        }

        // Yaw only: looking down at the floor when pressing the button must not put the menu
        // in the floor.
        Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);

        if (forward.sqrMagnitude < 0.0001f)
        {
            forward = Vector3.ProjectOnPlane(head.up, Vector3.up);
        }

        forward.Normalize();
        position = head.position + forward * distance + Vector3.up * verticalOffset;
        rotation = Quaternion.LookRotation(forward, Vector3.up);
        return true;
    }

    private void ShowPage(GameObject page)
    {
        confirmDialog.Hide();

        foreach (GameObject candidate in pages)
        {
            candidate.SetActive(candidate == page);
        }

        if (page == settingsPage)
        {
            RefreshSettings();
        }
        else if (page == board.BoardPage)
        {
            board.OnShown();
        }
    }

    private void BuildCanvas()
    {
        canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = 100;

        RectTransform canvasRect = (RectTransform)transform;
        canvasRect.sizeDelta = CanvasSize;
        canvasRect.localScale = Vector3.one * MetersPerCanvasUnit;

        // XRI rays and poke hit the menu through this raycaster. No plain GraphicRaycaster: it would
        // also answer the tracked-device events and register hits the rays did not make.
        gameObject.AddComponent<TrackedDeviceGraphicRaycaster>();

        mainPage = BuildMainPage();
        settingsPage = BuildSettingsPage();

        board = new InvestigationBoard(confirmDialog, ConfirmRestart, ConfirmQuit, Close, () => ShowPage(mainPage));
        board.Build(transform);

        // Built last so it sits above every page.
        confirmDialog.Build(transform);

        pages.Add(mainPage);
        pages.Add(settingsPage);
        pages.AddRange(board.Pages);
    }

    private GameObject BuildMainPage()
    {
        RectTransform page = MenuUi.CreatePage("Main Menu", transform, 40, 18f);

        MenuUi.CreateText(page, "MENU", 50, TextAnchor.MiddleCenter, MenuUi.AccentColor, 80f, FontStyle.Bold);
        MenuUi.CreateSeparator(page);
        MenuUi.CreateSpacer(page, 6f);

        MenuUi.CreateButton(page, "Restart Level", 96f, ConfirmRestart);
        MenuUi.CreateButton(page, "Return to Start", 96f, ReturnToStart);
        MenuUi.CreateButton(page, "Settings", 96f, () => ShowPage(settingsPage));
        MenuUi.CreateButton(page, "Investigation Board", 96f, () => ShowPage(board.BoardPage));
        MenuUi.CreateButton(page, "Quit Game", 96f, ConfirmQuit);

        MenuUi.CreateSpacer(page, 6f);
        MenuUi.CreateButton(page, "Close", 76f, Close, 30);
        return page.gameObject;
    }

    private GameObject BuildSettingsPage()
    {
        RectTransform page = MenuUi.CreatePage("Settings", transform, 40, 14f);

        MenuUi.CreateText(page, "SETTINGS", 50, TextAnchor.MiddleCenter, MenuUi.AccentColor, 80f, FontStyle.Bold);
        MenuUi.CreateSeparator(page);
        MenuUi.CreateSpacer(page, 10f);

        MenuUi.CreateStepper(page, "Volume",
            () => { rig.ChangeVolume(-PlayerRigControls.VolumeStep); RefreshSettings(); },
            () => { rig.ChangeVolume(PlayerRigControls.VolumeStep); RefreshSettings(); },
            out volumeText);

        MenuUi.CreateSpacer(page, 10f);

        MenuUi.CreateStepper(page, "Camera Height",
            () => { rig.ChangeHeight(-PlayerRigControls.HeightStep); RefreshSettings(); },
            () => { rig.ChangeHeight(PlayerRigControls.HeightStep); RefreshSettings(); },
            out heightText);

        MenuUi.CreateButton(page, "Reset Height", 64f, () => { rig.ChangeHeight(-rig.HeightOffset); RefreshSettings(); }, 28);

        MenuUi.CreateSpacer(page, 40f);
        MenuUi.CreateButton(page, "Back", 80f, () => ShowPage(mainPage));
        return page.gameObject;
    }

    private void RefreshSettings()
    {
        volumeText.text = $"{Mathf.RoundToInt(rig.Volume * 100f)}%";

        int centimeters = Mathf.RoundToInt(rig.HeightOffset * 100f);
        heightText.text = centimeters == 0 ? "Default" : $"{(centimeters > 0 ? "+" : string.Empty)}{centimeters} cm";
    }

    private void ReturnToStart()
    {
        Close();
        rig.ReturnToStart();
    }

    private void ConfirmRestart()
    {
        confirmDialog.Show("Restart the level?", "Your progress in this investigation will be lost.", RestartLevel);
    }

    private void ConfirmQuit()
    {
        confirmDialog.Show("Quit the game?", "Your progress in this investigation will be lost.", QuitGame);
    }

    private void RestartLevel()
    {
        Debug.Log($"{LogPrefix} Restarting the level.");

        // Disabled by hand, while the voice service is still alive, so the listening request is ended
        // before the scene goes away: during the unload itself the service may be torn down first.
        foreach (ContinuousVoiceActivation activation in FindObjectsByType<ContinuousVoiceActivation>(FindObjectsSortMode.None))
        {
            activation.enabled = false;
        }

        Scene scene = SceneManager.GetActiveScene();
        SceneManager.LoadScene(scene.buildIndex >= 0 ? scene.buildIndex : 0);
    }

    private void QuitGame()
    {
        Debug.Log($"{LogPrefix} Quitting.");
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}
