using System.Collections;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    public sealed partial class TwoPilots
    {
        // The captain sails with a passenger standing in the aisle. The fixture
        // skips the flight to the water and back.
        IEnumerator Harbour()
        {
            const BindingFlags hidden=BindingFlags.Instance|BindingFlags.NonPublic;
            double latitude=game.Local.Latitude,longitude=game.Local.Longitude,altitude=game.Local.Position.y;
            var pose=game.Rotation;
            var station=game.Seat;
            // Both note the berth before the captain leaves it. A slow guest used to note the open sea.
            yield return Sync("berth");
            if(!IsHost) typeof(Expedition).GetMethod("SetStation",hidden).Invoke(game,new object[]{Expedition.Station.Walking});
            else
            {
                double east=latitude*OceanWorld.Radius,north=longitude*OceanWorld.Radius;
                bool Deep(double x,double z)
                {
                    for(int i=-2;i<=2;i++) for(int j=-2;j<=2;j++) if(OceanWorld.ChartHeight(x+60*i,z+60*j)>-12) return false;
                    return true;
                }
                for(int ring=1;ring<400 && !Deep(east,north);ring++) for(int side=0;side<16 && !Deep(east,north);side++)
                    (east,north)=(latitude*OceanWorld.Radius+100*ring*Mathf.Sin(side*Mathf.PI/8),longitude*OceanWorld.Radius+100*ring*Mathf.Cos(side*Mathf.PI/8));
                Verify(Deep(east,north),$"open water for the crew at {east:F0}, {north:F0}");
                game.StopTurn(Quaternion.identity);
                game.Local.ManualEntry(east/OceanWorld.Radius,north/OceanWorld.Radius,.4,Vector3.down*.4f);
                KeyState(Key.C);
                yield return Wait("captain settles on the water",()=>game.Afloat);
                KeyState();
            }
            yield return Wait("both see the ship afloat",()=>Find(host).Frame.Afloat && !Find(host).Frame.Landed && game.Afloat);
            yield return new WaitForSeconds(3);
            yield return Sync("afloat");
            var feet=game.transform.position;
            foreach(var (key,axis,sign) in new[]{(Key.W,2,1),(Key.S,2,-1),(Key.D,0,1),(Key.A,0,-1)})
            {
                // The passenger's copy knows no drift. Count from the speed that the sea gives the ship.
                Vector3 Way() => Quaternion.Inverse(Quaternion.Euler(0,game.Attitude.x,0))*Find(host).Frame.Velocity;
                float adrift=Way()[axis];
                if(IsHost) KeyState(key);
                yield return Wait($"both see {key} move the floating ship",()=>(Way()[axis]-adrift)*sign>1.2f && game.Afloat && game.Translation[axis]*sign>.8f);
                yield return Sync("sail-"+key);
                if(IsHost) KeyState();
                yield return Wait($"the jets stop after {key}",()=>game.Translation.sqrMagnitude<.01f);
                yield return new WaitForSeconds(3);
                yield return Sync("glide-"+key);
            }
            if(!IsHost) Verify(game.Seat==Expedition.Station.Walking && !game.Outside && (game.transform.position-feet).magnitude<.1f,
                $"passenger keeps their place on the deck under way, moved {(game.transform.position-feet).magnitude:F2} m");
            if(IsHost) KeyState(Key.X);
            yield return Wait("both see the ship hold its place",()=>Find(host).Frame.Holding &&
                new Vector2(game.Local.Velocity.x,game.Local.Velocity.z).magnitude<1);
            yield return Sync("held");
            if(IsHost) KeyState(Key.W,Key.Space);
            yield return Wait("captain takes off from the water with the passenger",()=>!Find(host).Frame.Afloat && game.Hovering && game.Local.Position.y>4);
            yield return Sync("off-water");
            if(IsHost)
            {
                KeyState();
                game.StopTurn(pose);
                game.Local.ManualEntry(latitude,longitude,altitude,Vector3.zero);
            }
            else typeof(Expedition).GetMethod("SetStation",hidden).Invoke(game,new object[]{station});
            // The ship drifts on when the two of them note where they started, each at their own moment.
            double Away() => OceanWorld.Radius*System.Math.Sqrt(System.Math.Pow(game.Local.Latitude-latitude,2)+System.Math.Pow(game.Local.Longitude-longitude,2));
            yield return Wait("back above the berth",()=>!game.Afloat && Away()<150);
            Debug.Log($"CREW HARBOUR {Role} is {Away():F1} m from where they noted the berth");
            yield return Sync("harbour");
        }
    }
}
