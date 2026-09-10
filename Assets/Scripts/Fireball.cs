using UnityEngine;

/// <summary>
/// A voice-spawned projectile: flies in a straight line from where it was launched and removes
/// itself as soon as it hits something, travels past <see cref="maxDistance"/>, or outlives
/// <see cref="maxLifetime"/>. The last two are safety nets so a shot fired into open sky (very
/// easy to do in passthrough) can never leak a live Rigidbody for the rest of the session.
///
/// Spawned by <see cref="FireballVoiceController"/>, which calls <see cref="Launch"/> right
/// after instantiation.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class Fireball : MonoBehaviour
{
    private const string LogPrefix = "[Fireball]";

    [SerializeField]
    [Tooltip("Travel speed in meters per second.")]
    private float speed = 6f;

    [SerializeField]
    [Tooltip("Despawn once this far (in meters) from the launch point.")]
    private float maxDistance = 20f;

    [SerializeField]
    [Tooltip("Despawn after this many seconds no matter what. Backstop for the distance check.")]
    private float maxLifetime = 8f;

    [SerializeField]
    [Tooltip("Ignore collisions for this long after launch, so the ball does not instantly die on the hand that fired it.")]
    private float armingTime = 0.1f;

    [SerializeField]
    [Tooltip("Whether the ball arcs downward instead of flying perfectly straight.")]
    private bool useGravity;

    private Rigidbody body;
    private Vector3 launchPosition;
    private float launchTime;
    private bool despawning;

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
        body.useGravity = useGravity;

        // Discrete detection lets a 6 m/s sphere tunnel straight through thin colliders (the
        // demo scene's table top, the UI panels) when its per-step movement exceeds their
        // thickness. Continuous sweeps the path between fixed steps instead.
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        body.interpolation = RigidbodyInterpolation.Interpolate;
    }

    /// <summary>
    /// Places the ball and sends it flying. Call this immediately after instantiating, before
    /// the first physics step, so <see cref="launchPosition"/> matches where it actually starts.
    /// </summary>
    /// <param name="position">World-space spawn point.</param>
    /// <param name="direction">World-space travel direction. Does not need to be normalized.</param>
    public void Launch(Vector3 position, Vector3 direction)
    {
        Vector3 heading = direction.sqrMagnitude > Mathf.Epsilon
            ? direction.normalized
            : transform.forward;

        transform.position = position;
        transform.rotation = Quaternion.LookRotation(heading);

        launchPosition = position;
        launchTime = Time.time;

        body.position = position;
        body.linearVelocity = heading * speed;

        Debug.Log($"{LogPrefix} Launched from {position} toward {heading} at {speed} m/s.");
    }

    private void Update()
    {
        if (despawning)
        {
            return;
        }

        if (Time.time - launchTime >= maxLifetime)
        {
            Despawn("lifetime expired");
            return;
        }

        if ((transform.position - launchPosition).sqrMagnitude >= maxDistance * maxDistance)
        {
            Despawn("flew too far");
        }
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (despawning)
        {
            return;
        }

        // The hand that fired the ball is still overlapping it for the first few frames (the
        // XRI hands rig carries poke/grab colliders), so an unarmed hit is almost always the
        // shooter rather than a real target.
        if (Time.time - launchTime < armingTime)
        {
            return;
        }

        Despawn($"hit {collision.collider.name}");
    }

    private void Despawn(string reason)
    {
        despawning = true;
        Debug.Log($"{LogPrefix} Despawning ({reason}).");
        Destroy(gameObject);
    }
}
