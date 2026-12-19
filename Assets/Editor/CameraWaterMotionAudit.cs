using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using PillarsAbove;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Exercises the actual shader functions on the GPU, rather than a C# imitation
// of the noise. No changes to the user's open scene or serialized camera state.
[InitializeOnLoad]
public static class CameraWaterMotionAudit
{
    private const string Active = "SafetyGreys.CameraWaterAudit";
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static int stage;
    private static float capturedAt;
    private static string report;
    private static int sequenceFrame;
    private static float sequenceTime;
    static CameraWaterMotionAudit() { EditorApplication.update += Tick; }

    [MenuItem("Tools/Pillars Above/Audit Camera And Noise Water")]
    public static void Run()
    {
        SessionState.SetBool(Active, true);
        EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
        EditorApplication.EnterPlaymode();
    }

    private static void Tick()
    {
        if (!SessionState.GetBool(Active, false) || !EditorApplication.isPlaying || Time.frameCount < 8) return;
        try
        {
            var world = UnityEngine.Object.FindAnyObjectByType<PillarGridGenerator>();
            var camera = Camera.main;
            var controller = camera.GetComponent<V2OrbitCameraController>();
            if (stage == 0)
            {
                report = "";
                AuditCamera(controller, world.GetComponent<WorldCommandConsole>());
                controller.enabled = false;
                var cycle = UnityEngine.Object.FindAnyObjectByType<DayNightSkyboxController>();
                cycle.autoAdvance = false; cycle.enabled = false; cycle.timeOfDay = .36f;
                typeof(DayNightSkyboxController).GetMethod("ApplyCycle", Private).Invoke(cycle, new object[] { 0f, false });
                var water = world.GetComponentsInChildren<Renderer>().Select(r => r.sharedMaterial)
                    .First(m => m != null && m.shader.name == "PillarsAbove/OceanFoam");
                AuditGpu(water);
                var simulation=world.GetComponentInChildren<ShallowWaterSimulation>();
                var bindings=new MaterialPropertyBlock();
                simulation.GetComponent<Renderer>().GetPropertyBlock(bindings);
                Require(Mathf.Abs(bindings.GetFloat("_Displacement")-water.GetFloat("_Displacement"))<.00001f,
                    "Simulation renderer must not override the shared water/grid ripple scale");
                Require(world.GetComponentsInChildren<ProceduralWaveSpraySystem>(true).Length == 0, "No offshore spray emitters");
                foreach (var shaderName in new[] { "PillarsAbove/OceanFoam", "PillarsAbove/GridHighlight", "PillarsAbove/StratifiedPillar" })
                {
                    var shader = Shader.Find(shaderName);
                    Require(shader != null && !ShaderUtil.ShaderHasError(shader), shaderName + " compiles");
                }
                Pose(camera, 480, 32);
                Capture(camera, "overview");
                Pose(camera, 1200, 32);
                Capture(camera, "zoom-out");
                Pose(camera, 480, 8);
                Capture(camera, "horizon");
                Pose(camera, 220, 12);
                Capture(camera, "water-a");
                var mist=world.GetComponent<IslandMistVolume>();
                var best=float.NegativeInfinity; var shore=Vector3.zero;
                for(var z=mist.WorldBounds.min.z;z<mist.WorldBounds.max.z;z+=5)
                for(var x=mist.WorldBounds.min.x;x<mist.WorldBounds.max.x;x+=5)
                {
                    var p=new Vector3(x,world.WaterHeight,z); var distance=mist.ShoreDistance(p);
                    var score=Vector3.Dot(p,new Vector3(-.67f,0,-.74f));
                    if(distance>8 && distance<15 && score>best) { best=score; shore=p; }
                }
                camera.transform.position=shore+Quaternion.Euler(20,42,0)*Vector3.back*130+Vector3.up*4;
                camera.transform.LookAt(shore+Vector3.up*4);
                capturedAt = Time.realtimeSinceStartup;
                sequenceTime=capturedAt; sequenceFrame=0;
                stage = 1;
                return;
            }
            if(sequenceFrame<60)
            {
                if(Time.realtimeSinceStartup-sequenceTime<.2f) return;
                Capture(camera,"sequence-"+sequenceFrame.ToString("D2"));
                sequenceFrame++; sequenceTime=Time.realtimeSinceStartup;
                return;
            }
            Capture(camera, "water-b");
            world.GetComponent<WaterGridGenerator>().ShowGlobalHoverGrid(Color.yellow);
            Capture(camera, "water-grid");
            var gridMeshes = world.GetComponentsInChildren<MeshFilter>(true).Where(f=>f.sharedMesh!=null && f.name.Contains("Water") && f.name.Contains("Grid"));
            foreach(var filter in gridMeshes)
                Require(filter.sharedMesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord2), "Grid has screen-width centerlines");
            Require(world.GetComponent<IslandMistVolume>().MaximumOpacity==0, "No cloud-like shore mist");
            var cycleLater = UnityEngine.Object.FindAnyObjectByType<DayNightSkyboxController>();
            Require(cycleLater.sunDiskSize<=.002f && cycleLater.sunDiskSoftness<=.0002f, "Small celestial discs");
            foreach(var phase in new[]{.36f,.90f})
            {
                cycleLater.timeOfDay=phase;
                typeof(DayNightSkyboxController).GetMethod("ApplyCycle",Private).Invoke(cycleLater,new object[]{0f,false});
                camera.cullingMask=0;
                camera.transform.position=new Vector3(0,world.WaterHeight+80,-700);
                camera.transform.rotation=Quaternion.LookRotation(phase<.5f ? -cycleLater.sunLight.transform.forward : -cycleLater.moonLight.transform.forward);
                Capture(camera, phase<.5f ? "sun" : "moon");
            }
            File.WriteAllText(Path.Combine(Path.GetTempPath(), "SafetyGreys-camera-water.txt"), report);
            Debug.Log("CAMERA WATER AUDIT PASSED\n" + report);
            SessionState.SetBool(Active, false);
            EditorApplication.Exit(0);
        }
        catch (Exception ex)
        {
            SessionState.SetBool(Active, false);
            Debug.LogException(ex);
            EditorApplication.Exit(1);
        }
    }

    private static void AuditCamera(V2OrbitCameraController controller, WorldCommandConsole console)
    {
        var type = controller.GetType();
        var origin = (Vector2)type.GetField("targetHorizontal", Private).GetValue(controller);
        var height = (float)type.GetField("targetHeight", Private).GetValue(controller);
        var yaw = (float)type.GetField("orbitYaw", Private).GetValue(controller);
        var pitch = (float)type.GetField("orbitPitch", Private).GetValue(controller);
        var move = type.GetMethod("MoveKeyboard", Private);
        var transform = type.GetMethod("UpdateCameraTransform", Private);
        float normalDistance = 0;
        foreach (var testYaw in new[] { 0f, 42f, 150f, 270f })
        foreach (var testPitch in new[] { 4f, 74f })
        foreach (var input in new[] { Vector2.up, Vector2.down, Vector2.left, Vector2.right, Vector2.one })
        {
            type.GetField("targetHorizontal", Private).SetValue(controller, origin);
            type.GetField("planarVelocity", Private).SetValue(controller, Vector2.zero);
            type.GetField("planarAcceleration", Private).SetValue(controller, Vector2.zero);
            type.GetField("orbitYaw", Private).SetValue(controller, testYaw);
            type.GetField("orbitPitch", Private).SetValue(controller, testPitch);
            transform.Invoke(controller, null);
            var before = controller.transform.position;
            move.Invoke(controller, new object[] { input, 0f, false, .25f });
            transform.Invoke(controller, null);
            var delta = controller.transform.position - before;
            var expected = Quaternion.Euler(0, testYaw, 0) * new Vector3(input.normalized.x, 0, input.normalized.y);
            Require(Mathf.Abs(delta.y) < .0001f && Vector3.Dot(delta.normalized, expected) > .9999f,
                "WASD horizontal direction, yaw=" + testYaw + ", pitch=" + testPitch + ", input=" + input);
            if (normalDistance == 0) normalDistance = delta.magnitude;
            Require(Mathf.Abs(delta.magnitude - normalDistance) < .001f, "Diagonal and pitch independent speed");
        }
        type.GetField("targetHorizontal", Private).SetValue(controller, origin);
        type.GetField("planarVelocity", Private).SetValue(controller, Vector2.zero);
        type.GetField("planarAcceleration", Private).SetValue(controller, Vector2.zero);
        move.Invoke(controller, new object[] { Vector2.up, 0f, true, .25f });
        var fastDistance = ((Vector2)type.GetField("targetHorizontal", Private).GetValue(controller) - origin).magnitude;
        Require(Mathf.Abs(fastDistance / normalDistance - 3f) < .001f, "Shift gives 3x movement");
        console.Open();
        var blockedOrigin = (Vector2)type.GetField("targetHorizontal", Private).GetValue(controller);
        move.Invoke(controller, new object[] { Vector2.one, 1f, true, .25f });
        Require(blockedOrigin == (Vector2)type.GetField("targetHorizontal", Private).GetValue(controller)
            && height == (float)type.GetField("targetHeight", Private).GetValue(controller), "Console blocks camera movement");
        console.SubmitCommand("/seed");
        type.GetField("targetHorizontal", Private).SetValue(controller, origin);
        type.GetField("orbitYaw", Private).SetValue(controller, yaw);
        type.GetField("orbitPitch", Private).SetValue(controller, pitch);
        type.GetField("targetHeight", Private).SetValue(controller, 300f);
        foreach(var angle in new[]{-179f,-110f,-89f,-45f,0f,89f,110f,179f})
        {
            type.GetField("orbitPitch",Private).SetValue(controller,angle);
            transform.Invoke(controller,null);
            Require(controller.transform.position.y>=UnityEngine.Object.FindAnyObjectByType<WaterGridGenerator>().SampleRenderedSurfaceHeight(new Vector2(controller.transform.position.x,controller.transform.position.z),Time.time)+2.99f,"Free orbit stays above water at "+angle);
        }
        type.GetField("orbitPitch",Private).SetValue(controller,32f);
        transform.Invoke(controller,null);
        Require(Mathf.Abs(controller.ResolvedDistance-480f)<.01f,"Requested distance restores after obstruction clears");
        type.GetField("targetHeight",Private).SetValue(controller,height);
        type.GetField("orbitPitch",Private).SetValue(controller,pitch);
        report += "free orbit collision/water clearance and distance restoration passed\n";
        report += "camera: 40 yaw/pitch/direction cases, constant Y, normalized diagonal, Shift 3x, console suppression passed\n";
    }

    private static void AuditGpu(Material water)
    {
        var ocean = Probe("PillarsAboveOceanFoam.shader", "appdata v; v.vertex=mul(unity_WorldToObject,float4(xz.x,0,xz.y,1)); v.normal=float3(0,1,0); v.uv=0; return float4(vert(v).worldPosition,1);", water, 0);
        var oceanLater = Probe("PillarsAboveOceanFoam.shader", "appdata v; v.vertex=mul(unity_WorldToObject,float4(xz.x,0,xz.y,1)); v.normal=float3(0,1,0); v.uv=0; return float4(vert(v).worldPosition,1);", water, 8);
        var grid = Probe("PillarsAboveGridHighlight.shader", "appdata v; v.vertex=mul(unity_WorldToObject,float4(xz.x,0,xz.y,1)); v.uv=0; v.waterSampleXZ=xz; v.lineCenter=0; return float4(vert(v).worldPosition,1);", water, 8);
        var terrain = Probe("PillarsAboveStratifiedPillar.shader", "return float4(xz.x, DynamicWaterY(float3(xz.x,0,xz.y)), xz.y,1);", water, 8);
        const string depth = "return float4(WaterDepthColor(xz, length(xz)*.3, _DepthColorRange, _ShallowColor.rgb, _MidColor.rgb, _DeepColor.rgb),1);";
        var colorA = Probe("PillarsAboveOceanFoam.shader", depth, water, 0);
        var colorB = Probe("PillarsAboveOceanFoam.shader", depth, water, 8);
        float heightChange = 0, gridError = 0, terrainError = 0, horizontalError = 0, colorError = 0;
        for (var i = 0; i < ocean.Length; i++)
        {
            heightChange = Mathf.Max(heightChange, Mathf.Abs(ocean[i].g - oceanLater[i].g));
            gridError = Mathf.Max(gridError, Mathf.Abs(oceanLater[i].g - grid[i].g));
            terrainError = Mathf.Max(terrainError, Mathf.Abs(oceanLater[i].g - terrain[i].g));
            horizontalError = Mathf.Max(horizontalError, Mathf.Abs(ocean[i].r-oceanLater[i].r), Mathf.Abs(ocean[i].b-oceanLater[i].b));
            colorError = Mathf.Max(colorError, Mathf.Abs(colorA[i].r-colorB[i].r), Mathf.Abs(colorA[i].g-colorB[i].g), Mathf.Abs(colorA[i].b-colorB[i].b));
        }
        var slopes=Probe("PillarsAboveOceanFoam.shader","return float4(OceanSpectrum(xz,_AuditTime,_WaveAmplitude,_WaveSpeed,_PrimaryWaveLength),1);",water,8);
        var maxSlope=slopes.Max(v=>Mathf.Sqrt(v.g*v.g+v.b*v.b));
        var rms=Mathf.Sqrt(oceanLater.Average(v=>v.g*v.g));
        var range=oceanLater.Max(v=>v.g)-oceanLater.Min(v=>v.g);
        Require(maxSlope<.45f && rms>.25f && rms<1.5f && range<8f,"Ocean energy stays in non-breaking, non-mounded range");
        report+=$"Spectrum quality: rmsHeight={rms:F4}, heightRange={range:F4}, maxSlope={maxSlope:F4}\n";
        const string positionProbe="appdata v; v.vertex=mul(unity_WorldToObject,float4(xz.x,0,xz.y,1)); v.normal=float3(0,1,0); v.uv=0; return float4(vert(v).worldPosition,1);";
        var before=Probe("PillarsAboveOceanFoam.shader",positionProbe,water,7.95f);
        var after=Probe("PillarsAboveOceanFoam.shader",positionProbe,water,8.05f);
        float maxVelocity=0,maxAcceleration=0;
        for(var i=0;i<oceanLater.Length;i++)
        {
            maxVelocity=Mathf.Max(maxVelocity,Mathf.Abs(after[i].g-before[i].g)/.1f);
            maxAcceleration=Mathf.Max(maxAcceleration,Mathf.Abs(after[i].g-2*oceanLater[i].g+before[i].g)/.0025f);
        }
        Require(maxVelocity<5 && maxAcceleration<4.5f,"Spectral motion is continuous with no trough snap or collective jump");
        report+=$"Temporal maxVelocity={maxVelocity:F4}, maxAcceleration={maxAcceleration:F4}\n";
        var waterSystem=UnityEngine.Object.FindAnyObjectByType<WaterGridGenerator>();
        var zero=UnityEngine.Object.FindAnyObjectByType<PillarGridGenerator>();
        var level=zero.transform.TransformPoint(Vector3.up*zero.WaterHeight).y;
        var cpuError=0f;
        foreach(var sample in oceanLater) cpuError=Mathf.Max(cpuError,Mathf.Abs(waterSystem.SampleSurfaceHeight(new Vector2(sample.r,sample.b),8)-level-sample.g));
        Require(cpuError<.5f,"Camera CPU water sampling agrees with GPU: "+cpuError);
        report+=$"Camera CPU/GPU water-height error={cpuError:F6}\n";
        Require(heightChange > .35f, "Noise swell visibly changes height");
        Require(gridError < .0001f && terrainError < .0001f, "Ocean/grid/terrain waterlines agree on GPU");
        Require(horizontalError == 0, "Water X/Z stays fixed");
        Require(colorError == 0 && colorA.Select(c => c.b).Max()-colorA.Select(c => c.b).Min() > .03f,
            "Depth blues vary spatially and remain fixed over time");
        foreach (var property in new[] { "_MicroRippleStrength", "_CrestFoamStrength", "_SunGlitterStrength", "_CloudReflectionStrength" })
            Require(water.GetFloat(property) == 0, "Offshore effect disabled: " + property);
        report += $"GPU samples={ocean.Length}, maxHeightChange8s={heightChange:F5}, gridYError={gridError:F8}, terrainYError={terrainError:F8}, XZDrift={horizontalError:F8}, depthColorDrift={colorError:F8}\n";
    }

    private static Color[] Probe(string file, string expression, Material source, float time)
    {
        var text = File.ReadAllText("Assets/Shaders/" + file);
        var start = text.IndexOf("CGPROGRAM", StringComparison.Ordinal) + "CGPROGRAM".Length;
        var body = text.Substring(start, text.IndexOf("ENDCG", start, StringComparison.Ordinal) - start);
        body = Regex.Replace(body, @"#pragma[^\r\n]*", "");
        body = body.Replace("\"PillarsAbove", "\"Assets/Shaders/PillarsAbove").Replace("_Time.y", "_AuditTime");
        var shader = ShaderUtil.CreateShaderAsset("Shader \"Hidden/NoiseWaterAudit\" { SubShader { Pass { ZTest Always Cull Off ZWrite Off CGPROGRAM\n" +
            "#pragma target 3.0\n#pragma vertex vert_img\n#pragma fragment AuditFragment\n#include \"UnityCG.cginc\"\n#include \"Lighting.cginc\"\nfloat _AuditTime;\n" + body +
            "\nfloat4 AuditFragment(v2f_img i):SV_Target { float2 xz=(i.uv-.5)*900; " + expression + " }\nENDCG } } }", false);
        var material = new Material(shader);
        material.CopyPropertiesFromMaterial(source);
        material.SetFloat("_AuditTime", time);
        material.SetFloat("_WaterLevel", 0);
        material.SetFloat("_Displacement", 0);
        material.SetFloat("_WaterMode", 1);
        material.SetVector("_GridWorldOffset", Vector4.zero);
        var rt = RenderTexture.GetTemporary(64, 64, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
        var old = RenderTexture.active;
        Graphics.Blit(Texture2D.blackTexture, rt, material);
        var errors = ShaderUtil.GetShaderMessages(shader).Where(m => m.severity.ToString() == "Error").ToArray();
        Require(errors.Length == 0, file + " probe compiles: " + string.Join("; ", errors.Select(e => e.message)));
        RenderTexture.active = rt;
        var read = new Texture2D(64, 64, TextureFormat.RGBAFloat, false, true);
        read.ReadPixels(new Rect(0, 0, 64, 64), 0, 0); read.Apply();
        var result = read.GetPixels();
        RenderTexture.active = old;
        RenderTexture.ReleaseTemporary(rt);
        UnityEngine.Object.DestroyImmediate(read); UnityEngine.Object.DestroyImmediate(material); UnityEngine.Object.DestroyImmediate(shader);
        return result;
    }

    private static void Pose(Camera camera, float distance, float pitch)
    {
        var target = new Vector3(0, 55, 0);
        camera.transform.position = target + Quaternion.Euler(pitch, 42, 0) * Vector3.back * distance;
        camera.transform.LookAt(target);
    }

    private static void Capture(Camera camera, string name)
    {
        var rt = RenderTexture.GetTemporary(1200, 800, 24);
        camera.aspect = 1.5f; camera.targetTexture = rt; camera.Render();
        var old = RenderTexture.active; RenderTexture.active = rt;
        var read = new Texture2D(1200, 800, TextureFormat.RGB24, false);
        read.ReadPixels(new Rect(0, 0, 1200, 800), 0, 0); read.Apply();
        File.WriteAllBytes(Path.Combine(Path.GetTempPath(), "SafetyGreys-noise-" + name + ".png"), read.EncodeToPNG());
        if(name=="water-grid") AuditGridContinuity(read.GetPixels32(),1200,800);
        RenderTexture.active = old; camera.targetTexture = null;
        RenderTexture.ReleaseTemporary(rt); UnityEngine.Object.DestroyImmediate(read);
    }

    private static void AuditGridContinuity(Color32[] pixels,int width,int height)
    {
        var mask=pixels.Select(c=>c.g>90 && c.r>c.b*1.8f && c.g>c.b*1.4f).ToArray();
        var queue=new int[pixels.Length]; int total=0, connected=0;
        for(var seed=0;seed<mask.Length;seed++)
        {
            if(!mask[seed]) continue;
            int tail=1; queue[0]=seed; mask[seed]=false;
            for(int head=0;head<tail;head++)
            {
                int x=queue[head]%width,y=queue[head]/width;
                for(int dy=-1;dy<=1;dy++) for(int dx=-1;dx<=1;dx++)
                {
                    int xx=x+dx,yy=y+dy;
                    if(xx<0 || xx>=width || yy<0 || yy>=height) continue;
                    int next=yy*width+xx;
                    if(mask[next]) { mask[next]=false; queue[tail++]=next; }
                }
            }
            total+=tail; if(tail>=20) connected+=tail;
        }
        float fraction=connected/(float)Math.Max(total,1);
        report+=$"Grid yellow pixels={total}, connected-line fraction={fraction:F4}\n";
        Require(total>500 && fraction>.75f,"Yellow grid forms connected lines, not isolated dots: "+report);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
