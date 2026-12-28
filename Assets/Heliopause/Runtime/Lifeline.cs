using System;
using UnityEngine;
using static UnityEngine.Mathf;
using Stamp=Heliopause.FreightCase.Stamp;

namespace Heliopause
{
    // The line between a suit and its ship. The pull runs along the shortest
    // way round the hull. The drawn cord is a chain with its own momentum that
    // follows that way, so slack floats, waves travel and a taut line is straight.
    internal sealed class Lifeline : IDisposable
    {
        internal enum Rail { None, Hatch, Stern }
        internal const float Reach=30;
        const int Nodes=44, Fine=4, Loose=(LineSlack.Nodes-1)*4, Tail=Loose+6, Sides=14, Ring=Sides+1, Rings=(Nodes-1)*Fine+1+Tail, Beads=6, BeadRings=5;
        // Room for the line to stand off the metal and for a glove to pass.
        const float Standoff=.09f, Core=.0065f;

        internal static readonly int SuitBounce=Shader.PropertyToID("_SuitBounce"), Glow=Shader.PropertyToID("_EmissionColor");

        // Where the hook closes, in deck metres.
        internal Vector3 Hook(Rail rail) => Ship.Way(rail).Hook;
        internal ShipType Ship=ShipType.Kestrel;

        readonly Transform root;
        readonly Vector3[] now=new Vector3[Nodes], was=new Vector3[Nodes];
        readonly Vector3[] bends=new Vector3[12], leans=new Vector3[12];
        readonly Vector3[] path=new Vector3[Rings];
        readonly float[] along=new float[Rings];
        readonly Vector3[] axes=new Vector3[Rings];
        readonly Vector3[] vertices=new Vector3[Rings*Ring+Beads*BeadRings*Ring], normals=new Vector3[Rings*Ring+Beads*BeadRings*Ring];
        readonly Vector2[] weave=new Vector2[Rings*Ring+Beads*BeadRings*Ring];
        readonly Vector2[] circle=new Vector2[Ring];
        readonly LineSlack slack=new();
        // How firmly gloves have the line, instead of the reel alone.
        float held;
        int corners;
        bool laid;
        // The wearer's hips, and how far round them the cord leaves the belt.
        Vector3 hips;
        Quaternion worn=Quaternion.identity;
        float round;
        Mesh mesh;
        Texture2D braid, dyed;
        Material sleeve, bead;
        Transform hook, reel;
        Stamp hookCast, reelCast;

        internal Rail On { get; private set; }
        // Cord that has left the reel, which is never less than the way round.
        internal float Out { get; private set; }
        internal float Way { get; private set; }
        internal int Corners => corners;
        internal Vector3 Last => corners>0 ? bends[corners-1] : Hook(On);
        internal Vector3 Lean => corners>0 ? leans[corners-1] : Vector3.zero;
        // Rope between the hook and the last corner.
        internal float Beyond { get; private set; }
        internal Vector3 Before => corners>1 ? bends[corners-2] : Hook(On);

        internal Lifeline(Transform parent)
        {
            root=new GameObject("Lifeline").transform;
            root.SetParent(parent,false);
            root.gameObject.SetActive(false);
        }

        internal void Place(Vector3 position,Quaternion rotation) => root.SetPositionAndRotation(position,rotation);

        internal void Clip(Rail rail,Vector3 at)
        {
            On=rail;
            corners=0;
            laid=false;
            Way=Vector3.Distance(Hook(rail),at);
            Out=Way+.3f;
        }

        // The line of somebody who is out there already. They went round the ship,
        // and a line hung straight from the rail to them would lead through it.
        internal void Trail(Rail rail,HullShape hull,Vector3 at)
        {
            Clip(rail,at);
            if(!hull.Crosses(Hook(rail),at,.03f,out _,out _)) return;
            // Both doors of the hauler open amidships, so one loop goes round all of it.
            var centre=Ship.Plan!=null ? new(0,2,0) : new Vector3(0,.8f,rail==Rail.Stern?-14:-2);
            var size=Ship.Plan!=null ? new(11,8,23) : new Vector3(11,7.5f,rail==Rail.Stern?14:16);
            Vector3 Bearing(Vector3 p) => new Vector3((p.x-centre.x)/size.x,(p.y-centre.y)/size.y,(p.z-centre.z)/size.z).normalized;
            var from=Ship.Way(rail).Doorway;
            var first=Bearing(from+Ship.Way(rail).Out*5);
            var last=Bearing(at);
            const int legs=12;
            for(int leg=0;leg<=legs+1;leg++)
            {
                var to=leg>legs ? at : centre+Vector3.Scale(Vector3.Slerp(first,last,(float)leg/legs),size);
                int parts=CeilToInt(Vector3.Distance(from,to)*2);
                for(int i=1;i<=parts;i++) Wrap(hull,Vector3.Lerp(from,to,(float)i/parts));
                from=to;
            }
        }

