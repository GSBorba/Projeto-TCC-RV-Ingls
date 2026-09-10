using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR.Hands;

/// <summary>
/// Says "fire ball", gets a red <see cref="Fireball"/> out of the right hand, flying wherever the
/// hand or controller is pointing.
///
/// Works with hand tracking and with a Quest controller. On Quest the two are mutually exclusive,
/// so the aim source is resolved per shot rather than configured up front.
/// </summary>
public class FireballVoiceController : VoiceCommandBehaviour
{
    /// <summary>
    /// How to read an aim direction off a tracked hand. Which one feels like "where my hand is
    /// pointing" depends entirely on how the user holds their hand, so it is a setting rather than
    /// a hardcoded choice: with the arm extended and the hand flat, the fingers point at the
    /// target; with the hand raised and the palm facing the target, the fingers point at the
    /// ceiling and only the palm normal aims where the user means.
    ///
    /// Ignored when shooting from a controller, which has an unambiguous aim pose of its own.
    /// </summary>
    public enum AimMode
    {
        /// <summary>Along the fingers: wrist toward the middle-finger knuckle.</summary>
        Fingers,

        /// <summary>Straight out of the palm, perpendicular to the plane of the hand.</summary>
        Palm,
    }

    private const string LogPrefix = "[FireballVoiceController]";

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

    private static readonly List<XRHandSubsystem> HandSubsystems = new List<XRHandSubsystem>();

    [Header("Aim")]
    [SerializeField]
    [Tooltip("Optional. Assign a transform to always shoot from its position and forward axis, bypassing hand and controller tracking.")]
    private Transform handOriginOverride;

    [SerializeField]
    [Tooltip("Scene XR Origin, used to convert tracked poses into world space. Found automatically if left empty.")]
    private XROrigin xrOrigin;

    [SerializeField]
    [Tooltip("How far in front of the hand the ball appears, in meters. Keep it clear of the hand's own colliders.")]
    private float spawnOffset = 0.15f;

    [SerializeField]
    [Tooltip("Which way 'the hand is pointing' means, when using hand tracking. Fingers = along the fingers. Palm = out of the palm, the natural spell-casting pose.")]
    private AimMode aimMode = AimMode.Fingers;

    [Header("Projectile")]
    [SerializeField]
    [Tooltip("Optional. Prefab to spawn. Left empty, a red sphere is built at runtime.")]
    private Fireball fireballPrefab;

    [SerializeField]
    [Tooltip("Diameter of the generated sphere, in meters. Ignored when a prefab is assigned.")]
    private float fireballDiameter = 0.12f;

    private XRHandSubsystem handSubsystem;
    private string lastAimSource = "unknown";

    protected override string CommandName => "Fire Ball";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoBootstrap()
    {
        EnsureInScene<FireballVoiceController>();
    }

    protected override void Awake()
    {
        base.Awake();

        if (xrOrigin == null)
        {
            xrOrigin = FindAnyObjectByType<XROrigin>(FindObjectsInactive.Exclude);
        }
    }

    protected override bool Matches(List<string> spokenWords)
    {
        return ContainsPhrase(spokenWords, "fire", "ball");
    }

    protected override void Execute()
    {
        Fire();
    }

    /// <summary>
    /// Spawns and launches one fireball. Safe to call directly, from a debug button say, without
    /// going through voice.
    /// </summary>
    public void Fire()
    {
        if (!TryGetAim(out Vector3 origin, out Vector3 aimDirection))
        {
            VoiceCaptionHud.Report("Heard Fire Ball, but nothing is tracked to aim with.");
            return;
        }

        Fireball fireball = fireballPrefab != null
            ? Instantiate(fireballPrefab)
            : CreateDefaultFireball();

        fireball.Launch(origin + aimDirection * spawnOffset, aimDirection);
        VoiceCaptionHud.Report($"Fire Ball launched from {lastAimSource}.");
    }

