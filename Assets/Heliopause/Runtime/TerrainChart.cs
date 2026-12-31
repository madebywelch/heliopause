using System;
using UnityEngine;

namespace Heliopause
{
    // Samples stay registered to the planet. The cache spans the diagonal
    // of the display plus one neighbour on each side for interpolation.
    public sealed class TerrainChart
    {
        const int Half=14, Stride=2*Half+1, Cache=64;
        internal const float Radius=96;
        struct Sample
        {
            public int x,z;
            public float value;
            public bool known;
        }
        readonly Sample[] field=new Sample[Cache*Cache];
        readonly float[] relief=new float[Stride*Stride];
        int world=-1,weatherScan=-1;
        ulong seed;
        float autoRange,interval=.5f;

        public float Range {get;private set;}

        // The horizontal yaw remains defined even when the bow points
        // straight up or down. Clockwise from north, as on the LIFE scope.
        public static float Heading(Expedition game) => Mathf.Repeat(game.Attitude.x,360);

        public static Vector2 Relative(Vector2 eastNorth,float heading)
        {
            float angle=heading*Mathf.Deg2Rad;
            float c=Mathf.Cos(angle),s=Mathf.Sin(angle);
            return new Vector2(c*eastNorth.x-s*eastNorth.y,s*eastNorth.x+c*eastNorth.y);
        }

        public float Elevation(double east,double north,float footprint) =>
            Elevation(east,north,footprint,out _,out _);

        static float Elevation(double east,double north,float footprint,out float ground,out float water)
        {
            water=OceanWorld.Waterline(east,north);
            float tide=water-OpenOcean.Draft;
            // At landing resolution sample the actual collision triangle.
            ground=footprint<=OceanWorld.Spacing && OceanWorld.TryFloor(east,north,out float floor)
                ? floor : OceanWorld.ChartHeight(east,north,footprint);
            // A negative chart reading promises water. A dry cut still
            // supports the pads at its real floor, below the river beside it.
            if(ground<tide && OceanWorld.RiverTree(OceanWorld.World) && OceanWorld.DryPit(east,north)) return 0;
            return ground-tide;
        }

        // Compare the footprint of each surviving strut with the shoreline.
        // Dry ground is not an assertion that a pad is already carrying load.
        public int DryPads(Expedition game)
        {
            double east=game.Latitude*OceanWorld.Radius,north=game.SurfaceAngle*OceanWorld.Radius;
            int count=0;
            for(int i=0;i<LandingGear.Feet.Length;i++)
            {
                if(!game.damage.LegIntact(i)) continue;
                var offset=game.Rotation*LandingGear.Feet[i];
                if(Elevation(east+offset.x,north+offset.z,0)>=0) count++;
            }
            return count;
        }

        // Predict a centreline conflict at constant velocity. Slow gear-down
        // touchdowns have their own cues.
        public float TerrainWarning(Expedition game,float seconds,out bool water)
        {
            water=false;
            var v=game.Local.Velocity;
            float y=game.Local.Position.y;
            if(Mathf.Max(game.Local.ContactSpeed,-v.y)<=HullDamage.GearLimit && game.GearDown && game.damage.LegsIntact>=3 ||
                Mathf.Min(y,y+seconds*v.y)>OceanWorld.Summit+30) return 0;
            double east=game.Latitude*OceanWorld.Radius,north=game.SurfaceAngle*OceanWorld.Radius;
            float depth=HullSweep.Depth(Quaternion.Inverse(game.Rotation)*Vector3.up,game);
            for(int i=1;i<=24;i++)
            {
                float t=seconds*i/24;
                double x=east+v.x*t,z=north+v.z*t;
                float height=Elevation(x,z,0,out float ground,out float tide);
                if(height>=0)
                {
                    float bed=OceanWorld.RiverTree(OceanWorld.World)?ground:height+tide-OpenOcean.Draft;
                    if(y+v.y*t-depth<=bed) return t;
                }
                else if(v.y< -HullDamage.WaterLimit && y+v.y*t<=tide)
                {
                    water=true;
                    return t;
                }
            }
            return 0;
        }

