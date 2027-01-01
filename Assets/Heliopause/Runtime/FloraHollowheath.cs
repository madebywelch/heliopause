using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // Hollowheath on the mild heath of Vesper. A square of ground holds at most one group: an old
    // plant at the edge of a bare patch, where fine seed can root, and its young around it. The
    // places follow from the seed and the land as it was before anybody dug, so nothing is saved.
    // What stands there now, a boulder, a pad or a pit, only cuts shoots out of the bodies.
    public sealed partial class FloraField
    {
        internal static bool HollowheathSite(int planet,string biome,float soil,float rock,float bedrock,
            float celsius,float clearance,float up) =>
            planet==0 && biome=="Heath" && soil>.35f && rock<.6f && bedrock<.4f && celsius>5 && clearance>.6f && up>.88f;

        // Thin turf between the closed sward and the bare earth.
        internal static bool HollowheathSeedbed(float rock) => rock>.12f;

        const int HeathSide=32, HeathRing=17, HeathJobs=3;
        const float HeathReach=220, HeathWide=11, HeathNode=.5f;

        internal struct Heather
        {
            public int Seed, Age;
            public Vector2 At, Fall; // in the tilted plane of the group
            public float Reach;
            // Height of the soil over that plane and whether a shoot can stand, every half metre.
            internal int nodes;
            internal float[] soil;
            internal bool[] free;
            // What passed over it, every quarter metre as in FloraTread. Null while nothing did.
            internal Hollowheath.Hurt[] hurt;

            readonly (int node,float u,float v) Find(Vector2 p)
            {
                float x=Mathf.Clamp(p.x/HeathNode+.5f*(nodes-1),0,nodes-1.001f), y=Mathf.Clamp(p.y/HeathNode+.5f*(nodes-1),0,nodes-1.001f);
                int i=(int)x, j=(int)y;
                return (i+j*nodes,x-i,y-j);
            }

            internal readonly int Lanes => 2*Mathf.CeilToInt(Reach/FloraTread.Cell)+1;

            internal readonly Hollowheath.Hurt Hurt(Vector2 root)
            {
                if(hurt==null) return default;
                int n=Lanes;
                var p=Turn(root.x,root.y)/FloraTread.Cell;
                int i=Mathf.Clamp(Mathf.RoundToInt(p.x)+n/2,0,n-1), j=Mathf.Clamp(Mathf.RoundToInt(p.y)+n/2,0,n-1);
                return hurt[i+j*n];
            }

            internal readonly Vector2 Turn(float x,float z) => new(x*Fall.x-z*Fall.y,x*Fall.y+z*Fall.x);

            internal readonly float Level(float x,float z)
            {
                var (k,u,v)=Find(Turn(x,z));
                return Mathf.Lerp(Mathf.Lerp(soil[k],soil[k+1],u),Mathf.Lerp(soil[k+nodes],soil[k+nodes+1],u),v);
            }

            internal readonly bool Free(Vector2 root)
            {
                var (k,u,v)=Find(Turn(root.x,root.y));
                return free[k+(u>.5f ? 1 : 0)+(v>.5f ? nodes : 0)];
            }
        }

        // One mesh and the job that grows it.
        internal sealed class HeathBody
        {
            internal Mesh mesh;
            internal Task<Hollowheath.Body> job;
            internal int wanted=1, made, making;
            internal float shown; // of a plant at the feet
            internal bool Stale => made!=wanted && job==null;

            internal void Drop()
            {
                if(mesh) Destroy(mesh);
                mesh=null;
                job=null;
                made=0;
                shown=0;
            }
        }

        internal sealed class HeathGroup
        {
            internal int x=int.MinValue, z;
            internal double east, north;
            internal float ground, born;
            internal Quaternion pose;
            internal float shown; // how far the middle bodies have taken over
            internal bool stale;
            internal float level; // of the land before anybody dug
            long beat=long.MinValue;
            float before, after;

            // How far the leaves are open. It follows from the place and the two clocks alone, so
            // it needs no save and a guest sees the same. Lead is weather time minus world time.
            internal float Leaves(double now,double lead)
            {
                // Each group looks at its own moment.
                double phase=SiteSeed(0,x,z)/4294967296.0, at=now/LeafStep+phase;
                long tick=(long)Math.Floor(at);
                if(tick!=beat)
                {
                    float Then(long k) => HeathLeaves(east,north,level,(k-phase)*LeafStep,lead);
                    before=beat!=long.MinValue && tick==beat+1 ? after : Then(tick-1);
                    after=Then(tick);
                    beat=tick;
                }
                return Mathf.Lerp(before,after,(float)(at-tick));
            }
            internal float looked=float.NegativeInfinity; // when its marks were last read
            internal Heather[] plants=Array.Empty<Heather>();
            // First the whole group from far, then each plant from the middle, then each at the feet.
            internal HeathBody[] bodies=Array.Empty<HeathBody>();
        }

        internal readonly HeathGroup[] heath=new HeathGroup[HeathRing*HeathRing];
        readonly List<HeathBody> growing=new();
        MaterialPropertyBlock heathCover;
        static readonly int PlantCover=Shader.PropertyToID("_PlantCoverage"), PlantLife=Shader.PropertyToID("_PlantLife");

        // Leaves lose and gain water over a quarter of an hour, so a shower opens them slowly.
        const double LeafStep=120;
        const int LeafPast=20;
        const float LeafLag=7; // steps

        internal static float HeathLeaves(double east,double north,float ground,double epoch,double lead)
        {
            var day=WorldClimate.DayAt(0,east/Radius,north/Radius,ground,epoch);
            var point=PointOn(0,east/Radius,north/Radius);
            float sum=0,all=0;
            for(int k=0;k<LeafPast;k++)
            {
                double ago=-k*LeafStep;
                var air=Squall.Falls(0,point,(float)(epoch+lead+ago));
                float celsius=day.At(ago), weight=Mathf.Exp(-k/LeafLag);
                sum+=weight*Hollowheath.Opening(Hollowheath.Damp(celsius,day.Low,air.rain,air.cover),
                    Hollowheath.Light(day.Sun(ago),air.cover),celsius);
                all+=weight;
            }
            return sum/all;
        }

        // Where the plants of a square stand and how old they are.
        internal static bool HeathStreamed(int i,int j)
        {
            // Boulders of the next tile may reach in, as in Stream.
            double e=(i+.5)*HeathSide,n=(j+.5)*HeathSide,r=HeathSide*.5+HeathWide+8;
            return TryFloor(e,n,out _) && TryFloor(e-r,n-r,out _) && TryFloor(e+r,n-r,out _) && TryFloor(e-r,n+r,out _) && TryFloor(e+r,n+r,out _);
        }

        internal static HeathGroup SurveyHeath(int i,int j)
        {
            double x=i*(double)HeathSide, z=j*(double)HeathSide;
            var group=new HeathGroup { x=i,z=j };
            uint state=SiteSeed(World,i,j)^0x7f4a7c15u;
            if(state==0) state=1;
            if(Draw(ref state)>.85f) return group;

            static bool Lives(double e,double n,out Vector3 normal)
            {
                float y=IntactHeight(e,n);
                normal=new Vector3(IntactHeight(e-2,n)-IntactHeight(e+2,n),4,IntactHeight(e,n-2)-IntactHeight(e,n+2)).normalized;
                var h=Habitat.Sample(e,n,y,normal);
                return HollowheathSite(World,h.BiomeName,h.Soil,h.Rock,h.Bedrock,h.Zone.Celsius,h.Clearance,h.Up) && HollowheathSeedbed(h.Rock);
            }

            var up=Vector3.up;
            bool found=false;
            for(int k=0;k<12 && !found;k++)
            {
                group.east=x+HeathSide*Draw(ref state);
                group.north=z+HeathSide*Draw(ref state);
                found=Lives(group.east,group.north,out up);
            }
            if(!found) return group;
            group.level=IntactHeight(group.east,group.north);
            group.pose=Quaternion.FromToRotation(Vector3.up,up);
            // Downhill, and in the lee where the slope is slight.
            var flow=Squall.Flow(World).normalized;
            var fall=new Vector2(up.x*7+flow.x,up.z*7+flow.z).normalized;
            float oldest=16+78*Mathf.Pow(Draw(ref state),2.7f);
            int count=2+(int)(5*Draw(ref state)+oldest*.03f);
            var plants=new List<Heather>();
            for(int k=0;k<count;k++)
            {
                float age=k==0 ? oldest : Mathf.Max(3,oldest*(.12f+.62f*Mathf.Pow(Draw(ref state),1.6f)));
                float way=6.283f*Draw(ref state), far=.5f+Hollowheath.Reach*oldest+(HeathWide-4)*Draw(ref state)*Draw(ref state), bend=.7f*(Draw(ref state)-.5f);
                int seed=Hollowheath.Seeds[(int)(Draw(ref state)*Hollowheath.Seeds.Length)];
                var at=k==0 ? Vector2.zero : new Vector2(Mathf.Cos(way),Mathf.Sin(way))*far;
                if(k>0 && !Lives(group.east+at.x,group.north+at.y,out _)) continue;
                // Whole years while it is young, steps later, so that plants can share one growth.
                int years=age<20 ? Mathf.RoundToInt(age) : 4*Mathf.RoundToInt(age/4);
                float reach=Hollowheath.Reach*years+.35f;
                plants.Add(new Heather { Seed=seed,Age=years,Reach=reach,At=at,nodes=2*Mathf.CeilToInt(reach/HeathNode)+1,
                    Fall=new Vector2(fall.x*Mathf.Cos(bend)-fall.y*Mathf.Sin(bend),fall.x*Mathf.Sin(bend)+fall.y*Mathf.Cos(bend)) });
            }
            group.plants=plants.ToArray();
            group.bodies=new HeathBody[1+2*group.plants.Length];
            for(int k=0;k<group.bodies.Length;k++) group.bodies[k]=new HeathBody();
            HeathBed(group);
            return group;
        }

        // The soil under the group as it is now.
        static void HeathBed(HeathGroup group)
        {
            if(!TryFloor(group.east,group.north,out group.ground)) group.ground=IntactHeight(group.east,group.north);
            for(int p=0;p<group.plants.Length;p++)
            {
                ref var plant=ref group.plants[p];
                int n=plant.nodes;
                // New arrays, a worker may still read the old ones.
                var soil=new float[n*n];
                var free=new bool[n*n];
                for(int k=0;k<soil.Length;k++)
                {
                    float a=plant.At.x+(k%n-.5f*(n-1))*HeathNode, b=plant.At.y+(k/n-.5f*(n-1))*HeathNode, h=0;
                    double e=0,m=0;
                    bool floor=false;
                    for(int turn=0;turn<2;turn++)
                    {
                        var w=group.pose*new Vector3(a,h,b);
                        e=group.east+w.x;
                        m=group.north+w.z;
                        floor=TryFloor(e,m,out float y);
                        if(floor) h+=y-group.ground-w.y;
                    }
                    soil[k]=h;
                    // Wide enough that no boulder slips between two nodes.
                    free[k]=floor && !OverlapsRock(e,m,.40f) && !OverlapsLooseStone(e,m,.40f) &&
                        !Scoured(e,m) && Habitat.Regrowth(e,m,1)>.09f;
                }
                plant.soil=soil;
                plant.free=free;
            }
        }

        static readonly Dictionary<(int seed,int age),List<Hollowheath.Shoot>> grown=new();

        static Hollowheath.Body GrowHeath(Heather[] plants,int slot)
        {
            var body=new Hollowheath.Body();
            for(int p=0;p<plants.Length;p++)
            {
                if(slot>0 && p!=(slot-1)%plants.Length) continue;
                var plant=plants[p];
                List<Hollowheath.Shoot> shoots;
                lock(grown) grown.TryGetValue((plant.Seed,plant.Age),out shoots);
                if(shoots==null)
                {
                    shoots=Hollowheath.Grow(plant.Seed,plant.Age);
                    lock(grown) grown[(plant.Seed,plant.Age)]=shoots;
                }
                body.Add(plant.Seed,plant.Age,shoots.FindAll(s=>plant.Free(s.Root)),slot==0 ? 2 : slot<=plants.Length ? 1 : 0,plant.Level,plant.At,plant.Fall,plant.hurt==null ? null : plant.Hurt);
            }
            return body;
        }

        void ClearHeath()
        {
            growing.Clear();
            for(int k=0;k<heath.Length;k++)
            {
                if(heath[k]!=null) foreach(var body in heath[k].bodies) body.Drop();
                heath[k]=null;
            }
        }

        // The ground changed. The old bodies stay until the new ones are grown.
        void DisturbHeath(double x,double z,float reach)
        {
            foreach(var group in heath)
            {
                if(group==null || group.plants.Length==0) continue;
                double dx=group.east-x, dz=Math.IEEERemainder(group.north-z,2*Math.PI*Radius), far=reach+HeathWide+3;
                if(!(dx*dx+dz*dz<far*far)) continue;
                group.stale=true;
            }
        }

        void DrawHeath(Vector3 camera,Quaternion inv)
        {
            if(world!=0) return;
            double x=east+camera.x,z=north+camera.z;
            int ci=(int)Math.Floor(x/HeathSide),cj=(int)Math.Floor(z/HeathSide);
            const int half=HeathRing/2;

            int finish=firstView || game.Boarding ? 8 : 1;
            for(int k=growing.Count-1;k>=0 && finish>0;k--)
            {
                var body=growing[k];
                if(body.job is { IsCompleted:false }) continue;
                growing.RemoveAt(k);
                if(body.job==null) continue; // dropped meanwhile
                if(body.mesh) Destroy(body.mesh);
                body.mesh=body.job.Result.Finish();
                body.mesh.UploadMeshData(true);
                body.made=body.making;
                body.job=null;
                finish--;
            }

            float quick=game.Local.Velocity.magnitude;
            // One new square a frame, the nearest first.
            for(int rounds=firstView || game.Boarding ? 12 : quick>60 ? 2 : 1;rounds>0;rounds--)
            {
                int best=int.MaxValue,bi=0,bj=0;
                for(int dj=-half;dj<=half;dj++)
                for(int di=-half;di<=half;di++)
                {
                    int i=ci+di,j=cj+dj,d=di*di+dj*dj;
                    if(d>=best || d>(half+.5f)*(half+.5f)) continue;
                    var old=heath[HeathSlot(i,j)];
                    if(old!=null && old.x==i && old.z==j) continue;
                    if(!HeathStreamed(i,j)) continue;
                    (best,bi,bj)=(d,i,j);
                }
                if(best==int.MaxValue) break;
                ref var place=ref heath[HeathSlot(bi,bj)];
                var fresh=SurveyHeath(bi,bj);
                if(place!=null) foreach(var body in place.bodies) body.Drop();
                fresh.born=firstView ? float.NegativeInfinity : Time.time;
                place=fresh;
            }

            float step=firstView ? 1 : 4*Time.deltaTime;
            float urgent=float.PositiveInfinity;
            HeathBody next=null;
            HeathGroup owner=null;
            int slot=0,beds=4;
            void Want(HeathGroup group,int k,float score)
            {
                var body=group.bodies[k];
                if(!body.Stale || score>=urgent) return;
                (urgent,next,owner,slot)=(score,body,group,k);
            }
            heathCover??=new MaterialPropertyBlock();
            double now=game.EcologyTime, lead=game.weather.Airflow.SeaTime-now;
            foreach(var group in heath)
            {
                if(group==null || group.plants.Length==0) continue;
                var p=new Vector3((float)(group.east-east),group.ground-height,(float)(group.north-north));
                var delta=p-camera;
                float square=delta.sqrMagnitude, distance=Mathf.Sqrt(square);
                if(distance>HeathReach+HeathSide*2)
                {
                    foreach(var body in group.bodies) body.Drop();
                    continue;
                }
                if(group.stale && beds-->0)
                {
                    group.stale=false;
                    HeathBed(group);
                    foreach(var body in group.bodies) body.wanted++;
                }
                if(Time.time-group.looked>1)
                {
                    group.looked=Time.time;
                    HurtHeath(group,game.EcologyTime);
                }
                int n=group.plants.Length;
                var far=group.bodies[0];
                Want(group,0,distance);
                bool ready=true;
                for(int k=1;k<=n;k++)
                {
                    if(distance<75) Want(group,k,.5f*distance);
                    else if(distance>100) group.bodies[k].Drop();
                    ready&=group.bodies[k].made>0;
                }
                group.shown=Mathf.MoveTowards(group.shown,ready ? 1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(40,58,distance)) : 0,step);
                bool seen=!shut && distance<HeathReach && (view.cone==Vector3.zero || view.Visible(delta,square,HeathWide+3,40*40));
                var pose=Matrix4x4.TRS(inv*p,inv*group.pose,Vector3.one);
                float whole=(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(170,HeathReach,distance)))*Mathf.Clamp01(1.2f*(Time.time-group.born));
                // Biomass below nothing marks Hollowheath for the shader.
                if(seen) heathCover.SetVector(PlantLife,new Vector4(group.Leaves(now,lead),0,-1,0));
                void Show(HeathBody body,float weight,bool casts)
                {
                    if(!seen || !body.mesh || body.mesh.vertexCount==0 || Mathf.Abs(weight)<.002f) return;
                    heathCover.SetVector(PlantCover,new Vector4(weight,0,0,0));
                    var draw=casts ? nearParams : farParams;
                    draw.matProps=heathCover;
                    Graphics.RenderMesh(draw,body.mesh,0,pose);
                }
                Show(far,(1-group.shown)*whole,false);
                for(int k=0;k<n;k++)
                {
                    ref readonly var plant=ref group.plants[k];
                    var body=group.bodies[1+n+k];
                    float gap=(delta+group.pose*new Vector3(plant.At.x,0,plant.At.y)).magnitude-plant.Reach;
                    if(gap<9 && quick<12) Want(group,1+n+k,gap-20);
                    else if(gap>16) body.Drop();
                    float near=body.made>0 ? 1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(4,7,gap)) : 0;
                    body.shown=Mathf.MoveTowards(body.shown,near,step);
                    // The middle body counts its threshold from the other end, so two bodies share the pixels.
                    Show(group.bodies[1+k],-group.shown*(1-body.shown),true);
                    Show(body,group.shown*body.shown,true);
                }
            }
            if(next!=null && growing.Count<HeathJobs)
            {
                var plants=(Heather[])owner.plants.Clone();
                int part=slot;
                next.making=next.wanted;
                next.job=Task.Run(()=>GrowHeath(plants,part));
                growing.Add(next);
            }
        }

        static int HeathSlot(int i,int j) => (j%HeathRing+HeathRing)%HeathRing*HeathRing+(i%HeathRing+HeathRing)%HeathRing;
    }
}