    /// <summary>
    /// Resolves where to shoot from and which way, trying each aim source in turn: an explicitly
    /// assigned transform, then a tracked hand, then the right controller. Hand tracking and
    /// controllers are mutually exclusive on Quest, so whichever the user is actually holding (or
    /// not) wins without any configuration.
    /// </summary>
    /// <param name="position">World-space origin for the shot.</param>
    /// <param name="direction">Normalized world-space aim direction.</param>
    /// <returns><see langword="false"/> when nothing is tracked.</returns>
    private bool TryGetAim(out Vector3 position, out Vector3 direction)
    {
        if (handOriginOverride != null)
        {
            position = handOriginOverride.position;
            direction = handOriginOverride.forward;
            lastAimSource = $"override '{handOriginOverride.name}'";
            return true;
        }

        if (TryGetHandAim(out position, out direction))
        {
            lastAimSource = $"tracked hand ({aimMode} aim)";
            return true;
        }

        if (TryGetControllerAim(out position, out direction))
        {
            lastAimSource = "right controller";
            return true;
        }

        lastAimSource = "nothing tracked";
        return false;
    }

    private bool TryGetHandAim(out Vector3 position, out Vector3 direction)
    {
        position = Vector3.zero;
        direction = Vector3.forward;

        if (!TryGetRunningHandSubsystem(out XRHandSubsystem subsystem))
        {
            return false;
        }

        XRHand hand = subsystem.rightHand;

        if (!hand.isTracked)
        {
            return false;
        }

        if (!hand.GetJoint(XRHandJointID.Wrist).TryGetPose(out Pose wrist) ||
            !hand.GetJoint(XRHandJointID.MiddleProximal).TryGetPose(out Pose middleKnuckle) ||
            !hand.GetJoint(XRHandJointID.IndexProximal).TryGetPose(out Pose indexKnuckle) ||
            !hand.GetJoint(XRHandJointID.LittleProximal).TryGetPose(out Pose littleKnuckle))
        {
            return false;
        }

        // Hand joint poses are expressed relative to XROrigin.Origin, the same space the XR Hands
        // gesture utilities use, so they go through that transform to become world space.
        if (!TryGetHandTrackingSpace(out Transform space))
        {
            return false;
        }

        Vector3 wristWorld = space.TransformPoint(wrist.position);
        Vector3 middleWorld = space.TransformPoint(middleKnuckle.position);
        Vector3 indexWorld = space.TransformPoint(indexKnuckle.position);
        Vector3 littleWorld = space.TransformPoint(littleKnuckle.position);

        // Both directions are built from joint *positions* rather than any single joint's
        // rotation, which keeps them independent of the per-joint axis convention, and from
        // knuckles rather than fingertips, which keeps them stable whether the hand is open,
        // pointing, or clenched into a fist.
        Vector3 aim = aimMode == AimMode.Palm
            // Cross product of the two spans across the palm gives its normal. This operand order
            // yields the outward direction for the right hand under Unity's left-handed cross
            // product; swapping them points it back through the wrist.
            ? Vector3.Cross(littleWorld - wristWorld, indexWorld - wristWorld)
            : middleWorld - wristWorld;

        if (aim.sqrMagnitude <= Mathf.Epsilon)
        {
            return false;
        }

        position = middleWorld;
        direction = aim.normalized;
        return true;
    }

