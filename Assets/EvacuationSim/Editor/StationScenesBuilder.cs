using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

/// <summary>
/// 按三站示意图搭建教学模型。内部坐标和楼层间距为模拟值。
/// </summary>
public static class StationScenesBuilder
{
    const string KitDir = "Assets/ThirdParty/1DesignTool_SubwayStation/";
    const string TrainPath = "Assets/ThirdParty/Kenney_TrainKit/Models/FBX format/train-electric-subway-a.fbx";
    const string TexturesDir = "Assets/ThirdParty/Textures/AmbientCG/";
    const string CharDir = "Assets/ThirdParty/Quaternius_Characters/";
    const string ControllerDir = "Assets/EvacuationDemo/Animators/";

    public const string XixiScenePath = "Assets/Scenes/Game_Xixi.unity";
    public const string WestLakeScenePath = "Assets/Scenes/Game_WestLake.unity";

    const float FloorThickness = 0.5f;
    const float LevelHeight = 4.6f;
    const float BankHalfSpan = 5.3f;
    const float StairX = -3.3f;
    const float EscalatorX = 3.3f;
    const float HoleInner = 2.75f;
    const float HoleOuter = 4.15f;
    const float WalkStairRise = 0.1875f;

    // 竖向交通使用同一组尺寸计算楼板洞口、梯段和引导点，单位为米。
    // ---------- 逐层竖向结构（本轮改版）----------
    const float GroundY = 5.0f;
    const float BankHalfRun = 5.6f;
    const float BankHoleHalfZ = 6.1f;
    const float HoleHalfX = 4.7f;
    const float StairWidth = 2.6f;
    const float EscalatorWidth = 1.15f;
    const float EscalatorDX = 3.45f;
    const int StairSteps = 28;
    const int EscalatorSteps = 20;
    const float ExitPortalOffset = 7.1f;

    // 依次生成三个正式车站，再确保主菜单和三个车站都能按名称加载。
    public static void BuildAll()
    {
        BuildXiaoheshanStation();
        BuildXixiStation();
        BuildWestLakeStation();
        EnsureInBuildSettings("Assets/Scenes/MainMenu.unity");
        EnsureInBuildSettings("Assets/Scenes/Game_B1B2.unity");
        EnsureInBuildSettings(XixiScenePath);
        EnsureInBuildSettings(WestLakeScenePath);
        Debug.Log("[StationScenesBuilder] 三个车站场景已重新生成（地面出口 + 加宽楼梯 + 上下扶梯）");
    }

    // 出口的配置点是楼梯组基准，实际过门点沿站体纵向向外偏移。
    static float PortalZ(ExitSpec ex) { return ex.z + (ex.z < 0f ? -ExitPortalOffset : ExitPortalOffset); }


