using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// Lets the player tick the checkboxes printed on the notebook's pages.
///
/// The model ships one check mark per printed box (<c>Caderno_Check_P1_Q1_Charles</c>, a child of its
/// page, sitting on the box and switched off). Ticking a box just switches its mark on, so the boxes
/// are located from the marks themselves and need no colliders.
///
/// With the notebook held open in one hand, the other hand ticks or clears a box in two ways:
/// - pointing its ray at the box and pulling the trigger;
/// - touching the box with the fingertip / the tip of the controller.
/// </summary>
[RequireComponent(typeof(InvestigationNotebook))]
[RequireComponent(typeof(XRGrabInteractable))]
public class NotebookCheckboxes : MonoBehaviour
{
    private const string MarkPrefix = "Caderno_Check_";
    private const string BendBackShape = "BendBack";
    private const string BendFrontShape = "BendFront";

    // The mark is drawn slightly up and to the right of the box it ticks, like a handwritten one.
    private static readonly Vector3 BoxFromMark = new Vector3(0.0008f, -0.0008f, 0f);

    [Header("Pointing")]
    [SerializeField]
    [Tooltip("How far, in meters, the pointed or touched spot may be from the centre of a box and still count. The boxes are 1 cm wide.")]
    private float snapRadius = 0.011f;

    [SerializeField]
    [Tooltip("The ray only reaches the page from this close, in meters, so pointing across the room never ticks a box.")]
    private float maxPointDistance = 0.8f;

    [Header("Touching")]
    [SerializeField]
    [Tooltip("The fingertip counts as touching the paper from this height above it, in meters.")]
    private float touchHeight = 0.005f;

    [SerializeField]
    [Tooltip("After a touch the fingertip must lift this far off the paper, in meters, before it can touch again.")]
    private float liftHeight = 0.02f;

    [Header("Feedback")]
    [SerializeField]
    [Tooltip("Tint laid over the box that is being pointed at.")]
    private Color highlightColor = new Color(1f, 0.72f, 0.2f, 0.45f);

    [SerializeField]
    [Tooltip("Side of the highlight square, in meters.")]
    private float highlightSize = 0.012f;

    private class Mark
    {
        public Transform transform;
        public SkinnedMeshRenderer renderer;
        public SkinnedMeshRenderer page;
        public int bendBack;
        public int bendFront;
        public int pageBendBack;
        public int pageBendFront;
    }

    private InvestigationNotebook notebook;
    private XRGrabInteractable grab;
    private readonly Dictionary<SkinnedMeshRenderer, List<Mark>> marksByPage = new Dictionary<SkinnedMeshRenderer, List<Mark>>();
    private readonly List<Mark> ticked = new List<Mark>();
    private readonly HashSet<XRPokeInteractor> liftedFingers = new HashSet<XRPokeInteractor>();
    private NearFarInteractor[] hands = new NearFarInteractor[0];
    private XRPokeInteractor[] fingers = new XRPokeInteractor[0];
    private Transform highlight;

    private void Awake()
    {
        notebook = GetComponent<InvestigationNotebook>();
        grab = GetComponent<XRGrabInteractable>();

        foreach (SkinnedMeshRenderer page in notebook.Pages)
        {
            var marks = new List<Mark>();

            foreach (SkinnedMeshRenderer renderer in page.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!renderer.name.StartsWith(MarkPrefix))
                {
                    continue;
                }

                var mark = new Mark
                {
                    transform = renderer.transform,
                    renderer = renderer,
                    page = page,
                    bendBack = renderer.sharedMesh.GetBlendShapeIndex(BendBackShape),
                    bendFront = renderer.sharedMesh.GetBlendShapeIndex(BendFrontShape),
                    pageBendBack = page.sharedMesh.GetBlendShapeIndex(BendBackShape),
                    pageBendFront = page.sharedMesh.GetBlendShapeIndex(BendFrontShape),
                };

                marks.Add(mark);

                if (renderer.gameObject.activeSelf)
                {
                    ticked.Add(mark);
                }
            }

            marksByPage[page] = marks;
        }