    /// <summary>
    /// Reads the right controller's OpenXR aim pose — the "where the laser points" pose, not the
    /// grip pose, which points along the handle and would send the ball at the floor.
    /// </summary>
    /// <param name="position">World-space controller aim position.</param>
    /// <param name="direction">Normalized world-space aim direction.</param>
    /// <returns><see langword="false"/> when no right controller is tracked.</returns>
    private bool TryGetControllerAim(out Vector3 position, out Vector3 direction)
    {
        position = Vector3.zero;
        direction = Vector3.forward;

        XRController controller = XRController.rightHand;

        if (controller == null || !controller.isTracked.isPressed)
        {
            return false;
        }

        // The Quest Touch layouts expose both poses; falling back to the grip pose keeps this
        // working on any controller profile that only publishes the device pose.
        Vector3Control positionControl = controller.TryGetChildControl<Vector3Control>("pointerPosition")
                                         ?? controller.TryGetChildControl<Vector3Control>("devicePosition");
        QuaternionControl rotationControl = controller.TryGetChildControl<QuaternionControl>("pointerRotation")
                                            ?? controller.TryGetChildControl<QuaternionControl>("deviceRotation");

        if (positionControl == null || rotationControl == null)
        {
            return false;
        }

        if (!TryGetControllerTrackingSpace(out Transform space))
        {
            return false;
        }

        position = space.TransformPoint(positionControl.ReadValue());
        direction = space.rotation * rotationControl.ReadValue() * Vector3.forward;
        return true;
    }

    private bool TryGetHandTrackingSpace(out Transform space)
    {
        space = null;

        if (!TryResolveOrigin())
        {
            return false;
        }

        space = xrOrigin.Origin.transform;
        return true;
    }

    /// <summary>
    /// Controller poses are driven onto transforms under the camera offset, so that is the space
    /// they are expressed in. It differs from <see cref="TryGetHandTrackingSpace"/> only when the
    /// tracking origin mode applies a floor offset; on Quest, which reports a real floor, the two
    /// coincide.
    /// </summary>
    /// <param name="space">The transform to convert controller poses through.</param>
    /// <returns><see langword="false"/> when there is no XR Origin.</returns>
    private bool TryGetControllerTrackingSpace(out Transform space)
    {
        space = null;

        if (!TryResolveOrigin())
        {
            return false;
        }

        space = xrOrigin.CameraFloorOffsetObject != null
            ? xrOrigin.CameraFloorOffsetObject.transform
            : xrOrigin.Origin.transform;

        return true;
    }

    private bool TryResolveOrigin()
    {
        if (xrOrigin == null)
        {
            xrOrigin = FindAnyObjectByType<XROrigin>(FindObjectsInactive.Exclude);
        }

        if (xrOrigin == null)
        {
            Debug.LogError($"{LogPrefix} No XROrigin in the scene; cannot place tracked poses in world space.");
            return false;
        }

        return true;
    }

    private bool TryGetRunningHandSubsystem(out XRHandSubsystem subsystem)
    {
        if (handSubsystem != null && handSubsystem.running)
        {
            subsystem = handSubsystem;
            return true;
        }

        SubsystemManager.GetSubsystems(HandSubsystems);

        for (int i = 0; i < HandSubsystems.Count; i++)
        {
            if (HandSubsystems[i].running)
            {
                handSubsystem = HandSubsystems[i];
                subsystem = handSubsystem;
                return true;
            }
        }

        subsystem = null;
        return false;
    }

    /// <summary>
    /// Builds a glowing red sphere so the command works with no prefab authored up front. Assign
    /// Fireball Prefab in the Inspector to replace it with a real art asset.
    /// </summary>
    private Fireball CreateDefaultFireball()
    {
        GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        sphere.name = "Fireball";
        sphere.transform.localScale = Vector3.one * fireballDiameter;

        Shader litShader = Shader.Find("Universal Render Pipeline/Lit");

        if (litShader != null)
        {
            // A fresh Material instance per shot, never the shared default: mutating the shared
            // URP material would recolor every other object using it, the same trap
            // CubeVoiceColorController avoids with its MaterialPropertyBlock. Destroying the
            // sphere releases this instance with it.
            Material material = new Material(litShader);
            material.SetColor(BaseColorId, Color.red);
            material.EnableKeyword("_EMISSION");
            material.SetColor(EmissionColorId, new Color(1f, 0.35f, 0f) * 2f);
            sphere.GetComponent<Renderer>().material = material;
        }
        else
        {
            Debug.LogWarning($"{LogPrefix} URP Lit shader not found; the fireball will use the default material.");
        }

        sphere.AddComponent<Rigidbody>();
        return sphere.AddComponent<Fireball>();
    }
}
