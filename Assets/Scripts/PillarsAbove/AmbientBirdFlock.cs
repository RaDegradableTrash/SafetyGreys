using UnityEngine;
namespace PillarsAbove
{
    [DisallowMultipleComponent]
    public sealed class AmbientBirdFlock : MonoBehaviour
    {
        private sealed class Bird
        {
            public Transform Root, Left, Right;
            public Quaternion LeftRest, RightRest;
            public Vector3 Position, Velocity, Desired;
            public float Phase, WingRate, Scale;
        }
        private readonly Bird[] birds = new Bird[18];
        private readonly Vector3[] snapshot = new Vector3[18];
        private PillarGridGenerator world;
        private GameObject model;
        private Material[] palette;
        private int count;
        private float nextPass=8, age, duration, decisionTime;
        private Vector3 start, end, up;
        public int ActiveCount => count;
        public int CompletedPasses {get;private set;}
        public int PreyDecisions {get;private set;}
        public int SwarmDecisions {get;private set;}
        public int FollowDecisions {get;private set;}
        private void Awake()
        {
            model=Resources.Load<GameObject>("AmbientBirds/Seabird");
            var shader=Shader.Find("PillarsAbove/AmbientBird");
            var colors=new[]{new Color(.83f,.84f,.82f)};
            palette=new Material[1];
            palette[0]=new Material(shader){name="Gull pale grey",enableInstancing=true};palette[0].color=colors[0];
            if(model==null) { Debug.LogError("Authored seabird FBX is missing",this); enabled=false; }
        }
        public void BeginPass()
        {
            if(model==null || count>0) return;
            if(world==null)world=FindAnyObjectByType<PillarGridGenerator>();
            if(world==null || world.PillarQuads.Count==0)return;
            var bounds=new Bounds(world.GetIslandSurfaceCenter(0),Vector3.zero);
            for(var i=1;i<world.PillarQuads.Count;i++)bounds.Encapsulate(world.GetIslandSurfaceCenter(i));
            var heading=Quaternion.Euler(0,Random.Range(0f,360f),0)*Vector3.forward;
            var span=Mathf.Max(bounds.extents.x,bounds.extents.z)+100;
            var center=bounds.center+Vector3.Cross(heading,Vector3.up)*Random.Range(-span*.5f,span*.5f);
            center.y=bounds.max.y+Random.Range(18f,45f);
            start=center-heading*span; end=center+heading*span;
            count=Random.Range(9,17); age=0; duration=Vector3.Distance(start,end)/6f; decisionTime=0;
            up=Vector3.up;
            for(var i=0;i<count;i++)
            {
                var b=birds[i];
                if(b==null)
                {
                    var instance=Instantiate(model); instance.name="AFSA Seabird "+i;
                    b=new Bird{Root=instance.transform};birds[i]=b;
                    foreach(var t in instance.GetComponentsInChildren<Transform>()) { if(t.name=="WingLeft") b.Left=t; if(t.name=="WingRight") b.Right=t; }
                    if(b.Left!=null)b.LeftRest=b.Left.localRotation;
                    if(b.Right!=null)b.RightRest=b.Right.localRotation;
                    foreach(var renderer in instance.GetComponentsInChildren<MeshRenderer>())
                    {
                        var slots=renderer.sharedMaterials;
                        for(var j=0;j<slots.Length;j++) slots[j]=palette[0];
                        renderer.sharedMaterials=slots;
                    }
                }
                b.Position=start+Vector3.Cross(heading,up)*Random.Range(-5f,5f)+up*Random.Range(-3f,3f)+heading*Random.Range(-5f,5f);
                b.Velocity=(end-start)/duration; b.Desired=b.Velocity;
                b.Phase=Random.value*6.28f; b.WingRate=Random.Range(1.1f,1.6f); b.Scale=Random.Range(1.2f,1.7f);
                b.Root.position=b.Position; b.Root.rotation=Quaternion.LookRotation(b.Velocity,Vector3.up);
                b.Root.gameObject.SetActive(true); b.Root.localScale=Vector3.one*b.Scale;
            }
        }
        private float Fitness(Vector3 p,Vector3 food,int self)
        {
            float crowd=0;
            for(var j=0;j<count;j++) if(j!=self) { var d=Vector3.Distance(p,snapshot[j]); if(d<1.5f) crowd+=(1.5f-d)*3; }
            return -Vector3.Distance(p,food)-crowd;
        }
        private bool Crowded(Vector3 point,int self)
        {
            var nearby=0;
            for(var j=0;j<count;j++) if(j!=self && (snapshot[j]-point).sqrMagnitude<2.25f) nearby++;
            return nearby>Mathf.Max(2,count*.35f);
        }
        private void Decide()
        {
            for(var i=0;i<count;i++) snapshot[i]=birds[i].Position;
            var lead=10f/Mathf.Max(Vector3.Distance(start,end),1f);
            var food=Vector3.Lerp(start,end,Mathf.Clamp01(age/duration+lead))+up*Mathf.Sin(age*.55f)*1.2f;
            for(var i=0;i<count;i++)
            {
                var p=snapshot[i]; var best=p;var bestFitness=Fitness(p,food,i);
                var center=Vector3.zero; int neighbors=0; float followFitness=bestFitness;var leader=p;
                for(var j=0;j<count;j++) if(i!=j && Vector3.SqrMagnitude(p-snapshot[j])<64)
                {
                    center+=snapshot[j]; neighbors++;
                    var score=Fitness(snapshot[j],food,j);
                    if(score>followFitness) {followFitness=score;leader=snapshot[j];}
                }
                // AF_swarm: move toward a better neighborhood centroid only when uncrowded.
                if(neighbors>0)
                {
                    center/=neighbors;var score=Fitness(center,food,i);
                    if(score>bestFitness && !Crowded(center,i)) {best=center;bestFitness=score;SwarmDecisions++;}
                    // AF_follow: follow the locally best fish, with the same crowding guard.
                    if(followFitness>bestFitness && !Crowded(leader,i)) {best=leader;bestFitness=followFitness;FollowDecisions++;}
                }
                // AF_prey: sample within visual range; never teleport to sampled positions.
                for(var trial=0;trial<5;trial++)
                {
                    var candidate=p+Random.insideUnitSphere*6;
                    var score=Fitness(candidate,food,i);
                    if(score>bestFitness) {best=candidate;bestFitness=score;PreyDecisions++;}
                }
                var steering=(best-p).normalized*1.2f;
                for(var j=0;j<count;j++) if(j!=i)
                {
                    var d=p-snapshot[j]; if(d.sqrMagnitude<2.25f) steering+=d/Mathf.Max(d.sqrMagnitude,.08f)*3;
                }
                // World routes are long. A percentage-based lead/correction would
                // accelerate the flock to tens of metres per second on large islands.
                birds[i].Desired=Vector3.ClampMagnitude((end-start)/duration+steering+Vector3.ClampMagnitude((food-p)*.12f,1.2f),7f);
            }
        }
        private void Update()
        {
            if(count==0) { nextPass-=Time.deltaTime; if(nextPass<=0) BeginPass(); return; }
            age+=Time.deltaTime;
            if(age>duration+1.5f) { for(var i=0;i<count;i++) birds[i].Root.gameObject.SetActive(false); count=0;CompletedPasses++;nextPass=Random.Range(22f,48f);return; }
            decisionTime-=Time.deltaTime;if(decisionTime<=0) {Decide();decisionTime=.10f;}
            for(var i=0;i<count;i++)
            {
                var b=birds[i]; b.Velocity=Vector3.MoveTowards(b.Velocity,b.Desired,8*Time.deltaTime);b.Position+=b.Velocity*Time.deltaTime;
                b.Root.position=b.Position;
                var turn=Vector3.SignedAngle(b.Root.forward,b.Velocity,Vector3.up);
                var rotation=Quaternion.LookRotation(b.Velocity.normalized,Vector3.up)*Quaternion.Euler(0,0,Mathf.Clamp(-turn*.5f,-22,22));
                b.Root.rotation=Quaternion.Slerp(b.Root.rotation,rotation,Time.deltaTime*5);
                var glide=Mathf.SmoothStep(0,1,Mathf.PerlinNoise(i*.37f,age*.22f));
                var flap=Mathf.Sin(age*b.WingRate*6.283f+b.Phase)*Mathf.Lerp(34,6,glide);
                if(b.Left!=null)b.Left.localRotation=Quaternion.AngleAxis(-flap,Vector3.forward)*b.LeftRest;
                if(b.Right!=null)b.Right.localRotation=Quaternion.AngleAxis(flap,Vector3.forward)*b.RightRest;
            }
        }
        private void OnDestroy()
        {
            foreach(var b in birds)if(b!=null && b.Root!=null) Destroy(b.Root.gameObject);
            if(palette!=null)foreach(var m in palette)if(m!=null)Destroy(m);
        }
    }
}
