using System;
using System.Collections;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        // Two wild Rainferns from eye height, one and three metres from their fronds.
        // Then as large in the picture from where the middle and the far mesh take over.
        [LookView("fern-near")]
        static IEnumerator FernNear(Vector3 spot,Vector3 light)
        {
            deadline+=1200;
            Helmet(false);
            HideShip(true);
            game.enabled=false;
            var field=game.weather.GetComponent<FloraField>();
            // Late summer, with every leaf out.
            double year=LifeClock.Year(0,LifeClock.Now);
            BinarySystem.Advance((Math.Ceiling(year)+.68-year)*LifeClock.YearSeconds);
            bool Thicket(double x,double z)
            {
                if(!OceanWorld.TryLand(x,z,out float deck,out var normal) || normal.y<.97f) return false;
                var bed=Habitat.Sample(x,z,deck+LandingGear.Feet[0].y,normal);
                return bed.Suitable(1) && bed.Wooded>.15f && bed.Wooded<.5f;
            }
            int taken=0;
            string last="";
            for(int seed=51;seed<60 && taken<2;seed++)
            {
                double east=0,north=0;
                yield return Settle(seed,Thicket,0,12,(x,z)=>(east,north)=(x,z));
                double e0=game.Latitude*OceanWorld.Radius,n0=game.SurfaceAngle*OceanWorld.Radius;
                var inverse=Quaternion.Inverse(game.Rotation);
                var up=inverse*Vector3.up;
                Vector3 Soil(Vector3 p) => new(p.x,OceanWorld.Height(e0+p.x,n0+p.z)-game.Local.Position.y,p.z);
                game.eyes.transform.position=inverse*(Soil(Vector3.zero)+Vector3.up*1.7f);
                // The halted game does not survey its animals, and ferns wait for that.
                for(int i=-10;i<=10;i++)
                for(int j=-10;j<=10;j++)
                {
                    var deme=LifeAtlas.DemeAt(e0+i*FloraField.ShrubSide,n0+j*FloraField.ShrubSide);
                    if(!LifeAtlas.Ready(deme)) LifeAtlas.Survey(deme);
                }
                for(int i=0;i<200;i++) { game.weather.Simulate(game,1f/60); field.Refresh(false); yield return Frames(1); }
                var centre=Soil(Vector3.zero);
                var trees=field.Portraits(0,centre,90);
                var low=field.Portraits(1,centre,60);
                var sun=SolarSystem.Observe(game).Direction;
                sun=new Vector3(sun.x,0,sun.z).normalized;
                float best=float.NegativeInfinity;
                (Vector3 at,float tall,string name) hero=default;
                Vector3 way=default;
                foreach(var s in low.Where(p=>p.name!="Keepnut" && p.name!=last && new Vector2(p.at.x,p.at.z).magnitude<35))
                for(int k=0;k<24;k++)
                {
                    var w=Quaternion.Euler(0,15*k,0)*Vector3.forward;
                    float Bar(Vector3 o,float wide)
                    {
                        var d=o-s.at;
                        d.y=0;
                        float along=Vector3.Dot(d,w);
                        return d.magnitude<.1f || along<-1 || along>24 ? 0 : Mathf.Max(0,1-(d-w*along).magnitude/wide);
                    }
                    float score=s.tall-3*trees.Sum(t=>Bar(t.at,3))-2*low.Sum(p=>Bar(p.at,1.3f))-Mathf.Abs(Vector3.Dot(w,sun)-.5f);
                    score-=2*Mathf.Abs(Soil(s.at+w*20).y-s.at.y)/20;
                    if(score>best) (best,hero,way)=(score,s,w);
                }
                Debug.Log(FormattableString.Invariant($"LOOK fern seed {seed}: {low.Count} low, best {best:F2}, {hero.name} {hero.tall:F2} m"));
                if(best<-.6f) continue;
                last=hero.name;
                game.eyes.nearClipPlane=.03f;
                foreach(var (label,metres,fov) in new[]{("one",1.6f,62f),("three",3.6f,50f),("middle",15f,13f),("handover",17.5f,11.2f),("beyond",21f,9.3f)})
                {
                    var eye=Soil(hero.at+way*metres)+Vector3.up*1.7f;
                    var target=hero.at+Vector3.up*(.5f*hero.tall);
                    game.eyes.transform.SetPositionAndRotation(inverse*eye,Quaternion.LookRotation(inverse*(target-eye),up));
                    game.eyes.fieldOfView=fov;
                    for(int i=0;i<40 || ShaderUtil.anythingCompiling;i++)
                    {
                        game.weather.Simulate(game,1e-5f);
                        field.Refresh(true);
                        yield return Frames(1);
                    }
                    //OLD
                    Save($"fern-{taken}-{label}");
                }
                taken++;
            }
            HideShip(false);
            game.enabled=true;
            if(taken<2) throw new InvalidOperationException($"Only {taken} ferns in the clear");
        }
    }
}
