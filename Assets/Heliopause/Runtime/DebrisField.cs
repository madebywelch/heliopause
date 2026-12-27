using System;
using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    // Ochre's inclined debris stream. The central 700 m gap leaves a survey
    // orbit clear. Neighbouring circular orbits shear apart at their own rates.
    public sealed class DebrisField : IDisposable
    {
        const double Height=112000, Tau=2*Math.PI;
        const int Groups=12000;
        static readonly double3 Apex=new(.5,Math.Sqrt(.375),Math.Sqrt(.375));
        static readonly double3 Along=new(0,-Math.Sqrt(.5),Math.Sqrt(.5));
        static readonly double3 Pole=math.cross(Apex,Along);
        readonly OrbitalRocks rocks=new();
        Orbit tracked;
        double3 start;
        double epoch;
        public int VisibleCount {get;private set;}
        public int Impacts {get;private set;}
        public Vector3 Nearest {get;private set;}
        public Vector3 NearestVelocity {get;private set;}
        public float NearestRadius {get;private set;}

        public void Dispose() => rocks.Dispose();

        static bool Nearby(Expedition game) => game.InOrbit && !game.Route.Active &&
            game.Path is { World:1 } path && Math.Abs(path.Altitude-Height)<9000 &&
            Math.Abs(math.dot(path.RelativePosition,Pole))<9200;

        public void Before(Expedition game)
        {
            tracked=Nearby(game) && game.Warp==1 && !game.Route.Assisting ? game.Path : null;
            if(tracked==null) return;
            start=tracked.RelativePosition;
            epoch=tracked.Epoch;
        }

        public void After(Expedition game)
        {
            if(tracked==null || tracked!=game.Path || !Nearby(game) || game.Warp!=1) return;
            double dt=tracked.Epoch-epoch;
            tracked=null;
            if(dt>0 && dt<=1) Visit(game,(float)dt);
        }

        public void Draw(Expedition game)
        {
            VisibleCount=0;
            Nearest=NearestVelocity=default;
            NearestRadius=0;
            if(!Nearby(game)) return;
            rocks.Begin();
            Visit(game,0);
            rocks.Draw();
        }

        void Visit(Expedition game,float dt)
        {
            bool draw=dt==0;
            var path=game.Path;
            double3 ship=path.RelativePosition;
            var rotation=game.Rotation;
            var inverse=Quaternion.Inverse(rotation);
            var frame=inverse*Quaternion.LookRotation(path.Local(new double3(0,0,1)),path.Local(new double3(0,1,0)));
            Vector3 Transform(double3 v) => frame*new Vector3((float)v.x,(float)v.y,(float)v.z);
            double span=draw ? 7400 : math.length(ship-start)+dt*1500+110;
            double bearing=Math.Atan2(math.dot(ship,Along),math.dot(ship,Apex));
            var motion=draw ? Vector3.zero : Transform(ship-start);
            var hit=new Contact { time=1 };
            float nearest=float.PositiveInfinity;
            for(int lane=0;lane<4;lane++)
            {
                double r=OceanWorld.Radius+Height+700*(lane-1.5);
                if(Math.Abs(math.length(ship)-r)>span) continue;
                double rate=Math.Sqrt(BinarySystem.Mu(1)/(r*r*r));
                double phase=rate*(path.Epoch%(Tau/rate));
                double pitch=Tau/Groups;
                int closest=(int)Math.Round((bearing-phase)/pitch);
                int reach=(int)Math.Ceiling(span/(pitch*r))+1;
                // Index only nearby groups. Wrapped integer IDs survive both
                // the longitude seam and full revolutions of each stream.
                for(int i=closest-reach;i<=closest+reach;i++)
                {
                    int slot=(i%Groups+Groups)%Groups;
                    uint group=OceanWorld.SiteSeed(1,lane,slot);
                    double centre=phase+pitch*i+(group%271-135.0)/r;
                    for(int j=-5;j<=5;j++)
                    {
                        int id=unchecked((int)OceanWorld.SiteSeed(1,(int)group,j));
                        uint seed=(uint)id;
                        int n=Math.Abs(j);
                        float radius=(j==0?92 : n==1?27 : n==2?15 : 8)*(.27f+.73f*(seed&1023)/1023);
                        double f=centre+(j==0?0:Math.Sign(j)*(84+n*46+(seed>>10&31)*(n==1?.1:.38))/r);
                        double inclination=((seed>>16)/65535.0-.5)*2800/r;
                        double3 axis=Apex*Math.Cos(inclination)+Pole*Math.Sin(inclination);
                        double c=Math.Cos(f),s=Math.Sin(f);
                        double3 relative=(axis*c+Along*s)*r-ship;
                        double range=math.lengthsq(relative);
                        if(range>span*span) continue;
                        Vector3 centreShip=Transform(relative);
                        Vector3 velocity=Transform((Along*c-axis*s)*(r*rate));
                        var spin=frame*Quaternion.Euler(seed%360,(seed>>8)%360,
                            (float)(((seed>>16)%360+path.Epoch*(.24+5/radius))%360));
                        if(draw)
                        {
                            rocks.Add(id,centreShip,spin,radius);
                            VisibleCount++;
                            float clearance=(float)Math.Sqrt(range)-radius;
                            if(clearance>=nearest) continue;
                            nearest=clearance;
                            Nearest=rotation*centreShip;
                            NearestVelocity=rotation*velocity;
                            NearestRadius=radius;
                        }
                        else hit.Sweep(id,centreShip,motion-velocity*dt,spin,radius);
                    }
                }
            }
            if(draw || hit.time>=1) return;
            var normal=rotation*hit.normal;
            path.Separate(normal*(hit.compression*(1-hit.time)+.04f));
            float closing=hit.compression/dt;
            game.Local.Contacts.Add(game,"Orbital rock",rotation*hit.point,closing);
            path.Thrust(normal*(closing*1.16f));
            game.damage.Contact(hit.point,hit.normal,closing,0);
            Impacts++;
        }

        struct Contact
        {
            public Vector3 point,normal;
            public float compression,time;

            // Sweep overlapping hull sections through the moving rock. A
            // radial mesh sample refines the first crossing of its bounds.
            public void Sweep(int id,Vector3 rock,Vector3 travel,Quaternion spin,float radius)
            {
                float squared=travel.sqrMagnitude;
                if(squared<1e-10f) return;
                var fairings=HullSweep.Fairings;
                for(int i=0;i<6+fairings.Length;i++)
                {
                    var centre=new Vector3(0,1.22f,5.15f-2.3f*i);
                    float hull=i==0?1.78f:2;
                    if(i>=6)
                    {
                        var station=fairings[i-6];
                        centre=station.center;
                        hull=station.extents.magnitude*.68f;
                    }
                    Vector3 from=centre-rock-travel;
                    float t=Mathf.Clamp01(-Vector3.Dot(from,travel)/squared);
                    float extent=radius+hull;
                    float distance=(from+t*travel).sqrMagnitude;
                    if(distance>extent*extent) continue;
                    var inverse=Quaternion.Inverse(spin);
                    float near=Mathf.Max(0,t-extent/Mathf.Sqrt(squared));
                    float far=t;
                    bool found=false;
                    for(int k=0;k<10;k++)
                    {
                        float probe=k==0?t:(near+far)*.5f;
                        var delta=from+travel*probe;
                        float support=hull+radius*OrbitalRocks.Radius(id,inverse*delta.normalized);
                        if(delta.sqrMagnitude>support*support)
                        {
                            if(k==0) break;
                            near=probe;
                        }
                        else { far=probe; found=true; }
                    }
                    if(!found || far>=time) continue;
                    var direction=(from+far*travel).normalized;
                    float closing=-Vector3.Dot(direction,travel);
                    if(closing<=0) continue;
                    normal=direction;
                    point=centre-normal*hull;
                    compression=closing;
                    time=far;
                }
            }
        }
    }
}
