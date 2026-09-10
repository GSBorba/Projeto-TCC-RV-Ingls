using UnityEngine;

/// <summary>
/// A wall that rises out of the floor, stands for a few seconds, and vanishes.
///
/// It carries a real collider, so a <see cref="Fireball"/> that hits it is destroyed on impact
/// like any other obstacle.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class StoneWall : MonoBehaviour
{
    private const string LogPrefix = "[StoneWall]";

    [SerializeField]
    [Tooltip("Seconds the wall takes to rise fully out of the floor.")]
    private float riseSeconds = 0.45f;

    [SerializeField]
    [Tooltip("Total seconds from appearing to vanishing, including the rise.")]
    private float lifetime = 5f;

    private Vector3 raisedPosition;
    private Vector3 buriedPosition;
    private float spawnTime;
    private bool despawning;

    private void Awake()
    {
        Rigidbody body = GetComponent<Rigidbody>();

        // Kinematic: the wall is moved by script during the rise, and moving a plain static
        // collider every frame makes the physics engine rebuild its broadphase entry each time.
        body.isKinematic = true;
        body.useGravity = false;
    }

    /// <summary>
    /// Places the wall and starts it rising. Call immediately after instantiating.
    /// </summary>
    /// <param name="footCenter">World point at the base of the wall, on the floor.</param>
    /// <param name="rotation">Facing. The wall is wide along local X and thin along local Z.</param>
    /// <param name="size">Width, height and thickness in meters.</param>
    public void Raise(Vector3 footCenter, Quaternion rotation, Vector3 size)
    {
        transform.rotation = rotation;
        transform.localScale = size;

        // A cube primitive is centered on its origin, so the standing wall's center sits half its
        // height above the floor, and the fully buried one sits half its height below.
        Vector3 halfHeight = Vector3.up * (size.y * 0.5f);
        raisedPosition = footCenter + halfHeight;
        buriedPosition = footCenter - halfHeight;

        transform.position = buriedPosition;
        spawnTime = Time.time;

        Debug.Log($"{LogPrefix} Raising {size.x} x {size.y} m wall at {footCenter}.");
    }

    private void Update()
    {
        if (despawning)
        {
            return;
        }

        float age = Time.time - spawnTime;

        if (age >= lifetime)
        {
            despawning = true;
            Debug.Log($"{LogPrefix} Lifetime reached; despawning.");
            Destroy(gameObject);
            return;
        }

        if (age >= riseSeconds)
        {
            transform.position = raisedPosition;
            return;
        }

        // SmoothStep rather than a linear lerp so the wall decelerates as it locks into place,
        // which reads as heavy instead of as a sliding prop.
        float t = Mathf.SmoothStep(0f, 1f, age / riseSeconds);
        transform.position = Vector3.Lerp(buriedPosition, raisedPosition, t);
    }
}
