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
        // A button in the head of the printer page, x in the units of the page.
        static Vector2 HeadButton(float x)
        {
            float scale=game.Pack.PageScale;
            return new Vector2(Screen.width*.5f+(x-game.Pack.PageWidth*.5f)*scale,Screen.height*.5f+(Inventory.Height*.5f-36)*scale);
        }

        [LookView("fixed-printer")]
        static IEnumerator FixedPrinter(Vector3 spot,Vector3 light)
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
            for(int i=0;i<9;i++) pack.Store.Add(Stuff.Lump(Matter.Iron,.75f),8);
            pack.Store.Add(ItemStack.Of(Tool.Steel,2),16);
            pack.Store.Add(Tool.Glass,17);
            pack.Fit(Outfit.Field);
            game.Stores.Clear();
            game.Stores.Add(Tool.Wire);
            game.Goods.Restore(new JourneyRecord { Learned=new[]{(int)Tool.Steel,(int)Tool.Glass,(int)Tool.Carbon,(int)Tool.Wire} });
            InputSystem.QueueStateEvent(Mouse.current,new MouseState { position=new Vector2(10,10) });
            InputSystem.Update();
            pack.Unlock(game,game.Goods);
            yield return Frames(12);
            Save("fixed-printer");
            void Check(bool ok,string what)
            {
                if(!ok) throw new InvalidOperationException("Printer storage "+what);
            }
            const int first=Inventory.SlotCount;
            game.Stores.Add(ItemStack.Of(Tool.Steel,8));
            game.Stores.Add(ItemStack.Of(Tool.Carbon,5));
            // Through the buttons with a controller, IMGUI gets no mouse events here.
            var pad=InputSystem.AddDevice<Gamepad>();
            IEnumerator PushAt(float x)
            {
                InputSystem.QueueStateEvent(pad,new GamepadState().WithButton(GamepadButton.DpadDown));
                InputSystem.Update();
                yield return Frames(3);
                InputSystem.QueueStateEvent(pad,new GamepadState());
                InputSystem.Update();
                yield return Frames(3);
                game.Hands.Put(HeadButton(x));
                InputSystem.QueueStateEvent(pad,new GamepadState().WithButton(GamepadButton.South));
                InputSystem.Update();
                yield return Frames(3);
                InputSystem.QueueStateEvent(pad,new GamepadState());
                InputSystem.Update();
                yield return Frames(3);
            }
            yield return PushAt(1060);
            yield return Frames(20);
            Check(pack.Open && pack.Printer==game.Goods && pack.Beside==game.Stores,"stays open on the ship stores");
            int steel=Array.FindIndex(game.Stores.Slots,s=>s.Item==Tool.Steel);
            var at=pack.ScreenSlot(first+steel).center*pack.PageScale;
            InputSystem.QueueStateEvent(Mouse.current,new MouseState { position=new Vector2(at.x,Screen.height-at.y), delta=Vector2.one*9 });
            InputSystem.Update();
            yield return Frames(8);
            Check(pack.Hover==first+steel,"mouse");
            Save("printer-storage");
            int had=pack.Store.Holds(Tool.Steel);
            pack.TransferAcross(first+steel,Inventory.Transfer.Half);
            Check(game.Stores.Holds(Tool.Steel)==4 && pack.Store.Holds(Tool.Steel)==had+4,"half");
            yield return PushAt(726);
            Check(pack.Recipes && pack.Racks==null,"back to the recipes");
            pack.Close(game);

            var site=new HomeSite();
            var tray=site.Lockers[1]=new ItemStore(ItemStore.Locker);
            tray.Add(ItemStack.Of(Tool.Steel,3));
            pack.Unlock(game,game.Goods,site,1);
            pack.SwitchPrinter(game);
            Check(pack.Beside==tray,"home tray");
            int own=Array.FindIndex(pack.Store.Slots,s=>s.Item==Tool.Steel);
            pack.TransferAcross(own,Inventory.Transfer.One);
            Check(tray.Holds(Tool.Steel)==4,"one into the tray");
            Benches.Of(site,1).State=new MakerState { Kind=MakerState.HomePrinter, Recipe=(byte)Print.Row(Tool.ColdSuit), Running=true };
            Check(!pack.Transfers(own).stack && !pack.SendAcross(own),"nothing in while it prints");
            had=pack.Store.Holds(Tool.Steel);
            pack.TransferAcross(first,Inventory.Transfer.Stack);
            Check(tray.Empty && pack.Store.Holds(Tool.Steel)==had+4,"out while it prints");
            pack.Close(game);
            Debug.Log("LOOK printer storage: ship half, home one, running job passed");
            pack.Unlock(game,game.Goods);
            yield return Frames(6);
            Resize(2560,1080);
            yield return Frames(15);
            InputSystem.QueueStateEvent(pad,new GamepadState().WithButton(GamepadButton.DpadDown));
            InputSystem.Update();
            yield return Frames(3);
            InputSystem.QueueStateEvent(pad,new GamepadState());
            InputSystem.Update();
            game.Hands.Put(new Vector2(Screen.width*.5f+418*1.35f, Screen.height*.5f-318*1.35f));
            yield return Frames(10);
            Save("fixed-printer-pad");
            pack.Close(game);
            InputSystem.RemoveDevice(pad);
            Resize(1920,1080);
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
                    if(!game.Reading || book.Page?.name!="Building stock") throw new InvalidOperationException("Almanac building stock");
                    yield return Tap(Key.F1);
                    yield return Frames(3);
                    if(game.Reading || !pack.Open || pack.Hover!=slot) throw new InvalidOperationException("Almanac lost pack slot");
                    Debug.Log("LOOK Almanac F1 building stock and return passed");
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
