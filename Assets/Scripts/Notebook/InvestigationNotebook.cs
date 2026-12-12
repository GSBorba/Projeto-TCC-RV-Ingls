using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// The detective's notebook: starts closed, opens on its top binding and turns its pages.
///
/// While it is held there are two ways to use it:
/// - Buttons: the trigger of the holding hand opens it and then turns to the next page; the secondary
///   button (B / Y) of the same hand goes back a page, and closes it from the first page.
/// - By hand: the other hand grabs the free edge of the cover or of a page and pulls it over the
///   binding. Letting go past the halfway point finishes the turn, otherwise the page falls back.
///
/// Putting it away (letting go without the other hand taking it) closes it, and it reopens on the
/// page it was left on.
///
/// The cover and the pages are moved from code rather than from the FBX animation, so a page turn can
/// start while the previous one is still landing and can follow a hand.
/// </summary>
[RequireComponent(typeof(XRGrabInteractable))]
public class InvestigationNotebook : MonoBehaviour, IXRSelectFilter
{
    private const string BendBackShape = "BendBack";
    private const string BendFrontShape = "BendFront";

    // The cover swings 180 degrees on two 90 degree hinges (binding strip, then cover board).
    private const float HingeAngle = -90f;
    private const float PageAngle = -180f;

    // Fractions of a page turn, as authored in caderno.blend: the page is at full curl at 45%, its
    // binding side lands at 80% and the free edge settles during the rest.
    private const float CurlPeak = 0.45f;
    private const float LandAt = 0.8f;
    private const float CurlAtLanding = 0.35f;

    private enum Pull
    {
        None,
        Cover,
        PageForward,
        PageBack,
    }

    [Header("Parts")]
    [SerializeField]
    [Tooltip("Leather strip between the two cover boards. First hinge of the front cover.")]
    private Transform spine;

    [SerializeField]
    [Tooltip("Front cover board, child of the spine. Second hinge.")]
    private Transform frontCover;

    [SerializeField]
    [Tooltip("Pages from the top of the stack to the bottom, each pivoting on the binding.")]
    private SkinnedMeshRenderer[] pages = new SkinnedMeshRenderer[0];

    [Header("Timing")]
    [SerializeField]
    [Tooltip("Seconds the cover takes to open or close.")]
    private float coverSeconds = 0.6f;

    [SerializeField]
    [Tooltip("Seconds one page takes to turn.")]
    private float pageSeconds = 0.55f;

    [SerializeField]
    [Range(0.05f, 1f)]
    [Tooltip("How far a page must be into its turn before the next one may start, when several turn in a row.")]
    private float pageStagger = 0.3f;

    [Header("Pulling by hand")]
    [SerializeField]
    [Tooltip("How close, in meters, the other hand must be to the free edge of the cover or page to grab it.")]
    private float pullRadius = 0.06f;

    [Header("Behaviour")]
    [SerializeField]
    [Tooltip("Close the notebook when the player puts it away.")]
    private bool closeOnRelease = true;

    [SerializeField]
    [Tooltip("Seconds the notebook must stay out of both hands before it closes, so that passing it from one hand to the other keeps it open.")]
    private float closeDelay = 0.3f;

    private XRGrabInteractable grab;
    private InputAction previousLeft;
    private InputAction previousRight;
    private NearFarInteractor[] hands = new NearFarInteractor[0];

    private Quaternion spineRest;
    private Quaternion coverRest;
    private Quaternion[] pageRest;
    private int[] bendBackIndex;
    private int[] bendFrontIndex;
    private float coverLength;
    private float coverHalfWidth;
    private float pageLength;
    private float pageHalfWidth;

    private bool isOpen;
    private int page;
    private float cover;            // 0 = closed, 1 = open
    private float[] turn;           // per page: 0 = on the stack, 1 = turned over onto the cover
    private bool[] turningBack;     // which of the two mirrored motions the page is on; only changes at rest
    private float unheldSeconds;

    private Pull pull;
    private int pulledPage;
    private NearFarInteractor pullingHand;

    public bool IsOpen => isOpen;

    public int PageCount => pages.Length;

    /// <summary>Zero-based index of the page facing the player when the notebook is open.</summary>
    public int CurrentPage => page;

    /// <summary>Pages from the top of the stack to the bottom.</summary>
    public IReadOnlyList<SkinnedMeshRenderer> Pages => pages;

    /// <summary>True while the notebook lies open on <see cref="CurrentPage"/> with nothing moving.</summary>
    public bool IsSettled
    {
        get
        {
            if (!isOpen || cover < 1f || pull != Pull.None)
            {
                return false;
            }

            for (int i = 0; i < turn.Length; i++)
            {
                if (turn[i] != (i < page ? 1f : 0f))
                {
                    return false;
                }
            }

            return true;
        }
    }

