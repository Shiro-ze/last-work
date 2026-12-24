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

    void Awake()
    {
        mainLine = CreateLine("EscapeRouteLine", mainColor, lineWidth);
    }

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

    LevelRouteData DataFor(int level)
    {
        if (levels == null || level < 1 || level > levels.Length) return null;
        return levels[level - 1];
    }

    GameFlowManager drill;
    float nextGuide,notice;int selected=-1;
    public int SelectedExit=>selected;
    public void Alarm(GameFlowManager flow){
        drill=flow;
        Rebuild();
    }
    // Use a complete route to an open exit, not a straight line through a wall.
    void GuideToExit(){
        if(!player||!drill.crowd||drill.crowd.Destinations==null){mainLine.positionCount=0;return;}
        selected=RoutePolicy.Choose(drill.crowd,player.transform.position,null,selected,-1,out _,out var best,false);
        if(selected<0 && Time.time>=notice){
            notice=Time.time+4;if(ui)ui.FlashWarning("暂时无法规划路线，请返回可通行区域",3);
        }
        if(best==null||best.Length<2){mainLine.positionCount=0;return;}
        var line=new List<Vector3>{best[0]};
        // Corners alone can bridge a level change, so follow the baked surface.
        for(int j=1;j<best.Length;j++){
            var prev=best[j-1];var goal=best[j];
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

    void Update()
    {
        if (player == null || MetroControl.Blocked || Time.timeScale==0) return;
        if(drill){
            if(Time.time>=nextGuide){nextGuide=Time.time+.42f;GuideToExit();}
            return;
        }
        if (cooldownTimer > 0f) cooldownTimer -= Time.deltaTime;

        float distance = DistanceToGuides(player.transform.position);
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
                float t = lenSq > 0.0001f ? Mathf.Clamp01(Vector3.Dot(flat - a, ab) / lenSq) : 0f;
                best = Mathf.Min(best, Vector3.Distance(flat, a + ab * t));
            }
        }
        return best;
    }

    float DistanceToRoute(Vector3 position)
    {
        Vector3 point = ClosestPointOnRoute(position);
        return Vector3.Distance(Flat(position), Flat(point));
    }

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

    static Vector3 Flat(Vector3 v)
    {
        return new Vector3(v.x, 0f, v.z);
    }
}
