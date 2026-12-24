using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

// Runs only with an explicit player argument. Participant settings and data stay separate.
public class StudyRunner : MonoBehaviour
{
    string mode,dir;
    int problems;
    float rate;
    readonly List<int[]> jobs=new List<int[]>();
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Install(){
        if(Application.isEditor)return;
        var args=System.Environment.GetCommandLineArgs();
        int i=System.Array.IndexOf(args,"-metroStudy");if(i<0||i+1>=args.Length)return;
        string m=args[i+1];
        if(!new[]{"matrix","paired","diagnosis","walk","quick","boundary"}.Contains(m))return;
        GameSettings.SetTesting(true);Application.runInBackground=true;
        var go=new GameObject("Study");DontDestroyOnLoad(go);
        var r=go.AddComponent<StudyRunner>();r.mode=m;
        r.dir=Path.Combine(GameSettings.DirectoryPath,m+"_"+System.DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff"));
        GameSettings.BatchFolder=r.dir;
        Directory.CreateDirectory(r.dir);
        r.rate=m=="walk"||m=="paired"||m=="diagnosis"?1:3;
    }
    void Report(string msg){File.AppendAllText(Path.Combine(dir,"study.txt"),msg+"\n");}
    void Queue(int station,int scenario,int count,int exit,int seed=42,int policy=0,int spread=0){
        jobs.Add(new[]{station,scenario,count,exit,seed,policy,spread});
    }
    void Plan(){
        if(mode=="matrix")for(int i=0;i<3;i++)for(int j=0;j<7;j++)Queue(i,j,20,-1,42,j%2,j%2);
        if(mode=="paired")for(int i=0;i<10;i++)for(int j=0;j<2;j++)Queue(1,0,80,(i+j)%2==0?-1:1,42+i);
        if(mode=="diagnosis")for(int z=0;z<2;z++)for(int p=0;p<2;p++)for(int s=0;s<2;s++)Queue(2,0,40,-1,42,p,s+2*z);
        if(mode=="walk")for(int i=0;i<3;i++)Queue(i,0,10,-1);
        if(mode=="quick"){Queue(0,0,40,-1);Queue(1,2,80,1);Queue(2,5,80,-1,42,1,1);}
        if(mode=="boundary"){Queue(0,0,10,1);Queue(1,1,80,-1,999,1,1);Queue(2,2,80,1,1,1,1);}
    }
    IEnumerator Start(){
        Plan();yield return null;Report(mode+" v"+Application.version+" x"+rate+" "+jobs.Count);
        foreach(int[] j in jobs){
            GameSettings.Preset(-1);
            GameSettings.StationIndex=j[0];GameSettings.Scenario=j[1];GameSettings.Count=j[2];GameSettings.Exit=j[3];
            GameSettings.Seed=j[4];GameSettings.Balanced=j[5]>0;GameSettings.Spread=j[6]%2==1;GameSettings.Baseline=j[6]>=2;
            GameSettings.Manual=true;GameSettings.Observer=mode!="walk";GameSettings.Trace=true;
            if(mode=="boundary"&&j[0]==1){GameSettings.Toggle(0);GameSettings.Toggle(2);GameSettings.Toggle(4);}
            Report("RUN "+string.Join(" ",j)+" "+GameSettings.OpenExits);
            yield return SceneManager.LoadSceneAsync(GameSettings.SceneName);
            yield return null;yield return null;
            var f=FindObjectOfType<GameFlowManager>();var c=f.crowd;
            c.Trigger();var quiz=c.GetComponent<IncidentExercise>();quiz.Respond(quiz.CorrectFirst);quiz.Release();
            Time.timeScale=rate;
            if(mode!="walk"){Application.targetFrameRate=-1;QualitySettings.vSyncCount=0;Time.captureDeltaTime=1f/60;}
            var env=f.GetComponent<StationEnvironment>();
            if(j[1]!=1&&j[1]!=6&&!GameSettings.Baseline&&!env.Restricted){problems++;Report("FAIL no zone");}
            if(mode=="walk"){Time.timeScale=1;yield return Walk(f);}
            else{
                while(!f.IsFinished&&c.Seconds<RoutePolicy.Limit+1)yield return null;
            }
            if(!f.IsFinished)f.EndObservation();
            bool pass=c.TotalCrowd==GameSettings.Count&&ExperimentLog.Written&&
                (mode=="walk"?f.UsedExit>=0:c.RemainingCrowd==0)&&c.ArrivalExits.All(GameSettings.IsOpen);
            if(!pass)problems++;
            Report((pass?"OK ":"FAIL ")+ExperimentLog.LastStem+" "+ExperimentLog.Reason+" "+c.EvacuatedCrowd+"/"+c.TotalCrowd+" "+c.Seconds);
            yield return null;
        }
        Report("DONE failures="+problems);Application.Quit(problems);
    }
    // Follow the moving blue guide with the same CharacterController as a user.
    IEnumerator Walk(GameFlowManager f){
        var player=f.player;player.touchMode=true;var last=player.transform.position;
        float stagnant=0;
        var route=GameObject.Find("EscapeRouteLine").GetComponent<LineRenderer>();
        while(!f.IsFinished&&f.crowd.Seconds<150){
            Vector3 p=player.transform.position;
            if((last-p).sqrMagnitude>.12f){last=p;stagnant=0;}else stagnant+=Time.deltaTime;
            if(stagnant>7){Report("BLOCKED "+p);break;}
            Vector3 look=Vector3.zero;
            int nearest=0;float d=999;
            for(int k=0;k<route.positionCount;k++){var delta=route.GetPosition(k)-p;if(delta.sqrMagnitude<d){d=delta.sqrMagnitude;nearest=k;}}
            for(int k=nearest;k<route.positionCount;k++){
                look=route.GetPosition(k)-p;look.y=0;if(look.magnitude>.63f)break;
            }
            var dir=player.transform.InverseTransformDirection(look.normalized);
            player.virtualMove=new Vector2(dir.x,dir.z)*.55f;
            if(stagnant>1)player.virtualMove+=new Vector2(Mathf.Sin(stagnant*4),0)*.45f;
            yield return null;
        }
        player.virtualMove=Vector2.zero;
    }
}