    /// <summary>Whether this hand is on an edge that its grip would pull, rather than on the page itself.</summary>
    public bool IsOnPullEdge(NearFarInteractor hand)
    {
        return pull != Pull.None || FindPull(hand, out _) != Pull.None;
    }

    bool IXRSelectFilter.canProcess => isActiveAndEnabled;

    private void Awake()
    {
        grab = GetComponent<XRGrabInteractable>();

        spineRest = spine.localRotation;
        coverRest = frontCover.localRotation;

        int count = pages.Length;
        pageRest = new Quaternion[count];
        bendBackIndex = new int[count];
        bendFrontIndex = new int[count];
        turn = new float[count];
        turningBack = new bool[count];

        for (int i = 0; i < count; i++)
        {
            pageRest[i] = pages[i].transform.localRotation;
            bendBackIndex[i] = pages[i].sharedMesh.GetBlendShapeIndex(BendBackShape);
            bendFrontIndex[i] = pages[i].sharedMesh.GetBlendShapeIndex(BendFrontShape);
        }

        // Both hang from their hinge along local -Y, with the hinge along local X.
        Bounds coverBounds = frontCover.GetComponent<MeshFilter>().sharedMesh.bounds;
        coverLength = -coverBounds.min.y;
        coverHalfWidth = coverBounds.extents.x;

        if (count > 0)
        {
            Bounds pageBounds = pages[0].sharedMesh.bounds;
            pageLength = -pageBounds.min.y;
            pageHalfWidth = pageBounds.extents.x;
        }

        previousLeft = new InputAction("Notebook Previous Page (Left)", InputActionType.Button, "<XRController>{LeftHand}/{SecondaryButton}");
        previousRight = new InputAction("Notebook Previous Page (Right)", InputActionType.Button, "<XRController>{RightHand}/{SecondaryButton}");
    }

    private void OnEnable()
    {
        grab.activated.AddListener(HandleActivated);
        grab.selectFilters.Add(this);
        previousLeft.Enable();
        previousRight.Enable();
    }

    private void OnDisable()
    {
        grab.activated.RemoveListener(HandleActivated);
        grab.selectFilters.Remove(this);
        previousLeft.Disable();
        previousRight.Disable();
        EndPull();
    }

    private void OnDestroy()
    {
        previousLeft?.Dispose();
        previousRight?.Dispose();
    }

    private void Update()
    {
        if (grab.isSelected)
        {
            unheldSeconds = 0f;

            if (PreviousPressedByHoldingHand())
            {
                PreviousPage();
            }
        }
        else
        {
            unheldSeconds += Time.deltaTime;

            if (closeOnRelease && unheldSeconds > closeDelay)
            {
                Close();
            }
        }

        UpdatePull();
        Step(Time.deltaTime);
    }

    public void Open()
    {
        if (pull == Pull.None)
        {
            isOpen = true;
        }
    }

    public void Close()
    {
        if (pull == Pull.None)
        {
            isOpen = false;
        }
    }

    /// <summary>Opens the notebook if it is closed, otherwise turns to the next page.</summary>
    public void NextPage()
    {
        if (pull != Pull.None)
        {
            return;
        }

        if (!isOpen)
        {
            Open();
        }
        else if (page < pages.Length - 1)
        {
            page++;
        }
    }

    /// <summary>Turns back one page; from the first page it closes the notebook.</summary>
    public void PreviousPage()
    {
        if (pull != Pull.None || !isOpen)
        {
            return;
        }

        if (page > 0)
        {
            page--;
        }
        else
        {
            Close();
        }
    }

    /// <summary>
    /// Keeps the other hand from taking the whole notebook when it closes on the edge of the cover or
    /// of a page: there the grip pulls that page instead. Anywhere else it still swaps hands.
    /// </summary>
    bool IXRSelectFilter.Process(IXRSelectInteractor interactor, IXRSelectInteractable interactable)
    {
        if (!grab.isSelected || grab.interactorsSelecting.Contains(interactor))
        {
            return true;
        }

        if (!(interactor is NearFarInteractor hand))
        {
            return true;
        }

        return hand != pullingHand && FindPull(hand, out _) == Pull.None;
    }

    private void HandleActivated(ActivateEventArgs args)
    {
        NextPage();
    }

    private bool PreviousPressedByHoldingHand()
    {
        bool left = false;
        bool right = false;

        foreach (IXRSelectInteractor interactor in grab.interactorsSelecting)
        {
            left |= interactor.handedness != InteractorHandedness.Right;
            right |= interactor.handedness != InteractorHandedness.Left;
        }

        return (left && previousLeft.WasPressedThisFrame()) || (right && previousRight.WasPressedThisFrame());
    }