        internal void Unclip()
        {
            On=Rail.None;
            corners=0;
            laid=false;
            held=0;
            slack.Rest();
            if(root && root.gameObject.activeSelf) root.gameObject.SetActive(false);
        }

        // Keep the way round the hull current. Indoors nothing is in the way, and the
        // sections that stand for the hull outside would be. A corner is taken up when the
        // hull comes between, and given back once both sides can see past it.
        internal void Wrap(HullShape hull,Vector3 body)
        {
            const float skin=.03f;
            if(hull==null) corners=0;
            for(int tries=0;hull!=null && tries<3 && corners<bends.Length;tries++)
            {
                if(!hull.Crosses(Last,body,skin,out var edge,out var lean)) break;
                var bend=edge+lean*Standoff;
                hull.Clear(ref bend,Standoff*.6f,out _);
                if((bend-Last).sqrMagnitude<.12f*.12f) break;
                bends[corners]=bend;
                leans[corners++]=lean;
            }
            while(corners>0)
            {
                var last=Last;
                var before=Before;
                // A taut line presses on the edge it bends round. One that would pull
                // away from it has already come off.
                bool off=Vector3.Dot(Lean,(before-last).normalized+(body-last).normalized)>.02f;
                if(!off && (hull.Crosses(before,body,skin,out _,out _) || hull.Crosses(before,Vector3.Lerp(last,body,.5f),skin,out _,out _))) break;
                corners--;
            }
            Beyond=0;
            for(int i=0;i<corners;i++) Beyond+=Vector3.Distance(bends[i],i==0?Hook(On):bends[i-1]);
            Way=Beyond+Vector3.Distance(Last,body);
        }

        // The reel gives freely, leaves a little loose and takes back what floats. It
        // rests while a glove pulls, so that every pull leaves slack behind the hand.
        internal void Pay(float dt,bool hauling,float load=0)
        {
            float loose=hauling ? .40f : Min(.22f+.05f*Way,Max(0,Reach-Way));
            float want=Way+loose;
            Out=want>Out ? Min(want,Out+3.5f*dt) : MoveTowards(Out,want,(hauling?Lerp(3.2f,.35f,load):Out-want>.6f?.9f:.3f)*dt);
            Out=Max(Out,Way+.002f);
        }

        internal void Follow(float length) => Out=length;

        // From the reel the cord lies round the belt to the side the ship is on.
        // A line that leads back past the wearer must not lead through them.
        internal Vector3 Fairlead(Vector3 spool,Quaternion wear,float dt)
        {
            worn=wear;
            hips=spool-wear*new Vector3(SuitRig.Belt.x,0,SuitRig.Belt.z);
            var to=Quaternion.Inverse(wear)*(Last-hips);
            float flat=Sqrt(to.x*to.x+to.z*to.z), way=Atan2(to.x,to.z)*Rad2Deg;
            // Straight behind, stay on the side it is already on.
            if(Abs(way)>140 && way*round<0) way+=360*Sign(round);
            float want=Sign(way)*Clamp(Abs(way)-65,0,125)*Clamp01(2*flat/Max(.01f,to.magnitude));
            round=MoveTowards(round,want,260*dt);
            return hips+wear*Belly(round);
        }

        static Vector3 Belly(float degrees)
        {
            float a=degrees*Deg2Rad;
            return new(SuitRig.Belt.x*Cos(a)+.26f*Sin(a),0,(SuitRig.Belt.z+.05f)*Cos(a));
        }

