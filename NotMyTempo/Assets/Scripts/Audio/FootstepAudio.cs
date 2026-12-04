using UnityEngine;
using FMODUnity;
using FMOD.Studio;

public class FootstepAudio : MonoBehaviour
{
    [Header("FMOD Events")]
    [SerializeField] private EventReference footstepEvent;
    [SerializeField] private string surfaceParameterName = "Terrain";

    [Header("Settings")]
    [SerializeField] private float stepInterval = 0.5f;
    [SerializeField] private float minMoveSpeed = 0.1f;
    [SerializeField] private float raycastDistance = 1.2f;
    [SerializeField] private LayerMask groundMask;

    private CharacterController controller;
    private Vector3 previousPosition;
    private float stepTimer;
    private bool wasGrounded;
    private int currentSurfaceIndex;

    private PlayerMotor playerMotor;

    void Start()
    {
        controller = GetComponent<CharacterController>();
        playerMotor = GetComponent<PlayerMotor>();

        if (controller == null)
            Debug.LogError("No CharacterController found!");

        if (playerMotor == null)
            Debug.LogError("No PlayerMotor found!");

        previousPosition = transform.position;
        stepTimer = stepInterval;
    }

    void Update()
    {
        if (controller == null)
            return;

        bool isGrounded = playerMotor != null && playerMotor.IsGrounded;
        float speed = Vector3.Distance(transform.position, previousPosition) / Time.deltaTime;

        // Debug.Log($"Grounded: {isGrounded}, Speed: {speed:F2}, Timer: {stepTimer:F2}");

        DetectSurface();

        // Footsteps
        if (isGrounded && speed > minMoveSpeed && IsPlayerWalking())
        {
            stepTimer -= Time.deltaTime;

            //Debug.Log($"Footstep countdown: {stepTimer:F2}");

            if (stepTimer <= 0f)
            {
                //Debug.Log("<color=green>Playing FOOTSTEP sound.</color>");
                PlayFootstepSound();
                stepTimer = stepInterval;
            }
        }
        else
        {
            stepTimer = stepInterval;
        }

        wasGrounded = isGrounded;
        previousPosition = transform.position;
    }

    private bool IsPlayerWalking()
    {
        return playerMotor != null && playerMotor.HasMoveInput;
    }

    private void DetectSurface()
    {
        if (Physics.Raycast(transform.position + Vector3.up * 0.2f, Vector3.down, out RaycastHit hit, raycastDistance, groundMask))
        {
            string tag = hit.collider.tag;
            //Debug.Log($"Surface detected: {tag}");

            switch (tag)
            {
                case "ConcreteFloor":
                    currentSurfaceIndex = 0;
                    break;
                case "MetalFloor":
                    currentSurfaceIndex = 1;
                    break;
                default:
                    currentSurfaceIndex = 0;
                    break;
            }
        }
        else
        {
            //Debug.LogWarning("<color=orange>No ground hit detected! Check groundMask or raycast distance.</color>");
        }
    }

    private void PlayFootstepSound()
    {
        // Debug.Log($"Sending FMOD Footstep — SurfaceIndex = {currentSurfaceIndex}");
        //Debug.Log("Footstep Surface Index: " + currentSurfaceIndex);

        EventInstance stepInstance = RuntimeManager.CreateInstance(footstepEvent);
        stepInstance.set3DAttributes(RuntimeUtils.To3DAttributes(transform));
        stepInstance.setParameterByName(surfaceParameterName, (float)currentSurfaceIndex);
        stepInstance.start();
        stepInstance.release();
    }
}

