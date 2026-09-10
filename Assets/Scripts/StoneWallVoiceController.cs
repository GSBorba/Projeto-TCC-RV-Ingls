using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;

/// <summary>
/// Says "stone wall", gets a large brown wall rising out of the floor a few meters ahead, facing
/// the user. It stands for a few seconds and then disappears.
/// </summary>
public class StoneWallVoiceController : VoiceCommandBehaviour
{
    private const string LogPrefix = "[StoneWallVoiceController]";

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");

    [Header("Placement")]
    [SerializeField]
    [Tooltip("Scene XR Origin, used for the head pose and the floor height. Found automatically if left empty.")]
    private XROrigin xrOrigin;

    [SerializeField]
    [Tooltip("Meters ahead of the user the wall appears.")]
    private float distance = 2.5f;

    [Header("Wall")]
    [SerializeField]
    [Tooltip("Width, height and thickness in meters.")]
    private Vector3 size = new Vector3(3f, 2.5f, 0.3f);

    [SerializeField]
    [Tooltip("Optional. Prefab to spawn. Left empty, a brown box is built at runtime.")]
    private StoneWall wallPrefab;

    [SerializeField]
    [Tooltip("Wall color. Ignored when a prefab is assigned.")]
    private Color color = new Color(0.36f, 0.25f, 0.17f);

    protected override string CommandName => "Stone Wall";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoBootstrap()
    {
        EnsureInScene<StoneWallVoiceController>();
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
        return ContainsPhrase(spokenWords, "stone", "wall");
    }

    protected override void Execute()
    {
        Raise();
    }

    /// <summary>
    /// Raises one wall in front of the user. Safe to call directly without going through voice.
    /// </summary>
    public void Raise()
    {
        if (xrOrigin == null)
        {
            xrOrigin = FindAnyObjectByType<XROrigin>(FindObjectsInactive.Exclude);
        }

        if (xrOrigin == null || xrOrigin.Camera == null)
        {
            VoiceCaptionHud.Report("Heard Stone Wall, but there is no XR camera to place it in front of.");
            return;
        }

        Transform head = xrOrigin.Camera.transform;

        // Flattened to the horizontal plane: using the raw camera forward would tilt the wall with
        // the user's head, and looking at the floor would bury it or stand it on its face.
        Vector3 facing = Vector3.ProjectOnPlane(head.forward, Vector3.up);

        if (facing.sqrMagnitude <= Mathf.Epsilon)
        {
            // Looking straight up or down leaves no horizontal component to work with; the head's
            // up axis points along the view direction in that pose, so it recovers the heading.
            facing = Vector3.ProjectOnPlane(head.up, Vector3.up);
        }

        if (facing.sqrMagnitude <= Mathf.Epsilon)
        {
            VoiceCaptionHud.Report("Heard Stone Wall, but could not work out which way you are facing.");
            return;
        }

        facing.Normalize();

        // The rig's own Y is the tracked floor, which is where the wall should stand — not the
        // head's Y, and not world zero, either of which would leave it floating or sunk.
        float floorY = xrOrigin.Origin.transform.position.y;
        Vector3 headOnFloor = new Vector3(head.position.x, floorY, head.position.z);
        Vector3 footCenter = headOnFloor + facing * distance;

        StoneWall wall = wallPrefab != null ? Instantiate(wallPrefab) : CreateDefaultWall();

        wall.Raise(footCenter, Quaternion.LookRotation(facing, Vector3.up), size);
        VoiceCaptionHud.Report($"Stone Wall raised {distance} m ahead.");
    }

    /// <summary>
    /// Builds a plain brown box so the command works with no prefab authored up front. Assign Wall
    /// Prefab in the Inspector to replace it with a real art asset.
    /// </summary>
    private StoneWall CreateDefaultWall()
    {
        GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        box.name = "StoneWall";

        Shader litShader = Shader.Find("Universal Render Pipeline/Lit");

        if (litShader != null)
        {
            // A fresh Material instance, never the shared default: mutating the shared URP
            // material would recolor every other object using it.
            Material material = new Material(litShader);
            material.SetColor(BaseColorId, color);

            // Stone is not shiny, and the default 0.5 smoothness reads as wet plastic under the
            // demo scene's lighting.
            material.SetFloat(SmoothnessId, 0.05f);
            box.GetComponent<Renderer>().material = material;
        }
        else
        {
            Debug.LogWarning($"{LogPrefix} URP Lit shader not found; the wall will use the default material.");
        }

        box.AddComponent<Rigidbody>();
        return box.AddComponent<StoneWall>();
    }
}