        // The chain. Both ends are held, by the hook and by whatever has the
        // line at the suit. Gravity only exists over the deck.
        internal void Swing(HullShape hull,Vector3 end,Vector3 gravity,float dt,float hold=0,LineHands hands=null)
        {
            if(On==Rail.None) return;
            if(hold>0)
            {
                // Between the ship and the hands there is nothing to spare.
                if(held>0) slack.Start(end);
                var belt=hips+worn*Belly(round);
                // What the hands give up as they let go joins the rest of the line.
                slack.Tick(end,belt,(end-Last).normalized,hips,worn,Lerp(Vector3.Distance(end,belt),Out-Beyond-Vector3.Distance(Last,end),hold),hands,dt);
            }
            else slack.Rest();
            held=hold;
            var start=Hook(On);
            if(!laid || (now[Nodes-1]-end).sqrMagnitude>9) Lay(start,end);
            if(!(dt>0)) return;
            float rest=Lerp(Out,Beyond+Vector3.Distance(Last,end)+.015f,held)/(Nodes-1), taut=Lerp(1-Clamp01((Out-Way)/.45f),1,held);
            int steps=Clamp(CeilToInt(dt*60),1,3);
            float h=Min(dt/steps,1f/30), keep=Exp(-.55f*h);
            for(int s=0;s<steps;s++)
            {
                for(int i=1;i<Nodes-1;i++)
                {
                    var p=now[i];
                    var move=Vector3.ClampMagnitude((p-was[i])*keep,.25f);
                    was[i]=p;
                    now[i]=p+move+gravity*(h*h);
                }
                now[0]=was[0]=start;
                was[Nodes-1]=now[Nodes-1];
                now[Nodes-1]=end;
                // Alternate the direction so tension crosses the line in one pass.
                for(int pass=0;pass<14;pass++)
                {
                    bool back=(pass&1)==1;
                    for(int n=1;n<Nodes;n++)
                    {
                        int i=back ? Nodes-n : n;
                        var d=now[i]-now[i-1];
                        float length=d.magnitude;
                        if(length<=rest || length<1e-6f) continue;
                        d*=(length-rest)/length;
                        if(i-1==0) now[i]-=d;
                        else if(i==Nodes-1) now[i-1]+=d;
                        else { now[i]-=d*.5f; now[i-1]+=d*.5f; }
                    }
                }
                // Cord resists a tight bend, which keeps loose loops round.
                for(int i=2;i<Nodes-2;i++) now[i]+=((now[i-1]+now[i+1])*.5f-now[i])*.12f;
                if(taut>0) Straighten(start,end,Lerp(taut*.5f,1,held));
                if(gravity!=Vector3.zero)
                {
                    // On the deck it lies where the boots stand.
                    for(int i=1;i<Nodes-1;i++)
                    {
                        float floor=Tread(now[i])+.012f;
                        if(now[i].y>=floor) continue;
                        now[i].y=was[i].y=floor;
                        was[i]=Vector3.Lerp(was[i],now[i],.4f);
                    }
                    continue;
                }
                if(hull==null || held>=1) continue;
                for(int i=1;i<Nodes-1;i++)
                    // The hook sits in its recess, closer to the frame than the cord may lie.
                    if((now[i]-start).sqrMagnitude>.2f && hull.Clear(ref now[i],.022f,out _)) was[i]=Vector3.Lerp(was[i],now[i],.3f);
                // Off the reel it starts out towards the ship. Slack gathers on that
                // side and never doubles back behind the belt.
                var lead=(Last-end).normalized;
                for(int i=Nodes-6;i<Nodes-1;i++)
                {
                    float behind=rest*.4f*(Nodes-1-i)-Vector3.Dot(now[i]-end,lead);
                    if(behind<=0) continue;
                    now[i]+=lead*(behind*.4f);
                    was[i]+=lead*(behind*.4f);
                }
                // Loose turns float past the wearer, not through them.
                for(int i=Nodes-9;i<Nodes-1;i++)
                {
                    var p=Quaternion.Inverse(worn)*(now[i]-hips);
                    float wide=new Vector2(p.x/.30f,p.z/.27f).magnitude;
                    if(wide>=1 || p.y is <-1 or >.7f) continue;
                    p=wide<1e-3f ? new(0,p.y,.27f) : new(p.x/wide,p.y,p.z/wide);
                    now[i]=hips+worn*p;
                    was[i]=Vector3.Lerp(was[i],now[i],.3f);
                }
            }
        }

