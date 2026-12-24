# Android 构建准备　2.3.0

**当前可交付内容为源工程、构建配置与本地依赖。没有 APK，也没有真机测试结果。** 原 Unity 安装目录未添加模块或目录链接。Windows 版可以独立运行。

## 文件位置

| 内容 | 位置与用途 |
| --- | --- |
| [源工程压缩包](杭州地铁疏散仿真_2.3.0_Android源工程.zip) | 包内的 MetroAndroid 为独立工程。包含 Assets、ProjectSettings 和 Packages/manifest.json，保留 .meta 与四个构建场景 |
| [源工程 SHA-256](杭州地铁疏散仿真_2.3.0_Android源工程.sha256) | 校验下载或拷贝后的压缩包 |
| [模块检查](模块检查.json) | 依赖来源、文件长度与校验值。路径从 last work 起算 |
| [本地 AndroidPlayer](../../work/Release2/AndroidTools/Unity/Editor/Data/PlaybackEngines/AndroidPlayer/) | 解出的 Android 模块、SDK、NDK 与 OpenJDK，保留在工程目录内 |
| [原始依赖下载](../../work/Release2/AndroidTools/) | Unity Android Support 安装文件及 7 个依赖压缩包，采用本机已有 7-Zip 解压 |

源码包可单独拷贝。Unity 编辑器、Android 模块二进制、Library、Gradle 缓存与个人授权信息均未打入源码包。包内采用 Unity 内置模块和 UGUI，去掉开发机的 MCP 依赖。首次打开需要重新导入资源，可能还需要下载包或 Gradle 依赖。当前核验覆盖压缩包完整性、场景清单和源资源逐文件比对，尚未用干净的 Android 环境重新编译。

## 已准备配置

| 项目 | 数值 |
| --- | --- |
| 工程版本 | Unity 2022.3.53f1c1，应用版本 2.3.0 |
| 目标 | Android ARM64，IL2CPP，横屏，最低 API 24，目标 API 34 |
| 工具 | SDK Platform 34、Build Tools 34.0.0、Platform Tools、Command-line Tools 6.0、NDK 23.1.7779620、OpenJDK 11.0.14.1 |
| 程序包名 | cn.metro.training.hangzhou |
| 入口及场景 | MainMenu、Game_B1B2、Game_Xixi、Game_WestLake |
| 构建方法 | Assets/EvacuationSim/Editor/BuildCheck.cs 中的 BuildCheck.Android |
| 预期产物 | 独立源工程下的 Builds/Metro.apk，采用测试签名，未配置上架用密钥 |

## 后续构建流程

待有已授权、能识别 Android Build Support 的匹配版本 Unity 后再执行。仅有 SDK、NDK、JDK 路径无法让缺少 Android 平台支持的编辑器切换平台。工程内的临时编辑器副本此前未能完成启动，请勿用该副本打包。

1. 在 D 盘工程目录下另建工作文件夹，解压源工程。用可用的 Unity 打开独立的 MetroAndroid，保留现有 Windows 工程不变。建议为新工程使用短路径。
2. 在该构建环境确认 Android 模块可用，检查外部工具中的 SDK、NDK 和 JDK 路径。需要时可对照上面的本地 AndroidPlayer 目录。将 Gradle、Android 用户目录及临时工作目录放在 D 盘工程内。
3. 在 File → Build Settings 切换到 Android，等待脚本及资源导入完成。确认四个场景启用且 MainMenu 在首位。选择 Tools → Evacuation → Build Android 2.1。该菜单会应用表中配置，生成测试 APK。
4. 以 Unity 返回构建成功、实际生成的文件和安装后验证为准。应在 ARM64 真机测试冷启动、中文字体、刘海屏与横屏安全区、摇杆和相机同时触控、后台恢复、三站七情境、切层热图、低画质、导出和重复进入。数据目标为应用 persistentDataPath 下的 Logs，结算页提供保存位置。记录机型、系统、帧时间、发热和耗电后再判断是否适合现场演示。

## 关于 H0007

[Thales 的 Sentinel 支持资料](https://supportportal.thalesgroup.com/csm/?id=kb_article_view&sysparm_article=KB0017875)将该提示归入找不到所需授权密钥的情况。临时编辑器启动异常与该弹窗出现的时间相近，缺少可以确认弹窗归属的日志。未对原编辑器、授权服务或许可证作更改。
