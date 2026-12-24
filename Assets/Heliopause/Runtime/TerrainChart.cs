using System;
using UnityEngine;

namespace Heliopause
{
    // Map data stays registered to the planet as the vessel moves. Only
    // exposed rows and columns require new terrain queries while scrolling.
    sealed class TerrainChart
    {
        const int Half=14, Stride=2*Half+2, Cache=32;
        const float Radius=96;
        struct Sample
        {
            public int x,z;
            public float value;
            public bool known;
        }
        readonly Sample[] field=new Sample[Cache*Cache];
        readonly MeshCollider[] coast=new MeshCollider[3];
        readonly Transform shelf;
        int world=-1,weatherScan=-1;
        uint seed;
        bool local;
        float autoRange;

        public float Range {get;private set;}

        public TerrainChart(Transform landscape)
        {
            shelf=landscape.Find("Basalt shelf");
            if(!shelf) return;
            coast[0]=shelf.Find("Tide pools")?.GetComponent<MeshCollider>();
            coast[1]=shelf.Find("Lava benches")?.GetComponent<MeshCollider>();
            coast[2]=shelf.Find("Fractured basalt")?.GetComponent<MeshCollider>();
        }

        // Height above the mean sea. The departure coast is resolved with
        // the same collider relief used for walking and hull contact.
        public float Elevation(double east,double north,float footprint)
        {
            float tide=OceanWorld.Waterline(east,north)-OpenOcean.Draft;
            if(OceanWorld.World==0 && shelf && shelf.gameObject.activeInHierarchy &&
               Math.Abs(east)<OceanWorld.ShelfRadius && Math.Abs(north)<OceanWorld.ShelfRadius)
            {
                Vector3 start=new((float)east,160,(float)north);
                var ray=new Ray(shelf.TransformPoint(start),-shelf.up);
                float nearest=220;
                foreach(var mesh in coast)
                    if(mesh && mesh.Raycast(ray,out var hit,nearest)) nearest=hit.distance;
                if(nearest<220) return start.y-nearest-tide;
            }
            // For pad checks and imminent impacts, prefer the streamed
            // collision triangle over the continuous source height field.
            if(footprint==0 && OceanWorld.TryFloor(east,north,out float floor)) return floor-tide;
            return OceanWorld.ChartHeight(east,north,footprint)-tide;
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
                Mathf.Min(y,y+seconds*v.y)>180) return 0;
            double east=game.Latitude*OceanWorld.Radius,north=game.SurfaceAngle*OceanWorld.Radius;
            float depth=HullSweep.Depth(Quaternion.Inverse(game.Rotation)*Vector3.up,game);
            for(int i=1;i<=24;i++)
            {
                float t=seconds*i/24;
                double x=east+v.x*t,z=north+v.z*t;
                float height=Elevation(x,z,0);
                float tide=OceanWorld.Waterline(x,z);
                if(height>=0)
                {
                    if(y+v.y*t-depth<=height+tide-OpenOcean.Draft) return t;
                }
                else if(v.y< -HullDamage.WaterLimit && y+v.y*t<=tide)
                {
                    water=true;
                    return t;
                }
            }
            return 0;
        }

        static Color Relief(float height,float datum)
        {
            if(height<0)
                return Color.Lerp(new(.006f,.016f,.035f),new(.015f,.11f,.16f),Mathf.Exp(height*.15f));
            if(height>datum) return Color.Lerp(new(.47f,.15f,.028f),new(.72f,.062f,.024f),(height-datum)*.032f);
            return Color.Lerp(new(.038f,.16f,.115f),new(.36f,.43f,.32f),Mathf.Sqrt(height/85));
        }

        internal static Color WeatherTint(float storm)
        {
            if(storm<.5f) return Color.Lerp(new(.007f,.024f,.048f),new(.012f,.17f,.18f),storm*2);
            if(storm<.75f) return Color.Lerp(new(.012f,.17f,.18f),new(.43f,.18f,.026f),(storm-.5f)*4);
            return Color.Lerp(new(.43f,.18f,.026f),new(.66f,.025f,.013f),(storm-.75f)*4);
        }

        public void Draw(Panel p,Vector2 center,Expedition game,bool wide,bool weather=false)
        {
            double east=game.Latitude*OceanWorld.Radius,north=game.SurfaceAngle*OceanWorld.Radius;
            bool home=OceanWorld.World==0 && shelf && shelf.gameObject.activeInHierarchy;
            // Hysteresis avoids oscillating between ranges near a threshold.
            float needed=Mathf.Max(home?28:112,Mathf.Max(game.Altitude,game.PilotSpeed*8));
            // Weather fronts span kilometres, including when parked. Limit
            // the map to one surface patch on an escaping trajectory.
            if(weather) needed=Mathf.Clamp(needed,10000,200000);
            if(autoRange==0 || weather!=(weatherScan>=0)) autoRange=28;
            while(autoRange<needed) autoRange*=2;
            while(autoRange>28 && needed<autoRange*.38f) autoRange*=.5f;
            float range=autoRange*(wide?2:1);
            var air=game.weather.Airflow;
            int scan=weather?(int)(air.Seconds*.5f):-1;
            if(Range!=range || world!=OceanWorld.World || local!=home || seed!=OceanWorld.Seed(world) || scan!=weatherScan)
            {
                Range=range;
                weatherScan=scan;
                world=OceanWorld.World;
                seed=OceanWorld.Seed(world);
                local=home;
                Array.Clear(field,0,field.Length);
            }
            double step=range/Half;
            int x0=(int)Math.Floor(east/step)-Half,z0=(int)Math.Floor(north/step)-Half;
            float datum=game.Local.Position.y-OceanWorld.Waterline(east,north)+OpenOcean.Draft;
            for(int j=0;j<Stride;j++)
            for(int i=0;i<Stride;i++)
            {
                int x=x0+i,z=z0+j;
                ref var cell=ref field[(z&(Cache-1))*Cache+(x&(Cache-1))];
                if(!cell.known || cell.x!=x || cell.z!=z)
                {
                    float value=weather?air.Forecast(x*step/OceanWorld.Radius,z*step/OceanWorld.Radius).Storm:
                        Elevation(x*step,z*step,(float)step);
                    cell=new Sample {known=true,x=x,z=z,value=value};
                }
                float u=Mathf.Clamp((float)((x*step-east)/range),-1,1);
                float v=Mathf.Clamp((float)((z*step-north)/range),-1,1);
                Color tint=weather?WeatherTint(cell.value):Relief(cell.value,datum);
                p.ChartPoint(center.x+Radius*u,center.y+Radius*v,tint,Stride,i,j);
            }
        }
    }
}
