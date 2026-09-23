using UnityEngine;
using UnityEngine.InputSystem;

public class CarController : MonoBehaviour
{
    public WheelCollider frontLeft;
    public WheelCollider frontRight;
    public WheelCollider rearLeft;
    public WheelCollider rearRight;

    // Pivots sitting exactly at each wheel mesh's true geometric center (imported
    // models are often not pivot-centered, so a plain empty at the mesh's rendered
    // center is used as the thing the script actually moves/rotates each frame).
    public Transform frontLeftMesh;
    public Transform frontRightMesh;
    public Transform rearLeftMesh;
    public Transform rearRightMesh;

    // Extra rest-pose rotation applied on top of WheelCollider.GetWorldPose(), for
    // meshes whose axle doesn't already lie along local X at identity rotation.
    public Vector3 meshAxisCorrectionEuler = Vector3.zero;

    public float maxMotorTorque = 1500f;
    public float maxSteerAngle = 30f;
    public float brakeTorque = 3000f;
    [Tooltip("Top speed in m/s before speed upgrades.")]
    public float maxSpeed = 22f;

    // Scales both motor torque and top speed; driven by the truck's speed upgrades.
    [HideInInspector] public float powerMultiplier = 1f;

    Rigidbody rb;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.centerOfMass = new Vector3(0f, -0.5f, 0f);
    }

    void FixedUpdate()
    {
        var kb = Keyboard.current;
        float vertical = 0f;
        float horizontal = 0f;
        bool brake = false;

        if (kb != null)
        {
            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) vertical += 1f;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) vertical -= 1f;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) horizontal += 1f;
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) horizontal -= 1f;
            brake = kb.spaceKey.isPressed;
        }

        float motor = vertical * maxMotorTorque * powerMultiplier;
        float forwardSpeed = Vector3.Dot(rb.linearVelocity, transform.forward);
        if (Mathf.Abs(forwardSpeed) > maxSpeed * powerMultiplier && Mathf.Sign(forwardSpeed) == Mathf.Sign(vertical))
            motor = 0f;
        float steer = horizontal * maxSteerAngle;
        float brakeForce = brake ? brakeTorque : 0f;

        frontLeft.steerAngle = steer;
        frontRight.steerAngle = steer;

        rearLeft.motorTorque = motor;
        rearRight.motorTorque = motor;

        frontLeft.brakeTorque = brakeForce;
        frontRight.brakeTorque = brakeForce;
        rearLeft.brakeTorque = brakeForce;
        rearRight.brakeTorque = brakeForce;

        UpdateWheelVisual(frontLeft, frontLeftMesh);
        UpdateWheelVisual(frontRight, frontRightMesh);
        UpdateWheelVisual(rearLeft, rearLeftMesh);
        UpdateWheelVisual(rearRight, rearRightMesh);
    }

    void UpdateWheelVisual(WheelCollider col, Transform mesh)
    {
        if (mesh == null) return;
        col.GetWorldPose(out Vector3 pos, out Quaternion rot);
        mesh.position = pos;
        mesh.rotation = rot * Quaternion.Euler(meshAxisCorrectionEuler);
    }
}
