using System;
using System.Collections;
using UnityEngine;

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
            string astray=null;
            // Dray's cab lies seven steps above her lock.
            float top=Hauls(game.ObservedHull) ? 1.7f : .7f;
            IEnumerator Watch()
            {
                while(watching)
                {
                    yield return null;
                    var feet=game.transform.position;
                    if(game.Local.InGround)
                    {
                        shaken=Mathf.Max(shaken,game.weather.Crash.Trauma);
                        sunk+=Time.deltaTime;
                    }
                    if(astray==null && (game.Outside || Mathf.Abs(feet.x)>2.2f || feet.y< -.3f || feet.y>top))
                        astray=$"{feet:F2}, outside {game.Outside}, embedded {game.Local.Embedded}, altitude {game.Local.Position.y:F1}";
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
            Verify(astray==null,"nobody was thrown out of the cabin by the crash, "+(astray??"all aboard"));
            // Strike gives the pilot full trauma. Passenger shake comes from
            // sampled motion through soil, so its peak depends on pose timing.
            // Require enough trauma to enable camera shake in CrashPlume.Feel.
            Verify(shaken>(IsHost ? .5f : .001f),$"the crash shakes the view in ground, {shaken:F3}");
            yield return Sync("buried-together");
            double bottom=Find(host).Frame.Altitude;
            sunk=0;
            if(IsHost)
            {
                game.damage.Patch();
                if(!game.EngineOn) game.HelmAction("Engine");
                yield return Wait("drive restarts in the hole",()=>game.DriveReady);
                KeyState(UnityEngine.InputSystem.Key.Space);
            }
            yield return Wait("both crew leave the ground",()=>Find(host).Frame.Altitude>bottom+14 && game.Local.Position.y>bottom+14,40);
            if(IsHost) KeyState();
            watching=false;
            Verify(astray==null,"the ground never reached anyone in the cabin on the way out, "+(astray??"all aboard"));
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
