using System.Collections.Generic;
using UnityEngine;
using static Heliopause.OceanWorld;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // Cellarbread, the fungus that a living town feeds with shed Panewort skins,
    // leaf tips and dung. Its loaves lie packed in the sand 1.5 to 2 m under the
    // heart. The seed gives each its place, and the ground says which of them a cut
    // has laid open. The sand itself hides the rest of a loaf.
    internal sealed partial class ColonyField
    {
        struct Loaf
        {
            internal double east,north;
            internal float height,size;
            internal Quaternion turn;
            internal int kind;
            internal Vector4 crust; // Its colour, and how much roof hides the sky
            internal bool bare;
        }

        sealed class Garden
        {
            internal LifeTown town;
            internal Loaf[] loaves;
            internal int left;
            internal float begun,until;

            internal void Look(float wait)
            {
                left=loaves.Length;
                begun=Time.time;
                until=Max(until,begun+wait);
            }
        }

        const float Wide=1.4f;          // Radius of the garden
        const float LoafSpan=.25f,LoafRise=.085f; // Width and half the height of the common loaf
        const int LoafKinds=3,Probes=12;
        static readonly int CrustId=Shader.PropertyToID("_Crust"),ReliefId=Shader.PropertyToID("_Relief");
        readonly Dictionary<uint,Garden> gardens=new();
        readonly List<uint> left=new();
        Mesh[] loaf;
        Matrix4x4[][] loafAt;
        Vector4[][] loafCrust;
        MaterialPropertyBlock[] loafLook;

        void ClearGardens()
        {
            GroundLedger.Published-=Cut;
            gardens.Clear();
            if(loaf==null) return;
            foreach(var mesh in loaf) Object.Destroy(mesh);
            loaf=null;
        }

        void Cut(int world,double east,double north,float reach)
        {
            if(world!=Ochre) return;
            foreach(var g in gardens.Values)
                if(System.Math.Abs(east-g.town.East)<reach+Wide+.3 && System.Math.Abs(ImpactField.Wrap(north-g.town.North))<reach+Wide+.3)
                    g.Look(GroundLedger.Slide+.2f); // The bank runs on after the ground is published
        }

        // How many loaves lie open, and a sum over which and where they are.
        internal int Bread(LifeTown town,out double places)
        {
            places=0;
            int bare=0;
            if(!gardens.TryGetValue(town.Seed,out var g)) return 0;
            for(int i=0;i<g.loaves.Length;i++)
            {
                ref readonly var l=ref g.loaves[i];
                if(!l.bare) continue;
                bare++;
                places+=(i+1)*(l.east-town.East+3*(l.north-town.North)+7*(l.height-town.Height));
            }
            return bare;
        }

        static Garden Plant(LifeTown town)
        {
            var loaves=new List<Loaf>();
            const float step=.215f; // Closer than a loaf is wide, so they press on each other
            for(int layer=0;layer<3;layer++)
            for(int j=-9;j<=9;j++)
            for(int i=-9;i<=9;i++)
            {
                uint id=(uint)(layer*1000+(j+9)*20+i+9);
                float R(uint what) => Roll(town.Seed,950+what,id);
                var at=new Vector2((i+.5f*(j&1)+.33f*layer)*step,(j*.866f+.29f*layer)*step)+Bearing(Tau*R(0))*(.06f*R(1));
                if(at.sqrMagnitude>Wide*Wide || R(2)>.85f) continue;
                float baked=R(3);
                Vector4 crust=Vector3.Lerp(new(.74f,.64f,.48f),new(.43f,.20f,.075f),Pow(baked,1.3f));
                loaves.Add(new Loaf {
                    east=town.East+at.x,north=ImpactField.Wrap(town.North+at.y),
                    height=town.Height-1.59f-.16f*layer+.05f*(R(4)-.5f),
                    size=Lerp(.8f,1.2f,R(5)),kind=(int)(R(6)*LoafKinds)%LoafKinds,crust=crust,
                    turn=Quaternion.Euler(50*(R(7)-.5f),360*R(8),50*(R(9)-.5f))
                });
            }
            var g=new Garden {town=town,loaves=loaves.ToArray()};
            g.Look(0);
            return g;
        }

        // Ask the ground about a few loaves a frame, only after it has moved.
        static void Probe(Garden g)
        {
            if(g.left==0)
            {
                if(g.begun>=g.until) return;
                g.left=g.loaves.Length;
                g.begun=Time.time;
            }
            for(int n=0;n<Probes && g.left>0;n++)
            {
                ref var l=ref g.loaves[--g.left];
                // Deeper than its own back it is still buried. With air under its
                // middle the sand that held it is gone, and so is the loaf.
                l.bare=GroundLedger.Gap(l.east,l.height,l.north) is float gap && gap>-LoafRise*l.size && gap<.04f;
                if(l.bare) l.crust.w=1-Clamp01(GroundLedger.Sky(l.east,l.height+.15f,l.north));
            }
        }

        // A garden out of sight is forgotten. The seed plants the same one again.
        void Leave()
        {
            left.Clear();
            foreach(var (seed,g) in gardens) if(!cellars.Contains(g.town)) left.Add(seed);
            foreach(uint seed in left) gardens.Remove(seed);
        }

        void Gardens(Vector3 eye)
        {
            foreach(var town in cellars)
            {
                if(!town.Alive) continue;
                if(!gardens.TryGetValue(town.Seed,out var g))
                {
                    if(gardens.Count==0)
                    {
                        GroundLedger.Published-=Cut;
                        GroundLedger.Published+=Cut;
                    }
                    gardens[town.Seed]=g=Plant(town);
                }
                Probe(g);
                Serve(g,eye);
            }
        }

        void Serve(Garden g,Vector3 eye)
        {
            var middle=Surface(g.town.East,g.town.North,g.town.Height-1.75f,Vector3.up,game).GetPosition();
            var bounds=new Bounds(middle,Vector3.one*(2*Wide+1));
            if((middle-eye).sqrMagnitude>45*45 || !GeometryUtility.TestPlanesAABB(frustum,bounds)) return;
            System.Span<int> count=stackalloc int[LoafKinds];
            for(int i=0;i<g.loaves.Length;i++)
            {
                ref readonly var l=ref g.loaves[i];
                if(!l.bare) continue;
                if(loaf==null) Bake(g.loaves.Length);
                int n=count[l.kind]++;
                loafAt[l.kind][n]=Surface(l.east,l.north,l.height,Vector3.up,game)*Matrix4x4.TRS(Vector3.zero,l.turn,Vector3.one*l.size);
                loafCrust[l.kind][n]=l.crust;
            }
            for(int k=0;k<LoafKinds;k++)
            {
                if(count[k]==0) continue;
                var bread=render;
                bread.worldBounds=bounds;
                bread.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.On;
                bread.matProps=loafLook[k];
                loafLook[k].SetVectorArray(CrustId,loafCrust[k]);
                Graphics.RenderMeshInstanced(bread,loaf[k],0,loafAt[k],count[k]);
            }
        }

        void Bake(int most)
        {
            loaf=new Mesh[LoafKinds];
            loafAt=new Matrix4x4[LoafKinds][];
            loafCrust=new Vector4[LoafKinds][];
            loafLook=new MaterialPropertyBlock[LoafKinds];
            most=Max(most,512); // The circle holds some 380 of them
            for(int k=0;k<LoafKinds;k++)
            {
                loaf[k]=Dough((uint)k);
                loafAt[k]=new Matrix4x4[most];
                loafCrust[k]=new Vector4[most];
                loafLook[k]=new MaterialPropertyBlock();
                loafLook[k].SetVector(SoilId,new Vector4(1,1,1,0));
                loafLook[k].SetFloat(ReliefId,.0035f);
            }
        }

        // A flat ball of knobs that press on each other, as the comb of a termite
        // garden grows. The seams between them are dark, some knobs are browner.
        static Mesh Dough(uint kind)
        {
            const int knobs=30,side=22;
            var knob=new Vector3[knobs];
            for(int i=0;i<knobs;i++)
            {
                float y=1-(2*i+1f)/knobs,a=i*2.39996f+kind;
                knob[i]=(new Vector3(Sqrt(1-y*y)*Cos(a),y,Sqrt(1-y*y)*Sin(a))+
                    .7f*new Vector3(Roll(kind,1,(uint)i)-.5f,Roll(kind,2,(uint)i)-.5f,Roll(kind,3,(uint)i)-.5f)).normalized;
            }
            Vector3 Skin(Vector3 d,out float seam,out int own)
            {
                d.Normalize();
                float first=9,second=9;
                own=0;
                for(int i=0;i<knobs;i++)
                {
                    float far=(d-knob[i]).magnitude/Lerp(.65f,1.45f,Roll(kind,4,(uint)i));
                    if(far<first) (second,first,own)=(first,far,i);
                    else if(far<second) second=far;
                }
                seam=1-SmoothStep(0,1,(second-first)/.17f);
                float r=.80f+.20f*Sqrt(Max(0,1-first*first/.36f))-.05f*seam+.09f*Sin(3*d.x+2*d.z+kind);
                return new Vector3(d.x*LoafSpan*.5f,d.y*LoafRise*1.1f,d.z*LoafSpan*.5f)*r;
            }
            const int row=side+1;
            var points=new Vector3[6*row*row];
            var normals=new Vector3[points.Length];
            var colours=new Color[points.Length];
            var faces=new int[6*side*side*6];
            int f=0;
            for(int s=0;s<6;s++)
            {
                var w=Vector3.zero;
                w[s%3]=s<3?1:-1;
                var u=new Vector3(w.y,w.z,w.x);
                var v=Vector3.Cross(w,u);
                for(int j=0;j<row;j++)
                for(int i=0;i<row;i++)
                {
                    int n=s*row*row+j*row+i;
                    var d=(w+u*Tan((2f*i/side-1)*PI/4)+v*Tan((2f*j/side-1)*PI/4)).normalized;
                    points[n]=Skin(d,out float seam,out int own);
                    // Both sides of an edge of the cube get the same normal this way.
                    var a=Vector3.Cross(d,Abs(d.y)<.9f?Vector3.up:Vector3.right).normalized;
                    var b=Vector3.Cross(d,a);
                    const float e=.03f;
                    normals[n]=Vector3.Cross(Skin(d+a*e,out _,out _)-Skin(d-a*e,out _,out _),
                        Skin(d+b*e,out _,out _)-Skin(d-b*e,out _,out _)).normalized;
                    colours[n]=new Color(.55f*seam,0,.7f*Roll(kind,5,(uint)own)*(1-.5f*seam),1);
                    if(i==side || j==side) continue;
                    // u, v and w are right handed, so this order faces out in Unity.
                    (faces[f++],faces[f++],faces[f++],faces[f++],faces[f++],faces[f++])=(n,n+1,n+row,n+1,n+row+1,n+row);
                }
            }
            var mesh=new Mesh {name="Cellarbread",vertices=points,normals=normals,colors=colours,triangles=faces,hideFlags=HideFlags.HideAndDontSave};
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
