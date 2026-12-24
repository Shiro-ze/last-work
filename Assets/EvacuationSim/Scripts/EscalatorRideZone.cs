using UnityEngine;

/// <summary>
/// 扶梯触发区：玩家站上去后沿坡面自动移动（模拟扶梯输送）。
/// 由 EscalatorSystem 在运行期自动创建并配置。
/// </summary>
public class EscalatorRideZone : MonoBehaviour
{
    public Vector3 direction = Vector3.up;
    public float speed = 0.55f;
    public float maxSpeed = 2.2f;

    void OnTriggerStay(Collider other)
    {
        if (other == null) return;
        PlayerController pc = other.GetComponentInParent<PlayerController>();
        if (pc == null || pc.InputLocked || MetroControl.Blocked) return;
        CharacterController cc = pc.GetComponent<CharacterController>();
        if (cc == null || !cc.enabled) return;

        // 只在玩家主动站在扶梯上（接近地面）时输送
        Vector3 move = direction.normalized * speed * Time.deltaTime;
        cc.Move(move);
    }
}
