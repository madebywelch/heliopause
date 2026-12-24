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
            public float elevation;
            public bool known;
        }
        readonly Sample[] field=new Sample[Cache*Cache];
        readonly MeshCollider[] coast=new MeshCollider[3];
        readonly Transform shelf;
        int world=-1;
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
            return OceanWorld.ChartHeight(east,north,footprint)-tide;
        }

        // Predict a centreline conflict at constant velocity, not a commanded
        // approach. Guidance and slow gear-down touchdowns have their own cues.
        public float TerrainWarning(Expedition game,float seconds)
        {
            var v=game.Local.Velocity;
            float y=game.Local.Position.y;
            if(game.InTransit || game.Local.ContactSpeed<3 && game.GearDown ||
                Mathf.Min(y,y+seconds*v.y)>180) return 0;
            double east=game.Latitude*OceanWorld.Radius,north=game.SurfaceAngle*OceanWorld.Radius;
            float depth=HullSweep.GroundOffset(Quaternion.Inverse(game.Rotation)*Vector3.up,
                game.GearDown && game.damage.LegsIntact>=3)-LandingGear.Feet[0].y;
            for(int i=1;i<=24;i++)
            {
                float t=seconds*i/24;
                double x=east+v.x*t,z=north+v.z*t;
                float height=Elevation(x,z,0);
                if(height>=0 && y+v.y*t-depth<=height+OceanWorld.Waterline(x,z)-OpenOcean.Draft)
                    return t;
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

        public void Draw(Panel p,Vector2 center,Expedition game,bool wide)
        {
            double east=game.Latitude*OceanWorld.Radius,north=game.SurfaceAngle*OceanWorld.Radius;
            bool home=OceanWorld.World==0 && shelf && shelf.gameObject.activeInHierarchy;
            // Hysteresis avoids oscillating between ranges near a threshold.
            float needed=Mathf.Max(home?28:112,Mathf.Max(game.Altitude,game.PilotSpeed*8));
            if(autoRange==0) autoRange=28;
            while(autoRange<needed) autoRange*=2;
            while(autoRange>28 && needed<autoRange*.38f) autoRange*=.5f;
            float range=autoRange*(wide?2:1);
            if(Range!=range || world!=OceanWorld.World || local!=home || seed!=OceanWorld.Seed(world))
            {
                Range=range;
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
                    cell=new Sample {known=true,x=x,z=z,elevation=Elevation(x*step,z*step,(float)step)};
                }
                float u=Mathf.Clamp((float)((x*step-east)/range),-1,1);
                float v=Mathf.Clamp((float)((z*step-north)/range),-1,1);
                p.ChartPoint(center.x+Radius*u,center.y+Radius*v,Relief(cell.elevation,datum),Stride,i,j);
            }
        }
    }
}
