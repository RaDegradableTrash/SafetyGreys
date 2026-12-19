using System;
using System.Reflection;
using PillarsAbove;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
[InitializeOnLoad]
public static class AmbientWorldVisualAudit
{
    const string Active="SafetyGreys.AmbientVisual";
    static float started;
    static int stage;
    static int frames, initialCount;
    static bool crossed;
    static float nextCapture;
    static AmbientWorldVisualAudit(){EditorApplication.update+=Tick;}
    public static void Run(){SessionState.SetBool(Active,true);EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");EditorApplication.EnterPlaymode();}
    static void Tick()
    {
        if(!SessionState.GetBool(Active,false)||!EditorApplication.isPlaying||Time.frameCount<8)return;
        try
        {
            var camera=Camera.main;
            if(stage==0)
            {
                camera.GetComponent<V2OrbitCameraController>().enabled=false;
                var target=new Vector3(0,50,0);
                camera.transform.position=target+Quaternion.Euler(24,42,0)*Vector3.back*480;
                camera.transform.LookAt(target);
                var flock=camera.GetComponent<AmbientBirdFlock>();
                if(flock==null)throw new Exception("Ambient flock not installed");
                UnityEngine.Random.InitState(1937);
                started=Time.time;stage=1;
                var meshes=Resources.Load<GameObject>("AmbientBirds/Seabird").GetComponentsInChildren<MeshFilter>();
                int vertices=0;
                foreach(var mesh in meshes)vertices+=mesh.sharedMesh.vertexCount;
                if(meshes.Length!=3||vertices<1000)throw new Exception("Authored body and feathered wing meshes missing");
            }
            var birds=camera.GetComponent<AmbientBirdFlock>();
            if(stage==1)
            {
                if(birds.ActiveCount==0) {if(Time.time-started>11)throw new Exception("Automatic bird spawn timed out");return;}
                initialCount=birds.ActiveCount;started=Time.time;stage=2;
                Debug.Log("AUTOMATIC BIRD PASS count="+initialCount);
            }
            if(Time.time>=nextCapture && frames<64)
            {
                nextCapture=Time.time+.15f;
                typeof(CameraWaterMotionAudit).GetMethod("Capture",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{camera,"birds-sequence-"+frames.ToString("D2")});
                frames++;
                foreach(var r in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                    if(r.name=="GullBody") {var p=camera.WorldToViewportPoint(r.bounds.center);if(p.z>0 && p.x>.4f && p.x<.6f && p.y>0 && p.y<1)crossed=true;}
            }
            if(Time.time-started<10)return;
            if(birds.CompletedPasses<1 || birds.ActiveCount!=0 || !crossed || birds.PreyDecisions==0 || birds.SwarmDecisions==0 || birds.FollowDecisions==0)
                throw new Exception("Incomplete AFSA crossing or despawn");
            Debug.Log("AMBIENT AUDIT PASSED initial="+initialCount+" frames="+frames+" prey="+birds.PreyDecisions+" swarm="+birds.SwarmDecisions+" follow="+birds.FollowDecisions+" completed="+birds.CompletedPasses+" crossed="+crossed);
            SessionState.SetBool(Active,false);EditorApplication.Exit(0);
        }
        catch(Exception e){Debug.LogException(e);SessionState.SetBool(Active,false);EditorApplication.Exit(1);}
    }
}
