using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Heliopause
{
    // On foot from 60 m to 1 m at the edge of a wood: to a Tidewillow, a Keepnut and
    // a fern. Nothing may jump where a plant changes its mesh. Each walk is a film
    // at 24 pictures a second. edge-walk.txt holds the distance and the place of the
    // plant in every one, so a jump can be looked up.
    //   ffmpeg -framerate 24 -i edge-tree.mjpeg edge-tree.mp4
    public static partial class LookViews
    {
        [LookView("wood-margin")]
        static IEnumerator WoodMargin(Vector3 spot,Vector3 light)
        {
            if(game.Hull!=ShipType.Swift) throw new InvalidOperationException("Expected Swift");
            var low=FlightSettings.Parse(game.Settings.Write());
            low.Choose("Low");
            low.Revision++;
            game.Settings=low;
            PictureOptions.Forced=true;
            yield return Frames(4);
            PictureOptions.Forced=false;
            yield return EdgeWalk(spot,light);
        }

        [LookView("edge-walk")]
        static IEnumerator EdgeWalk(Vector3 spot,Vector3 light)
        {
            deadline+=2400;
            const int Rate=24;
            const float Far=60,Near=1,Pace=2.65f; // the pace of Footing outside
            Helmet(false);
            HideShip(true);
            game.enabled=false;
            var field=game.weather.GetComponent<FloraField>();
            float step=Time.captureDeltaTime;
            // Late summer, with every leaf out.
            double year=LifeClock.Year(0,LifeClock.Now);
            BinarySystem.Advance((Math.Ceiling(year)+.68-year)*LifeClock.YearSeconds);
            bool Lit(double x,double z,out Habitat bed)
            {
                bed=default;
                if(!OceanWorld.TryLand(x,z,out float deck,out var normal) || normal.y<.97f) return false;
                bed=Habitat.Sample(x,z,deck+LandingGear.Feet[0].y,normal);
                return true;
            }
            bool Edge(double x,double z)
            {
                if(!Lit(x,z,out var here) || !here.Suitable(1) || here.Wooded<.15f) return false;
                int dense=0,open=0;
                for(int k=0;k<8;k++)
                {
                    float a=k*Mathf.PI/4;
                    if(!Lit(x+40*Mathf.Cos(a),z+40*Mathf.Sin(a),out var bed)) return false;
                    if(bed.Suitable(0) && bed.Wooded>.5f && bed.Glade<.5f) dense++;
                    else if(bed.Wooded<.25f || bed.Glade>.6f) open++;
                }
                return dense>=2 && open>=2;
            }
            var wanted=new List<string>{"tree","shrub","fern"};
            using var table=new StreamWriter(Path.Combine(Folder,"edge-walk.txt"));
            table.WriteLine("walk,frame,metres,x,foot,top,trees,treesCrossing,shrubs,shrubsCrossing");
            try
            {
                Time.captureDeltaTime=1f/Rate;
                for(int seed=31;seed<43 && wanted.Count>0;seed++)
                {
                    double east=0,north=0;
                    yield return Settle(seed,Edge,0,12,(x,z)=>(east,north)=(x,z));
                    double e0=game.Latitude*OceanWorld.Radius,n0=game.SurfaceAngle*OceanWorld.Radius;
                    var inverse=Quaternion.Inverse(game.Rotation);
                    var up=inverse*Vector3.up;
                    // Level coordinates around the ship, as Portraits gives them.
                    Vector3 Soil(Vector3 p) => new(p.x,OceanWorld.Height(e0+p.x,n0+p.z)-game.Local.Position.y,p.z);
                    game.eyes.transform.position=inverse*(Soil(Vector3.zero)+Vector3.up*1.7f);
                    // Patches with ferns and Keepnuts wait for the survey of the animals,
                    // which the halted game does not make by itself.
                    for(int i=-10;i<=10;i++)
                    for(int j=-10;j<=10;j++)
                    {
                        var deme=LifeAtlas.DemeAt(e0+i*FloraField.ShrubSide,n0+j*FloraField.ShrubSide);
                        if(!LifeAtlas.Ready(deme)) LifeAtlas.Survey(deme);
                    }
                    for(int i=0;i<200;i++) { game.weather.Simulate(game,1f/60); field.Refresh(false); yield return Frames(1); }
                    var centre=Soil(Vector3.zero);
                    var trees=field.Portraits(0,centre,130);
                    var low=field.Portraits(1,centre,70);
                    var sun=SolarSystem.Observe(game).Direction;
                    sun=new Vector3(sun.x,0,sun.z).normalized;
                    Debug.Log(FormattableString.Invariant($"LOOK edge seed {seed}: {trees.Count} trees, {low.Count(p=>p.name=="Keepnut")} Keepnuts, {low.Count(p=>p.name!="Keepnut")} ferns"));
                    foreach(string kind in wanted.ToArray())
                    {
                        var subjects=(kind=="tree" ? trees : low.Where(p=>p.name=="Keepnut"==(kind=="shrub")))
                            .Where(p=>new Vector2(p.at.x,p.at.z).magnitude<40).Take(40).ToArray();
                        float best=float.NegativeInfinity,tall=0;
                        Vector3 hero=default,way=default;
                        foreach(var s in subjects)
                        for(int k=0;k<24;k++)
                        {
                            var w=Quaternion.Euler(0,15*k,0)*Vector3.forward;
                            // What stands beside the path and how far off it.
                            float Bar((Vector3 at,float tall,string name) o,float wide)
                            {
                                var d=o.at-s.at;
                                d.y=0;
                                float along=Vector3.Dot(d,w);
                                if(d.magnitude<.1f || along<.3f || along>Far+1) return 0;
                                return Mathf.Max(0,1-(d-w*along).magnitude/wide);
                            }
                            float score=-4*trees.Sum(t=>Bar(t,2.2f))-1.5f*low.Sum(p=>Bar(p,.9f));
                            // The wood behind it, the sun from behind one shoulder.
                            score+=.15f*Mathf.Min(10,trees.Count(t=>Vector3.Dot((t.at-s.at).normalized,-w)>.8f));
                            score-=Mathf.Abs(Vector3.Dot(w,sun)-.6f)+(kind=="tree"?0:-.8f*s.tall);
                            float eye=Soil(s.at+w*Far).y+1.7f,goal=Soil(s.at).y+.5f*s.tall;
                            bool seen=true;
                            for(float m=2;m<=Far && seen;m+=4)
                            {
                                var g=Soil(s.at+w*m);
                                seen=g.y<Mathf.Lerp(goal,eye,m/Far)-.35f && Lit(e0+g.x,n0+g.z,out _);
                            }
                            if(seen && score>best) (best,hero,way,tall)=(score,s.at,w,s.tall);
                        }
                        Debug.Log(FormattableString.Invariant($"LOOK edge {kind}: {subjects.Length} subjects, best {best:F2}, {tall:F1} m tall at {hero}"));
                        if(best<-2.5f) continue;
                        if(Only=="wood-margin")
                        {
                            if(kind!="tree") continue;
                            foreach(int range in new[]{24,14,8})
                            {
                                var from=Soil(hero+way*range)+Vector3.up*1.7f;
                                var aimAt=hero+Vector3.up*Mathf.Min(.48f*tall,1.7f+.23f*range);
                                var facing=Quaternion.LookRotation(inverse*(aimAt-from),up);
                                game.eyes.transform.SetPositionAndRotation(inverse*from,facing);
                                game.eyes.fieldOfView=54;
                                for(int j=0;j<70;j++) { field.Refresh(true); yield return Frames(1); }
                                yield return Still($"wood-margin-{range}",inverse*from,inverse*aimAt,up,54);
                                Log($"wood-margin {range} seed {seed} eye {from:F3} target {aimAt:F3} trees {field.Count(0)} shrubs {field.Count(1)} sedge {field.Count(3)} triangles {UnityStats.triangles} draws {UnityStats.drawCalls}");
                            }
                            yield break;
                        }
                        wanted.Remove(kind);
                        float floor=Soil(hero+way*Far).y;
                        int frames=Mathf.CeilToInt((Far-Near)/Pace*Rate);
                        using var film=File.Create(Path.Combine(Folder,$"edge-{kind}.mjpeg"));
                        game.eyes.nearClipPlane=.03f;
                        game.eyes.fieldOfView=62;
                        for(int f=-70;f<=frames || ShaderUtil.anythingCompiling && f<0;f++)
                        {
                            float metres=Mathf.Max(Near,Far-Mathf.Max(0,f)*Pace/Rate);
                            var at=Soil(hero+way*metres);
                            floor=Mathf.Lerp(floor,at.y,.25f);
                            var eye=new Vector3(at.x,floor+1.7f,at.z);
                            // Far off the whole plant, close up what is at eye height or below it.
                            float aim=Mathf.Lerp(Mathf.Min(1.5f,.55f*tall),.5f*tall,Mathf.SmoothStep(0,1,Mathf.InverseLerp(2,16,metres)));
                            var target=hero+Vector3.up*aim;
                            game.eyes.transform.SetPositionAndRotation(inverse*eye,Quaternion.LookRotation(inverse*(target-eye),up));
                            game.weather.Simulate(game,1f/Rate);
                            field.Refresh(true);
                            yield return Frames(1);
                            if(f<0) continue;
                            film.Write(Jpeg());
                            var foot=game.eyes.WorldToViewportPoint(inverse*hero);
                            var top=game.eyes.WorldToViewportPoint(inverse*(hero+Vector3.up*tall));
                            table.WriteLine(string.Format(CultureInfo.InvariantCulture,"{0},{1},{2:F2},{3:F4},{4:F4},{5:F4},{6},{7},{8},{9}",
                                kind,f,metres,foot.x,foot.y,top.y,field.Count(0),field.Crossing(0),field.Count(1),field.Crossing(1)));
                        }
                        table.Flush();
                    }
                }
                if(wanted.Count==3) throw new InvalidOperationException("No clear walk at any edge");
                if(wanted.Count>0) Debug.Log("LOOK edge MISSING "+string.Join(", ",wanted));
            }
            finally
            {
                Time.captureDeltaTime=step;
                HideShip(false);
                game.enabled=true;
            }
        }
    }
}
