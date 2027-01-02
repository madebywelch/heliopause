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
        [LookView("fixed-printer")]
        static IEnumerator FixedPrinter(Vector3 spot,Vector3 light) =>
            PlayerViews.FixedPrinter(game,Frames,Lit,Stand,Save,Resize);

        [LookView("sound-sliders")]
        static IEnumerator SoundSliders(Vector3 spot,Vector3 light)
        {
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            Helmet(false);
            Lit(48,121);
            Stand(new Vector3(-.31f,.05f,.72f),270,14);
            yield return Frames(90);
            var s=game.Settings;
            s.volume=.9f; s.music=.4f; s.engine=.7f;
            s.weather=.6f; s.nature=.8f; s.cabin=.7f;
            s.breath=.4f; s.steps=.6f; s.warnings=.9f;
            var pad=InputSystem.AddDevice<Gamepad>();
            game.SetPaused(true);
            foreach(var (width,height) in new[]{(1920,1080),(2560,1080),(1280,720)})
            {
                Resize(width,height);
                InputSystem.QueueStateEvent(Mouse.current,new MouseState { position=new Vector2(12,12) });
                InputSystem.Update();
                yield return Frames(12);
                hud.OpenPage(SettingsTable.Display);
                hud.OpenPage(SettingsTable.Sound);
                hud.Do(Instruments.MenuStep.Down);
                hud.Do(Instruments.MenuStep.Down);
                yield return Frames(6);
                Save("sound-"+width);
                InputSystem.QueueStateEvent(pad,new GamepadState().WithButton(GamepadButton.DpadUp));
                InputSystem.Update();
                yield return Frames(3);
                InputSystem.QueueStateEvent(pad,new GamepadState());
                InputSystem.Update();
                yield return Frames(6);
                Save("sound-pad-"+width);
                yield return Tap(Key.LeftShift);
            }
            game.SetPaused(false);
            InputSystem.RemoveDevice(pad);
        }

        [LookView("pack-shortcuts")]
        static IEnumerator PackShortcuts(Vector3 spot,Vector3 light) => PackViews(false);

        [LookView("visor-windows")]
        static IEnumerator VisorWindows(Vector3 spot,Vector3 light) => PackViews(true);

        [LookView("storage-windows")]
        static IEnumerator StorageWindows(Vector3 spot,Vector3 light) => PackViews(true,true);

        [LookView("pack-rows")]
        static IEnumerator PackRows(Vector3 spot,Vector3 light) => PackViews(true,true,true);

        static IEnumerator PreviewMoves(Gamepad pad,bool controller,int steel,string picture)
        {
            var pack=game.Pack;
            int source=Inventory.SlotCount+Array.FindIndex(pack.Beside.Slots,s=>s.Item==Tool.Steel);
            float allowance=game.AttributeValue(PilotAttribute.Strength);
            void Check(bool ok,string step)
            {
                if(!ok) throw new InvalidOperationException(picture+" "+step);
            }
            IEnumerator Focus(int slot)
            {
                var pos=pack.ScreenSlot(slot).center*pack.PageScale;
                pos.y=Screen.height-pos.y;
                if(controller) game.Hands.Put(pos);
                else
                {
                    InputSystem.QueueStateEvent(Mouse.current,new MouseState { position=pos });
                    InputSystem.Update();
                }
                yield return Frames(4);
                Check(game.Hands.OnPad==controller && pack.Hover==slot,"focus "+slot);
            }
            IEnumerator Press(GamepadButton button)
            {
                InputSystem.QueueStateEvent(pad,new GamepadState().WithButton(button));
                InputSystem.Update();
                yield return Frames(3);
                InputSystem.QueueStateEvent(pad,new GamepadState());
                InputSystem.Update();
                yield return Frames(4);
            }
            IEnumerator Lift()
            {
                yield return Focus(source);
                if(controller) yield return Press(GamepadButton.West);
                else Check(pack.BeginDrag(source),"mouse lift");
                Check(pack.Dragging==source,"lift");
            }
            var original=pack.At(source);
            var partialStack=pack.At(steel);
            Check(original.Count==9 && partialStack.Count==Stuff.Bars-2,"setup");
            yield return Lift();
            yield return Focus(steel);
            var partialMove=pack.Destination(game.Load,allowance,"");
            Check(pack.Moving && partialMove.action.StartsWith("Place 2 in ") && partialMove.effect.Length>0,"two fit");
            Save(picture);
            Check(pack.Drop(steel) && pack.At(steel).Count==Stuff.Bars && pack.At(source).Count==7 &&
                partialMove.effect==Burden.Slowdown(game.Load.PaceAt(allowance)),"partial load");
            yield return Lift();
            yield return Focus(steel);
            Check(pack.Destination(game.Load,allowance,"").action=="Cannot put that here" && !pack.Drop(steel),"full");
            yield return Lift();
            yield return Focus(steel+1);
            var swap=pack.Destination(game.Load,allowance,"");
            Check(swap.action.StartsWith("Swap with ") && pack.Drop(steel+1) && pack.At(source).Item==Tool.Glass &&
                swap.effect==Burden.Slowdown(game.Load.PaceAt(allowance)),"swap");
            Check(pack.BeginDrag(steel+1) && pack.Drop(source),"restore swap");
            yield return Lift();
            yield return Focus(steel+3);
            if(controller) yield return Press(GamepadButton.LeftShoulder);
            int count=controller?6:7;
            var free=pack.Destination(game.Load,allowance,"");
            Check(free.item.StartsWith(count+" × ") && free.action.StartsWith("Place in "),"adjust");
            pack.CancelDrag();
            Check(pack.At(source).Count==7 && pack.At(steel+3).Empty,"cancel");
            yield return Lift();
            yield return Focus(steel+3);
            free=pack.Destination(game.Load,allowance,"");
            Check(pack.Drop(steel+3) && pack.At(steel+3).Count==7 && pack.At(source).Empty &&
                free.effect==Burden.Slowdown(game.Load.PaceAt(allowance)),"free slot");
            Check(pack.BeginDrag(steel+3) && pack.Drop(source),"restore free slot");
            pack.Store.Slots[steel]=partialStack;
            pack.Beside.Slots[source-Inventory.SlotCount]=original;
            Debug.Log("LOOK "+picture+" partial, full, swap, cancel, free and slowdown passed");
        }

        [LookView("stack-preview")]
        static IEnumerator StackPreview(Vector3 spot,Vector3 light) => PackViews(true,true,preview:true);

        static IEnumerator PackViews(bool windows,bool storage=false,bool rows=false,bool preview=false)
        {
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            Helmet(false);
            Lit(48,121);
            Stand(new Vector3(-.31f,.05f,.72f),270,14);
            yield return Frames(90);
            var pack=game.Pack;
            pack.Reset();
            pack.Fit(Outfit.Field);
            pack.Store.Add(ItemStack.Of(Tool.Steel,preview?Stuff.Bars-2:9),Inventory.BeltSize);
            pack.Store.Add(ItemStack.Of(Tool.Glass,4),Inventory.BeltSize);
            pack.Store.Add(ItemStack.Of(Tool.Wire,3),Inventory.BeltSize);
            int steel=Array.FindIndex(pack.Store.Slots,s=>s.Item==Tool.Steel);
            var site=new HomeSite();
            site.Fittings[1]=new HomeFitting { Id=1, Kind=HomeKind.Locker };
            site.Fittings[2]=new HomeFitting { Id=2, Kind=HomeKind.Furnace };
            var locker=site.Lockers[1]=new ItemStore(ItemStore.Locker);
            locker.Add(ItemStack.Of(Tool.Carbon,6));
            locker.Add(Tool.Lamp);
            var fire=site.Lockers[2]=new ItemStore(ItemStore.Locker);
            fire.Add(Stuff.Lump(Matter.Iron,.75f));
            fire.Add(ItemStack.Of(Tool.Steel,4),Furnace.Half);
            var pad=InputSystem.AddDevice<Gamepad>();
            if(windows)
            {
                game.Goods.Restore(new JourneyRecord { Learned=new[]{(int)Tool.Steel,(int)Tool.Glass,(int)Tool.Wire} });
                var pages=preview?new[]{"locker","hold"}:rows?new[]{"pack","locker","hold","furnace","printer-storage"}:
                    storage?new[]{"locker","furnace","hold","printer-storage"}:
                    new[]{"attributes","craft","locker","furnace","printer","map"};
                if(storage)
                {
                    if(game.Hull!=ShipType.Swift) throw new InvalidOperationException("Storage pictures need Swift");
                    if(preview) game.Stores.Clear();
                    game.Stores.Add(Tool.Cartridge,4);
                    if(preview)
                    {
                        locker.Add(ItemStack.Of(Tool.Steel,9));
                        game.Stores.Add(ItemStack.Of(Tool.Steel,9));
                    }
                }
                var sizes=rows?new[]{(1600,1000),(1280,720)}:
                    storage?new[]{(1920,1080),(2560,1080)}:new[]{(1280,720),(1920,1080),(2560,1080)};
                foreach(var (width,height) in sizes)
                {
                    Resize(width,height);
                    yield return Frames(12);
                    foreach(string name in pages)
                    {
                        InputSystem.QueueStateEvent(Mouse.current,new MouseState { position=new Vector2(12,12) });
                        InputSystem.Update();
                        if(name=="map") game.Map.Show(game);
                        else if(name=="printer") pack.Unlock(game,game.Goods);
                        else if(name=="printer-storage") { pack.Unlock(game,game.Goods); pack.SwitchPrinter(game); }
                        else if(name=="hold") { Call(pack,"Show",game); Call(pack,"OpenShip",game); }
                        else if(name is "locker" or "furnace") pack.Unlock(game,site,(ushort)(name=="locker"?1:2));
                        else
                        {
                            Call(pack,"Show",game);
                            pack.SelectPackPage(name=="craft");
                        }
                        yield return Frames(20);
                        if(name=="map"?!game.Map.Open:!pack.Open) throw new InvalidOperationException(name+" did not open");
                        if(preview) yield return PreviewMoves(pad,false,steel,name+"-"+width);
                        else Save(name+"-"+width);
                        if(height==1080)
                        {
                            InputSystem.QueueStateEvent(pad,new GamepadState().WithButton(GamepadButton.DpadRight));
                            InputSystem.Update();
                            yield return Frames(3);
                            InputSystem.QueueStateEvent(pad,new GamepadState());
                            InputSystem.Update();
                            yield return Frames(6);
                            if(preview) yield return PreviewMoves(pad,true,steel,name+"-pad-"+width);
                            else Save(name+"-pad-"+width);
                            yield return Tap(Key.LeftShift);
                        }
                        if(name=="map") game.Map.Close();
                        else pack.Close(game);
                        yield return Frames(5);
                    }
                }
                InputSystem.RemoveDevice(pad);
                yield break;
            }
            foreach(int height in new[]{720,1080})
            {
                Resize(height*16/9,height);
                yield return Frames(12);
                foreach(string kind in new[]{"pack","furnace","locker"})
                {
                    if(kind=="pack") Call(pack,"Show",game);
                    else pack.Unlock(game,site,(ushort)(kind=="locker"?1:2));
                    yield return Frames(8);
                    var point=pack.ScreenSlot(kind=="furnace"?Inventory.SlotCount+Furnace.Half:steel).center*pack.PageScale;
                    InputSystem.QueueStateEvent(Mouse.current,new MouseState { position=new Vector2(point.x,Screen.height-point.y) });
                    InputSystem.Update();
                    yield return Frames(8);
                    Save(kind+"-"+height);
                    if(kind=="locker")
                    {
                        InputSystem.QueueStateEvent(pad,new GamepadState().WithButton(GamepadButton.DpadRight));
                        InputSystem.Update();
                        yield return Frames(3);
                        InputSystem.QueueStateEvent(pad,new GamepadState());
                        InputSystem.Update();
                        yield return Frames(6);
                        Save("controller-"+height);
                        yield return Tap(Key.LeftShift);
                    }
                    pack.Close(game);
                    yield return Frames(4);
                }
                game.SetPaused(true);
                hud.OpenPage(SettingsTable.Keys);
                yield return Frames(12);
                Save("keys-"+height);
                game.SetPaused(false);
                yield return Frames(5);
            }
            InputSystem.RemoveDevice(pad);
        }

        [LookView("hold-aboard")]
        static IEnumerator HoldAboard(Vector3 spot,Vector3 light)
        {
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            Helmet(false);
            Lit(48,121);
            Stand(new Vector3(-.31f,.05f,.72f),270,14);
            Resize(1920,1080);
            yield return Frames(90);
            var pack=game.Pack;
            pack.LoadBelt(true);
            game.Stores.Clear();
            game.Home.Ledger.Provision(game.FreightPeer,180);
            for(int i=0;i<47;i++) pack.Store.Add(Stuff.Lump(Matter.Iron,.75f),Inventory.BeltSize);
            game.Stores.Add(Tool.Cartridge,4);
            yield return Tap(Key.Tab);
            yield return Frames(8);
            const int first=Inventory.SlotCount;
            if(game.Outside || pack.Beside!=game.Stores || pack.BesideName!=game.Hull.Name ||
                !pack.BeginDrag(8) || !pack.Drop(first+1) || !pack.SendAcross(9))
                throw new InvalidOperationException("Tab and ore transfer aboard "+game.Hull.Name);
            var point=pack.ScreenSlot(first+1).center*pack.PageScale;
            InputSystem.QueueStateEvent(Mouse.current,new MouseState { position=new Vector2(point.x,Screen.height-point.y) });
            InputSystem.Update();
            yield return Frames(10);
            Save("hold-aboard");
            pack.Close(game);
        }

        [LookView("pack-drop")]
        static IEnumerator PackDrop(Vector3 spot,Vector3 light)
        {
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            Helmet(false);
            Lit(48,121);
            Stand(new Vector3(-.31f,.05f,.72f),270,14);
            Resize(1280,720);
            yield return Frames(90);
            var pack=game.Pack;
            pack.Reset();
            pack.Fit(Outfit.Field);
            pack.Store.Add(ItemStack.Of(Tool.Steel,9),Inventory.BeltSize);
            pack.Store.Add(ItemStack.Of(Tool.Glass,4),Inventory.BeltSize);
            pack.Store.Add(ItemStack.Of(Tool.Wire,3),Inventory.BeltSize);
            int steel=Array.FindIndex(pack.Store.Slots,s=>s.Item==Tool.Steel);
            void Check(bool ok,string what)
            {
                if(!ok) throw new InvalidOperationException("Pack drop "+what);
            }
            IEnumerator MouseAt(Vector2 point,bool down=false)
            {
                var state=new MouseState { position=new Vector2(point.x,Screen.height-point.y) };
                InputSystem.QueueStateEvent(Mouse.current,down?state.WithButton(MouseButton.Left):state);
                InputSystem.Update();
                yield return Frames(5);
            }
            Vector2 Center(int i) => pack.ScreenSlot(i).center*pack.PageScale;
            Call(pack,"Show",game);
            yield return Frames(8);
            yield return MouseAt(Center(steel));
            Check(pack.Hover==steel,"steel under mouse");
            Save("pack-drop-720");
            pack.Close(game);
            Resize(1920,1080);
            yield return Frames(12);
            var site=new HomeSite();
            site.Fittings[1]=new HomeFitting { Id=1, Kind=HomeKind.Locker };
            var locker=site.Lockers[1]=new ItemStore(ItemStore.Locker);
            locker.Add(ItemStack.Of(Tool.Carbon,6));
            locker.Add(Tool.Lamp);
            pack.Unlock(game,site,1);
            yield return Frames(8);
            yield return MouseAt(Center(steel));
            Check(pack.Hover==steel,"locker open");
            Save("pack-drop-1080");

            var pad=InputSystem.AddDevice<Gamepad>();
            IEnumerator Button(GamepadButton button)
            {
                InputSystem.QueueStateEvent(pad,new GamepadState().WithButton(button));
                InputSystem.Update();
                yield return Frames(3);
                InputSystem.QueueStateEvent(pad,new GamepadState());
                InputSystem.Update();
                yield return Frames(5);
            }
            yield return Button(GamepadButton.DpadRight);
            Check(game.Hands.OnPad,"controller");
            Save("pack-drop-pad");
            var ground=pack.GroundDrop;
            int calls=0,source=-1,amount=0;
            pack.GroundDrop=(int slot,int count,out string reason)=>
            {
                calls++;
                source=slot;
                amount=count;
                reason="Ground full";
                return false;
            };
            int focus=pack.Hover;
            Check(!pack.At(focus).Empty,"pad focus "+focus);
            yield return Button(GamepadButton.RightStick);
            Check(calls==1 && source==focus && amount==pack.Crates(focus),"R3");
            // Disconnecting the active controller deliberately pauses a solo game.
            yield return Tap(Key.LeftShift);
            InputSystem.RemoveDevice(pad);
            yield return MouseAt(Center(steel));
            IEnumerator Request(int n,params Key[] chord)
            {
                int before=calls;
                Press(chord);
                yield return Frames(2);
                Press();
                yield return Frames(2);
                Check(calls==before+1 && source==steel && amount==n && pack.Crates(steel)==9 &&
                    game.Answer=="Ground full","refused "+n);
            }
            yield return Request(9,Key.Q);
            yield return Request(4,Key.LeftShift,Key.Q);
            yield return Request(1,Key.LeftCtrl,Key.Q);
            int deed=Array.FindIndex(KeyMap.Deeds,d=>d.Id=="foot.drop");
            Check(KeyMap.Assign(game.Settings,deed,Key.F8)==null,"change key");
            yield return Tap(Key.Q);
            Check(calls==4,"old key silent");
            yield return Request(9,Key.F8);
            KeyMap.Reset(game.Settings);
            var outside=new Vector2(Screen.width-5,Screen.height*.5f);
            yield return MouseAt(Center(steel),true);
            yield return MouseAt(outside,true);
            yield return MouseAt(Center(steel));
            Check(calls==5 && pack.Dragging<0,"return to source");
            yield return MouseAt(Center(steel),true);
            yield return MouseAt(outside,true);
            yield return MouseAt(outside);
            Check(calls==6 && source==steel && amount==9 && pack.Crates(steel)==9,"outside");
            yield return MouseAt(Center(steel),true);
            yield return Tap(Key.Tab);
            yield return MouseAt(outside);
            Check(!pack.Open && calls==6 && pack.Dragging<0,"close cancels");
            pack.Use(game,6);
            yield return Frames(4);
            yield return Tap(Key.Q);
            Check(calls==7 && source==6 && pack.Held==Tool.Grip,"held tool stays on refusal");
            pack.Use(game,7);
            yield return Frames(4);
            yield return Tap(Key.Q);
            Check(pack.Function==Tool.Builder && calls==7,"builder keeps Q");
            pack.GroundDrop=ground;
            Debug.Log("LOOK pack drop inputs passed");
        }

        [LookView("pack-weight")]
        static IEnumerator PackWeight(Vector3 spot,Vector3 light)
        {
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            Helmet(false);
            Lit(48,121);
            Stand(new Vector3(-.31f,.05f,.72f),270,14);
            yield return Frames(90);
            var pack=game.Pack;
            pack.Reset();
            pack.Fit(Outfit.Field);
            pack.LoadBelt(true);
            var pad=InputSystem.AddDevice<Gamepad>();
            foreach(int width in new[]{1920,2560})
            {
                Resize(width,1080);
                yield return Frames(12);
                InputSystem.QueueStateEvent(Mouse.current,new MouseState { position=new Vector2(12,12) });
                InputSystem.Update();
                Call(pack,"Show",game);
                pack.SelectPackPage(false);
                yield return Frames(15);
                Save("pack-weight-"+width);
                int crates=width==1920?4:32;
                if(pack.Store.Put(Tool.Kit,crates,-1,Inventory.BeltSize)!=crates)
                    throw new InvalidOperationException("Could not load the pack for the weight view");
                pack.Recount();
                InputSystem.QueueStateEvent(pad,new GamepadState().WithButton(GamepadButton.DpadRight));
                InputSystem.Update();
                yield return Frames(3);
                InputSystem.QueueStateEvent(pad,new GamepadState());
                InputSystem.Update();
                yield return Frames(8);
                Save("pack-weight-pad-"+width);
                yield return Tap(Key.LeftShift);
                pack.Close(game);
            }
            InputSystem.RemoveDevice(pad);
        }

        [LookView("fixed-pack")]
        static IEnumerator FixedPack(Vector3 spot,Vector3 light)
        {
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            Helmet(false);
            Lit(48,121);
            Stand(new Vector3(-.31f,.05f,.72f),270,14);
            yield return Frames(90);
            var pack=game.Pack;
            pack.Reset();
            pack.LoadBelt(true);
            var store=pack.Store;
            int beltSlots=store.Used;
            for(int i=0;i<9;i++) store.Add(Stuff.Lump(Matter.Iron,.75f),8);
            store.Add(ItemStack.Of(Tool.Steel,2),9);
            store.Add(Tool.Glass,10);
            pack.Fit(Outfit.Field);
            Call(pack,"Show",game);
            var before=(ItemStack[])store.Slots.Clone();
            void Check(bool ok,string what)
            {
                if(!ok) throw new InvalidOperationException("Fixed pack "+what);
            }
            bool Move(int from,int to,int n) => Items.Move(store,from,store.Revision,store,to,store.Revision,n);
            Check(Move(8,27,3) && store.Slots[27].Charge==2.25 && Move(27,8,3),"split and rejoin ore");
            Check(pack.BeginDrag(9) && pack.Drop(17) && pack.BeginDrag(10) && pack.Drop(16),"leave gaps");
            Check(pack.BeginDrag(16) && pack.Drop(17),"swap glass and steel");
            Check(pack.BeginDrag(17) && !pack.Drop(28),"refuse a shut pocket");
            var record=new JourneyRecord { Poor=true };
            pack.Capture(record);
            Check(Inventory.ValidPack(record),"valid save");
            var restored=new Inventory();
            restored.Restore(record);
            for(int i=0;i<before.Length;i++)
            {
                Check(store.Slots[i].Equals(restored.Store.Slots[i]),"restore slot "+i);
                var item=before[i].Item;
                int total=0;
                foreach(var stack in before) if(stack.Item==item) total+=stack.Count;
                Check(restored.Store.Holds(item)==total,"count "+item);
            }
            Check(restored.Store.Used==beltSlots+3 && restored[16]==Tool.Steel && restored[17]==Tool.Glass,"keep arrangement");
            Debug.Log("LOOK fixed pack preserved every item and slot");
            InputSystem.QueueStateEvent(Mouse.current,new MouseState { position=new Vector2(Screen.width*.8f,Screen.height*.5f) });
            InputSystem.Update();
            yield return Frames(10);
            Save("fixed-pack");
            pack.Close(game);
        }

        [LookView("container-pack")]
        static IEnumerator ContainerPack(Vector3 spot,Vector3 light)
        {
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            Helmet(false);
            Lit(48,121);
            Stand(new Vector3(-.31f,.05f,.72f),270,14);
            yield return Frames(90);
            var pack=game.Pack;
            pack.Reset();
            pack.Fit(Outfit.Field);
            var site=new HomeSite();
            site.Fittings[1]=new HomeFitting { Id=1, Kind=HomeKind.Locker };
            site.Fittings[2]=new HomeFitting { Id=2, Kind=HomeKind.Furnace };
            var locker=site.Lockers[1]=new ItemStore(ItemStore.Locker);
            var fire=site.Lockers[2]=new ItemStore(ItemStore.Locker);
            locker.Add(ItemStack.Of(Tool.Steel,12));
            locker.Add(Tool.Lamp);
            locker.Add(ItemStack.Of(Tool.Glass,4));
            locker.Slots[3]=ItemStack.Of(Tool.Steel,6);
            fire.Add(Stuff.Lump(Matter.Iron,.75f));
            fire.Add(Stuff.Lump(Matter.Copper,.8f));
            fire.Add(ItemStack.Of(Tool.Steel,4),Furnace.Half);
            var closet=ItemStore.Closet();
            closet.Add(Tool.FieldSuit);
            closet.Add(Tool.CabinSuit);
            game.Stores.Add(ItemStack.Of(Tool.Wire,6));
            game.Stores.Add(ItemStack.Of(Tool.Cells,3));
            pack.Store.Add(ItemStack.Of(Tool.Carbon,6),Inventory.BeltSize);
            pack.Store.Add(ItemStack.Of(Tool.Wire,3),Inventory.BeltSize);
            pack.Recount();
            var other=new Inventory();
            const int first=Inventory.SlotCount;
            pack.Unlock(game,site,1);
            other.Unlock(game,site,1);
            void Check(bool ok,string action)
            {
                if(!ok) throw new InvalidOperationException("Container "+action);
            }
            int[] Count()
            {
                var totals=new int[256];
                foreach(var store in new[]{pack.Store,other.Store,locker,fire,closet,game.Stores})
                    foreach(var stack in store.Slots) totals[(int)stack.Item]+=stack.Count;
                return totals;
            }
            var before=Count();
            void Balanced(string action)
            {
                var after=Count();
                for(int i=0;i<after.Length;i++) Check(before[i]==after[i],action+" "+(Tool)i);
            }
            int seen=locker.Revision;
            Check(pack.BeginDrag(first) && other.SendAcross(first,3),"split");
            Balanced("split");
            Check(!pack.Drop(12) && !Items.Move(locker,0,seen,pack.Store,12,pack.Store.Revision),"stale");
            Balanced("stale");
            Check(pack.SendAcross(first+1),"quick move");
            Balanced("quick move");
            other.Hide();
            for(int i=0;i<first;i++) if(other.Store.Slots[i].Empty) other.Store.Slots[i]=ItemStack.Of(Tool.Lamp);
            other.Unlock(game,site,1);
            before=Count();
            Check(!other.SendAcross(first+2),"full pack");
            Balanced("full");
            other.Hide();
            Debug.Log("LOOK container split, quick move, stale drag and revision, full second pack balanced");
            // The refusal expires only while the open pack is repainted.
            float deadline=Time.unscaledTime+6f;
            while(game.Answer.Length>0 && Time.unscaledTime<deadline) yield return Frames(1);
            Check(game.Answer.Length==0,"full pack notice did not expire");
            var pad=InputSystem.AddDevice<Gamepad>();
            IEnumerator Press(GamepadButton button)
            {
                InputSystem.QueueStateEvent(pad,new GamepadState().WithButton(button));
                InputSystem.Update();
                yield return Frames(3);
                InputSystem.QueueStateEvent(pad,new GamepadState());
                InputSystem.Update();
                yield return Frames(5);
            }
            for(int pass=0;pass<2;pass++)
            {
                if(pass==1) { Resize(2560,1080); yield return Frames(10); }
                foreach(string kind in new[]{"locker","furnace","closet","stores"})
                {
                    if(kind=="closet") pack.Unhang(game,closet);
                    else if(kind=="stores") { Call(pack,"Show",game); Call(pack,"OpenShip",game); }
                    else pack.Unlock(game,site,(ushort)(kind=="locker"?1:2));
                    yield return Frames(5);
                    if(pass==0)
                    {
                        float scale=pack.PageScale;
                        var p=pack.ScreenSlot(first).center*scale;
                        InputSystem.QueueStateEvent(Mouse.current,new MouseState { position=new Vector2(p.x,Screen.height-p.y) });
                        InputSystem.Update();
                        yield return Frames(6);
                        Check(pack.Hover==first,kind+" mouse");
                    }
                    else
                    {
                        yield return Press(GamepadButton.DpadRight);
                        Check(game.Hands.OnPad,kind+" pad");
                    }
                    if(pass==0 && kind=="locker")
                    {
                        Save("locker-transfers");
                        Check(pack.BeginDrag(first),"lift steel");
                        float scale=pack.PageScale;
                        var point=pack.ScreenSlot(14).center*scale;
                        InputSystem.QueueStateEvent(Mouse.current,new MouseState { position=new Vector2(point.x,Screen.height-point.y) });
                        InputSystem.Update();
                        yield return Frames(6);
                        Check(pack.Moving && pack.Hover==14,"drag destination");
                    }
                    Save(kind+(pass==0?"-mouse":"-pad"));
                    pack.Close(game);
                    yield return Frames(3);
                }
            }
            InputSystem.RemoveDevice(pad);
            Balanced("controller");
            pack.Unlock(game,site,1);
            pack.TransferAcross(first,Inventory.Transfer.Half);
            Check(locker.Slots[0].Count==5,"half of nine leaves five");
            pack.TransferAcross(first,Inventory.Transfer.One);
            Check(locker.Slots[0].Count==4,"one");
            pack.TransferAcross(first,Inventory.Transfer.Kind);
            Check(locker.Holds(Tool.Steel)==0 && locker.Holds(Tool.Glass)==4,"only steel");
            pack.TransferAcross(first+2,Inventory.Transfer.All);
            Check(locker.Empty,"empty locker");
            Balanced("bulk");
            pack.Close(game);
        }

        [LookView("item-cards")]
        static IEnumerator ItemCards(Vector3 spot,Vector3 light)
        {
            void Check(Tool item)
            {
                if(!Items.Known(item) || string.IsNullOrWhiteSpace(Items.Of(item).Name) ||
                    string.IsNullOrWhiteSpace(Items.Of(item).Purpose))
                    throw new InvalidOperationException($"Missing item card for {item}");
            }
            foreach(Tool item in Enum.GetValues(typeof(Tool)))
                if(item!=Tool.None && item!=Tool.Ore) Check(item);
            for(int i=0;i<Stuff.Range;i++)
                if(Items.Known((Tool)i)) Check((Tool)i);
            for(int i=0;i<Stuff.Ores;i++)
            {
                var ore=(Matter)((int)Matter.Quartz+i);
                if(Smelt.Uses(ore)) Check(Stuff.Item(ore));
            }
            Debug.Log("LOOK item names and purposes passed");
            var book=game.Book;
            foreach(var (kind,name) in new[]{(HomeKind.Furnace,"Furnace"),(HomeKind.PowerPost,"Power post"),
                (HomeKind.Press,"Soil press"),(HomeKind.FieldDoor,"Folding shelter"),(HomeKind.Printer,"Printer")})
                if(book.Machine(kind)?.name!=name) throw new InvalidOperationException("Almanac "+kind);
            foreach(var ore in new[]{Matter.Iron,Matter.Copper})
            {
                var scan=new HandheldScanner();
                typeof(HandheldScanner).GetProperty("Name").SetValue(scan,Ore.Of(ore).Name);
                typeof(HandheldScanner).GetProperty("Assay").SetValue(scan,.75f);
                if(book.Scan(scan)!=book.Item(Stuff.Item(ore)) || book.Scan(scan).name!=scan.Name)
                    throw new InvalidOperationException("Almanac "+ore);
            }
            Debug.Log("LOOK Almanac machines, shelter, iron and copper passed");
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            Helmet(false);
            Lit(48,121);
            Stand(new Vector3(-.31f,.05f,.72f),270,14);
            yield return Frames(90);
            var pack=game.Pack;
            pack.Reset();
            pack.Store.Add(ItemStack.Of(Tool.Glass,4),Inventory.BeltSize);
            pack.Store.Add(ItemStack.Of(Tool.Wire,3),Inventory.BeltSize);
            pack.Store.Add(ItemStack.Of(Tool.Carbon,6),Inventory.BeltSize);
            pack.Store.Add(ItemStack.Of(Tool.Steel,5),Inventory.BeltSize);
            var site=new HomeSite();
            var locker=site.Lockers[1]=new ItemStore(ItemStore.Locker);
            locker.Add(ItemStack.Of(Tool.Steel,12));
            locker.Add(Stuff.Lump(Matter.Iron,.75f));
            locker.Add(ItemStack.Of(Tool.Lamp));
            IEnumerator PointAt(int slot,string label)
            {
                yield return Frames(5);
                float scale=pack.PageScale;
                var p=pack.ScreenSlot(slot).center*scale;
                InputSystem.QueueStateEvent(Mouse.current,new MouseState { position=new Vector2(p.x,Screen.height-p.y) });
                InputSystem.Update();
                yield return Frames(8);
                if(pack.Hover!=slot) throw new InvalidOperationException($"{label} hover {pack.Hover}, wanted {slot}");
                Save(label);
                if(slot==4)
                {
                    yield return Tap(Key.F1);
                    if(!game.Reading || book.Page?.name!="Building crate") throw new InvalidOperationException("Almanac Building crate");
                    yield return Tap(Key.F1);
                    yield return Frames(3);
                    if(game.Reading || !pack.Open || pack.Hover!=slot) throw new InvalidOperationException("Almanac lost pack slot");
                    Debug.Log("LOOK Almanac F1 Building crate and return passed");
                }
                pack.Close(game);
                yield return Frames(3);
            }
            Call(pack,"Show",game);
            yield return PointAt(4,"item-cards-pack");
            pack.Unlock(game,site,1);
            yield return PointAt(Inventory.SlotCount,"item-cards-locker");
            pack.Unlock(game,game.Goods);
            yield return Frames(6);
            var pad=InputSystem.AddDevice<Gamepad>();
            InputSystem.QueueStateEvent(pad,new GamepadState().WithButton(GamepadButton.DpadUp));
            InputSystem.Update();
            yield return Frames(3);
            InputSystem.QueueStateEvent(pad,new GamepadState());
            InputSystem.Update();
            yield return Frames(6);
            Save("item-cards-printer");
            pack.Close(game);
            InputSystem.RemoveDevice(pad);
        }
    }
}
