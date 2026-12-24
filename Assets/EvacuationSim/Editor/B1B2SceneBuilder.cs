using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// 一键生成主菜单场景与「地下一层检票层 / 地下二层乘车层」双层疏散场景。
/// 菜单：Tools/Evacuation/Build Main Menu And Game Scenes
/// </summary>
public static class B1B2SceneBuilder
{
    const string MainMenuScenePath = "Assets/Scenes/MainMenu.unity";
    const string GameScenePath = "Assets/Scenes/Game_B1B2.unity";
    const string KitDir = "Assets/ThirdParty/1DesignTool_SubwayStation/";
    const string CharDir = "Assets/ThirdParty/Quaternius_Characters/";
    const string TexDir = "Assets/ThirdParty/Textures/AmbientCG/";
    const string MatDir = "Assets/EvacuationSim/Materials";

    const float B1Y = 0f;
    const float B2Y = -4.5f;
    // 小和山站：站厅层 / 站台层为长条形，按平面图取「长 92m × 宽 22m」
    const float SlabHalfX = 11f;
    const float SlabHalfZ = 46f;

    // 此旧菜单入口重建主菜单并重设双场景构建列表，三站完整构建见 StationScenesBuilder。
    [MenuItem("Tools/Evacuation/Build Main Menu And Game Scenes")]
    public static void BuildAll()
    {
        // 游戏场景改由 StationScenesBuilder 统一生成（地面出口 + 加宽楼梯 + 上下扶梯）
        BuildMainMenuScene();
        EditorBuildSettings.scenes = new EditorBuildSettingsScene[]
        {
            new EditorBuildSettingsScene(MainMenuScenePath, true),
            new EditorBuildSettingsScene(GameScenePath, true)
        };
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[B1B2Builder] 主菜单与双层游戏场景已生成。");
    }

    // ---------------------------------------------------------------- 主菜单

    // 单独创建菜单的相机、音频监听器和界面入口，再按固定资源路径保存。
    static void BuildMainMenuScene()
    {
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        GameObject camGo = new GameObject("MainCamera");
        camGo.tag = "MainCamera";
        Camera cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.03f, 0.05f, 0.08f, 1f);
        camGo.AddComponent<AudioListener>();
        camGo.transform.position = new Vector3(0f, 1.6f, -10f);

        GameObject menuGo = new GameObject("MainMenu");
        menuGo.AddComponent<MainMenuUI>();

