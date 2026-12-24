# 疏散仿真 Demo 使用说明

> 面向毕业设计《基于 Unity 的八维通地铁人流疏散模拟软件设计与实现》的第一版可运行原型。
> 场景：`Assets/Scenes/Evacuation_Demo.unity`

## 1. 运行方式

1. 用 Unity 2022.3.53f1c1 打开工程 `D:\unity\111\last work`。
2. 在 Project 窗口打开 `Assets/Scenes/Evacuation_Demo.unity`。
3. 点击编辑器顶部的 **Play** 按钮即可运行。
   - 场景已加入 Build Settings，后续可直接 Build 出 PC 版。

> 运行本场景不需要启动 MCP 服务；MCP for Unity 插件只用于开发期让 AI 辅助操作编辑器。

## 2. 操作说明

| 操作 | 方式 |
| --- | --- |
| 触发险情（开始疏散） | 屏幕左上角按钮「触 发 险 情」或 **F1** |
| 重置仿真 | 按钮「重 置 仿 真」或 **F2** |
| 切换视角 | 按钮「切换视角」或 **F3**（总览 → 站台 → 跟随 → 自由） |
| 调整仿真倍速 | 按钮「倍速」或 **F4**（1x → 2x → 4x） |
| 自由视角移动 | **WASD** 前后左右，**右键拖动**转向，**滚轮**前后推拉 |

界面左上方面板实时显示：仿真状态、总人数/已疏散/剩余、疏散用时、站台密度、站厅密度、拥堵点位与峰值人数。

## 3. 演示流程（初始化 → 险情触发 → 人流推演 → 仿真结束）

1. **初始化**：场景启动后自动在站台/站厅生成 40 名乘客（8 个不同人物模型轮换，随机位置/朝向），状态为「初始化完成」。
2. **险情触发**：点「触发险情」后，站厅警报灯变红并闪烁、播放警报音、两处出口标识点亮；乘客在 0.6–2.2 秒随机延迟后由步行转为奔跑。
3. **人流推演**：乘客按「站台 → 楼扶梯口 → 站厅 → 闸机 → 出口」的动线向两个出口移动，彼此之间有避让（分离力）；HUD 实时统计各区域人数密度、2m 网格拥堵峰值。
4. **仿真结束**：全部人员到达出口后状态变为「仿真结束」，弹出汇总面板（总人数、疏散用时），并把结果写入
   `D:\unity\111\last work\Logs\evacuation_result.json`。

一次实测结果（1x 速度、40 人）：

```json
{"project":"last work","agentCount":40,"evacuated":40,"evacuationTime":18.65,"speedMultiplier":1.00,"finishedAt":"2026-11-22 22:30:13"}
```

## 4. 可调参数

选中场景中的 `EvacuationSimulation` 物体，在 **EvacuationManager** 组件上可修改：

| 参数 | 含义 | 默认 |
| --- | --- | --- |
| Agent Count | 生成乘客数量 | 40 |
| Walk Speed | 步行速度（m/s） | 1.4 |
| Run Speed | 奔跑速度（m/s） | 2.6 |
| Run Delay Min/Max | 险情后开始奔跑的随机延迟（秒） | 0.6 / 2.2 |
| Platform Center / Size | 站台统计区域（中心、长宽） | (0,0,0) / 3×24 |
| Hall Center / Size | 站厅统计区域 | (0,0,-17) / 24×8 |

修改后直接 Play 即可生效。行人动线在 `EvacuationManager.BuildRoute()` 中定义。

## 5. 场景与脚本结构

```
Assets/
  Scenes/
    Evacuation_Demo.unity        # 可运行疏散仿真场景（本说明对应场景）
    MetroStation_Demo.unity      # 素材阶段拼装的地铁站展示场景（构建器源场景）
    MetroStation_CC0_Preview.unity # CC0 整站外观预览场景
  EvacuationDemo/
    Scripts/
      EvacuationManager.cs       # 仿真主控（状态机/生成/动线/统计/结果输出）
      PedestrianAgent.cs         # 单个行人（沿动线移动 + 避让 + 动画）
      CameraDirector.cs          # 多视角相机（总览/站台/跟随/自由）
      EvacuationHUD.cs           # 中文 HUD 与快捷键
    Editor/
      EvacuationSceneBuilder.cs  # 一键重建场景：Tools/Evacuation/Build Demo Scene
    Animators/                   # 8 个动画控制器 + 8 个一维混合树（Idle/Walk/Run）
    Audio/alarm_loop.wav         # 脚本合成的警报音
Assets/ThirdParty/               # 本 Demo 使用的全部外部素材（来源与授权见 Docs/素材清单与授权.md）
Docs/
  素材清单与授权.md               # 素材来源、许可、尺寸与工程经验
  疏散仿真Demo使用说明.md         # 本文件
  screenshots/                   # 展示截图 01–07
Logs/evacuation_result.json      # 每次仿真结束写入的结果
```

## 6. 重建 / 调整场景

- 若想从展示场景重新生成仿真场景：菜单 **Tools → Evacuation → Build Demo Scene**。
  注意：该操作会以 `MetroStation_Demo.unity` 为底重新生成 `Evacuation_Demo.unity`，场景内的手工改动会被覆盖。
- 想替换车站模型/调整布局：先修改 `MetroStation_Demo.unity`，再执行上面的菜单重建。

## 7. 当前限制与下一步建议

- 行人目前沿**固定节点动线**行走并带有相互避让，尚未使用 NavMesh 寻路（可在后续版本安装 AI Navigation 后替换 `PedestrianAgent` 的移动逻辑）。
- 车站为 1DesignTool 低模模块 + CC0 整站参考拼装，**不是杭州地铁真实车站**；毕业设计要求「实地调研 ≥3 处杭州代表性地铁站并按真实图纸尺寸还原」，这是最重要的缺口。
- 1DT 模型暂无贴图（调色板纯色），后续需按真实材质换贴图（已下载 ambientCG 5 套 PBR 贴图备用）。
- 密度为区域平均密度、拥堵为 2m 网格峰值，属初步指标；正式版可改为「人均占地面积 / 局部速度衰减」等更科学的量化方式，并给出规范依据。
- 尚未实现：知识索引图文检索模块、配音/BGM、UI 图标与正式界面、移动端适配。
