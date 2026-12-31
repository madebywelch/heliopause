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
                float scale=Mathf.Min(Screen.width/1280f,Screen.height/800f);
                var p=Inventory.SlotRect(slot,Screen.width/scale,Screen.height/scale).center*scale;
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
