using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("hemling")]
        static IEnumerator HemlingStudy(Vector3 spot,Vector3 light) => RimeLake(spot,light);

        // The living hem in the launch bell, at an hour of warm breath. It grazes,
        // clamps at one step, and starts again from the far side.
        [LookView("hemling-hem")]
        static IEnumerator HemlingHem(Vector3 spot,Vector3 light)
        {
            deadline+=2400;
            Helmet(false);
            game.enabled=false;
            Time.timeScale=1;
            Time.captureDeltaTime=1f/30;
            OceanWorld.World=LifeLake.Home;
            Set("InOrbit",false);
            double globe=OceanWorld.Radius;
            var lake=LifeLake.Nearest(185473.009,-385167.234,1,out var open);
            if(lake==null || open.Tower) throw new InvalidOperationException("Hemling bell moved");
            var side=new Vector2(-open.Along.y,open.Along.x);
            float low=open.Height-LifeLake.Hall;
            // Full breath with the water near a wader's knee.
            double hour=0;
            float best=float.PositiveInfinity;
            for(double t=300;t<130000;t+=300)
            {
                var tide=lake.Tide(t);
                float off=Mathf.Abs(lake.PoolLevel(open,t)-low-1.45f);
                if(tide.Out(open.Set) && tide.Draught>.5f && off<best) (hour,best)=(t,off);
            }
            BinarySystem.Reset(hour);
            double e=open.East+(lake.Way.x*34+open.Along.x*14),n=open.North+(lake.Way.y*34+open.Along.y*14);
            game.Local.ManualEntry(e/globe,n/globe,OceanWorld.IntactHeight(e,n)-LandingGear.Feet[0].y,Vector3.zero);
            game.StopTurn(Quaternion.identity);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            Vector3 At(Vector2 p,float up) => Place(open.East+p.x,open.North+p.y,low+up);
            Call(game,"SetStation",Expedition.Station.Walking);
            game.GetComponent<CharacterController>().enabled=false;
            var from=side*1.9f+open.Along*1.5f;
            var pit=new RimePit(open);
            float bed=pit.Bottom(open.East+from.x,open.North+from.y)-low;
            game.transform.position=At(from,bed+.02f);
            var eye=At(from,bed+1.6f);
            var target=At(side*4.6f-open.Along*.5f,1.75f);
            game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye,Quaternion.Inverse(game.Rotation)*Vector3.up));
            game.eyes.fieldOfView=55;
            IEnumerator Settle(int frames,double step=1d/30)
            {
                for(int i=0;i<frames || UnityEditor.ShaderUtil.anythingCompiling;i++)
                {
                    BinarySystem.Advance(step);
                    Set("Sun",SolarSystem.Observe(game));
                    game.weather.Simulate(game,1f/30);
                    Call(game.Cutter,"Lamp",false);
                    game.Fauna.Tick(1f/30);
                    yield return Frames(1);
                }
            }
            object Field(object of,string name) => of.GetType().GetField(name,Instance).GetValue(of);
            object Hem() => Field(Field(game.Fauna,"frost"),"hem") ?? throw new InvalidOperationException("No hem on the wall");
            (int shut,int gone,int all) State()
            {
                var shut=(float[])Field(Hem(),"shut");
                var wall=(float[])Field(Hem(),"wall");
                var got=(shut.Count(s=>s>.5f),wall.Count(w=>w<=0),shut.Length);
                Debug.Log(FormattableString.Invariant($"LOOK Hemlings epoch {BinarySystem.Time:F0} water {lake.PoolLevel(open,BinarySystem.Time)-low:F2} flow {lake.Tide(BinarySystem.Time).Draught:F2} shut {got.Item1} no wall {got.Item2} of {got.Item3}"));
                return got;
            }
            yield return Settle(300);
            var awake=State();
            if(awake.all==0 || awake.shut>0 || awake.gone>0) throw new InvalidOperationException("They do not graze");
            Save("hemling-hem-grazing");
            Tremor.Feel(open.East+from.x,open.North+from.y,Tremor.Step);
            yield return Settle(20);
            if(State().shut!=awake.all) throw new InvalidOperationException("Not all clamped at the step");
            Save("hemling-hem-clamped");
            // A quarter second a frame through the quiet minute.
            yield return Settle(210,.25);
            if(State().shut!=awake.all) throw new InvalidOperationException("Some woke within the minute");
            bool parted=false;
            for(int i=0;i<26;i++)
            {
                yield return Settle(10,.25);
                var shut=(float[])Field(Hem(),"shut");
                var at=(Vector2[])Field(Hem(),"at");
                float Far(int k) => (Hemlings.Out(open,at[k].x/RimePit.Radius,RimePit.Radius)-from).magnitude;
                var up=Enumerable.Range(0,shut.Length).Where(k=>shut[k]<.5f).Select(Far).ToArray();
                var down=Enumerable.Range(0,shut.Length).Where(k=>shut[k]>=.5f).Select(Far).ToArray();
                if(up.Length>2 && down.Length>2)
                {
                    parted=true;
                    if(up.Average()<=down.Average()) throw new InvalidOperationException("The near side woke first");
                }
            }
            if(!parted || State().shut>0) throw new InvalidOperationException("They did not begin again in turn");
            game.enabled=true;
        }

        static IEnumerator HemlingWall(Vector3 start,Vector3 outward,Vector3 down)
        {
            var along=Vector3.Cross(-down,outward);
            if(!Felt(start,outward,1.4f,out var wall)) throw new InvalidOperationException("No Hemling wall");
            var hem=new List<FaunaContact>();
            for(int i=-3;i<=3;i++)
            {
                var ray=start+along*(i*.125f)-down*(.062f*Mathf.Sin(i*2.1f));
                if(!Felt(ray,outward,1.4f,out var hit)) continue;
                hem.Add(new FaunaContact {Species=FaunaKinds.Hemling,Id=(uint)(i+5),Scale=1-.08f*Mathf.Abs(i),
                    Position=hit.point,Normal=hit.normal,Up=hit.normal,Forward=-down+along*(.45f*Mathf.Sin(i+1)),
                    Maturity=1,Vitality=1,Travel=Vector2.up,Phase=i});
            }
            var aim=wall.point+wall.normal*.018f;
            var camera=aim+wall.normal*1.45f+along*.85f-down*.14f;
            game.eyes.transform.SetPositionAndRotation(camera,Quaternion.LookRotation(aim-camera,-down));
            game.eyes.fieldOfView=11;
            var models=new FaunaModels();
            models.Look(game.eyes);
            for(int frame=0;frame<105;frame++)
            {
                Call(game.Cutter,"Lamp",false);
                foreach(var body in hem)
                {
                    var a=body;
                    a.Rest=Mathf.Clamp01((frame-80)/8f);
                    a.Graze=1;
                    a.Speed=.0005f;
                    a.Phase+=frame/40f;
                    models.Draw(in a,true,frame/30f);
                }
                models.Flush();
                yield return Frames(1);
                if(frame==79) Save("hemling-awake");
                if(frame==104) Save("hemling-clamped");
            }
            models.Dispose();
        }
    }
}
