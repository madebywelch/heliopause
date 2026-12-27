using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // All dimensions are metres in a neutral stance. Joint anchors are baked
    // into mesh channels once. Every pass articulates the same skin on the GPU.
    internal sealed partial class FaunaModels
    {
        static readonly int Motion=Shader.PropertyToID("_FaunaMotion");
        static readonly int Variation=Shader.PropertyToID("_FaunaVariation");
        static readonly int Attention=Shader.PropertyToID("_FaunaAttention");
        static readonly int Posture=Shader.PropertyToID("_FaunaPosture");
        static readonly int Impact=Shader.PropertyToID("_FaunaImpact");
        static readonly int Growth=Shader.PropertyToID("_FaunaGrowth");
        const int Hunter=FaunaPopulation.Riftstalker;
        readonly Batch[] batches=new Batch[(Hunter+1)*2];
        readonly Material skin=Resources.Load<Material>("FaunaSkin");

        sealed class Batch
        {
            public readonly Mesh mesh;
            public readonly Bounds rest;
            public readonly RenderParams render;
            public readonly Matrix4x4[] poses=new Matrix4x4[32];
            public readonly Vector4[] gait=new Vector4[32], individual=new Vector4[32], focus=new Vector4[32];
            public readonly Vector4[] posture=new Vector4[32], impact=new Vector4[32], growth=new Vector4[32];
            public readonly Vector4[][] feet;
            readonly int[] goals;
            public int count;

            public Batch(Material material,int species,bool detail)
            {
                int legs=FaunaPopulation.BodyPlan(species)==0?6:4;
                feet=new Vector4[legs][];
                goals=new int[legs];
                for(int i=0;i<legs;i++)
                {
                    feet[i]=new Vector4[poses.Length];
                    goals[i]=Shader.PropertyToID("_FaunaFoot"+i);
                }
                var body=new Body(species,detail);
                if(species==Hunter) Riftstalker(body);
                else if(legs==6) Reedhart(body);
                else Sailback(body);
                mesh=body.Finish(species switch {
                    0=>"Reedhart", 1=>"Sailback", 2=>"Tidecrown", 3=>"Frostback", _=>"Riftstalker"
                },out rest);
                render=new RenderParams(material) {
                    shadowCastingMode=detail?ShadowCastingMode.On:ShadowCastingMode.Off,
                    receiveShadows=true, lightProbeUsage=LightProbeUsage.Off,
                    matProps=new MaterialPropertyBlock()
                };
            }

            public void Flush(Camera mirror=null)
            {
                if(count==0) return;
                var render=this.render;
                render.camera=mirror;
                render.layer=mirror?0:FloraField.Scenery;
                render.matProps.SetVectorArray(Motion,gait);
                render.matProps.SetVectorArray(Variation,individual);
                render.matProps.SetVectorArray(Attention,focus);
                render.matProps.SetVectorArray(Posture,posture);
                render.matProps.SetVectorArray(Impact,impact);
                render.matProps.SetVectorArray(Growth,growth);
                for(int i=0;i<feet.Length;i++) render.matProps.SetVectorArray(goals[i],feet[i]);
                Graphics.RenderMeshInstanced(render,mesh,0,poses,count);
                count=0;
            }
        }

        Batch Model(int species,bool detailed)
        {
            int slot=species*2+(detailed?1:0);
            return batches[slot]??=new Batch(skin,species,detailed);
        }

        public Bounds RestBounds(int species) => Model(species,true).rest;
        public Mesh MeshFor(int species,bool detailed) => Model(species,detailed).mesh;
        public void Draw(in FaunaContact animal,bool detailed) => Draw(animal,detailed,Time.time);

        public void Draw(in FaunaContact animal,bool detailed,float seconds)
        {
            var batch=Model(animal.Species,detailed);
            if(batch.count==batch.poses.Length) batch.Flush();
            int i=batch.count++;
            var rotation=Quaternion.LookRotation(Vector3.ProjectOnPlane(animal.Forward,animal.Normal),animal.Normal);
            var scale=Vector3.one*animal.Scale;
            if(animal.Dead && animal.Clearance>0)
            {
                // Maximum flank heights include both meshes and the tips of
                // the folded ears. Keep the terrain contact fixed under load.
                float height=animal.Predator?.68f:animal.BodyPlan==0?.738f:.526f;
                scale.y=Mathf.Min(scale.y,animal.Clearance/height);
            }
            batch.poses[i]=Matrix4x4.TRS(animal.Position,rotation,scale);
            Vector4 fall=animal.Dead?Collapse(animal):default;
            batch.impact[i]=fall;
            // Plain contacts from the specimen stage predate the age fields.
            // They are full grown. Age and posture never require another mesh.
            float young=animal.LifespanYears>0?1-Mathf.Clamp01(animal.Maturity):0;
            float old=animal.LifespanYears>0?Mathf.SmoothStep(0,1,Mathf.InverseLerp(.65f,.88f,
                animal.AgeYears/animal.LifespanYears)):0;
            batch.growth[i]=new Vector4(young,old,animal.Predator?animal.Vigilance:0,animal.Pounce);
            batch.gait[i]=new Vector4(animal.Phase,Run(animal),animal.Graze,animal.Alarm);
            float pace=Pace(animal.Speed,animal.TurnRate,animal.Scale,animal.Travel);
            batch.posture[i]=new Vector4(animal.Rest,animal.TurnRate,animal.Travel.x,pace);
            for(int j=0;j<batch.feet.Length;j++)
            {
                var target=Target(animal,j,pace,true);
                target.y+=j<4?animal.Soles[j]:animal.RearSoles[j-4];
                if(animal.Dead) target=Vector4.Lerp(target,SlackFoot(animal.Species,j,fall.x),fall.y);
                batch.feet[j][i]=target;
            }
            uint seed=animal.Id*2654435761u;
            batch.focus[i]=new Vector4(animal.Vigilance,animal.Attention,Herd.Vigilance(animal.Id),animal.Species);
            // Freeze procedural motion at the instant of impact. No ambient
            // idle animation resumes after the field caps the lifetime timer.
            if(animal.Dead) seconds=fall.w>=1?0:seconds-animal.DeathTime;
            batch.individual[i]=new Vector4((seed>>16)/65535f,(seed&65535)/65535f,animal.BodyPlan,seconds);
        }

        // Name a camera to draw for a helmet reflection and nobody else.
        public void Flush(Camera mirror=null)
        {
            foreach(var batch in batches) batch?.Flush(mirror);
        }

        public void Dispose()
        {
            foreach(var batch in batches)
                if(batch!=null) Object.Destroy(batch.mesh);
        }

        public static Vector3 Foot(int species,int index)
        {
            float sign=(index&1)==0?-1:1;
            if(species==Hunter) return new Vector3(sign*.255f,0,index<2?.54f:-.61f);
            if(FaunaPopulation.BodyPlan(species)==1) return new Vector3(sign*.248f,0,index<2?.56f:-.68f);
            int row=index/2;
            return new Vector3(sign*(row==1?.438f:.29f),0,row==0?.66f:row==1?.035f:-.675f);
        }

        // Translation and ground support belong to the field. Preserve the
        // contact pose, roll over the lower flank, then let the neck settle.
        static Vector4 Collapse(in FaunaContact a)
        {
            float side=Mathf.Abs(a.Impact.x)>.25f?Mathf.Sign(a.Impact.x):(a.Id%2==0?1:-1);
            float time=a.DeathTime*Mathf.Lerp(1,1.32f,Mathf.Clamp01(a.Impact.magnitude/6.5f));
            float fold=Mathf.SmoothStep(0,1,time/.38f);
            float t=Mathf.Clamp01(time/.49f);
            float rebound=Mathf.Clamp01((time-.49f)/.19f);
            float roll=Mathf.PI*.5f*t*t*(2-t)+.38f*rebound*(1-rebound);
            return new Vector4(side,fold,roll,Mathf.SmoothStep(0,1,(time-.12f)/.6f));
        }

        static Vector4 SlackFoot(int species,int index,float side)
        {
            Vector3 foot=Foot(species,index);
            bool lower=side*foot.x>0;
            float flank=species==Hunter?.236f:FaunaPopulation.BodyPlan(species)==0?.293f:.184f;
            float x=side*(lower?flank:flank-.22f);
            float z=foot.z+(lower?-.054f:.108f);
            return new Vector4(x,lower?0:.09f,z,side*(lower?.11f:.27f));
        }

        // Walking steps shorten on turns and sidesteps so the toes stay clear.
        // Beyond a trot the body covers more distance in flight. Compress the
        // stance fraction by the same ratio as cadence to preserve ground speed.
        static float Effort(float speed,float turnRate,float scale,Vector2 travel) =>
            speed*(1.25f+1.72f*Mathf.Abs(travel.x))+1.96f*scale*Mathf.Abs(turnRate);

        public static float Pace(float speed,float turnRate,float scale,Vector2 travel)
        {
            float effort=Effort(speed,turnRate,scale,travel);
            float excess=effort-2.1f*scale;
            if(excess<=0) return effort;
            float range=1.74f*scale;
            return 2.1f*scale+range*excess/(range+excess);
        }

        static float Run(in FaunaContact a) =>
            Mathf.SmoothStep(0,1,(a.Speed/Mathf.Max(.01f,a.Scale)-1.45f)/2.3f);

        static float Swing(in FaunaContact a,int i,float pace,out float offset)
        {
            float effort=Effort(a.Speed,a.TurnRate,a.Scale,a.Travel);
            float duty=effort>.001f?.5f*pace/effort:.5f;
            // A six-leg walk ripples from front to rear. At speed the three
            // feet on each side load together, leaving a brief aerial phase.
            float phase=a.BodyPlan==0
                ? (i%2)*.5f-1/6f+(1-i/2)*Mathf.Lerp(1/6f,.047f,Run(a))
                : (i%2==1)==(i<2)?0:.5f;
            if(a.Predator)
            {
                // Walk with four distinct contacts, trot on diagonals, then
                // gather the hind paws under the body before reaching forward.
                float speed=a.Speed/Mathf.Max(.01f,a.Scale);
                float trot=Mathf.SmoothStep(0,1,(speed-.72f)/1.27f);
                float bound=Mathf.SmoothStep(0,1,(speed-3.6f)/2.8f);
                float walk=(i%2)*.5f+(i>=2?.27f:0);
                float diagonal=(i%2)*.5f+(i>=2?.5f:0);
                float gallop=(i%2)*.105f+(i>=2?.58f:0);
                phase=Mathf.Lerp(Mathf.Lerp(walk,diagonal,trot),gallop,bound);
                duty=Mathf.Min(.72f,duty*(1+.31f*(1-trot)));
            }
            float u=Mathf.Repeat(a.Phase/(2*Mathf.PI)+phase+.5f*duty-.25f,1);
            float swing=Mathf.Clamp01((u-duty)/(1-duty));
            offset=.5f*duty-u;
            if(swing>0)
            {
                // Match ground velocity at toe-off and landing, but avoid
                // overextending the shin during a long recovery.
                float arch=swing*(1-swing);
                offset=(swing-.5f)*(duty+2*arch/(1+(2/duty-4)*arch));
            }
            return swing;
        }

        public static float Stance(in FaunaContact a,int index)
        {
            float pace=Pace(a.Speed,a.TurnRate,a.Scale,a.Travel);
            float swing=Swing(a,index,pace,out _);
            float fold=Fold(a.Rest);
            float weight=1-Mathf.Max(Mathf.Min(1,pace/.31f)*4*swing*(1-swing),4*fold*(1-fold));
            return a.Predator ? weight*(1-Mathf.Clamp01(a.Pounce*3)) : weight;
        }

        static float Fold(float rest) => Mathf.SmoothStep(0,1,Mathf.Clamp01(rest*1.4f));

        public static Vector3 Step(in FaunaContact a,int index) =>
            Target(a,index,Pace(a.Speed,a.TurnRate,a.Scale,a.Travel),false);

        public static Vector3 Foot(in FaunaContact a,int index) =>
            Target(a,index,Pace(a.Speed,a.TurnRate,a.Scale,a.Travel),true);

        static Vector4 Target(in FaunaContact a,int index,float pace,bool lockFoot)
        {
            var p=Foot(a.Species,index);
            var f=p;
            float yaw=0;
            if(pace>.001f)
            {
                float swing=Swing(a,index,pace,out float offset);
                float travel=Mathf.SmoothStep(0,1,Mathf.Clamp01(pace/.31f));
                float time=offset*a.Stride*travel/pace;
                // Integrate the turning body frame over the planted interval.
                // The signed time also handles backing and pivoting in place.
                yaw=a.TurnRate*time;
                float sin=Mathf.Sin(yaw), cos=Mathf.Cos(yaw);
                float along=Mathf.Abs(yaw)<.001f ? 1 : sin/yaw;
                float across=Mathf.Abs(yaw)<.001f ? yaw*.5f : (1-cos)/yaw;
                Vector2 d=a.Travel.sqrMagnitude>.0001f?a.Travel:Vector2.up;
                float distance=time*a.Speed/Mathf.Max(.01f,a.Scale);
                f.x=p.x*cos+p.z*sin+distance*(d.x*along+d.y*across);
                f.z=p.z*cos-p.x*sin+distance*(d.y*along-d.x*across);
                float lift=Mathf.Sin(Mathf.PI*swing);
                f.y=(.127f+.097f*Mathf.Clamp01(a.Speed*.23f))*lift*lift*travel;
            }
            if(a.Rest>0)
            {
                bool arid=a.BodyPlan==1;
                float tuck=arid?(index<2?.57f:-.68f):index<2?.756f:index<4?.14f:-.53f;
                if(a.Predator) tuck=index<2?.865f:-.486f;
                float fold=Fold(a.Rest);
                f.z=Mathf.Lerp(f.z,tuck,fold);
                f.x=Mathf.Lerp(f.x,p.x+Mathf.Sign(p.x)*.094f,fold);
                f.y+=.06f*4*fold*(1-fold);
            }
            if(a.Predator && a.Pounce>0)
            {
                var reach=new Vector3(p.x,index<2?.49f:.31f,index<2?1.19f:-1.045f);
                f=Vector3.Lerp(f,reach,a.Pounce);
            }
            if(lockFoot && a.Scuffs!=null && index<a.Scuffs.Length)
            {
                f.x+=a.Scuffs[index].x;
                f.z+=a.Scuffs[index].y;
            }
            return new Vector4(f.x,f.y,f.z,yaw);
        }

        static Color Hex(uint rgb) => new Color32((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,255);

        readonly struct Node
        {
            public readonly Vector3 p;
            public readonly float width,depth,weight;
            public readonly Color color;
            public Node(Vector3 p,float widthRadius,float depthRadius,Color color,float weight=1)
                =>(this.p,width,depth,this.color,this.weight)=(p,widthRadius,depthRadius,color,weight);
            public Node(Vector3 p,float radius,Color color,float weight=1) : this(p,radius,radius,color,weight) {}
        }

        sealed class Body
        {
            public readonly bool Detail;
            public readonly int World;
            readonly List<Vector3> points=new();
            readonly List<Color32> colors=new();
            readonly List<Vector4> joints=new(), bends=new(), ends=new();
            readonly List<int> faces=new();
            Vector4 joint,bend,end;

            public Body(int world,bool detail) => (World,Detail)=(world,detail);
            public void Root() => joint=bend=end=default;
            public void Head(Vector3 pivot,float grazeDegrees,bool pinna=false)
            {
                Root();
                joint=new Vector4(pivot.x,pivot.y,pivot.z,pinna?1.25f:1);
                bend.w=grazeDegrees*Mathf.Deg2Rad;
            }
            public void Jaw(Vector3 pivot,float grazeDegrees)
            {
                Head(pivot,grazeDegrees);
                joint.w=1.10f;
            }
            public void Tail(Vector3 pivot)
            {
                Root();
                joint=new Vector4(pivot.x,pivot.y,pivot.z,2);
            }
            public void Leg(Vector3 hip,Vector3 knee,Vector3 ankle,int index)
            {
                joint=new Vector4(hip.x,hip.y,hip.z,3);
                bend=new Vector4(knee.x,knee.y,knee.z,index);
                end=ankle;
            }

            public int Vertex(Vector3 p,Color color,float weight=1)
            {
                points.Add(p);
                colors.Add(color);
                joints.Add(joint);
                bends.Add(bend);
                end.w=weight;
                ends.Add(end);
                return points.Count-1;
            }

            public void Triangle(int a,int b,int c)
            {
                faces.Add(a); faces.Add(b); faces.Add(c);
            }

            // An elliptical cross-section perpendicular to the local tangent.
            // Half-steps soften bends without changing the artist's landmarks.
            public void Tube(Vector3 side,int sides,params Node[] rows)
            {
                int steps=Detail?2:1;
                int last=(rows.Length-1)*steps;
                int previous=-1;
                Vector3 prior=side;
                for(int r=0;r<=last;r++)
                {
                    int i=Mathf.Min(r/steps,rows.Length-2);
                    float t=(r-i*steps)/(float)steps;
                    var a=rows[i]; var b=rows[i+1];
                    var diff=b.p-a.p;
                    var m=i==0?diff:Vector3.ClampMagnitude((b.p-rows[i-1].p)*.5f,diff.magnitude*1.4f);
                    var n=i+2==rows.Length?diff:Vector3.ClampMagnitude((rows[i+2].p-a.p)*.5f,diff.magnitude*1.4f);
                    Vector3 p=Vector3.Lerp(a.p,b.p,t)+(m-n)*(.5f*t*(1-t));
                    Vector3 axis=(t==0?m:t==1?n:1.5f*diff-.25f*(m+n)).normalized;
                    Vector3 u=Vector3.ProjectOnPlane(side,axis).normalized;
                    if(u.sqrMagnitude<.5f) u=Vector3.Cross(axis,Mathf.Abs(axis.z)<.9f?Vector3.forward:Vector3.up).normalized;
                    if(Vector3.Dot(u,prior)<0) u=-u;
                    prior=u;
                    var v=Vector3.Cross(axis,u);
                    u*=Mathf.Lerp(a.width,b.width,t);
                    v*=Mathf.Lerp(a.depth,b.depth,t);
                    Color color=Color.Lerp(a.color,b.color,t);
                    float weight=Mathf.Lerp(a.weight,b.weight,t);
                    int ring=points.Count;
                    for(int j=0;j<sides;j++)
                    {
                        float angle=2*Mathf.PI*j/sides;
                        Vertex(p+u*Mathf.Cos(angle)+v*Mathf.Sin(angle),color,weight);
                    }
                    int cap=(r==0||r==last)?Vertex(p,color,weight):-1;
                    for(int j=0;j<sides;j++)
                    {
                        int k=(j+1)%sides;
                        if(r!=0)
                        {
                            Triangle(previous+j,previous+k,ring+j);
                            Triangle(ring+j,previous+k,ring+k);
                        }
                        if(r==0) Triangle(cap,ring+k,ring+j);
                        if(r==last) Triangle(cap,ring+j,ring+k);
                    }
                    previous=ring;
                }
            }

            public void Oval(Vector3 p,Vector3 radii,Color color,float weight=1)
            {
                int sides=Detail?12:6, steps=sides/2;
                int pole=Vertex(p-Vector3.forward*radii.z,color,weight);
                for(int i=1;i<steps;i++)
                {
                    float a=Mathf.PI*i/steps;
                    int ring=points.Count;
                    for(int j=0;j<sides;j++)
                    {
                        float angle=Mathf.PI*2*j/sides;
                        var d=new Vector3(Mathf.Sin(a)*Mathf.Cos(angle),Mathf.Sin(a)*Mathf.Sin(angle),-Mathf.Cos(a));
                        Vertex(p+Vector3.Scale(radii,d),color,weight);
                    }
                    for(int j=0;j<sides;j++)
                    {
                        int k=(j+1)%sides;
                        if(i==1) Triangle(pole,ring+k,ring+j);
                        else
                        {
                            Triangle(ring+j-sides,ring+k-sides,ring+j);
                            Triangle(ring+j,ring+k-sides,ring+k);
                        }
                    }
                }
                int top=Vertex(p+Vector3.forward*radii.z,color,weight);
                for(int j=0;j<sides;j++) Triangle(top,top-sides+j,top-sides+(j+1)%sides);
            }

            public Mesh Finish(string species,out Bounds rest)
            {
                var mesh=new Mesh {name=species+(Detail?"":" distant")};
                mesh.SetVertices(points);
                mesh.SetColors(colors);
                mesh.SetUVs(0,joints);
                mesh.SetUVs(1,bends);
                mesh.SetUVs(2,ends);
                mesh.SetTriangles(faces,0);
                mesh.RecalculateNormals();
                rest=mesh.bounds;
                mesh.bounds=new Bounds(new Vector3(0,1,0),new Vector3(2.5f,2.55f,4.3f));
                mesh.UploadMeshData(true);
                return mesh;
            }
        }
    }
}
