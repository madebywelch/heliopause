using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    public sealed partial class TwoPilots
    {
        IEnumerator Hold(Vector3 aisle)
        {
            if(!IsHost)
            {
                Place(new(0,.08f,5.7f));
                yield return AimControl(new(0,1.2f,4.6f));
                yield return Wait("guest can operate the cargo bulkhead",()=>game.Prompt.Contains("Open cargo bulkhead"));
                yield return Tap(Key.E);
            }
            yield return Wait("the cargo bulkhead opens for both pilots",()=>game.Bay.CargoDoor.Aperture>.995f);
            if(!IsHost) Place(new(0,.08f,4.6f));
            else
            {
                yield return Wait("captain detects passenger in cargo doorway",()=>crew.CargoDoorBlocked);
                game.Bay.CargoDoor.Toggle();
                Verify(game.Bay.CargoDoor.Open,"cargo leaves cannot close on a passenger");
            }
            yield return Sync("cargo-threshold");
            if(!IsHost)
            {
                LookAt(game.eyes.transform.position+Vector3.back*10);
                KeyState(Key.W);
                yield return Wait("walk through the lock into the hold",()=>game.transform.position.z<3.4f,12);
                KeyState();
                Verify(!game.Outside && game.Feet.Grounded,"cargo deck supports guest inside pressure hull");
                Place(new(0,.06f,3.4f));
                yield return AimControl(Panel("Hold door",0));
                yield return Wait("guest reaches aft pad",()=>game.Prompt.Contains("Close cargo bulkhead"));
                yield return Tap(Key.E);
            }
            yield return Wait("guest isolates the hold before venting",()=>game.Bay.CargoDoor.Aperture==0);
            if(!IsHost)
            {
                Place(RampSwitch);
                yield return AimControl(Panel("Ramp",2));
                yield return Wait("guest reaches stern control",()=>game.Prompt.Contains("Lower stern"));
                yield return Tap(Key.E);
                yield return Wait("guest sees walkable treads mid deployment",()=>game.ObservedRamp.Walkable);
                Place(new Vector3(.5f,.06f,-8.1f));
                LookAt(game.eyes.transform.position+Vector3.back*10);
                KeyState(Key.W);
                yield return Wait("guest boards the extending ramp",()=>game.Outside && game.ObservedRamp.IsRider(game.transform.position),8);
                Verify(game.ObservedRamp.Moving,"rider reaches the ramp before it settles");
                yield return Wait("and walks down it",()=>game.transform.position.z< -10.5f,8);
                KeyState();
            }
            yield return Wait("replicated ramp reaches the ground",()=>game.ObservedRamp.Open && game.DoorOpen);
            var air=game.Atmosphere;
            Verify(game.ObservedRamp.SlopeDegrees>0 && game.OnSuit==!IsHost &&
                air.Exposed(ShipAir.Room.Cargo) && !air.Exposed(ShipAir.Room.Engineering) &&
                air.Oxygen(ShipAir.Room.Cargo)<air.Oxygen(ShipAir.Room.Cabin) &&
                air.Pressure(ShipAir.Room.Cabin)>101 && air.Pressure(ShipAir.Room.WetRoom)>101,
                "vented hold on suit, helm and utility room stay pressurized");
            var lamp=Array.Find(game.weather.GetComponentsInChildren<Light>(true),l=>l.name=="Hold starboard 6 lamp");
            Verify(lamp && lamp.enabled,"the open hold has a working loading light");
            yield return Sync("ramp-open");
            if(!IsHost)
            {
                yield return Wait("boots remain on the deployed tread",()=>game.Feet.Grounded &&
                    game.transform.position.y<-.05f && game.ObservedRamp.IsRider(game.transform.position));
            }
            else
            {
                yield return Wait("captain sees occupied ramp",()=>crew.RampBlocked);
                Verify(!crew.RampSweepBlocked && !game.ToggleCargoRamp() && !game.SealDoors() &&
                    game.RampRequested && !game.DoorsLocked,"occupied ramp blocks both local and helm closure");
            }
            yield return Sync("occupied");
            if(IsHost) game.systems.Toggle("Hold");
            yield return Wait("captain can darken occupied ramp",()=>!lamp.enabled,5);
            yield return Sync("ramp-dim");
            if(IsHost) game.systems.Toggle("Hold");
            yield return Wait("captain restores shared loading light",()=>lamp.enabled,5);
            if(IsHost)
            {
                yield return Tap(Key.I);
                yield return Wait("captain starts drive with a rider on the ramp",()=>game.DriveReady);
                yield return Tap(Key.Space);
                Verify(!game.Hovering && game.FreightLanded && game.Message.Contains("STERN") &&
                    game.ObservedRamp.Open && !game.DoorsLocked,"one press with a rider on the ramp only warns the captain");
                yield return new WaitForSeconds(.4f);
                double rest=game.Local.Position.y;
                yield return Tap(Key.Space);
                Verify(game.Hovering && game.RampRequested,"the second press lifts off all the same");
                yield return new WaitForSeconds(1);
                Verify(game.ObservedRamp.Open && crew.RampBlocked,"and the ramp stays down under its rider");
                KeyState(Key.C);
                yield return Wait("back on the ground with the rider",()=>game.FreightLanded && Math.Abs(game.Local.Position.y-rest)<.5);
                KeyState();
                Verify(game.RampRequested && game.ObservedRamp.Open,"it is still open on the ground");
                yield return Tap(Key.I);
            }
            yield return Sync("ramp-clearance");
            if(!IsHost)
            {
                // On a slow link the ship is still in the air here, and a walker outside is brought back in.
                yield return Wait("the passenger sees the ship on the ground",()=>Find(host).Frame.Landed && game.FreightLanded);
                yield return new WaitForSeconds(.5f);
                var apron=new Vector3(3.05f,.1f,-9.95f);
                Verify(Physics.Raycast(apron,Vector3.down,out var ground,5,Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore),"ground beneath outside stern control");
                Place(ground.point+Vector3.up*.08f);
                yield return Wait("guest stands outside the ramp sweep",()=>game.Outside && game.Feet.Grounded &&
                    !game.ObservedRamp.Blocked(game.transform.position));
                LookAt(Panel("Ramp",0));
                yield return Wait("guest reaches exterior control",()=>game.Prompt.Contains("Raise and seal"));
                yield return Tap(Key.E);
            }
            yield return Wait("stern sealed and clear on both stations",()=>!crew.RampBlocked &&
                game.ObservedRamp.Safe && !game.DoorOpen);
            // Neither the ship nor the network may nudge someone on the ground.
            if(IsHost)
            {
                var suit=GameObject.Find("Crew "+guest);
                yield return Wait("the guest's boots stay put on the captain's screen",()=>Find(guest).Frame.Grounded &&
                    CrewCoordinates.Relative(crew.Berth,Find(guest).Frame.Spot,out var ground,out _) &&
                    suit && suit.activeSelf && Vector3.Distance(suit.transform.position,ground)<.005f);
            }
            yield return Sync("resealed");
            if(!IsHost)
            {
                Verify(game.Outside && game.OnSuit,"guest stays on suit outside the sealed hull");
            }
            yield return Unmask();
            if(!IsHost)
            {
                yield return Wait("guest can reopen from outside",()=>game.Prompt.Contains("Lower stern"));
                yield return Tap(Key.E);
            }
            yield return Wait("stern deployed before departure",()=>game.ObservedRamp.Open);
            if(!IsHost)
            {
                Place(aisle);
                LookAt(game.eyes.transform.position+Vector3.forward*10);
            }
            yield return Sync("reopened");
        }

        // Clean air on Vesper takes the guest's visor off and foul air puts it
        // back, and the captain sees both happen.
        IEnumerator Unmask()
        {
            MeshRenderer Head() => GameObject.Find("Crew "+guest)?.GetComponentInChildren<BubbleHelmet>()?.Head;
            var gear=crew.Get<CrewGear>();
            // A shut dome is a mirror. The window of the cabin suit still shows the face.
            if(IsHost) yield return Wait("captain sees the guest's shut visor",()=>gear.Sealed(guest) && Head() && Head().enabled==(gear.Worn(guest)==Outfit.Cabin));
            yield return Sync("visor-shut");
            // Rain can keep the glass down even while the guest breathes outside air.
            var panel=game.weather.DebugPanel;
            if(IsHost) Verify(panel.Set(game,WeatherPreset.Clear),"host clears the sky over the ramp");
            yield return Wait("clear sky at the ramp",()=>panel.Selected==WeatherPreset.Clear && game.weather.LocalAir.Rain==0);
            FoulAir.Set(game,false);
            if(!IsHost)
            {
                yield return Wait("the guest breathes Vesper's air",()=>!game.OnSuit && game.OpenAir);
                yield return Wait("the guest's visor is up",()=>game.Visor.Worn==0);
            }
            else yield return Wait("captain sees the guest's face",()=>!gear.Sealed(guest) && Head() && Head().enabled);
            yield return Sync("visor-up");
            FoulAir.Set(game,true);
            if(!IsHost) yield return Wait("the guest's visor is shut",()=>game.OnSuit && game.Visor.Worn==1);
            else yield return Wait("captain sees it shut",()=>gear.Sealed(guest) && Head() && Head().enabled==(gear.Worn(guest)==Outfit.Cabin));
            yield return Sync("visor-down");
            if(IsHost) Verify(panel.Set(game,WeatherPreset.Live),"host restores procedural weather");
            yield return Wait("live weather at the ramp",()=>panel.Selected==WeatherPreset.Live);
        }
    }
}