        // Height of the deck, the unfolded steps or the ramp under a point.
        float Tread(Vector3 p)
        {
            if(Ship.Plan!=null)
            {
                if(p.z<Ship.Aft.Sill.z) return Abs(p.x)<1.9f && p.z>Ship.Aft.Sill.z-5.8f ? .02f : float.NegativeInfinity;
                var stair=ShipPlan.Load(Ship.Plan).stair;
                float x=p.x*Ship.Entry.Out, head=Abs(stair.top.x), foot=Abs(stair.foot.x);
                if(x<head) return .02f;
                return x<foot && Abs(p.z-Ship.Entry.Z)<.45f ? (head-x)*(stair.top.y-stair.foot.y)/(foot-head) : float.NegativeInfinity;
            }
            if(p.z<CargoRamp.Hinge.z) return Abs(p.x)<1.9f && p.z>-24.9f ? .02f : float.NegativeInfinity;
            if(p.x<3.8f) return .02f;
            return p.x<6.98f && Abs(p.z-KestrelWalk.Entrance)<.9f ? (3.8f-p.x)*.649f : float.NegativeInfinity;
        }

        // Without slack there is only one shape left.
        void Straighten(Vector3 start,Vector3 end,float strength)
        {
            float total=Vector3.Distance(corners>0?bends[corners-1]:start,end);
            for(int i=0;i<corners;i++) total+=Vector3.Distance(bends[i],i==0?start:bends[i-1]);
            int leg=0;
            var a=start;
            float passed=0;
            for(int i=1;i<Nodes-1;i++)
            {
                float at=total*i/(Nodes-1);
                Vector3 b;
                float span;
                while(true)
                {
                    b=leg<corners?bends[leg]:end;
                    span=Vector3.Distance(a,b);
                    if(at<=passed+span || leg>=corners) break;
                    passed+=span;
                    a=b;
                    leg++;
                }
                // Move the past along with it. Otherwise the correction becomes speed
                // and a line that has just gone taut whips off the other way.
                var shift=(Vector3.Lerp(a,b,span>1e-4f?(at-passed)/span:0)-now[i])*strength;
                now[i]+=shift;
                was[i]+=shift;
            }
        }

        // Off the reel it keeps a trace of the coil it was wound in.
        void Lay(Vector3 start,Vector3 end)
        {
            laid=true;
            var lay=Vector3.Cross(end-start,Vector3.up).normalized;
            if(lay==Vector3.zero) lay=Vector3.right;
            for(int i=0;i<Nodes;i++)
            {
                float t=(float)i/(Nodes-1);
                now[i]=was[i]=Vector3.Lerp(start,end,t)+(lay*Sin(t*9)+Vector3.down*(1.5f+Cos(t*9)))*(.05f*Sin(PI*t));
            }
            // Somebody first seen outside has theirs round the hull already.
            if(corners>0) Straighten(start,end,1);
        }

        // Drawn after the hands and the suit have their final pose. The tail
        // runs from the hands back to the reel.
        internal void Draw(Vector3 end,Vector3 spool,Quaternion wear,Vector3 rail,Camera eye)
        {
            if(On==Rail.None) return;
            if(!mesh) Build();
            if(!root.gameObject.activeSelf) root.gameObject.SetActive(true);
            now[Nodes-1]=end;
            int n=0;
            for(int i=0;i<Nodes-1;i++)
            {
                Vector3 a=now[Max(0,i-1)],b=now[i],c=now[i+1],d=now[Min(Nodes-1,i+2)];
                for(int k=0;k<Fine;k++)
                {
                    float t=(float)k/Fine,u=t*t,v=u*t;
                    path[n++]=.5f*(2*b+(c-a)*t+(2*a-5*b+4*c-d)*u+(3*b-a-3*c+d)*v);
                }
            }
            path[n++]=end;
            // The hook turns on its bar to face where the line leaves, and the
            // line is spliced to the eye at its tail.
            hook.localPosition=Hook(On);
            var bar=root.TransformDirection(rail);
            var flat=Vector3.ProjectOnPlane(root.TransformDirection(path[2*Fine]-path[0]),bar);
            if(flat.sqrMagnitude>1e-5f)
                hook.rotation=Quaternion.Slerp(hook.rotation,Quaternion.LookRotation(flat,bar),.12f);
            var splice=root.InverseTransformPoint(hook.TransformPoint(0,0,.110f))-path[0];
            for(int i=0;i<3*Fine;i++) path[i]+=splice*(1-SmoothStep(0,1,(float)i/(3*Fine)));
            // Behind the hands it hangs in the turns the slack has taken. Without
            // hands both ends of that part are the same place.
            for(int i=0;i<LineSlack.Nodes-1;i++)
                for(int k=1;k<=Loose/(LineSlack.Nodes-1);k++)
                    path[n++]=slack.Live ? slack.At(i,(float)k*(LineSlack.Nodes-1)/Loose) : end;
            for(int k=1;k<=Tail-Loose;k++) path[n++]=hips+wear*Belly(round*(1-(float)k/(Tail-Loose)));
            Tube(eye);
            // The light a sunlit suit and hull give back, as on the gloves. None at night.
            var fill=(Color)Shader.GetGlobalVector(SuitBounce)*.4f;
            sleeve.SetColor(Glow,fill);
            bead.SetColor(Glow,fill);
            reel.SetPositionAndRotation(root.TransformPoint(spool),root.rotation*wear);
        }