        highlight = BuildHighlight();
    }

    private void Update()
    {
        Mark pointedAt = null;

        if (grab.isSelected && notebook.IsSettled && marksByPage.TryGetValue(notebook.Pages[notebook.CurrentPage], out List<Mark> marks) && marks.Count > 0)
        {
            if (hands.Length == 0)
            {
                hands = FindObjectsByType<NearFarInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                fingers = FindObjectsByType<XRPokeInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            }

            pointedAt = UpdateRays(marks) ?? pointedAt;
            pointedAt = UpdateFingers(marks) ?? pointedAt;
        }
        else
        {
            liftedFingers.Clear();
        }

        ShowHighlight(pointedAt);
    }

    // After the notebook moved its pages this frame.
    private void LateUpdate()
    {
        // A ticked mark curls with its page.
        foreach (Mark mark in ticked)
        {
            CopyWeight(mark.page, mark.pageBendBack, mark.renderer, mark.bendBack);
            CopyWeight(mark.page, mark.pageBendFront, mark.renderer, mark.bendFront);
        }
    }

    private Mark UpdateRays(List<Mark> marks)
    {
        Mark pointedAt = null;
        Transform page = marks[0].page.transform;
        float paper = marks[0].transform.localPosition.z;

        foreach (NearFarInteractor hand in hands)
        {
            if (!IsFreeHand(hand) || hand.farInteractionCaster == null)
            {
                continue;
            }

            Transform origin = hand.farInteractionCaster.effectiveCastOrigin;

            if (origin == null)
            {
                continue;
            }

            // The page lies in its own XY plane, printed face towards +Z.
            Vector3 from = page.InverseTransformPoint(origin.position);
            Vector3 along = page.InverseTransformDirection(origin.forward);

            if (from.z <= paper || along.z >= 0f)
            {
                continue;
            }

            float distance = (paper - from.z) / along.z;

            if (distance > maxPointDistance)
            {
                continue;
            }

            Mark mark = Nearest(marks, from + along * distance);

            if (mark == null)
            {
                continue;
            }

            pointedAt = mark;

            if (hand.activateInput.ReadWasPerformedThisFrame())
            {
                Toggle(mark, hand);
            }
        }

        return pointedAt;
    }

    private Mark UpdateFingers(List<Mark> marks)
    {
        Mark pointedAt = null;
        Transform page = marks[0].page.transform;
        float paper = marks[0].transform.localPosition.z;

        foreach (XRPokeInteractor finger in fingers)
        {
            if (!IsFreeHand(finger))
            {
                continue;
            }

            Vector3 tip = page.InverseTransformPoint(finger.GetAttachTransform(grab).position);
            float height = tip.z - paper;

            // A touch has to come down onto the paper: a finger that slides in sideways, or comes
            // from behind the page, was never seen lifted and does nothing.
            if (height > liftHeight)
            {
                liftedFingers.Add(finger);
            }

            Mark mark = height > -liftHeight && height < liftHeight * 2f ? Nearest(marks, tip) : null;

            if (mark == null)
            {
                continue;
            }

            pointedAt = mark;

            if (height > touchHeight || !liftedFingers.Remove(finger))
            {
                continue;
            }

            // A hand that is gripping, or is on the edge it would pull the page by, is turning the
            // page rather than ticking a box.
            NearFarInteractor hand = HandOf(finger);

            if (hand != null && (hand.selectInput.ReadIsPerformed() || notebook.IsOnPullEdge(hand)))
            {
                continue;
            }

            Toggle(mark, hand);
        }

        return pointedAt;
    }

    // The hand that is not holding the notebook.
    private bool IsFreeHand(XRBaseInteractor interactor)
    {
        if (interactor == null || !interactor.isActiveAndEnabled)
        {
            return false;
        }

        foreach (IXRSelectInteractor holder in grab.interactorsSelecting)
        {
            if (ReferenceEquals(holder, interactor))
            {
                return false;
            }

            if (holder.handedness != InteractorHandedness.None && holder.handedness == interactor.handedness)
            {
                return false;
            }
        }

        return true;
    }

    private NearFarInteractor HandOf(XRPokeInteractor finger)
    {
        foreach (NearFarInteractor hand in hands)
        {
            if (hand != null && hand.isActiveAndEnabled && hand.handedness == finger.handedness)
            {
                return hand;
            }
        }

        return null;
    }

    private Mark Nearest(List<Mark> marks, Vector3 pagePoint)
    {
        Mark nearest = null;
        float nearestSqr = snapRadius * snapRadius;

        foreach (Mark mark in marks)
        {
            Vector2 offset = pagePoint - (mark.transform.localPosition + BoxFromMark);

            if (offset.sqrMagnitude <= nearestSqr)
            {
                nearest = mark;
                nearestSqr = offset.sqrMagnitude;
            }
        }

        return nearest;
    }

    private void Toggle(Mark mark, NearFarInteractor hand)
    {
        bool tick = !mark.transform.gameObject.activeSelf;
        mark.transform.gameObject.SetActive(tick);

        if (tick)
        {
            ticked.Add(mark);
        }
        else
        {
            ticked.Remove(mark);
        }

        if (hand != null)
        {
            hand.SendHapticImpulse(0.4f, 0.05f);
        }
    }

    private void ShowHighlight(Mark mark)
    {
        if (mark == null)
        {
            highlight.gameObject.SetActive(false);
            return;
        }

        // Just over the mark, which itself floats a hair above the paper.
        highlight.SetParent(mark.page.transform, false);
        highlight.localPosition = mark.transform.localPosition + BoxFromMark + new Vector3(0f, 0f, 0.0001f);
        highlight.localRotation = Quaternion.identity;
        highlight.gameObject.SetActive(true);
    }

    private Transform BuildHighlight()
    {
        float half = highlightSize * 0.5f;
        var mesh = new Mesh { name = "Checkbox Highlight" };
        mesh.vertices = new[] { new Vector3(-half, -half, 0f), new Vector3(half, -half, 0f), new Vector3(half, half, 0f), new Vector3(-half, half, 0f) };
        mesh.colors = new[] { Color.white, Color.white, Color.white, Color.white };
        mesh.uv = new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up };
        mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };

        // Sprites/Default is unlit, blended, two-sided and always included in builds.
        var material = new Material(Shader.Find("Sprites/Default")) { color = highlightColor };

        var quad = new GameObject("Checkbox Highlight");
        quad.transform.SetParent(transform, false);
        quad.AddComponent<MeshFilter>().sharedMesh = mesh;
        var quadRenderer = quad.AddComponent<MeshRenderer>();
        quadRenderer.sharedMaterial = material;
        quadRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        quadRenderer.receiveShadows = false;
        quad.SetActive(false);
        return quad.transform;
    }

    private static void CopyWeight(SkinnedMeshRenderer from, int fromIndex, SkinnedMeshRenderer to, int toIndex)
    {
        if (fromIndex < 0 || toIndex < 0)
        {
            return;
        }

        float weight = from.GetBlendShapeWeight(fromIndex);

        if (to.GetBlendShapeWeight(toIndex) != weight)
        {
            to.SetBlendShapeWeight(toIndex, weight);
        }
    }
}
