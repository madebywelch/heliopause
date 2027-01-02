using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    public sealed partial class TwoPilots
    {
        static void CheckCrushedRock()
        {
            // Force the last-rock case even when the landing has many outcrops.
            var rocks=new ShoreBuilder.Geometry((x,z)=>0,streamed:true);
            var random=new System.Random(519);
            rocks.Rock(random,Vector3.zero,1,1,1,0,6);
            int split=rocks.Count;
            rocks.Rock(random,Vector3.right*3,1,1,1,0,6);
            int corners=rocks.Corners;
            rocks.Move(0,split,0,true);
            Verify(rocks.Pack() && rocks.Corners==corners,"surviving rock keeps its triangle numbers");
            rocks.Move(split,rocks.Count,0,true);
            Verify(rocks.Pack() && rocks.Count==0,"crushing the last rock leaves no collider to cook");
            rocks.Rock(random,Vector3.zero,1,1,1,0,6);
            rocks.Move(0,rocks.Count,float.NaN,false);
            Verify(!rocks.Pack(),"a nonfinite replacement is rejected before cooking");
        }

        IEnumerator SwiftCrash()
        {
            yield return FormParty();
            if(IsHost) Take(Expedition.Station.Helm);
            yield return Wait("captain at helm",()=>Find(host).Frame.Seated);
            if(!IsHost) Act(CrewAction.Board,host);
            yield return Wait("passenger inside Swift",()=>Find(guest).Aboard==host &&
                game.ObservedHull==ShipType.Swift && !game.Outside);
            yield return Sync("aboard");
            if(Environment.GetEnvironmentVariable("CREW_LEAK")=="1")
            {
                // On the pad give the captain a known excess over the outside.
                // The guest gets both the hole and the falling pressure by wire.
                if(IsHost)
                {
                    var inward=new Vector3(0,-.45f,-.9f).normalized;
                    Verify(game.damage.skin.Plating.Touch(new Vector3(.45f,1.45f,3.75f),inward,1.2f,out var at),"Swift glass");
                    game.Atmosphere.Reset(200,100);
                    game.damage.Contact(at,inward,45,0);
                }
                yield return Wait("shared pressure and tear",()=>game.damage.LeakCount==1 &&
                    game.Atmosphere.Pressure(ShipAir.Room.Cabin)>game.AmbientPressure+15);
                var hole=game.damage.LeakPoint;
                var near=game.LeakPull(hole-Vector3.forward);
                Verify(near.z>0 && game.LeakPull(hole-Vector3.forward*4)==Vector3.zero,"pull near glass only");
                yield return Sync("pull");
                yield return Wait("flow subsides on both decks",()=>game.LeakPull(hole-Vector3.forward)==Vector3.zero);
                yield return Sync("complete");
                yield break;
            }
            double prior=game.Local.Position.y;
            if(IsHost)
            {
                if(!game.EngineOn) yield return Tap(Key.I);
                yield return Wait("drive ready",()=>game.DriveReady);
                yield return Tap(Key.H);
            }
            yield return Wait("both aloft",()=>game.Local.Position.y>prior+1.5 && !Find(host).Frame.Landed);
            yield return Sync("aloft");
            yield return SharedCrash();
            yield return Sync("complete");
        }

        IEnumerator WalkAfterCrash()
        {
            bool InsideCabin() => !game.Outside && Find(guest).Aboard==host &&
                !Find(guest).Frame.Outside && !Find(guest).Frame.Seated && (IsHost || game.Feet.Grounded);
            yield return Wait("passenger standing inside after impact",InsideCabin);
            var start=Find(guest).Frame.Feet;
            yield return Sync("standing");
            if(!IsHost)
            {
                LookAt(game.eyes.transform.position+Vector3.forward*10);
                KeyState(Key.W);
                yield return new WaitForSeconds(.35f);
                KeyState();
            }
            yield return Wait("both see passenger walk inside after impact",()=>
                InsideCabin() && Find(guest).Frame.Feet.z>start.z+.2f);
            yield return Sync("walked-free");
        }

        // The captain flies into the ground with a passenger on their feet. The
        // passenger lies in the same hole, feels it and never meets the soil in
        // the cabin, neither during the crash nor while the ship is pulled out.
        IEnumerator SharedCrash()
        {
            CheckCrushedRock();
            var flight=game.Local;
            double latitude=flight.Latitude,longitude=flight.Longitude,height=flight.Position.y;
            var pose=game.Rotation;
            double x=0,z=0;
            float deck=0;
            bool found=false;
            for(int i=0;i<240 && !found;i++)
            {
                double angle=i*Math.PI/12,far=140+60*(i/24);
                x=latitude*OceanWorld.Radius+far*Math.Cos(angle);
                z=longitude*OceanWorld.Radius+far*Math.Sin(angle);
                found=OceanWorld.TryLand(x,z,out deck,out var up) && deck>9 && up.y>.95f &&
                    OceanWorld.TryLand(x,z-45,out float before,out _) && before<deck+20 && !ImpactField.Intersects(x-24,z-24,x+24,z+24);
            }
            Verify(found,"open ground near the landing site");
            bool watching=true;
            float shaken=0,sunk=0;
            IEnumerator Watch()
            {
                while(watching)
                {
                    yield return null;
                    if(game.Local.InGround)
                    {
                        shaken=Mathf.Max(shaken,game.weather.Crash.Trauma);
                        sunk+=Time.deltaTime;
                    }
                }
            }
            if(!IsHost) typeof(Expedition).GetMethod("SetStation",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(game,new object[]{Expedition.Station.Walking});
            yield return Wait("passenger stands up",()=>!Find(guest).Frame.Seated);
            StartCoroutine(Watch());
            yield return Sync("diving");
            if(IsHost)
            {
                // Holding its place, the drive would catch the ship before the ground.
                if(game.EngineOn) game.HelmAction("Engine");
                game.StopTurn(Quaternion.Euler(8,0,0));
                game.Local.ManualEntry(x/OceanWorld.Radius,(z-45)/OceanWorld.Radius,deck+78,new Vector3(0,-78,45));
            }
            yield return Wait("the ship has come to rest",()=>Find(host).Frame.Landed && Find(host).Frame.Velocity.sqrMagnitude<.01f && game.Local.Position.y<deck+20);
            yield return Wait($"both crew lie in the ground, {game.Local.Position.y-deck:F1} m over it after {flight.Soil.EntrySpeed:F0} m/s",()=>game.Local.Embedded);
            Verify(game.Local.Buried>.2f && !game.Lost,$"{game.Local.Buried:P0} of the ship is buried");
            yield return new WaitForSecondsRealtime(1.5f);
            yield return WalkAfterCrash();
            // Strike gives the pilot full trauma. Passenger shake comes from
            // sampled motion through soil, so its peak depends on pose timing.
            // Require enough trauma to enable camera shake in CrashPlume.Feel.
            Verify(shaken>(IsHost ? .5f : .001f),$"the crash shakes the view in ground, {shaken:F3}");
            yield return Sync("buried-together");
            double bottom=Find(host).Frame.Altitude;
            sunk=0;
            if(IsHost)
            {
                if(!game.EngineOn) game.HelmAction("Engine");
                yield return Wait("drive restarts in the hole",()=>game.DriveReady);
                KeyState(UnityEngine.InputSystem.Key.Space);
            }
            yield return Wait("both crew leave the ground",()=>Find(host).Frame.Altitude>bottom+14 && game.Local.Position.y>bottom+14,40);
            if(IsHost) KeyState();
            watching=false;
            Verify(!game.Outside && Find(guest).Aboard==host && !Find(guest).Frame.Outside,"both inside after extraction");
            Verify(sunk>2 && !game.Local.InGround,$"both see the hull in the soil for {sunk:F1} s until it is clear");
            yield return Sync("pulled-free");
            if(IsHost)
            {
                game.damage.Service();
                game.StopTurn(pose);
                game.Local.ManualEntry(latitude,longitude,height,Vector3.zero);
            }
            yield return Wait("ship back over its landing site",()=>Math.Abs(game.Local.Position.y-height)<20 && Math.Abs(game.Local.Latitude-latitude)*OceanWorld.Radius<30);
            yield return Sync("after-crash");
        }
    }
}