    private void UpdatePull()
    {
        if (pull != Pull.None)
        {
            bool stillPulling = grab.isSelected && pullingHand != null && pullingHand.isActiveAndEnabled && pullingHand.selectInput.ReadIsPerformed();

            if (stillPulling)
            {
                FollowHand();
            }
            else
            {
                EndPull();
            }

            return;
        }

        if (!grab.isSelected)
        {
            return;
        }

        if (hands.Length == 0)
        {
            hands = FindObjectsByType<NearFarInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        }

        foreach (NearFarInteractor hand in hands)
        {
            if (hand == null || !hand.isActiveAndEnabled || grab.interactorsSelecting.Contains(hand) || !hand.selectInput.ReadWasPerformedThisFrame())
            {
                continue;
            }

            Pull found = FindPull(hand, out int foundPage);

            if (found != Pull.None)
            {
                pull = found;
                pulledPage = foundPage;
                pullingHand = hand;
                FollowHand();
                return;
            }
        }
    }

    // What the hand would take hold of where it is now. Only parts that are at rest can be taken: the
    // closed cover, the page facing the player, and whatever lies on top of the opened side (the last
    // turned page, or the cover itself when no page is turned).
    private Pull FindPull(NearFarInteractor hand, out int foundPage)
    {
        foundPage = -1;
        Vector3 grip = hand.GetAttachTransform(grab).position;

        if (!isOpen && cover <= 0f)
        {
            return NearFreeEdge(spine, spineRest, coverLength, coverHalfWidth, 0f, grip) ? Pull.Cover : Pull.None;
        }

        if (!isOpen || cover < 1f || pages.Length == 0)
        {
            return Pull.None;
        }

        if (page < pages.Length - 1 && turn[page] <= 0f && NearFreeEdge(pages[page].transform, pageRest[page], pageLength, pageHalfWidth, 0f, grip))
        {
            foundPage = page;
            return Pull.PageForward;
        }

        if (page > 0)
        {
            int last = page - 1;

            if (turn[last] >= 1f && NearFreeEdge(pages[last].transform, pageRest[last], pageLength, pageHalfWidth, PageAngle, grip))
            {
                foundPage = last;
                return Pull.PageBack;
            }

            return Pull.None;
        }

        return NearFreeEdge(spine, spineRest, coverLength, coverHalfWidth, PageAngle, grip) ? Pull.Cover : Pull.None;
    }

    private void FollowHand()
    {
        Vector3 grip = pullingHand.GetAttachTransform(grab).position;

        if (pull == Pull.Cover)
        {
            cover = InverseSmoothStep(SwingTowards(spine, spineRest, grip));
            return;
        }

        float swing = SwingTowards(pages[pulledPage].transform, pageRest[pulledPage], grip);

        // The inverse of what ApplyPose does with the turn, so the page sits under the hand.
        if (pull == Pull.PageForward)
        {
            turningBack[pulledPage] = false;
            turn[pulledPage] = LandAt * InverseSmoothStep(swing);
        }
        else
        {
            turningBack[pulledPage] = true;
            turn[pulledPage] = 1f - LandAt * InverseSmoothStep(1f - swing);
        }
    }

    // Whichever side of halfway the part was let go on is where it ends up.
    private void EndPull()
    {
        if (pull == Pull.Cover)
        {
            isOpen = cover > 0.5f;
        }
        else if (pull == Pull.PageForward || pull == Pull.PageBack)
        {
            float progress = turningBack[pulledPage] ? 1f - turn[pulledPage] : turn[pulledPage];
            float swing = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(progress / LandAt));
            bool turned = turningBack[pulledPage] ? swing < 0.5f : swing > 0.5f;
            page = turned ? pulledPage + 1 : pulledPage;
        }