        internal const float MaxSlope=20;
        internal static bool LandingCaution(float slope,int dry) => dry<3 || slope>MaxSlope;
        internal static Color LandingTint(float slope,int dry) =>
            LandingCaution(slope,dry)?CabinLight.Cabin:CabinLight.Porcelain;
        internal static readonly Color Shore=new(.19f,.48f,.54f);
        static Color Relief(float height,float datum)
        {
            if(height<0)
                return Color.Lerp(new(.006f,.016f,.035f),new(.015f,.11f,.16f),Mathf.Exp(height*.15f));
            if(height>datum) return Color.Lerp(new(.47f,.15f,.028f),new(.72f,.062f,.024f),(height-datum)*.032f);
            return Color.Lerp(new(.038f,.16f,.115f),new(.36f,.43f,.32f),
                OceanWorld.HasSea(OceanWorld.World)?Mathf.Sqrt(height/(OceanWorld.Highland(OceanWorld.World)?2400:85)):(height-150)/400);
        }

        internal static Color WeatherTint(float storm)
        {
            if(storm<.5f) return Color.Lerp(new(.007f,.024f,.048f),new(.012f,.17f,.18f),storm*2);
            if(storm<.75f) return Color.Lerp(new(.012f,.17f,.18f),new(.43f,.18f,.026f),(storm-.5f)*4);
            return Color.Lerp(new(.43f,.18f,.026f),new(.66f,.025f,.013f),(storm-.75f)*4);
        }

        float Read(int x,int z,double step,Squall forecast)
        {
            ref var cell=ref field[(z&(Cache-1))*Cache+(x&(Cache-1))];
            if(!cell.known || cell.x!=x || cell.z!=z)
            {
                float value=forecast!=null?forecast.Forecast(x*step/OceanWorld.Radius,z*step/OceanWorld.Radius).Storm:
                    Elevation(x*step,z*step,(float)step);
                cell=new Sample {known=true,x=x,z=z,value=value};
            }
            return cell.value;
        }

        // Intersect the same two triangles per cell emitted by Panel.ChartPoint.
        // A narrow clearing can have only centimetres of relief under the feet.
        void Contours(Panel panel,Vector2 center,float radius,float low,float high)
        {
            if(high<0) return;
            float span=high-Mathf.Max(0,low);
            while(span>interval*7) interval*=2;
            while(interval>.5f && span<interval*2.5f) interval*=.5f;
            var land=new Color(.038f,.105f,.084f);
            var shore=Shore;
            Vector2 Point(int i) => center+new Vector2(i%Stride-Half,i/Stride-Half)*(radius/Half);
            void Cut(int i,int j,int k,float level)
            {
                bool a=relief[i]<level,b=relief[j]<level,c=relief[k]<level;
                if(a==b && b==c) return;
                if(a==b) (i,k)=(k,i);
                else if(a==c) (i,j)=(j,i);
                var start=Point(i);
                var from=Vector2.Lerp(start,Point(j),Mathf.InverseLerp(relief[i],relief[j],level));
                var to=Vector2.Lerp(start,Point(k),Mathf.InverseLerp(relief[i],relief[k],level));
                panel.Line(from,to,level==0?1.6f:1,level==0?shore:land);
            }
            float first=Mathf.Max(0,Mathf.Ceil(low/interval)*interval);
            for(float level=first;level<=high;level+=interval)
            for(int j=1;j<Stride;j++)
            for(int i=1;i<Stride;i++)
            {
                int n=j*Stride+i;
                Cut(n-Stride-1,n-1,n-Stride,level);
                Cut(n-Stride,n-1,n,level);
            }
        }

