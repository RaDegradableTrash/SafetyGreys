using System;
using System.Linq;
using System.Reflection;
using PillarsAbove;
using UnityEngine;
public static class IslandTerrainVolumeTester
{
    [UnityEditor.MenuItem("Tools/Pillars Above/Test Expanded Island Volume")]
    public static void Run()
    {
        var host=new GameObject("Volume audit");var grid=host.AddComponent<PillarGridGenerator>();grid.Generate();
        var flags=BindingFlags.NonPublic|BindingFlags.Instance;
        var tops=(int[])typeof(PillarGridGenerator).GetField("pillarColumnTops",flags).GetValue(grid);
        var bottoms=(int[])typeof(PillarGridGenerator).GetField("pillarColumnBottoms",flags).GetValue(grid);
        var bandHeight=typeof(PillarGridGenerator).GetMethod("GetBandLowerHeight",flags);
        var overhangs=bottoms.Count(b=>b>0);if(overhangs<10||bottoms.Zip(tops,(b,t)=>b>=t).Any(v=>v))throw new Exception("Invalid overhang volume");
        var collider=host.GetComponentsInChildren<MeshCollider>().First(c=>c.name=="Covered-Tile Pillar");
        Physics.SyncTransforms();
        for(var i=0;i<tops.Length;i++)
        {
            var point=grid.GetIslandSurfaceCenter(i);
            if(!collider.Raycast(new Ray(point+Vector3.up*100,Vector3.down),out var hit,200)||Mathf.Abs(hit.point.y-point.y)>.02f)throw new Exception("Top picking mismatch");
            if(bottoms[i]>0)
            {
                var bottom=(float)bandHeight.Invoke(grid,new object[]{bottoms[i]});
                var origin=new Vector3(point.x,bottom-.1f,point.z);
                if(!collider.Raycast(new Ray(origin,Vector3.up),out hit,1f)||Mathf.Abs(hit.point.y-bottom)>.02f)throw new Exception("Underside collision is missing");
            }
        }
        Debug.Log($"VOLUME AUDIT PASSED: radius={grid.PillarRadius}, area multiplier=9, columns={tops.Length}, overhang columns={overhangs}, top and underside raycasts agree.");
        UnityEngine.Object.DestroyImmediate(host);

    }
}
