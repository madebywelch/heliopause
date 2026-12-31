using System;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    internal sealed partial class LifeFrost
    {
        Mesh slush;
        Material rust;
        int workers;

        // Ten loads in a twenty minute watch. One lane changes hands every
        // fifteen seconds at the start of a watch, with twenty family members
        // taking the eight lanes in turn. No local timer or saved colony.
        internal static int Watch(LifeLake lake,LifeLake.Mouth m,double now,double air,Span<FaunaContact> party,uint family=0)
        {
            var tide=lake.Tide(now);
            if(!tide.Out(m.Set) || tide.Turn<=now) return 0;
            double recall=tide.Dying?lake.Recall():now;
            if(now-recall>120) return 0;
            double lat=m.East/OceanWorld.Radius,lon=m.North/OceanWorld.Radius;
            if(SolarSystem.Surface(LifeLake.Home,lat,lon,m.Height,now).Direction.y<=0) return 0;
            var point=OceanWorld.Point(lat,lon);
            int count=0;
            const float speed=.32f;
            uint seed=family==0?m.Seed:family;
            double first=Math.Ceiling(tide.Start)+m.Seed%15+(family!=0?7.5:0);
            for(int i=0;i<8;i++)
            {
                double start=first+15*i;
                int load=(int)Math.Floor((recall-start)/120);
                if(load<0) continue;
                double leave=start+120*load;
                float age=(float)(now-leave);
                // Finish the current load if the weather breaks. Even a worker
                // just leaving is back in less than two minutes.
                if(age>=116 || leave>=tide.Turn-120) continue;
                var wind=new Squall.FrontReading(LifeLake.Home,point,(float)(air+leave-now),m.Height);
                if(wind.SurfaceWind.sqrMagnitude>=4) continue;
                var sun=SolarSystem.Surface(LifeLake.Home,lat,lon,m.Height,leave);
                if(sun.Visibility<1 || sun.Direction.y<=0 ||
                    WorldClimate.Celsius(LifeLake.Home,lat,lon,m.Height,m.Height,leave)<=-30) continue;

                uint id=1+(uint)((seed%20+i+8*(load/10))%20);
                float roll=OceanWorld.Hash(seed^id*2654435761u);
                float reach=4+5*roll,walk=reach/speed;
                float back=116-walk;
                if(tide.Dying)
                {
                    float stop=(float)(recall-leave);
                    // Turn together. Those already on the way keep their place.
                    back=Min(back,stop+1);
                    reach=Min(reach,stop*speed);
                }
                float travelled=Min(age*speed,reach)-Max(0,age-back)*speed;
                if(travelled<=0) continue;
                float angle=(i-3.5f)*.32f;
                // Share the single doorway half a lane interval apart.
                // Beyond the sill the second family fans out to either side.
                if(family!=0) angle=(i<4?-1:1)*(1.34f+.16f*(i%4));
                var path=new Vector3(Sin(angle),0,Cos(angle));
                float fan=Max(0,travelled-1.5f);
                var at=Vector3.forward*(1+Min(1.5f,travelled))+path*fan;
                float yaw=angle*SmoothStep(0,1,InverseLerp(1,2,travelled));
                float pivot=SmoothStep(0,1,age-back+1);
                bool scrape=age>=walk && age<back-1;
                party[count++]=new FaunaContact {
                    Species=FaunaKinds.Mender,Herd=seed,Id=id,Scale=.95f+.08f*roll,Maturity=1,Vitality=1,
                    Position=at,Forward=Quaternion.Euler(0,yaw*Rad2Deg+180*pivot,0)*Vector3.forward,
                    Travel=Vector2.up,Speed=scrape?0:speed,Feeding=scrape,CarryingFrost=pivot>0,
                    Rest=1-SmoothStep(0,1,InverseLerp(.8f,1.5f,travelled)),
                    Phase=scrape?(age-walk)*4:travelled*2*PI/(.16f*(.95f+.08f*roll))*(age>=back?-1:1)
                };
            }
            return count;
        }

        readonly FaunaContact[] party=new FaunaContact[8],second=new FaunaContact[8];

        static float Snow(double e,double n) => OceanWorld.TryFloor(e,n,out float y)?y:LifeLake.Floor(e,n);

        void Mend(LifeLake lake,LifeLake.Mouth m,Vector3 root,float distance)
        {
            if(!slush)
            {
                slush=Clod();
                rust=TrikeHose.Finish("Tidefelt in slush",new Color(.48f,.17f,.065f),0,.36f);
            }
            var facing=Quaternion.LookRotation(new Vector3(-m.Along.y,0,m.Along.x));
            var pose=turn*facing;
            void Lump(Material mat,Vector3 p,Quaternion q,Vector3 scale)
            {
                var look=new RenderParams(mat) { layer=FloraField.Scenery,receiveShadows=true };
                Graphics.RenderMesh(look,slush,0,Matrix4x4.TRS(p,q,scale));
            }
            int outside=Watch(lake,m,BinarySystem.Time,game.weather.Airflow.SeaTime,party);
            uint key=AtMouth(m.Seed,FaunaKinds.Mender);
            int extra=0;
            if(key!=0)
            {
                extra=Watch(lake,m,BinarySystem.Time,game.weather.Airflow.SeaTime,second,key);
                Target(key,root+pose*new Vector3(0,.36f,1.65f),1.2f);
            }
            if(distance<25)
            {
                // A deep fluted plug above the passage. The draught runs
                // between the ribs even when the small door below is sealed.
                for(int j=0;j<12;j++)
                {
                    float a=j*PI/6;
                    Lump(crystal,root+pose*new Vector3(.41f*Sin(a),1.9f,.41f*Cos(a)),pose,new(.16f,1.18f,.16f));
                }
                Lump(crystal,root+pose*new Vector3(0,1.9f,0),pose,new(.36f,1.18f,.36f));
                // The sill can lie below the centre of the shaft on a slope.
                if(outside+extra==0)
                {
                    var sill=facing*new Vector3(0,0,1.55f);
                    float bottom=Min(0,Snow(m.East+sill.x,m.North+sill.z)-m.Height)-.28f;
                    float mid=(.88f+bottom)*.5f;
                    Lump(crystal,root+pose*new Vector3(0,mid,1.55f),pose,new(.54f,mid-bottom,.32f));
                }
                for(int j=0;j<8;j++)
                {
                    var bank=new Vector3((j%2==0?-1:1)*(.37f+.13f*(j/2)),.09f,1.67f-.03f*j);
                    var foot=facing*bank;
                    bank.y=Snow(m.East+foot.x,m.North+foot.z)-m.Height+.025f;
                    Lump(j%3==0?rust:crystal,root+pose*bank,pose,new(.19f,.14f+.07f*Sin(j),.22f));
                }
            }
            for(int i=0;i<outside+extra;i++)
            {
                ref var a=ref (i<outside?ref party[i]:ref second[i-outside]);
                var local=facing*a.Position;
                double e=m.East+local.x,n=m.North+local.z;
                float y=Snow(e,n);
                var normal=new Vector3(y-Snow(e+.3,n),.3f,y-Snow(e,n+.3)).normalized;
                a.Position=Root(e,n,y);
                a.Normal=turn*normal;
                a.Up=turn*Vector3.up;
                a.Forward=pose*a.Forward;
                if(i>=outside) Target(key,a.Position+a.Up*.14f,.75f);
                models.Draw(in a,true);
                workers++;
                if(distance>28 || !(a.Feeding || a.CarryingFrost)) continue;
                var look=Quaternion.LookRotation(Vector3.ProjectOnPlane(a.Forward,a.Normal),a.Normal);
                float lift=a.Feeding?.5f+.5f*Cos(a.Phase):1;
                var load=a.Position+look*new Vector3(0,.035f+.095f*lift,.46f-.14f*lift)*a.Scale;
                Lump(crystal,load,look,new(.132f,.079f,.106f));
                Lump(rust,load+look*new Vector3(.05f,-.02f,.048f),look,new(.082f,.052f,.064f));
            }
        }

        static Mesh Clod()
        {
            const int sides=12;
            var points=new Vector3[9*sides];
            var faces=new int[8*sides*6];
            int f=0;
            for(int i=0;i<points.Length;i++)
            {
                float a=2*PI*(i%sides)/sides,b=PI*(i/sides)/8;
                points[i]=new Vector3(Sin(b)*Sin(a),Cos(b),Sin(b)*Cos(a))*(.94f+.12f*OceanWorld.Hash((uint)i));
                if(i<sides) continue;
                int j=i%sides==sides-1?i+1-sides:i+1;
                (faces[f++],faces[f++],faces[f++])=(i-sides,i,j);
                (faces[f++],faces[f++],faces[f++])=(j,j-sides,i-sides);
            }
            var mesh=new Mesh { name="Sieve frost",vertices=points,triangles=faces };
            mesh.RecalculateNormals();
            return mesh;
        }
    }
}
