using UnityEngine;

/// <summary>
/// 扶梯触发区：玩家站上去后沿坡面自动移动（模拟扶梯输送）。
/// 由 EscalatorSystem 在运行期自动创建并配置。
/// </summary>
public class EscalatorRideZone : MonoBehaviour
{
    // 输送速度以米每秒计，direction 同时包含水平和垂直分量。
    public Vector3 direction = Vector3.up;
    public float speed = 0.55f;
    public bool guided;
    public float maxSpeed = 2.2f;

    // 漫游时通过触发器输送玩家，进入引导模式后由扶梯系统统一计算位移。
    void OnTriggerStay(Collider other)
    {
        if (guided || other == null) return;
        PlayerController pc = other.GetComponentInParent<PlayerController>();
        if (pc == null || pc.InputLocked || MetroControl.Blocked) return;
        // 通过可用的角色控制器移动，让物理碰撞仍然生效。
        CharacterController cc = pc.GetComponent<CharacterController>();
        if (cc == null || !cc.enabled) return;

        // 只在玩家主动站在扶梯上（接近地面）时输送
        Vector3 move = direction.normalized * speed * Time.deltaTime;
        cc.Move(move);
    }
}
