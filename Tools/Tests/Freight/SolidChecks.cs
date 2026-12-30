using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // Run with HELIOPAUSE_FREIGHT_TEST=solid. SolidSweep compares the models with
    // the shapes that stop a suit, and then the pilot and the trike push against
    // the ship in the real game. Everything is read from the scene.
    public static partial class FreightChecks
    {
        static bool SolidOnly => Environment.GetEnvironmentVariable("HELIOPAUSE_FREIGHT_TEST")=="solid";
        static Transform Ship => game.weather.transform;

        static IEnumerator Solid()
        {
            for(int i=0;i<200 && !game.steps.Ready;i++) yield return null;
            if(game.Hull==ShipType.Kestrel) BuckledYoke();
            Sweep("shut",Ship);
            // The old rig only flies in replays. Its scene keeps square corners.
            if(!game.Model) yield break;
            yield return Push("ramp up",Round());
            game.transform.position=game.Hull.Deck.HelmExit;
            yield return OpenUp();
            Sweep("open",Ship);
            yield return Push("ramp down",Round());
            Peer();
            if(game.Trike!=null) yield return DriveAgainst("level",-1.2f,-.5f,.3f);
            game.transform.position=game.Hull.Deck.HelmExit;
            yield return Shut();
            yield return LandOnSlope(13);
            yield return Push("on a slope",Round());
            if(game.Trike!=null)
            {
                game.transform.position=game.Hull.Deck.HelmExit;
                yield return OpenUp();
                yield return Push("on a slope with the ramp down",Round());
                // A steep ramp stops the wheels at a seam to starboard, also without
                // any hull. Keep to the lane that the trike parks in.
                yield return DriveAgainst("on a slope",-1.2f,-.5f);
            }
            yield return SettleOn(2);
            yield return SettleOn(3);
        }

        static void BuckledYoke()
        {
            game.damage.RackHatch();
            game.damage.skin.Pump(true);
            var yoke=game.Model.Parts.First(p=>p.Mesh.name.EndsWith("Clamp yoke",StringComparison.Ordinal));
            var bent=ShipDetail.PhysicalMesh(yoke.Renderer.GetComponent<MeshFilter>());
            Require(bent!=yoke.Mesh && bent.isReadable,"torn hatch leaves a readable clamp yoke for rain");

            // Rain colliders ignore boots. Lay the same mesh flat away from the ship
            // and stand on the intact arm opposite the torn gasket.
            var plate=new GameObject("Yoke underfoot").AddComponent<MeshCollider>();
            plate.transform.SetPositionAndRotation(Vector3.up*50,Quaternion.Euler(0,0,90));
            plate.sharedMesh=bent;
            var pilot=new GameObject("Standing pilot").AddComponent<CharacterController>();
            pilot.transform.position=plate.transform.TransformPoint(new(2.77f,1,-4.99f))+Vector3.up*(pilot.height*.5f+.2f);
            Physics.SyncTransforms();
            Require((pilot.Move(Vector3.down*.5f)&CollisionFlags.Below)!=0,"buckled clamp yoke supports the pilot");
            Object.Destroy(pilot.gameObject);
            Object.Destroy(plate.gameObject);
            game.damage.Service();
            game.damage.skin.Pump(true);
        }

        // Another crew's ship is built from the same models by other code.
        static void Peer()
        {
            using var other=new CrewShip(game,game.Model);
            PutPilot(new(9,LandingGear.Feet[0].y,0));
            for(int i=0;i<3;i++) other.Show(Vector3.zero,Quaternion.identity,true,0,0,.1f,ramp:1);
            Sweep("another crew's ship",GameObject.Find("Remote "+game.Hull.Name).transform);
        }

        static IEnumerator Shut()
        {
            if(game.Bay.Door?.Open==true) game.Bay.Door.Toggle();
            if(game.Bay.CargoDoor?.Open==true) game.Bay.CargoDoor.Toggle();
            if(game.SideHatchOpen) Private("RequestHatch",false);
            if(game.RampRequested) game.ToggleCargoRamp();
            for(int i=0;i<300 && game.DoorOpen;i++) yield return null;
            Require(!game.DoorOpen,"shut every door");
        }

        static object Private(string method,params object[] with) =>
            typeof(Expedition).GetMethod(method,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(game,with);

        // Every door that the pilot can open, at once.
        static IEnumerator OpenUp()
        {
            if(game.Bay.Door?.Open==false) game.Bay.Door.Toggle();
            if(game.Bay.CargoDoor?.Open==false) game.Bay.CargoDoor.Toggle();
            if(game.Model) game.joinery.SetWet(true);
            if(!game.SideHatchOpen) Private("ToggleHatch",false);
            if(game.CargoRamp!=null && !game.RampRequested) game.ToggleCargoRamp();
            for(int i=0;i<300 && !(game.HatchAperture==1 && game.CargoRamp?.Open!=false && (game.steps.Ladder==null || game.steps.Ladder.Out==1));i++) yield return null;
            Require(game.HatchAperture==1 && game.CargoRamp?.Open!=false,"open every door");
            yield return new WaitForSeconds(1.5f);
        }

        // As Footing lets the pilot jump, on the ground and under the ceiling.
        static float Jump(Vector3 feet)
        {
            game.transform.position=feet;
            return game.Outside?.56f:.21f;
        }

        static void Sweep(string state,Transform subject)
        {
            float ground=LandingGear.Feet.Min(f=>f.y);
            var size=game.Hull.Size==Vector3.zero?new Vector3(9,5,16):game.Hull.Size;
            var area=new Bounds();
            area.SetMinMax(new(-size.x*.5f-2,ground+.02f,-size.z*.5f-9),new(size.x*.5f+2,ground+size.y,size.z*.5f+3));
            var home=game.transform.position;
            var watch=System.Diagnostics.Stopwatch.StartNew();
            using var sweep=new SolidSweep(subject);
            var faults=sweep.Run(state,area,Quaternion.identity,Jump,new Vector3(area.min.x+.5f,ground+.05f,0),Vector3.up*.05f);
            game.transform.position=home;
            // A tap or a handle may stick out. Below a dozen poses nobody walks into it.
            var large=faults.Where(f=>f.Count>=12).ToArray();
            Debug.Log($"CAPTURE {state} {sweep.Triangles} triangles, {sweep.Reached} poses, {sweep.Peeks} see behind a plate, " +
                $"{faults.Count} faults, {watch.Elapsed.TotalSeconds:F0} s"+string.Concat(faults.Take(30).Select(f=>"\nCAPTURE "+state+" "+f)));
            Require(!game.Model || large.Length==0 && sweep.Peeks<.005f*sweep.Reached,
                $"{state}, the solid shapes follow the drawn ones"+string.Concat(large.Take(8).Select(f=>"\n    "+f)));
        }
    }
}
