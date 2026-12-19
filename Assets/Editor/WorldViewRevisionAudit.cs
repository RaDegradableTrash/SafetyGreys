using System;
using System.IO;
using System.Linq;
using System.Reflection;
using PillarsAbove;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
[InitializeOnLoad]
public static class WorldViewRevisionAudit
{
    const string Active="SafetyGreys.WorldViewRevision";
    const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
    static WorldViewRevisionAudit(){EditorApplication.update+=Tick;}
    public static void Run(){SessionState.SetBool(Active,true);EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");EditorApplication.EnterPlaymode();}
    static void Require(bool condition,string message){if(!condition)throw new Exception(message);}
    static void Set(object target,string field,object value){target.GetType().GetField(field,Private).SetValue(target,value);}
    static void Tick()
    {
        if(!SessionState.GetBool(Active,false)||!EditorApplication.isPlaying||Time.frameCount<8)return;
        SessionState.SetBool(Active,false);
        try
        {
            var camera=Camera.main;var control=camera.GetComponent<V2OrbitCameraController>();control.enabled=false;
            var world=UnityEngine.Object.FindAnyObjectByType<PillarGridGenerator>();
            var cycle=UnityEngine.Object.FindAnyObjectByType<DayNightSkyboxController>();cycle.autoAdvance=false;cycle.enabled=false;
            var apply=typeof(DayNightSkyboxController).GetMethod("ApplyCycle",Private);
            Action<float> phase=t=>{cycle.timeOfDay=t;apply.Invoke(cycle,new object[]{0f,false});};
            var move=control.GetType().GetMethod("MoveKeyboard",Private);
            Set(control,"orbitYaw",0f);Set(control,"orbitDistance",480f);Set(control,"planarVelocity",Vector2.zero);Set(control,"planarAcceleration",Vector2.zero);
            for(int i=0;i<120;i++)move.Invoke(control,new object[]{Vector2.up,0f,false,1f/60});
            var steady=(Vector2)control.GetType().GetField("planarVelocity",Private).GetValue(control);
            Require(Mathf.Abs(steady.magnitude-390)<1,"WASD cruise speed is doubled");
            for(int i=0;i<120;i++)move.Invoke(control,new object[]{Vector2.zero,0f,false,1f/60});
            var stopped=(Vector2)control.GetType().GetField("planarVelocity",Private).GetValue(control);
            Require(stopped.magnitude<.01f,"Smooth WASD release comes to rest");
            Set(control,"orbitDistance",480f);Set(control,"zoomTarget",480f);Set(control,"zoomVelocity",0f);
            var zoom=control.GetType().GetMethod("SmoothZoom",Private);zoom.Invoke(control,new object[]{1f,1f/60});
            var first=(float)control.GetType().GetField("orbitDistance",Private).GetValue(control);
            var target=(float)control.GetType().GetField("zoomTarget",Private).GetValue(control);
            Require(first<480 && first>target+10,"Scroll starts smoothly without snapping");
            for(int i=0;i<120;i++)zoom.Invoke(control,new object[]{0f,1f/60});
            Require(Mathf.Abs((float)control.GetType().GetField("orbitDistance",Private).GetValue(control)-target)<.01f,"Scroll converges to requested distance");
            var water=world.GetComponent<WaterGridGenerator>().GetComponentsInChildren<MeshRenderer>().First(r=>r.sharedMaterial!=null && r.sharedMaterial.shader.name=="PillarsAbove/OceanFoam").sharedMaterial;
            var probe=typeof(CameraWaterMotionAudit).GetMethod("Probe",BindingFlags.Static|BindingFlags.NonPublic);
            const string expression="float body,tower;float3 q;float d=SeaCloudDensity(float3(xz.x*8,120+i.uv.y*500,xz.y*8),body,tower,q);return float4(d,body,tower,1);";
            var a=(Color[])probe.Invoke(null,new object[]{"PillarsAboveOceanFoam.shader",expression,water,0f});
            camera.transform.SetPositionAndRotation(new Vector3(1234,700,-321),Quaternion.Euler(72,148,0));
            var b=(Color[])probe.Invoke(null,new object[]{"PillarsAboveOceanFoam.shader",expression,water,500f});
            float cloudError=0;for(int i=0;i<a.Length;i++)cloudError=Mathf.Max(cloudError,Mathf.Abs(a[i].r-b[i].r),Mathf.Abs(a[i].g-b[i].g),Mathf.Abs(a[i].b-b[i].b));
            Require(cloudError<.000001f && a.Max(c=>c.r)>.001f,"Cloud density is fixed across camera and time");
            var rt=new RenderTexture(512,320,24);rt.Create();var texture=new Texture2D(512,320,TextureFormat.RGB24,false);
            camera.aspect=1.6f;
            Action<string> capture=name=>{
                camera.targetTexture=rt;camera.Render();RenderTexture.active=rt;texture.ReadPixels(new Rect(0,0,512,320),0,0);texture.Apply();camera.targetTexture=null;RenderTexture.active=null;
                if(name!=null)File.WriteAllBytes(Path.Combine(Path.GetTempPath(),"SafetyGreys-revision-"+name+".png"),texture.EncodeToPNG());
            };
            var viewTarget=new Vector3(0,60,0);camera.transform.position=viewTarget+Quaternion.Euler(24,42,0)*Vector3.back*480;camera.transform.LookAt(viewTarget);
            var waterRenderers=UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).Where(r=>r.sharedMaterial!=null && r.sharedMaterial.shader.name=="PillarsAbove/OceanFoam").ToArray();
            foreach(var renderer in waterRenderers)renderer.enabled=false;
            camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;
            phase(.5f);capture(null);var mask=texture.GetPixels32().Select((c,i)=>new{c,i}).Where(v=>v.c.r+v.c.g+v.c.b>30 && v.i%7==0).Select(v=>v.i).ToArray();
            Require(mask.Length>100,"Island colour continuity fixture visible");
            Vector3 previous=Vector3.zero;float largestStep=0;
            for(int step=0;step<=256;step++)
            {
                phase(step/256f);capture(null);var pixels=texture.GetPixels32();var mean=Vector3.zero;
                foreach(var index in mask)mean+=new Vector3(pixels[index].r,pixels[index].g,pixels[index].b)/(255f*mask.Length);
                if(step>0)largestStep=Mathf.Max(largestStep,(mean-previous).magnitude);previous=mean;
            }
            Require(largestStep<.04f,"Island colour flash through day/night: "+largestStep);
            foreach(var renderer in waterRenderers)renderer.enabled=true;camera.clearFlags=CameraClearFlags.Skybox;
            float daySea=0,nightSea=0;
            foreach(var t in new[]{.5f,0f})
            {
                phase(t);camera.transform.position=new Vector3(0,world.WaterHeight+6,-450);camera.transform.LookAt(new Vector3(0,world.WaterHeight+8,0));
                capture(t==.5f?"near-sea-day":"near-sea-night");
                var pixels=texture.GetPixels32();float sum=0;int count=0;
                for(int y=5;y<90;y++)for(int x=20;x<490;x+=4){var c=pixels[y*512+x];sum+=(c.r*.2126f+c.g*.7152f+c.b*.0722f)/255;count++;}
                if(t==.5f)daySea=sum/count;else nightSea=sum/count;
                camera.transform.position=viewTarget+Quaternion.Euler(24,42,0)*Vector3.back*480;camera.transform.LookAt(viewTarget);capture(t==.5f?"overview-day":"overview-night");
            }
            Require(nightSea<daySea*.5f,"Night sea too bright relative to day");
            var report=$"WORLD VIEW REVISION AUDIT PASSED\nWASD cruise={steady.magnitude:F2}, release={stopped.magnitude:F5}, scrollFirst={first:F3}, scrollTarget={target:F3}\ncloud density camera/time error={cloudError:F8}, maxDensity={a.Max(c=>c.r):F6}\nisland max adjacent colour step (256 day phases)={largestStep:F6}\nnear-sea luminance day={daySea:F5}, night={nightSea:F5}, ratio={nightSea/daySea:F3}\n";
            File.WriteAllText(Path.Combine(Path.GetTempPath(),"SafetyGreys-revision-metrics.txt"),report);Debug.Log(report);
            rt.Release();UnityEngine.Object.DestroyImmediate(rt);UnityEngine.Object.DestroyImmediate(texture);EditorApplication.Exit(0);
        }
        catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
}
