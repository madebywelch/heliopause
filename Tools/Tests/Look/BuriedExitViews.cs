using System;
using System.Collections;
using System.IO;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Heliopause
{
    public static partial class LookViews
    {
        // Supply the shot save beside this script, outside version control.
        [LookView("buried-exit")]
        static IEnumerator BuriedExit(Vector3 spot,Vector3 light)
        {
            var site=LandingSite.Current;
            Exception logic=null;
            try { CaveChecks.BuriedExit(site.East,site.North); }
            catch(Exception e) { logic=e; Log($"0214 logic failed {e}"); }
            finally { GroundLog.Reset(); }
            var profile=Path.Combine(Application.temporaryCachePath,Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(profile);
            File.Copy(Path.Combine(Environment.GetEnvironmentVariable("HELIOPAUSE_SOURCE"),"Tools/Tests/Look/0214.sav"),
                Path.Combine(profile,"Journey.sav"));
            Environment.SetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT",profile);
            typeof(Journey).GetField("store",Static).SetValue(null,null);
            Set(game,"TestFlight",false);
            if(Journey.Seed!=987735 || !Journey.Resume(game)) throw new InvalidOperationException("Cannot resume 0214");
            Resize(1728,1084);
            Helmet(false);
            game.enabled=true;
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            Time.captureDeltaTime=1f/30;
            yield return Frames(180);
            yield return Grip(Inventory.Tool.Grip);
            for(int i=0;i<30;i++) { Squeeze(MouseButton.Left); Press(); yield return Frames(1); }
            Squeeze(null);
            Press();
            yield return Frames(15);
            Vector3 Feet() => game.Rotation*game.transform.position;
            double east=game.Latitude*OceanWorld.Radius,north=game.SurfaceAngle*OceanWorld.Radius;
            float height=game.Local.Position.y;
            void Trace(int frame)
            {
                var p=Feet();
                float? Gap(float rise) => GroundLedger.Gap(east+p.x,height+p.y+rise,north+p.z);
                Log($"0214 frame {frame} feet {p:F2} altitude {height+p.y:F2} outside {game.Outside} grounded {game.Feet.Grounded} speed {game.Feet.VerticalSpeed:F2} gap boots {Gap(0):F2} knee {Gap(.5f):F2} recovery {game.Recovery:F2} cover {GroundLedger.Cover(east+p.x,height+p.y,north+p.z):F2}");
                if(game.Recovery>0) throw new InvalidOperationException("Picked up during exit");
            }
            for(int i=0;i<90;i++)
            {
                if(i<30) Press(Key.W); else Press();
                yield return Frames(1);
                Trace(i);
            }
            Save("door");
            if(!game.Outside) throw new InvalidOperationException("Still aboard");
            // Extend the actual cut with round tool strokes. Only W moves the pilot.
            var start=Feet();
            var way=Vector3.ProjectOnPlane(game.Rotation*game.transform.forward,Vector3.up).normalized;
            var run=way*2+Vector3.up;
            var at=new double3(east+start.x,height+start.y+1.35,north+start.z);
            for(int i=0;i<26;i++)
            {
                GroundJudge.Now(OceanWorld.World,new GroundChange(GroundKind.Dig,GroundForm.Round,at,(float3)run,1.45f,0,0));
                at+=(double3)(float3)run;
                yield return Frames(1);
            }
            for(int i=0;i<600 && (i<20 || !GroundDigest.Ready);i++) yield return Frames(1);
            for(int i=0;i<1200;i++)
            {
                Face((Quaternion.Inverse(game.Feet.Facing(0))*Quaternion.Inverse(game.Rotation)*Quaternion.LookRotation(way)).eulerAngles.y,-20);
                Press(Key.W);
                yield return Frames(1);
                if(i%15==0 || game.Recovery>0) Trace(90+i);
                var p=Feet();
                if(p.y>start.y+2 && game.Feet.Grounded && height+p.y>=OceanWorld.IntactHeight(east+p.x,north+p.z)-.25f)
                {
                    Press();
                    Face((Quaternion.Inverse(game.Feet.Facing(0))*Quaternion.Inverse(game.Rotation)*Quaternion.LookRotation(-way)).eulerAngles.y,18);
                    yield return Frames(15);
                    Trace(1290);
                    Save("surface");
                    if(logic!=null) throw logic;
                    yield break;
                }
            }
            throw new InvalidOperationException("Did not walk to the surface");
        }
    }
}