        internal void Draw(Panel p,Vector2 center,Expedition game,bool wide,bool weather=false,float radius=Radius)
        {
            double east=game.Latitude*OceanWorld.Radius,north=game.SurfaceAngle*OceanWorld.Radius;
            // Show the approaches while parked and zoom in for manoeuvres.
            // Keep a little hysteresis as speed and clearance change.
            float minimum=game.Hovering?28:112;
            float clearance=game.InOrbit?game.Altitude:game.Local.Clearance;
            float needed=Mathf.Max(clearance,game.PilotSpeed*8);
            // Weather fronts span kilometres, including when parked. Limit
            // the map to one surface patch on an escaping trajectory.
            if(weather) needed=Mathf.Clamp(needed,10000,200000);
            if(world!=OceanWorld.World || weather!=(weatherScan>=0) || autoRange<minimum) autoRange=minimum;
            while(autoRange<needed) autoRange*=2;
            while(autoRange>minimum && needed<autoRange*.38f) autoRange*=.5f;
            // With an eye for ore the far setting holds what that eye can see.
            float range=autoRange*(wide?2:1);
            if(wide && game.Hull.OreEye && !weather)
            {
                float seen=OreEye.Reach(game);
                if(Range>seen && Range<2.6f*seen) range=Range;
                else while(range<1.1f*seen) range*=2;
            }
            var air=weather?game.weather.Airflow:null;
            int scan=weather?(int)(air.Seconds*.5f):-1;
            ulong currentSeed=OceanWorld.GroundKey(OceanWorld.World);
            if(Range!=range || world!=OceanWorld.World || seed!=currentSeed || scan!=weatherScan)
            {
                Range=range;
                weatherScan=scan;
                world=OceanWorld.World;
                seed=currentSeed;
                Array.Clear(field,0,field.Length);
            }
            // Project a fixed square of screen points back onto the planet.
            // Rotating a clipped terrain mesh would expose its corners and
            // distort the range at oblique headings. Keep the centre in
            // doubles to preserve sub-cell motion far from the prime meridian.
            double step=(double)range/Half, x0=east/step,z0=north/step;
            var forward=Relative(Vector2.up,-Heading(game));
            var right=new Vector2(forward.y,-forward.x);
            float datum=game.Local.Position.y-OceanWorld.Waterline(east,north)+OpenOcean.Draft;
            float low=float.PositiveInfinity,high=float.NegativeInfinity;
            for(int j=0;j<Stride;j++)
            for(int i=0;i<Stride;i++)
            {
                var offset=right*(i-Half)+forward*(j-Half);
                double u=x0+offset.x, v=z0+offset.y;
                int x=(int)Math.Floor(u), z=(int)Math.Floor(v);
                float t=(float)(u-x),s=(float)(v-z);
                float sw=Read(x,z,step,air),se=Read(x+1,z,step,air);
                float nw=Read(x,z+1,step,air),ne=Read(x+1,z+1,step,air);
                float bottom=Mathf.Lerp(sw,se,t),top=Mathf.Lerp(nw,ne,t);
                float value=Mathf.Lerp(bottom,top,s);
                if(!weather)
                {
                    relief[j*Stride+i]=value;
                    low=Mathf.Min(low,value);
                    high=Mathf.Max(high,value);
                }
                Color tint=weather?WeatherTint(value):Relief(value,datum);
                if(!weather && value>0)
                {
                    // Northwest hillshade stays registered to the slope as
                    // the ship turns. Preserve the warning colours by height.
                    float rise=Mathf.Lerp(se-sw,ne-nw,s)-(top-bottom);
                    tint*=Mathf.Clamp(1+rise*1.35f/(float)step,.52f,1.38f);
                    tint.a=1;
                }
                p.ChartPoint(center.x+radius*(i-Half)/Half,center.y+radius*(j-Half)/Half,tint,Stride,i,j);
            }
            if(!weather) Contours(p,center,radius,low,high);
        }
    }
}
