using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// 第一人称玩家控制：WASD 移动、鼠标转视角、ESC 解锁鼠标、点击画面重新锁定。
/// 移动速度受开始页面「设置」中的移动倍速影响。
/// </summary>
public class PlayerController : MonoBehaviour
{
    public float baseMoveSpeed = 4.2f;
    public float mouseSensitivity = 2.2f;
    public Transform cameraPitch;
    public float gravity = -18f;
    public AudioSource footstepSource;
    public AudioClip footstepClip;
    public float footstepInterval = 0.46f;

    CharacterController controller;
    float yaw;
    float pitch;
    float verticalVelocity;
    float footstepTimer;
    float lookWarmup;

    // ---- 触屏（移动端）虚拟输入 ----
    public bool touchMode;
    public Vector2 virtualMove;
    public Vector2 virtualLook;
    public float touchLookSensitivity = 0.16f;

    public bool InputLocked { get; set; }
    public bool CursorLocked { get; private set; }

    void OnApplicationFocus(bool focus){if(!focus){virtualMove=virtualLook=Vector2.zero;}}
    void OnApplicationPause(bool paused){if(paused){virtualMove=virtualLook=Vector2.zero;}}
    void Awake()
    {
        controller = GetComponent<CharacterController>();
        if (controller == null) controller = gameObject.AddComponent<CharacterController>();
        controller.height = 1.75f;
        controller.radius = 0.32f;
        controller.center = new Vector3(0f, 0.875f, 0f);
        yaw = transform.eulerAngles.y;
    }

    FareGateRow[] gates;
    GameplayUI gateUI;
    float nextGateHint;
    void Start()
    {
        gates=FindObjectsOfType<FareGateRow>();
        gateUI=FindObjectOfType<GameplayUI>();
        LockCursor(!touchMode);
        pitch = 0f;
        if (cameraPitch != null) cameraPitch.localRotation = Quaternion.identity;
    }

    void Update()
    {
        if (InputLocked||MetroControl.Blocked||Time.timeScale==0)return;
        if (lookWarmup > 0f) lookWarmup -= Time.deltaTime;

        if (Input.GetKeyDown(KeyCode.Escape))
        {
            LockCursor(false);
        }
        else if (!touchMode && Input.GetMouseButtonDown(0) && !CursorLocked && !IsPointerOverUI())
        {
            LockCursor(true);
        }

        bool canControl = !InputLocked && (CursorLocked || touchMode);
        if (canControl)
        {
            if (lookWarmup <= 0f) HandleLook();
            HandleMove();
        }
    }

    void HandleLook()
    {
        if (cameraPitch == null) return;
        if (touchMode)
        {
            yaw += virtualLook.x * touchLookSensitivity;
            pitch = Mathf.Clamp(pitch - virtualLook.y * touchLookSensitivity, -78f, 78f);
            virtualLook = Vector2.zero;
        }
        else
        {
            float rawX = Mathf.Clamp(Input.GetAxis("Mouse X"), -6f, 6f);
            float rawY = Mathf.Clamp(Input.GetAxis("Mouse Y"), -6f, 6f);
            float mouseX = rawX * mouseSensitivity;
            float mouseY = rawY * mouseSensitivity;
            yaw += mouseX;
            pitch = Mathf.Clamp(pitch - mouseY, -78f, 78f);
        }
        transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        cameraPitch.localRotation = Quaternion.Euler(pitch, 0f, 0f);
    }

    void HandleMove()
    {
        float h = touchMode ? virtualMove.x : Input.GetAxisRaw("Horizontal");
        float v = touchMode ? virtualMove.y : Input.GetAxisRaw("Vertical");
        Vector3 dir = transform.right * h + transform.forward * v;
        if (dir.sqrMagnitude > 1f) dir.Normalize();

        float speed = baseMoveSpeed * GameSettings.MoveSpeed;
        Vector3 move = dir * speed;

        if (controller.isGrounded && verticalVelocity < 0f) verticalVelocity = -2f;
        verticalVelocity += gravity * Time.deltaTime;
        move.y = verticalVelocity;
        MoveChecked(move * Time.deltaTime);

        UpdateFootsteps(dir.sqrMagnitude > 0.01f);
    }

    void UpdateFootsteps(bool moving)
    {
        if (footstepSource == null || footstepClip == null) return;
        if (!moving || !controller.isGrounded)
        {
            footstepTimer = 0f;
            return;
        }

        footstepTimer -= Time.deltaTime;
        if (footstepTimer <= 0f)
        {
            footstepTimer = footstepInterval / Mathf.Max(0.6f, GameSettings.MoveSpeed);
            footstepSource.pitch = Random.Range(0.94f, 1.06f);
            footstepSource.PlayOneShot(footstepClip, 0.55f);
        }
    }

    public void MoveChecked(Vector3 step)
    {
        // Subdivide fast movement so sliding along a cabinet cannot change lanes in one step.
        int chunks=Mathf.Max(1,Mathf.CeilToInt(new Vector2(step.x,step.z).magnitude/.18f));
        for(int i=0;i<chunks;i++)
        {
            Vector3 delta=step/chunks;
            if(gates!=null)foreach(var gate in gates)
            {
                if(!gate||!gate.Limit(transform.position,ref delta,out bool entering))continue;
                if(gateUI&&Time.unscaledTime>=nextGateHint)
                {
                    nextGateHint=Time.unscaledTime+2;
                    gateUI.FlashWarning(entering?"此处只出不进，请走进站闸机":"此处只进不出，请走出站闸机",1.65f);
                }
            }
            controller.Move(delta);
        }
    }

    public void Teleport(Vector3 worldPosition, float newYaw)
    {
        if (controller == null) controller = GetComponent<CharacterController>();
        bool wasEnabled = controller.enabled;
        controller.enabled = false;
        transform.position = worldPosition;
        controller.enabled = wasEnabled;
        yaw = newYaw;
        transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        verticalVelocity = 0f;
    }

    public void LockCursor(bool lockCursor)
    {
        if(GameSettings.Testing)lockCursor=false;
        CursorLocked = lockCursor;
        Cursor.lockState = lockCursor ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !lockCursor;
        if (lockCursor) lookWarmup = 0.25f;
    }

    static bool IsPointerOverUI()
    {
        return EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
    }
}
