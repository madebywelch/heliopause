using System;
using System.Collections;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Heliopause
{
    // The small satellite let go beside Swift, folded, half open and open.
    // The scene is posed, the model is the game's. HELIOPAUSE_SHIP=Swift HELIOPAUSE_LOOK_VIEWS=tether-satellite
    public static partial class LookViews
    {
        // The sling that held it: its frame run out to the side, the yoke open and the webbing slack.
        static void EmptySling(int number)
        {
            var slings=game.Cargo.Slings;
            var bay=slings.Bay;
            var row=((Array)Get(slings,"rows")).GetValue(number);
            Set(row,"X",1.36f);
            Set(row,"Drop",1f);
            Set(row,"Idle",-1e6f);
            Call(slings,"Lay",row,number,0,bay.Row(number));
            var under=(List<Vector2>)Get(row,"Under");
            under.Clear();
            for(int i=-3;i<=3;i++) under.Add(new Vector2(i*.24f,bay.Rim-.05f-.21f*(1-i*i/12f)));
            Set(row,"Tight",.86f);
            Call(slings,"Across",row,number,bay.Row(number));
            Set(row,"Tight",0f);
            Set(row,"Drawn",0f);
            Set(row,"Hung",0);
        }

        // Thick cloud over a part of the land ahead, and a gap beside it.
        static bool Banked(double a,double b,float bearing,float cover)
        {
            float most=0, least=1;
            foreach(double metres in new[]{120000d,180000,250000,330000})
                foreach(float side in new[]{-.35f,0,.35f})
                {
                    var p=Along(a,b,bearing+side,metres);
                    var f=game.weather.Airflow.Front(p.latitude,p.angle);
                    if(f.Hazard.Hurricane>0) return false;
                    (most,least)=(Mathf.Max(most,f.Coverage),Mathf.Min(least,f.Coverage));
                }
            return most>cover && least<cover*.5f;
        }

        static IEnumerator Satellite(bool distance=false)
        {
            deadline+=1800;
            var hud=game.GetComponent<Instruments>();
            hud.enabled=false;
            Helmet(false);
            var line=(Spacewalk)Walk;
            SatelliteModel relay=null;
            // The waist, the relay and how it lies, where to look, and the sun: how high it stands
            // and how far to the right of the view.
            Vector3 at=new(-5.6f,-1.2f,-2.9f), sat=new(-4.52f,-1.12f,-1.40f), turn=new(6,80,-7), look=new(-1.6f,-1.42f,.9f);
            const float sun=.24f, aside=-110;
            // The place by its name, whether the gloves are on the line, and how much cloud lies ahead.
            var shots=new (string name,string place,bool haul,float cloud,float left,float right)[]
            {
                ("e","c",false,0f,1,1),
                ("f","c",true,0f,1,1),
                ("folded","c",true,0f,0,0),
                ("one","c",true,0f,1,.35f),
                ("g","g",false,.5f,1,1),
                ("h","h",false,.6f,1,1),
            };
            string chosen=Environment.GetEnvironmentVariable("HELIOPAUSE_LOOK_SHOTS")??"";
            if(distance) chosen="e";
            foreach(var s in shots)
            {
                if(chosen.Length>0 && Array.IndexOf(chosen.Split(','),s.name)<0) continue;
                OceanWorld.World=0;
                var spot=Scout("tether-satellite-"+s.place,sun-.03f,sun+.03f,aside,(a,b,bearing)=>
                    Sees(a,b,bearing,y=>y>60,160000,220000,300000) && Height(a,b)>0 &&
                    Forecast(a,b,60000,f=>f.Storm<.4f && f.Hazard.Hurricane==0) &&
                    (s.cloud==0 || Banked(a,b,bearing,s.cloud)));
                BinarySystem.Reset(spot.Epoch);
                game.Local.ManualEntry(spot.Latitude,spot.Angle,145000,Vector3.zero);
                Set("Path",game.Local.Exit());
                Set("InOrbit",true);
                game.weather.Airflow.Seek(SkyClock,145000,OceanWorld.Point(spot.Latitude,spot.Angle));
                var to=look-at;
                float heading=Mathf.Atan2(to.x,to.z);
                game.StopTurn(Quaternion.Euler(0,(spot.Bearing-heading)*Mathf.Rad2Deg,0));
                if(Phase=="Aboard")
                {
                    Stand(new Vector3(1.1f,.05f,0),90,0);
                    yield return Frames(300);
                    Call(game,"RequestHatch",true);
                    yield return Until("an open hatch",()=>game.HatchAperture>.99f,900);
                    if(Phase!="Adrift") line.Begin(Vector3.zero);
                }
                line.Line.Trail(Lifeline.Rail.Hatch,(HullShape)Get(Walk,"hull"),at);
                Set(Walk,"frame",Quaternion.identity);
                Set(Walk,"neck",1f);
                for(int i=0;i<150;i++)
                {
                    Set(Walk,"at",at);
                    Set(Walk,"speed",Vector3.zero);
                    var gaze=Quaternion.LookRotation(look-game.eyes.transform.position).eulerAngles;
                    Set(Walk,"yaw",Mathf.DeltaAngle(0,gaze.y));
                    Set(Walk,"pitch",Mathf.DeltaAngle(0,gaze.x));
                    Press();
                    yield return Frames(1);
                }
                for(int i=0;i<34 && s.haul;i++)
                {
                    Press(UnityEngine.InputSystem.Key.F);
                    yield return Frames(1);
                }
                relay??=new SatelliteModel(null);
                FreightCase.Grip(relay.Case,1);
                relay.Case.SetPositionAndRotation(sat,Quaternion.Euler(turn));
                var toSun=Quaternion.Inverse(game.Rotation)*SolarSystem.Observe(game).Direction;
                (relay.Left,relay.Right,relay.Aerial)=(s.left,s.right,s.left);
                relay.Tilt=relay.TiltFor(toSun);
                Tell("small satellite",relay.Case);
                Log($"satellite leaves tilt {relay.Tilt:F0} catch {Vector3.Dot(relay.Normal,toSun):F2}");
                EmptySling(3);
                Log($"satellite {s.name} {Phase} sun {toSun:F2} at {spot.Latitude:F3} {spot.Angle:F3} way {Way:F1} corners {(int)Get(Cord,"Corners")} steps stowed {game.steps.Stowed}");
                game.enabled=false;
                Time.timeScale=0;
                game.eyes.fieldOfView=62;
                game.eyes.transform.rotation*=Quaternion.Euler(0,0,-7);
                yield return Frames(60);
                while(ShaderUtil.anythingCompiling) yield return Frames(1);
                yield return Frames(3);
                if(distance) yield return SatelliteDistance(relay,toSun);
                else Save("satellite-"+s.name);
                Time.timeScale=1;
                game.enabled=true;
                yield return Frames(2);
            }
        }

        // tether-satellite-distance. Bracket each change with the cell reflection in view.
        static IEnumerator SatelliteDistance(SatelliteModel relay,Vector3 sun)
        {
            var eye=game.eyes;
            var group=relay.Case.GetComponent<LODGroup>();
            var levels=group.GetLODs();
            foreach(var level in levels)
            {
                long triangles=0;
                int parts=0;
                foreach(var renderer in level.renderers)
                {
                    if(!renderer.gameObject.activeInHierarchy) continue;
                    var mesh=renderer.GetComponent<MeshFilter>().sharedMesh;
                    for(int j=0;j<mesh.subMeshCount;j++) triangles+=mesh.GetIndexCount(j)/3;
                    parts+=mesh.subMeshCount;
                }
                Log($"satellite level {level.screenRelativeTransitionHeight} triangles {triangles} submeshes {parts}");
            }
            var forward=Quaternion.AngleAxis(18,Vector3.up)*-sun;
            eye.transform.rotation=Quaternion.LookRotation(forward)*Quaternion.Euler(0,0,-12);
            relay.Tilt=0;
            relay.Case.rotation=Quaternion.LookRotation(forward-sun);
            float span=group.size*QualitySettings.lodBias/(2*Mathf.Tan(eye.fieldOfView*Mathf.Deg2Rad*.5f));
            float first=span/levels[0].screenRelativeTransitionHeight;
            float second=span/levels[1].screenRelativeTransitionHeight;
            int frame=0;
            foreach(float range in new[]{2f,first*.99f,first*1.01f,second*.99f,second*1.01f})
            {
                relay.Case.position=eye.transform.position+forward*range;
                yield return Frames(12);
                Save($"satellite-pass-{++frame}");
            }
        }
    }
}
