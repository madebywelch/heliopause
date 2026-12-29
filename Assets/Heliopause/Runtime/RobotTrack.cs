using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // One belt of a robot. Its shoes are alike, so each of them only ever
    // travels one pitch along the outline and then takes the next one's place.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    internal sealed class RobotTrack
    {
        const int Fine=12;
        static Vector3[] places; // Along the outline, a pitch in every Fine steps, without the sag and the bumps.
        static Quaternion[] turns;
        static float[] low;      // How far a spot belongs to the run on the ground.
        readonly Transform[] shoes,road=new Transform[4],rockers=new Transform[2];
        readonly Transform idler,sprocket;
        readonly int side;
        readonly Quaternion face;
        internal readonly float[] Rise=new float[4]; // Of the wheels that carry, against the hull.
        readonly float[] shown=new float[4];
        float rolled;
        bool laid;

        internal RobotTrack(int side,System.Func<Transform> bone)
        {
            this.side=side;
            face=Quaternion.Euler(0,side<0?180:0,0);
            if(places==null) Outline();
            shoes=new Transform[RobotKit.Shoes];
            for(int i=0;i<shoes.Length;i++) shoes[i]=bone();
            idler=bone();
            sprocket=bone();
            for(int i=0;i<4;i++) road[i]=bone();
            for(int i=0;i<2;i++) rockers[i]=bone();
        }

        // The taut belt round all six wheels, sampled evenly by its length.
        static void Outline()
        {
            var points=new List<Vector2>();
            foreach(var w in RobotKit.Wheels)
                for(int i=0;i<360;i++) points.Add(new Vector2(w.x,w.y)+(w.z+RobotKit.Thick)*new Vector2(Cos(i*Deg2Rad),Sin(i*Deg2Rad)));
            points.Sort((a,b)=>a.x!=b.x?a.x.CompareTo(b.x):a.y.CompareTo(b.y));
            static float Cross(Vector2 o,Vector2 a,Vector2 b) => (a.x-o.x)*(b.y-o.y)-(a.y-o.y)*(b.x-o.x);
            List<Vector2> Half(IEnumerable<Vector2> from)
            {
                var hull=new List<Vector2>();
                foreach(var p in from)
                {
                    while(hull.Count>1 && Cross(hull[^2],hull[^1],p)<=0) hull.RemoveAt(hull.Count-1);
                    hull.Add(p);
                }
                hull.RemoveAt(hull.Count-1);
                return hull;
            }
            var ring=Half(points);
            points.Reverse();
            ring.AddRange(Half(points));
            // On the ground it runs from the idler ahead to the sprocket behind.
            ring.Reverse();
            ring.Add(ring[0]);
            var far=new float[ring.Count];
            for(int i=1;i<ring.Count;i++) far[i]=far[i-1]+Vector2.Distance(ring[i-1],ring[i]);
            int n=RobotKit.Shoes*Fine;
            Vector2 At(float s)
            {
                s=Repeat(s,far[^1]);
                int k=System.Array.BinarySearch(far,s);
                k=Clamp(k<0?~k:k,1,ring.Count-1);
                return Vector2.Lerp(ring[k-1],ring[k],InverseLerp(far[k-1],far[k],s));
            }
            (places,turns,low)=(new Vector3[n+1],new Quaternion[n+1],new float[n+1]);
            for(int i=0;i<=n;i++)
            {
                float s=far[^1]*i/n;
                Vector2 p=At(s), way=(At(s+.008f)-At(s-.008f)).normalized;
                var along=new Vector3(0,way.y,way.x);
                var away=new Vector3(0,-way.x,way.y);
                if(Vector3.Dot(away,new Vector3(0,p.y-.19f,p.x))<0) away=-away;
                // The upper run hangs a little between its rollers.
                if(p.y>.27f) p.y-=.011f*Pow(Sin(PI*(p.x+.52f)/1.04f),2);
                places[i]=new(0,p.y,p.x);
                turns[i]=Quaternion.LookRotation(along,away);
                low[i]=SmoothStep(0,1,InverseLerp(-.6f,-.95f,away.y))*(p.y<.12f?1:0);
            }
        }

        // Metres that this belt has run since the last frame.
        internal void Pose(float travel,float dt,bool seen)
        {
            bool still=travel==0 && laid;
            float follow=1-Exp(-16*dt);
            for(int i=0;i<4;i++)
            {
                float next=laid?shown[i]+(Rise[i]-shown[i])*follow:Rise[i];
                if(Abs(next-shown[i])>.0002f) still=false;
                shown[i]=next;
            }
            rolled=Repeat(rolled+travel,RobotKit.Pitch*RobotKit.Teeth*840);
            if(still || !seen && laid) return;
            laid=true;
            float phase=Repeat(rolled/RobotKit.Pitch,1)*Fine;
            float x=side*RobotKit.Side;
            for(int i=0;i<shoes.Length;i++)
            {
                float at=i*Fine+phase;
                int k=(int)at;
                float t=at-k;
                var p=Vector3.LerpUnclamped(places[k],places[k+1],t);
                float ground=low[k]+(low[k+1]-low[k])*t;
                if(ground>0) p.y+=ground*Bump(p.z);
                p.x=x;
                shoes[i].SetLocalPositionAndRotation(p,Quaternion.SlerpUnclamped(turns[k],turns[k+1],t));
            }
            void Roll(Transform t,Vector3 wheel,float lift,float radius) =>
                t.SetLocalPositionAndRotation(new(x,wheel.y+lift,wheel.x),Quaternion.AngleAxis(Repeat(rolled/radius*Rad2Deg,360),Vector3.right)*face);
            var w=RobotKit.Wheels;
            Roll(idler,w[0],0,w[0].z);
            Roll(sprocket,w[1],0,RobotKit.Pitch*RobotKit.Teeth/(2*PI));
            for(int i=0;i<4;i++) Roll(road[i],w[i+2],shown[i],w[i+2].z);
            for(int i=0;i<2;i++)
            {
                Vector3 a=w[2+2*i], b=w[3+2*i];
                float mid=(shown[2*i]+shown[2*i+1])*.5f;
                rockers[i].SetLocalPositionAndRotation(new(x,RobotKit.Pin+mid,(a.x+b.x)*.5f),Quaternion.Euler(-Atan2(shown[2*i]-shown[2*i+1],a.x-b.x)*Rad2Deg,0,0));
            }
        }

        // The run on the ground goes over the wheels as they have risen.
        float Bump(float z)
        {
            var w=RobotKit.Wheels;
            if(z>=w[2].x) return shown[0]*InverseLerp(w[0].x,w[2].x,z);
            for(int i=1;i<4;i++)
                if(z>=w[i+2].x) return Mathf.Lerp(shown[i],shown[i-1],InverseLerp(w[i+2].x,w[i+1].x,z));
            return shown[3]*InverseLerp(w[1].x,w[5].x,z);
        }
    }

    // Hoses of one robot in a single mesh. Each follows its clips by a smooth
    // curve. The ribbed one is lit rib by rib, with two rings to each.
    internal sealed class RobotHose
    {
        readonly Vector3[] vertices,normals;
        readonly Mesh mesh;
        readonly int around,rings;
        readonly float width;
        readonly bool ribbed;
        readonly Vector3[] way;
        Vector3[] lastClips;
        internal Mesh Shape => mesh;
        internal MeshRenderer Skin { get; }

        internal RobotHose(Transform parent,string name,Material finish,int rings,int around,float width,bool ribbed)
        {
            (this.rings,this.around,this.width,this.ribbed)=(rings,around,width,ribbed);
            vertices=new Vector3[rings*around];
            normals=new Vector3[rings*around];
            way=new Vector3[rings];
            mesh=new Mesh{name=name};
            mesh.MarkDynamic();
            mesh.vertices=vertices;
            var strip=new int[(rings-1)*around*6];
            int k=0;
            for(int i=0;i<rings-1;i++)
                for(int j=0;j<around;j++)
                {
                    int a=i*around+j, b=i*around+(j+1)%around;
                    strip[k++]=a; strip[k++]=b; strip[k++]=a+around;
                    strip[k++]=b; strip[k++]=b+around; strip[k++]=a+around;
                }
            mesh.triangles=strip;
            var body=new GameObject(name);
            body.transform.SetParent(parent,false);
            body.AddComponent<MeshFilter>().sharedMesh=mesh;
            Skin=body.AddComponent<MeshRenderer>();
            Skin.sharedMaterial=finish;
        }

        static Vector3 Spline(Vector3 a,Vector3 b,Vector3 c,Vector3 d,float t) =>
            .5f*(2*b+(c-a)*t+(2*a-5*b+4*c-d)*(t*t)+(3*b-a-3*c+d)*(t*t*t));

        // Clips in the frame of the parent.
        internal void Run(System.ReadOnlySpan<Vector3> clips)
        {
            // A parked arm can hold its pose for minutes. Compare every component
            // exactly so even a small movement still reshapes the hose.
            if(lastClips!=null && System.MemoryExtensions.SequenceEqual<Vector3>(clips,lastClips)) return;
            // Even spacing keeps the ribs alike, however the arm is bent.
            const int fine=6;
            int spans=clips.Length-1, count=spans*fine+1;
            System.Span<Vector3> path=stackalloc Vector3[count];
            System.Span<float> far=stackalloc float[count];
            for(int i=0;i<count;i++)
            {
                int k=Min(i/fine,spans-1);
                path[i]=Spline(clips[Max(k-1,0)],clips[k],clips[k+1],clips[Min(k+2,spans)],(i-k*fine)/(float)fine);
                far[i]=i==0?0:far[i-1]+Vector3.Distance(path[i-1],path[i]);
            }
            float pitch=far[count-1]/(rings-1);
            for(int i=0,k=1;i<rings;i++)
            {
                float s=ribbed?(i/2*2+(i%2==0?0:1.42f))*pitch:i*pitch;
                while(k<count-1 && far[k]<s) k++;
                way[i]=Vector3.LerpUnclamped(path[k-1],path[k],(s-far[k-1])/Max(1e-5f,far[k]-far[k-1]));
            }
            // Every ring of this hose uses the same four to six angles.
            System.Span<Vector2> rim=stackalloc Vector2[around];
            for(int j=0;j<around;j++)
            {
                float a=j*2*PI/around;
                rim[j]=new Vector2(Cos(a),Sin(a));
            }
            var side=Vector3.zero;
            for(int i=0;i<rings;i++)
            {
                var along=(way[Min(i+(ribbed?2:1),rings-1)]-way[Max(i-(ribbed?2:1),0)]).normalized;
                if(i==0) side=Vector3.Cross(along,Abs(along.x)<.8f?Vector3.right:Vector3.up).normalized;
                else side=(side-along*Vector3.Dot(side,along)).normalized;
                var other=Vector3.Cross(along,side);
                float lean=ribbed?(i%2==0?-.85f:.85f):0;
                for(int j=0;j<around;j++)
                {
                    var outward=side*rim[j].x+other*rim[j].y;
                    int v=i*around+j;
                    vertices[v]=way[i]+outward*width;
                    normals[v]=lean==0?outward:(outward+along*lean).normalized;
                }
            }
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.RecalculateBounds();
            if(lastClips==null || lastClips.Length!=clips.Length) lastClips=new Vector3[clips.Length];
            clips.CopyTo(lastClips);
        }

        internal void Dispose()
        {
            if(Skin) VehicleModel.Release(Skin.gameObject);
            VehicleModel.Release(mesh);
        }
    }
}
