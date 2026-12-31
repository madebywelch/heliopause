using System;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    internal static class Dawnflush
    {
        internal const int Side=16, Step=2, Row=Side/Step+1;
        const int Border=4/Step, Width=Row+2*Border;

        // Same exposed salt pan as OchreAir.Source. On the pan, drier
        // ground is sealed salt. Outside it, only firm moist soil can wick.
        internal static bool Firm(float sand,float rock,float moisture) =>
            sand==0 && rock<=.55f && moisture>=.5f;

        // WetChecks, Chino clay, dry air. At most 47 cm to uncrusted
        // brine gives four continuous hours on all ten reference mornings.
        internal static bool Supplied(float depth,float peak) => depth<=.47f && peak<=75;

        internal static float Colour(double x,double z,float ground,double epoch)
        {
            double lat=x/Radius,lon=z/Radius;
            var day=WorldClimate.DayAt(WorldClimate.Way(World,epoch),World,lat,lon,ground);
            float t=day.At(0);
            if(day.Sun()<=0 || t<=0 || t>=40) return 0;
            var prior=WorldClimate.DayAt(WorldClimate.Way(World,epoch-600),World,lat,lon,ground);
            float start=prior.At(0);
            if(start>=t) return 0;
            float thaw=Mathf.Clamp01(t/(t-start));
            float light=Mathf.Clamp01(day.Sun()/Mathf.Max(.00001f,day.Sun()-prior.Sun()));
            return Mathf.Min(thaw,light)*Mathf.InverseLerp(40,32,t);
        }

        internal sealed class Survey
        {
            readonly Habitat[] bed=new Habitat[Width*Width];
            readonly Vector3[] normal=new Vector3[Width*Width];
            readonly bool[] pan=new bool[Width*Width],brine=new bool[Width*Width];
            internal readonly Vector3[] points=new Vector3[Row*Row];
            internal readonly float[] cover=new float[Row*Row];

            internal int Read(int x,int z)
            {
                Array.Clear(cover,0,cover.Length);
                for(int j=0;j<Width;j++)
                for(int i=0;i<Width;i++)
                {
                    int k=j*Width+i,e=x+(i-Border)*Step,n=z+(j-Border)*Step;
                    pan[k]=brine[k]=false;
                    bed[k]=default;
                    if(!TryLand(e,n,out float deck,out normal[k])) continue;
                    var h=Habitat.Sample(e,n,deck+LandingGear.Feet[0].y,normal[k]);
                    bed[k]=h;
                    pan[k]=h.Region.Marsh>.5f;
                    brine[k]=pan[k] && h.Rock<=.55f && h.Sand<=.5f && h.Moisture>=.5f;
                }
                int count=0;
                for(int j=0;j<Row;j++)
                for(int i=0;i<Row;i++)
                {
                    int k=(j+Border)*Width+i+Border,index=j*Row+i;
                    var h=bed[k];
                    points[index]=new Vector3(i*Step,h.Ground,j*Step);
                    if(!Firm(h.Sand,h.Rock,h.Moisture) || h.Up<.95f || h.Clearance<=0 ||
                       h.Zone.Celsius is <8 or >34) continue;
                    float depth=float.PositiveInfinity;
                    int nearest=int.MaxValue;
                    bool edge=false;
                    for(int b=-Border;b<=Border;b++)
                    for(int a=-Border;a<=Border;a++)
                    {
                        if(a*a+b*b>Border*Border) continue;
                        int p=k+b*Width+a;
                        if(!pan[p] && bed[p].Clearance>0) edge=true;
                        if(brine[p] && a*a+b*b<nearest)
                        {
                            nearest=a*a+b*b;
                            depth=h.Ground-bed[p].Ground;
                        }
                    }
                    if(!edge || float.IsInfinity(depth)) continue;
                    int e=x+i*Step,n=z+j*Step;
                    var day=WorldClimate.DayAt(World,e/Radius,n/Radius,h.Ground,0);
                    if(!Supplied(depth,day.High)) continue;
                    var sun=SolarSystem.Surface(World,e/Radius,n/Radius,h.Ground,day.Sunrise+4*3600).Direction;
                    if(normal[k].x*sun.x+normal[k].z*sun.z>0) continue;
                    cover[index]=1;
                    count++;
                }
                return count;
            }
        }
    }

    public sealed partial class FloraField
    {
        internal sealed class Rim
        {
            internal Dewneck[] garden,spare;
            internal int felt;
            internal int x=int.MinValue,z;
            internal Mesh mesh;
            internal float ground;
        }

        internal readonly Rim[] rims=new Rim[9];
        Dawnflush.Survey rimSurvey;
        Material flush;
        MaterialPropertyBlock rimProperties;
        (uint seed,int digs,int strokes,int pads) rimState;

        void ClearDawnflush()
        {
            foreach(var rim in rims)
                if(rim!=null && rim.mesh) Destroy(rim.mesh);
            Array.Clear(rims,0,rims.Length);
            if(flush) Destroy(flush);
        }

        void ShowDawnflush()
        {
            var state=(Seed(World),GroundLedger.Log(World)?.Count??0,ImpactField.Strokes(World),LandingSite.ReservationEpoch);
            if(state!=rimState)
            {
                ClearDawnflush();
                rimState=state;
            }
            const int side=Dawnflush.Side;
            var eye=game.Rotation*game.eyes.transform.position;
            int cx=(int)Math.Floor((east+eye.x)/side),cz=(int)Math.Floor((north+eye.z)/side);
            var turn=Quaternion.Inverse(game.Rotation);
            bool surveyed=false;
            for(int i=-1;i<=1;i++)
            for(int j=-1;j<=1;j++)
            {
                int a=cx+i,b=cz+j,x=a*side,z=b*side;
                var rim=rims[(a%3+3)%3+3*((b%3+3)%3)]??=new Rim();
                if(rim.x!=x || rim.z!=z)
                {
                    if(surveyed) continue;
                    surveyed=true;
                    GrowRim(rim,x,z);
                }
                if(!rim.mesh || rim.mesh.vertexCount==0) continue;
                float wet=Dawnflush.Colour(x+8,z+8,rim.ground,BinarySystem.Time);
                if(wet<=0) continue;
                if(!flush) flush=new Material(Resources.Load<Shader>("FloraDawnflush"));
                var pose=Matrix4x4.TRS(turn*new Vector3((float)(x-east),-height,(float)(z-north)),turn,Vector3.one);
                rimProperties??=new MaterialPropertyBlock();
                rimProperties.SetFloat("_Flush",wet);
                Graphics.RenderMesh(new RenderParams(flush) { layer=Sightlines.Landscape,matProps=rimProperties,
                    shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off },rim.mesh,0,pose);
            }
        }

        void GrowRim(Rim rim,int x,int z)
        {
            (rim.x,rim.z)=(x,z);
            rim.garden=rim.spare=null;
            rim.felt=0;
            if(rim.mesh) rim.mesh.Clear();
            rimSurvey??=new Dawnflush.Survey();
            if(rimSurvey.Read(x,z)==0) return;
            const int row=Dawnflush.Row;
            var uv=new Vector3[row*row];
            var faces=new System.Collections.Generic.List<int>();
            for(int k=0;k<uv.Length;k++)
            {
                var p=rimSurvey.points[k];
                double e=x+p.x,n=z+p.z;
                float cover=rimSurvey.cover[k];
                if(cover>0 && (Scoured(e,n) || Habitat.Regrowth(e,n,3)==0)) cover=0;
                rimSurvey.cover[k]=cover;
                uv[k]=new Vector3(x%256+p.x,z%256+p.z,cover);
                if(cover>0) rim.ground=p.y;
            }
            void Face(int a,int b,int c)
            {
                if(uv[a].z+uv[b].z+uv[c].z==0) return;
                faces.Add(a); faces.Add(b); faces.Add(c);
            }
            for(int j=0;j<row-1;j++)
            for(int i=0;i<row-1;i++)
            {
                int k=j*row+i;
                Face(k,k+row,k+1);
                Face(k+1,k+row,k+row+1);
            }
            if(faces.Count==0) return;
            rim.garden=Dewneck.Grow(x,z,rimSurvey);
            // Survey scratch is reused after this tile. Reserve only food
            // that no wild burrow uses, after the mesh has read the cover.
            if(rim.garden!=null)
                foreach(var neck in rim.garden)
                {
                    int k=(neck.north-z-1)/2*row+(neck.east-x-1)/2;
                    var c=rimSurvey.cover;
                    c[k]=c[k+1]=c[k+row]=c[k+row+1]=0;
                }
            rim.spare=Dewneck.Grow(x,z,rimSurvey,true);
            if(!rim.mesh) rim.mesh=new Mesh { name="Dawnflush" };
            rim.mesh.vertices=rimSurvey.points;
            rim.mesh.SetUVs(0,uv);
            rim.mesh.SetTriangles(faces,0);
        }
    }
}
