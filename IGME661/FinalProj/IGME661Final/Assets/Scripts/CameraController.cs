using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Input System camera controls for dragging, yaw rotation, and orthographic zoom.</summary>
public class CameraController : MonoBehaviour
{
    // Input callbacks cache pointer movement and button states; LateUpdate applies
    // movement after the rest of the frame's scene updates.
    private Vector2 moveDelta;
    private bool isMoving, isRotating;
    private float xRot;
    private Camera thisCam;

    [Header("Camera tuning")]
    [SerializeField] private float moveSpeed = 5;
    [SerializeField] private float zoomSpeed = 10f;
    [SerializeField] private float rotSpeed = .5f;

    // These limits clamp the starting size only; scroll zoom is currently unclamped.
    [SerializeField] private float maxZoom = 15;
    [SerializeField] private float minZoom = 2;
    [SerializeField] private float startZoom = 15;


    /// <summary>Caches the camera and initial pitch, which is preserved during yaw rotation.</summary>
    private void Awake()
    {
        xRot = transform.rotation.eulerAngles.x;
        thisCam = GetComponent<Camera>();
    }

    /// <summary>Sets the initial orthographic size within the configured starting limits.</summary>
    private void Start()
    {
        thisCam.orthographicSize = Mathf.Clamp(startZoom, minZoom, maxZoom);
    }

    /// <summary>Reads the pointer delta shared by drag movement and rotation.</summary>
    public void OnLook(InputAction.CallbackContext context)
    {
        moveDelta = context.ReadValue<Vector2>();
        //Debug.Log("Cam delta: " + delta);
    }

    /// <summary>Enables dragging while the move action is held; cancellation disables it.</summary>
    public void OnMove(InputAction.CallbackContext context)
    {
        // As long as we are clicking or holding button, we are moving
        isMoving = context.started || context.performed;
    }

    /// <summary>Enables yaw control while the rotate action is held.</summary>
    public void OnRotate(InputAction.CallbackContext context)
    {
        isRotating = context.started || context.performed;
    }

    /// <summary>Changes orthographic size from vertical scroll input, ignoring tiny scroll values.</summary>
    public void OnZoom(InputAction.CallbackContext context)
    {
        Debug.Log("OnZoom context Y: " + context.ReadValue<Vector2>().y);
        float scroll = context.ReadValue<Vector2>().y;

        if (Mathf.Abs(scroll) < 0.01f) return;

        thisCam.orthographicSize -= scroll * zoomSpeed * 0.01f;
    }

    /// <summary>Applies the cached drag and rotation inputs to the camera transform.</summary>
    private void LateUpdate()
    {
        if (isMoving)
        {
            // Move opposite the drag along the camera's own right/up axes so the
            // scene follows the pointer even when the camera has been rotated.
            Vector3 pos = transform.right * (moveDelta.x * -moveSpeed);
            pos += transform.up * (moveDelta.y * -moveSpeed);
            transform.position += pos * Time.deltaTime;
        }

        if (isRotating)
        {
            // Keep the resulting yaw, then restore the initial pitch and zero roll.
            transform.Rotate(new Vector3(xRot, -moveDelta.x * rotSpeed, 0.0f));
            transform.rotation = Quaternion.Euler(xRot, transform.rotation.eulerAngles.y, 0.0f);
        }

    }
}
