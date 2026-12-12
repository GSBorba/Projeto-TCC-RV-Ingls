using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>
/// Keeps a grabbable item on the player's waist: it rides along below the headset, can be picked up
/// at any time, and flies back to the waist as soon as it is let go.
///
/// There is no tracked hip, so the waist is estimated from the head: a fixed drop below the eyes
/// (torso length does not change when the player crouches or sits) and the direction the head faces.
/// That direction is frozen while the player looks down, otherwise the item would slide away from the
/// very hand reaching for it.
/// </summary>
[RequireComponent(typeof(XRGrabInteractable))]
public class WaistHolsteredItem : MonoBehaviour
{
    [Header("Waist position")]
    [SerializeField]
    [Tooltip("Where the item sits relative to the head, in meters: X = to the player's right, Y = up, Z = forward.")]
    private Vector3 offsetFromHead = new Vector3(-0.18f, -0.55f, 0.12f);

    [SerializeField]
    [Tooltip("Rotation of the item on the waist, relative to the direction the body faces.")]
    private Vector3 holsteredEuler = new Vector3(-25f, -30f, 0f);

    [Header("Following")]
    [SerializeField]
    [Tooltip("How quickly the waist turns to face where the head faces. Higher is snappier.")]
    private float turnSharpness = 8f;

    [SerializeField]
    [Range(0f, 90f)]
    [Tooltip("Looking down past this many degrees stops the waist from turning with the head.")]
    private float freezeWhenLookingDown = 30f;

    [SerializeField]
    [Range(0f, 180f)]
    [Tooltip("Even while looking down, the waist catches up once the head is turned this far from it.")]
    private float maxTwist = 80f;

    [SerializeField]
    [Tooltip("Seconds the item takes to fly back to the waist after being let go.")]
    private float returnSeconds = 0.25f;

    private XRGrabInteractable grab;
    private Transform head;
    private float bodyYaw;
    private bool hasBodyYaw;
    private bool isReturning;
    private float returnProgress;
    private Vector3 returnFromPosition;
    private Quaternion returnFromRotation;

    private void Awake()
    {
        grab = GetComponent<XRGrabInteractable>();
    }

    private void OnEnable()
    {
        grab.selectExited.AddListener(HandleSelectExited);
        Application.onBeforeRender += FollowWaist;
    }

    private void OnDisable()
    {
        grab.selectExited.RemoveListener(HandleSelectExited);
        Application.onBeforeRender -= FollowWaist;
    }

    private void LateUpdate()
    {
        if (head == null && !TryResolveHead())
        {
            return;
        }

        UpdateBodyYaw();

        if (isReturning)
        {
            returnProgress = returnSeconds > 0f ? Mathf.MoveTowards(returnProgress, 1f, Time.deltaTime / returnSeconds) : 1f;
            isReturning = returnProgress < 1f;
        }

        FollowWaist();
    }

    private void HandleSelectExited(SelectExitEventArgs args)
    {
        if (grab.isSelected)
        {
            return;
        }

        isReturning = true;
        returnProgress = 0f;
        returnFromPosition = transform.position;
        returnFromRotation = transform.rotation;
    }

    private bool TryResolveHead()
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

        if (head == null)
        {
            return false;
        }

        // The item rests inside the player's capsule; without this it would block walking.
        CharacterController body = head.GetComponentInParent<CharacterController>();

        if (body != null)
        {
            foreach (Collider itemCollider in GetComponentsInChildren<Collider>(true))
            {
                Physics.IgnoreCollision(itemCollider, body);
            }
        }

        return true;
    }

    // Everything is measured in the space of the head's parent (the rig), so teleporting and snap
    // turning carry the waist along.
    private void UpdateBodyYaw()
    {
        Vector3 forward = head.localRotation * Vector3.forward;
        Vector3 up = head.localRotation * Vector3.up;

        // Looking straight down or up the forward vector has no heading left, but the top of the head
        // then points along (or against) it.
        Vector3 heading = new Vector3(forward.x, 0f, forward.z) - forward.y * new Vector3(up.x, 0f, up.z);

        if (heading.sqrMagnitude < 0.0001f)
        {
            return;
        }

        float headYaw = Mathf.Atan2(heading.x, heading.z) * Mathf.Rad2Deg;

        if (!hasBodyYaw)
        {
            bodyYaw = headYaw;
            hasBodyYaw = true;
            return;
        }

        float twist = Mathf.DeltaAngle(bodyYaw, headYaw);
        bool lookingDown = forward.y < -Mathf.Sin(freezeWhenLookingDown * Mathf.Deg2Rad);

        if (!lookingDown || Mathf.Abs(twist) > maxTwist)
        {
            bodyYaw += twist * (1f - Mathf.Exp(-turnSharpness * Time.deltaTime));
        }
    }

    // Also runs right before rendering, after the headset pose gets its last update of the frame, so
    // the item does not trail the head by a frame.
    private void FollowWaist()
    {
        if (head == null || !hasBodyYaw || grab.isSelected)
        {
            return;
        }

        Quaternion body = Quaternion.Euler(0f, bodyYaw, 0f);
        Vector3 position = head.localPosition + Vector3.up * offsetFromHead.y + body * new Vector3(offsetFromHead.x, 0f, offsetFromHead.z);
        Quaternion rotation = body * Quaternion.Euler(holsteredEuler);

        Transform rig = head.parent;

        if (rig != null)
        {
            position = rig.TransformPoint(position);
            rotation = rig.rotation * rotation;
        }

        if (isReturning)
        {
            float eased = Mathf.SmoothStep(0f, 1f, returnProgress);
            position = Vector3.Lerp(returnFromPosition, position, eased);
            rotation = Quaternion.Slerp(returnFromRotation, rotation, eased);
        }

        transform.SetPositionAndRotation(position, rotation);
    }
}
