using System.Collections.Generic;
using UnityEngine;

/// <summary>一条引导折线（可跨越楼层，用于沿楼梯/扶梯爬升）。</summary>
[System.Serializable]
public class GuidePath
{
    public Vector3[] points = new Vector3[0];
}

/// <summary>一层的路线数据：主逃生路线 + 三条垂直交通引导线（楼梯淡蓝 / 扶梯淡绿 / 电梯淡橙）。</summary>
[System.Serializable]
public class LevelRouteData
{
    public Vector3[] mainRoute = new Vector3[0];
    public GuidePath[] stairGuides = new GuidePath[0];
    public GuidePath[] escalatorGuides = new GuidePath[0];
    public GuidePath[] elevatorGuides = new GuidePath[0];
}

/// <summary>
/// 逃生路线：主线（红色，已淡化）+ 三条垂直交通引导线（可多条、可沿楼梯/扶梯坡度爬升）
/// 以及偏离检测（离开路线过远时灰屏并送回路线）。
/// 支持任意层数：levels[level-1] 为该层路线数据，level 从 1 开始
/// （1 = 最上面一层，数字越大越靠下）。
/// </summary>
public class RouteGuide : MonoBehaviour
{
    public LevelRouteData[] levels = new LevelRouteData[0];
    public Color mainColor = new Color(1f, 0.32f, 0.28f, 1f);
    public Color stairColor = new Color(0.55f, 0.78f, 1f, 1f);
    public Color escalatorColor = new Color(0.55f, 0.95f, 0.7f, 1f);
    public Color elevatorColor = new Color(1f, 0.82f, 0.5f, 1f);

    public float lineWidth = 0.24f;
    public float heightOffset = 0.08f;
    public float deviationLimit = 2.4f;
    public float deviationGrace = 1.5f;
    public PlayerController player;
    public GameplayUI ui;

    LineRenderer mainLine;
    readonly List<LineRenderer> stairLines = new List<LineRenderer>();
    readonly List<LineRenderer> escalatorLines = new List<LineRenderer>();
    readonly List<LineRenderer> elevatorLines = new List<LineRenderer>();
    int currentLevel = -1;
    float deviationTimer;
    float cooldownTimer;

    // 主路线只创建一次，换层和放行时更新其顶点。
    void Awake()
    {
        mainLine = CreateLine("EscapeRouteLine", mainColor, lineWidth);
    }

