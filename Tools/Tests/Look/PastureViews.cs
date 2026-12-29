using System;
using System.Collections;
using UnityEditor;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("pasture-crew")]
        static IEnumerator PastureCrew(Vector3 spot,Vector3 light) => ShowPasture(light,true);

        [LookView("vesper-pasture")]
        static IEnumerator Pasture(Vector3 spot,Vector3 light) => ShowPasture(light,false);

        static IEnumerator ShowPasture(Vector3 light,bool crew)
        {
            Helmet(false);
            var field=game.weather.GetComponent<FloraField>();
            game.Pack.Stow();
            game.enabled=false;
            var inv=Quaternion.Inverse(game.Rotation);
            var up=inv*Vector3.up;
            var ahead=Vector3.ProjectOnPlane(-light,up).normalized;
            var side=Vector3.Cross(up,ahead);
            var walk=game.Rotation*game.transform.position;
            double east=game.Latitude*OceanWorld.Radius+walk.x,north=game.SurfaceAngle*OceanWorld.Radius+walk.z;
            CrewPlants.Change lift=default;
            for(int i=-40;i<=40;i++)
            for(int j=-40;j<=40;j++)
            {
                if(!field.AimSedge(east+.38*i,north+.38*j,out var candidate,out _) || candidate.size<=lift.size) continue;
                lift=candidate;
            }
            if(lift.kind==0) throw new InvalidOperationException("No Ribbon Sedge in walking range");
            Vector3 At((int,int,int) site)
            {
                FloraField.SedgePoint(site,out double e,out double n);
                return Place(e,n,OceanWorld.Height(e,n));
            }
            var source=At(lift.Bed);
            if(crew)
            {
                const int peer=3;
                lift.carrier=peer;
                if(!field.AcceptSedge(ref lift,peer)) throw new InvalidOperationException("Crew lift rejected");
                using var mate=new CrewSuit(game,peer);
                var facing=Quaternion.LookRotation(-ahead,up);
                var target=source+up*1.38f+facing*new Vector3(.12f,0,.27f);
                var home=game.eyes.transform.position;
                game.eyes.transform.position=target-ahead*1.4f;
                void Pose()
                {
                    mate.Show(source,facing,12,Vector3.zero,false,false,1f/30,outside:true);
                    mate.CarryLoad(null,null,false,false,plant:CrewSuit.SedgeFor(game,peer));
                }
                Pose();
                var grip=Part<Transform>(mate,"plantGrip");
                if(!grip || !grip.gameObject.activeInHierarchy) throw new InvalidOperationException("Missing crew sedge");
                yield return Still("pasture-crew",target+facing*new Vector3(.65f,.12f,1.21f),target,up,42);
                lift.carrier=-1;
                if(!field.AcceptSedge(ref lift,peer)) throw new InvalidOperationException("Crew set rejected");
                Pose();
                if(grip.gameObject.activeSelf) throw new InvalidOperationException("Crew kept the planted sedge");
                game.eyes.transform.position=home;
                game.enabled=true;
                yield break;
            }
            field.MoveSedge(lift);
            if(!field.InHand(out _)) throw new InvalidOperationException("No lifted root");
            yield return Frames(12);
            yield return Still("pasture-gap",source+up*.77f-ahead*.69f,source+up*.035f,up,48);
            var eye=game.eyes.transform;
            eye.rotation=Quaternion.LookRotation(ahead-up*.26f,up);
            game.eyes.fieldOfView=62;
            for(int i=0;i<32;i++) { game.Tools.Tick(1f/30); yield return Frames(1); }
            if(!Part<Transform>(Part<HeldTools.SedgeModel>(game.Tools,"sedge"),"sod").gameObject.activeInHierarchy)
                throw new InvalidOperationException("The plug is missing from the glove");
            Save("pasture-carry");
            FloraField.SedgePoint(lift.Bed,out double x,out double z);
            CrewPlants.Change set=default;
            for(int i=0;i<400;i++)
            {
                double angle=i*2.4,r=1.8+i*.015;
                if(field.AimSedge(x+r*Math.Cos(angle),z+r*Math.Sin(angle),out var target,out string hint) && target.suitable)
                {
                    set=target;
                    Debug.Log("LOOK Pasture "+hint);
                    break;
                }
            }
            if(set.kind==0) throw new InvalidOperationException("No suitable gap for sedge");
            field.MoveSedge(set);
            game.Tools.Tick(1f/30);
            yield return Frames(4);
            FloraField.SedgePoint(set.Bed,out double u,out double v);
            if(!field.AimSedge(u,v,out var press,out _) || press.carrier!=-2)
                throw new InvalidOperationException("No soil to press");
            field.MoveSedge(press);
            var bed=At(set.Bed);
            yield return Still("pasture-set",bed+up*.49f-ahead*.87f+side*.16f,bed+up*.19f,up,43);
            game.enabled=true;
        }

        // The first evening of a farm on Vesper from the eyes of the one who planted:
        // the tuft and the herd, a visitor on its way, the bite, the short blades.
        // PastureChecks.cs knows the places. Take the first with the sun behind him.
        [LookView("pasture-bite")]
        static IEnumerator PastureBite(Vector3 spot,Vector3 light)
        {
            deadline+=900;
            Helmet(false);
            game.Pack.Stow();
            RunChecks.Planting t=null;
            bool lit=false;
            // An open seat fourteen metres off, with no rock and few plants before it.
            bool Seat(Vector2 sun)
            {
                float best=-1;
                var from=t.away;
                for(int k=0;k<40;k++)
                {
                    float a=k*Mathf.PI/20;
                    var way=new Vector2(Mathf.Sin(a),Mathf.Cos(a));
                    if(Vector2.Dot(way,t.away)<.2f || !OceanWorld.TryFloor(t.east+way.x*14,t.north+way.y*14,out float y) || y<1) continue;
                    bool open=true;
                    for(float d=0;d<=15 && open;d+=1) open=!OceanWorld.OverlapsRock(t.east+way.x*d,t.north+way.y*d,1.2f);
                    if(!open) continue;
                    var eye=t.At(t.east+way.x*14,t.north+way.y*14,1.05f);
                    var to=t.At(t.east,t.north,.7f)-eye;
                    float score=Vector2.Dot(way,sun)+1.2f-(t.plants.Identify(new Ray(eye,to.normalized),to.magnitude-1,out _,out _,out _)?.9f:0);
                    if(score>best) (best,from)=(score,way);
                }
                (t.feetEast,t.feetNorth)=(t.east+from.x*14,t.north+from.y*14);
                return best>.9f;
            }
            foreach(int seed in new[]{741,722,701,703,742,740,720,700})
            {
                foreach(var step in RunChecks.Plant(game,seed,15,true,x=>t=x)) yield return step;
                if(t.fault!=null) continue;
                var sun=SolarSystem.Surface(0,game.Latitude,game.SurfaceAngle,5,BinarySystem.Time).Direction;
                float behind=Vector2.Dot(new Vector2(sun.x,sun.z).normalized,t.away);
                Debug.Log(FormattableString.Invariant($"LOOK pasture-bite seed {seed}: sun {Mathf.Asin(sun.y)*Mathf.Rad2Deg:F0} high, {behind:F2} behind him"));
                if(lit=behind>-.3f && Seat(new Vector2(sun.x,sun.z).normalized)) break;
            }
            if(!lit) throw new InvalidOperationException("No herd in good light");
            var suit=game.GetComponentsInChildren<Renderer>();
            var shown=Array.FindAll(suit,r=>r.enabled);
            foreach(var part in shown) part.enabled=false;
            IEnumerator Take(string label,double e,double n,float tall,Vector3 target,float fov)
            {
                for(int i=0;i<45 || ShaderUtil.anythingCompiling;i++)
                {
                    BinarySystem.Advance(1/4000d);
                    game.weather.Simulate(game,1f/4000);
                    var eye=t.At(e,n,tall);
                    game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
                    game.eyes.fieldOfView=fov;
                    t.plants.Refresh(false);
                    game.Fauna.Tick(1f/4000);
                    yield return Frames(1);
                }
                Save(label);
                Debug.Log(FormattableString.Invariant($"LOOK {label} after {t.Since:F0} s, blades {t.Blades:F2}, {t.Herd()}"));
            }
            Vector3 Tuft(float up) => t.At(t.east,t.north,up);
            yield return Take("pasture-bite-1",t.east+t.away.x*2.6,t.north+t.away.y*2.6,1.65f,t.At(t.east-t.away.x*5,t.north-t.away.y*5,.5f),58);
            int tick=0;
            IEnumerator Until(Func<bool> so,float limit)
            {
                for(double end=t.Since+limit;!so() && t.Since<end;tick++) { t.Live(true,tick); if(tick%60==0) yield return Frames(1); }
                if(!so()) throw new InvalidOperationException("Nobody came: "+t.Herd());
            }
            yield return Until(()=>t.Nearest(out _)<7,300);
            t.Nearest(out int who);
            yield return Take("pasture-bite-2",t.feetEast,t.feetNorth,1.05f,Vector3.Lerp(Tuft(.6f),game.Fauna[who].Position,.5f),38);
            yield return Until(()=>t.Plug.clipped<.8f && t.Nearest(out int eats)<3 && game.Fauna[eats].Gaze.Bow>.95f,120);
            t.Nearest(out who);
            yield return Take("pasture-bite-3",t.feetEast,t.feetNorth,1.05f,Vector3.Lerp(Tuft(.5f),game.Fauna[who].Position+Vector3.up*.7f,.5f),18);
            yield return Until(()=>t.Plug.clipped<.35f,60);
            double full=t.Since;
            yield return Until(()=>t.Since>full+20,40);
            yield return Take("pasture-bite-4",t.east+t.away.x*1.3,t.north+t.away.y*1.3,1.05f,Tuft(.12f),50);
            foreach(var part in shown) if(part) part.enabled=true;
            t.plants.ClearHistory();
            game.enabled=true;
        }
    }
}
