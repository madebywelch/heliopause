using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        // Supply 0198.sav beside this file. Swift, seed 987735, the eye of shot 0198.
        [LookView("pit-stones")]
        static IEnumerator PitStones(Vector3 spot,Vector3 light)
        {
            var profile=Path.Combine(Application.temporaryCachePath,Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(profile);
            File.Copy(Path.Combine(Environment.GetEnvironmentVariable("HELIOPAUSE_SOURCE"),"Tools/Tests/Look/0198.sav"),
                Path.Combine(profile,"Journey.sav"));
            Environment.SetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT",profile);
            typeof(Journey).GetField("store",Static).SetValue(null,null);
            Set(game,"TestFlight",false);
            if(Journey.Seed!=987735 || !Journey.Resume(game)) throw new InvalidOperationException("Cannot resume 0198");
            Resize(3456,2168);
            Helmet(false);
            game.enabled=true;
            float prior=Time.captureDeltaTime;
            Time.captureDeltaTime=1f/30;
            yield return Frames(180);
            yield return Grip(Inventory.Tool.Grip);
            var eye=game.eyes.transform;
            var at=new Vector3(.10128574f,-.0553714f,-9.019779f);
            var look=new Quaternion(-.2909489f,.5593872f,-.2038167f,-.7489283f);
            var relative=Quaternion.Inverse(game.Feet.Facing(0))*look;
            var motor=game.GetComponent<CharacterController>();
            for(int pass=0;pass<3;pass++)
            {
                Face(relative.eulerAngles.y,relative.eulerAngles.x);
                yield return Frames(12);
                motor.enabled=false;
                game.transform.position+=at-eye.position;
                motor.enabled=true;
                Physics.SyncTransforms();
            }
            yield return Frames(60);
            Log($"pit-stones eye delta {Vector3.Distance(eye.position,at):F4} angle {Quaternion.Angle(eye.rotation,look):F3}");
            Save("pit-stones");
            Time.captureDeltaTime=prior;
        }
    }
}
