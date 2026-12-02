
using UnityEngine;

[DefaultExecutionOrder(-100)]
[RequireComponent(typeof(PhysicsObject))]
public class BallisticLaunch : MonoBehaviour
{
    [Header("Initial Velocity")]
    [SerializeField]
    private Vector2 initialVelocity = new Vector2(6f, 8f);

    private void Start()
    {
        PhysicsObject physicsObject = GetComponent<PhysicsObject>();

        if (physicsObject == null || physicsObject.body == null)
        {
            Debug.LogError(
                "BallisticLaunch: PhysicsObject body is not initialized.",
                this
            );

            enabled = false;
            return;
        }

        physicsObject.body.isStatic = false;
        physicsObject.body.velocity = initialVelocity;
        physicsObject.body.angularVelocity = 0f;
        physicsObject.body.canRotate = false;
    }
}
