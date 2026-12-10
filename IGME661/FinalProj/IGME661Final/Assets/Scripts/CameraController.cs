using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

/// <summary>
/// Island viewer: left-drag pans, right-drag orbits, and scrolling zooms.
/// Keeps the existing InputAction callbacks and supports both camera projections.
/// </summary>
[RequireComponent(typeof(Camera))]
public class CameraController : MonoBehaviour
{
    [Header("Camera tuning")]
    [SerializeField] private float moveSpeed = 5;
    [SerializeField] private float zoomSpeed = 10f;
    [SerializeField] private float rotSpeed = .5f;
    [SerializeField] private float maxZoom = 15;
    [SerializeField] private float minZoom = 2;
    [SerializeField] private float startZoom = 15;

    private Camera thisCam;
    private Bounds islandBounds;
    private bool hasIsland, isMoving, isRotating, moveBegan, rotateBegan, canMove, canRotate;
    private Vector2 moveDelta;
    private float scrollDelta, pitch, yaw, distance, minDistance, maxDistance, zoomCeiling, originalFarClip;
    private Vector3 pivot;

    /// <summary>
    /// Caches the authored viewing angle without changing the camera projection.
    /// </summary>
    private void Awake()
    {
        thisCam = GetComponent<Camera>();
        originalFarClip = thisCam.farClipPlane;
        pitch = transform.eulerAngles.x;
        yaw = transform.eulerAngles.y;
        thisCam.orthographicSize = Mathf.Clamp(startZoom, Mathf.Max(.01f, minZoom), Mathf.Max(minZoom, maxZoom));
    }

    /// <summary>
    /// Fits the island in the viewport and establishes scale-aware zoom limits.
    /// </summary>
    public void FrameIsland(Bounds bounds)
    {
        islandBounds = bounds;
        hasIsland = true;
        pivot = bounds.center;

        float radius = Mathf.Max(.5f, bounds.extents.magnitude);
        float aspect = Mathf.Max(.1f, thisCam.aspect);
        float tangent = Mathf.Tan(thisCam.fieldOfView * Mathf.Deg2Rad * .5f);
        float fitDistance = 0, fitSize = 0, nearest = 0;
        Quaternion toView = Quaternion.Inverse(Quaternion.Euler(pitch, yaw, 0));

        // Fit the actual box corners in camera space instead of a surrounding
        // sphere, which leaves too much empty ocean around low, wide islands.
        for (int x = -1; x <= 1; x += 2)
        {
            for (int y = -1; y <= 1; y += 2)
            {
                for (int z = -1; z <= 1; z += 2)
                {
                    Vector3 corner = toView * Vector3.Scale(bounds.extents, new Vector3(x, y, z));
                    float halfSize = Mathf.Max(Mathf.Abs(corner.y), Mathf.Abs(corner.x) / aspect) * 1.12f;

                    // Perspective half-height at depth d is d * tan(FOV/2)
                    fitDistance = Mathf.Max(fitDistance, halfSize / tangent - corner.z);
                    fitSize = Mathf.Max(fitSize, halfSize);
                    nearest = Mathf.Min(nearest, corner.z);
                }
            }
        }
        thisCam.nearClipPlane = Mathf.Clamp(radius * .01f, .02f, .3f);
        minDistance = -nearest + thisCam.nearClipPlane + .1f;
        fitDistance = Mathf.Max(fitDistance, minDistance);
        maxDistance = Mathf.Max(fitDistance * 3, minDistance + 1);
        distance = Mathf.Clamp(fitDistance, minDistance, maxDistance);
        zoomCeiling = Mathf.Max(maxZoom, fitSize * 2);
        thisCam.orthographicSize = Mathf.Clamp(fitSize, Mathf.Max(.01f, minZoom), zoomCeiling);

        // A positive near plane improves depth precision. UpdatePose keeps the
        // island beyond it instead of allowing the lens to pass through terrain.
        UpdatePose();
    }

    /// <summary>
    /// Refits the island when the dock or window changes the usable viewing area.
    /// </summary>
    public void SetViewport(Rect viewport)
    {
        if (thisCam.rect == viewport) return;
        thisCam.rect = viewport;
        if (hasIsland) FrameIsland(islandBounds);
    }

    /// <summary>
    /// Releases the old island bounds when the simulation is cleared.
    /// </summary>
    public void ClearIsland() => hasIsland = false;