        void Tube(Camera eye)
        {
            // Never thinner than a pixel or so, or a line this fine would break
            // up into dots a few metres away.
            var view=root.InverseTransformPoint(eye.transform.position);
            float grain=2*Tan(eye.fieldOfView*.5f*Deg2Rad)/Max(1,eye.pixelHeight);
            float passed=0;
            var axis=Vector3.right;
            for(int i=0;i<Rings;i++)
            {
                if(i>0) passed+=Vector3.Distance(path[i],path[i-1]);
                along[i]=passed;
                var tangent=path[Min(i+1,Rings-1)]-path[Max(i-1,0)];
                tangent=tangent.sqrMagnitude>1e-10f?tangent.normalized:Vector3.forward;
                axis=Vector3.ProjectOnPlane(axis,tangent);
                if(axis.sqrMagnitude<1e-6f) axis=Vector3.Cross(tangent,Abs(tangent.y)<.9f?Vector3.up:Vector3.right);
                axis.Normalize();
                Round(i*Ring,path[i],axis,Vector3.Cross(tangent,axis),Max(Core,grain*.62f*Vector3.Distance(view,path[i])),passed/.0092f);
                axes[i]=axis;
            }
            // Dyed strands every five metres show how much is out. They are the rope's
            // own, so the band has its weave, its bends and all but its thickness.
            int at=1;
            for(int b=0;b<Beads;b++)
                for(int r=0;r<BeadRings;r++)
                {
                    float place=5*(b+1), far=grain*Vector3.Distance(view,path[at]);
                    place=Min(passed,place+Max(.025f,far*1.6f)*(2f*r/(BeadRings-1)-1));
                    while(at<Rings-1 && along[at]<place) at++;
                    float t=InverseLerp(along[at-1],along[at],place);
                    var tangent=(path[at]-path[at-1]).normalized;
                    var side=Vector3.ProjectOnPlane(Vector3.Lerp(axes[at-1],axes[at],t),tangent).normalized;
                    Round((Rings+b*BeadRings+r)*Ring,Vector3.Lerp(path[at-1],path[at],t),side,Vector3.Cross(tangent,side),
                        Max(Core,far*.62f)*1.03f,place/.0092f);
                }
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0,weave);
            mesh.RecalculateBounds();
        }

        void Round(int first,Vector3 at,Vector3 axis,Vector3 other,float radius,float v)
        {
            for(int j=0;j<Ring;j++)
            {
                var out_=axis*circle[j].x+other*circle[j].y;
                normals[first+j]=out_;
                vertices[first+j]=at+out_*radius;
                weave[first+j]=new(4f*j/Sides,v);
            }
        }

