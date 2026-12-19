using UnityEngine;
namespace PillarsAbove
{
    [DisallowMultipleComponent, RequireComponent(typeof(Camera))]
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
        private Camera view;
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
            view=GetComponent<Camera>();
            model=Resources.Load<GameObject>("AmbientBirds/Seabird");
            var shader=Shader.Find("PillarsAbove/AmbientBird");
            var colors=new[]{new Color(.78f,.80f,.76f),new Color(.25f,.31f,.35f),new Color(.035f,.045f,.06f),new Color(.60f,.40f,.13f)};
            palette=new Material[4];
            for(var i=0;i<4;i++) { palette[i]=new Material(shader){name="Gull shared palette "+i,enableInstancing=true};palette[i].color=colors[i]; }
            if(model==null) { Debug.LogError("Authored seabird FBX is missing",this); enabled=false; }
        }
        public void BeginPass()
        {
            if(model==null || count>0) return;
            count=Random.Range(9,17); age=0; duration=Random.Range(5.5f,8f); decisionTime=0;
            var reverse=Random.value>.5f;
            var depth=Random.Range(38f,58f);
            var row=Random.Range(.57f,.78f);
            start=view.ViewportToWorldPoint(new Vector3(reverse?1.18f:-.18f,row,depth));
            end=view.ViewportToWorldPoint(new Vector3(reverse?-.25f:1.25f,row+Random.Range(-.12f,.08f),depth+Random.Range(-8f,8f)));
            up=view.transform.up;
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
                        for(var j=0;j<slots.Length;j++) { var n=slots[j]!=null?slots[j].name:""; slots[j]=palette[n.Contains("Slate")?1:n.Contains("Charcoal")?2:n.Contains("Ochre")?3:0]; }
                        renderer.sharedMaterials=slots;
                    }
                }
                b.Position=start+view.transform.right*Random.Range(-3f,3f)+up*Random.Range(-3f,3f)+view.transform.forward*Random.Range(-4f,4f);
                b.Velocity=(end-start)/duration; b.Desired=b.Velocity;
                b.Phase=Random.value*6.28f; b.WingRate=Random.Range(1.4f,2.0f); b.Scale=Random.Range(.65f,.95f);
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
            var food=Vector3.Lerp(start,end,Mathf.Clamp01(age/duration+.22f))+up*Mathf.Sin(age*.55f)*1.2f;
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
                var steering=(best-p).normalized*2.5f;
                for(var j=0;j<count;j++) if(j!=i)
                {
                    var d=p-snapshot[j]; if(d.sqrMagnitude<2.25f) steering+=d/Mathf.Max(d.sqrMagnitude,.08f)*3;
                }
                birds[i].Desired=(end-start)/duration+steering+(food-p)*.25f;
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
