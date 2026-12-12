using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;

/// <summary>
/// The player-facing settings the menu changes: master volume, camera height, and putting the player
/// back where the level started.
///
/// Volume and height are saved in <see cref="PlayerPrefs"/>, so they survive both a level restart and
/// closing the app.
/// </summary>
public class PlayerRigControls
{
    private const string LogPrefix = "[PlayerRigControls]";
    private const string VolumeKey = "menu.volume";
    private const string HeightKey = "menu.cameraHeightOffset";

    public const float VolumeStep = 0.1f;
    public const float HeightStep = 0.05f;
    public const float MinHeightOffset = -0.5f;
    public const float MaxHeightOffset = 0.5f;

    private XROrigin xrOrigin;
    private TeleportationProvider teleportationProvider;
    private Vector3 startPosition;
    private Quaternion startRotation;
    private bool hasStartPose;

    public PlayerRigControls()
    {
        Volume = PlayerPrefs.GetFloat(VolumeKey, 1f);
        HeightOffset = PlayerPrefs.GetFloat(HeightKey, 0f);
        AudioListener.volume = Volume;
    }

    /// <summary>Master volume, 0 to 1.</summary>
    public float Volume { get; private set; }

    /// <summary>Meters added to the tracked eye height. Positive makes the player taller.</summary>
    public float HeightOffset { get; private set; }

    public XROrigin Origin => xrOrigin;

    /// <summary>
    /// Binds to the scene's rig and records where it starts. Returns false while the rig is not in
    /// the scene yet, so the caller can retry.
    /// </summary>
    public bool TryBind()
    {
        if (xrOrigin != null)
        {
            return true;
        }

        xrOrigin = Object.FindAnyObjectByType<XROrigin>(FindObjectsInactive.Exclude);

        if (xrOrigin == null)
        {
            return false;
        }

        // The authored placement of the rig is the level's starting point. Recorded now, before the
        // player has had a chance to teleport or walk away from it.
        startPosition = xrOrigin.transform.position;
        startRotation = Quaternion.Euler(0f, xrOrigin.transform.eulerAngles.y, 0f);
        hasStartPose = true;

        teleportationProvider = Object.FindAnyObjectByType<TeleportationProvider>(FindObjectsInactive.Exclude);
        Debug.Log($"{LogPrefix} Bound to {xrOrigin.name}, start {startPosition}, teleport provider {(teleportationProvider != null ? "found" : "missing")}.");
        return true;
    }

    public void ChangeVolume(float delta)
    {
        Volume = Mathf.Clamp01(Mathf.Round((Volume + delta) * 100f) / 100f);
        AudioListener.volume = Volume;
        PlayerPrefs.SetFloat(VolumeKey, Volume);
        PlayerPrefs.Save();
    }

    public void ChangeHeight(float delta)
    {
        HeightOffset = Mathf.Clamp(Mathf.Round((HeightOffset + delta) * 100f) / 100f, MinHeightOffset, MaxHeightOffset);
        PlayerPrefs.SetFloat(HeightKey, HeightOffset);
        PlayerPrefs.Save();
        ApplyHeight();
    }

    /// <summary>
    /// Keeps the camera offset at the origin's own base height plus <see cref="HeightOffset"/>.
    /// Called every frame because <see cref="XROrigin"/> rewrites the offset whenever the tracking
    /// origin changes (startup, recenter), which would silently drop the player's setting.
    /// </summary>
    public void ApplyHeight()
    {
        if (xrOrigin == null || xrOrigin.CameraFloorOffsetObject == null)
        {
            return;
        }

        float baseHeight;

        // Mirrors XROrigin.MoveOffsetHeight: floor tracking already reports real eye height, the
        // other modes are lifted by CameraYOffset. Until a mode is known XROrigin has not placed the
        // offset yet, so it is left alone.
        switch (xrOrigin.CurrentTrackingOriginMode)
        {
            case UnityEngine.XR.TrackingOriginModeFlags.Floor:
                baseHeight = 0f;
                break;
            case UnityEngine.XR.TrackingOriginModeFlags.Device:
            case UnityEngine.XR.TrackingOriginModeFlags.Unbounded:
                baseHeight = xrOrigin.CameraYOffset;
                break;
            default:
                return;
        }

        Transform offset = xrOrigin.CameraFloorOffsetObject.transform;
        Vector3 local = offset.localPosition;
        float target = baseHeight + HeightOffset;

        if (!Mathf.Approximately(local.y, target))
        {
            local.y = target;
            offset.localPosition = local;
        }
    }

    /// <summary>
    /// Puts the player back at the level's starting point, facing the starting direction.
    /// </summary>
    public void ReturnToStart()
    {
        if (!TryBind() || !hasStartPose)
        {
            Debug.LogWarning($"{LogPrefix} No XR Origin in the scene; cannot return to start.");
            return;
        }

        // Going through the teleportation provider lets XRI move the body the way its own teleports
        // do, keeping the CharacterController and the rest of the locomotion stack consistent.
        if (teleportationProvider != null)
        {
            TeleportRequest request = new TeleportRequest
            {
                destinationPosition = startPosition,
                destinationRotation = startRotation,
                matchOrientation = MatchOrientation.TargetUpAndForward,
            };

            if (teleportationProvider.QueueTeleportRequest(request))
            {
                return;
            }
        }

        // Fallback: move the origin directly so the player's head lands over the start point.
        CharacterController controller = xrOrigin.GetComponent<CharacterController>();
        bool controllerWasEnabled = controller != null && controller.enabled;

        if (controllerWasEnabled)
        {
            controller.enabled = false;
        }

        xrOrigin.MatchOriginUpCameraForward(Vector3.up, startRotation * Vector3.forward);
        Vector3 head = xrOrigin.Camera.transform.position;
        xrOrigin.transform.position += new Vector3(startPosition.x - head.x, startPosition.y - xrOrigin.transform.position.y, startPosition.z - head.z);

        if (controllerWasEnabled)
        {
            controller.enabled = true;
        }
    }
}
