#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Heliopause
{
    public static partial class HomeViews
    {
        static IEnumerator PlayBeds(HomeSite site)
        {
            var pans=site.Fittings.Values.Where(f=>f.Kind==HomeKind.SandBed).OrderBy(f=>f.Position.x).ToArray();
            var locker=site.Lockers.Values.Single();
            Require(locker.Put(Inventory.Tool.PaneSkin,540,-1)==540,"stock the locker");
            var source=Path.Combine(folder,"..","cellarer-founders","pair.json");
            var tray=JsonUtility.FromJson<JourneyRecord>(File.ReadAllText(source)).Trays.Single();
            var bed=tray.founders;
            Require(bed.sealedBed && bed.claim.Held,"claimed pair from Ochre "+bed.id);
            var cargo=new FounderCargo {town=tray.town,bed=bed,site=site.Id,fitting=pans[0].Id};
            game.RestoreCases(new[]{cargo});
            string id=bed.id;
            var pad=InputSystem.AddDevice<Gamepad>();
            IEnumerator Button(Key key,GamepadButton button,int count,bool controller)
            {
                if(controller) InputSystem.QueueStateEvent(pad,new GamepadState().WithButton(button));
                press(controller?Array.Empty<Key>():new[]{key});
                yield return frames(1);
                for(int i=1;i<count;i++){ InputSystem.Update(); yield return frames(1); }
                InputSystem.QueueStateEvent(pad,new GamepadState());
                press(Array.Empty<Key>());
                yield return frames(3);
            }
            IEnumerator Stock(int index,bool controller)
            {
                var pan=pans[index];
                Stand(World(site,new Vector3(pan.Position.x,.05f,1.25f)));
                yield return frames(6);
                yield return Aim(World(site,new Vector3(pan.Position.x,.94f,3)));
                if(KeeperSupply.Skins(site.Fittings[pan.Id])==0)
                    yield return Button(Key.F,GamepadButton.North,1,controller);
            }
            game.Pack.Stow();
            float runoff=0;
            Ledger.CollectRain(site,.5f,15,30,ref runoff);
            foreach(var lamp in site.Fittings.Values.Where(f=>f.Kind==HomeKind.Lamp).ToArray())
            {
                var dark=lamp;
                dark.State=0;
                site.Fittings[lamp.Id]=dark;
            }
            var spot=HomePower.Spot(site);
            var day=WorldClimate.DayAt(spot.World,spot.Latitude,spot.Longitude,spot.Height,BinarySystem.Time);
            BinarySystem.Reset(BinarySystem.Time+day.Sunset+60);
            site.Clock(BinarySystem.Time,0);
            FloraStarterTray.Step(site,7200);
            yield return Stock(1,true);
            yield return Stock(0,false);
            Debug.Log($"LOOK start {game.InspectFounders(site,game.FounderCases[id],out _).Issue} {game.Prompt}");
            yield return Button(Key.N,GamepadButton.DpadLeft,72,false);
            Require(game.FounderCases[id].Awake,"wake with N "+game.Prompt);
            yield return Button(Key.N,GamepadButton.DpadLeft,72,true);
            Require(!game.FounderCases[id].Awake,"sleep with left "+game.Prompt);
            yield return Button(Key.N,GamepadButton.DpadLeft,72,true);
            Require(game.FounderCases[id].Awake,"wake with left "+game.Prompt);
            for(int hour=1;hour<=11;hour++)
            {
                game.enabled=false;
                // Home.Tick runs power, air, wick and the first attended tenth.
                // AttendFounders caps a frame at 0.1 s, so run the other nine too.
                // Allow for the half-second feeding polls between rations,
                // but hold the first crop to one hour.
                int seconds=hour==11?3610:3600;
                for(int second=0;second<seconds;second++)
                {
                    BinarySystem.Advance(1);
                    game.Home.Tick(1);
                    for(int step=1;step<10;step++) game.AttendFounders(game.Home.Here,.1f);
                }
                cargo=game.FounderCases[id];
                Debug.Log($"LOOK {hour} bread {cargo.Bread} brood {cargo.broodSeconds} grown {cargo.Grown}");
                game.enabled=true;
                if(hour==1)
                {
                    Require(cargo.Bread && cargo.Hatched,"first bread and young");
                    var json=JsonUtility.ToJson(new JourneyRecord{FounderCases=game.SaveCases()});
                    game.RestoreCases(JsonUtility.FromJson<JourneyRecord>(json).FounderCases);
                }
                if(hour<=2)
                {
                    int before=game.Pack.Store.Holds(Inventory.Tool.Cellarbread);
                    yield return Aim(World(site,new Vector3(6,.94f,3)));
                    yield return Button(Key.R,GamepadButton.DpadRight,1,hour==2);
                    Require(game.Pack.Store.Holds(Inventory.Tool.Cellarbread)==before+1,"bread to pack");
                }
                if(hour<11)
                {
                    yield return Stock(1,hour%2==0);
                    yield return Stock(0,hour%2==1);
                }
            }
            InputSystem.RemoveDevice(pad);
            Require(cargo.Grown,"grown");
        }
    }
}
#endif
