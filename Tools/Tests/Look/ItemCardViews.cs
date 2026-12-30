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
