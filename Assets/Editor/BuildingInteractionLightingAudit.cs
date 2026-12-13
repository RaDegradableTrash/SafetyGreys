using System;
using System.Linq;
using PillarsAbove;
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public static class BuildingInteractionLightingAudit
{
    const string Key="BuildingInteractionLightingAudit.Active";
    static int stage, frame, quad, band;
    static PillarGridGenerator grid;
    static Camera camera;
    static RenderTexture target;
    static Color32[] baseline;
    static string placed;
    static BuildingInteractionLightingAudit() { EditorApplication.update += Tick; }
    public static void Run()
    {
        SessionState.SetBool(Key,true);
        EditorApplication.EnterPlaymode();
    }
    static void Tick()
    {
        if(!SessionState.GetBool(Key,false) || !EditorApplication.isPlaying) return;
        try
        {
            if(stage==0)
            {
                foreach(var lighting in UnityEngine.Object.FindObjectsByType<DayNightSkyboxController>()) lighting.enabled=false;
                grid=new GameObject("Lighting audit grid").AddComponent<PillarGridGenerator>();
                grid.Generate();
                quad=grid.Quads.Select((q,i)=>(q,i)).Where(x=>!grid.PillarQuads.Contains(x.q))
                    .OrderBy(x=>(grid.MapWaterVertex(x.q.Centroid)-Vector3.forward*12).sqrMagnitude).First().i;
                band=Enumerable.Range(0,grid.EditorTestVerticalBandCount).First(b=>grid.EditorTestTryBuildUnifiedCellCorners(quad,0,0,b,out var c)&&c[0].y>=grid.WaterHeight);
                grid.EditorTestPlaceUnifiedCellByIdentity(quad,0,0,band,Vector3.up,out _,out _);
                grid.EditorTestRebuildBuildingVisualBatch();
                var batch=grid.GetComponentsInChildren<MeshRenderer>().First(r=>r.name.StartsWith("Building batch - "));
                var center=batch.bounds.center;
                camera=new GameObject("Lighting audit camera",typeof(Camera)).GetComponent<Camera>();
                camera.cullingMask=1<<30; camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.gray;
                camera.transform.position=center+new Vector3(3,3,-5);camera.transform.LookAt(center);
                target=new RenderTexture(512,512,24);camera.targetTexture=target;
                var light=new GameObject("Lighting audit sun",typeof(Light)).GetComponent<Light>();
                light.type=LightType.Directional;light.shadows=LightShadows.Soft;light.transform.rotation=Quaternion.Euler(45,-30,0);
                stage=1; frame=Time.frameCount;return;
            }
            if(Time.frameCount<=frame+3)return;
            if(stage==1)
            {
                grid.EditorTestPlaceUnifiedCellByIdentity(quad,0,0,band+1,Vector3.up,out placed,out _);
                baseline=Capture();stage=2;
            }
            else if(stage==2)
            {
                Compare("placement",baseline,Capture());
                if(!grid.EditorTestRemoveCellByKey(placed))throw new Exception("Removal failed");
                baseline=Capture();stage=3;
            }
            else
            {
                Compare("removal",baseline,Capture());
                var shader=Shader.Find("PillarsAbove/BuildingTileFlat");
                var material=new Material(shader);
                material.SetPass(0);material.SetPass(1);
                var errors=ShaderUtil.GetShaderMessages(shader).Where(m=>m.severity.ToString()=="Error").ToArray();
                if(errors.Length>0)throw new Exception(string.Join(";",errors.Select(e=>e.message)));
                Debug.Log("INTERACTION LIGHTING AUDIT PASSED: play-mode placement/removal publish stable meshes in the edit frame; rendered frames match; forward and shadow shader passes compile.");
                SessionState.SetBool(Key,false);EditorApplication.Exit(0);
            }
            frame=Time.frameCount;
        }
        catch(Exception e){Debug.LogException(e);SessionState.SetBool(Key,false);EditorApplication.Exit(1);}
    }
    static Color32[] Capture()
    {
        foreach(var batch in grid.GetComponentsInChildren<MeshRenderer>())
            if(batch.name.StartsWith("Building batch - "))
            {
                if(batch.sharedMaterial.shader.name != "PillarsAbove/BuildingTileFlat")
                    throw new Exception("Runtime buildings are using the wrong shader.");
                batch.gameObject.layer=30;
            }
        if(grid.EditorTestEnabledAuthoredTileRendererCount()!=0 || grid.EditorTestEnabledBatchedBuildingRendererCount()!=1)
            throw new Exception("An intermediate authored-renderer frame was exposed.");
        camera.Render();RenderTexture.active=target;
        var image=new Texture2D(512,512,TextureFormat.RGB24,false);
        image.ReadPixels(new Rect(0,0,512,512),0,0);image.Apply();var pixels=image.GetPixels32();
        UnityEngine.Object.DestroyImmediate(image);RenderTexture.active=null;return pixels;
    }
    static void Compare(string label,Color32[] a,Color32[] b)
    {
        long difference=0;
        for(var i=0;i<a.Length;i++) difference+=Math.Abs(a[i].r-b[i].r)+Math.Abs(a[i].g-b[i].g)+Math.Abs(a[i].b-b[i].b);
        var mean=(double)difference/(a.Length*3);
        Debug.Log($"Interaction {label} rendered mean byte difference: {mean:F6}");
        if(mean>0.05)throw new Exception(label+" changed lighting between the edit frame and subsequent stable frames.");
    }
}