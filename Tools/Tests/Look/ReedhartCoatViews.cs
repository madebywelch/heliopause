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
