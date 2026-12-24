using UnityEngine;
using UnityEngine.AI;

// One continuous paid/unpaid boundary. Each crossing link follows the direction on the signs.
[ExecuteAlways]
public sealed class FareGateRow : MonoBehaviour
{
    public const float Pitch = 1.90f, Width = .49f, Depth = 1.17f, Approach = .99f;
    public int halfCount;
    public float halfHall;
    public float Side => Mathf.Sign(transform.position.z);
    public int Count => 2 * halfCount + 1;
    public float Edge => (halfCount + .5f) * Pitch;
    public static bool Entry(int lane)
    {
        int a = Mathf.Abs(lane);
        return (a >= 3 && a <= 5) || a == 9 || a == 10;
    }
    public float Direction(int lane) => Entry(lane) ? -Side : Side;
    public Vector3 Center(int lane) => transform.position + Vector3.right * (lane * Pitch);
    public Vector3 From(int lane) => Center(lane) - Vector3.forward * (Direction(lane) * Approach);
    public Vector3 To(int lane) => Center(lane) + Vector3.forward * (Direction(lane) * Approach);

    NavMeshLinkInstance[] links;
    void OnEnable() { if(Application.isPlaying)EnsureLinks(); }
    public void EnsureLinks()
    {
        if(links != null && links.Length == Count && links[0].valid)return;
        Unregister();
        links = new NavMeshLinkInstance[Count];
        for(int i=-halfCount;i<=halfCount;i++)
        {
            var data = new NavMeshLinkData {
                agentTypeID=0,area=0,costModifier=1f,width=0,bidirectional=false,
                startPosition=From(i),endPosition=To(i)
            };
            links[i+halfCount]=NavMesh.AddLink(data);
        }
    }
    void OnDisable(){ Unregister(); }
    public void Unregister()
    {
        if(links==null)return;
        foreach(var link in links)if(link.valid)link.Remove();
        links=null;
    }

    // Treat the reader centre as a one-way plane. Test the whole movement segment,
    // so a large frame step cannot skip the plane. Lateral movement stays available.
    public bool Limit(Vector3 start, ref Vector3 step, out bool entering)
    {
        entering=false;
        Vector3 p=start-transform.position;
        if(p.y < -.38f || p.y > 1.65f || Mathf.Abs(step.z)<.000001f)return false;
        float sign=Mathf.Sign(step.z);
        float a=p.z*sign;
        if(a>.001f || a+Mathf.Abs(step.z)<-.28f)return false;
        float t=Mathf.Clamp01((-.28f-a)/Mathf.Abs(step.z));
        float x=p.x+t*step.x;
        int lane=Mathf.RoundToInt(x/Pitch);
        if(Mathf.Abs(lane)<=halfCount && Direction(lane)*sign>0)return false;
        entering=sign!=Side;
        step.z=sign*Mathf.Max(0,-.28f-a);
        return true;
    }
}
