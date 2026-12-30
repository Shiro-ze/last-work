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
    internal CrowdManager Crowd;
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

    // 窗口失焦时清除尚未消费的触屏输入。
    void OnApplicationFocus(bool focus){if(!focus){virtualMove=virtualLook=Vector2.zero;}}
    // 移动端切到后台也可能中断触摸，清零后可避免恢复时继续移动。
    void OnApplicationPause(bool paused){if(paused){virtualMove=virtualLook=Vector2.zero;}}
    // 初始化角色碰撞胶囊，以脚底为位置基准，并继承出生点的水平朝向。
    void Awake()
    {
        controller = GetComponent<CharacterController>();
        if (controller == null) controller = gameObject.AddComponent<CharacterController>();
        controller.height = 1.75f;
        controller.radius = 0.32f;
        controller.center = new Vector3(0f, 0.875f, 0f);
        yaw = transform.eulerAngles.y;
    }

    EscalatorSystem escalators;
    FareGateRow[] gates;
    GameplayUI gateUI;
    float nextGateHint;
    public int ReverseAttempts {get;private set;}
    // 按控制方式决定初始光标状态，触屏需要保留界面操作。
    void Start()
    {
        gates=FindObjectsOfType<FareGateRow>();
        escalators=FindObjectOfType<EscalatorSystem>();
        gateUI=FindObjectOfType<GameplayUI>();
        LockCursor(!touchMode);
        pitch = 0f;
        if (cameraPitch != null) cameraPitch.localRotation = Quaternion.identity;
    }

    // 暂停或界面接管时跳过操作，键鼠模式仅在点击非界面区域时重新锁定。
    void Update()
    {
        if(Time.timeScale==0)return;
        // 切换俯视只暂停玩家输入，已放行上行扶梯的输送仍继续。
        if(MetroControl.IsWatching&&escalators&&escalators.Boarding(transform.position)){
            MoveChecked(Vector3.zero);
            return;
        }
        if(InputLocked||MetroControl.Blocked)return;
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
        else if(escalators&&escalators.Boarding(transform.position)){
            // Releasing the mouse does not stop the belt under the passenger.
            // 释放鼠标后仍要计算脚下扶梯的输送位移。
            MoveChecked(Vector3.zero);
        }
    }

    // 玩家根节点控制水平转向，相机独立控制俯仰并限制上下视角。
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

    // 将键盘或摇杆输入转为世界位移，限制对角移动速度并叠加重力。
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

        UpdateFootsteps(dir.sqrMagnitude > 0.01f&&(!escalators||!escalators.Boarding(transform.position)));
    }

    // 只在贴地步行时播放脚步声，按速度倍率调整间隔。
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

    // 扶梯输送优先接管本帧位移，正常步行则逐段核对闸机与碰撞。
    public void MoveChecked(Vector3 step)
    {
        if(Crowd&&Crowd.PastLimit)return;
        if(escalators&&escalators.Ride(transform.position,ref step)){
            if(Crowd)CrowdSpacing.LimitStep(Crowd,transform.position,ref step,true);
            verticalVelocity=0;controller.Move(step);return;
        }
        // Subdivide fast movement so sliding along a cabinet cannot change lanes in one step.
        // 将水平位移拆成不超过 0.18 米的小步，降低低帧率下跳过闸机的风险。
        int chunks=Mathf.Max(1,Mathf.CeilToInt(new Vector2(step.x,step.z).magnitude/.18f));
        for(int i=0;i<chunks;i++)
        {
            Vector3 delta=step/chunks;
            if(gates!=null)foreach(var gate in gates)
            {
                if(!gate||!gate.Limit(transform.position,ref delta,out bool entering))continue;
                // 逆向提示按真实时间限频，持续顶住闸机时避免每帧刷新提示。
                if(gateUI&&Time.unscaledTime>=nextGateHint)
                {
                    nextGateHint=Time.unscaledTime+2;ReverseAttempts++;
                    gateUI.FlashWarning(entering?"此处只出不进，请走进站闸机":"此处只进不出，请走出站闸机",1.65f);
                }
            }
            if(Crowd){
                CrowdSpacing.LimitStep(Crowd,transform.position,ref delta,false);
                Crowd.Rescue.GuardOpening(transform.position,ref delta);
                if(Crowd.AlarmTriggered)Crowd.Passage.GuardPlayer(transform.position,ref delta);
            }
            controller.Move(delta);
        }
    }

    // 传送时暂时关闭控制器，恢复原启用状态后重置朝向和下落速度。
    // 平台接应期间由逐段轨迹控制，禁用重力和角色碰撞的重复位移，抵达后恢复。
    internal void Assist(Vector3 position,bool complete)
    {
        if(!controller)controller=GetComponent<CharacterController>();
        controller.enabled=false;
        transform.position=position;
        verticalVelocity=0;
        if(complete)controller.enabled=true;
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

    // 同步系统光标和内部锁定状态，刚锁定时留出短暂的视角缓冲。
    public void LockCursor(bool lockCursor)
    {
        if(GameSettings.Testing)lockCursor=false;
        CursorLocked = lockCursor;
        Cursor.lockState = lockCursor ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !lockCursor;
        if (lockCursor) lookWarmup = 0.25f;
    }

    // 检查指针是否位于界面上，避免点击按钮时同时转入视角控制。
    static bool IsPointerOverUI()
    {
        return EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
    }
}
