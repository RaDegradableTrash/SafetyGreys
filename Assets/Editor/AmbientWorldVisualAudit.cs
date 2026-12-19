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
    const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
    static float started, duration, nextCapture;
    static int stage, frames;
    static float maximumSpeed;
    static AmbientWorldVisualAudit(){EditorApplication.update+=Tick;}
    public static void Run(){SessionState.SetBool(Active,true);EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");EditorApplication.EnterPlaymode();}
    static void Tick()
    {
        if(!SessionState.GetBool(Active,false)||!EditorApplication.isPlaying||Time.frameCount<8)return;
        try
        {
            var camera=Camera.main;
            var birds=UnityEngine.Object.FindAnyObjectByType<AmbientBirdFlock>();
            if(stage==0)
            {
                camera.GetComponent<V2OrbitCameraController>().enabled=false;
                var target=new Vector3(0,85,0);
                camera.transform.position=target+Quaternion.Euler(24,42,0)*Vector3.back*480;
                camera.transform.LookAt(target);
                if(birds==null||birds.GetComponent<Camera>()!=null)throw new Exception("World flock is not independent of camera");
                Time.timeScale=3; // Accelerate the long world crossing in this isolated audit only.
                var meshes=Resources.Load<GameObject>("AmbientBirds/Seabird").GetComponentsInChildren<MeshFilter>();
                int vertices=0;
                foreach(var mesh in meshes)
                {
                    vertices+=mesh.sharedMesh.vertexCount;
                    var size=mesh.sharedMesh.bounds.size;
                    if(Mathf.Min(size.x,size.y,size.z)>.001f)throw new Exception("Bird mesh has unwanted volume");
                }
                if(meshes.Length!=3||vertices>100)throw new Exception("Planar gull silhouette fixture");
                // Same random seed, different camera transforms: identical world routes.
                var second=new GameObject("Bird world audit").AddComponent<AmbientBirdFlock>();
                UnityEngine.Random.InitState(1937);birds.BeginPass();
                var start=(Vector3)typeof(AmbientBirdFlock).GetField("start",Private).GetValue(birds);
                var end=(Vector3)typeof(AmbientBirdFlock).GetField("end",Private).GetValue(birds);
                camera.transform.position+=Vector3.one*200;camera.transform.rotation=Quaternion.Euler(75,170,0);
                UnityEngine.Random.InitState(1937);second.BeginPass();
                if(start!=(Vector3)typeof(AmbientBirdFlock).GetField("start",Private).GetValue(second)||end!=(Vector3)typeof(AmbientBirdFlock).GetField("end",Private).GetValue(second))throw new Exception("Bird route follows camera");
                UnityEngine.Object.Destroy(second.gameObject);
                camera.transform.position=target+Quaternion.Euler(24,42,0)*Vector3.back*480;camera.transform.LookAt(target);
                duration=(float)typeof(AmbientBirdFlock).GetField("duration",Private).GetValue(birds);
                if(Mathf.Abs(Vector3.Distance(start,end)/duration-6)> .001f)throw new Exception("World cruising speed");
                started=Time.time;stage=1;
            }
            foreach(var bird in (Array)typeof(AmbientBirdFlock).GetField("birds",Private).GetValue(birds))
                if(bird!=null)maximumSpeed=Mathf.Max(maximumSpeed,((Vector3)bird.GetType().GetField("Velocity").GetValue(bird)).magnitude);
            if(maximumSpeed>7.01f)throw new Exception("World flock accelerated beyond slow-flight limit");
            if(Time.time>=nextCapture && frames<16)
            {
                nextCapture=Time.time+duration/15;
                typeof(CameraWaterMotionAudit).GetMethod("Capture",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{camera,"world-birds-"+frames.ToString("D2")});frames++;
            }
            if(Time.time-started<duration+2)return;
            if(birds.CompletedPasses<1||birds.ActiveCount!=0||birds.PreyDecisions==0||birds.SwarmDecisions==0||birds.FollowDecisions==0)throw new Exception("Incomplete AFSA world pass");
            Debug.Log("WORLD BIRD AUDIT PASSED duration="+duration+" cruise=6 m/s maxSpeed="+maximumSpeed+" cameraIndependent=True planar=True prey="+birds.PreyDecisions+" swarm="+birds.SwarmDecisions+" follow="+birds.FollowDecisions);
            SessionState.SetBool(Active,false);EditorApplication.Exit(0);
        }
        catch(Exception e){Debug.LogException(e);SessionState.SetBool(Active,false);EditorApplication.Exit(1);}
    }
}