    // 用世界坐标保存折线，关闭投影与受影以保证地面引导颜色稳定。
    LineRenderer CreateLine(string name, Color color, float width)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(transform, false);
        LineRenderer lr = go.AddComponent<LineRenderer>();
        lr.useWorldSpace = true;
        lr.widthMultiplier = width*.54f;
        lr.numCapVertices = 4;
        lr.numCornerVertices = 2;
        lr.textureMode = LineTextureMode.Stretch;
        lr.alignment = LineAlignment.View;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;

        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Unlit/Color");
        Material mat = new Material(shader);
        mat.color = color;
        lr.material = mat;
        return lr;
    }

    // 仅在楼层变化时重建当前层的路线集合。
    public void SetLevel(int level)
    {
        if (level == currentLevel) return;
        currentLevel = level;
        Rebuild();
    }

    public int CurrentLevel
    {
        get { return currentLevel; }
    }

    // 把从 1 开始的楼层号换成数组索引，缺少该层数据时返回空值。
    LevelRouteData DataFor(int level)
    {
        if (levels == null || level < 1 || level > levels.Length) return null;
        return levels[level - 1];
    }

    GameFlowManager drill;
    float nextGuide,notice;int selected=-1;
    public int SelectedExit=>selected;
    // 仅将连续逆着当前引导前进的距离记作偏离线索。无路线时不计。
    public bool Opposite(Vector3 pos,Vector3 step){
        if(selected<0||!mainLine||!mainLine.enabled||!GameSettings.IsOpen(selected))return false;
        for(int i=1;i<mainLine.positionCount;i++){
            Vector3 heading=mainLine.GetPosition(i)-pos;
            heading.y=0;
            if(heading.sqrMagnitude>.64f)return Vector3.Dot(step.normalized,heading.normalized)<-.6f;
        }
        return false;
    }
    // 放行后保存流程引用，从预设引导切换到按玩家位置求路。
    public void Alarm(GameFlowManager flow){
        drill=flow;
        Rebuild();
    }
    // Use a complete route to an open exit, not a straight line through a wall.
    // 用当前开放出口重新规划，乘梯途中保留上一次有效路线。
    void GuideToExit(){
        if(!player||!drill.crowd||drill.crowd.Destinations==null){mainLine.positionCount=0;return;}
        var equipment=drill.crowd.Escalators;
        if(GameSettings.Mask==0){selected=-1;mainLine.positionCount=0;return;}
        if(equipment&&equipment.Boarding(player.transform.position))return;
        // 玩家穿过闸机时暂时保留同一条引导线，防止近距离改道诱发横切。
        if(selected>=0&&GameSettings.IsOpen(selected)&&mainLine.positionCount>1&&
            !drill.crowd.ClearOfGate(player.transform.position))return;
        selected=RoutePolicy.Choose(drill.crowd,player.transform.position,null,selected,-1,out _,out var best,false);
        // 无可达路线时定时提醒，清除失效折线，避免继续指向关闭通道。
        if(selected<0 && GameSettings.Mask!=0 && Time.time>=notice){
            notice=Time.time+4;if(ui)ui.FlashWarning("暂时无法规划路线，请返回可通行区域",3);
        }
        if(best==null||best.Length<2){mainLine.positionCount=0;return;}
        var line=new List<Vector3>{best[0]};
        // Corners alone can bridge a level change, so follow the baked surface.
        for(int j=1;j<best.Length;j++){
            var prev=best[j-1];var goal=best[j];
            // 遇到扶梯连接时插入上下平台拐点，避免一条直线穿过梯段。
            if(equipment&&equipment.Flight(prev,goal,out var bottom,out var top)){
                line.Add(bottom);line.Add(top);line.Add(goal);continue;
            }
            // 沿路径加密取样，让折线贴合坡面，平地的小间隙用插值补齐。
            int steps=Mathf.Max(1,Mathf.CeilToInt(Vector3.Distance(prev,goal)/.42f));
            for(int k=1;k<steps;k++){
                var p=Vector3.Lerp(prev,goal,(float)k/steps);
                p.y=line[line.Count-1].y;
                if(UnityEngine.AI.NavMesh.SamplePosition(p,out var ground,.55f,UnityEngine.AI.NavMesh.AllAreas))
                    line.Add(ground.position);
                else if(Mathf.Abs(prev.y-goal.y)<.17f)
                    line.Add(Vector3.Lerp(prev,goal,(float)k/steps));
            }
            line.Add(goal);
        }
        mainLine.startColor=mainLine.endColor=new Color(.28f,.86f,1f);
        mainLine.material.color=mainLine.startColor;
        ApplyLine(mainLine,line.ToArray(),.21f);
    }
    // 漫游使用分层预设，演练期间只展示实时求得的疏散路线。
    void Rebuild()
    {
        if(drill){
            foreach(var pool in new[]{stairLines,elevatorLines,escalatorLines})
                foreach(var l in pool)l.positionCount=0;
            GuideToExit();return;
        }
        LevelRouteData data = DataFor(currentLevel);
        ApplyLine(mainLine, data != null ? data.mainRoute : null, heightOffset);
        ApplyPaths(stairLines, data != null ? data.stairGuides : null, "GuideLine_Stairs", stairColor, heightOffset + 0.06f);
        ApplyPaths(escalatorLines, data != null ? data.escalatorGuides : null, "GuideLine_Escalator", escalatorColor, heightOffset + 0.06f);
        ApplyPaths(elevatorLines, data != null ? data.elevatorGuides : null, "GuideLine_Elevator", elevatorColor, heightOffset + 0.04f);
        deviationTimer = 0f;
        cooldownTimer = 0.6f;
    }

    // 按需扩充线段对象池，切换楼层后隐藏多余的引导线。
    void ApplyPaths(List<LineRenderer> pool, GuidePath[] paths, string name, Color color, float yOffset)
    {
        int count = paths != null ? paths.Length : 0;
        while (pool.Count < count)
        {
            pool.Add(CreateLine(name + "_" + pool.Count, color, lineWidth * 0.8f));
        }
        for (int i = 0; i < pool.Count; i++)
        {
            if (i < count && paths[i] != null && paths[i].points != null && paths[i].points.Length >= 2)
            {
                ApplyLine(pool[i], paths[i].points, yOffset);
            }
            else
            {
                pool[i].positionCount = 0;
            }
        }
    }

    // 用统一的竖直偏移抬高整条折线，减少与地面的重叠闪烁。
    void ApplyLine(LineRenderer lr, Vector3[] points, float yOffset)
    {
        if (lr == null) return;
        if (points == null) points = new Vector3[0];
        lr.positionCount = points.Length;
        for (int i = 0; i < points.Length; i++)
        {
            lr.SetPosition(i, points[i] + Vector3.up * yOffset);
        }
    }

    // 演练期间定时更新动态路线，漫游期间则累计偏离预设路线的时间。
    void Update()
    {
        if (player == null || MetroControl.Blocked || Time.timeScale==0) return;
        if(drill){
            if(Time.time>=nextGuide){nextGuide=Time.time+.42f;GuideToExit();}
            return;
        }
        if (cooldownTimer > 0f) cooldownTimer -= Time.deltaTime;

        float distance = DistanceToGuides(player.transform.position);
        // 偏离超过宽限时间才提示，回到路径附近后逐步消退偏离计时。
        if (distance > deviationLimit)
        {
            deviationTimer += Time.deltaTime;
            if (deviationTimer >= deviationGrace && cooldownTimer <= 0f)
            {
                if(ui!=null&&currentLevel>2)ui.FlashWarning("蓝色为楼梯，绿色为上行扶梯",2.0f);
                deviationTimer = 0f;
                cooldownTimer = 28f;
            }
        }
        else
        {
            deviationTimer = Mathf.Max(0f, deviationTimer - Time.deltaTime * 1.5f);
        }
    }

    /// <summary>到「主线 + 三条引导线」中最近一条的水平距离（取最小值，便于玩家走楼梯/扶梯/电梯）。</summary>
    float DistanceToGuides(Vector3 position)
    {
        float best = DistanceToRoute(position);
        LevelRouteData data = DataFor(currentLevel);
        if (data == null) return best;
        best = Mathf.Min(best, MinDistanceToPaths(data.stairGuides, position));
        best = Mathf.Min(best, MinDistanceToPaths(data.escalatorGuides, position));
        best = Mathf.Min(best, MinDistanceToPaths(data.elevatorGuides, position));
        return best;
    }

    // 对每段做水平投影，取玩家到全部有限线段的最短距离。
    float MinDistanceToPaths(GuidePath[] paths, Vector3 position)
    {
        if (paths == null || paths.Length == 0) return float.MaxValue;
        float best = float.MaxValue;
        Vector3 flat = Flat(position);
        for (int i = 0; i < paths.Length; i++)
        {
            if (paths[i] == null || paths[i].points == null || paths[i].points.Length == 0) continue;
            Vector3[] pts = paths[i].points;
            if (pts.Length == 1)
            {
                best = Mathf.Min(best, Vector3.Distance(flat, Flat(pts[0])));
                continue;
            }
            for (int j = 0; j < pts.Length - 1; j++)
            {
                Vector3 a = Flat(pts[j]);
                Vector3 b = Flat(pts[j + 1]);
                Vector3 ab = b - a;
                float lenSq = ab.sqrMagnitude;
                // 投影比例限制在两端点之间，重合端点按单点处理。
                float t = lenSq > 0.0001f ? Mathf.Clamp01(Vector3.Dot(flat - a, ab) / lenSq) : 0f;
                best = Mathf.Min(best, Vector3.Distance(flat, a + ab * t));
            }
        }
        return best;
    }

    // 计算相对当前楼层主路线的水平偏离量。
    float DistanceToRoute(Vector3 position)
    {
        Vector3 point = ClosestPointOnRoute(position);
        return Vector3.Distance(Flat(position), Flat(point));
    }

    // 在主折线上寻找最近位置，空路线回退到当前位置，单点路线直接返回该点。
    public Vector3 ClosestPointOnRoute(Vector3 position)
    {
        LevelRouteData data = DataFor(currentLevel);
        if (data == null || data.mainRoute == null || data.mainRoute.Length == 0) return position;
        Vector3[] points = data.mainRoute;
        if (points.Length == 1) return points[0];

        Vector3 flat = Flat(position);
        float best = float.MaxValue;
        Vector3 bestPoint = points[0];
        for (int i = 0; i < points.Length - 1; i++)
        {
            Vector3 a = points[i];
            Vector3 b = points[i + 1];
            Vector3 ab = Flat(b - a);
            float lengthSq = ab.sqrMagnitude;
            float t = lengthSq > 0.0001f ? Mathf.Clamp01(Vector3.Dot(flat - Flat(a), ab) / lengthSq) : 0f;
            Vector3 candidate = a + (b - a) * t;
            float d = Vector3.Distance(flat, Flat(candidate));
            if (d < best)
            {
                best = d;
                bestPoint = candidate;
            }
        }
        return bestPoint;
    }

    // 忽略高度分量，使楼梯坡度不影响平面距离判断。
    static Vector3 Flat(Vector3 v)
    {
        return new Vector3(v.x, 0f, v.z);
    }
}