        EnsureFolder("Assets/Scenes");
        EditorSceneManager.SaveScene(scene, MainMenuScenePath);
    }

    // ---------------------------------------------------------------- 双层场景

    // 保留早期双层布局的生成过程，以下坐标以站厅为零高度。
    static void BuildGameScene()
    {
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.55f, 0.58f, 0.62f);
        RenderSettings.fog = false;

        Material floorMat = MakeMaterial("FloorTiles", TexDir + "Tiles036_1K-JPG/Tiles036_1K-JPG_Color.jpg", Color.white, 18f);
        Material wallMat = MakeMaterial("WallConcrete", TexDir + "Concrete046_1K-JPG/Concrete046_1K-JPG_Color.jpg", Color.white, 6f);
        Material trackMat = MakeMaterial("TrackConcrete", TexDir + "Concrete046_1K-JPG/Concrete046_1K-JPG_Color.jpg", new Color(0.42f, 0.42f, 0.44f), 4f);
        Material metalMat = MakeMaterial("Metal", TexDir + "Metal064_1K-JPG/Metal064_1K-JPG_Color.jpg", Color.white, 6f);
        Material steelMat = MakeMaterial("Steel", "Assets/EvacuationSim/Materials/__none__.png", new Color(0.55f, 0.58f, 0.62f), 1f);
        Material signMat = MakeMaterial("SignPanel", "Assets/EvacuationSim/Materials/__none__.png", new Color(0.09f, 0.13f, 0.18f), 1f);
        Material guideMat = MakeMaterial("TactilePaving", TexDir + "TactilePaving002_1K-JPG/TactilePaving002_1K-JPG_Color.jpg", Color.white, 30f);
        Material exitMat = MakeEmissiveMaterial("ExitGreen", new Color(0.15f, 0.95f, 0.45f));
        Material redMat = MakeEmissiveMaterial("YouAreHereRed", new Color(0.9f, 0.13f, 0.1f));
        Material glassMat = MakeGlassMaterial();

        // 小和山站（杭州地铁3号线支线）：地下一层为站厅层（检票层，B1 y=0），
        // 地下二层为站台层（乘车层，B2 y=-4.5），站体为长条形（长约 92m、宽约 22m）。
        GameObject station = new GameObject("Station");
        Transform s = station.transform;

        BuildConcourseFloor(s, floorMat);
        CreateCube("B2_Floor", s, new Vector3(0f, B2Y - 0.25f, 0f), new Vector3(SlabHalfX * 2f, 0.5f, SlabHalfZ * 2f), trackMat);
        CreateCube("B1_Ceiling", s, new Vector3(0f, 4.3f, 0f), new Vector3(SlabHalfX * 2f, 0.3f, SlabHalfZ * 2f), wallMat);

        CreateCube("Wall_North", s, new Vector3(0f, -0.2f, SlabHalfZ), new Vector3(SlabHalfX * 2f, 9.4f, 0.4f), wallMat);
        CreateCube("Wall_South", s, new Vector3(0f, -0.2f, -SlabHalfZ), new Vector3(SlabHalfX * 2f, 9.4f, 0.4f), wallMat);
        CreateCube("Wall_East", s, new Vector3(SlabHalfX, -0.2f, 0f), new Vector3(0.4f, 9.4f, SlabHalfZ * 2f), wallMat);
        CreateCube("Wall_West", s, new Vector3(-SlabHalfX, -0.2f, 0f), new Vector3(0.4f, 9.4f, SlabHalfZ * 2f), wallMat);

        // ---------------- B2 站台层：岛式站台 + 双侧轨道 + 列车 + 隧道口
        GameObject b2 = new GameObject("B2_TrainLevel");
        b2.transform.SetParent(s, true);

        // 1DT 站台模型高 1m（台面在模型 +1m 处），下移 0.97m 与 B2 地面齐平；非等比缩放加宽为 9m 岛式站台
        float platformY = B2Y - 0.97f;
        float[] bankCenters = new float[] { -26f, 0f, 26f };
        for (int i = 0; i < 11; i++)
        {
            float z = -40f + 8f * i;
            GameObject platGo = SpawnScaled(KitDir + "platform.fbx", b2.transform, new Vector3(0f, platformY, z), 90f, new Vector3(1f, 3f, 1f));
            // 楼扶梯洞口覆盖的站台段：隐藏 1DT 模型自带的座椅 / 垃圾桶 / 立柱 / 端部护栏，避免与楼梯、扶梯互相穿插
            bool underBank = false;
            for (int b = 0; b < bankCenters.Length; b++)
            {
                if (Mathf.Abs(z - bankCenters[b]) < 12f) { underBank = true; break; }
            }
            foreach (Transform child in platGo.GetComponentsInChildren<Transform>(true))
            {
                string n = child.name;
                // 中间栏杆（模型自带 barrier_*）全部移除，改用沿道路均匀分布的石柱；
                // 楼扶梯覆盖段的座椅/垃圾桶/灯柱仍隐藏，避免与台阶、扶梯穿插
                bool hide = n.StartsWith("barrier_")
                    || (underBank && (n.StartsWith("bench_") || n.StartsWith("bin_") || n.StartsWith("pylon_")));
                if (hide) child.gameObject.SetActive(false);
            }
        }

        // 盲道/安全线使用 1DT 站台模型自带的黄色边条，不再额外叠加，避免与台阶、屏蔽门相互穿插

        // 屏障的外观和物理边界分开设置，使角色能看见列车但无法进入轨道。
        // 站台安全屏障（完全透明，但参与 NavMesh 烘焙与碰撞）
        Material barrierMat = MakeBarrierMaterial();
        CreateCube("PlatformBarrier_L", b2.transform, new Vector3(-4.66f, B2Y + 0.65f, 0f), new Vector3(0.06f, 1.3f, 88f), barrierMat);
        CreateCube("PlatformBarrier_R", b2.transform, new Vector3(4.66f, B2Y + 0.65f, 0f), new Vector3(0.06f, 1.3f, 88f), barrierMat);
        CreateCube("PlatformBarrier_N", b2.transform, new Vector3(0f, B2Y + 0.65f, 44.1f), new Vector3(22f, 1.3f, 0.08f), barrierMat);
        CreateCube("PlatformBarrier_S", b2.transform, new Vector3(0f, B2Y + 0.65f, -44.1f), new Vector3(22f, 1.3f, 0.08f), barrierMat);

        // 石柱：沿站台道路两侧均匀分布（间距 4.2m），替代原来横在中间的栏杆；
        // 楼梯（x=-3.3）与自动扶梯（x=+3.3）位于两侧石柱之间，电梯位于末端一组石柱之间。
        Material stoneMat = MakeMaterial("StoneColumn", TexDir + "Concrete046_1K-JPG/Concrete046_1K-JPG_Color.jpg", new Color(0.78f, 0.76f, 0.72f), 3f);
        float colY = B2Y + 2.035f; // 台面 -4.43 起、高 3.93m，顶到站厅楼板底面
        for (int i = 0; i <= 20; i++)
        {
            float cz = -42f + 4.2f * i;
            CreateCube("StoneColumn_L_" + i, b2.transform, new Vector3(-4.1f, colY, cz), new Vector3(0.5f, 3.93f, 0.5f), stoneMat);
            CreateCube("StoneColumn_R_" + i, b2.transform, new Vector3(4.1f, colY, cz), new Vector3(0.5f, 3.93f, 0.5f), stoneMat);
            CreateNavObstacle(b2.transform, "NavCol_L_" + i, new Vector3(-4.1f, B2Y + 0.9f, cz), new Vector3(0.7f, 1.8f, 0.7f));
            CreateNavObstacle(b2.transform, "NavCol_R_" + i, new Vector3(4.1f, B2Y + 0.9f, cz), new Vector3(0.7f, 1.8f, 0.7f));
        }

        for (int i = 1; i < 28; i++)
        {
            float z = -44.8f + 3.2f * i;
            Spawn(KitDir + "track-bed.fbx", b2.transform, new Vector3(-6.9f, B2Y - 0.71f, z), 0f);
            Spawn(KitDir + "track-bed.fbx", b2.transform, new Vector3(6.9f, B2Y - 0.71f, z), 180f);
        }

        Spawn(KitDir + "train-cars.fbx", b2.transform, new Vector3(-6.9f, B2Y + 0.07f, -14f), 0f, 0.85f);
        Spawn(KitDir + "train-cars.fbx", b2.transform, new Vector3(6.9f, B2Y + 0.07f, 12f), 180f, 0.85f);
        Spawn(KitDir + "tunnel-mouth.fbx", b2.transform, new Vector3(-6.9f, B2Y - 0.35f, 46.3f), 180f, 0.62f);
        Spawn(KitDir + "tunnel-mouth.fbx", b2.transform, new Vector3(6.9f, B2Y - 0.35f, 46.3f), 180f, 0.62f);
        Spawn(KitDir + "tunnel-mouth.fbx", b2.transform, new Vector3(-6.9f, B2Y - 0.35f, -46.3f), 0f, 0.62f);
        Spawn(KitDir + "tunnel-mouth.fbx", b2.transform, new Vector3(6.9f, B2Y - 0.35f, -46.3f), 0f, 0.62f);

        // 家具只放在三组楼扶梯洞口之间的空段（z≈-19..-7、7..19、32..42），避免与台阶、扶梯、屏蔽门穿插
        // 垃圾桶使用 1DT 站台模型自带件，不再重复摆放
        // 站台发车信息屏改为站厅层的悬挂屏，站台层不再摆放（避免悬在站台边缘外与屏蔽门穿插）
        Spawn(KitDir + "pigeon.fbx", b2.transform, new Vector3(0.6f, B2Y, 10f), 0f);

        // ---- 站台屏蔽门（对应平面图站台边缘的站台门区段）
        for (int i = 0; i < 22; i++)
        {
            float dz = -42f + 4f * i;
            for (int side = -1; side <= 1; side += 2)
            {
                float sx = 4.56f * side;
                CreateCube("ScreenDoor_" + side + "_" + i, b2.transform, new Vector3(sx, B2Y + 1.05f, dz), new Vector3(0.06f, 2.1f, 3.6f), glassMat);
                CreateCube("ScreenDoorTop_" + side + "_" + i, b2.transform, new Vector3(sx, B2Y + 2.15f, dz), new Vector3(0.1f, 0.1f, 3.9f), steelMat);
                CreateCube("ScreenDoorBottom_" + side + "_" + i, b2.transform, new Vector3(sx, B2Y + 0.06f, dz), new Vector3(0.1f, 0.12f, 3.9f), steelMat);
                CreateCube("ScreenDoorPost_" + side + "_" + i, b2.transform, new Vector3(sx, B2Y + 1.05f, dz + 2f), new Vector3(0.1f, 2.1f, 0.1f), steelMat);
            }
        }

        // ---------------- B1 站厅层：两端非付费区 + 中部付费区 + 两组闸机
        GameObject b1 = new GameObject("B1_ConcourseLevel");
        b1.transform.SetParent(s, true);

        float[] gateXs = new float[] { -9f, -6.2f, -3.8f, 3.8f, 6.2f, 9f };
        for (int i = 0; i < gateXs.Length; i++)
        {
            float x = gateXs[i];
            Spawn(KitDir + "turnstiles.fbx", b1.transform, new Vector3(x, B1Y, -38f), 0f);
            Spawn(KitDir + "turnstiles.fbx", b1.transform, new Vector3(x, B1Y, -37.2f), 180f);
            Spawn(KitDir + "turnstiles.fbx", b1.transform, new Vector3(x, B1Y, 42.3f), 0f);
        }

        // 左端（C 口方向）非付费区：售票机 / 售货机 / 站内地图（售票厅大模型已由自建客服中心与售票机替代，避免与闸机、保洁间穿模）
        Spawn(KitDir + "ticket-machines.fbx", b1.transform, new Vector3(6f, B1Y, -42.6f), 270f);
        Spawn(KitDir + "vending-machines.fbx", b1.transform, new Vector3(9.2f, B1Y, -42.6f), 270f);
        Spawn(KitDir + "maps.fbx", b1.transform, new Vector3(-10.7f, B1Y, -40f), 90f);

        // 三组设施共用同一批纵向中心，便于与上一层楼板留洞位置对齐。
        // 三组「楼梯 + 自动扶梯」：从 B2 站台层真实升到 B1 站厅层，玩家可步行上下（对应平面图左/中/右三组楼扶梯）
        GameObject banksRootGo = new GameObject("StairEscalatorBanks");
        banksRootGo.transform.SetParent(s, false);
        float[] bankZ = new float[] { -26f, 0f, 26f };
        for (int i = 0; i < bankZ.Length; i++)
        {
            BuildStairEscalatorBank(banksRootGo.transform, bankZ[i], steelMat, barrierMat, floorMat, glassMat);
        }

        Spawn(KitDir + "adverts.fbx", b1.transform, new Vector3(-10.7f, B1Y, -28f), 90f);
        Spawn(KitDir + "adverts.fbx", b1.transform, new Vector3(10.7f, B1Y, -28f), 270f);
        Spawn(KitDir + "adverts.fbx", b1.transform, new Vector3(-10.7f, B1Y, 6f), 90f);
        Spawn(KitDir + "signs.fbx", b1.transform, new Vector3(10.7f, B1Y, 6f), 270f);
        Spawn(KitDir + "benches.fbx", b1.transform, new Vector3(-9.4f, B1Y, 22.5f), 90f);
        Spawn(KitDir + "benches.fbx", b1.transform, new Vector3(9.4f, B1Y, 22.5f), 90f);
        Spawn(KitDir + "bins.fbx", b1.transform, new Vector3(10.4f, B1Y, 44.4f), 270f);
        Spawn(KitDir + "departure-board.fbx", b1.transform, new Vector3(0f, B1Y + 2.5f, -36.5f), 0f, 0.85f);

        // 结构柱网（对应平面图中的柱点，沿两侧布置，不挡中央疏散通道）
        for (int i = 0; i < 9; i++)
        {
            float cz = -36f + 9f * i;
            CreateCube("B1_Column_L_" + i, b1.transform, new Vector3(-9.5f, B1Y + 2.15f, cz), new Vector3(0.6f, 4.3f, 0.6f), wallMat);
            CreateCube("B1_Column_R_" + i, b1.transform, new Vector3(9.5f, B1Y + 2.15f, cz), new Vector3(0.6f, 4.3f, 0.6f), wallMat);
        }

        // 出口：A 口、B 口在右端 z≈+44.8（分列左右），C 口在左端 z≈-44.8
        CreateExit(b1.transform, "Exit_A", -2.6f, 44.8f, -1f, exitMat, steelMat);
        CreateExit(b1.transform, "Exit_B", 2.6f, 44.8f, -1f, exitMat, steelMat);
        CreateExit(b1.transform, "Exit_C", 0f, -44.8f, 1f, exitMat, steelMat);

        // ================= 车站设施（按小和山站平面图上的标识逐项布置） =================
        GameObject facilities = new GameObject("Facilities");
        facilities.transform.SetParent(s, true);
        Transform fc = facilities.transform;

        // ---- 客服中心（C 口侧非付费区：服务台 + 玻璃隔断 + 吊牌）
        CreateCube("ServiceCenter_Base", fc, new Vector3(5.4f, B1Y + 0.53f, -40.6f), new Vector3(3.6f, 1.05f, 0.95f), steelMat);
        CreateCube("ServiceCenter_Top", fc, new Vector3(5.4f, B1Y + 1.09f, -40.6f), new Vector3(3.7f, 0.08f, 1.05f), metalMat);
        CreateCube("ServiceCenter_Glass", fc, new Vector3(5.4f, B1Y + 1.65f, -41.0f), new Vector3(3.6f, 0.9f, 0.05f), glassMat);
        CreateCube("ServiceCenter_SignBoard", fc, new Vector3(5.4f, B1Y + 2.45f, -40.9f), new Vector3(3.2f, 0.55f, 0.12f), signMat);

        // ---- 自动售票机（C 口侧 2 台 + A/B 口侧 1 台）
        Spawn(KitDir + "ticket-machines.fbx", fc, new Vector3(1.4f, B1Y, -42.2f), 0f);
        Spawn(KitDir + "ticket-machines.fbx", fc, new Vector3(3.4f, B1Y, -42.2f), 0f);
        Spawn(KitDir + "ticket-machines.fbx", fc, new Vector3(-6.2f, B1Y, -41.0f), 180f);

        // ---- 保洁间（C 口侧左后方，独立小房间）
        CreateCube("Cleaning_Back", fc, new Vector3(-9.2f, B1Y + 1.45f, -43.8f), new Vector3(2.6f, 2.9f, 0.2f), wallMat);
        CreateCube("Cleaning_SideL", fc, new Vector3(-10.4f, B1Y + 1.45f, -42.5f), new Vector3(0.2f, 2.9f, 2.4f), wallMat);
        CreateCube("Cleaning_SideR", fc, new Vector3(-8.0f, B1Y + 1.45f, -42.5f), new Vector3(0.2f, 2.9f, 2.4f), wallMat);
        CreateCube("Cleaning_FrontL", fc, new Vector3(-10.0f, B1Y + 1.45f, -41.2f), new Vector3(0.8f, 2.9f, 0.2f), wallMat);
        CreateCube("Cleaning_FrontR", fc, new Vector3(-8.35f, B1Y + 1.45f, -41.2f), new Vector3(0.7f, 2.9f, 0.2f), wallMat);
        CreateCube("Cleaning_Ceiling", fc, new Vector3(-9.2f, B1Y + 2.9f, -42.5f), new Vector3(2.6f, 0.12f, 2.4f), wallMat);
        CreateCube("Cleaning_SignBoard", fc, new Vector3(-9.2f, B1Y + 2.25f, -41.15f), new Vector3(1.3f, 0.35f, 0.1f), signMat);
        Spawn(KitDir + "bins.fbx", fc, new Vector3(-9.1f, B1Y, -42.6f), 0f, 0.7f);

        // ---- 卫生间 / 母婴室 / 无障碍卫生间（A/B 口侧靠东墙，三间并排）
        CreateCube("Toilet_Back", fc, new Vector3(10.6f, B1Y + 1.5f, 37.2f), new Vector3(0.2f, 3f, 8.2f), wallMat);
        CreateCube("Toilet_SideS", fc, new Vector3(8.45f, B1Y + 1.5f, 33.2f), new Vector3(4.3f, 3f, 0.2f), wallMat);
        CreateCube("Toilet_SideN", fc, new Vector3(8.45f, B1Y + 1.5f, 41.2f), new Vector3(4.3f, 3f, 0.2f), wallMat);
        CreateCube("Toilet_Ceiling", fc, new Vector3(8.45f, B1Y + 2.95f, 37.2f), new Vector3(4.5f, 0.12f, 8.2f), wallMat);
        CreateCube("Toilet_Front_1", fc, new Vector3(6.3f, B1Y + 1.5f, 33.75f), new Vector3(0.2f, 3f, 1.1f), wallMat);
        CreateCube("Toilet_Front_2", fc, new Vector3(6.3f, B1Y + 1.5f, 36.05f), new Vector3(0.2f, 3f, 1.1f), wallMat);
        CreateCube("Toilet_Front_3", fc, new Vector3(6.3f, B1Y + 1.5f, 38.3f), new Vector3(0.2f, 3f, 1.0f), wallMat);
        CreateCube("Toilet_Front_4", fc, new Vector3(6.3f, B1Y + 1.5f, 40.6f), new Vector3(0.2f, 3f, 1.2f), wallMat);
        CreateCube("Toilet_Partition_1", fc, new Vector3(8.8f, B1Y + 1.5f, 36.3f), new Vector3(3.6f, 3f, 0.15f), wallMat);
        CreateCube("Toilet_Partition_2", fc, new Vector3(8.8f, B1Y + 1.5f, 38.6f), new Vector3(3.6f, 3f, 0.15f), wallMat);
        CreateCube("Toilet_SignRestroom", fc, new Vector3(6.3f, B1Y + 2.45f, 34.9f), new Vector3(0.12f, 0.5f, 1.5f), signMat);
        CreateCube("Toilet_SignBaby", fc, new Vector3(6.3f, B1Y + 2.45f, 37.2f), new Vector3(0.12f, 0.5f, 1.5f), signMat);
        CreateCube("Toilet_SignBarrierFree", fc, new Vector3(6.3f, B1Y + 2.45f, 39.4f), new Vector3(0.12f, 0.5f, 1.5f), signMat);

        // ---- 安检（A/B 口侧闸机旁：行李安检机 + 安检门）
        CreateCube("Security_Machine", fc, new Vector3(-7.4f, B1Y + 0.7f, 44.1f), new Vector3(1.7f, 1.4f, 1.2f), metalMat);
        CreateCube("Security_Belt", fc, new Vector3(-7.4f, B1Y + 1.43f, 44.1f), new Vector3(1.5f, 0.06f, 1.0f), steelMat);
        CreateCube("Security_Gate_L", fc, new Vector3(-8.15f, B1Y + 1.1f, 44.9f), new Vector3(0.12f, 2.2f, 0.12f), steelMat);
        CreateCube("Security_Gate_R", fc, new Vector3(-6.65f, B1Y + 1.1f, 44.9f), new Vector3(0.12f, 2.2f, 0.12f), steelMat);
        CreateCube("Security_Gate_Top", fc, new Vector3(-7.4f, B1Y + 2.2f, 44.9f), new Vector3(1.5f, 0.12f, 0.12f), steelMat);
        CreateCube("Security_SignBoard", fc, new Vector3(-7.4f, B1Y + 2.65f, 44.92f), new Vector3(1.6f, 0.4f, 0.1f), signMat);

        // ---- 您的位置（站内地图查询点）
        Spawn(KitDir + "maps.fbx", fc, new Vector3(-10.4f, B1Y, -38.2f), 90f);
        CreateCube("YouAreHere_Panel", fc, new Vector3(-10.32f, B1Y + 1.75f, -38.2f), new Vector3(0.1f, 0.5f, 1.2f), redMat);

        // ---------------- 电梯（无障碍电梯，位于右端 z=+42，连接两层）
        GameObject elevator = new GameObject("Elevator");
        // 站台层电梯：位于站台北端，门朝 -z
        Spawn(KitDir + "sliding-doors.fbx", elevator.transform, new Vector3(0f, B2Y, 42f), 180f, 0.62f);
        CreateCube("Shaft_Back_B2", elevator.transform, new Vector3(0f, B2Y + 2.25f, 43.5f), new Vector3(3.4f, 4.5f, 0.3f), wallMat);
        CreateCube("Shaft_Left_B2", elevator.transform, new Vector3(-1.65f, B2Y + 2.25f, 42.6f), new Vector3(0.3f, 4.5f, 1.9f), wallMat);
        CreateCube("Shaft_Right_B2", elevator.transform, new Vector3(1.65f, B2Y + 2.25f, 42.6f), new Vector3(0.3f, 4.5f, 1.9f), wallMat);
        CreateCube("Elevator_Sign_B2", elevator.transform, new Vector3(0f, B2Y + 2.05f, 41.65f), new Vector3(2.6f, 0.5f, 0.12f), signMat);
        CreateCube("Elevator_Frame_B2_L", elevator.transform, new Vector3(-1.5f, B2Y + 1.2f, 41.85f), new Vector3(0.25f, 2.4f, 0.2f), steelMat);
        CreateCube("Elevator_Frame_B2_R", elevator.transform, new Vector3(1.5f, B2Y + 1.2f, 41.85f), new Vector3(0.25f, 2.4f, 0.2f), steelMat);

        // 站厅层电梯：按平面图移到东侧（靠近 A/B 出口），不再用井壁挡住闸机前的通道
        Spawn(KitDir + "sliding-doors.fbx", elevator.transform, new Vector3(8.9f, B1Y, 31.0f), 270f, 0.62f);
        CreateCube("Elevator_Sign_B1", elevator.transform, new Vector3(8.9f, B1Y + 2.05f, 30.3f), new Vector3(1.9f, 0.5f, 0.12f), signMat);
        CreateCube("Elevator_Frame_B1_L", elevator.transform, new Vector3(8.9f, B1Y + 1.2f, 30.3f), new Vector3(1.9f, 0.2f, 0.25f), steelMat);
        CreateCube("Elevator_Frame_B1_R", elevator.transform, new Vector3(8.9f, B1Y + 1.2f, 31.7f), new Vector3(1.9f, 0.2f, 0.25f), steelMat);
        CreateCube("Elevator_Shaft_B1_Back", elevator.transform, new Vector3(9.35f, B1Y + 2.25f, 31.0f), new Vector3(0.3f, 4.5f, 2.6f), wallMat);
        CreateCube("Elevator_Shaft_B1_SideN", elevator.transform, new Vector3(8.75f, B1Y + 2.25f, 32.35f), new Vector3(1.5f, 4.5f, 0.3f), wallMat);
        CreateCube("Elevator_Shaft_B1_SideS", elevator.transform, new Vector3(8.75f, B1Y + 2.25f, 29.65f), new Vector3(1.5f, 4.5f, 0.3f), wallMat);

        Transform pointB1 = CreateEmpty("ElevatorPoint_B1", elevator.transform, new Vector3(8.3f, B1Y + 0.1f, 31.0f));
        Transform pointB2 = CreateEmpty("ElevatorPoint_B2", elevator.transform, new Vector3(0f, B2Y + 0.1f, 40.8f));

        // ---------------- 灯光（沿长条形站体均匀布点）
        GameObject lights = new GameObject("Lights");
        float[] lightZ = new float[] { -38f, -24f, -10f, 4f, 18f, 32f, 42f };
        for (int i = 0; i < lightZ.Length; i++)
        {
            CreatePointLight("B1_Light_L_" + i, lights.transform, new Vector3(-6f, 4.0f, lightZ[i]), new Color(1f, 0.95f, 0.86f), 1.8f, 26f);
            CreatePointLight("B1_Light_R_" + i, lights.transform, new Vector3(6f, 4.0f, lightZ[i]), new Color(1f, 0.95f, 0.86f), 1.8f, 26f);
            CreatePointLight("B2_Light_" + i, lights.transform, new Vector3(0f, B2Y + 3.0f, lightZ[i]), new Color(0.95f, 0.97f, 1f), 1.7f, 26f);
        }

        // ---------------- 站台方向牌（深色吊牌 + 琥珀色文字，置于站台两端上方）
        CreateCube("DirBoard_ToShima", s, new Vector3(0f, B2Y + 2.62f, -41.0f), new Vector3(5.4f, 0.86f, 0.14f), signMat);
        CreateCube("DirBoard_ToXingqiao", s, new Vector3(2.9f, B2Y + 2.62f, 40.4f), new Vector3(4.6f, 0.86f, 0.14f), signMat);

        // ---------------- 设施标识牌（运行时世界空间 Canvas 中文标识）
        GameObject signsGo = new GameObject("FacilitySigns");
        // 将标牌内容和世界位置序列化到场景，运行时再由 FacilitySigns 生成文字。
        FacilitySigns facilitySigns = signsGo.AddComponent<FacilitySigns>();
        facilitySigns.signs = new FacilitySigns.SignDef[]
        {
            new FacilitySigns.SignDef { text = "C 出口", position = new Vector3(0f, B1Y + 3.55f, -43.80f), yaw = 180f, textWorldHeight = 0.42f, color = new Color(0.78f, 0.95f, 0.82f) },
            new FacilitySigns.SignDef { text = "客服中心", position = new Vector3(5.4f, B1Y + 1.74f, -41.05f), yaw = 180f, textWorldHeight = 0.26f, color = Color.white },
            new FacilitySigns.SignDef { text = "保洁", position = new Vector3(-9.2f, B1Y + 2.26f, -41.02f), yaw = 180f, textWorldHeight = 0.24f, color = Color.white },
            new FacilitySigns.SignDef { text = "安检", position = new Vector3(-7.4f, B1Y + 2.43f, 44.98f), yaw = 0f, textWorldHeight = 0.24f, color = Color.white },
            new FacilitySigns.SignDef { text = "卫生间", position = new Vector3(6.18f, B1Y + 2.44f, 34.9f), yaw = 90f, textWorldHeight = 0.22f, color = Color.white },
            new FacilitySigns.SignDef { text = "母婴室", position = new Vector3(6.18f, B1Y + 2.44f, 37.2f), yaw = 90f, textWorldHeight = 0.22f, color = Color.white },
            new FacilitySigns.SignDef { text = "无障碍卫生间", position = new Vector3(6.18f, B1Y + 2.44f, 39.4f), yaw = 90f, textWorldHeight = 0.2f, color = Color.white },
            new FacilitySigns.SignDef { text = "您的位置 You are here", position = new Vector3(-10.15f, B1Y + 2.28f, -38.2f), yaw = 270f, textWorldHeight = 0.24f, color = Color.white },
            new FacilitySigns.SignDef { text = "A 出口", position = new Vector3(-2.6f, B1Y + 3.55f, 43.80f), yaw = 0f, textWorldHeight = 0.44f, color = Color.white },
            new FacilitySigns.SignDef { text = "B 出口", position = new Vector3(2.6f, B1Y + 3.55f, 43.80f), yaw = 0f, textWorldHeight = 0.44f, color = Color.white },
            new FacilitySigns.SignDef { text = "3号线 往石马方向 To Shima", position = new Vector3(0f, B2Y + 2.62f, -40.9f), yaw = 180f, textWorldHeight = 0.36f, color = new Color(1f, 0.86f, 0.45f) },
            new FacilitySigns.SignDef { text = "3号线 往星桥/吴山前村方向", position = new Vector3(2.9f, B2Y + 2.62f, 40.28f), yaw = 0f, textWorldHeight = 0.34f, color = new Color(1f, 0.86f, 0.45f) },
            // 三组楼扶梯：站厅层吊牌（朝 +z，供站厅内乘客看）+ 站台层提示（朝 -z）
            new FacilitySigns.SignDef { text = "楼梯 STAIRS", position = new Vector3(-3.3f, B1Y + 3.0f, -19.6f), yaw = 0f, textWorldHeight = 0.24f, color = Color.white },
            new FacilitySigns.SignDef { text = "手扶电梯 ESCALATOR", position = new Vector3(3.3f, B1Y + 3.0f, -19.6f), yaw = 0f, textWorldHeight = 0.24f, color = Color.white },
            new FacilitySigns.SignDef { text = "楼梯 STAIRS", position = new Vector3(-3.3f, B1Y + 3.0f, 6.4f), yaw = 0f, textWorldHeight = 0.24f, color = Color.white },
            new FacilitySigns.SignDef { text = "手扶电梯 ESCALATOR", position = new Vector3(3.3f, B1Y + 3.0f, 6.4f), yaw = 0f, textWorldHeight = 0.24f, color = Color.white },
            new FacilitySigns.SignDef { text = "楼梯 STAIRS", position = new Vector3(-3.3f, B1Y + 3.0f, 32.4f), yaw = 0f, textWorldHeight = 0.24f, color = Color.white },
            new FacilitySigns.SignDef { text = "手扶电梯 ESCALATOR", position = new Vector3(3.3f, B1Y + 3.0f, 32.4f), yaw = 0f, textWorldHeight = 0.24f, color = Color.white },
            new FacilitySigns.SignDef { text = "↑ 上行至站厅层", position = new Vector3(0f, B2Y + 3.1f, -31.599999999999998f), yaw = 0f, textWorldHeight = 0.2f, color = new Color(1f, 0.9f, 0.55f) },
            new FacilitySigns.SignDef { text = "↑ 上行至站厅层", position = new Vector3(0f, B2Y + 3.1f, -5.6000000000000005f), yaw = 0f, textWorldHeight = 0.2f, color = new Color(1f, 0.9f, 0.55f) },
            new FacilitySigns.SignDef { text = "↑ 上行至站厅层", position = new Vector3(0f, B2Y + 3.1f, 20.400000000000002f), yaw = 0f, textWorldHeight = 0.2f, color = new Color(1f, 0.9f, 0.55f) }
        };

        // ---------------- 玩家与相机（出生在 B2 站台南端，面向 +z 沿红线前往电梯）
        GameObject playerGo = new GameObject("Player");
        CharacterController cc = playerGo.AddComponent<CharacterController>();
        cc.height = 1.75f;
        cc.radius = 0.32f;
        cc.center = new Vector3(0f, 0.875f, 0f);
        // 移动控制挂在角色根节点，眼睛高度和俯仰旋转由子相机承担。
        PlayerController player = playerGo.AddComponent<PlayerController>();

        GameObject camGo = new GameObject("PlayerCamera");
        camGo.transform.SetParent(playerGo.transform, false);
        camGo.transform.localPosition = new Vector3(0f, 1.62f, 0f);
        Camera cam = camGo.AddComponent<Camera>();
        camGo.tag = "MainCamera";
        cam.fieldOfView = 66f;
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 220f;
        camGo.AddComponent<AudioListener>();
        player.cameraPitch = camGo.transform;

        playerGo.transform.position = new Vector3(0f, B2Y + 0.2f, -38f);
        playerGo.transform.rotation = Quaternion.Euler(0f, 0f, 0f);

        AudioSource footstep = playerGo.AddComponent<AudioSource>();
        footstep.playOnAwake = false;
        footstep.spatialBlend = 0f;
        footstep.volume = 0.55f;
        player.footstepSource = footstep;
        player.footstepClip = AssetDatabase.LoadAssetAtPath<AudioClip>(
            "Assets/ThirdParty/Audio/Kenney/impact-sounds/footstep_concrete_002.ogg");

        // ---------------- 系统对象
        GameObject uiGo = new GameObject("GameplayUI");
        GameplayUI ui = uiGo.AddComponent<GameplayUI>();

        GameObject routeGo = new GameObject("RouteGuide");
        // 把分层路线数据交给引导组件，由后续的楼层切换选择需要显示的一组。
        RouteGuide route = routeGo.AddComponent<RouteGuide>();
        route.player = player;
        route.ui = ui;
        route.mainColor = new Color(1f, 0.42f, 0.38f);
        route.levels = BuildXiaoheshanRoutes();

        GameObject elevatorGo = new GameObject("ElevatorInteract");
        ElevatorInteract interact = elevatorGo.AddComponent<ElevatorInteract>();
        interact.player = player;
        interact.ui = ui;
        interact.pointB1 = pointB1;
        interact.pointB2 = pointB2;
        interact.yawToB1 = 270f;
        interact.yawToB2 = 180f;
        interact.labelOffsetZB1 = -0.55f;
        interact.labelOffsetZB2 = 0.75f;
        interact.labelYaw = 0f;
        interact.stops = new Transform[] { pointB1, pointB2 };
        interact.stopYaws = new float[] { 270f, 180f };

        Transform exitPoint = CreateEmpty("ExitPoint", station.transform, new Vector3(0f, B1Y + 0.1f, 45.2f));

        GameObject flowGo = new GameObject("GameFlowManager");
        // 汇总玩家、界面和出口引用，让流程管理器负责楼层判断与结束条件。
        GameFlowManager flow = flowGo.AddComponent<GameFlowManager>();
        flow.player = player;
        flow.routeGuide = route;
        flow.ui = ui;
        flow.elevator = interact;
        flow.exitPoint = exitPoint;
        flow.floorHeights = new float[] { B1Y, B2Y };
        flow.floorNames = new string[] { "地下一层（检票层）", "地下二层（乘车层）" };
        flow.floorGoals = new string[]
        {
            "沿引导线穿过闸机，从 A / B / C 出口撤离",
            "跟随颜色线条前往楼梯 / 扶梯 / 电梯，上到地下一层（检票层）"
        };
        flow.exitFloor = 1;
        ui.floorLabels = new string[] { "地下一层（检票层）", "地下二层（乘车层）" };

        // 小地图（右下角，点击展开）
        GameObject minimapGo = new GameObject("MiniMapUI");
        MiniMapUI minimap = minimapGo.AddComponent<MiniMapUI>();
        minimap.player = player;
        minimap.flow = flow;
        minimap.levels = new MiniMapLevel[]
        {
            new MiniMapLevel { name = "地下一层（检票层）", y = B1Y, halfX = 11f, halfZ = 46f },
            new MiniMapLevel { name = "地下二层（乘车层）", y = B2Y, halfX = 11f, halfZ = 46f }
        };
        minimap.exits = new MiniMapExit[]
        {
            new MiniMapExit { name = "A 出口", level = 1, x = -2.6f, z = 44.8f },
            new MiniMapExit { name = "B 出口", level = 1, x = 2.6f, z = 44.8f },
            new MiniMapExit { name = "C 出口", level = 1, x = 0f, z = -44.8f }
        };

        // ---------------- 站内乘客（NPC）：出生点 + 疏散调度器
        GameObject crowdRoot = new GameObject("Crowd");
        crowdRoot.transform.SetParent(s, true);

        List<Transform> b2Spawns = new List<Transform>();
        for (int i = 0; i < 28; i++)
        {
            float x = (i % 2 == 0) ? -1.4f : 1.4f;
            float z = -34f + (i / 2) * 5f;
            b2Spawns.Add(CreateEmpty("B2Spawn_" + i, crowdRoot.transform, new Vector3(x, B2Y + 0.05f, z)));
        }
        List<Transform> b1Spawns = new List<Transform>();
        for (int i = 0; i < 12; i++)
        {
            float x = (i % 2 == 0) ? -4.6f : 4.6f;
            float z = -30f + (i / 2) * 4f;
            b1Spawns.Add(CreateEmpty("B1Spawn_" + i, crowdRoot.transform, new Vector3(x, B1Y + 0.05f, z)));
        }

        GameObject crowdGo = new GameObject("CrowdManager");
        // 在场景里保存可用模型、动画控制器和出生点，实例数量留到运行时决定。
        CrowdManager crowd = crowdGo.AddComponent<CrowdManager>();
        crowd.ui = ui;
        crowd.pedestrianRoot = crowdRoot.transform;
        crowd.characterPrefabs = LoadCharacters();
        crowd.animatorControllers = LoadAnimatorControllers();
        crowd.spawnPointsB2 = b2Spawns.ToArray();
        crowd.spawnPointsB1 = b1Spawns.ToArray();
        crowd.elevatorPointB2 = pointB2;
        crowd.elevatorPointB1 = pointB1;
        crowd.exitPoint = exitPoint;
        flow.crowd = crowd;

        // ---------- 扶梯动画 + 移动端适配 + 性能调节
        GameObject sysGo = new GameObject("SceneSystems");
        sysGo.transform.SetParent(s, true);
        sysGo.AddComponent<EscalatorSystem>();
        sysGo.AddComponent<MobileUIAdapter>();
        sysGo.AddComponent<PerformanceTuner>();
        sysGo.AddComponent<TouchControls>();
        sysGo.AddComponent<SettingsPanelUI>();


        // ---------------- 烘焙旧版 NavMesh（Unity 内置 AI 模块，无需额外包）
        // 只把自建的盒状几何（地板/墙体/透明屏障/电梯井道）标记为 Navigation Static；
        // 1DT 站台模型的雨棚若参与烘焙会被当成可行走面，导致乘客“飘”到棚顶上。
        string[] navRoots = new string[]
        {
            "B1_Floor", "B2_Floor", "B1_Ceiling",
            "Wall_North", "Wall_South", "Wall_East", "Wall_West",
            "PlatformBarrier_L", "PlatformBarrier_R", "PlatformBarrier_N", "PlatformBarrier_S",
            "Shaft_Back_B2", "Shaft_Left_B2", "Shaft_Right_B2"
        };
        for (int i = 0; i < navRoots.Length; i++)
        {
            GameObject navGo = GameObject.Find(navRoots[i]);
            if (navGo != null) MarkNavigationStatic(navGo);
        }
        EnsureFolder("Assets/Scenes");
        // 旧版导航烘焙要求场景必须先保存到磁盘，否则 Unity 会弹出保存对话框并阻塞脚本执行
        // 第一次保存为导航数据确定场景路径，烘焙结束后再保存生成的引用。
        EditorSceneManager.SaveScene(scene, GameScenePath);
        BakeNavMesh();

        EnsureFolder("Assets/Scenes");
        EditorSceneManager.SaveScene(scene, GameScenePath);
        Debug.Log("[B1B2Builder] 小和山站双层场景已生成：" + GameScenePath);
    }


    /// <summary>小和山站路线：主线 + 三组楼扶梯（引导线沿踏步爬升到站厅层）+ 电梯引导线。</summary>
    static LevelRouteData[] BuildXiaoheshanRoutes()
    {
        float[] bankZ = new float[] { -26f, 0f, 26f };
        const float zBottomOff = -4.8f;
        const float zTopOff = 5.6f;

        LevelRouteData l1 = new LevelRouteData();
        LevelRouteData l2 = new LevelRouteData();

        l1.mainRoute = new Vector3[] { new Vector3(0f, B1Y, 10f), new Vector3(0f, B1Y, 34f), new Vector3(0f, B1Y, 45.2f) };
        l2.mainRoute = new Vector3[] { new Vector3(0f, B2Y, -38f), new Vector3(0f, B2Y, 40.8f) };

        List<GuidePath> stairUp = new List<GuidePath>();
        List<GuidePath> escUp = new List<GuidePath>();
        List<GuidePath> stairTop = new List<GuidePath>();
        List<GuidePath> escTop = new List<GuidePath>();

        for (int i = 0; i < bankZ.Length; i++)
        {
            float zc = bankZ[i];
            float zb = zc + zBottomOff;
            float zt = zc + zTopOff;
            stairUp.Add(RampGuide(-3.3f, zb, zt, B2Y, B1Y, -38f));
            escUp.Add(RampGuide(3.3f, zb, zt, B2Y, B1Y, -38f));
            stairTop.Add(ExitGuide(-3.3f, B1Y, zt + 1.4f, 45.2f));
            escTop.Add(ExitGuide(3.3f, B1Y, zt + 1.4f, 45.2f));
        }

        l2.stairGuides = stairUp.ToArray();
        l2.escalatorGuides = escUp.ToArray();
        l1.stairGuides = stairTop.ToArray();
        l1.escalatorGuides = escTop.ToArray();

        l2.elevatorGuides = new GuidePath[]
        {
            GuidePathFromPoints(new Vector3(0f, B2Y, -38f), new Vector3(0f, B2Y, 30f), new Vector3(0f, B2Y, 38f), new Vector3(0f, B2Y, 40.8f))
        };
        l1.elevatorGuides = new GuidePath[]
        {
            GuidePathFromPoints(new Vector3(8.3f, B1Y, 31f), new Vector3(6.4f, B1Y, 34.5f), new Vector3(3.2f, B1Y, 38.5f), new Vector3(0f, B1Y, 42.5f), new Vector3(0f, B1Y, 45.2f))
        };

        return new LevelRouteData[] { l1, l2 };
    }

    /// <summary>下层引导：从站台走到楼梯/扶梯口，再沿坡度爬到上层。</summary>
    static GuidePath RampGuide(float x, float zb, float zt, float yLow, float yHigh, float startZ)
    {
        return GuidePathFromPoints(
            new Vector3(0f, yLow, startZ),
            new Vector3(x, yLow, zb - 3f),
            new Vector3(x, yLow, zb),
            new Vector3(x, Mathf.Lerp(yLow, yHigh, 0.25f), Mathf.Lerp(zb, zt, 0.25f)),
            new Vector3(x, Mathf.Lerp(yLow, yHigh, 0.5f), Mathf.Lerp(zb, zt, 0.5f)),
            new Vector3(x, Mathf.Lerp(yLow, yHigh, 0.75f), Mathf.Lerp(zb, zt, 0.75f)),
            new Vector3(x, yHigh, zt),
            new Vector3(x, yHigh, zt + 1.4f));
    }

    /// <summary>上层续接引导：从楼梯/扶梯口走向出口。</summary>
    static GuidePath ExitGuide(float x, float y, float zStart, float zExit)
    {
        return GuidePathFromPoints(
            new Vector3(x, y, zStart),
            new Vector3(x * 0.55f, y, Mathf.Lerp(zStart, zExit, 0.45f)),
            new Vector3(x * 0.2f, y, Mathf.Lerp(zStart, zExit, 0.8f)),
            new Vector3(0f, y, zExit));
    }

    // 将按行进顺序排列的坐标包装成可写入场景的引导路径。
    static GuidePath GuidePathFromPoints(params Vector3[] pts)
    {
        return new GuidePath { points = pts };
    }

    /// <summary>出口：绿色出口地台 + 两根门柱 + 发光标识（dir=-1 表示门朝 -z，+1 表示门朝 +z）。</summary>
    static void CreateExit(Transform parent, string name, float x, float z, float dir, Material exitMat, Material steelMat)
    {
        CreateCube(name + "_Floor", parent, new Vector3(x, B1Y + 0.02f, z), new Vector3(3.4f, 0.05f, 2.2f), exitMat);
        CreateCube(name + "_Pillar_L", parent, new Vector3(x - 2.2f, B1Y + 1.5f, z + dir * 0.8f), new Vector3(0.5f, 3f, 0.5f), steelMat);
        CreateCube(name + "_Pillar_R", parent, new Vector3(x + 2.2f, B1Y + 1.5f, z + dir * 0.8f), new Vector3(0.5f, 3f, 0.5f), steelMat);
        CreateCube(name + "_Sign", parent, new Vector3(x, B1Y + 3.55f, z + dir * 0.8f), new Vector3(4.6f, 0.9f, 0.25f), exitMat);
    }
    // ---------------------------------------------------------------- 楼梯 / 自动扶梯（真实连通 B1 与 B2）

    /// <summary>站厅层地板：按三组楼扶梯开口分块生成（开口上方留 3m 中央走道，其余铺满）。</summary>
    static void BuildConcourseFloor(Transform stationRoot, Material floorMat)
    {
        GameObject root = new GameObject("B1_Floor");
        root.transform.SetParent(stationRoot, false);
        Transform f = root.transform;
        float hx = SlabHalfX;
        float hz = SlabHalfZ;
        float y = B1Y - 0.25f;
        float[] zc = new float[] { -26f, 0f, 26f };
        float prev = -hz;
        // 沿纵向依次填补洞口之间的楼面，洞口区间只铺两侧和中间走道。
        for (int i = 0; i < zc.Length; i++)
        {
            float z0 = zc[i] - 5.0f;
            float z1 = zc[i] + 5.6f;
            if (z0 > prev) CreateFloorSlice(f, floorMat, prev, z0, -hx, hx, y);
            CreateFloorSlice(f, floorMat, z0, z1, -hx, -4.15f, y);
            CreateFloorSlice(f, floorMat, z0, z1, 4.15f, hx, y);
            CreateFloorSlice(f, floorMat, z0, z1, -2.75f, 2.75f, y);
            prev = z1;
        }
        if (prev < hz) CreateFloorSlice(f, floorMat, prev, hz, -hx, hx, y);
        Debug.Log("[B1B2Builder] 站厅层地板已按楼扶梯开口分块生成。");
    }

    // 用区域边界换算地板块的中心与尺寸，跳过过窄或反向的区间。
    static void CreateFloorSlice(Transform parent, Material mat, float z0, float z1, float x0, float x1, float y)
    {
        float sx = x1 - x0;
        float sz = z1 - z0;
        if (sx <= 0.05f || sz <= 0.05f) return;
        CreateCube("FloorSlice", parent, new Vector3((x0 + x1) * 0.5f, y, (z0 + z1) * 0.5f), new Vector3(sx, 0.5f, sz), mat);
    }

    /// <summary>一组楼扶梯：左侧楼梯、右侧自动扶梯，沿 +z 从 B2 升到 B1，含扶手栏板、站厅层洞口护栏与人群避让障碍。</summary>
    static void BuildStairEscalatorBank(Transform root, float zc, Material steelMat, Material barrierMat, Material stepMat, Material glassMat)
    {
        float zBottom = zc - 4.8f;
        float zTop = zc + 5.6f;
        float run = zTop - zBottom;
        float rise = B1Y - B2Y;
        int stepCount = 24;
        float depth = run / stepCount;
        float stepRise = rise / stepCount;
        float midZ = (zBottom + zTop) * 0.5f;
        float midY = (B2Y + B1Y) * 0.5f;
        float slope = Mathf.Atan2(rise, run) * Mathf.Rad2Deg;
        float slopeLen = Mathf.Sqrt(run * run + rise * rise);

        GameObject bankGo = new GameObject("StairBank_" + Mathf.RoundToInt(zc));
        bankGo.transform.SetParent(root, false);
        Transform bt = bankGo.transform;

        // 可见踏步与扶梯表面分别布置，共用上下平台的高度基准。
        // ---- 楼梯（x = -2.2，宽 1.1）
        for (int i = 0; i < stepCount; i++)
        {
            float h = stepRise * (i + 1);
            float z = zBottom + depth * (i + 0.5f);
            CreateCube("StairStep", bt, new Vector3(-3.3f, B2Y + h * 0.5f, z), new Vector3(1.1f, h, depth), stepMat);
        }
        CreateSlopedRail(bt, steelMat, -3.88f, zBottom, zTop, rise, slope, slopeLen, 1.0f);
        CreateSlopedRail(bt, glassMat, -2.72f, zBottom, zTop, rise, slope, slopeLen, 1.0f);

        // ---- 自动扶梯（x = +2.2，宽 1.1）：斜置踏板面 + 台阶纹 + 两侧玻璃栏板 + 端部梳齿板
        GameObject belt = CreateCube("EscalatorBelt", bt, new Vector3(3.3f, midY - 0.1f, midZ), new Vector3(1.1f, 0.22f, slopeLen), steelMat);
        belt.transform.rotation = Quaternion.Euler(-slope, 0f, 0f);
        int nSteps = 18;
        for (int i = 0; i < nSteps; i++)
        {
            float t = (i + 0.5f) / nSteps;
            Vector3 p = new Vector3(3.3f, Mathf.Lerp(B2Y, B1Y, t) + 0.03f, Mathf.Lerp(zBottom, zTop, t));
            GameObject st = CreateCube("EscalatorStep", bt, p, new Vector3(1.06f, 0.06f, run / nSteps * 0.7f), steelMat);
            st.transform.rotation = Quaternion.Euler(-slope, 0f, 0f);
        }
        CreateSlopedRail(bt, glassMat, 3.88f, zBottom, zTop, rise, slope, slopeLen, 1.35f);
        CreateSlopedRail(bt, glassMat, 2.72f, zBottom, zTop, rise, slope, slopeLen, 1.35f);
        GameObject combBottom = CreateCube("EscalatorCombBottom", bt, new Vector3(3.3f, B2Y + 0.015f, zBottom - 0.5f), new Vector3(1.1f, 0.03f, 1.0f), steelMat);
        GameObject combTop = CreateCube("EscalatorCombTop", bt, new Vector3(3.3f, B1Y + 0.01f, zTop - 0.45f), new Vector3(1.1f, 0.02f, 0.9f), steelMat);
        DisableCollider(combBottom);
        DisableCollider(combTop);
        DisableCollider(belt);

        // ---- 站厅层洞口三面护栏（内、外两侧 + 南端），北端为楼梯/扶梯出口
        float hz0 = zc - 5.0f;
        float hz1 = zc + 5.6f;
        CreateFlatRail(bt, steelMat, new Vector3(-4.15f, B1Y, hz0), new Vector3(-4.15f, B1Y, hz1));
        CreateFlatRail(bt, steelMat, new Vector3(-2.75f, B1Y, hz0), new Vector3(-2.75f, B1Y, hz1));
        CreateFlatRail(bt, steelMat, new Vector3(4.15f, B1Y, hz0), new Vector3(4.15f, B1Y, hz1));
        CreateFlatRail(bt, steelMat, new Vector3(2.75f, B1Y, hz0), new Vector3(2.75f, B1Y, hz1));
        CreateFlatRail(bt, steelMat, new Vector3(-4.15f, B1Y, hz0), new Vector3(-2.75f, B1Y, hz0));
        CreateFlatRail(bt, steelMat, new Vector3(2.75f, B1Y, hz0), new Vector3(4.15f, B1Y, hz0));

        // ---- 旧版 NavMesh 运行时避让障碍：让 40 名乘客绕过楼扶梯，不穿模
        CreateNavObstacle(bt, "NavBlock_Stairs", new Vector3(-3.3f, B2Y + 1.2f, midZ), new Vector3(1.3f, 2.4f, run + 0.6f));
        CreateNavObstacle(bt, "NavBlock_Escalator", new Vector3(3.3f, B2Y + 1.2f, midZ), new Vector3(1.3f, 2.4f, run + 0.6f));
    }

    /// <summary>去掉某个构件的碰撞体（只作为可见模型，不挡住行走）。</summary>
    static void DisableCollider(GameObject go)
    {
        if (go == null) return;
        Collider col = go.GetComponent<Collider>();
        if (col != null) UnityEngine.Object.DestroyImmediate(col);
    }

    /// <summary>斜向扶手/玻璃栏板（沿 zBottom→zTop 上升）。</summary>
    static void CreateSlopedRail(Transform parent, Material mat, float x, float zBottom, float zTop, float rise, float slopeDeg, float slopeLen, float height)
    {
        GameObject rail = CreateCube("SlopedRail", parent,
            new Vector3(x, B2Y + rise * 0.5f + height * 0.5f, (zBottom + zTop) * 0.5f),
            new Vector3(0.08f, height * 0.5f, slopeLen * 0.94f), mat);
        rail.transform.rotation = Quaternion.Euler(-slopeDeg, 0f, 0f);
    }

    /// <summary>水平护栏：顶部横杆 + 立柱。</summary>
    static void CreateFlatRail(Transform parent, Material mat, Vector3 from, Vector3 to)
    {
        float len = Vector3.Distance(from, to);
        if (len <= 0.05f) return;
        Vector3 mid = (from + to) * 0.5f;
        bool alongZ = Mathf.Abs(to.z - from.z) >= Mathf.Abs(to.x - from.x);
        Vector3 size = alongZ ? new Vector3(0.07f, 0.07f, len) : new Vector3(len, 0.07f, 0.07f);
        CreateCube("RailTop", parent, mid + Vector3.up * 1.05f, size, mat);
        int posts = Mathf.Max(2, Mathf.RoundToInt(len / 1.6f) + 1);
        for (int i = 0; i < posts; i++)
        {
            float t = posts == 1 ? 0.5f : (float)i / (posts - 1);
            Vector3 p = Vector3.Lerp(from, to, t);
            CreateCube("RailPost", parent, p + Vector3.up * 0.525f, new Vector3(0.06f, 1.05f, 0.06f), mat);
        }
    }

    /// <summary>旧版 NavMesh 运行时避让障碍（carving）。</summary>
    static void CreateNavObstacle(Transform parent, string name, Vector3 center, Vector3 size)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = center;
        UnityEngine.AI.NavMeshObstacle ob = go.AddComponent<UnityEngine.AI.NavMeshObstacle>();
        ob.shape = UnityEngine.AI.NavMeshObstacleShape.Box;
        ob.size = size;
        ob.center = Vector3.zero;
        ob.carving = true;
    }

    // ---------------------------------------------------------------- 工具方法

    // 递归补齐材质等资源所需的父目录。
    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        int index = path.LastIndexOf('/');
        string parent = path.Substring(0, index);
        string name = path.Substring(index + 1);
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, name);
    }

    // 按名称获取或创建材质，并将颜色和纹理平铺参数写入资源。
    static Material MakeMaterial(string name, string texturePath, Color color, float tiling)
    {
        EnsureFolder(MatDir);
        string path = MatDir + "/" + name + ".mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            Shader shader = Shader.Find("Standard");
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.color = color;
        Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
        if (tex != null)
        {
            mat.mainTexture = tex;
            mat.mainTextureScale = new Vector2(tiling, tiling);
        }
        EditorUtility.SetDirty(mat);
        return mat;
    }

    // 为灯具和发光标记建立自发光材质，使其在弱光下仍能辨认。
    static Material MakeEmissiveMaterial(string name, Color color)
    {
        EnsureFolder(MatDir);
        string path = MatDir + "/" + name + ".mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            Shader shader = Shader.Find("Standard");
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.color = color;
        mat.EnableKeyword("_EMISSION");
        mat.SetColor("_EmissionColor", color * 1.6f);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    /// <summary>完全透明的屏障材质：肉眼不可见，但参与 NavMesh 烘焙与物理碰撞。</summary>
    static Material MakeBarrierMaterial()
    {
        EnsureFolder(MatDir);
        string path = MatDir + "/InvisibleBarrier.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(Shader.Find("Standard"));
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.color = new Color(0f, 0f, 0f, 0f);
        mat.SetFloat("_Mode", 3f);
        mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        mat.SetInt("_ZWrite", 0);
        mat.DisableKeyword("_ALPHATEST_ON");
        mat.EnableKeyword("_ALPHABLEND_ON");
        mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        mat.renderQueue = 3000;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    // 按中心坐标和完整尺寸生成盒状构件，统一设置父节点与材质。
    static GameObject CreateCube(string name, Transform parent, Vector3 center, Vector3 size, Material material)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.position = center;
        go.transform.localScale = size;
        Renderer renderer = go.GetComponent<Renderer>();
        if (material != null) renderer.sharedMaterial = material;
        return go;
    }

    // 创建仅承载位置和层级关系的节点，供出口或出生点等逻辑引用。
    static Transform CreateEmpty(string name, Transform parent, Vector3 position)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = position;
        return go.transform;
    }

    // 在给定位置配置点光源的颜色、强度和影响半径。
    static void CreatePointLight(string name, Transform parent, Vector3 position, Color color, float intensity, float range)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = position;
        Light light = go.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = color;
        light.intensity = intensity;
        light.range = range;
        light.shadows = LightShadows.None;
    }

    // 实例化模型时按倍率缩放，保留资源导入时已有的比例。
    static GameObject Spawn(string assetPath, Transform parent, Vector3 position, float yaw, float scale = 1f)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
        if (prefab == null)
        {
            Debug.LogWarning("[B1B2Builder] 缺少模型：" + assetPath);
            return null;
        }
        GameObject go = Object.Instantiate(prefab);
        go.name = prefab.name;
        go.transform.SetParent(parent, false);
        // 1DT 模型根节点自带 100 倍缩放与 (270,0,0) 旋转，这里只在原缩放基础上乘以参数，不能覆盖
        go.transform.localScale = prefab.transform.localScale * scale;
        go.transform.position = position;
        go.transform.Rotate(0f, yaw, 0f, Space.World);
        return go;
    }

    // 允许沿不同轴调整模型比例，适用于站台宽度等非等比尺寸需求。
    static GameObject SpawnScaled(string assetPath, Transform parent, Vector3 position, float yaw, Vector3 scaleFactor)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
        if (prefab == null)
        {
            Debug.LogWarning("[B1B2Builder] 缺少模型：" + assetPath);
            return null;
        }
        GameObject go = Object.Instantiate(prefab);
        go.name = prefab.name;
        go.transform.SetParent(parent, false);
        go.transform.localScale = Vector3.Scale(prefab.transform.localScale, scaleFactor);
        go.transform.position = position;
        go.transform.Rotate(0f, yaw, 0f, Space.World);
        return go;
    }

    /// <summary>半透明玻璃材质（站台屏蔽门、客服中心隔断）。</summary>
    static Material MakeGlassMaterial()
    {
        EnsureFolder(MatDir);
        string path = MatDir + "/Glass.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(Shader.Find("Standard"));
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.color = new Color(0.42f, 0.56f, 0.68f, 0.16f);
        mat.SetFloat("_Mode", 3f);
        mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        mat.SetInt("_ZWrite", 0);
        mat.DisableKeyword("_ALPHATEST_ON");
        mat.EnableKeyword("_ALPHABLEND_ON");
        mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        mat.renderQueue = 3000;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static readonly string[] CharacterNames =
    {
        "male_Casual", "male_LongSleeve", "male_Shirt", "male_Suit",
        "female_Alternative", "female_Casual", "female_Dress", "female_TankTop"
    };

    // 使用固定角色名顺序加载模型，使数组位置与动画资源对应。
    static GameObject[] LoadCharacters()
    {
        GameObject[] result = new GameObject[CharacterNames.Length];
        for (int i = 0; i < CharacterNames.Length; i++)
        {
            result[i] = AssetDatabase.LoadAssetAtPath<GameObject>(CharDir + CharacterNames[i] + ".fbx");
        }
        return result;
    }

    // 按相同的角色名顺序加载动画控制器，供人群管理器逐一分配。
    static RuntimeAnimatorController[] LoadAnimatorControllers()
    {
        string dir = "Assets/EvacuationDemo/Animators/";
        RuntimeAnimatorController[] result = new RuntimeAnimatorController[CharacterNames.Length];
        for (int i = 0; i < CharacterNames.Length; i++)
        {
            result[i] = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(
                dir + CharacterNames[i] + "_Controller.controller");
        }
        return result;
    }

    /// <summary>把整个场景里的静态几何标记为 Navigation Static，供旧版 NavMesh 烘焙使用。</summary>
    static void MarkNavigationStatic(GameObject root)
    {
        if (root == null) return;
        Transform[] all = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < all.Length; i++)
        {
            GameObjectUtility.SetStaticEditorFlags(all[i].gameObject, StaticEditorFlags.NavigationStatic);
            EditorUtility.SetDirty(all[i].gameObject);
        }
    }

    // 调用编辑器内置导航烘焙，失败信息写入控制台以便排查场景几何。
    static void BakeNavMesh()
    {
        try
        {
            UnityEditor.AI.NavMeshBuilder.BuildNavMesh();
            Debug.Log("[B1B2Builder] NavMesh 烘焙完成。");
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[B1B2Builder] NavMesh 烘焙失败：" + e.Message);
        }
    }
}