    /// <summary>把场景加入 Build Settings（SceneManager.LoadScene 需要）。</summary>
    static void EnsureInBuildSettings(string scenePath)
    {
        List<EditorBuildSettingsScene> list = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i].path == scenePath) return;
        }
        list.Add(new EditorBuildSettingsScene(scenePath, true));
        EditorBuildSettings.scenes = list.ToArray();
        Debug.Log("[StationScenesBuilder] 已加入 Build Settings：" + scenePath);
    }

    // ------------------------------------------------------------------ 数据定义
    // 单层定义包含标高、平面范围、用途以及通往下层的梯组位置。
    class LevelSpec
    {
        public string name;
        public float y;
        public float halfX;
        public float halfZ;
        public bool platform;        // 乘车层（站台 + 轨道 + 屏蔽门）
        public bool concourse;       // 检票层（闸机 + 售票/客服等设施）
        public bool ground;          // 地面层（出口广场）
        public bool mechanical;      // 设备层（只作通道，不设闸机/设施）
        public string goal;
        public float[] banksBelow;   // 本层往下开的洞口（楼梯/扶梯位置）
        public float gatesZ;         // 站厅南北付费边界到中心的距离
        public string backTrack = "";   // -x 侧轨道方向牌文字（按平面图）
        public string frontTrack = "";  // +x 侧轨道方向牌文字（按平面图）
    }

    // 每个出口独立保存楼层、平面中心与朝外方向，列表顺序对应出口字母。
    class ExitSpec
    {
        public string name;
        public int level;            // 1 起
        public float x;
        public float z;
        public float dir;            // -1：朝向 -z；1：朝向 +z
    }

    // 站点定义汇总楼层和出口，并指定玩家和模拟乘客各自的起始区域。
    class StationSpec
    {
        public bool twin;
        public string scenePath;
        public string stationName;
        public List<LevelSpec> levels = new List<LevelSpec>();
        public List<ExitSpec> exits = new List<ExitSpec>();
        public int exitLevel = 1;
        public float exitX;
        public float exitZ;
        public int playerLevel;
        public Vector3 playerSpawn;
        public float playerYaw;
        public float elevatorX = 0f;
        public float elevatorZ = 20f;
        public float[] insideUpBanks = new float[0];  // 闸门内侧直接通向地面的楼梯位置
        public bool useSecondElevator;                // 是否再建一部闸门外的电梯（位于出口扶梯上端后方，避开出站正线）
        public float elevator2X;
        public float elevator2Z;
        public int crowdLowerLevel;
        public int crowdUpperLevel;
        public int crowdLowerCount = 28;
        public int crowdUpperCount = 12;
    }

    // ------------------------------------------------------------------ 小和山站（3 层：地面 + 站厅 + 站台）
    // 小和山的教学场景与正式关卡共用布局，通过 training 区分保存路径。
    internal static void BuildXiaoheshanStation(bool training=false)
    {
        StationSpec spec = new StationSpec
        {
            scenePath = training?"Assets/1.unity":"Assets/Scenes/Game_B1B2.unity",
            stationName = "小和山站（杭州地铁3号线支线）",
            exitLevel = 1,
            exitX = 0f,
            exitZ = -20f + ExitPortalOffset,
            playerLevel = 3,
            playerSpawn = new Vector3(-1.4f, -4.3f, -35f),
            playerYaw = 0f,
            insideUpBanks = new float[0],
            useSecondElevator = true,
            crowdLowerLevel = 3,
            crowdUpperLevel = 2
        };
        spec.levels.Add(new LevelSpec { name = "地面层（出口层）", y = GroundY, halfX = 20f, halfZ = 52f, ground = true, goal = "前往开放的地面出口" });
        spec.levels.Add(new LevelSpec { name = "地下一层（站厅层·检票层）", y = 0f, halfX = 16f, halfZ = 46f, concourse = true, goal = "过闸机后沿引导线上到地面出口", banksBelow = new float[] { -14f, 14f }, gatesZ = 22.65f });
        spec.levels.Add(new LevelSpec { name = "地下二层（站台层·乘车层）", y = -4.5f, halfX = 12f, halfZ = 46f, platform = true, goal = "沿蓝色路线走固定楼梯，前往站厅", backTrack = "3号线 往石马方向 ←", frontTrack = "3号线 往星桥/吴山前村方向 →" });
        spec.exits.Add(new ExitSpec { name = "A 出口", level = 1, x = 6f, z = 34f, dir = 1f });
        spec.exits.Add(new ExitSpec { name = "B 出口", level = 1, x = -6f, z = 34f, dir = 1f });
        spec.exits.Add(new ExitSpec { name = "C 出口", level = 1, x = 0f, z = -34f, dir = -1f });
        BuildStation(spec);
    }

    // ------------------------------------------------------------------ 西溪湿地南站（2 层）
    // ------------------------------------------------------------------ 西溪湿地南站（3 层：地面 + 站厅 + 站台）
    // 西溪湿地南按双岛站台配置，计入地面出口层后共三个模拟楼层。
    static void BuildXixiStation()
    {
        StationSpec spec = new StationSpec
        {
            scenePath = XixiScenePath, twin = true,
            stationName = "西溪湿地南站（杭州地铁3号线）",
            exitLevel = 1,
            exitX = 0f,
            exitZ = -30f + ExitPortalOffset,
            playerLevel = 3,
            playerSpawn = new Vector3(-11.8f, -4.3f, -38f),
            playerYaw = 0f,
            insideUpBanks = new float[0],
            useSecondElevator = true,
            crowdLowerLevel = 3,
            crowdUpperLevel = 2
        };
        spec.levels.Add(new LevelSpec { name = "地面层（出口层）", y = GroundY, halfX = 25f, halfZ = 52f, ground = true, goal = "前往开放的地面出口" });
        spec.levels.Add(new LevelSpec { name = "地下二层（站厅层·检票层）", y = 0f, halfX = 25f, halfZ = 46f, concourse = true, goal = "过闸机后沿引导线上到地面出口", banksBelow = new float[] { -14f, 14f }, gatesZ = 22.65f });
        spec.levels.Add(new LevelSpec { name = "地下三层（站台层·乘车层）", y = -4.5f, halfX = 25f, halfZ = 46f, platform = true, goal = "沿蓝色路线走固定楼梯，前往站厅", backTrack = "3号线 往吴山前村方向 ←", frontTrack = "3号线 往星桥方向 →" });
        spec.exits.Add(new ExitSpec { name = "A 出口", level = 1, x = -14f, z = 34f, dir = 1f });
        spec.exits.Add(new ExitSpec { name = "B 出口", level = 1, x = -8f, z = -34f, dir = -1f });
        spec.exits.Add(new ExitSpec { name = "C 出口", level = 1, x = 8f, z = -34f, dir = -1f });
        spec.exits.Add(new ExitSpec { name = "D 出口", level = 1, x = 14f, z = 34f, dir = 1f });
        spec.exits.Add(new ExitSpec { name = "E 出口", level = 1, x = 0f, z = 34f, dir = 1f });
        BuildStation(spec);
    }



    // ------------------------------------------------------------------ 西湖文化广场站（5 层）
    // ------------------------------------------------------------------ 西湖文化广场站（6 层：地面 + 2 站厅 + 3 站台）
    // 西湖文化广场实际按下方五条楼层记录建模，显示楼层名允许跳号。
    static void BuildWestLakeStation()
    {
        StationSpec spec = new StationSpec
        {
            scenePath = WestLakeScenePath,
            stationName = "西湖文化广场站（杭州地铁1 / 3 / 19号线）",
            exitLevel = 1,
            exitX = 0f,
            exitZ = -40f + ExitPortalOffset,
            playerLevel = 5,
            playerSpawn = new Vector3(-2.6f, -14.8f, -34f),
            playerYaw = 0f,
            insideUpBanks = new float[0],
            useSecondElevator = true,
            crowdLowerLevel = 4,
            crowdUpperLevel = 3
        };
        // 地面层（出口）
        spec.levels.Add(new LevelSpec { name = "地面层（出口层）", y = GroundY, halfX = 34f, halfZ = 54f, ground = true, goal = "前往开放的地面出口" });
        // -1 站厅层：整层为检票区
        spec.levels.Add(new LevelSpec { name = "地下一层（站厅层·检票层）", y = 0f, halfX = 31f, halfZ = 48f, concourse = true, goal = "过闸机后沿引导线上到地面出口", banksBelow = new float[] { -8f }, gatesZ = 22.65f });
        // -2：检票 + 乘车（岛式站台，两侧轨道）
        spec.levels.Add(new LevelSpec { name = "地下二层（站台乘车与换乘）", y = -5f, halfX = 18f, halfZ = 46f, platform = true, goal = "沿蓝色路线走固定楼梯，前往站厅", banksBelow = new float[] { 8f }, backTrack = "3号线 往吴山前村/石马方向 ←", frontTrack = "1号线 往湘湖方向 ←" });
        // -3：只有乘车
        spec.levels.Add(new LevelSpec { name = "地下三层（站台层·乘车层）", y = -10f, halfX = 15f, halfZ = 46f, platform = true, goal = "沿引导线逐层上行，前往地面出口", banksBelow = new float[] { -12f }, backTrack = "3号线 往星桥方向 →", frontTrack = "1号线 往萧山国际机场方向 →" });
        // -5：只有乘车
        spec.levels.Add(new LevelSpec { name = "地下五层（站台层·乘车层）", y = -15f, halfX = 15f, halfZ = 46f, platform = true, goal = "沿引导线上行，前往地面出口", backTrack = "19号线 往火车西站方向 ←", frontTrack = "19号线 往永盛路方向 →" });
        spec.exits.Add(new ExitSpec { name = "A 出口", level = 1, x = -19f, z = -35f, dir = -1f });
        spec.exits.Add(new ExitSpec { name = "B 出口", level = 1, x = 6f, z = -35f, dir = -1f });
        spec.exits.Add(new ExitSpec { name = "C 出口", level = 1, x = 19f, z = 35f, dir = 1f });
        spec.exits.Add(new ExitSpec { name = "D 出口", level = 1, x = 6f, z = 35f, dir = 1f });
        spec.exits.Add(new ExitSpec { name = "E 出口", level = 1, x = -6f, z = 35f, dir = 1f });
        spec.exits.Add(new ExitSpec { name = "F 出口", level = 1, x = -19f, z = 35f, dir = 1f });
        spec.exits.Add(new ExitSpec { name = "G 出口", level = 1, x = -6f, z = -35f, dir = -1f });
        spec.exits.Add(new ExitSpec { name = "H 出口", level = 1, x = 19f, z = -35f, dir = -1f });
        BuildStation(spec);
    }

    // ------------------------------------------------------------------ 通用构建流程
    // 三站共用构建流程，按规格从结构、设施逐步生成系统组件和导航数据。
    static void BuildStation(StationSpec spec)
    {
        // 同步延长地面与站厅两端的非付费区，并按各出口朝向外移楼梯组。
        // Widen both unpaid lobbies without shortening the interior stair landings.
        const float lobbyExtension = 3.6f;
        spec.levels[0].halfZ += lobbyExtension;
        spec.levels[1].halfZ += lobbyExtension;
        foreach(var ex in spec.exits) ex.z += ex.dir * lobbyExtension;
        // 扶梯上端的背侧。双岛站各自对齐一组，错层换乘站以最北的一组为基准，保持井道竖直。
        float anchorZ = spec.levels[1].banksBelow[0];
        for (int i = 2; i < spec.levels.Count; i++)
            foreach (float z in spec.levels[i].banksBelow ?? new float[0])
                anchorZ = Mathf.Max(anchorZ, z);
        spec.elevatorX = spec.twin ? -11.8f : 0f;
        spec.elevatorZ = anchorZ + BankHalfRun + 3.95f;
        // 闸外井道靠最西侧北出口的外侧扶梯，给出口门垫和疏散终点留出净宽。
        if (spec.useSecondElevator)
        {
            ExitSpec west = spec.exits.Find(e => e.dir > 0);
            foreach (var ex in spec.exits) if (ex.dir > 0 && ex.x < west.x) west = ex;
            spec.elevator2X = west.x - EscalatorDX - 1.45f;
            spec.elevator2Z = west.z + BankHalfRun + 3.25f;
        }

        EnsureFolder("Assets/Scenes");
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        Material floorMat = MakeMaterial("FloorTiles", TexturesDir + "Tiles036_1K-JPG/Tiles036_1K-JPG_Color.jpg", new Color(.72f,.77f,.80f), 12f);
        Material wallMat = MakeMaterial("WallConcrete", TexturesDir + "Concrete046_1K-JPG/Concrete046_1K-JPG_Color.jpg", new Color(.70f,.74f,.76f), 5f);
        Material steelMat = MakeMaterial("Steel", "Assets/EvacuationSim/Materials/__none__.png", new Color(0.55f, 0.58f, 0.62f), 1f);
        Material signMat = MakeMaterial("SignPanel", "Assets/EvacuationSim/Materials/__none__.png", new Color(0.09f, 0.13f, 0.18f), 1f);
        Material stoneMat = MakeMaterial("StoneColumn", TexturesDir + "Concrete046_1K-JPG/Concrete046_1K-JPG_Color.jpg", new Color(0.78f, 0.76f, 0.72f), 3f);
        Material guideMat = MakeMaterial("TactilePaving", TexturesDir + "TactilePaving002_1K-JPG/TactilePaving002_1K-JPG_Color.jpg", Color.white, 30f);
        Material trackMat = MakeMaterial("TrackConcrete", TexturesDir + "Concrete046_1K-JPG/Concrete046_1K-JPG_Color.jpg", new Color(0.42f, 0.42f, 0.44f), 4f);
        Material exitMat = MakeEmissiveMaterial("ExitGreen", new Color(0.15f, 0.95f, 0.45f));
        Material glassMat = MakeGlassMaterial();

        GameObject station = new GameObject("Station");
        Transform s = station.transform;

        for (int i = 0; i < spec.levels.Count; i++)
        {
            LevelSpec lv = spec.levels[i];
            GameObject levelGo = new GameObject("Level_" + (i + 1) + "_" + lv.name);
            levelGo.transform.SetParent(s, false);
            Transform lt = levelGo.transform;

            List<Vector4> holes = BuildHoles(spec, lv);
            // 站台与轨道使用不同高度，双岛布局按各自中心生成独立的候车面。
            // 站台层只铺“候车台”宽度，轨道沟完全暴露并与站台隔开
            float floorHalfX = lv.platform ? (lv.halfX - 6.1f) : lv.halfX;
            if (spec.twin && lv.platform)
            {
                foreach (float center in new[] {-11.8f, 11.8f})
                {
                    var island = new GameObject("Island").transform;
                    island.SetParent(lt,false);
                    var islandSpec = new LevelSpec { halfX=12.5f, halfZ=46, y=lv.y, platform=true };
                    BuildFloor(island,"Floor",lv.y,6.4f,46f,holes,floorMat);
                    BuildPlatformLevel(island,islandSpec,floorMat,trackMat,steelMat,glassMat,guideMat,signMat);
                    island.localPosition = Vector3.right*center;
                    CreatePlatformBoard(lt,signMat,"IslandBoard",center<0 ? "3   吴山前村  /  星桥" : "3   石马  /  星桥",new Vector3(center,lv.y+3.15f,-26),0,5);
                }
            }
            else BuildFloor(lt, "Floor", lv.y, floorHalfX, lv.halfZ, holes, floorMat);

            if (lv.ground)
            {
                BuildGroundLevel(lt, lv, holes, wallMat, steelMat, exitMat);
            }
            else
            {
                float wallH = (i > 0) ? (spec.levels[i - 1].y - lv.y) : LevelHeight;
                // 上层轨道床会占用下方净空，布置相邻楼层构件时需保留该空间。
                // Upper platform track beds extend down into the ceiling void.
                if(i>0 && spec.levels[i-1].platform)wallH-=1.46f;
                float wy = lv.y + wallH * 0.5f;
                CreateCube("Wall_N", lt, new Vector3(0f, wy, lv.halfZ), new Vector3(lv.halfX * 2f, wallH, 0.4f), wallMat);
                CreateCube("Wall_S", lt, new Vector3(0f, wy, -lv.halfZ), new Vector3(lv.halfX * 2f, wallH, 0.4f), wallMat);
                CreateCube("Wall_W", lt, new Vector3(-lv.halfX, wy, 0f), new Vector3(0.4f, wallH, lv.halfZ * 2f), wallMat);
                CreateCube("Wall_E", lt, new Vector3(lv.halfX, wy, 0f), new Vector3(0.4f, wallH, lv.halfZ * 2f), wallMat);

                int colCount = Mathf.Max(3, Mathf.RoundToInt(lv.halfZ * 2f / 9f));
                for (int c = 0; c < colCount; c++)
                {
                    float cz = -lv.halfZ + 6f + c * ((lv.halfZ * 2f - 12f) / Mathf.Max(1, colCount - 1));
                    float cx = lv.halfX - 2.4f;
                    if (!lv.platform && !InHole(holes, -cx, cz, 0.6f)) CreateCube("StoneColumn_L_" + c, lt, new Vector3(-cx, lv.y + wallH * 0.5f, cz), new Vector3(0.5f, wallH, 0.5f), stoneMat);
                    if (!lv.platform && !InHole(holes, cx, cz, 0.6f)) CreateCube("StoneColumn_R_" + c, lt, new Vector3(cx, lv.y + wallH * 0.5f, cz), new Vector3(0.5f, wallH, 0.5f), stoneMat);
                }

                int lightCount = Mathf.Max(2, Mathf.RoundToInt(lv.halfZ / 14f));
                for (int c = 0; c < lightCount; c++)
                {
                    float cz = -lv.halfZ + 10f + c * ((lv.halfZ * 2f - 20f) / Mathf.Max(1, lightCount - 1));
                    CreatePointLight("Light_L_" + c, lt, new Vector3(-lv.halfX * 0.5f, lv.y + 3.8f, cz), new Color(1f, 0.95f, 0.86f), 0.95f, 20f);
                    CreatePointLight("Light_R_" + c, lt, new Vector3(lv.halfX * 0.5f, lv.y + 3.8f, cz), new Color(0.95f, 0.97f, 1f), 0.90f, 20f);
                }

                if (lv.platform && !spec.twin)
                {
                    BuildPlatformLevel(lt, lv, floorMat, trackMat, steelMat, glassMat, guideMat, signMat);
                    BuildPlatformBoards(lt, lv, spec, signMat);
                }
                if (lv.concourse)
                {
                    BuildConcourseLevel(lt, lv, spec, floorMat, steelMat, signMat, exitMat);
                    if (!lv.platform) BuildFacilities(lt, i, lv, spec, wallMat, signMat, steelMat, exitMat);
                }
            }
        }

        // ---------- 竖向交通：地面出口段（出口 + 闸门内侧上行）+ 各层之间
        if (spec.levels.Count > 1)
        {
            for (int e = 0; e < spec.exits.Count; e++)
            {
                ExitSpec ex = spec.exits[e];
                // 旋转南侧梯组时按局部坐标补偿方向，使出口横向位置仍与配置一致。
                // 南侧出口的楼梯组整体旋转 180°，因此只镜像局部 z，保留出口世界 x 坐标
                bool flip = ex.z < 0f;
                BuildBank(s.transform, Mathf.Abs(ex.z), GroundY, spec.levels[1].y, steelMat, glassMat, floorMat, ex.x, flip);
            }
            if (spec.insideUpBanks != null)
            {
                for (int b = 0; b < spec.insideUpBanks.Length; b++)
                {
                    BuildBank(s.transform, spec.insideUpBanks[b], GroundY, spec.levels[1].y, steelMat, glassMat, floorMat);
                }
            }
        }
        for (int i = 1; i < spec.levels.Count - 1; i++)
        {
            LevelSpec upper = spec.levels[i];
            if (upper.banksBelow == null) continue;
            for (int b = 0; b < upper.banksBelow.Length; b++)
            {
                foreach (float x in spec.twin ? new[] {-11.8f,11.8f} : new[] {0f})
                    BuildBank(s.transform, upper.banksBelow[b], upper.y, spec.levels[i + 1].y, steelMat, glassMat, floorMat,x);
            }
        }

        // ---------- 电梯（井道位于闸机内侧付费区）
        List<Transform> elevatorStops = BuildElevator(s, spec, steelMat, wallMat, signMat);

        // ---------- 地面出口
        List<Transform> exitPts = new List<Transform>();
        for (int i = 0; i < spec.exits.Count; i++)
        {
            exitPts.Add(CreateExitArea(s, spec.exits[i], GroundY, exitMat, steelMat));
        }

        List<FacilitySigns.SignDef> exitSigns = new List<FacilitySigns.SignDef>();
        for (int i = 0; i < spec.exits.Count; i++)
        {
            ExitSpec ex = spec.exits[i];
            exitSigns.Add(MakeSign(ex.name + "  EXIT", new Vector3(ex.x, GroundY + 3.65f, PortalZ(ex) - ex.dir*0.28f), ex.dir<0?180f:0f, 0.43f));
        }
        GameObject exitSignGo = new GameObject("ExitSigns");
        exitSignGo.transform.SetParent(s, false);
        // 将出口标牌作为独立数据保存，运行时再创建世界空间文字。
        FacilitySigns exitFs = exitSignGo.AddComponent<FacilitySigns>();
        exitFs.signs = exitSigns.ToArray();

        // ---------- 玩家 + 相机
        GameObject playerGo = new GameObject("Player");
        CharacterController cc = playerGo.AddComponent<CharacterController>();
        cc.height = 1.75f; cc.radius = 0.32f; cc.center = new Vector3(0f, 0.875f, 0f);
        PlayerController player = playerGo.AddComponent<PlayerController>();

        GameObject camGo = new GameObject("PlayerCamera");
        camGo.transform.SetParent(playerGo.transform, false);
        camGo.transform.localPosition = new Vector3(0f, 1.62f, 0f);
        Camera cam = camGo.AddComponent<Camera>();
        camGo.tag = "MainCamera";
        cam.fieldOfView = 66f; cam.nearClipPlane = 0.05f; cam.farClipPlane = 320f;
        camGo.AddComponent<AudioListener>();
        player.cameraPitch = camGo.transform;

        playerGo.transform.position = spec.playerSpawn;
        playerGo.transform.rotation = Quaternion.Euler(0f, spec.playerYaw, 0f);

        AudioSource footstep = playerGo.AddComponent<AudioSource>();
        footstep.playOnAwake = false; footstep.spatialBlend = 0f; footstep.volume = 0.55f;
        player.footstepSource = footstep;
        player.footstepClip = AssetDatabase.LoadAssetAtPath<AudioClip>(
            "Assets/ThirdParty/Audio/Kenney/impact-sounds/footstep_concrete_002.ogg");

        // ---------- 系统对象
        GameObject uiGo = new GameObject("GameplayUI");
        GameplayUI ui = uiGo.AddComponent<GameplayUI>();

        Transform exitPoint = exitPts.Count > 0 ? exitPts[0]
            : CreateEmpty("ExitPoint", s, new Vector3(0f, GroundY + 0.1f, PortalZ(spec.exits[0])));

        GameObject routeGo = new GameObject("RouteGuide");
        // 漫游时读取预设分层路线，确认疏散后由运行时导航替换。
        RouteGuide route = routeGo.AddComponent<RouteGuide>();
        route.player = player;
        route.ui = ui;
        route.mainColor = new Color(1f, 0.42f, 0.38f);
        BuildRouteData(spec, route);

        GameObject elevatorGo = new GameObject("ElevatorInteract");
        // 将井道停靠点交给交互组件，门前位置用于接近检测和换层落点。
        ElevatorInteract interact = elevatorGo.AddComponent<ElevatorInteract>();
        interact.player = player;
        interact.ui = ui;
        interact.stops = elevatorStops.ToArray();
        interact.stopYaws = new float[elevatorStops.Count];
        interact.frontAccessOnly = true;

        // ---------- 闸门外的电梯（免费区，可直达地面）
        if (spec.twin)
        {
            var east = new GameObject("EastLift").AddComponent<ElevatorInteract>();
            east.player=player; east.ui=ui;
            east.frontAccessOnly=true; east.stopYaws=new float[2];
            east.stops=BuildElevatorAt(s,"Elevator_East",-spec.elevatorX,spec.elevatorZ,new[]{1,2},spec,steelMat,wallMat,signMat).ToArray();
        }
        if (spec.useSecondElevator)
        {
            List<Transform> outStops = BuildElevatorOutside(s, spec, steelMat, wallMat, signMat);
            GameObject outGo = new GameObject("ElevatorInteract_Out");
            ElevatorInteract outInteract = outGo.AddComponent<ElevatorInteract>();
            outInteract.player = player;
            outInteract.ui = ui;
            outInteract.stops = outStops.ToArray();
            outInteract.stopYaws = new float[outStops.Count];
            outInteract.frontAccessOnly = true;
        }

        GameObject flowGo = new GameObject("GameFlowManager");
        // 由同一站点规格生成楼层高度、显示名与任务目标，保持三组下标对应。
        GameFlowManager flow = flowGo.AddComponent<GameFlowManager>();
        flow.player = player;
        flow.routeGuide = route;
        flow.ui = ui;
        flow.elevator = interact;
        flow.exitPoint = exitPoint;
        flow.exitPoints = exitPts.ToArray();
        flow.exitFloor = 1;
        flow.exitRadius = 3.0f;
        flow.exitLabelText = "出口  EXIT";
        int n = spec.levels.Count;
        flow.floorHeights = new float[n];
        flow.floorNames = new string[n];
        flow.floorGoals = new string[n];
        for (int i = 0; i < n; i++)
        {
            flow.floorHeights[i] = spec.levels[i].y;
            flow.floorNames[i] = spec.levels[i].name;
            flow.floorGoals[i] = spec.levels[i].goal;
        }
        ui.floorLabels = new string[n];
        for (int i = 0; i < n; i++) ui.floorLabels[i] = spec.levels[i].name;

        // ---------- 小地图
        GameObject minimapGo = new GameObject("MiniMapUI");
        // 小地图复用实际楼层半宽和半长，确保投影比例与场景一致。
        MiniMapUI minimap = minimapGo.AddComponent<MiniMapUI>();
        minimap.player = player;
        minimap.flow = flow;
        minimap.levels = new MiniMapLevel[n];
        for (int i = 0; i < n; i++)
        {
            minimap.levels[i] = new MiniMapLevel
            {
                name = spec.levels[i].name,
                y = spec.levels[i].y,
                halfX = spec.levels[i].halfX,
                halfZ = spec.levels[i].halfZ
            };
        }
        minimap.exits = new MiniMapExit[spec.exits.Count];
        for (int i = 0; i < spec.exits.Count; i++)
        {
            minimap.exits[i] = new MiniMapExit
            {
                name = spec.exits[i].name,
                level = 1,
                x = spec.exits[i].x,
                z = PortalZ(spec.exits[i])
            };
        }

        // ---------- 站内乘客
        GameObject crowdRoot = new GameObject("Crowd");
        crowdRoot.transform.SetParent(s, true);
        LevelSpec lowerLv = spec.levels[spec.crowdLowerLevel - 1];
        LevelSpec upperLv = spec.levels[spec.crowdUpperLevel - 1];

        List<Transform> lowerSpawns = new List<Transform>();
        for (int i = 0; i < spec.crowdLowerCount; i++)
        {
            // 换乘站交替加入不同深度的站台点对，避免较少的乘客全部集中到同一层。
            // Interleave B3 and B5 spawn pairs at the interchange. Each
            // platform has the same footprint and its own stair link.
            if (spec.scenePath == WestLakeScenePath)
                lowerLv = spec.levels[i % 4 < 2 ? 4 : 3];
            float lane = lowerLv.platform ? Mathf.Max(5.4f, lowerLv.halfX - 8.2f) : Mathf.Min(6.5f, lowerLv.halfX - 2f);
            float x = spec.twin ? (i%2==0 ? -11.8f : 11.8f) + (i%4<2 ? -4.95f : 4.95f) : (i%2==0 ? -lane : lane);
            float z = -lowerLv.halfZ + 8f + (i / 2) * 3.6f;
            if(!spec.twin && lowerLv.platform) x=(i%2==0?-1f:1f)*Mathf.Min(5f,lowerLv.halfX-6.93f);
            lowerSpawns.Add(CreateEmpty("LowerSpawn_" + i, crowdRoot.transform, new Vector3(x, lowerLv.y + 0.05f, z)));
        }
        List<Transform> upperSpawns = new List<Transform>();
        for (int i = 0; i < spec.crowdUpperCount; i++)
        {
            float laneU = spec.twin?4.25f:Mathf.Max(2.5f, Mathf.Min(8.5f, upperLv.halfX - 3f));
            float x = (i % 2 == 0) ? -laneU : laneU;
            float z = upperLv.platform ? (-upperLv.halfZ + 12f + (i / 2) * 4.2f) : (-11f + (i / 2) * 4.4f);
            upperSpawns.Add(CreateEmpty("UpperSpawn_" + i, crowdRoot.transform, new Vector3(x, upperLv.y + 0.05f, z)));
        }

        GameObject crowdGo = new GameObject("CrowdManager");
        // 两组出生点按上区与下区组织，旧字段名 B1、B2 不一定对应实际层名。
        CrowdManager crowd = crowdGo.AddComponent<CrowdManager>();
        crowd.ui = ui;
        crowd.pedestrianRoot = crowdRoot.transform;
        crowd.characterPrefabs = LoadCharacters();
        crowd.animatorControllers = LoadAnimatorControllers();
        crowd.spawnPointsB2 = lowerSpawns.ToArray();
        crowd.spawnPointsB1 = upperSpawns.ToArray();
        crowd.elevatorPointB2 = elevatorStops[Mathf.Clamp(spec.crowdLowerLevel - 2, 0, elevatorStops.Count - 1)];
        crowd.elevatorPointB1 = elevatorStops[Mathf.Clamp(spec.crowdUpperLevel - 2, 0, elevatorStops.Count - 1)];
        crowd.exitPoint = exitPoint;
        flow.crowd = crowd;

        // ---------- 扶梯动画 + 移动端适配 + 性能调节 + 触屏 + 设置面板
        GameObject sysGo = new GameObject("SceneSystems");
        sysGo.transform.SetParent(s, true);
        sysGo.AddComponent<EscalatorSystem>();
        sysGo.AddComponent<MobileUIAdapter>();
        sysGo.AddComponent<PerformanceTuner>();
        sysGo.AddComponent<TouchControls>();
        sysGo.AddComponent<SettingsPanelUI>();

        // 先布置可见设施再补碰撞边界，使导航烘焙能识别新增占地。
        StationFinish.Dress(s,flow,minimap,spec.twin);
        StationProtection.Apply(s);
        // ---------- 导航烘焙
        for (int i = 0; i < s.childCount; i++)
        {
            Transform child = s.GetChild(i);
            if (child.name.StartsWith("Level_") || child.name.StartsWith("Exit_")
                || child.name.StartsWith("ExitShaft_") || child.name.StartsWith("StairBank_")
                || child.name.StartsWith("Elevator"))
            {
                MarkNavigationStatic(child.gameObject);
            }
        }

        // 先保存场景再烘焙，完成后删除临时占地并隐藏专用导航坡面。
        EditorSceneManager.SaveScene(scene, spec.scenePath);
        BakeNavMesh();
        StationProtection.Clean();

        foreach (var mr in UnityEngine.Object.FindObjectsOfType<MeshRenderer>())
        {
            if (mr.gameObject.name == "NavRamp") mr.enabled = false;
        }
        EditorSceneManager.SaveScene(scene, spec.scenePath);
        Debug.Log("[StationScenesBuilder] " + spec.stationName + " 场景已生成：" + spec.scenePath);
    }

    // ------------------------------------------------------------------ 洞口列表
    // 洞口统一用矩形表示：(xMin, xMax, zMin, zMax)
    // 地面层按出口位置留洞，地下楼板按通往下一层的梯组位置留洞。
    static List<Vector4> BuildHoles(StationSpec spec, LevelSpec lv)
    {
        List<Vector4> list = new List<Vector4>();
        if (lv.ground)
        {
            for (int i = 0; i < spec.exits.Count; i++)
            {
                ExitSpec ex = spec.exits[i];
                list.Add(new Vector4(ex.x - HoleHalfX, ex.x + HoleHalfX, ex.z - BankHoleHalfZ, ex.z + BankHoleHalfZ));
            }
            if (spec.insideUpBanks != null)
                for (int i = 0; i < spec.insideUpBanks.Length; i++)
                    list.Add(new Vector4(-HoleHalfX, HoleHalfX, spec.insideUpBanks[i] - BankHoleHalfZ, spec.insideUpBanks[i] + BankHoleHalfZ));
            return list;
        }
        if (lv.banksBelow != null)
            for (int i = 0; i < lv.banksBelow.Length; i++)
                foreach (float x in spec.twin ? new[] {-11.8f,11.8f} : new[] {0f})
                    list.Add(new Vector4(x-HoleHalfX, x+HoleHalfX, lv.banksBelow[i] - BankHoleHalfZ, lv.banksBelow[i] + BankHoleHalfZ));
        return list;
    }

    // 按给定余量扩展矩形洞口，用于检查候选布置点是否侵入开口。
    static bool InHole(List<Vector4> holes, float x, float z, float margin)
    {
        if (holes == null) return false;
        for (int i = 0; i < holes.Count; i++)
        {
            Vector4 h = holes[i];
            if (x > h.x - margin && x < h.y + margin && z > h.z - margin && z < h.w + margin) return true;
        }
        return false;
    }




    // ------------------------------------------------------------------ 站厅设施（按平面图补齐）
    // 在站厅布置辅助用房、客服与安检设备，同时收集运行时标牌信息。
    static void BuildFacilities(Transform lt, int levelIndex, LevelSpec lv, StationSpec spec,
        Material wallMat, Material signMat, Material steelMat, Material exitMat)
    {
        // 靠西侧墙的三间辅助用房：卫生间 / 母婴室 / 无障碍卫生间
        float roomX = -lv.halfX + 3.1f;
        float roomZ = -6f;
        string[] names = { "无障碍卫生间", "母婴室", "卫生间" };
        for (int i = 0; i < 3; i++)
        {
            float z = roomZ + i * 5.6f;
            GameObject room = new GameObject("Room_" + names[i]);
            room.transform.SetParent(lt, false);
            room.transform.position = new Vector3(roomX, lv.y, z);
            CreateCube("RoomBack_" + i, room.transform, new Vector3(0f, 1.5f, -1.8f), new Vector3(4.2f, 3f, 0.25f), wallMat);
            CreateCube("RoomSideA_" + i, room.transform, new Vector3(-2.0f, 1.5f, 0f), new Vector3(0.25f, 3f, 3.6f), wallMat);
            CreateCube("RoomSideB_" + i, room.transform, new Vector3(2.0f, 1.5f, 0f), new Vector3(0.25f, 3f, 3.6f), wallMat);
            CreateCube("RoomTop_" + i, room.transform, new Vector3(0f, 2.9f, 0f), new Vector3(4.2f, 0.2f, 3.6f), wallMat);
            CreateCube("RoomBoard_" + i, room.transform, new Vector3(0f, 2.55f, 1.55f), new Vector3(3.4f, 0.6f, 0.12f), signMat);
        }

        // 从街道进站先遇到左右安检和中间问询台，之后才进入付费区。
        const float archOffset = 2.68f;
        const float scannerX = 5 * FareGateRow.Pitch - archOffset;
        // 两端客服台与左右安检设备共用各自的纵向基线，横向留出通行间隔。
        foreach(int end in new[]{-1,1})
        {
            float rowZ = end * (lv.gatesZ + 4.10f);
            Transform counter = CreateEmpty("ServiceCenter", lt, new Vector3(0, lv.y, rowZ));
            CreateCube("CounterBody", counter, new Vector3(0, .54f, 0), new Vector3(5.37f, 1.08f, 1.12f), steelMat);
            CreateCube("CounterTop", counter, new Vector3(0, 1.12f, 0), new Vector3(5.45f, .1f, 1.16f), signMat);
            CreateCube("CounterBoard", counter, new Vector3(0, 2.47f, 0), new Vector3(5.38f, .55f, 1.13f), signMat);
            // 柜台占地单独写入烘焙几何，使乘客规划时绕过服务台实体。
            StationProtection.Mask(lt, counter.position + Vector3.up * .95f, new Vector3(5.45f, 1.9f, 1.16f));
            foreach (int side in new[] {-1, 1})
            {
                Transform sec = CreateEmpty(side < 0 ? "SecurityCheck_West" : "SecurityCheck_East",
                    lt, new Vector3(side * (scannerX + archOffset), lv.y, rowZ));
                CreateCube("SecPost_L", sec, new Vector3(-1.25f, 1.1f, 0), new Vector3(.16f, 2.2f, .28f), steelMat);
                CreateCube("SecPost_R", sec, new Vector3(1.25f, 1.1f, 0), new Vector3(.16f, 2.2f, .28f), steelMat);
                CreateCube("SecBeam", sec, new Vector3(0, 2.25f, 0), new Vector3(2.72f, .16f, .16f), signMat);
                CreateCube("SecScanner", sec, new Vector3(-side * archOffset, .875f, 0), new Vector3(1.60f, 1.75f, 1.10f), signMat);
            }
        }

        // 您的位置（红色信息牌 + 地图画面）
        Transform pos = CreateEmpty("YouAreHere", lt, new Vector3(-lv.halfX + 3.5f, lv.y, 29.25f));
        CreateCube("PosPanel", pos, new Vector3(0f, 1.6f, 0f), new Vector3(1.6f, 1.9f, 0.12f), signMat);
        CreateCube("PosRed", pos, new Vector3(0f, 2.7f, 0.02f), new Vector3(0.9f, 0.45f, 0.08f), exitMat);

        // 长椅与垃圾桶
        for (int i = 0; i < 1; i++)
        {
            CreateCube("FacBench_" + i, lt, new Vector3(lv.halfX - 2.5f, lv.y + 0.28f, 16f + i * 9f),
                new Vector3(2.0f, 0.45f, 0.6f), steelMat);
            CreateCube("FacBin_" + i, lt, new Vector3(lv.halfX - 1.5f, lv.y + 0.5f, -lv.halfZ + 12f + i * 9f),
                new Vector3(0.6f, 1.0f, 0.6f), signMat);
        }

        // 文字标识（FacilitySigns 组件，运行期生成世界空间中文牌）
        GameObject signGo = new GameObject("FacilitySigns_" + levelIndex);
        signGo.transform.SetParent(lt, false);
        signGo.transform.position = Vector3.zero;
        FacilitySigns fs = signGo.AddComponent<FacilitySigns>();
        List<FacilitySigns.SignDef> defs = new List<FacilitySigns.SignDef>();
        defs.Add(MakeSign("卫生间", new Vector3(roomX, lv.y + 2.9f, roomZ + 11.2f), 270f, 0.24f));
        defs.Add(MakeSign("母婴室", new Vector3(roomX, lv.y + 2.9f, roomZ + 5.6f), 270f, 0.24f));
        defs.Add(MakeSign("无障碍卫生间", new Vector3(roomX, lv.y + 2.9f, roomZ), 270f, 0.22f));
        defs.Add(MakeSign("您的位置 You are here", new Vector3(-lv.halfX + 3.5f, lv.y + 3.3f, 29.25f), 0f, 0.2f));
        for (int i = 0; i < spec.exits.Count; i++)
        {
            ExitSpec ex = spec.exits[i];
            if (levelIndex != 1) continue;
            float y = lv.y + 3.1f;
            Vector3 p = new Vector3(ex.x, y, ex.z - ex.dir * 8.8f);
            CreateCube("GateSign",lt,p,new Vector3(4.2f,.76f,.15f),signMat);
            defs.Add(MakeSign(ex.name + "   EXIT   ↑", p-Vector3.forward*ex.dir*.11f, ex.dir > 0 ? 0f : 180f, 0.31f));
        }
        fs.signs = defs.ToArray();
    }

    // 统一包装标牌内容、位置、朝向和字高，交给 FacilitySigns 渲染。
    static FacilitySigns.SignDef MakeSign(string text, Vector3 pos, float yaw, float h)
    {
        FacilitySigns.SignDef d = new FacilitySigns.SignDef();
        d.text = text;
        d.position = pos;
        d.yaw = yaw;
        d.textWorldHeight = h;
        d.color = new Color(1f, 0.97f, 0.86f);
        d.canvasWidth = 900f;
        d.canvasHeight = 220f;
        return d;
    }

    // ------------------------------------------------------------------ 站台方向牌
    // 按站台两端的线路方向信息生成候车导向牌。
    static void BuildPlatformBoards(Transform lt, LevelSpec lv, StationSpec spec, Material signMat)
    {
        string back = string.IsNullOrEmpty(lv.backTrack) ? "往石马方向" : lv.backTrack;
        string front = string.IsNullOrEmpty(lv.frontTrack) ? "往星桥方向" : lv.frontTrack;
        float trackX = lv.halfX - 3.4f;
        CreatePlatformBoard(lt, signMat, "DirBoard_Back_A", back, new Vector3(-trackX, lv.y + 3.2f, -lv.halfZ + 10f), 180f, 7.2f);
        CreatePlatformBoard(lt, signMat, "DirBoard_Front_A", front, new Vector3(trackX, lv.y + 3.2f, -lv.halfZ + 10f), 180f, 7.2f);
        CreatePlatformBoard(lt, signMat, "DirBoard_Back_B", back, new Vector3(-trackX, lv.y + 3.2f, lv.halfZ - 10f), 0f, 7.2f);
        CreatePlatformBoard(lt, signMat, "DirBoard_Front_B", front, new Vector3(trackX, lv.y + 3.2f, lv.halfZ - 10f), 0f, 7.2f);
    }

    // 文字在底板两侧反向放置，让两个方向的乘客都能正向阅读。
    static void CreatePlatformBoard(Transform lt, Material signMat, string name, string text, Vector3 pos, float yaw, float width)
    {
        CreateCube(name, lt, pos, new Vector3(width, 0.8f, 0.14f), signMat);
        GameObject go = new GameObject(name + "_Sign");
        go.transform.SetParent(lt, false);
        FacilitySigns fs = go.AddComponent<FacilitySigns>();
        Vector3 off = Quaternion.Euler(0f, yaw, 0f) * new Vector3(0f, 0f, -0.12f);
        fs.signs = new FacilitySigns.SignDef[]
        {
            MakeSign(text, pos + off, yaw, 0.32f),
            MakeSign(text, pos - off, yaw + 180f, 0.32f)
        };
    }

    // ------------------------------------------------------------------ 楼层与楼扶梯
    // ------------------------------------------------------------------ 地面层（出口层）
    // 在楼梯井以外铺设广场地面，沿外围布置防护栏与室外照明。
    static void BuildGroundLevel(Transform lt, LevelSpec lv, List<Vector4> holes, Material wallMat, Material steelMat, Material exitMat)
    {
        // 广场铺装：在各出口楼扶梯洞口上方留出开口，避免把井口封住（地面遮挡）
        List<float[]> plazaSlices = SliceFloor(lv.halfX, lv.halfZ, holes, 0.35f);
        for (int i = 0; i < plazaSlices.Count; i++)
        {
            float[] sl = plazaSlices[i];
            float zc = (sl[0] + sl[1]) * 0.5f;
            float zl = Mathf.Abs(sl[1] - sl[0]);
            float xc = (sl[2] + sl[3]) * 0.5f;
            float xl = Mathf.Abs(sl[3] - sl[2]);
            if (zl < 0.05f || xl < 0.05f) continue;
            CreateCube("Plaza_" + i, lt, new Vector3(xc, lv.y + 0.02f, zc), new Vector3(xl, 0.04f, zl), wallMat);
        }
        float rh = 1.05f;
        CreateCube("Fence_N", lt, new Vector3(0f, lv.y + rh * 0.5f, lv.halfZ), new Vector3(lv.halfX * 2f, rh, 0.18f), steelMat);
        CreateCube("Fence_S", lt, new Vector3(0f, lv.y + rh * 0.5f, -lv.halfZ), new Vector3(lv.halfX * 2f, rh, 0.18f), steelMat);
        CreateCube("Fence_W", lt, new Vector3(-lv.halfX, lv.y + rh * 0.5f, 0f), new Vector3(0.18f, rh, lv.halfZ * 2f), steelMat);
        CreateCube("Fence_E", lt, new Vector3(lv.halfX, lv.y + rh * 0.5f, 0f), new Vector3(0.18f, rh, lv.halfZ * 2f), steelMat);
        for (int i = -2; i <= 2; i++)
        {
            CreatePointLight("GroundLight_" + i, lt, new Vector3(i * 9f, lv.y + 6f, -6f), new Color(1f, 0.97f, 0.9f), 0.26f, 20f);
        }
        GameObject sunGo = new GameObject("Sun");
        sunGo.transform.SetParent(lt, false);
        sunGo.transform.rotation = Quaternion.Euler(46f, 34f, 0f);
        Light sun = sunGo.AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.color = new Color(1f, 0.96f, 0.88f);
        sun.intensity = 0.78f;
        sun.shadows = LightShadows.Soft;
    }

    /// <summary>把矩形楼层按洞口切成若干矩形地板片，返回 {z0, z1, x0, x1} 列表。</summary>
    static List<float[]> SliceFloor(float halfX, float halfZ, List<Vector4> holes, float margin)
    {
        List<float[]> slices = new List<float[]>();
        if (holes == null || holes.Count == 0)
        {
            slices.Add(new float[] { -halfZ, halfZ, -halfX, halfX });
            return slices;
        }
        List<float> zs = new List<float>();
        zs.Add(-halfZ);
        zs.Add(halfZ);
        // 先取全部洞口的纵向边界作为切分线，将整层分成条带。
        for (int i = 0; i < holes.Count; i++)
        {
            zs.Add(Mathf.Clamp(holes[i].z - margin, -halfZ, halfZ));
            zs.Add(Mathf.Clamp(holes[i].w + margin, -halfZ, halfZ));
        }
        zs.Sort();
        for (int zi = 0; zi < zs.Count - 1; zi++)
        {
            float z0 = zs[zi];
            float z1 = zs[zi + 1];
            if (z1 - z0 < 0.02f) continue;
            float zm = (z0 + z1) * 0.5f;
            List<float> xs = new List<float>();
            xs.Add(-halfX);
            xs.Add(halfX);
            // 仅用穿过当前条带的洞口继续横向切片，减少无关的分割。
            for (int i = 0; i < holes.Count; i++)
            {
                if (zm > holes[i].z - margin && zm < holes[i].w + margin)
                {
                    xs.Add(Mathf.Clamp(holes[i].x - margin, -halfX, halfX));
                    xs.Add(Mathf.Clamp(holes[i].y + margin, -halfX, halfX));
                }
            }
            xs.Sort();
            for (int xi = 0; xi < xs.Count - 1; xi++)
            {
                float x0 = xs[xi];
                float x1 = xs[xi + 1];
                if (x1 - x0 < 0.02f) continue;
                float xm = (x0 + x1) * 0.5f;
                bool inside = false;
                // 以小块中心判断是否落在洞口内，只保留可铺设的矩形。
                for (int i = 0; i < holes.Count; i++)
                {
                    if (xm > holes[i].x - margin && xm < holes[i].y + margin && zm > holes[i].z - margin && zm < holes[i].w + margin)
                    {
                        inside = true;
                        break;
                    }
                }
                if (!inside) slices.Add(new float[] { z0, z1, x0, x1 });
            }
        }
        return slices;
    }

    // 按切片范围生成有厚度的楼板，中心下移半个厚度使顶面贴合设计标高。
    static void BuildFloor(Transform parent, string name, float y, float halfX, float halfZ, List<Vector4> holes, Material mat)
    {
        GameObject root = new GameObject(name);
        root.transform.SetParent(parent, false);
        List<float[]> slices = SliceFloor(halfX, halfZ, holes, 0f);
        int idx = 0;
        for (int i = 0; i < slices.Count; i++)
        {
            float[] sl = slices[i];
            float sx = Mathf.Abs(sl[3] - sl[2]);
            float sz = Mathf.Abs(sl[1] - sl[0]);
            if (sx < 0.01f || sz < 0.01f) continue;
            CreateCube("FloorSlice_" + idx, root.transform,
                new Vector3((sl[2] + sl[3]) * 0.5f, y - FloorThickness * 0.5f, (sl[0] + sl[1]) * 0.5f),
                new Vector3(sx, FloorThickness, sz), mat);
            idx++;
        }
    }



    // ------------------------------------------------------------------ 加宽楼梯 + 上/下自动扶梯
    // 一组竖向交通包括固定楼梯、相邻扶梯和平台护栏，反向出口整体旋转。
    static void BuildBank(Transform station, float zc, float yTop, float yBottom, Material steelMat, Material glassMat, Material stepMat, float xc = 0f, bool flipZ = false)
    {
        bool surface = yTop >= GroundY - 0.1f;
        string suffix = Mathf.Abs(xc) > 0.01f ? "_" + Mathf.RoundToInt(xc) : "";
        GameObject bankGo = new GameObject((surface ? "ExitShaft_" : "StairBank_") + Mathf.RoundToInt(zc) + suffix);
        bankGo.transform.SetParent(station, false);
        bankGo.transform.localPosition = new Vector3(xc, 0f, 0f);
        if (flipZ) bankGo.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
        Transform bt = bankGo.transform;

        float zBottom = zc - BankHalfRun;
        float zTop = zc + BankHalfRun;
        float run = zTop - zBottom;
        float rise = yTop - yBottom;
        float slope = Mathf.Atan2(rise, run) * Mathf.Rad2Deg;
        float slopeLen = Mathf.Sqrt(run * run + rise * rise);
        float depth = run / StairSteps;
        float stepRise = rise / StairSteps;

        // 按级数等分进深与高差，生成玩家可见的楼梯踏步。
        for (int i = 0; i < StairSteps; i++)
        {
            float h = stepRise * (i + 1);
            float z = zBottom + depth * (i + 0.5f);
            CreateCube("StairStep", bt, new Vector3(0f, yBottom + h * 0.5f, z), new Vector3(StairWidth, h, depth), stepMat);
        }
        CreateSlopedRail(bt, steelMat, -StairWidth * 0.5f - 0.06f, zBottom, zTop, rise, slope, slopeLen, 1.05f, yBottom);
        CreateSlopedRail(bt, glassMat, StairWidth * 0.5f + 0.06f, zBottom, zTop, rise, slope, slopeLen, 1.05f, yBottom);
        CreateCube("StairTopLanding", bt, new Vector3(0f, yTop - 0.05f, zTop + 0.55f), new Vector3(StairWidth + 0.4f, 0.1f, 1.5f), stepMat);
        CreateCube("StairBottomLanding", bt, new Vector3(0f, yBottom + 0.03f, zBottom - 0.6f), new Vector3(StairWidth + 0.4f, 0.06f, 1.4f), stepMat);

        // 专用导航坡面：只在烘焙时参与，烘焙完成后隐藏渲染器（避免台阶体素化断裂）
        GameObject navRamp = CreateCube("NavRamp", bt,
            new Vector3(0f, (yBottom + yTop) * 0.5f - 0.06f, (zBottom + zTop) * 0.5f),
            new Vector3(StairWidth - .08f, 0.1f, slopeLen + .36f), stepMat);
        navRamp.transform.localRotation = Quaternion.Euler(-slope, 0f, 0f);
        DisableCollider(navRamp);

        BuildEscalatorRun(bt, -EscalatorDX, zBottom, zTop, yBottom, yTop, steelMat, glassMat, false, run, rise, slope, slopeLen);
        BuildEscalatorRun(bt, EscalatorDX, zBottom, zTop, yBottom, yTop, steelMat, glassMat, true, run, rise, slope, slopeLen);

        float hz0 = zc - BankHoleHalfZ;
        float hz1 = zc + BankHoleHalfZ;
        CreateFlatRail(bt, steelMat, new Vector3(-HoleHalfX, yTop, hz0), new Vector3(-HoleHalfX, yTop, hz1));
        CreateFlatRail(bt, steelMat, new Vector3(HoleHalfX, yTop, hz0), new Vector3(HoleHalfX, yTop, hz1));

        // 封住洞口背面和两侧缝隙，中央保留完整的楼梯落脚区。
        // Close the rear of the opening, the narrow gaps at the head,
        // and both outer sides. Leave a full-width central stair landing.
        System.Action<float,float,float,float,float,float,string> guard=(x,baseY,z,w,h,d,nm)=>{
            var g=CreateCube(nm,bt,new Vector3(x,baseY+h*.5f,z),new Vector3(w,h,d),glassMat);
            CreateCube("GuardCap",bt,new Vector3(x,baseY+h,z),new Vector3(w+.025f,.07f,d+.025f),steelMat);
        };
        guard(0,yTop,hz0,2*HoleHalfX,1.16f,.12f,"WellGuard");
        foreach(float side in new[]{-1f,1f}){
            guard(side*2.09f,yTop,zTop+.36f,1.56f,1.16f,.14f,"WellGuard");
            guard(side*4.38f,yTop,zTop+.36f,.67f,1.16f,.14f,"WellGuard");
            guard(side*4.66f,yTop,zc,.09f,1.06f,hz1-hz0,"WellGuard");
            // 隔离扶梯机械空间，避免玩家从侧面钻入梯段下方。
            // Enclose the machinery and prevent lateral entry under flights.
            guard(side*2.09f,yBottom,zBottom-.12f,1.54f,1.04f,.12f,"ApronGuard");
            guard(side*4.13f,yBottom,zc,.12f,2.13f,run,"ApronGuard");
            guard(side*1.39f,yBottom,zc,.10f,1.4f,run,"ApronGuard");
        }
        guard(0,yBottom,zTop,8.34f,2.13f,.14f,"ApronGuard");
        // A continuous baked stair surface keeps avoidance active on the whole flight.
        // 用临时占地排除扶梯及梯底空间，保留固定楼梯的连续导航坡面。
        foreach(float side in new[]{-1f,1f}){
            StationProtection.Mask(station,bt.TransformPoint(new Vector3(side*2.84f,yBottom+.82f,zc-.34f)),new Vector3(3.06f,1.75f,run+.95f));
            StationProtection.Mask(station,bt.TransformPoint(new Vector3(side*3.45f,yTop+.70f,zTop+.48f)),new Vector3(1.50f,1.5f,.25f));
        }
        StationProtection.Mask(station,bt.TransformPoint(new Vector3(0,yBottom+.43f,zc+2.83f)),new Vector3(2.78f,1.0f,5.94f));
        // 保留两端定位点供场景复检，禁用跳跃链接，行人全程在楼梯网格上移动
        GameObject linkGo = new GameObject("NavLink_" + Mathf.RoundToInt(zc));
        linkGo.transform.SetParent(bt, false);
        Transform ls = new GameObject("LinkStart").transform;
        ls.SetParent(linkGo.transform, false);
        ls.localPosition = new Vector3(0f, yBottom + 0.05f, zBottom - 1.2f);
        Transform le = new GameObject("LinkEnd").transform;
        le.SetParent(linkGo.transform, false);
        le.localPosition = new Vector3(0f, yTop + 0.05f, zTop + 1.2f);
        OffMeshLink link = linkGo.AddComponent<OffMeshLink>();
        link.startTransform = ls;
        link.endTransform = le;
        link.biDirectional = false;
        link.activated = false;
    }

    // 为每段扶梯分别生成承载坡面、可动梯级、扶手和端部构件。
    static void BuildEscalatorRun(Transform parent, float x, float zBottom, float zTop, float yBottom, float yTop,
        Material steelMat, Material glassMat, bool downward, float run, float rise, float slope, float slopeLen)
    {
        GameObject esc = new GameObject(downward ? "EscalatorDown" : "EscalatorUp");
        esc.transform.SetParent(parent, false);
        Transform et = esc.transform;

        GameObject ramp = CreateCube("EscalatorRamp", et,
            new Vector3(x, (yBottom + yTop) * 0.5f - 0.1f, (zBottom + zTop) * 0.5f),
            new Vector3(EscalatorWidth, 0.2f, slopeLen * 0.96f), steelMat);
        ramp.transform.localRotation = Quaternion.Euler(-slope, 0f, 0f);
        ramp.GetComponent<Renderer>().enabled = false;

        // 梯级保持独立节点，运行时按共同父节点归组并沿坡面循环。
        for (int i = 0; i < EscalatorSteps; i++)
        {
            float t = (i + 0.5f) / EscalatorSteps;
            float z = downward ? Mathf.Lerp(zTop, zBottom, t) : Mathf.Lerp(zBottom, zTop, t);
            float y = downward ? Mathf.Lerp(yTop, yBottom, t) : Mathf.Lerp(yBottom, yTop, t);
            GameObject st = CreateCube("EscalatorStep", et, new Vector3(x, y + 0.04f, z),
                new Vector3(EscalatorWidth - 0.06f, 0.07f, run / EscalatorSteps * 0.7f), steelMat);
            st.transform.localRotation = Quaternion.Euler(downward ? slope : -slope, 0f, 0f);
            DisableCollider(st);
        }

        CreateSlopedRail(et, glassMat, x - EscalatorWidth * 0.5f - 0.06f, zBottom, zTop, rise, slope, slopeLen, 1.35f, yBottom);
        CreateSlopedRail(et, glassMat, x + EscalatorWidth * 0.5f + 0.06f, zBottom, zTop, rise, slope, slopeLen, 1.35f, yBottom);

        // 两端挡板默认隐藏，进入演练后由设备检查结果决定是否启用。
        // Physical red barricades are only deployed during the alarm.
        foreach(bool top in new[]{false,true}){
            var z=top?zTop+.44f:zBottom-.44f;
            var y=top?yTop:yBottom;
            var stop=CreateCube("EmergencyBarrier",et,new Vector3(x,y+.63f,z),new Vector3(1.31f,1.24f,.13f),
                MakeMaterial("FireRed",null,new Color(.73f,.09f,.035f),1f));
            var stripe=CreateCube("StopStripe",et,new Vector3(x,y+.93f,z),new Vector3(1.30f,.145f,.147f),MakeMaterial("WhiteStrip",null,Color.white,1));
            DisableCollider(stripe);stripe.transform.SetParent(stop.transform,true);
            stop.SetActive(false);
        }
        float combZ = downward ? zTop : zBottom;
        float combY = downward ? yTop : yBottom;
        GameObject comb = CreateCube("EscalatorComb", et,
            new Vector3(x, combY + 0.02f, combZ + (downward ? -0.55f : 0.55f)),
            new Vector3(EscalatorWidth, 0.03f, 1.0f), steelMat);
        DisableCollider(comb);
        CreateCube("EscTopLanding", et, new Vector3(x, yTop - 0.05f, zTop + 0.55f), new Vector3(EscalatorWidth + 0.3f, 0.1f, 1.5f), steelMat);
        CreateCube("EscBottomLanding", et, new Vector3(x, yBottom + 0.03f, zBottom - 0.6f), new Vector3(EscalatorWidth + 0.3f, 0.06f, 1.4f), steelMat);
    }



    // 按坡长和坡角设置斜向栏板，适配不同楼层之间的高差。
    static void CreateSlopedRail(Transform parent, Material mat, float x, float zBottom, float zTop, float rise, float slopeDeg, float slopeLen, float height, float yBottom)
    {
        GameObject rail = CreateCube("SlopedRail", parent,
            new Vector3(x, yBottom + rise * 0.5f + height * 0.5f, (zBottom + zTop) * 0.5f),
            new Vector3(0.08f, height * 0.5f, slopeLen * 0.94f), mat);
        rail.transform.localRotation = Quaternion.Euler(-slopeDeg, 0f, 0f);
    }

    // 从两个端点求护栏的长度、朝向和中点，再沿边缘布置立柱。
    static void CreateFlatRail(Transform parent, Material mat, Vector3 from, Vector3 to)
    {
        Vector3 mid = (from + to) * 0.5f;
        float len = Vector3.Distance(from, to);
        bool alongZ = Mathf.Abs(to.z - from.z) > Mathf.Abs(to.x - from.x);
        Vector3 size = alongZ ? new Vector3(0.07f, 0.07f, len) : new Vector3(len, 0.07f, 0.07f);
        CreateCube("FlatRail", parent, new Vector3(mid.x, mid.y + 1.05f, mid.z), size, mat);
        int posts = Mathf.Max(2, Mathf.RoundToInt(len / 1.8f));
        for (int i = 0; i <= posts; i++)
        {
            Vector3 p = Vector3.Lerp(from, to, (float)i / posts);
            CreateCube("FrontPost", parent, new Vector3(p.x, p.y + 0.52f, p.z), new Vector3(0.06f, 1.05f, 0.06f), mat);
        }
    }

    // ------------------------------------------------------------------ 平台层
    // 先按模型实际包围盒限制列车高度，再用模型底边对齐轨面。
    static void PlaceTrain(Transform parent,float x,float bed,float z,float yaw){
        var train=Spawn(TrainPath,parent,new Vector3(x,bed,z),yaw,3.2f);
        if(!train)return;
        var b=StationProtection.Extents(train.transform);
        if(b.size.y>4.45f)train.transform.localScale*=4.45f/b.size.y;
        b=StationProtection.Extents(train.transform);
        train.transform.position+=Vector3.up*(bed+.12f-b.min.y);
    }
    // 轨道中心、站台边线与轨床高度共用本层的尺寸和标高基准。
    static void BuildPlatformLevel(Transform lt, LevelSpec lv, Material floorMat, Material trackMat, Material steelMat, Material glassMat, Material guideMat, Material signMat)
    {
        float y = lv.y;
        float trackX = lv.halfX - 3.4f;       // 轨道中心线
        float edgeX = lv.halfX - 6.2f;        // 站台边缘（屏蔽门位置）
        float bedTop = y - 1.28f;             // 轨面高度：低于乘车台面 1.28m

        // ---------- 轨道沟槽（低于乘车台面）
        CreateCube("TrackBed_L", lt, new Vector3(-trackX, bedTop - 0.08f, 0f), new Vector3(7.0f, 0.16f, lv.halfZ * 2f - 6f), trackMat);
        CreateCube("TrackBed_R", lt, new Vector3(trackX, bedTop - 0.08f, 0f), new Vector3(7.0f, 0.16f, lv.halfZ * 2f - 6f), trackMat);

        // ---------- 钢轨（每侧两条）
        for (int side = 0; side < 2; side++)
        {
            float tx = side == 0 ? -trackX : trackX;
            CreateCube("Rail_" + side + "_A", lt, new Vector3(tx - 0.72f, bedTop + 0.06f, 0f), new Vector3(0.12f, 0.12f, lv.halfZ * 2f - 8f), steelMat);
            CreateCube("Rail_" + side + "_B", lt, new Vector3(tx + 0.72f, bedTop + 0.06f, 0f), new Vector3(0.12f, 0.12f, lv.halfZ * 2f - 8f), steelMat);
        }

        // ---------- 列车（落在轨面上）
        PlaceTrain(lt,-trackX,bedTop,-12,0);
        PlaceTrain(lt,trackX,bedTop,8,180);

        // ---------- 站台边缘挡墙（隔开轨道沟槽，避免穿模）
        CreateCube("PlatformEdge_L", lt, new Vector3(-edgeX, y - 0.64f, 0f), new Vector3(0.6f, 1.28f, lv.halfZ * 2f - 6f), floorMat);
        CreateCube("PlatformEdge_R", lt, new Vector3(edgeX, y - 0.64f, 0f), new Vector3(0.6f, 1.28f, lv.halfZ * 2f - 6f), floorMat);

        // ---------- 站台边缘盲道
        CreateCube("Tactile_L", lt, new Vector3(-edgeX + 0.85f, y + 0.012f, 0f), new Vector3(0.5f, 0.024f, lv.halfZ * 2f - 8f), guideMat);
        CreateCube("Tactile_R", lt, new Vector3(edgeX - 0.85f, y + 0.012f, 0f), new Vector3(0.5f, 0.024f, lv.halfZ * 2f - 8f), guideMat);

        // ---------- 屏蔽门（玻璃 + 框架，立在站台边缘上）
        int segs = 23;
        for (int side = 0; side < 2; side++)
        {
            float sx = side == 0 ? -edgeX : edgeX;
            for (int i = 0; i < segs; i++)
            {
                float z = -lv.halfZ + 2f + i * 4f;
                CreateCube("ScreenDoor_" + side + "_" + i, lt, new Vector3(sx, y + 2.0f, z), new Vector3(0.06f, 3.86f, 3.94f), glassMat);
                CreateCube("ScreenPost_" + side + "_" + i, lt, new Vector3(sx, y + 2.0f, z - 1.85f), new Vector3(0.12f, 4.0f, 0.12f), steelMat);
                CreateCube("ScreenRail_" + side + "_" + i, lt, new Vector3(sx, y + 2.13f, z), new Vector3(0.16f, 0.08f, 4f), steelMat);
                CreateCube("ScreenTop_" + side + "_" + i, lt, new Vector3(sx, y + 4.02f, z), new Vector3(0.32f, 0.12f, 4f), steelMat);
            }
        }

        for (int side = -1; side <= 1; side += 2)
        {
            // 可见玻璃分段拼接，背后再设置连续边界来封住细小缝隙。
            // 密封屏蔽门后方缝隙，避免角色进入轨道区。
            var barrier = new GameObject("PlatformLimit").AddComponent<BoxCollider>();
            barrier.transform.SetParent(lt,false);
            barrier.center = new Vector3(edgeX*side,y+1.4f,0);
            barrier.size = new Vector3(.13f,2.8f,lv.halfZ*2);
        }
    }

    // ------------------------------------------------------------------ 站厅层
    // 在站厅两端构建闸机排，用相同的间距参数对齐机柜和通行中心。
    static void BuildConcourseLevel(Transform lt, LevelSpec lv, StationSpec spec, Material floorMat, Material steelMat, Material signMat, Material exitMat)
    {
        float y = lv.y;
        if(lv.platform)return;
        foreach(int end in new[]{-1,1})
        {
            var parent=CreateEmpty(end>0?"FareLine_North":"FareLine_South",lt,new Vector3(0,y,end*lv.gatesZ));
            var row=parent.gameObject.AddComponent<FareGateRow>();
            row.halfHall=lv.halfX;
            row.halfCount=lv.halfX<20?6:lv.halfX<28?10:13;
            // 烘焙时封住整条付费区分界线，运行时只能通过各通道的导航连接过闸。
            // The mask seals the mesh continuously. Only the directed links may cross.
            StationProtection.Mask(lt,parent.position+Vector3.up*1.2f,new Vector3(2*lv.halfX,2.40f,.24f));
            for(int k=-row.halfCount;k<=row.halfCount+1;k++)
            {
                float x=(k-.5f)*FareGateRow.Pitch;
                CreateCube("FareCabinet",parent,new Vector3(x,.575f,0),
                    new Vector3(FareGateRow.Width,1.15f,FareGateRow.Depth),steelMat);
            }
            foreach(int side in new[]{-1,1})
            {
                float start=row.Edge+FareGateRow.Width*.5f;
                float endX=lv.halfX-.2f;
                CreateCube("FareDivider",parent,new Vector3(side*(start+endX)*.5f,.66f,0),
                    new Vector3(endX-start,1.32f,.16f),steelMat);
            }
        }

        // 售票机 / 长椅 / 垃圾桶
        Spawn(KitDir + "ticket-machines.fbx", lt, new Vector3(-lv.halfX + 3f, y, -lv.halfZ + 8f), 90f, 1f);
        Spawn(KitDir + "ticket-machines.fbx", lt, new Vector3(-lv.halfX + 3f, y, -lv.halfZ + 4f), 90f, 1f);
        Spawn(KitDir + "benches.fbx", lt, new Vector3(lv.halfX - 2.3f, y, -lv.halfZ + 4f), 270f, 1.2f);
        Spawn(KitDir + "benches.fbx", lt, new Vector3(lv.halfX - 2.3f, y, -lv.halfZ + 8f), 270f, 1.2f);
        Spawn(KitDir + "bins.fbx", lt, new Vector3(lv.halfX - 3f, y, -lv.halfZ + 18f), 270f, 1.2f);

    }

    // ------------------------------------------------------------------ 出口
    // ------------------------------------------------------------------ 地面出口
    // 出口模型与判定点使用同一朝外偏移，返回的节点供导航与结算使用。
    static Transform CreateExitArea(Transform station, ExitSpec ex, float y, Material exitMat, Material steelMat)
    {
        GameObject root = new GameObject("Exit_" + ex.name.Substring(0, 1));
        root.transform.SetParent(station, false);
        Transform t = root.transform;
        float pz = PortalZ(ex);

        float esgn = ex.z < 0f ? -1f : 1f;
        CreateCube("Floor", t, new Vector3(ex.x, y + 0.03f, pz + esgn * 2.7f), new Vector3(6.0f, 0.06f, 2.3f), exitMat);
        CreateCube("Pillar_L", t, new Vector3(ex.x - 2.7f, y + 1.6f, pz), new Vector3(0.5f, 3.2f, 0.5f), steelMat);
        CreateCube("Pillar_R", t, new Vector3(ex.x + 2.7f, y + 1.6f, pz), new Vector3(0.5f, 3.2f, 0.5f), steelMat);
        CreateCube("Sign", t, new Vector3(ex.x, y + 3.65f, pz), new Vector3(6.4f, 0.95f, 0.28f), MakeMaterial("ExitInk",null,new Color(.015f,.22f,.21f),1));
        CreateCube("SignPanel", t, new Vector3(ex.x, y + 3.23f, pz), new Vector3(6.55f, 0.055f, 0.06f), exitMat);

        return CreateEmpty("ExitPoint_" + ex.name.Substring(0, 1), t, new Vector3(ex.x, y + 0.1f, pz));
    }



    // ------------------------------------------------------------------ 电梯（贯通所有层）
    // ------------------------------------------------------------------ 电梯（井道在闸机内侧付费区）
    // 付费区直梯从站厅起逐层设置停靠点，跳过地面层。
    static List<Transform> BuildElevator(Transform station, StationSpec spec, Material steelMat, Material wallMat, Material signMat)
    {
        // 闸门内电梯：只停靠地下各层，不停地面
        int[] idx = new int[Mathf.Max(0, spec.levels.Count - 1)];
        for (int i = 0; i < idx.Length; i++) idx[i] = i + 1;
        return BuildElevatorAt(station, "Elevator_In", spec.elevatorX, spec.elevatorZ, idx, spec, steelMat, wallMat, signMat);
    }

    // 非付费区直梯只连接地面出入口与站厅。
    static List<Transform> BuildElevatorOutside(Transform station, StationSpec spec, Material steelMat, Material wallMat, Material signMat)
    {
        int[] idx = new int[] { 0, 1 };
        return BuildElevatorAt(station, "Elevator_Out", spec.elevator2X, spec.elevator2Z, idx, spec, steelMat, wallMat, signMat);
    }

    // 不同井道复用相同构造方法，按指定的楼层索引顺序返回交互点。
    static List<Transform> BuildElevatorAt(Transform station, string name, float ex, float ez, int[] levelIndices, StationSpec spec, Material steelMat, Material wallMat, Material signMat)
    {
        GameObject elevator = new GameObject(name);
        elevator.transform.SetParent(station, false);
        Transform et = elevator.transform;
        List<Transform> stops = new List<Transform>();
        for (int k = 0; k < levelIndices.Length; k++)
        {
            int i = Mathf.Clamp(levelIndices[k], 0, spec.levels.Count - 1);
            float y = spec.levels[i].y;
            // 用完整实体封住井道并预留门前站位，实际乘梯采用交互换层。
            // A full-height enclosure keeps the landing closed, including the space above the doors.
            CreateCube("Shaft_Front_" + k + "_" + name, et, new Vector3(ex, y + 2.19f, ez + .77f), new Vector3(3f, 4.38f, .26f), wallMat);
            StationProtection.Mask(et, new Vector3(ex, y + 1.12f, ez - .18f), new Vector3(3.55f, 2.24f, 2.08f));
            CreateCube("Shaft_Back_" + k + "_" + name, et, new Vector3(ex, y + 2.19f, ez - 1.1f), new Vector3(3.4f, 4.38f, 0.3f), wallMat);
            CreateCube("Shaft_Left_" + k + "_" + name, et, new Vector3(ex - 1.65f, y + 2.19f, ez - 0.1f), new Vector3(0.3f, 4.38f, 2.0f), wallMat);
            CreateCube("Shaft_Right_" + k + "_" + name, et, new Vector3(ex + 1.65f, y + 2.19f, ez - 0.1f), new Vector3(0.3f, 4.38f, 2.0f), wallMat);
            CreateCube("Elevator_Sign_" + k + "_" + name, et, new Vector3(ex, y + 2.84f, ez + .946f), new Vector3(3.60f, .54f, .09f), signMat);
            stops.Add(CreateEmpty("ElevatorStop_" + k + "_" + name, et, new Vector3(ex, y + 0.1f, ez + 1.95f)));
        }
        return stops;
    }

    // ------------------------------------------------------------------ 路线数据
    // ------------------------------------------------------------------ 红线与引导线
    // 逐层建立漫游引导数据，区分地面、检票层和更深站台的路线形式。
    static void BuildRouteData(StationSpec spec, RouteGuide route)
    {
        int n = spec.levels.Count;
        LevelRouteData[] data = new LevelRouteData[n];
        for (int i = 0; i < n; i++) data[i] = new LevelRouteData();

        // 0) 地面层：从出口楼梯口走到出口（南北方向自适应）
        ExitSpec mainExit = spec.exits[0];
        float msgn = mainExit.z < 0f ? -1f : 1f;
        data[0].mainRoute = new Vector3[]
        {
            new Vector3(mainExit.x, GroundY, mainExit.z + msgn * (BankHalfRun - 0.6f)),
            new Vector3(mainExit.x, GroundY, PortalZ(mainExit)),
            new Vector3(mainExit.x, GroundY, PortalZ(mainExit) + msgn * 0.8f)
        };
        data[0].stairGuides = new GuidePath[0];
        data[0].escalatorGuides = new GuidePath[0];
        data[0].elevatorGuides = new GuidePath[0];

        for (int i = 1; i < n; i++)
        {
            LevelSpec lv = spec.levels[i];
            float y = lv.y;
            float startZ = -lv.halfZ + 8f;
            Vector3 start = new Vector3(0f, y, startZ);

            // 1) 检票层：走向南/北两端出口并沿楼扶梯上行至地面
            if (i == 1)
            {
                float eSgn = mainExit.z < 0f ? -1f : 1f;
                Vector3 levelStart = new Vector3(mainExit.x, y, mainExit.z - eSgn * (BankHalfRun + 12f));
                Vector3 approach = new Vector3(mainExit.x, y, mainExit.z - eSgn * (BankHalfRun + 4f));
                data[i].mainRoute = new Vector3[] { levelStart, approach };
                List<GuidePath> exitStairs = new List<GuidePath>();
                List<GuidePath> exitEsc = new List<GuidePath>();
                // 按出口顺序生成楼梯与扶梯的两组引导线，便于按出口索引筛选。
                for (int e = 0; e < spec.exits.Count; e++)
                {
                    ExitSpec ex = spec.exits[e];
                    exitStairs.Add(ExitRampGuide(ex.x, ex, y, GroundY));
                    exitEsc.Add(ExitRampGuide(ex.x - ex.dir * EscalatorDX, ex, y, GroundY));
                }
                data[i].stairGuides = exitStairs.ToArray();
                data[i].escalatorGuides = exitEsc.ToArray();
                data[i].elevatorGuides = new GuidePath[]
                {
                    GuidePathFromPoints(new Vector3(spec.elevatorX, y, spec.elevatorZ + 3.95f),
                        new Vector3(spec.elevatorX, y, spec.elevatorZ + 1.95f))
                };
                continue;
            }

            float[] ups = spec.levels[i - 1].banksBelow;
            float yUp = spec.levels[i - 1].y;
            if (ups == null || ups.Length == 0) ups = new float[] { 20f };

            data[i].mainRoute = new Vector3[]
            {
                start,
                new Vector3(0f, y, ups[0] - BankHalfRun - 2.0f)
            };

            List<GuidePath> stairs = new List<GuidePath>();
            List<GuidePath> escalators = new List<GuidePath>();
            for (int b = 0; b < ups.Length; b++)
            {
                float zc = ups[b];
                stairs.Add(RampGuidePath(0f, zc, y, yUp, startZ));
                escalators.Add(RampGuidePath(-EscalatorDX, zc, y, yUp, startZ));
                
            }
            // 双岛站将原有引导点分别平移到左右两座站台的中心线上。
            if(spec.twin)
            {
                data[i].mainRoute=new Vector3[0];
                foreach(var list in new[]{stairs,escalators})
                {
                    var originals=list.ToArray();
                    list.Clear();
                    foreach(var path in originals)
                        foreach(float x in new[]{-11.8f,11.8f})
                            list.Add(new GuidePath{points=System.Array.ConvertAll(path.points, pt=>pt+Vector3.right*x)});
                }
            }
            data[i].stairGuides = stairs.ToArray();
            data[i].escalatorGuides = escalators.ToArray();
            data[i].elevatorGuides = new GuidePath[]
            {
                GuidePathFromPoints(new Vector3(spec.elevatorX, y, spec.elevatorZ + 3.95f),
                        new Vector3(spec.elevatorX, y, spec.elevatorZ + 1.95f))
            };
        }

        if(spec.twin) data[2].elevatorGuides=new GuidePath[0];
        route.levels = data;
    }

    /// <summary>出口楼扶梯引导：从站厅走向楼梯口并沿坡上行到地面（南北两端方向自适应）。</summary>
    static GuidePath ExitRampGuide(float x, ExitSpec ex, float yLower, float yUpper)
    {
        float sgn = ex.z < 0f ? -1f : 1f;
        float approach = ex.z - sgn * (BankHalfRun + 4f);
        float low = ex.z - sgn * BankHalfRun;
        float high = ex.z + sgn * BankHalfRun;
        return GuidePathFromPoints(
            new Vector3(x * 0.25f, yLower, approach - sgn * 2f),
            new Vector3(x, yLower, approach),
            new Vector3(x, yLower, low),
            new Vector3(x, Mathf.Lerp(yLower, yUpper, 0.28f), Mathf.Lerp(low, high, 0.28f)),
            new Vector3(x, Mathf.Lerp(yLower, yUpper, 0.55f), Mathf.Lerp(low, high, 0.55f)),
            new Vector3(x, Mathf.Lerp(yLower, yUpper, 0.8f), Mathf.Lerp(low, high, 0.8f)),
            new Vector3(x, yUpper, high),
            new Vector3(x, yUpper, high + sgn * 1.8f));
    }



    // 以出口列表中的层号判断指定楼层是否包含可用的出口定义。
    static bool IsExitLevel(StationSpec spec, int level)
    {
        for (int e = 0; e < spec.exits.Count; e++) if (spec.exits[e].level == level) return true;
        return false;
    }

    /// <summary>下层引导：走到楼梯/扶梯口并沿坡度爬升到上层。</summary>
    static GuidePath RampGuidePath(float x, float zc, float yLower, float yUpper, float startZ)
    {
        float zb = zc - BankHalfRun;
        float zt = zc + BankHalfRun;
        return GuidePathFromPoints(
            new Vector3(x * 0.25f, yLower, startZ),
            new Vector3(x, yLower, zb - 3f),
            new Vector3(x, yLower, zb),
            new Vector3(x, Mathf.Lerp(yLower, yUpper, 0.25f), Mathf.Lerp(zb, zt, 0.25f)),
            new Vector3(x, Mathf.Lerp(yLower, yUpper, 0.5f), Mathf.Lerp(zb, zt, 0.5f)),
            new Vector3(x, Mathf.Lerp(yLower, yUpper, 0.75f), Mathf.Lerp(zb, zt, 0.75f)),
            new Vector3(x, yUpper, zt),
            new Vector3(x, yUpper, zt + 1.6f));
    }



    /// <summary>上层续接引导：从楼扶梯口走向出口。</summary>
    static GuidePath FlatGuidePath(float x, float y, float zStart, float exitX, float exitZ)
    {
        return GuidePathFromPoints(
            new Vector3(x, y, zStart),
            new Vector3(x * 0.55f, y, Mathf.Lerp(zStart, exitZ, 0.5f)),
            new Vector3(x * 0.2f, y, Mathf.Lerp(zStart, exitZ, 0.82f)),
            new Vector3(exitX, y, exitZ - 0.4f));
    }

    // 保留原始拐点次序，封装为可序列化的单条引导路径。
    static GuidePath GuidePathFromPoints(params Vector3[] pts)
    {
        return new GuidePath { points = pts };
    }

    // 合并已有路径数组和新增路径列表，保持前后顺序。
    static GuidePath[] MergePaths(GuidePath[] head, List<GuidePath> tail)
    {
        List<GuidePath> list = new List<GuidePath>();
        if (head != null) list.AddRange(head);
        list.AddRange(tail);
        return list.ToArray();
    }

    // ------------------------------------------------------------------ 资源 / 工具
    // 按预定角色顺序读取模型，过滤缺失资源后交给人群管理器。
    static GameObject[] LoadCharacters()
    {
        string[] names = { "male_Casual", "male_LongSleeve", "male_Shirt", "male_Suit",
                           "female_Alternative", "female_Casual", "female_Dress", "female_TankTop" };
        List<GameObject> list = new List<GameObject>();
        for (int i = 0; i < names.Length; i++)
        {
            GameObject go = AssetDatabase.LoadAssetAtPath<GameObject>(CharDir + names[i] + ".fbx");
            if (go != null) list.Add(go);
        }
        return list.ToArray();
    }

    // 读取乘客的动画控制器资源，构建前另由 BuildCheck 核查引用。
    static RuntimeAnimatorController[] LoadAnimatorControllers()
    {
        string[] names = { "male_Casual", "male_LongSleeve", "male_Shirt", "male_Suit",
                           "female_Alternative", "female_Casual", "female_Dress", "female_TankTop" };
        List<RuntimeAnimatorController> list = new List<RuntimeAnimatorController>();
        for (int i = 0; i < names.Length; i++)
        {
            RuntimeAnimatorController c = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(
                ControllerDir + names[i] + "_Controller.controller");
            if (c != null) list.Add(c);
        }
        return list.ToArray();
    }

    // 资源目录不存在时先准备父目录，再创建当前目录。
    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
        string leaf = System.IO.Path.GetFileName(path);
        if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, leaf);
    }

    // 复用同名工程材质，按构件用途设置底色、纹理与平铺密度。
    static Material MakeMaterial(string name, string texturePath, Color color, float tiling)
    {
        EnsureFolder("Assets/EvacuationSim/Materials");
        string path = "Assets/EvacuationSim/Materials/" + name + ".mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(Shader.Find("Standard"));
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.color = color;
        if (!string.IsNullOrEmpty(texturePath) && System.IO.File.Exists(texturePath))
        {
            mat.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
            mat.mainTextureScale = new Vector2(tiling, tiling);
        }
        EditorUtility.SetDirty(mat);
        return mat;
    }

    // 发光材质用于灯带等需要自行保持亮度的部件。
    static Material MakeEmissiveMaterial(string name, Color color)
    {
        EnsureFolder("Assets/EvacuationSim/Materials");
        string path = "Assets/EvacuationSim/Materials/" + name + ".mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(Shader.Find("Standard"));
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.color = color;
        mat.EnableKeyword("_EMISSION");
        mat.SetColor("_EmissionColor", color * 2.2f);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    // 配置玻璃的透明混合与渲染顺序，供屏蔽门和栏板共用。
    static Material MakeGlassMaterial()
    {
        EnsureFolder("Assets/EvacuationSim/Materials");
        string path = "Assets/EvacuationSim/Materials/Glass.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(Shader.Find("Standard"));
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.color = new Color(0.42f, 0.56f, 0.68f, 0.16f);
        mat.SetFloat("_Mode", 3f);
        mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        mat.SetInt("_ZWrite", 0);
        mat.DisableKeyword("_ALPHATEST_ON");
        mat.EnableKeyword("_ALPHABLEND_ON");
        mat.renderQueue = 3000;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    // 透明屏障用于分离可见外观和实际通行边界。
    static Material MakeBarrierMaterial()
    {
        EnsureFolder("Assets/EvacuationSim/Materials");
        string path = "Assets/EvacuationSim/Materials/InvisibleBarrier.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(Shader.Find("Standard"));
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.color = new Color(1f, 1f, 1f, 0f);
        mat.SetFloat("_Mode", 3f);
        mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        mat.SetInt("_ZWrite", 0);
        mat.EnableKeyword("_ALPHABLEND_ON");
        mat.renderQueue = 3000;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    // 把中心点、完整尺寸与共享材质组合成可重复使用的盒状构件。
    static GameObject CreateCube(string name, Transform parent, Vector3 center, Vector3 size, Material mat)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = center;
        go.transform.localScale = size;
        if (mat != null) go.GetComponent<Renderer>().sharedMaterial = mat;
        return go;
    }

    // 创建不带可见几何的定位节点，用于组织层级和标记目标点。
    static Transform CreateEmpty(string name, Transform parent, Vector3 pos)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        return go.transform;
    }

    // 统一配置点光源的局部位置、照明范围和亮度。
    static void CreatePointLight(string name, Transform parent, Vector3 pos, Color color, float intensity, float range)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        Light l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = color;
        l.intensity = intensity;
        l.range = range;
        l.shadows = LightShadows.None;
    }

    // 从工程资源路径实例化既有模型，附加摆放朝向和缩放倍率。
    static GameObject Spawn(string assetPath, Transform parent, Vector3 position, float yaw, float scale)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
        if (prefab == null) return null;
        GameObject go = Object.Instantiate(prefab);
        go.name = prefab.name;
        go.transform.localScale = prefab.transform.localScale * scale;
        go.transform.SetParent(parent, false);
        go.transform.position = position;
        go.transform.Rotate(0f, yaw, 0f, Space.World);
        return go;
    }

    // 按盒状范围创建可切割导航面的障碍物，使乘客路径绕开实体占地。
    static void CreateNavObstacle(Transform parent, string name, Vector3 center, Vector3 size)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = center;
        NavMeshObstacle ob = go.AddComponent<NavMeshObstacle>();
        ob.shape = NavMeshObstacleShape.Box;
        ob.size = size;
        ob.center = Vector3.zero;
        ob.carving = true;
    }

    // 仅作视觉展示的零件移除默认碰撞，避免阻碍正常通行。
    static void DisableCollider(GameObject go)
    {
        if (go == null) return;
        Collider col = go.GetComponent<Collider>();
        if (col != null) Object.DestroyImmediate(col);
    }

    // 跳过可动梯级、独立烘焙占地和细小护栏等已有专门处理的对象。
    static bool SkipNavMark(string nm)
    {
        return nm=="BakingFootprint"||nm=="EmergencyBarrier"||nm=="ApronGuard"||nm=="GuardCap"||nm.StartsWith("StairStep") || nm.StartsWith("EscalatorStep") || nm.StartsWith("SlopedRail")
            || nm.StartsWith("EscalatorRamp") || nm.StartsWith("EscalatorComb") || nm.StartsWith("FrontPost")
            || nm.StartsWith("FlatRail");
    }

    // 递归标记允许参与静态导航与批处理的场景几何。
    static void MarkNavigationStatic(GameObject go)
    {
        if (go == null) return;
        if (SkipNavMark(go.name)) return;
        GameObjectUtility.SetStaticEditorFlags(go,
            StaticEditorFlags.NavigationStatic | StaticEditorFlags.BatchingStatic);
        for (int i = 0; i < go.transform.childCount; i++)
        {
            MarkNavigationStatic(go.transform.GetChild(i).gameObject);
        }
    }

    // 烘焙前统一设置代理尺寸、网格分辨率和可跨越高度，保证窄通道采样一致。
    static void BakeNavMesh()
    {
        try
        {
            var settings = new SerializedObject(UnityEditor.AI.NavMeshBuilder.navMeshSettingsObject);
            var build = settings.FindProperty("m_BuildSettings");
            build.FindPropertyRelative("agentRadius").floatValue=.31f;
            build.FindPropertyRelative("agentHeight").floatValue=1.82f;
            build.FindPropertyRelative("manualCellSize").boolValue=true;
            build.FindPropertyRelative("cellSize").floatValue=.085f;
            build.FindPropertyRelative("agentClimb").floatValue=.24f;
            settings.ApplyModifiedPropertiesWithoutUndo();
            UnityEditor.AI.NavMeshBuilder.BuildNavMesh();
            Debug.Log("[StationScenesBuilder] NavMesh 烘焙完成");
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[StationScenesBuilder] NavMesh 烘焙失败：" + e.Message);
        }
    }
}

