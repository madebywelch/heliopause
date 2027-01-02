using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    public static partial class LookViews
    {
        // Keep the same aim through both exposures. Let the world settle before
        // opening a window, since the pack and settings pause the simulation.
        static IEnumerator ScreenPair(Func<string,IEnumerator> draw)
        {
            foreach(string time in new[]{"day","night"})
            {
                if(time=="day") SunBetween(.25f,1.01f);
                else SunBetween(-1.01f,-.25f);
                yield return Frames(100);
                Debug.Log($"LOOK screens {time} sun {SolarSystem.Surface(OceanWorld.World,game.Latitude,game.SurfaceAngle,5,BinarySystem.Time).Direction.y:F2}");
                yield return draw("-"+time);
            }
        }

        [LookView("receiver-film")]
        static IEnumerator ReceiverFilm(Vector3 spot,Vector3 light)
        {
            game.enabled=true;
            var hud=game.GetComponent<Instruments>();
            hud.enabled=game.Settings.hud=true;
            Set(hud,"ShowFps",false);
            Helmet(false);
            yield return Home();
            game.Pack.Reset();
            game.Wear(Outfit.Field);
            var side=game.Hull.Side;
            Place(side.Sill+side.Out*9,0);
            SunBetween(-1.01f,-.25f);
            Time.captureDeltaTime=1f/30;
            yield return Frames(100);
            var look=side.Sill-game.transform.position;
            Face(Mathf.Atan2(look.x,look.z)*Mathf.Rad2Deg,25);
            game.Pack.Stow();
            game.Pack.Store.Slots[0]=ItemStack.Of(Tool.Detector);
            game.Pack.Store.Revision++;
            yield return Grip(Tool.Detector);
            using var film=System.IO.File.Create(System.IO.Path.Combine(Folder,"receiver.mjpg"));
            for(int frame=0;frame<90;frame++)
            {
                bool aim=frame>=18 && frame<64;
                Squeeze(aim?MouseButton.Right:null);
                Press();
                yield return Frames(1);
                film.Write(Jpeg());
                if(frame==12 || frame==48 || frame==84)
                {
                    if(game.Pack.Scanner.Aiming!=aim) throw new InvalidOperationException("Detector aim at "+frame);
                    Save("receiver-"+frame);
                }
            }
        }

        [LookView("screen-round")]
        static IEnumerator ScreenRound(Vector3 spot,Vector3 light)
        {
            deadline+=1800;
            game.enabled=true;
            var hud=game.GetComponent<Instruments>();
            hud.enabled=game.Settings.hud=true;
            Set(hud,"ShowFps",false);
            Helmet(false);
            yield return Home();
            var pack=game.Pack;
            pack.Reset();
            game.Wear(Outfit.Field);
            pack.Store.Add(ItemStack.Of(Tool.Steel,9),Inventory.BeltSize);
            pack.Store.Add(ItemStack.Of(Tool.Wire,3),Inventory.BeltSize);
            game.Goods.Restore(new JourneyRecord { Learned=new[]{(int)Tool.Steel,(int)Tool.Wire} });
            Stand(new Vector3(.25f,.05f,.1f),0,0);
            game.Feet.Reset();
            yield return Frames(50);
            Look(new Vector3(.58f,1.2f,1.1f));
            yield return ScreenPair(Cabin);

            SitMinute(Expedition.Station.Helm);
            Set("Exterior",false);
            yield return Frames(90);
            for(int i=0;i<12;i++) { Rub(new Vector2(0,-5),true); yield return Frames(1); }
            Rub(Vector2.zero,true);
            yield return ScreenPair(Bridge);
            Rub(Vector2.zero,false);

            yield return Home();
            var side=game.Hull.Side;
            Place(side.Sill+side.Out*9,0);
            yield return Frames(60);
            var look=side.Sill-game.transform.position;
            float yaw=Mathf.Atan2(look.x,look.z)*Mathf.Rad2Deg;
            Face(yaw,6);
            // Same stocked locker and furnace windows as visor-windows.
            var site=new HomeSite();
            site.Fittings[1]=new HomeFitting { Id=1, Kind=HomeKind.Locker };
            site.Fittings[2]=new HomeFitting { Id=2, Kind=HomeKind.Furnace };
            var locker=site.Lockers[1]=new ItemStore(ItemStore.Locker);
            locker.Add(ItemStack.Of(Tool.Carbon,6));
            locker.Add(Tool.Lamp);
            var fire=site.Lockers[2]=new ItemStore(ItemStore.Locker);
            fire.Add(Stuff.Lump(Matter.Iron,.75f));
            fire.Add(ItemStack.Of(Tool.Steel,4),Furnace.Half);
            yield return ScreenPair(GroundScreens);
            pack.Stow();
            pack.Store.Slots[0]=ItemStack.Of(Tool.Detector);
            pack.Store.Revision++;
            yield return Grip(Tool.Detector);
            Face(yaw,25);
            yield return ScreenPair(Detector);

            IEnumerator Window(string name,string suffix)
            {
                yield return Frames(20);
                if(!pack.Open) throw new InvalidOperationException(name+" closed");
                Save(name+suffix);
                pack.Close(game);
                yield return Frames(6);
            }

            IEnumerator Cabin(string suffix)
            {
                Save("cabin"+suffix);
                yield return Tap(Key.Tab);
                if(pack.Beside!=game.Stores) throw new InvalidOperationException("Tab did not open Swift's hold");
                yield return Window("hold",suffix);
                pack.Unlock(game,game.Goods);
                yield return Window("printer",suffix);
            }

            IEnumerator Bridge(string suffix)
            {
                game.avionics.RestorePages(default);
                yield return Frames(30);
                Save("helm"+suffix);
                game.avionics.OpenOreScanner();
                yield return Frames(30);
                Save("ore-scan"+suffix);
                game.Map.Show(game);
                yield return Frames(25);
                if(!game.Map.Open || !StarMap.AtHelm(game)) throw new InvalidOperationException("No ship chart");
                Save("system"+suffix);
                typeof(StarMap).GetProperty("FreightOpen").SetValue(game.Map,true);
                yield return Frames(20);
                Save("freight"+suffix);
                game.Map.Close();
                yield return Frames(8);
            }

            IEnumerator GroundScreens(string suffix)
            {
                Save("visor"+suffix);
                game.Map.Show(game);
                yield return Frames(25);
                if(!game.Map.Open) throw new InvalidOperationException("No ground map");
                Save("map"+suffix);
                game.Map.Close();
                yield return Frames(6);
                yield return Tap(Key.Tab);
                yield return Window("pack",suffix);
                Call(pack,"Show",game);
                pack.SelectPackPage(true);
                yield return Window("craft",suffix);
                pack.Unlock(game,site,1);
                yield return Window("locker",suffix);
                pack.Unlock(game,site,2);
                yield return Window("furnace",suffix);
                game.SetPaused(true);
                hud.OpenPage(SettingsTable.Display);
                yield return Frames(20);
                Save("settings"+suffix);
                game.SetPaused(false);
                yield return Frames(8);
            }

            IEnumerator Detector(string suffix)
            {
                Save("detector"+suffix);
                Squeeze(MouseButton.Right);
                for(int i=0;i<40;i++) { Press(); yield return Frames(1); }
                Save("detector-use"+suffix);
                Squeeze(null);
                Press();
                yield return Frames(10);
            }
        }
    }
}
