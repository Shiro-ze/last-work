using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using System.IO;
using System.Linq;
using System.Collections.Generic;

public static class MetroRelease
{
    const string dir="Assets/EvacuationSim/Resources/Metro/";
    static readonly string[] scenes={"Assets/Scenes/MainMenu.unity","Assets/Scenes/Game_B1B2.unity","Assets/Scenes/Game_Xixi.unity","Assets/Scenes/Game_WestLake.unity"};
    static void CheckClean()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode || Enumerable.Range(0,SceneManager.sceneCount).Any(i=>SceneManager.GetSceneAt(i).isDirty)) throw new System.Exception("Save open scenes first.");
    }
    [MenuItem("Tools/Evacuation/Prepare Release")]
    public static void Prepare()
    {
        CheckClean();
        Directory.CreateDirectory("Logs");
        File.WriteAllText("Logs/MetroPrepare.txt","Begin\n");
        for(int i=0;i<3;i++)
        {
            var imp=AssetImporter.GetAtPath(dir+"Plan"+i+".png") as TextureImporter;
            imp.npotScale=TextureImporterNPOTScale.None;
            imp.textureCompression=TextureImporterCompression.Uncompressed;
            imp.mipmapEnabled=false;
            imp.SaveAndReimport();
        }
        PlayerSettings.bundleVersion="2.2.0";
        LegacyUpgrade.Apply();
        StationScenesBuilder.BuildXiaoheshanStation(true);
        StationScenesBuilder.BuildAll();
        StationInteriors.Apply();
        AssetDatabase.SaveAssets();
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
            var cam=Camera.main;
            cam.fieldOfView=62;
            cam.transform.position+=Vector3.up*.12f;
            foreach(var sign in Object.FindObjectsOfType<FacilitySigns>())if(sign.enabled)sign.PlaceSigns();
            Canvas.ForceUpdateCanvases();
            Shot(cam,"Cover"+(i-1),1440,900);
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
    [MenuItem("Tools/Evacuation/Build Windows")]
    public static void Build()
    {
        CheckClean();
        PlayerSettings.bundleVersion="2.2.0";
        BuildCheck.Verify();
        // Keep the offline classroom build free of Unity Analytics startup events.
        UnityEditor.Analytics.AnalyticsSettings.initializeOnStartup=false;
        UnityEditor.Analytics.AnalyticsSettings.enabled=false;
        AssetDatabase.SaveAssets();
        Directory.CreateDirectory("Builds/Metro220");
        File.WriteAllText("Logs/MetroBuild220.txt","Begin\n");
        var r=BuildPipeline.BuildPlayer(scenes,"Builds/Metro220/Metro.exe",BuildTarget.StandaloneWindows64,BuildOptions.None);
        File.AppendAllText("Logs/MetroBuild220.txt",r.summary.result+" errors="+r.summary.totalErrors+" size="+r.summary.totalSize+"\n");
        if(r.summary.result!=BuildResult.Succeeded)throw new System.Exception(r.summary.result.ToString());
    }
}

