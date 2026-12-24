using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using System.IO;
using System.Linq;
using System.Collections.Generic;

// 正式版准备与发布入口，负责场景重建、导航核对、封面生成和 Windows 打包。
public static class MetroRelease
{
    const string dir="Assets/EvacuationSim/Resources/Metro/";
    // 首项为启动菜单，随后三项与车站设置中的索引顺序对应。
    static readonly string[] scenes={"Assets/Scenes/MainMenu.unity","Assets/Scenes/Game_B1B2.unity","Assets/Scenes/Game_Xixi.unity","Assets/Scenes/Game_WestLake.unity"};
    // 批量切换前检查全部已加载场景，避免丢失尚未保存的编辑内容。
    static void CheckClean()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode || Enumerable.Range(0,SceneManager.sceneCount).Any(i=>SceneManager.GetSceneAt(i).isDirty)) throw new System.Exception("Save open scenes first.");
    }
    // 按顺序准备平面图、重建车站并生成供菜单和图册读取的图片。
    [MenuItem("Tools/Evacuation/Prepare Release")]
    public static void Prepare()
    {
        CheckClean();
        Directory.CreateDirectory("Logs");
        File.WriteAllText("Logs/MetroPrepare.txt","Begin\n");
        // 平面图保持原始宽高且关闭压缩，便于在图册中放大查看标注。
        for(int i=0;i<3;i++)
        {
            var imp=AssetImporter.GetAtPath(dir+"Plan"+i+".png") as TextureImporter;
            imp.npotScale=TextureImporterNPOTScale.None;
            imp.textureCompression=TextureImporterCompression.Uncompressed;
            imp.mipmapEnabled=false;
            imp.SaveAndReimport();
        }
        PlayerSettings.bundleVersion="2.3.0";
        // 先升级旧演示并重建主体结构，再应用依赖这些结构的内饰。
        LegacyUpgrade.Apply();
        StationScenesBuilder.BuildXiaoheshanStation(true);
        StationScenesBuilder.BuildAll();
        StationInteriors.Apply();
        AssetDatabase.SaveAssets();
        // 每站先验证设施布局，再按出口汇总可达的出生点数量。
        for (int i=1;i<=3;i++)
        {
            var scene=EditorSceneManager.OpenScene(scenes[i]);
            StationLayoutCheck.Verify(_=>{});
            var f=Object.FindObjectOfType<GameFlowManager>();
            var crowd=f.crowd;
            var path=new NavMeshPath();
            var report=new List<string>();
            foreach(var ex in f.exitPoints)
            {
                int ok=0;
                foreach(var p in crowd.spawnPointsB2.Concat(crowd.spawnPointsB1))
                    if(NavMesh.SamplePosition(p.position,out var start,1.7f,NavMesh.AllAreas)&&NavMesh.SamplePosition(ex.position,out var end,1f,NavMesh.AllAreas)&&NavMesh.CalculatePath(start.position,end.position,NavMesh.AllAreas,path)&&path.status==NavMeshPathStatus.PathComplete)ok++;
                report.Add(ex.name+"="+ok);
            }
            foreach(string model in new[]{"Pavilion","MetroSeat","Linear"})
            {
                var m=GameObject.Find(model);
                if(m) report.Add(model+":"+m.GetComponentInChildren<Renderer>().bounds.size);
            }
            File.AppendAllText("Logs/MetroPrepare.txt",scene.name+" "+string.Join(" ",report)+"\n");
            // 强制更新世界标牌后再渲染，避免封面缺少方向与站名信息。
            var cam=Camera.main;
            cam.fieldOfView=62;
            cam.transform.position+=Vector3.up*.12f;
            foreach(var sign in Object.FindObjectsOfType<FacilitySigns>())if(sign.enabled)sign.PlaceSigns();
            Canvas.ForceUpdateCanvases();
            Shot(cam,"Cover"+(i-1),1440,900);
            // 在首站使用固定机位补拍站台门、闸机和出口图例。
            if(i==1)
            {
                cam.transform.position=new Vector3(-3.55f,-2.86f,-31);
                cam.transform.rotation=Quaternion.Euler(0,-54,0);
                Shot(cam,"Door",900,500);
                cam.transform.position=new Vector3(4.6f,1.63f,15);
                cam.transform.rotation=Quaternion.Euler(4,9,0);
                Shot(cam,"Gate",900,500);
                cam.transform.position=new Vector3(-.8f,6.8f,-47);
                cam.transform.rotation=Quaternion.Euler(-4,2,0);
                Shot(cam,"Exit",900,500);
            }
        }
        EditorSceneManager.OpenScene(scenes[0]);
        AssetDatabase.Refresh();
        StationInteriors.RefreshCovers();
        File.AppendAllText("Logs/MetroPrepare.txt","Complete\n");
    }
    // 使用指定宽高临时渲染到纹理，写出图片后恢复原渲染目标。
    static void Shot(Camera c,string n,int w,int h)
    {
        var rt=RenderTexture.GetTemporary(w,h,24);
        var old=RenderTexture.active;
        c.targetTexture=rt; c.aspect=(float)w/h;
        c.Render();RenderTexture.active=rt;
        var tex=new Texture2D(w,h,TextureFormat.RGB24,false);
        tex.ReadPixels(new Rect(0,0,w,h),0,0);
        tex.Apply();
        File.WriteAllBytes(dir+n+".jpg",tex.EncodeToJPG(94));
        Object.DestroyImmediate(tex); c.targetTexture=null; RenderTexture.active=old;RenderTexture.ReleaseTemporary(rt);
    }
    // Windows 构建会先执行完整的资源和路径验证。
    [MenuItem("Tools/Evacuation/Build Windows")]
    public static void Build()
    {
        CheckClean();
        PlayerSettings.bundleVersion="2.3.0";
        BuildCheck.Verify();
        // Keep the offline classroom build free of Unity Analytics startup events.
        UnityEditor.Analytics.AnalyticsSettings.initializeOnStartup=false;
        UnityEditor.Analytics.AnalyticsSettings.enabled=false;
        AssetDatabase.SaveAssets();
        // 把构建结果、错误数量和体积写入发布日志，失败时中断调用方。
        Directory.CreateDirectory("Builds/Metro230");
        File.WriteAllText("Logs/MetroBuild230.txt","Begin\n");
        var r=BuildPipeline.BuildPlayer(scenes,"Builds/Metro230/Metro.exe",BuildTarget.StandaloneWindows64,BuildOptions.None);
        File.AppendAllText("Logs/MetroBuild230.txt",r.summary.result+" errors="+r.summary.totalErrors+" size="+r.summary.totalSize+"\n");
        if(r.summary.result!=BuildResult.Succeeded)throw new System.Exception(r.summary.result.ToString());
    }
}

