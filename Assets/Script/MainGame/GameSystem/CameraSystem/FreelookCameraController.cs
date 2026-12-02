using UnityEngine;
using Unity.Cinemachine;

public class FreelookCameraController : MonoBehaviour
{
    [Header("Camera")]
    [SerializeField] private CinemachineCamera freeLookCamera;


    [Header("Movement")]
    [SerializeField] private float moveSpeed = 15f;
    [SerializeField] private bool enableDragPanMove = false;


    [Header("Movement Bounds (XZ plane)")]
    [Tooltip("可移動範圍的中心；留空則使用遊戲開始時 Locator 的位置")]
    [SerializeField] private Transform boundsCenter;
    [Tooltip("離中心的最大水平距離，超過後無法再前進")]
    [SerializeField] private float maxDistanceFromCenter = 20f;


    [Header("Rotation")]
    [SerializeField] private float rotateSpeed = 60f;
    [Tooltip("相對初始朝向，左右各可旋轉的最大角度")]
    [SerializeField, Range(0f, 180f)] private float maxYawAngle = 60f;


    [Header("Zoom")]
    [SerializeField] private float minFieldOfView = 20f;
    [SerializeField] private float maxFieldOfView = 80f;

    private bool dragPanMoveActive;
    private Vector2 lastMousePosition;
    private float targetFieldOfView = 50;
    private Vector3 _center;
    private Quaternion _initialRotation;
    private float _yawOffset;

    #region Unity Lifecycle
    private void Awake()
    {
        _center = boundsCenter != null ? boundsCenter.position : transform.position;
        _initialRotation = transform.rotation;
    }

    private void Update()
    {
        HandleCameraMovement();
        if(enableDragPanMove)
        {
            HandleCameraMovementDrag();
        }

        HandleCameraRotation();

        HandleCameraZoom();
    }
    #endregion

    #region Camera Controls
    private void HandleCameraMovement()
    {
        Vector2 input = Vector2.zero;
        if (Input.GetKey(KeyCode.W)) input.y += 1f;
        if (Input.GetKey(KeyCode.S)) input.y -= 1f;
        if (Input.GetKey(KeyCode.A)) input.x -= 1f;
        if (Input.GetKey(KeyCode.D)) input.x += 1f;

        if (input == Vector2.zero) return;
        input.Normalize(); // 避免斜向移動比較快


        // 投影到水平面，避免 Locator 傾斜時 Y 軸飄移
        Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        Vector3 right = Vector3.ProjectOnPlane(transform.right, Vector3.up).normalized;

        Vector3 moveDir = forward * input.y + right * input.x;
        Vector3 newPos = transform.position + moveDir * moveSpeed * Time.deltaTime;

        // 限制在以 _center 為圓心的水平範圍內（超出時會貼著邊界滑動）
        Vector3 flatOffset = new Vector3(newPos.x - _center.x, 0f, newPos.z - _center.z);
        flatOffset = Vector3.ClampMagnitude(flatOffset, maxDistanceFromCenter);
        newPos.x = _center.x + flatOffset.x;
        newPos.z = _center.z + flatOffset.z;

        transform.position = newPos;
    }

    private void HandleCameraMovementDrag()
    {
        Vector3 inputDir = new Vector3(0, 0, 0);

        if(Input.GetMouseButtonDown(1) && Input.GetKey(KeyCode.LeftControl))
        {
            dragPanMoveActive = true;
            lastMousePosition = Input.mousePosition;
        }
        if (Input.GetMouseButtonUp(1))
        {
            dragPanMoveActive = false;
        }

        if (dragPanMoveActive)
        {
            Vector2 mouseMovementDelta = (Vector2)Input.mousePosition - lastMousePosition;
            
            float dragSpeed = 2f;
            inputDir.x = mouseMovementDelta.x * dragSpeed;
            inputDir.z = mouseMovementDelta.y * dragSpeed;
            lastMousePosition = Input.mousePosition;
        }
    }

    private void HandleCameraRotation()
    {
        float rotateDir = 0f;
        if (Input.GetKey(KeyCode.Q)) rotateDir = +1f;
        if (Input.GetKey(KeyCode.E)) rotateDir = -1f;

        if (rotateDir == 0f) return;

        // 自己累積偏移角並 clamp，避免 eulerAngles 在 0/360 環繞的問題
        _yawOffset = Mathf.Clamp(
            _yawOffset + rotateDir * rotateSpeed * Time.deltaTime,
            -maxYawAngle, maxYawAngle);

        transform.rotation = Quaternion.Euler(0f, _yawOffset, 0f) * _initialRotation;
    }

    private void HandleCameraZoom()
    {
        if (freeLookCamera == null)
        {
            Debug.LogWarning("freeLookCamera 或 m_Lens 未初始化");
            return;
        }

        if (Input.mouseScrollDelta.y > 0)
        {
            targetFieldOfView -= 5f;
        }
        if (Input.mouseScrollDelta.y < 0)
        {
            targetFieldOfView += 5f;
        }
        targetFieldOfView = Mathf.Clamp(targetFieldOfView, minFieldOfView, maxFieldOfView);

        float zoomSpeed = 10f;
        freeLookCamera.Lens.FieldOfView = 
            Mathf.Lerp(freeLookCamera.Lens.FieldOfView, targetFieldOfView, zoomSpeed * Time.deltaTime);
    }
    #endregion

#if UNITY_EDITOR
    // 選取 Locator 時，在 Scene 視窗畫出可移動範圍
    private void OnDrawGizmosSelected()
    {
        Vector3 c = Application.isPlaying
            ? _center
            : (boundsCenter != null ? boundsCenter.position : transform.position);

        Gizmos.color = Color.cyan;
        const int segments = 48;
        Vector3 prev = c + new Vector3(maxDistanceFromCenter, 0f, 0f);
        for (int i = 1; i <= segments; i++)
        {
            float a = i * Mathf.PI * 2f / segments;
            Vector3 next = c + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * maxDistanceFromCenter;
            Gizmos.DrawLine(prev, next);
            prev = next;
        }
    }
#endif
}
