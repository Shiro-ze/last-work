using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace EvacuationDemo
{
    /// <summary>
    /// 一键生成可运行的疏散仿真场景：
    /// 复用已拼装好的地铁站场景（Assets/Scenes/MetroStation_Demo.unity），清理预览相机/静态人物，
    /// 再添加仿真管理器、行人根节点、出口标识、警报灯、警报音、多视角相机与中文 HUD。
    /// 菜单：Tools/Evacuation/Build Demo Scene；也可由 MCP 的 execute_code 直接调用。
    /// </summary>
    public static class EvacuationSceneBuilder
    {
        const string SourceScenePath = "Assets/Scenes/MetroStation_Demo.unity";
        const string TargetScenePath = "Assets/Scenes/Evacuation_Demo.unity";
        const string DemoRoot = "Assets/EvacuationDemo";
        const string AnimDir = DemoRoot + "/Animators";
        const string AudioDir = DemoRoot + "/Audio";

        // 菜单与批处理入口共用下方的演示场景构建流程。
        [MenuItem("Tools/Evacuation/Build Demo Scene")]
        public static void BuildDemoSceneFromMenu()
        {
            Build();
        }

        // 提供无界面的静态调用入口，便于批处理调用同一构建方法。
        public static void BuildDemoScene()
        {
            Build();
        }

        // 从源场景另建演示关卡，生成相机、人群管理器、报警设施和控制面板。
        static void Build()
        {
            if (!File.Exists(SourceScenePath))
            {
                Debug.LogError("[EvacBuilder] 缺少源场景: " + SourceScenePath);
                return;
            }

            EnsureFolder(DemoRoot);
            EnsureFolder(AnimDir);
            EnsureFolder(AudioDir);

            // 清理源场景中会与演示相机等对象冲突的根节点。
            Scene scene = EditorSceneManager.OpenScene(SourceScenePath, OpenSceneMode.Single);

            // 1) 清理旧场景里的预览相机与静态人物（含 Animator 的根节点）
            foreach (GameObject root in scene.GetRootGameObjects().ToArray())
            {
                if (root.GetComponentInChildren<Camera>(true) != null ||
                    root.GetComponentInChildren<Animator>(true) != null)
                {
                    Object.DestroyImmediate(root);
                }
            }

            // 2) 环境与灯光
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.55f, 0.58f, 0.62f);
            RenderSettings.fog = false;
            Light sun = Object.FindObjectOfType<Light>();
            if (sun == null)
            {
                GameObject sunGo = new GameObject("Directional Light");
                sun = sunGo.AddComponent<Light>();
                sun.type = LightType.Directional;
                sunGo.transform.rotation = Quaternion.Euler(48f, -32f, 0f);
            }
            sun.intensity = 1.15f;
            sun.color = new Color(1f, 0.96f, 0.9f);

            // 3) 相机 + 多视角导演 + AudioListener
            // 创建统一的演示相机，供总览、站台、跟随和自由视角共用。
            GameObject camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.fieldOfView = 55f;
            cam.farClipPlane = 250f;
            camGo.AddComponent<AudioListener>();
            CameraDirector director = camGo.AddComponent<CameraDirector>();
            director.targetCamera = cam;
            camGo.transform.position = new Vector3(15f, 10f, 18f);
            camGo.transform.LookAt(new Vector3(0f, 1.5f, -8f));

            // 4) 仿真管理器
            // 将管理器与乘客容器分开，重置时可以单独销毁乘客实例。
            GameObject simGo = new GameObject("EvacuationSimulation");
            EvacuationManager manager = simGo.AddComponent<EvacuationManager>();
            GameObject pedRootGo = new GameObject("Pedestrians");
            pedRootGo.transform.SetParent(simGo.transform, false);
            manager.pedestrianRoot = pedRootGo.transform;

            // 5) 出口（险情发生后点亮）
            manager.exitDoors = new Transform[2];
            manager.exitDoors[0] = CreateExit(new Vector3(-5f, 0f, -33.4f), "Exit_L");
            manager.exitDoors[1] = CreateExit(new Vector3(5f, 0f, -33.4f), "Exit_R");

            // 6) 警报灯
            // 分别配置警灯和声源，由演示管理器在触发险情时统一启停。
            GameObject alarmGo = new GameObject("AlarmLight");
            alarmGo.transform.position = new Vector3(0f, 5.2f, -17f);
            Light alarm = alarmGo.AddComponent<Light>();
            alarm.type = LightType.Point;
            alarm.color = new Color(1f, 0.12f, 0.1f);
            alarm.range = 26f;
            alarm.intensity = 0f;
            alarm.enabled = false;
            manager.alarmLight = alarm;

            // 7) 警报音（运行时用脚本合成的 wav 资源）
            AudioClip clip = CreateAlarmClip();
            GameObject audioGo = new GameObject("AlarmAudio");
            AudioSource source = audioGo.AddComponent<AudioSource>();
            source.clip = clip;
            source.loop = true;
            source.playOnAwake = false;
            source.volume = 0.45f;
            source.spatialBlend = 0f;
            manager.alarmSource = source;

            // 8) 行人预制体与动画控制器
            List<GameObject> prefabs = LoadCharacterPrefabs();
            manager.pedestrianPrefabs = prefabs.ToArray();
            manager.pedestrianControllers = BuildControllers(prefabs);

            // 9) HUD
            GameObject hudGo = new GameObject("EvacuationHUD");
            EvacuationHUD hud = hudGo.AddComponent<EvacuationHUD>();
            hud.manager = manager;
            hud.cameraDirector = director;
            director.manager = manager;

            // 10) 加入 Build Settings，便于打包
            List<EditorBuildSettingsScene> buildScenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            // 构建列表仅补充缺少的场景条目，最终场景保存到目标路径。
            if (!buildScenes.Exists(s => s.path == TargetScenePath))
            {
                buildScenes.Add(new EditorBuildSettingsScene(TargetScenePath, true));
                EditorBuildSettings.scenes = buildScenes.ToArray();
            }

            EditorSceneManager.SaveScene(scene, TargetScenePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[EvacBuilder] 场景已生成: " + TargetScenePath + "，行人预制体 " + prefabs.Count + " 个。");
        }

        // 在模拟出口处生成标志物，返回位置引用供管理器统一控制。
        static Transform CreateExit(Vector3 pos, string name)
        {
            GameObject go = new GameObject(name);
            go.transform.position = pos;
            GameObject plate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            plate.name = "ExitMarker";
            plate.transform.SetParent(go.transform, false);
            plate.transform.localPosition = new Vector3(0f, 0.03f, 0f);
            plate.transform.localScale = new Vector3(2.4f, 0.06f, 0.9f);
            Object.DestroyImmediate(plate.GetComponent<Collider>());
            Material mat = new Material(Shader.Find("Standard"));
            mat.color = new Color(0.1f, 0.85f, 0.35f);
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", new Color(0.15f, 1f, 0.4f) * 2f);
            plate.GetComponent<Renderer>().sharedMaterial = mat;
            go.SetActive(false);
            return go.transform;
        }

        // 在角色资源目录按模型类型查找可实例化的乘客。
        static List<GameObject> LoadCharacterPrefabs()
        {
            List<GameObject> list = new List<GameObject>();
            foreach (string guid in AssetDatabase.FindAssets("t:GameObject", new[] { "Assets/ThirdParty/Quaternius_Characters" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab != null) list.Add(prefab);
            }
            list.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            return list;
        }

        // 从各模型的子资源中提取动作片段，按速度参数组合待机、步行与跑步。
        static RuntimeAnimatorController[] BuildControllers(List<GameObject> prefabs)
        {
            List<RuntimeAnimatorController> list = new List<RuntimeAnimatorController>();
            foreach (GameObject prefab in prefabs)
            {
                string path = AssetDatabase.GetAssetPath(prefab);
                AnimationClip idle = null, walk = null, run = null;
                Object[] assets = AssetDatabase.LoadAllAssetsAtPath(path);
                foreach (Object o in assets)
                {
                    AnimationClip c = o as AnimationClip;
                    if (c == null) continue;
                    string n = c.name;
                    if (n.EndsWith("_Idle")) idle = c;
                    else if (n.EndsWith("_Walk")) walk = c;
                    else if (n.EndsWith("_Run")) run = c;
                }
                // 缺少待机片段时尝试复用步行片段，无法建立基础状态则跳过该模型。
                if (idle == null) idle = walk;
                if (idle == null) continue;

                string ctrlName = "Assets/EvacuationDemo/Animators/" + prefab.name + "_Controller.controller";
                AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(ctrlName);
                AnimatorControllerParameter speedParam = new AnimatorControllerParameter
                {
                    name = "Speed",
                    type = AnimatorControllerParameterType.Float,
                    defaultFloat = 0f
                };
                controller.AddParameter(speedParam);

                BlendTree tree = new BlendTree();
                tree.name = prefab.name + "_Locomotion";
                tree.blendType = BlendTreeType.Simple1D;
                tree.blendParameter = "Speed";
                tree.useAutomaticThresholds = false;
                tree.AddChild(idle, 0f);
                if (walk != null) tree.AddChild(walk, 1.4f);
                if (run != null) tree.AddChild(run, 2.6f);

                string treePath = "Assets/EvacuationDemo/Animators/" + prefab.name + "_Locomotion.asset";
                AssetDatabase.CreateAsset(tree, treePath);
                AnimatorState state = controller.layers[0].stateMachine.AddState("Locomotion");
                state.motion = tree;
                AssetDatabase.SaveAssets();
                list.Add(controller);
            }
            return list.ToArray();
        }

        // 首次生成时用正弦波和音量包络合成警报，后续构建复用音频资源。
        static AudioClip CreateAlarmClip()
        {
            string assetPath = "Assets/EvacuationDemo/Audio/alarm_loop.wav";
            if (!File.Exists(assetPath))
            {
                int sampleRate = 44100;
                int seconds = 2;
                int samples = sampleRate * seconds;
                float[] data = new float[samples];
                for (int i = 0; i < samples; i++)
                {
                    float t = (float)i / sampleRate;
                    bool high = (t % 1.0f) > 0.5f;
                    float freq = high ? 920f : 700f;
                    float env = Mathf.Clamp01(Mathf.Min(t % 0.5f, 0.5f - (t % 0.5f)) * 40f);
                    data[i] = Mathf.Sin(2f * Mathf.PI * freq * t) * 0.35f * env;
                }
                WriteWav(assetPath, data, sampleRate);
                AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
            }
            return AssetDatabase.LoadAssetAtPath<AudioClip>(assetPath);
        }

        // 按 WAV 格式写入文件头和采样数据，浮点振幅先限幅再量化为有符号短整数。
        static void WriteWav(string path, float[] data, int sampleRate)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (FileStream fs = new FileStream(path, FileMode.Create))
            using (BinaryWriter bw = new BinaryWriter(fs))
            {
                int dataSize = data.Length * 2;
                bw.Write(new char[] { 'R', 'I', 'F', 'F' });
                bw.Write(36 + dataSize);
                bw.Write(new char[] { 'W', 'A', 'V', 'E' });
                bw.Write(new char[] { 'f', 'm', 't', ' ' });
                bw.Write(16);
                bw.Write((short)1);
                bw.Write((short)1);
                bw.Write(sampleRate);
                bw.Write(sampleRate * 2);
                bw.Write((short)2);
                bw.Write((short)16);
                bw.Write(new char[] { 'd', 'a', 't', 'a' });
                bw.Write(dataSize);
                for (int i = 0; i < data.Length; i++)
                {
                    bw.Write((short)(Mathf.Clamp(data[i], -1f, 1f) * short.MaxValue));
                }
            }
        }

        // 按资源目录层级补齐缺失文件夹。
        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace("\\", "/");
            string leaf = Path.GetFileName(path);
            if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
