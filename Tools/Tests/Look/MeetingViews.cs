using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // Animals where people are: a herd whose way leads through the ship and
    // through a home, and a hunt. The log counts every body found in a wall.
    public static partial class LookViews
    {
        static readonly Collider[] touched=new Collider[32];

        // Seconds that some animal spent inside a home or the ship.
        static (float home,float ship,string what) Trespass(FaunaField field,float dt)
        {
            float home=0,ship=0;
            string what="";
            for(int i=0;i<field.Count;i++)
            {
                var p=field[i];
                if(Homes.Inside(OceanWorld.World,p.East,p.North,0)>0) { home+=dt; what=$"{Kinds[p.Species]} in the home"; }
                int n=Physics.OverlapSphereNonAlloc(p.Position+game.eyes.transform.parent.up*(.9f*p.Scale),.25f*p.Scale,touched,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                for(int k=0;k<n;k++)
                    if(touched[k].transform.IsChildOf(game.damage.transform)) { ship+=dt; what=$"{Kinds[p.Species]} in {touched[k].name}"; break; }
            }
            return (home,ship,what);
        }

        // Ground on two sides of a thing, both fit to stand on.
        static bool Sides(double e,double n,float reach,out Vector2 way)
        {
            for(int k=0;k<24;k++)
            {
                way=new Vector2(Mathf.Sin(k*Mathf.PI/12),Mathf.Cos(k*Mathf.PI/12));
                bool good=true;
                for(int side=-1;side<=1 && good;side+=2)
                    for(float r=.4f;r<=1 && good;r+=.2f)
                    {
                        double x=e+way.x*side*reach*r,z=n+way.y*side*reach*r;
                        good=OceanWorld.IntactHeight(x,z)>1.5f && LifeLand.Slope(x,z)<11 && !OceanWorld.OverlapsRock(x,z,2);
                    }
                if(good) return true;
            }
            way=default;
            return false;
        }

        static IEnumerator Crossing(string label,double e,double n,float reach,Vector3 about,Vector3 light)
        {
            if(!Sides(e,n,reach,out var way)) { Debug.Log($"LOOK {label}: no open ground on two sides"); yield break; }
            using var s=new Scene { East=e,North=n,Inland=way,Kind=0,Start=BinarySystem.Time };
            game.enabled=false;
            Time.captureDeltaTime=1f/30;
            s.Field=new FaunaField(game);
            Direct(s,LifeSeason.Plenty,new RunChecks.Leg(LifeStation.Feed,s.E(-reach,0),s.N(-reach,0),4,FaunaAct.Graze),
                new RunChecks.Leg(LifeStation.Feed,s.E(reach,0),s.N(reach,0),9999,FaunaAct.Graze));
            RunChecks.Family(s.Field,904,0,s.E(-reach,0),s.N(-reach,0),7,2);
            float home=0,ship=0,near=999;
            string what="";
            var side=new Vector3(light.x,0,light.z).normalized;
            for(int i=0;i<30*150;i++)
            {
                BinarySystem.Advance(1/30d);
                s.Field.Only(lives);
                s.Field.Tick(1f/30,i%30>=26);
                var found=Trespass(s.Field,1f/30);
                home+=found.home; ship+=found.ship;
                if(found.what!="") what=FormattableString.Invariant($"{found.what} at {i/30f:F1} s");
                for(int k=0;k<s.Field.Count;k++) near=Mathf.Min(near,Vector3.ProjectOnPlane(s.Field[k].Position-about,Vector3.up).magnitude);
                if(i%30>=26)
                {
                    var middle=Vector3.zero;
                    for(int k=0;k<s.Field.Count;k++) middle+=s.Field[k].Position/s.Field.Count;
                    // From behind the herd, with what it walks round beyond it.
                    var away=Vector3.ProjectOnPlane(middle-about,Vector3.up).normalized;
                    if(Vector3.Dot(away,side)<.2f) away=(away+side).normalized;
                    var eye=middle+away*17;
                    eye.y=GroundUnder(eye)+2.2f;
                    var target=Vector3.Lerp(middle,about,.3f)+Vector3.up*1.2f;
                    game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
                    game.eyes.fieldOfView=58;
                    game.weather.Simulate(game,1f/30);
                    yield return Frames(1);
                    if(i%240==29) Save($"{label}-{i/30:000}");
                }
            }
            double off=0;
            for(int k=0;k<s.Field.Count;k++) off+=Math.Sqrt(Math.Pow(s.Field[k].East-s.E(reach,0),2)+Math.Pow(s.Field[k].North-s.N(reach,0),2))/s.Field.Count;
            Debug.Log(FormattableString.Invariant($"LOOK {label}: {s.Field.Count} animals, {home:F1} s inside the home, {ship:F1} s inside the ship {what}, nearest {near:F1} m from its middle, {off:F0} m from where they were bound"));
            game.enabled=true;
        }

        // The ship on its legs in fair weather, with open ground this far on two sides.
        static IEnumerator Berth(float reach)
        {
            game.enabled=true;
            BinarySystem.Reset(0);
            for(uint seed=1;seed<60;seed++)
            {
                game.Local.Park(LandingSite.Find(seed));
                if(reach==0 || Sides(game.Latitude*OceanWorld.Radius,game.SurfaceAngle*OceanWorld.Radius,reach,out _)) break;
            }
            game.StopTurn(LandingSite.Current.Pose);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            yield return Frames(150);
        }

        [LookView("meet-ship")]
        static IEnumerator MeetShip(Vector3 spot,Vector3 light)
        {
            deadline+=900;
            Helmet(false);
            yield return Berth(44);
            light=-RenderSettings.sun.transform.forward;
            yield return Crossing("meet-ship",game.Latitude*OceanWorld.Radius,game.SurfaceAngle*OceanWorld.Radius,44,Vector3.zero,light);
        }

        [LookView("meet-home")]
        static IEnumerator MeetHome(Vector3 spot,Vector3 light)
        {
            deadline+=900;
            Helmet(false);
            yield return Berth(0);
            light=-RenderSettings.sun.transform.forward;
            var site=HomeViews.Cabin(game);
            game.enabled=true;
            yield return Frames(120);
            game.Home.Locate(site,out var at,out _);
            yield return Crossing("meet-home",site.Anchor.East,site.Anchor.North,34,at,light);
        }

        [LookView("lives-hunt")]
        static IEnumerator Hunting(Vector3 spot,Vector3 light)
        {
            deadline+=900;
            using var s=new Scene();
            yield return Settle(s,0,0);
            light=-RenderSettings.sun.transform.forward;
            Direct(s,LifeSeason.Plenty,new RunChecks.Leg(LifeStation.Feed,s.E(40,0),s.N(40,0),9999,FaunaAct.Graze));
            RunChecks.Family(s.Field,904,0,s.E(40,0),s.N(40,0),7,2);
            uint hunter=s.Field.Put(77,FaunaPopulation.Riftstalker,0,s.E(78,-30),s.N(78,-30),0,false,.45f,-1,hungry:true);
            yield return s.Until(()=>s.Who(p=>p.Id==hunter && p.Hunt==HuntPhase.Pursuing)>=0,900,lives);
            int Prey() { int h=Find(s,hunter); return h<0?0:Mathf.Max(0,Find(s,s.Field[h].Quarry)); }
            var course=s.Field[Mathf.Max(0,Find(s,hunter))].Forward;
            for(int shot=0;shot<4;shot++)
            {
                for(int i=0;i<24;i++)
                {
                    int h=Mathf.Max(0,Find(s,hunter));
                    var middle=.5f*(s.Field[h].Position+s.Field[Prey()].Position)+Vector3.up*.9f;
                    var eye=middle+Beside(course,light,11);
                    eye.y=Mathf.Max(eye.y,GroundUnder(eye)+1.4f);
                    game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(middle-eye));
                    game.eyes.fieldOfView=54;
                    yield return s.Frame(1f/30,lives);
                }
                Save($"lives-hunt-{shot}");
                int now=Find(s,hunter);
                Debug.Log($"LOOK lives-hunt-{shot} {(now<0?"no hunter":s.Field[now].Hunt.ToString())}");
            }
        }
    }
}
