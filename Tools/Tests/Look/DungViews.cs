using System;
using System.Collections;
using UnityEditor;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("pasture-rest")]
        static IEnumerator PastureRest(Vector3 spot,Vector3 light)
        {
            deadline+=900;
            Helmet(false);
            game.Pack.Stow();
            RunChecks.Planting t=null;
            DungPat pat=default;
            Vector2 view=default;
            foreach(int seed in new[]{741,722,701,703,742,740,720,700})
            {
                game.Dung.Clear();
                foreach(var step in RunChecks.Plant(game,seed,26,true,x=>t=x)) yield return step;
                if(t.fault!=null) continue;
                int seen=0;
                for(int tick=0;tick<9000 && pat.id==0;tick++)
                {
                    t.Live(true,tick);
                    if(tick%80==0) yield return Frames(1);
                    while(seen<game.Dung.Count)
                    {
                        var candidate=game.Dung[seen++];
                        if(candidate.units<3 || candidate.Distance(t.feetEast,t.feetNorth)>110*110) continue;
                        for(int i=0;i<game.Fauna.Count;i++)
                        {
                            var p=game.Fauna[i];
                            if(p.Herd!=t.home.key || p.Rest<.9f || candidate.Distance(p.East,p.North)>2) continue;
                            if(!BedView(candidate,p,out view)) continue;
                            pat=candidate;
                            break;
                        }
                    }
                }
                if(pat.id!=0) break;
            }
            if(pat.id==0) throw new InvalidOperationException("No wild Reedhart settled after eating");
            var suit=Array.FindAll(game.GetComponentsInChildren<Renderer>(),r=>r.enabled);
            foreach(var part in suit) part.enabled=false;
            var up=Quaternion.Inverse(game.Rotation)*Vector3.up;
            IEnumerator Take(string label,Vector2 from,float aim,float fov)
            {
                (t.feetEast,t.feetNorth)=(pat.east+from.x,pat.north+from.y);
                for(int i=0;i<55 || ShaderUtil.anythingCompiling;i++)
                {
                    t.Stand(true);
                    var eye=game.eyes.transform.position;
                    var target=t.At(pat.east,pat.north,aim);
                    game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye,up));
                    game.eyes.fieldOfView=fov;
                    game.weather.Simulate(game,1f/4000);
                    t.plants.Refresh(false);
                    game.Fauna.Tick(0);
                    yield return Frames(1);
                }
                Save(label);
            }
            yield return Take("pasture-rest-1",view,.55f,46);
            for(int tick=0;tick<240;tick++)
            {
                t.Live(false,tick);
                if(tick%60==0) yield return Frames(1);
            }
            yield return Take("pasture-rest-2",view.normalized*.72f,.04f,26);
            CheckPat(pat);
            foreach(var part in suit) if(part) part.enabled=true;
            game.enabled=true;
        }

        static bool BedView(DungPat pat,FaunaContact subject,out Vector2 view)
        {
            var side=new Vector2(-subject.Direction.y,subject.Direction.x);
            var sun=game.Sun.Direction;
            var light=new Vector2(sun.x,sun.z).normalized;
            float best=float.NegativeInfinity;
            view=default;
            for(int step=0;step<36;step++)
            {
                float angle=step*10*Mathf.Deg2Rad;
                var axis=side*Mathf.Cos(angle)+subject.Direction*Mathf.Sin(angle);
                var eye=axis*4+subject.Direction*(.55f*subject.Scale);
                float clearance=2;
                for(int i=0;i<game.Fauna.Count;i++)
                {
                    var p=game.Fauna[i];
                    if(p.Herd!=subject.Herd || p.Id==subject.Id) continue;
                    var centre=new Vector2((float)(p.East-pat.east),(float)(LifeLand.Nearest(p.North,pat.north)-pat.north));
                    // Leave room for the whole resting body in the frame, narrowing to the eye.
                    for(int part=-1;part<=2;part++)
                    {
                        var point=centre+p.Direction*(part*.65f*p.Scale);
                        float along=Mathf.Clamp01(Vector2.Dot(point,eye)/eye.sqrMagnitude);
                        float gap=(point-eye*along).magnitude-.72f*p.Scale-(1-along)*subject.Scale;
                        clearance=Mathf.Min(clearance,gap);
                    }
                }
                if(clearance<0) continue;
                float score=clearance+Mathf.Abs(Mathf.Cos(angle))+.4f*Vector2.Dot(axis,light);
                if(score<=best) continue;
                best=score;
                view=eye;
            }
            return view!=default;
        }

        static void CheckPat(DungPat pat)
        {
            for(int g=0;g<=5000;g++)
                if(DungPat.Portion(g)*DungPat.Grams*8>g) throw new InvalidOperationException("Excess dung");
            var saved=JsonUtility.ToJson(new JourneyRecord{Dung=game.Dung.ToArray()});
            game.RestoreDung(JsonUtility.FromJson<JourneyRecord>("{}").Dung);
            if(game.Dung.Count!=0) throw new InvalidOperationException("Old journey gained dung");
            game.RestoreDung(JsonUtility.FromJson<JourneyRecord>(saved).Dung);
            int i=game.PatIndex(pat.id);
            if(i<0 || game.Dung[i].units!=pat.units) throw new InvalidOperationException("Lost pat on reload");
            var first=new ItemStore(ItemStore.Pack){Open=0};
            var second=new ItemStore(ItemStore.Pack);
            if(game.TakePat(pat.id,first)) throw new InvalidOperationException("Lost pat to a full pack");
            first.Open=uint.MaxValue;
            if(!game.TakePat(pat.id,first) || game.TakePat(pat.id,second) || !second.Empty ||
               Mathf.Abs(first.Kg-pat.units*DungPat.Grams*.001f)>.0001f) throw new InvalidOperationException("Pat claimed twice or wrong weight");
            if(pat.Weather(180,1,0) || pat.dry!=1 || !pat.Weather(300,0,1)) throw new InvalidOperationException("Weather failed");
            Debug.Log($"LOOK wild bed {pat.units*DungPat.Grams} g, mass bound, save, contested pickup and weather passed");
        }
    }
}
