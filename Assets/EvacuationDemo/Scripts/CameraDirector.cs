using UnityEngine;

/// <summary>
/// 多视角相机：总览 / 站台 / 跟随行人 / 自由漫游（WASD + 右键拖动）。
/// </summary>
public class CameraDirector : MonoBehaviour
{
    public Camera targetCamera;
    public EvacuationManager manager;

    public static readonly string[] ModeNames = { "总览", "站台", "跟随", "自由" };

    public int Mode { get; private set; }

    Vector3 freePosition;
    float freeYaw = 35f;
    float freePitch = 20f;
    Vector3 lastMouse;

    // 优先使用已指定相机，缺少引用时依次查找本机组件和主相机。
    void Awake()
    {
        if (targetCamera == null) targetCamera = GetComponent<Camera>();
        if (targetCamera == null) targetCamera = Camera.main;
        freePosition = new Vector3(16f, 9f, 14f);
    }

    // 演示从固定总览位置开始，方便观察完整人群。
    void Start()
    {
        ApplyMode(0);
    }

    // 顺序切换四种镜头，最后一种之后重新回到总览。
    public void NextMode()
    {
        ApplyMode((Mode + 1) % ModeNames.Length);
    }

    // 固定镜头设置位置与注视点，自由模式继承切换前的相机姿态。
    public void ApplyMode(int mode)
    {
        Mode = Mathf.Clamp(mode, 0, ModeNames.Length - 1);
        if (targetCamera == null) return;
        if (Mode == 0)
        {
            targetCamera.transform.position = new Vector3(16f, 7f, 12f);
            targetCamera.transform.LookAt(new Vector3(2f, 1.5f, -4f));
        }
        else if (Mode == 1)
        {
            targetCamera.transform.position = new Vector3(1.4f, 2.0f, 11.5f);
            targetCamera.transform.LookAt(new Vector3(0f, 1.3f, -10f));
        }
        else if (Mode == 3)
        {
            freeYaw = targetCamera.transform.eulerAngles.y;
            freePitch = 20f;
        }
    }

    // 跟随模式在活动行人后方平滑移动，自由模式单独读取用户输入。
    void Update()
    {
        if (targetCamera == null) return;

        if (Mode == 2)
        {
            Transform follow = manager != null ? manager.GetFollowTarget() : null;
            if (follow != null)
            {
                Vector3 behind = follow.position - follow.forward * 4.2f + Vector3.up * 2.4f;
                targetCamera.transform.position = Vector3.Lerp(targetCamera.transform.position, behind, 4f * Time.deltaTime);
                targetCamera.transform.LookAt(follow.position + Vector3.up * 1.1f);
            }
        }
        else if (Mode == 3)
        {
            UpdateFreeCamera();
        }
    }

    // 沿相机本地轴移动，按住右键转向，滚轮沿视线前后推进。
    void UpdateFreeCamera()
    {
        float speed = Input.GetKey(KeyCode.LeftShift) ? 14f : 6f;
        Vector3 move = Vector3.zero;
        if (Input.GetKey(KeyCode.W)) move += targetCamera.transform.forward;
        if (Input.GetKey(KeyCode.S)) move -= targetCamera.transform.forward;
        if (Input.GetKey(KeyCode.A)) move -= targetCamera.transform.right;
        if (Input.GetKey(KeyCode.D)) move += targetCamera.transform.right;
        move.y = 0f;
        freePosition += move.normalized * speed * Time.deltaTime;

        if (Input.GetMouseButtonDown(1)) lastMouse = Input.mousePosition;
        if (Input.GetMouseButton(1))
        {
            Vector3 delta = Input.mousePosition - lastMouse;
            lastMouse = Input.mousePosition;
            freeYaw += delta.x * 0.25f;
            freePitch = Mathf.Clamp(freePitch - delta.y * 0.25f, 2f, 85f);
        }

        float scroll = Input.mouseScrollDelta.y;
        if (Mathf.Abs(scroll) > 0.01f)
        {
            freePosition += targetCamera.transform.forward * scroll * 2.5f;
        }

        targetCamera.transform.position = freePosition;
        targetCamera.transform.rotation = Quaternion.Euler(freePitch, freeYaw, 0f);
    }
}
