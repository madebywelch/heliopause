using System;
using System.Collections;
using UnityEditor;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        // A Reedhart of a calm herd from a walker's eyes at 3, 10 and 30 m, with the sun
        // low in the morning and in the evening. Each picture is taken without
        // locks in the coat, as the game has it at half, and at
        // full, where the neck begins to look like wood.
        [LookView("reedhart-coat")]
        static IEnumerator ReedhartCoat(Vector3 spot,Vector3 light)
        {
            deadline+=1800;
            var skin=Resources.Load<Material>("ReedhartSkin");
            float shipped=skin.GetFloat("_Locks");
            try
            {
                foreach(bool morning in new[]{true,false})
                {
                    using var s=new Scene();
                    yield return Settle(s,0,0,(float)(SunAt(14,morning)-BinarySystem.Time));
                    Direct(s,LifeSeason.Plenty,new RunChecks.Leg(LifeStation.Feed,s.E(58,0),s.N(58,0),9999,FaunaAct.Graze));
                    RunChecks.Family(s.Field,904,s.Kind,s.E(58,0),s.N(58,0),7,1);
                    yield return s.Until(()=>false,45,lives);
                    light=-RenderSettings.sun.transform.forward;
                    game.eyes.fieldOfView=60;
                    foreach(int metres in new[]{3,10,30})
                    {
                        var eye=CoatSeat(s,light,metres,out int who);
                        uint id=s.Field[who].Id;
                        foreach(float locks in new[]{0,.5f,1})
                        {
                            skin.SetFloat("_Locks",locks);
                            for(int i=0;i<14 || ShaderUtil.anythingCompiling;i++)
                            {
                                var aim=Mid(s,Mathf.Max(0,Find(s,id)),-1,.75f);
                                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(aim-eye));
                                yield return s.Frame(1f/4000,lives);
                            }
                            Save($"reedhart-coat-{(morning?"morning":"evening")}-{metres}m-{locks*100:0}");
                        }
                        Debug.Log(FormattableString.Invariant($"LOOK reedhart-coat {(morning?"morning":"evening")} {metres} m, sun {Mathf.Asin(light.y)*Mathf.Rad2Deg:F0} degrees, {s.Field[Mathf.Max(0,Find(s,id))].Act}"));
                    }
                }
            }
            finally { skin.SetFloat("_Locks",shipped); }
        }

        // The same animal standing with its head up, as the game ships it, from 3 and 10 m.
        [LookView("reedhart-stand")]
        static IEnumerator ReedhartStand(Vector3 spot,Vector3 light)
        {
            deadline+=600;
            using var s=new Scene();
            yield return Settle(s,0,0,(float)(SunAt(24,true)-BinarySystem.Time));
            Direct(s,LifeSeason.Plenty,new RunChecks.Leg(LifeStation.Lookout,s.E(58,0),s.N(58,0),9999,FaunaAct.Watch));
            RunChecks.Family(s.Field,904,s.Kind,s.E(58,0),s.N(58,0),7,1);
            yield return s.Until(()=>false,45,lives);
            light=-RenderSettings.sun.transform.forward;
            game.eyes.fieldOfView=50;
            foreach(int metres in new[]{3,10})
            {
                var eye=CoatSeat(s,light,metres,out int who);
                uint id=s.Field[who].Id;
                for(int i=0;i<30 || ShaderUtil.anythingCompiling;i++)
                {
                    var aim=Mid(s,Mathf.Max(0,Find(s,id)),-1,.85f);
                    game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(aim-eye));
                    yield return s.Frame(1f/240,lives);
                }
                Save($"reedhart-stand-{metres}m");
                Debug.Log($"LOOK reedhart-stand {metres} m, {s.Field[Mathf.Max(0,Find(s,id))].Act}");
            }
        }

        // Hold the alarm at its peak on the same shore as reedhart-stand.
        [LookView("reedhart-ridge")]
        static IEnumerator ReedhartRidge(Vector3 spot,Vector3 light)
        {
            deadline+=600;
            using var s=new Scene();
            yield return Settle(s,0,0,(float)(SunAt(24,true)-BinarySystem.Time));
            Direct(s,LifeSeason.Plenty,new RunChecks.Leg(LifeStation.Lookout,s.E(58,0),s.N(58,0),9999,FaunaAct.Watch));
            RunChecks.Family(s.Field,904,s.Kind,s.E(58,0),s.N(58,0),7,1);
            yield return s.Until(()=>false,45,lives);
            using var models=new Disposer(new FaunaModels());
            light=-RenderSettings.sun.transform.forward;
            game.eyes.fieldOfView=60;
            foreach(int metres in new[]{2,24,60})
            {
                var eye=CoatSeat(s,light,metres,out int who);
                var hart=s.Field[who];
                hart.Alarm=1;
                var aim=hart.Position+Vector3.up*(metres==2?1.24f:.95f);
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(aim-eye));
                models.All.Look(game.eyes);
                for(int i=0;i<35 || ShaderUtil.anythingCompiling;i++)
                {
                    game.weather.Simulate(game,1f/4000);
                    models.All.Draw(in hart,true,20);
                    models.All.Flush();
                    yield return Frames(1);
                }
                Save($"reedhart-ridge-{metres}m");
            }
        }

        // Keep the coats, footing and sight line fixed as the sun sets.
        [LookView("vesper-markings")]
        static IEnumerator VesperMarkings(Vector3 spot,Vector3 light)
        {
            deadline+=900;
            Helmet(false);
            HideShip(true);
            double x=0,z=0;
            yield return Settle(9,WoodEdge,12,2,(e,n)=>(x,z)=(e,n));
            var plants=game.weather.GetComponent<FloraField>();
            using var models=new Disposer(new FaunaModels());
            var kinds=new[]{FaunaKinds.Reedhart,FaunaKinds.Pocketbill,FaunaKinds.Riftstalker};
            var group=new FaunaContact[3];
            Vector3 line=Vector3.zero;
            Vector3 Floor(Vector3 p) { p.y=GroundUnder(p); return p; }
            try
            {
                game.eyes.fieldOfView=68;
                foreach(bool day in new[]{true,false})
                {
                    BinarySystem.Reset(SunAt(day?38:3,false,x,z));
                    var origin=Place(x,z,OceanWorld.Height(x,z));
                    game.eyes.transform.position=origin+Vector3.up*1.6f;
                    for(int i=0;i<100;i++)
                    {
                        game.weather.Simulate(game,1f/60);
                        plants.Refresh(false);
                        yield return Frames(1);
                    }
                    plants.Refresh(true);
                    Physics.SyncTransforms();
                    light=-RenderSettings.sun.transform.forward;
                    if(day)
                    {
                        // Favour an open, level patch with a view down to the bird's feet.
                        var sun=Vector3.ProjectOnPlane(light,Vector3.up).normalized;
                        var random=new System.Random(42);
                        float best=float.NegativeInfinity;
                        for(int trial=0;trial<400;trial++)
                        {
                            var centre=Floor(origin+new Vector3(random.Next(-9,10),0,random.Next(-9,10)));
                            var off=Quaternion.Euler(0,random.Next(-65,66),0)*sun;
                            var right=Vector3.Cross(off,Vector3.up);
                            float score=0;
                            for(int j=-1;j<=1;j++)
                            {
                                var at=Floor(centre+right*(1.8f*j));
                                score-=Mathf.Abs(at.y-centre.y);
                                var foot=at+Vector3.up*.04f;
                                if(Physics.Raycast(foot,light,20)) score-=2;
                                foreach(int d in new[]{3,20})
                                {
                                    var to=Floor(centre+off*d)+Vector3.up*1.5f-foot;
                                    var ray=new Ray(foot,to);
                                    if(Physics.Raycast(ray,to.magnitude) || plants.Identify(ray,to.magnitude,out _,out _,out _))
                                        score-=j==0?10:4;
                                }
                            }
                            if(score<=best) continue;
                            best=score;
                            line=off;
                            for(int j=0;j<3;j++)
                            {
                                var at=Floor(centre+right*(1.8f*(j-1)));
                                var east=Floor(at+Vector3.right*.2f)-at;
                                var north=Floor(at+Vector3.forward*.2f)-at;
                                var size=FaunaModels.Build(kinds[j]).Size;
                                var face=((j==2?-right:right)+(j==1?-.5f:-.22f)*line).normalized;
                                group[j]=new FaunaContact {Species=kinds[j],Id=(uint)(j+1),Scale=size,FullScale=size,
                                    Position=at,Normal=Vector3.Cross(north,east).normalized,Up=Vector3.up,
                                    Forward=face,Direction=new Vector2(face.x,face.z),Maturity=1,Vitality=1,
                                    Act=FaunaAct.Watch,Nut=j==1};
                            }
                        }
                    }
                    foreach(int metres in new[]{3,20})
                    {
                        var eye=Floor(group[1].Position+line*metres)+Vector3.up*1.5f;
                        var aim=group[1].Position+Vector3.up*.8f;
                        game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(aim-eye));
                        models.All.Look(game.eyes);
                        for(int i=0;i<35 || ShaderUtil.anythingCompiling;i++)
                        {
                            game.weather.Simulate(game,1f/4000);
                            foreach(var animal in group) models.All.Draw(in animal,true,20);
                            models.All.Flush();
                            yield return Frames(1);
                        }
                        Save($"vesper-markings-{(day?"day":"dusk")}-{metres}m");
                        Debug.Log($"LOOK markings {metres} m sun {light} at {group[1].Position}");
                    }
                }
            }
            finally { HideShip(false); game.enabled=true; }
        }

        // When the sun next passes this height over the shore that Settle takes.
        static double SunAt(float degrees,bool rising)
        {
            RunChecks.Shore(new System.Random(400),out double e,out double n,out _);
            return SunAt(degrees,rising,e,n);
        }

        static double SunAt(float degrees,bool rising,double e,double n)
        {
            float Height(double t) => Mathf.Asin(SolarSystem.Surface(0,e/OceanWorld.Radius,n/OceanWorld.Radius,5,t).Direction.y)*Mathf.Rad2Deg;
            double step=SolarSystem.Period/2000,now=BinarySystem.Time;
            for(double t=now+step;t<now+2*SolarSystem.Period;t+=step)
                if(rising?Height(t-step)<degrees && Height(t)>=degrees:Height(t-step)>degrees && Height(t)<=degrees) return t;
            throw new InvalidOperationException($"The sun never passes {degrees} degrees");
        }

        // Broadside to a grown animal, the sun to one side, nobody and no trunk between.
        static Vector3 CoatSeat(Scene s,Vector3 light,float metres,out int who)
        {
            var sun=new Vector3(light.x,0,light.z).normalized;
            float best=float.NegativeInfinity;
            var seat=Vector3.zero;
            who=0;
            for(int i=0;i<s.Field.Count;i++)
            {
                var p=s.Field[i];
                if(p.Maturity<.9f) continue;
                for(int k=0;k<36;k++)
                {
                    var off=Quaternion.Euler(0,k*10,0)*Vector3.forward;
                    var eye=p.Position+off*metres;
                    eye.y=GroundUnder(eye)+1.65f;
                    float score=-Mathf.Abs(Vector3.Dot(off,p.Forward))-Mathf.Abs(Vector3.Dot(off,sun)-.35f);
                    if(Physics.Linecast(eye,p.Position+Vector3.up*.8f)) score-=3;
                    for(int j=0;j<s.Field.Count;j++)
                    {
                        if(j==i) continue;
                        var to=s.Field[j].Position-p.Position;
                        float along=Mathf.Clamp(Vector3.Dot(to,off),0,metres);
                        if((to-off*along).magnitude<1.6f) score-=2;
                    }
                    if(score<=best) continue;
                    (best,seat,who)=(score,eye,i);
                }
            }
            return seat;
        }
    }
}