        void Build()
        {
            mesh=new Mesh{name="Lifeline"};
            mesh.MarkDynamic();
            mesh.vertices=vertices;
            for(int j=0;j<Ring;j++) circle[j]=new(Cos(2*PI*j/Sides),Sin(2*PI*j/Sides));
            int[] Skin(int first,int rings)
            {
                var faces=new int[(rings-1)*Sides*6];
                int k=0;
                for(int i=0;i<rings-1;i++)
                    for(int j=0;j<Sides;j++)
                    {
                        int a=first+i*Ring+j;
                        faces[k++]=a; faces[k++]=a+1; faces[k++]=a+Ring;
                        faces[k++]=a+1; faces[k++]=a+Ring+1; faces[k++]=a+Ring;
                    }
                return faces;
            }
            var lights=new int[Beads*(BeadRings-1)*Sides*6];
            for(int i=0;i<Beads;i++) Skin((Rings+i*BeadRings)*Ring,BeadRings).CopyTo(lights,i*(BeadRings-1)*Sides*6);
            mesh.subMeshCount=2;
            mesh.SetTriangles(Skin(0,Rings),0);
            mesh.SetTriangles(lights,1);
            var tube=new GameObject("Cord");
            tube.transform.SetParent(root,false);
            tube.AddComponent<MeshFilter>().sharedMesh=mesh;
            var cord=tube.AddComponent<MeshRenderer>();
            braid=TrikeHose.Braid(0xf0e6cf);
            sleeve=TrikeHose.Finish("Safety line",Color.white,0,.36f);
            sleeve.SetTexture("_BaseMap",braid);
            dyed=TrikeHose.Braid(0xe07a35);
            bead=TrikeHose.Finish("Line mark",Color.white,0,.36f);
            bead.SetTexture("_BaseMap",dyed);
            foreach(var (cloth,strands) in new[]{(sleeve,braid),(bead,dyed)})
            {
                cloth.EnableKeyword("_EMISSION");
                cloth.SetTexture("_EmissionMap",strands);
            }
            cord.sharedMaterials=new[]{sleeve,bead};

            const int Rubber=0,Alloy=1,Orange=3,Steel=4;
            var c=new FreightCasting();
            // A long oval that closes round the bar, with its gate on one side.
            var across=Quaternion.Euler(0,90,0);
            c.Body(Steel,new(-27,0,26),12,14,96,6,3);
            c.Body(Steel,new(0,0,-22),12,14,56,6,3,across);
            c.Body(Steel,new(0,0,74),12,14,56,6,3,across);
            c.Body(Orange,new(27,0,26),11,13,74,5.5f,3);
            c.Body(Steel,new(27,0,-12),14,17,16,7,3);
            c.Body(Steel,new(27,0,64),14,17,16,7,3);
            c.Body(Rubber,new(27,0,26),13,15,22,6.5f,2);
            c.Body(Alloy,new(0,0,90),24,24,24,12,3);
            c.Body(Steel,new(0,0,106),16,16,18,8,3);
            hookCast=new Stamp("Lifeline hook",c);
            hook=hookCast.Instance(root);

            // A drum on the belt, its axle across the hips, with a guide for the line.
            c.Body(Alloy,new(0,0,0),104,104,40,52,6,across);
            c.Body(Orange,new(-24,0,0),88,88,9,44,4,across);
            c.Body(Orange,new(24,0,0),88,88,9,44,4,across);
            c.Body(Steel,new(-30,0,0),30,30,6,15,3,across);
            c.Body(Steel,new(30,0,0),30,30,6,15,3,across);
            c.Body(Rubber,new(0,0,-46),92,74,22,14,7);
            c.Body(Alloy,new(0,18,50),30,30,26,9,4);
            c.Body(Steel,new(0,18,64),20,20,8,10,3);
            for(int i=0;i<3;i++) c.Body(Rubber,new(-29,24*Cos(i*2.094f),24*Sin(i*2.094f)),13,13,5,6.5f,1.5f,across);
            reelCast=new Stamp("Lifeline reel",c);
            reel=reelCast.Instance(root);
        }

        public void Dispose()
        {
            hookCast.Dispose();
            reelCast.Dispose();
            if(root) UnityEngine.Object.Destroy(root.gameObject);
            foreach(var item in new UnityEngine.Object[]{mesh,braid,dyed,sleeve,bead}) if(item) UnityEngine.Object.Destroy(item);
        }
    }

    public sealed partial class BoardingSteps
    {
        // The forward grab handle in the recess outside the seal.
        internal static readonly Vector3 SafetyRail=new(3.196f,.96f,-3.285f);
    }

    public sealed partial class CargoRamp
    {
        internal static readonly Vector3 SafetyRail=new(1.795f,1.16f,-17.40f);
    }
}