        pull = Pull.None;
        pullingHand = null;
    }

    // The point as seen from a hinge that is at rest: x along the hinge, the part hanging along -y,
    // its face towards +z.
    private static Vector3 InHingeSpace(Transform hinge, Quaternion rest, Vector3 worldPoint)
    {
        Vector3 inParent = hinge.parent.InverseTransformPoint(worldPoint) - hinge.localPosition;
        return Quaternion.Inverse(rest) * inParent;
    }

    // How far around the hinge the point is, from 0 (lying closed) to 1 (turned all the way over).
    private static float SwingTowards(Transform hinge, Quaternion rest, Vector3 worldPoint)
    {
        Vector3 local = InHingeSpace(hinge, rest, worldPoint);
        float angle = Mathf.Atan2(-local.z, -local.y) * Mathf.Rad2Deg;

        // Behind the closed side counts as closed, behind the opened side as fully turned.
        if (angle > 90f)
        {
            angle -= 360f;
        }

        return Mathf.Clamp01(angle / PageAngle);
    }

    private bool NearFreeEdge(Transform hinge, Quaternion rest, float length, float halfWidth, float angle, Vector3 worldPoint)
    {
        Vector3 local = InHingeSpace(hinge, rest, worldPoint);
        float radians = angle * Mathf.Deg2Rad;
        Vector3 edge = new Vector3(Mathf.Clamp(local.x, -halfWidth, halfWidth), -length * Mathf.Cos(radians), -length * Mathf.Sin(radians));
        return (local - edge).sqrMagnitude <= pullRadius * pullRadius;
    }

    private void Step(float deltaTime)
    {
        bool pagesDown = true;

        for (int i = 0; i < turn.Length; i++)
        {
            pagesDown &= turn[i] <= 0f;
        }

        // The cover closes only over a flat stack, and the pages wait for it to be fully open.
        if (pull == Pull.Cover)
        {
            // Follows the hand.
        }
        else if (isOpen)
        {
            cover = Mathf.MoveTowards(cover, 1f, deltaTime / coverSeconds);
        }
        else if (pagesDown)
        {
            cover = Mathf.MoveTowards(cover, 0f, deltaTime / coverSeconds);
        }

        float pageStep = deltaTime / pageSeconds;

        // Forward turns run top page first, so each page reads the progress of the one above it
        // after that one moved this frame.
        for (int i = 0; i < turn.Length; i++)
        {
            if (IsPulled(i) || !isOpen || i >= page || turn[i] >= 1f || cover < 1f)
            {
                continue;
            }

            if (i > 0 && turn[i - 1] < pageStagger)
            {
                continue;
            }

            MovePage(i, 1f, pageStep);
        }

        // Turned pages lie on the cover with the last one on top, so they come back in reverse.
        for (int i = turn.Length - 1; i >= 0; i--)
        {
            if (IsPulled(i) || (isOpen && i < page) || turn[i] <= 0f)
            {
                continue;
            }

            if (i < turn.Length - 1 && turn[i + 1] > 1f - pageStagger)
            {
                continue;
            }

            MovePage(i, 0f, pageStep);
        }

        ApplyPose();
    }

    private bool IsPulled(int index)
    {
        return pull != Pull.None && pull != Pull.Cover && pulledPage == index;
    }

    private void MovePage(int index, float target, float step)
    {
        // A page that changes its mind halfway runs its current motion in reverse; switching to the
        // mirrored one there would make it jump.
        if (turn[index] <= 0f || turn[index] >= 1f)
        {
            turningBack[index] = target < 0.5f;
        }

        turn[index] = Mathf.MoveTowards(turn[index], target, step);
    }

    private void ApplyPose()
    {
        Quaternion hinge = Quaternion.Euler(HingeAngle * Mathf.SmoothStep(0f, 1f, cover), 0f, 0f);
        spine.localRotation = spineRest * hinge;
        frontCover.localRotation = coverRest * hinge;

        for (int i = 0; i < pages.Length; i++)
        {
            // A page going back is the same motion mirrored, curling towards its other face.
            float progress = turningBack[i] ? 1f - turn[i] : turn[i];
            float swing = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(progress / LandAt));
            float angle = turningBack[i] ? PageAngle * (1f - swing) : PageAngle * swing;
            float curl = Curl(progress) * 100f;

            pages[i].transform.localRotation = pageRest[i] * Quaternion.Euler(angle, 0f, 0f);
            SetWeight(pages[i], bendBackIndex[i], turningBack[i] ? 0f : curl);
            SetWeight(pages[i], bendFrontIndex[i], turningBack[i] ? curl : 0f);
        }
    }

    private static float Curl(float progress)
    {
        if (progress < CurlPeak)
        {
            return Mathf.SmoothStep(0f, 1f, progress / CurlPeak);
        }

        if (progress < LandAt)
        {
            return Mathf.SmoothStep(1f, CurlAtLanding, (progress - CurlPeak) / (LandAt - CurlPeak));
        }

        return Mathf.SmoothStep(CurlAtLanding, 0f, (progress - LandAt) / (1f - LandAt));
    }

    // Solves 3x^2 - 2x^3 = value for x in [0, 1].
    private static float InverseSmoothStep(float value)
    {
        return 0.5f - Mathf.Sin(Mathf.Asin(1f - 2f * Mathf.Clamp01(value)) / 3f);
    }

    private static void SetWeight(SkinnedMeshRenderer renderer, int shapeIndex, float weight)
    {
        if (shapeIndex >= 0)
        {
            renderer.SetBlendShapeWeight(shapeIndex, weight);
        }
    }
}
