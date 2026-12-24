using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using System.IO;
using System.Linq;
using UnityEngine.AI;
using UnityEditor.SceneManagement;
public static class BuildCheck
{
    public static void Verify(){
        var before=UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if(before.isDirty||EditorApplication.isPlayingOrWillChangePlaymode)throw new System.Exception("Save the scene first.");
        foreach(string n in new[]{"MetroBeacon","MetroFence","ArcLight"})if(!Resources.Load<GameObject>("Metro/"+n))throw new System.Exception("Missing "+n);
        var setup=EditorSceneManager.GetSceneManagerSetup();
        int valid=0;
        try{
            for(int i=0;i<3;i++){
                var loaded=EditorSceneManager.OpenScene("Assets/Scenes/"+GameSettings.SceneNames[i]+".unity");
                var c=Object.FindObjectOfType<CrowdManager>();
                var flow=Object.FindObjectOfType<GameFlowManager>();
                if(!c||!flow||flow.exitPoints.Length!=GameSettings.Codes[i].Length||c.animatorControllers.Length==0||c.animatorControllers.Any(a=>!a))throw new System.Exception("Incomplete "+loaded.name);
                if(!GameObject.Find("StationInteriors_21"))throw new System.Exception("Apply Station Interiors before building "+loaded.name);
                StationLayoutCheck.Verify(_=>{});
                var path=new NavMeshPath();
                foreach(var start in c.spawnPointsB2.Concat(c.spawnPointsB1))
                 foreach(var goal in flow.exitPoints){
                    if(!NavMesh.SamplePosition(start.position,out var a,1.7f,NavMesh.AllAreas)||!NavMesh.SamplePosition(goal.position,out var b,.75f,NavMesh.AllAreas)||
                     !NavMesh.CalculatePath(a.position,b.position,NavMesh.AllAreas,path)||path.status!=NavMeshPathStatus.PathComplete)
                       throw new System.Exception(loaded.name+" "+start.name+" -> "+goal.name);
                    valid++;
                 }
            }
        }finally{EditorSceneManager.RestoreSceneManagerSetup(setup);}
        if(valid!=640)throw new System.Exception("Unexpected route count "+valid);
        Debug.Log("Verified routes "+valid);
    }
    [MenuItem("Tools/Evacuation/Build Android 2.1")]
    public static void Android(){
        if(EditorUserBuildSettings.activeBuildTarget!=BuildTarget.Android)throw new System.Exception("Open an Android build project first.");
        PlayerSettings.bundleVersion="2.2.0";
        PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android,"cn.metro.training.hangzhou");
        PlayerSettings.defaultInterfaceOrientation=UIOrientation.LandscapeLeft;
        PlayerSettings.Android.minSdkVersion=AndroidSdkVersions.AndroidApiLevel24;
        PlayerSettings.Android.targetSdkVersion=(AndroidSdkVersions)34;
        PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android,ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures=AndroidArchitecture.ARM64;
        PlayerSettings.Android.useCustomKeystore=false;
        EditorUserBuildSettings.buildAppBundle=false;
        UnityEditor.Analytics.AnalyticsSettings.initializeOnStartup=false;
        UnityEditor.Analytics.AnalyticsSettings.enabled=false;
        Directory.CreateDirectory("Builds");
        var r=BuildPipeline.BuildPlayer(EditorBuildSettings.scenes.Where(x=>x.enabled).Select(x=>x.path).ToArray(),"Builds/Metro.apk",BuildTarget.Android,BuildOptions.None);
        if(r.summary.result!=BuildResult.Succeeded)throw new System.Exception("Android build "+r.summary.result);
    }
}