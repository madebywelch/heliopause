using System;
using System.Collections.Generic;
using int2=Unity.Mathematics.int2;
using UnityEngine;
using static Heliopause.OceanWorld;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // One release switch for the reed and Stitchcase (hp-dmeu1).
    internal static class PipereedPair
    {
        internal static bool Arrived=true;
    }

    // Pipereed, the reed of Vesper's stream mouths, approved in hp-pn6gl. One mesh is a
    // clump: olive stems with copper joints that lean out from a shared crown, broken
    // dry stems between them, and the runners that carry the bed on. Every part keeps
    // its number through all three resolutions, so Pipereed.shader can narrow it in one
    // while it widens in the next and nothing pops.
    internal static class Pipereed
    {
        internal const int Forms=4, Details=3;
        // ReliefOutlet extrema over the orbit at a connected mouth. Salt is a
        // fraction of seawater. The reed tolerates half (hp-0x5xa). Eggs have
        // their own limit upstream. Reject freezing water even in a warm zone.
        internal static bool Site(int world,int revision,bool connected,float depth,float mean,
            double coldWater,double lowFlow,double highSalt,bool breakers) =>
            PipereedPair.Arrived && world==0 && revision>=2 && connected && !breakers &&
            depth>0 && depth<=.8f && mean>1 && float.IsFinite(mean) &&
            coldWater>0 && double.IsFinite(coldWater) && lowFlow>0 && double.IsFinite(lowFlow) &&
            highSalt>=0 && highSalt<=.5;

        // One orbit's submerged litter at a bed. Rebuild from the same clump
        // count and cumulative feeding on either peer, independent of visits.
        // Assume each broken stem leaves 5 g below water. The rest rots before
        // the next cohort. No standing dry stalks enter the feeding budget.
        const int BrokenStems=2;
        internal static long LitterMg(int submergedClumps,long eatenMg) =>
            PipereedPair.Arrived && submergedClumps>0 && eatenMg>=0
                ? Math.Max(0,5000L*BrokenStems*submergedClumps-eatenMg) : 0;

        // What the shader reads from blade.w.
        const int StemPart=0, LeafPart=1, HeadPart=2, StubPart=3, RunnerPart=4;
        const int Curve=20;

        static readonly Color Low=new(.225f,.235f,.040f), High=new(.135f,.205f,.040f), Gold=new(.56f,.33f,.085f),
            Leaf=new(.075f,.150f,.034f), Straw=new(.52f,.40f,.21f), Root=new(.27f,.23f,.075f);

        internal static Mesh Build(int form,int detail) => new Body(form,detail).Finish();

        // One green stem of a clump near by, for whatever climbs it. Metres of an unscaled
        // clump, counted along the stem from the bed.
        internal sealed class Stalk
        {
            readonly Vector3[] line,axis;
            readonly float girth;
            internal readonly float Length,Phase;
            internal Stalk(Vector3[] line,Vector3[] axis,float length,float girth,float phase) =>
                (this.line,this.axis,Length,this.girth,Phase)=(line,axis,length-Buried,girth,phase);
            internal Vector3 Foot => new(line[0].x,0,line[0].z);
            internal float Radius(float along) => girth*Lerp(1,.50f,(along+Buried)/(Length+Buried));
            internal void At(float along,out Vector3 point,out Vector3 way)
            {
                float x=Clamp((along+Buried)/(Length+Buried),0,.999f)*Curve;
                int i=(int)x;
                point=Vector3.Lerp(line[i],line[i+1],x-i);
                way=Vector3.Lerp(axis[i],axis[i+1],x-i).normalized;
            }
        }

        const float Buried=.06f;
        static readonly Stalk[][] stalks=new Stalk[Forms][];
        internal static Stalk[] Stalks(int form) => stalks[form]??=new Body(form,0).stalks.ToArray();

        internal static Material Skin() =>
            new(Resources.Load<Shader>("Pipereed")) {name="Pipereed",enableInstancing=true,hideFlags=HideFlags.DontSave};

        static Vector3 Ray(float a) => new(Sin(a),0,Cos(a));

        sealed class Body
        {
            readonly List<Vector3> points=new(), axes=new();
            readonly List<Color> tints=new();
            readonly List<Vector4> blades=new(), stems=new(), sides=new();
            readonly List<int> faces=new();
            internal readonly List<Stalk> stalks=new();
            readonly System.Random random;
            readonly string name;

            float Draw(float a,float b) => a+(b-a)*(float)random.NextDouble();

            // A point on the middle line of a part. The shader spreads it to both sides.
            // Side is where a leaf spreads, and zero for what is round and turns to the eye.
            void Point(Vector3 p,Vector3 axis,Color tint,float id,float across,float along,float half,int part,
                Vector3 foot,float held,float phase,Vector3 side,float lever)
            {
                tint.a=id;
                points.Add(p); axes.Add(axis); tints.Add(tint);
                blades.Add(new Vector4(across,along,half,part));
                stems.Add(new Vector4(foot.x,foot.z,held,phase));
                sides.Add(new Vector4(side.x,side.y,side.z,lever));
            }

            void Strip(int first,int parts,bool pointed)
            {
                for(int i=0;i<parts;i++)
                {
                    int v=first+2*i;
                    faces.Add(v); faces.Add(v+2); faces.Add(v+1);
                    if(!pointed || i<parts-1) { faces.Add(v+1); faces.Add(v+2); faces.Add(v+3); }
                }
            }

            // Every number is drawn at each resolution, also for a part that is left out.
            internal Body(int form,int detail)
            {
                random=new System.Random(733+form);
                name=$"Pipereed {form}.{detail}";
                const int count=7;
                for(int i=0;i<count;i++)
                {
                    float around=i*2.39996f+form+Draw(-.3f,.3f), out_=.05f+.30f*Sqrt((i+.5f)/count);
                    float length=Draw(1.25f,1.72f)*(i==count-1 ? .72f : 1), lean=.04f+.30f*out_+Draw(0,.07f), arch=Draw(.18f,.42f);
                    float girth=Draw(.0125f,.0165f)*Sqrt(length/1.6f), phase=(i+Draw(.1f,.9f))/count, id=Frac(i*.618f+.13f);
                    bool flowers=i<5;
                    Stem(Ray(around)*out_,around+Draw(-.5f,.5f),length,lean,arch,girth,phase,id,flowers,detail,i);
                }
                for(int i=0;i<BrokenStems;i++)
                    Stub(Ray(Draw(0,2*PI))*Draw(.10f,.30f),Draw(.42f,.95f),Draw(.05f,.22f),Draw(0,2*PI),Frac(.41f+.5f*i),detail);
                for(int i=0;i<2;i++) Runner(i*2.6f+form*1.3f+Draw(-.4f,.4f),Frac(.77f+.5f*i),detail);
            }

            static float Frac(float x) => x-Floor(x);

            void Stem(Vector3 foot,float bearing,float length,float lean,float arch,float girth,float phase,float id,bool flowers,int detail,int number)
            {
                var way=Ray(bearing);
                var flat=Vector3.Cross(Vector3.up,way);
                float head=flowers ? Draw(.42f,.58f) : .10f;
                // The middle line, first the stem, then the head that hangs over.
                var line=new Vector3[2*Curve+1];
                var axis=new Vector3[2*Curve+1];
                line[0]=foot+Vector3.down*Buried;
                for(int i=0;i<=2*Curve;i++)
                {
                    float s=Min(1,i/(float)Curve), h=Max(0,i/(float)Curve-1);
                    float a=lean+arch*s*s*s+(flowers ? 1.75f : .5f)*h*(2-h);
                    axis[i]=Vector3.up*Cos(a)+way*Sin(a);
                    if(i<2*Curve) line[i+1]=line[i]+axis[i]*((i<Curve ? length : head)/Curve);
                }
                stalks.Add(new Stalk(line,axis,length,girth,phase));
                void At(float t,out Vector3 p,out Vector3 d)
                {
                    float x=Clamp(t,0,2)*Curve;
                    int i=Min((int)x,2*Curve-1);
                    p=Vector3.Lerp(line[i],line[i+1],x-i);
                    d=Vector3.Lerp(axis[i],axis[i+1],x-i).normalized;
                }

                bool drawn=detail<2 || number<5;
                int up=detail==0 ? 6 : detail==1 ? 3 : 1, over=detail==0 && flowers ? 5 : 1, first=points.Count;
                float bold=detail==0 ? 1 : detail==1 ? 1.12f : 1.7f;
                if(drawn)
                {
                    for(int i=0;i<=up+over;i++)
                    {
                        float t=i<=up ? i/(float)up : 1+(i-up)/(float)over;
                        At(t,out var p,out var d);
                        float half=girth*bold*(t<1 ? Lerp(1,.50f,t) : Lerp(.42f,.07f,t-1));
                        var tint=t<=1 ? Color.Lerp(Low,High,t) : Color.Lerp(High,Gold,t-.6f);
                        for(int k=-1;k<=1;k+=2)
                            Point(p,d,tint,id,k,Min(t,1)*length+Max(0,t-1)*head,half,StemPart,foot,p.y,phase,Vector3.zero,Max(0,t-1)*head*.5f);
                    }
                    Strip(first,up+over,true);
                }

                // Leaves stand in two ranks, on opposite sides of the stem.
                float rank=bearing+Draw(-.7f,.7f);
                for(int i=0;i<3;i++)
                {
                    float t=Lerp(.42f,.97f,(i+Draw(.1f,.8f))/3), reach=Draw(.50f,.80f), wide=Draw(.0165f,.0225f);
                    float turn=rank+PI*(i&1)+Draw(-.35f,.35f), open=Draw(.35f,.62f), fall=Draw(1.35f,2.15f), twist=Draw(-.5f,.5f);
                    float own=Frac(id+.31f*(i+1));
                    if(detail==1 && i==0 || detail==2 && (i!=2 || number>=5)) continue;
                    At(t,out var p,out _);
                    float held=p.y;
                    var ray=Ray(turn);
                    var side=Vector3.Cross(Vector3.up,ray);
                    int parts=detail==0 ? 6 : 2;
                    first=points.Count;
                    float broad=wide*(detail==0 ? 1 : detail==1 ? 1.8f : 4.2f);
                    for(int j=0;j<=parts;j++)
                    {
                        float s=j/(float)parts, a=open+fall*Pow(s,1.3f), roll=twist*s;
                        var d=Vector3.up*Cos(a)+ray*Sin(a);
                        var spread=side*Cos(roll)+Vector3.Cross(d,side)*Sin(roll);
                        float half=broad*Lerp(.45f,1,SmoothStep(0,1,s*4))*Sqrt(1-s*s*s);
                        for(int k=-1;k<=1;k+=2)
                            Point(p,d,Leaf*(.85f+.3f*own),own,j==parts ? 0 : k,s,half,LeafPart,foot,held,phase,spread,s*reach);
                        // Many short steps, so a coarse leaf ends where the fine one does.
                        for(int m=0;m<8 && j<parts;m++)
                        {
                            float q=(j+(m+.5f)/8)/parts, b=open+fall*Pow(q,1.3f);
                            p+=(Vector3.up*Cos(b)+ray*Sin(b))*(reach/(8*parts));
                        }
                    }
                    Strip(first,parts,true);
                }

                if(!flowers) return;
                // Spikelets hang from the bent head as two curtains that stand apart.
                float hang=Draw(.105f,.140f);
                for(int c=0;c<(detail==0 ? 2 : 1);c++)
                {
                    int parts=detail==0 ? 5 : detail==1 ? 2 : 1;
                    float swing=detail==0 ? c==0 ? .55f : -.55f : .1f, own=c==0 ? id : Frac(id+.5f);
                    first=points.Count;
                    for(int j=0;j<=parts;j++)
                    {
                        float s=j/(float)parts;
                        At(1+s,out var p,out var d);
                        var drop=(Vector3.down+d*.55f+flat*swing).normalized;
                        // Short where the head begins, longest behind the middle.
                        float half=.5f*hang*(detail==0 ? 1 : detail==1 ? .85f : .70f)*(detail==2 ? 1 : Lerp(.30f,1,Sin(PI*Min(1,.04f+.80f*s))));
                        for(int k=-1;k<=1;k+=2)
                            Point(p+drop*half,d,Gold*(.88f+.24f*phase),own,k,s*head/.5f+c*3,half,HeadPart,foot,p.y,phase,drop,s*head*.5f);
                    }
                    Strip(first,parts,false);
                }
            }

            // Last year's stem, hollow and broken off. Near by one can look into it.
            void Stub(Vector3 foot,float tall,float lean,float bearing,float id,int detail)
            {
                const int around=5;
                var axis=(Vector3.up+Ray(bearing)*lean).normalized;
                var u=Vector3.Cross(axis,Vector3.forward).normalized;
                var v=Vector3.Cross(u,axis);
                var jag=new float[around];
                for(int i=0;i<around;i++) jag[i]=Draw(-.05f,.04f);
                const float radius=.0135f;
                if(detail==2) return;
                int first=points.Count;
                if(detail==1)
                {
                    for(int i=0;i<2;i++)
                    for(int k=-1;k<=1;k+=2)
                    {
                        var p=foot+Vector3.down*.03f+axis*(i*tall);
                        Point(p,axis,Straw,id,k,i*tall,radius*1.1f,StubPart,foot,p.y,0,Vector3.zero,0);
                    }
                    Strip(first,1,false);
                    return;
                }
                for(int i=0;i<=around;i++)
                {
                    float a=2*PI*i/around;
                    var n=u*Cos(a)+v*Sin(a);
                    for(int k=0;k<2;k++)
                    {
                        var p=foot+Vector3.down*.03f+axis*(k*(tall+jag[i%around]));
                        // Spread by the shader like a leaf, from the middle to one side.
                        Point(p,axis,Straw,id,1,k*(tall+jag[i%around]),radius,StubPart,foot,p.y,0,n,0);
                    }
                }
                Strip(first,around,false);
            }

            // A runner creeps over the bed and lets roots down where a stem will rise.
            void Runner(float bearing,float id,int detail)
            {
                float reach=Draw(.55f,.85f), bow=Draw(-.5f,.5f);
                if(detail>0) return;
                var way=Ray(bearing);
                var flat=Vector3.Cross(Vector3.up,way);
                const int parts=4;
                int first=points.Count;
                Vector3 At(float s) => way*(.10f+reach*s)+flat*(bow*s*s*reach)+Vector3.up*(.045f*Abs(Sin(2.2f*PI*s+.6f))+.006f);
                for(int i=0;i<=parts;i++)
                {
                    float s=i/(float)parts;
                    var p=At(s);
                    var d=(At(s+.05f)-At(s-.05f)).normalized;
                    for(int k=-1;k<=1;k+=2)
                        Point(p,d,Root,id,k,s*reach,Lerp(.0125f,.004f,s),RunnerPart,p,p.y,0,Vector3.zero,0);
                }
                Strip(first,parts,true);
                for(int i=0;i<2;i++)
                {
                    var from=At(.25f+.40f*i);
                    var to=from+Ray(bearing+(i%2==0 ? 1 : -1)*1.2f)*.09f;
                    to.y=-.02f;
                    var d=(to-from).normalized;
                    first=points.Count;
                    for(int j=0;j<2;j++)
                    for(int k=-1;k<=1;k+=2)
                    {
                        var p=j==0 ? from : to;
                        Point(p,d,Root*.8f,id,k,.05f,j==0 ? .0032f : .0008f,RunnerPart,p,p.y,0,Vector3.zero,0);
                    }
                    Strip(first,1,true);
                }
            }

            internal Mesh Finish()
            {
                var mesh=new Mesh {name=name,hideFlags=HideFlags.DontSave};
                mesh.SetVertices(points); mesh.SetNormals(axes); mesh.SetColors(tints);
                mesh.SetUVs(0,blades); mesh.SetUVs(1,stems); mesh.SetUVs(2,sides);
                mesh.SetTriangles(faces,0);
                mesh.bounds=new Bounds(new Vector3(0,1,0),new Vector3(3,2.8f,3));
                return mesh;
            }
        }
    }

    public sealed partial class FloraField
    {
        internal const int ReedEast=69612, ReedNorth=-1045360;
        PipereedBed reeds;
        List<int2> reedChannel;
        float[] reedHeights;
        StitchcaseBed stitchcase;
        internal double ReedPhase { get; private set; }
        double reedTime=double.NaN;
        (int larvae,int empty,long eatenMg) reedCases;
        long reedLitter;

        internal static float ReedDry
        {
            get
            {
                var season=LifeClock.Season(0,BinarySystem.Time,out float through);
                return season switch
                {
                    LifeSeason.Thinning => SmoothStep(0,1,through),
                    LifeSeason.Hard => 1,
                    LifeSeason.Greenup => SmoothStep(1,0,through),
                    _ => 0
                };
            }
        }

        // MouthChecks.Season measured eight wet contact vertices with no
        // breakers. The coarser shore lattice misses the first two. Only
        // these two are fresh enough for eggs, so use the contact bed here.
        static List<PipereedBed.Clump> SurveyReeds(out List<int2> reedChannel,out float[] reedHeights)
        {
            reedHeights=null;
            reedChannel=ReliefOutlet.Trace();
            if(reedChannel==null) return null;
            int egg=reedChannel.FindIndex(p=>ReliefOutlet.Depth(p)>0);
            int last=egg+7;
            bool connected=reedChannel.Count==67 && egg>=1 && last<reedChannel.Count &&
                reedChannel[egg].Equals(new int2(ReedEast,ReedNorth)) &&
                reedChannel[egg+2].Equals(new int2(69612,-1045368)) &&
                reedChannel[last].Equals(new int2(69604,-1045380));
            if(!connected) return null;

            reedHeights=new float[reedChannel.Count];
            for(int i=0;i<reedChannel.Count;i++)
            {
                var p=reedChannel[i];
                reedHeights[i]=IntactHeight(p.x,p.y);
            }
            var flow=ReliefOutlet.Budget(reedChannel[0]);
            double eggSalt=0;
            bool eggSite=false;
            for(int i=egg;i<=last;i++)
            {
                var p=reedChannel[i];
                float bed=reedHeights[i];
                float mean=Habitat.Sample(p.x,p.y,bed,Vector3.up).Zone.Celsius;
                double salt=ReliefOutlet.SaltFraction(reedChannel,i,flow.low);
                bool site=Pipereed.Site(World,ReliefMap.Revision,connected,Waterline(p.x,p.y)-OpenOcean.Draft-bed,mean,
                    ReliefOutlet.ColdWater(p),flow.low,salt,breakers:false);
                if(i==egg) (eggSite,eggSalt)=(site,salt);
                if(!site || (i>=egg+2 && !StitchcaseBed.Supports(eggSite,site,i>egg,eggSalt,salt))) return null;
            }

            var roots=new List<PipereedBed.Clump>(ReedSlots);
            // Six contiguous clumps. Keep the two deeper vertices as downstream controls.
            for(int i=egg;i<egg+6;i++)
            {
                var p=reedChannel[i];
                uint state=SiteSeed(0,p.x,p.y)|1;
                var at=new Vector3(p.x-ReedEast,reedHeights[i],p.y-ReedNorth);
                roots.Add(new PipereedBed.Clump(at,360*Draw(ref state),.78f+.40f*Draw(ref state),
                    (int)(Draw(ref state)*Pipereed.Forms)));
            }
            return roots;
        }

        void SurveyReeds()
        {
            var roots=SurveyReeds(out reedChannel,out reedHeights);
            if(roots==null) return;
            reeds=new PipereedBed(ReedEast,ReedNorth);
            reeds.clumps.AddRange(roots);
            stitchcase=new StitchcaseBed(reeds.clumps.Count,ReedEast,ReedNorth);
        }

        static bool FlowIntact(List<int2> reedChannel,float[] reedHeights)
        {
            // At a contact vertex this is OceanWorld.Height with the intact
            // term cached. It also works for a host far outside streaming range.
            if(GroundLedger.Current!=null || ImpactField.Count!=0)
                for(int i=0;i<reedChannel.Count;i++)
                {
                    var p=reedChannel[i];
                    float ground=reedHeights[i]+ImpactField.Sample(p.x,p.y);
                    if(GroundLedger.Top(p.x,p.y,ground)!=reedHeights[i]) return false;
                }
            return true;
        }

        internal sealed class ReedSurvey
        {
            List<int2> channel;
            float[] heights;
            List<PipereedBed.Clump> roots;

            internal IReadOnlyList<PipereedBed.Clump> Roots()
            {
                if(!PipereedPair.Arrived || World!=0 || ReliefMap.Revision<2 || !ReliefMap.Covers(0)) return null;
                if(channel==null) roots=SurveyReeds(out channel,out heights);
                return roots!=null && FlowIntact(channel,heights)?roots:null;
            }
        }

        // Stable donor address: ReliefOutlet.Edge and zero-based slot from
        // the egg station. At.y is absolute bed height. The surveyed census
        // stays fixed. A cut or impact invalidates the surveyed flow itself.
        internal IReadOnlyList<PipereedBed.Clump> ReedRoots(
            out (int larvae,int empty,long eatenMg) cases,out long litterMg)
        {
            cases=default;
            litterMg=0;
            if(!PipereedPair.Arrived || World!=0 || ReliefMap.Revision<2 || !ReliefMap.Covers(0)) return null;
            if(reedChannel==null) SurveyReeds();
            if(reeds==null) return null;
            if(!FlowIntact(reedChannel,reedHeights)) return null;

            // The census is identical each orbit. At resets cumulative
            // feeding at local midnight, including after a clock jump.
            double now=BinarySystem.Time;
            if(now!=reedTime)
            {
                reedTime=now;
                reedCases=stitchcase.At(now,out double phase);
                ReedPhase=phase;
                reedLitter=Pipereed.LitterMg(reeds.clumps.Count,reedCases.eatenMg);
            }
            cases=reedCases;
            litterMg=reedLitter;
            return reeds.clumps;
        }

        void DrawReeds(Vector3 camera,Quaternion inv)
        {
            if(ReliefMap.SurfaceRevision==4 && PipereedPair.Arrived) DrawMargins(camera,inv);
            const float range=PipereedBed.Gone+24;
            if(!PipereedPair.Arrived || Math.Abs(east+camera.x-ReedEast)>range ||
                Math.Abs(north+camera.z-ReedNorth)>range || Abs(height+camera.y)>range ||
                ReedRoots(out _,out _)==null) return;
            reeds.stand.Clear();
            for(int i=0;i<reeds.clumps.Count;i++)
            {
                var c=reeds.clumps[i];
                var bed=Crown(i);
                reeds.stand.Add(new PipereedBed.Clump(c.At,c.Turn,c.Scale,c.Form,
                    bed.cutYear==ReedYear?DepthAt(c.At)+.05f:0));
                if(bed.carrier!=-2) continue;
                var at=RunnerAt(bed);
                if(!WetBed(ref at)) continue;
                float growth=SmoothStep(.25f,1,(float)(BinarySystem.Time-bed.time)/RootSeconds);
                reeds.stand.Add(new PipereedBed.Clump(at,c.Turn+137,c.Scale*growth,c.Form,
                    bed.runnerYear==ReedYear?DepthAt(at)+.05f:0));
            }
            reeds.Draw(camera,game.Rotation*game.eyes.transform.forward,inv,east,north,height,ReedDry);
        }

        void ClearReeds()
        {
            inland?.Dispose();
            inland=null;
            reeds?.Dispose();
            reeds=null;
            reedChannel=null;
            reedTime=double.NaN;
            reedHeights=null;
        }
    }

    // The clumps of one belt and how they are drawn. Positions are east, height and
    // north from an anchor that stays put, so the moving origin never shifts a stem.
    internal sealed class PipereedBed : IDisposable
    {
        internal readonly struct Clump
        {
            internal readonly Vector3 At;
            internal readonly float Turn,Scale,Cut;
            internal readonly int Form;
            internal Clump(Vector3 at,float turn,float scale,int form,float cut=0) => (At,Turn,Scale,Form,Cut)=(at,turn,scale,form,cut);
        }

        // One mesh takes over from the next between .86 and 1.1 of these, in metres.
        internal const float Near=11, Middle=36, Fade=190, Gone=250;
        const int Batch=256;
        static readonly int Weight=Shader.PropertyToID("_ReedLife");

        internal readonly List<Clump> clumps=new(),stand=new();
        internal int Triangles { get; private set; }
        readonly double east,north;
        readonly Mesh[] meshes=new Mesh[Pipereed.Forms*Pipereed.Details];
        readonly Matrix4x4[][] poses=new Matrix4x4[Pipereed.Forms*Pipereed.Details][];
        readonly Vector4[][] lives=new Vector4[Pipereed.Forms*Pipereed.Details][];
        readonly int[] counts=new int[Pipereed.Forms*Pipereed.Details];
        readonly MaterialPropertyBlock block=new();
        readonly Material skin=Pipereed.Skin();

        internal PipereedBed(double east,double north)
        {
            (this.east,this.north)=(east,north);
            for(int i=0;i<meshes.Length;i++)
            {
                meshes[i]=Pipereed.Build(i/Pipereed.Details,i%Pipereed.Details);
                poses[i]=new Matrix4x4[Batch];
                lives[i]=new Vector4[Batch];
            }
        }

        // Which mesh stands at this distance, how far the coarser one has taken over,
        // and how much of the plant is left at the far edge.
        internal static int Detail(float distance,out float mix,out float whole)
        {
            whole=1-SmoothStep(0,1,InverseLerp(Fade,Gone,distance));
            int detail=distance<Near*1.1f ? 0 : 1;
            float edge=detail==0 ? Near : Middle;
            mix=SmoothStep(0,1,InverseLerp(.86f*edge,1.1f*edge,distance));
            return detail;
        }

        // Eye and origin in the surface frame of FloraField. Dry runs from 0, green, to
        // 1, the pale stand of Hard.
        internal void Draw(Vector3 eye,Vector3 ahead,Quaternion inverse,double originEast,double originNorth,float originHeight,float dry)
        {
            Triangles=0;
            var shift=new Vector3((float)(east-originEast),-originHeight,(float)(north-originNorth));
            foreach(var c in stand.Count==0?clumps:stand)
            {
                var p=c.At+shift;
                var delta=p-eye;
                float d=delta.magnitude;
                // What stands behind him can still throw its shadow past his feet.
                if(d>=Gone || Vector3.Dot(delta,ahead)<-8) continue;
                int detail=Detail(d,out float mix,out float whole);
                var pose=Matrix4x4.TRS(inverse*p,inverse*Quaternion.Euler(0,c.Turn,0),Vector3.one*c.Scale);
                // The finer mesh carries a positive weight, the coarser a negative one.
                if(mix<1) Add(c.Form*Pipereed.Details+detail,pose,(1-mix)*whole,dry,c.Cut);
                if(mix>0) Add(c.Form*Pipereed.Details+detail+1,pose,-mix*whole,dry,c.Cut);
            }
            for(int i=0;i<meshes.Length;i++) Flush(i);
        }

        void Add(int i,in Matrix4x4 pose,float weight,float dry,float cut)
        {
            int n=counts[i]++;
            poses[i][n]=pose;
            lives[i][n]=new Vector4(weight,dry,cut,0);
            Triangles+=(int)meshes[i].GetIndexCount(0)/3;
            if(counts[i]==Batch) Flush(i);
        }

        void Flush(int i)
        {
            if(counts[i]==0) return;
            block.SetVectorArray(Weight,lives[i]);
            var draw=new RenderParams(skin) {layer=Sightlines.Landscape,receiveShadows=true,shadowCastingMode=ShadowCastingMode.On,
                matProps=block,worldBounds=new Bounds(Vector3.zero,Vector3.one*2*(Gone+10))};
            Graphics.RenderMeshInstanced(draw,meshes[i],0,poses[i],counts[i]);
            counts[i]=0;
        }

        public void Dispose()
        {
            foreach(var mesh in meshes) UnityEngine.Object.Destroy(mesh);
            UnityEngine.Object.Destroy(skin);
        }
    }
}
