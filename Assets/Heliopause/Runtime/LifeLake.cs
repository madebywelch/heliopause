using System;
using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using Unity.Mathematics;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // The living lakes under the ice of Rime. They lie closed over warm rock, in
    // chains along a crack of it, and breathe through a line of mouths at each end.
    // Everything follows from the seed, so whoever comes finds the same mouths and
    // whatever lives there can ask here. Digging moves none of them.
    //   Nearest(east,north,range,out mouth)   the lake with the closest mouth
    //   lake.East, North, Width               its centre and its length along Lumen's path
    //   lake.Way                              level unit vector, east and north, to the set end
    //   mouth.Set, mouth.Tower                which end it is at, and whether a tower stands on it
    [AutoStaticsCleanup]
    internal sealed partial class LifeLake
    {
        internal const int Home=PackIce.Rime;
        internal const float Depth=12;       // least water under the ice, metres
        internal const float Long=2.3f, Broad=1.3f; // of an open mouth, along the crack and across
        const float Belt=.3420201f;          // sine of 20 degrees from the path of the sun
        const float Warm=.6857f;             // a tenth of the belt lies above it
        // One chain for a block of 32 square km. Half of the warm rock lies under the
        // frozen sea or in air too cold, which leaves a lake for each 5 to 10 square km
        // of warm land.
        const double Block=5656;
        const float Shelf=4;                 // the crack runs this far inside the shore
        internal const float Hall=6.5f;               // from the snow at the lowest mouth to the water
        const float Rough=34;                // relief that one lid of ice can still lie under

        internal struct Mouth
        {
            internal double East,North;
            internal float Height;           // of the whole ground, above the sea
            internal Vector2 Along;          // unit vector of the crack here
            internal bool Set,Tower;
            internal byte Index;             // place in the row of its end
            internal uint Seed;
        }

        internal readonly uint Seed;
        internal readonly double East,North;
        internal readonly float Width;       // 300 to 1000 m from end to end
        internal readonly Vector2 Way;
        internal readonly float Ice;         // thickness of the floating lid, 15 to 20 m
        internal float Water { get; private set; } // middle level of the water, above the sea
        internal float Bed => Water-Depth-.01f*Width;
        // The rise end first, each end in the order of its crack.
        internal Mouth[] Mouths { get; private set; }
        readonly float[][] angles=new float[2][];

        LifeLake(double east,double north,float width,Vector2 way,uint seed)
        {
            (East,North,Width,Way,Seed)=(east,ImpactField.Wrap(Home,north),width,way,seed);
            Ice=15+5*Draw(1);
        }
        float Draw(uint index) => Hash(unchecked(Seed+0x9e3779b9u*index));

        // Rock that still gives off heat. It is a field on the sphere, so it has no seam.
        internal static bool WarmRock(double east,double north)
        {
            var d=Domain(Home);
            var q=PointOn(Home,east/RadiusOf(Home),north/RadiusOf(Home))*d.w+(Vector3)d;
            return .7f*Noise(RotateBand(q)*.00007f+new Vector3(31,31,31))+.3f*Noise(q*.00019f+new Vector3(7,7,7))>Warm;
        }

        // The way of Lumen across the sky, level at this place. Rime runs round it
        // against the axis that the climate turns on.
        static Vector2 Setting(double east,double north)
        {
            double a=east/RadiusOf(Home),b=north/RadiusOf(Home);
            var way=math.cross(Orbit.Radial(a,b),BinarySystem.Pole);
            var v=new Vector2((float)math.dot(way,new double3(Math.Cos(a),-Math.Sin(a)*Math.Cos(b),-Math.Sin(a)*Math.Sin(b))),
                (float)math.dot(way,new double3(0,-Math.Sin(b),Math.Cos(b))));
            return v.normalized;
        }

        // The triangles of the contact ground, without what anybody has dug.
        internal static float Floor(double east,double north)
        {
            double x=Math.Floor(east/Spacing)*Spacing,z=Math.Floor(north/Spacing)*Spacing;
            float u=(float)((east-x)/Spacing),v=(float)((north-z)/Spacing);
            float right=IntactHeight(Home,x+Spacing,z,0),top=IntactHeight(Home,x,z+Spacing,0);
            if(u+v<=1)
            {
                float y=IntactHeight(Home,x,z,0);
                return y+u*(right-y)+v*(top-y);
            }
            float far=IntactHeight(Home,x+Spacing,z+Spacing,0);
            return far+(1-u)*(top-far)+(1-v)*(right-far);
        }

        // A point of the crack at an end, by its angle about the centre. Between two
        // mouths it wanders, at a mouth it does not.
        internal Vector2 Crack(bool set,float angle)
        {
            var row=angles[set?1:0];
            int k=0;
            while(k<row.Length && row[k]<angle) k++;
            float radius=.5f*Width-Shelf;
            float free=k==0?row[0]-angle:k==row.Length?angle-row[^1]:Mathf.Min(angle-row[k-1],row[k]-angle);
            float s=angle*radius,stray=Mathf.Min(1,free*radius/9);
            uint side=set?0x51u:0x17u;
            float Bend(float wave,uint salt)
            {
                float x=s/wave;
                int i=Mathf.FloorToInt(x);
                return Mathf.Lerp(Draw(unchecked(salt+side+(uint)(i+4096)*7)),Draw(unchecked(salt+side+(uint)(i+4097)*7)),x-i)-.5f;
            }
            radius+=stray*(5*Bend(13,9001)+1.1f*Bend(2.3f,70001));
            var forward=set?Way:-Way;
            return radius*(Mathf.Cos(angle)*forward+Mathf.Sin(angle)*new Vector2(-forward.y,forward.x));
        }
        // How far the crack reaches past its last mouths, as angles.
        internal (float from,float to) Reach(bool set)
        {
            var row=angles[set?1:0];
            float past=14/(.5f*Width-Shelf);
            return (row[0]-past,row[^1]+past);
        }
        internal ReadOnlySpan<float> Angles(bool set) => angles[set?1:0];

        // Is there closed, warm and level land enough for it here?
        bool Holds(double midEast,double midNorth)
        {
            double half=.5*Block-.5*Width;
            if(Math.Abs(East-midEast)>half || Math.Abs(ImpactField.Wrap(Home,North-midNorth))>half || !WarmRock(East,North)) return false;
            double globe=RadiusOf(Home);
            if(Mathf.Abs(WorldClimate.Slant(Home,PointOn(Home,East/globe,North/globe)))>=Belt) return false;
            float middle=IntactHeight(Home,East,North,0);
            if(middle<=5) return false;
            if(WorldClimate.Zone(Home,East/globe,North/globe,middle).Celsius is < -52 or > -35) return false;
            float low=middle,high=middle;
            for(int i=0;i<16;i++)
            {
                double r=(i%2==0?.5:.27)*Width,a=i*Math.PI/8;
                float y=IntactHeight(Home,East+r*Math.Cos(a),North+r*Math.Sin(a),0);
                (low,high)=(Mathf.Min(low,y),Mathf.Max(high,y));
                if(low<=5 || high-low>=Rough) return false;
            }
            return true;
        }

        // Eight to ten mouths for each end, 20 to 120 m apart.
        bool Open()
        {
            float radius=.5f*Width-Shelf,lowest=float.PositiveInfinity;
            var all=new List<Mouth>(20);
            for(uint end=0;end<2;end++)
            {
                uint salt=100+100*end;
                int n=8+(int)(2.999f*Draw(salt));
                var row=angles[end]=new float[n];
                float sum=0;
                for(int i=1;i<n;i++) sum+=row[i]=.75f+.5f*Draw(salt+(uint)i);
                float total=0;
                for(int i=1;i<n;i++) row[i]=total+=Mathf.Clamp(row[i]*.8f*Width/sum,22,116)/radius;
                for(int i=0;i<n;i++) row[i]-=.5f*total;
                // A third to a half of them carry a tower.
                int least=(n+2)/3,towers=least+(int)((n/2-least+.999f)*Draw(salt+20));
                for(int i=0;i<n;i++)
                {
                    int rank=0;
                    for(int j=0;j<n;j++) if(Draw(salt+30+(uint)j)<Draw(salt+30+(uint)i)) rank++;
                    var p=Crack(end==1,row[i]);
                    double e=East+p.x,b=ImpactField.Wrap(Home,North+p.y);
                    float y=Floor(e,b);
                    if(y<4) return false;
                    var along=Crack(end==1,row[i]+.4f/radius)-Crack(end==1,row[i]-.4f/radius);
                    lowest=Mathf.Min(lowest,y);
                    all.Add(new Mouth { East=e,North=b,Height=y,Along=along.normalized,Set=end==1,Tower=rank<towers,Index=(byte)i,
                        Seed=unchecked(Seed^(uint)(0x5bd1e995u*(end*16+(uint)i+1))) });
                }
            }
            Mouths=all.ToArray();
            Water=lowest-Hall;
            return true;
        }

        // A crack that bends must not bring a lake back into one before it.
        static bool Meets(List<LifeLake> run,LifeLake lake)
        {
            foreach(var other in run)
            {
                double x=other.East-lake.East,z=ImpactField.Wrap(Home,other.North-lake.North),apart=.5*(other.Width+lake.Width)+60;
                if(x*x+z*z<apart*apart) return true;
            }
            return false;
        }

        // Three to six lakes along one crack, at most 500 m from shore to shore.
        static LifeLake[] Chain(int column,int row)
        {
            double tall=Turn/Rows,midEast=(column+.5)*Block,midNorth=ImpactField.Wrap(Home,(row+.5)*tall);
            uint seed=SiteSeed(Home,column,row)^0x4c696665u;
            float U(int k) => Hash(unchecked(seed+0x9e3779b9u*(uint)k));
            // Most of Rime ends here, without looking at the ground.
            var middle=PointOn(Home,midEast/RadiusOf(Home),midNorth/RadiusOf(Home));
            if(Math.Abs(midEast)>.5*Math.PI*RadiusOf(Home)-Block || Mathf.Abs(WorldClimate.Slant(Home,middle))>Belt+.006f) return Array.Empty<LifeLake>();
            var best=new List<LifeLake>();
            var run=new List<LifeLake>();
            for(int t=0;t<80 && best.Count<3;t++)
            {
                int k=10+60*t,want=3+(int)(3.999f*U(k));
                float bearing=2*Mathf.PI*U(k+1);
                double x=midEast+.9*Block*(U(k+2)-.5),z=midNorth+.9*tall*(U(k+3)-.5);
                run.Clear();
                for(int i=0;i<want;i++)
                {
                    float w=U(k+4+i),width=300+700*w*w;
                    LifeLake next=null;
                    // Follow the crack, and let it bend to where the ground holds a lake.
                    for(int o=0;o<(i==0?1:5) && next==null;o++)
                    {
                        float turn=i==0?0:bearing+(o==0?.6f:2.4f)*(U(k+20+6*i+o)-.5f);
                        double step=i==0?0:.5*(run[i-1].Width+width)+120+370*U(k+12+i);
                        double e=x+step*Math.Cos(turn),n=z+step*Math.Sin(turn);
                        var lake=new LifeLake(e,n,width,Setting(e,n),unchecked(seed+0x6a09e667u*(uint)(k+i)));
                        if(!lake.Holds(midEast,midNorth) || Meets(run,lake) || !lake.Open()) continue;
                        next=lake;
                        if(i>0) bearing=turn;
                        (x,z)=(e,n);
                    }
                    if(next==null) break;
                    run.Add(next);
                }
                if(run.Count>best.Count) { best.Clear(); best.AddRange(run); }
            }
            return best.Count<3?Array.Empty<LifeLake>():best.ToArray();
        }

        // A whole number of rows goes round the world, so the first is the neighbour
        // of the last.
        static double Turn => 2*Math.PI*RadiusOf(Home);
        internal static int Rows => (int)Math.Round(Turn/Block);
        static readonly Dictionary<(int,int),LifeLake[]> known=new();
        static uint current;
        internal static LifeLake[] ChainAt(int column,int row)
        {
            row=(row%Rows+Rows)%Rows;
            uint seed=OceanWorld.Seed(Home);
            if(seed!=current || known.Count>256)
            {
                known.Clear();
                current=seed;
            }
            if(!known.TryGetValue((column,row),out var chain)) known[(column,row)]=chain=Chain(column,row);
            return chain;
        }

        // Every lake whose centre is this near.
        internal static void Around(double east,double north,float range,List<LifeLake> found)
        {
            found.Clear();
            double tall=Turn/Rows;
            int first=(int)Math.Floor((north-range)/tall),last=Math.Min((int)Math.Floor((north+range)/tall),first+Rows-1);
            for(int i=(int)Math.Floor((east-range)/Block);i<=(int)Math.Floor((east+range)/Block);i++)
            for(int j=first;j<=last;j++)
                foreach(var lake in ChainAt(i,j))
                {
                    double x=lake.East-east,z=ImpactField.Wrap(Home,lake.North-north);
                    if(x*x+z*z<(double)range*range) found.Add(lake);
                }
        }

        static readonly List<LifeLake> near=new();
        internal static LifeLake Nearest(double east,double north,float range,out Mouth mouth)
        {
            mouth=default;
            LifeLake best=null;
            double least=(double)range*range;
            Around(east,north,range+500,near);
            foreach(var lake in near)
                foreach(var m in lake.Mouths)
                {
                    double x=m.East-east,z=ImpactField.Wrap(Home,m.North-north);
                    if(x*x+z*z>=least) continue;
                    (least,best,mouth)=(x*x+z*z,lake,m);
                }
            return best;
        }
    }
}