    /// <summary>
    /// Caches pointer movement; each frame consumes the delta only once.
    /// </summary>
    public void OnLook(InputAction.CallbackContext context) => moveDelta = context.ReadValue<Vector2>();

    /// <summary>
    /// Records drag state; LateUpdate checks whether the gesture began over UI.
    /// </summary>
    public void OnMove(InputAction.CallbackContext context)
    {
        bool held = context.started || context.performed;
        if (held && !isMoving) moveBegan = true;
        isMoving = held;
    }

    /// <summary>
    /// Records orbit state without rotating the camera around its own lens.
    /// </summary>
    public void OnRotate(InputAction.CallbackContext context)
    {
        bool held = context.started || context.performed;
        if (held && !isRotating) rotateBegan = true;
        isRotating = held;
    }

    /// <summary>
    /// Defers scrolling until the EventSystem has updated its UI hover state.
    /// </summary>
    public void OnZoom(InputAction.CallbackContext context) => scrollDelta += context.ReadValue<Vector2>().y;

    /// <summary>
    /// Applies gestures after UI processing, leaving the camera still while editing controls.
    /// </summary>
    private void LateUpdate()
    {
        bool overUI = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();

        if (moveBegan) canMove = !overUI;
        if (rotateBegan) canRotate = !overUI;

        moveBegan = rotateBegan = false;

        if (hasIsland && !overUI)
        {
            if (isMoving && canMove)
            {
                // Ground-plane panning cannot lower the lens into a terrace.
                // Convert pixels to world units for a similar feel at each zoom.
                float visibleHeight = thisCam.orthographic ? thisCam.orthographicSize * 2
                    : distance * Mathf.Tan(thisCam.fieldOfView * Mathf.Deg2Rad * .5f) * 2;
                float units = visibleHeight / Mathf.Max(1, thisCam.pixelHeight) * moveSpeed / 5;

                Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
                pivot -= (transform.right * moveDelta.x + forward * moveDelta.y) * units;
            }

            if (isRotating && canRotate) yaw -= moveDelta.x * rotSpeed;
            ApplyZoom(scrollDelta);
            UpdatePose();
        }
        moveDelta = Vector2.zero;
        scrollDelta = 0;
    }

    /// <summary>
    /// Clamps orthographic size or perspective dolly distance for the actual projection.
    /// </summary>
    private void ApplyZoom(float scroll)
    {
        if (Mathf.Abs(scroll) < .01f) return;

        float factor = Mathf.Exp(-Mathf.Clamp(scroll * zoomSpeed * .001f, -2, 2));

        if (thisCam.orthographic)
            thisCam.orthographicSize = Mathf.Clamp(thisCam.orthographicSize * factor, Mathf.Max(.01f, minZoom), zoomCeiling);
        else
            distance = Mathf.Clamp(distance * factor, minDistance, maxDistance);
    }

    /// <summary>
    /// Orbits around the pivot and keeps the island beyond both clipping planes.
    /// </summary>
    private void UpdatePose()
    {
        Quaternion rotation = Quaternion.Euler(pitch, yaw, 0);
        transform.SetPositionAndRotation(pivot - rotation * Vector3.forward * distance, rotation);
        Vector3 forward = transform.forward;
        Vector3 extents = islandBounds.extents;

        // Project the bounding box onto the view direction. Its nearest face
        // must stay beyond the near plane, even after the pivot has been panned.
        float halfDepth = Mathf.Abs(forward.x) * extents.x + Mathf.Abs(forward.y) * extents.y + Mathf.Abs(forward.z) * extents.z;
        float centerDepth = Vector3.Dot(islandBounds.center - transform.position, forward);
        float correction = thisCam.nearClipPlane + .1f - (centerDepth - halfDepth);

        if (correction > 0)
        {
            distance += correction;
            maxDistance = Mathf.Max(maxDistance, distance);
            transform.position -= forward * correction;
            centerDepth += correction;
        }

        // Preserve the authored range for distant scene geometry such as water.
        thisCam.farClipPlane = Mathf.Max(originalFarClip, centerDepth + halfDepth + 10);
    }

    /// <summary>
    /// Prevents disabling/re-enabling the camera from resuming a cached drag.
    /// </summary>
    private void OnDisable()
    {
        isMoving = isRotating = moveBegan = rotateBegan = canMove = canRotate = false;
        moveDelta = Vector2.zero;
        scrollDelta = 0;
    }
}
