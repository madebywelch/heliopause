#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // From the rock to the lamp with real keys. HELIOPAUSE_LOOK_VIEWS=power-craft plays the
    // whole way, power-craft-room only looks for walls and shows the pages.
    public static partial class HomeViews
    {
        static void Tell(FormattableString text) => Debug.Log("LOOK craft "+FormattableString.Invariant(text));
        static string Holds(ItemStore s) => string.Join(", ",Enumerable.Range(1,Stuff.Range-1).Select(i=>(Tool)i).Where(t=>s.Holds(t)>0).Select(t=>$"{s.Holds(t)} {Items.Of(t).Name}"));

        // Nobody sits at a batch run and the game view takes no clicks there. An editor
        // window does, so for the mouse the same page is drawn in one, as the checks of the settings do it.
        sealed class Desk : UnityEditor.EditorWindow
        {
            internal static Action Page;
            internal static Vector2 Landed;
            void OnGUI()
            {
                if(Event.current.type==EventType.MouseDown) Landed=Event.current.mousePosition;
                Page?.Invoke();
            }
        }
        // A place on the page, clicked with the mouse.
        static IEnumerator Choose(Vector2 at,bool title=false,PilotAttribute? attribute=null)
        {
            bool craft=!title && game.Pack.Printer==null;
            var draw=typeof(Instruments).GetMethod(title?"Menu":craft?"DrawPackCraft":"DrawPrinter",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
            var hud=game.GetComponent<Instruments>();
            var desk=ScriptableObject.CreateInstance<Desk>();
            desk.position=new Rect(0,0,1300,860);
            desk.ShowUtility();
            Desk.Page=null;
            void Send(EventType what,Vector2 p) => desk.SendEvent(new Event { type=what, button=0, clickCount=1, mousePosition=p });
            yield return frames(3);
            Send(EventType.MouseDown,new Vector2(300,300)); var near=Desk.Landed; Send(EventType.MouseUp,new Vector2(300,300));
            Send(EventType.MouseDown,new Vector2(500,500)); var far=Desk.Landed; Send(EventType.MouseUp,new Vector2(500,500));
            float zoom=200/(far.x-near.x);
            var point=(at-(near-Vector2.one*(300/zoom)))*zoom;
            Desk.Page=() =>
            {
                if(title)
                {
                    if(game.AtTitle && !game.Boarding) draw.Invoke(hud,new object[]{80f,800f});
                }
                else if(attribute.HasValue) hud.DrawAttributes(game.Pack);
                else if(craft && game.Pack.Open) draw.Invoke(hud,new object[]{game.Pack});
                else if(game.Pack.Printer!=null) draw.Invoke(hud,new object[]{game.Pack.Printer});
            };
            yield return frames(2);
            if(attribute is PilotAttribute target)
            {
                desk.wantsMouseMove=true;
                Send(EventType.MouseMove,point+(Instruments.AttributeLine(target).center-at)*zoom);
                Require(hud.ExplainedAttribute==target,"mouse explains "+target);
            }
            Send(EventType.MouseDown,point);
            yield return frames(2);
            Send(EventType.MouseUp,point);
            yield return frames(2);
            Tell($"clicked at {at:F0} of the page, landed at {Desk.Landed:F0}");
            Desk.Page=null;
            desk.Close();
            yield return frames(2);
        }

        // What is on the screen now. The other pictures wait for three seconds.
        static void Snap(string label) => Type.GetType("Heliopause.LookViews,Assembly-CSharp-Editor")
            .GetMethod("Save",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic).Invoke(null,new object[]{label});
        static IEnumerator Slot(int slot)
        {
            float scale=game.Pack.PageScale;
            var r=game.Pack.ScreenSlot(slot).center*scale;
            var at=new Vector2(r.x,Screen.height-r.y);
            press(new[]{Key.LeftShift});
            InputSystem.QueueStateEvent(Mouse.current,new MouseState { position=at });
            InputSystem.Update();
            yield return frames(1);
            InputSystem.QueueStateEvent(Mouse.current,new MouseState { position=at }.WithButton(MouseButton.Left));
            InputSystem.Update();
            yield return frames(1);
            InputSystem.QueueStateEvent(Mouse.current,new MouseState { position=at });
            InputSystem.Update();
            press(Array.Empty<Key>());
            yield return frames(1);
        }
        static void Page(bool on) => game.GetComponent<Instruments>().enabled=on;

        static readonly HashSet<Matter> told=new();
        static IEnumerator Mine(Matter ore,int want)
        {
            if(!OreSurvey.Find(OceanWorld.World,ore.ToString(),false,out var site)) { Tell($"no {ore} on this world"); yield break; }
            game.Local.ManualEntry(site.shipX/OceanWorld.Radius,site.shipZ/OceanWorld.Radius,site.deck+3,Vector3.zero);
            typeof(Expedition).GetProperty("InOrbit").SetValue(game,false);
            game.StopTurn(Quaternion.identity);
            yield return frames(20);
            if(!game.GearDown) yield return Tap(Key.L);
            for(int i=0;i<500 && game.Hovering;i++) { if(i==40) press(new[]{Key.C}); yield return frames(1); }
            press(Array.Empty<Key>());
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            yield return frames(60);
            Vector3 There(double x,double y,double z) => Quaternion.Inverse(game.Rotation)*new Vector3((float)(x-game.Latitude*OceanWorld.Radius),(float)(y-game.Local.Position.y),(float)(z-game.SurfaceAngle*OceanWorld.Radius));
            var rock=There(site.x,OceanWorld.IntactHeight(site.x,site.z),site.z);
            var side=Vector3.Cross(Vector3.up,Quaternion.Inverse(game.Rotation)*site.strike).normalized;
            // The earth mover, out of its own slot and with the left button.
            game.Pack.Stow();
            int mover=Array.FindIndex(game.Pack.Store.Slots,t=>t.Item==Tool.Mover);
            yield return Tap(Key.Digit1+mover);
            Require(game.Pack.Held==Tool.Mover,"the earth mover is in hand");
            for(int tries=0;tries<6 && game.Pack.Store.Holds(Stuff.Item(ore))<want;tries++)
            {
                var spot=rock+side*(tries%2==0?2.4f:-2.4f)+Quaternion.Inverse(game.Rotation)*site.strike*((tries/2-1)*2);
                place(spot,0);
                yield return frames(25);
                yield return Aim(rock+Quaternion.Inverse(game.Rotation)*site.strike*((tries/2-1)*2)+Vector3.up*.2f);
                yield return frames(12);
                yield return Push();
                for(int i=0;i<150 && game.Pack.Store.Holds(Stuff.Item(ore))<want;i++)
                {
                    yield return frames(1);
                    if(i%30==29) yield return Aim(rock+Quaternion.Inverse(game.Rotation)*site.strike*((tries/2-1)*2+(i/30%3-1))+Vector3.down*(.4f*(i/30)));
                    if(game.Message.Contains("You can now") && told.Add(ore)) { Tell($"says '{game.Message}'"); yield return hold($"craft-cut-{ore}".ToLowerInvariant()); }
                }
                yield return Drop();
                yield return frames(20);
                Tell($"{ore}: {game.Pack.Store.Holds(Stuff.Item(ore))} in the pack after {tries+1}, prompt '{game.Prompt}' says '{game.Message}'");
            }
            yield return hold($"craft-have-{ore}".ToLowerInvariant());
        }

        static IEnumerator Craft()
        {
            Page(true);
            game.Goods.Restore(new JourneyRecord { Learned=new[]{0} });
            Tell($"start: {Holds(game.Pack.Store)}");
            if(only=="power-craft-plate")
            {
                var goods=game.Goods;
                var pack=game.Pack.Store;
                int row=Heliopause.Print.Row(Tool.HullPlate)-1;
                Require(row>=0 && !goods.Knows(Heliopause.Print.Table[row]),"plate recipe starts hidden");
                while(pack.Take(Tool.Steel)) {}
                while(game.Stores.Take(Tool.Steel)) {}
                pack.Add(ItemStack.Of(Tool.Steel,3));
                yield return frames(20);
                Require(goods.Knows(Heliopause.Print.Table[row]),"steel reveals the plate");
                Require(!goods.Begin(row) && goods.Has(Substance.Steel)==3 && goods.State.Recipe==0,"one bar short keeps all steel");
                game.Stores.Add(Tool.Steel);
                Require(goods.Begin(row) && goods.Has(Substance.Steel)==0,"pay four steel across pack and stores");
                for(int i=0;i<2000 && !goods.State.Finished;i++) yield return frames(1);
                Require(goods.State.Finished,"plate ready");
                game.Pack.Unlock(game,goods);
                yield return frames(10);
                yield return hold("craft-plate");
                var hull=game.damage;
                hull.Contact(new Vector3(4.34f,1.05f,-1.2f),Vector3.left,32,0);
                hull.Contact(new Vector3(-4.2f,1,-2.6f),Vector3.right,32,0);
                yield return frames(30);
                Require(hull.LeakCount==2,"two separate hull tears");
                var tear=hull.Mouths[0];
                var other=hull.Leaks[1].Source;
                float integrity=hull.Integrity;
                Require(!hull.FitPlate(tear) && hull.LeakCount==2,"plate still in tray cannot mend a tear");
                Require(goods.Take() && !goods.Take() && pack.Holds(Tool.HullPlate)==1,"take one plate");
                var saved=new JourneyRecord();
                game.Pack.Capture(saved);
                goods.Capture(saved);
                var restored=new Inventory();
                restored.Restore(saved);
                Require(Inventory.ValidPack(saved) && restored.Store.Holds(Tool.HullPlate)==1 && saved.Printing==0,"reload one plate with empty tray");
                var normal=game.Outside ? -tear.Hole.Normal : tear.Into;
                var eye=(game.Outside ? tear.Hole.Point : tear.Inner)+normal*.8f;
                Require(!hull.FitPlate(hull.PlateTarget(new Ray(eye,normal))) && pack.Holds(Tool.HullPlate)==1,"miss keeps the plate");
                var aim=new Ray(eye,-normal);
                Physics.Raycast(aim,out var surface,2);
                Tell($"outside {game.Outside}, tear {tear.Hole.Point}, eye {eye}, surface {surface.collider} at {surface.distance}");
                Require(hull.PlateTarget(aim)==tear,"target the torn section");
                Require(hull.FitPlate(tear) && pack.Holds(Tool.HullPlate)==0,"fit the carried plate");
                Require(hull.LeakCount==1 && hull.Leaks[0].Source==other && hull.Integrity==integrity,"other tear and frame unchanged");
                var back=JsonUtility.FromJson<JourneyRecord>(JsonUtility.ToJson(Journey.Portrait(game)));
                pack.Add(Tool.HullPlate);
                Require(!hull.FitPlate(tear) && pack.Holds(Tool.HullPlate)==1,"repeat keeps the next plate");
                hull.Service();
                hull.Restore(back);
                game.Foam.Restore(back.Foam);
                restored.Restore(back);
                Require(restored.Store.Holds(Tool.HullPlate)==0 && hull.LeakCount==1 && hull.Leaks[0].Source==other &&
                    game.Foam.All.Count(c=>c.Seal.Any && !c.Foamy)==2,"reload debit, both weld faces and remaining tear");
                yield break;
            }
            if(only=="power-craft-hose")
            {
                var goods=game.Goods;
                var pack=game.Pack.Store;
                int row=Heliopause.Print.Row(Tool.Mover)-1;
                Require(row>=0 && !goods.Knows(Heliopause.Print.Table[row]),"hose recipe starts hidden");
                pack.Add(Tool.Steel);
                yield return frames(3);
                Require(goods.Knows(Heliopause.Print.Table[row]),"steel reveals the hose");
                for(var s=Substance.Glass;s<=Substance.Alloy;s++) pack.Add(Stuff.Item(s));
                for(int i=0;i<5;i++) pack.Add(Tool.Steel);
                pack.Add(Tool.Circuits);
                yield return frames(20);
                int steel=goods.Has(Substance.Steel), circuits=goods.Has(Substance.Circuits), hoses=pack.Holds(Tool.Mover);
                Require(goods.Begin(row),"start the soil hose");
                Require(goods.Has(Substance.Steel)==steel-6 && goods.Has(Substance.Circuits)==circuits-2,"pay for the hose once");
                for(int i=0;i<2000 && !goods.State.Finished;i++) yield return frames(1);
                Require(goods.State.Finished,"hose ready");
                game.Pack.Unlock(game,goods);
                yield return frames(10);
                yield return hold("craft-hose");
                Require(goods.Take() && pack.Holds(Tool.Mover)==hoses+1 && !goods.Take(),"take one hose");
                yield break;
            }
            if(only=="power-craft-room") { yield return Walls(); yield return Rooms(); yield break; }
            BinarySystem.Reset(0);
            foreach(var (ore,n) in new[]{(Matter.Graphite,3),(Matter.Copper,3),(Matter.Quartz,3),(Matter.Iron,6)}) yield return Mine(ore,n);
            yield return Tap(Key.Tab);
            yield return frames(6);
            yield return hold("craft-pack");
            yield return Tap(Key.Tab);
            Tell($"dug: {Holds(game.Pack.Store)}");
            place(new Vector3(18,0,4),0);
            clock(dusk());
            yield return frames(20);
            var low=game.Sun.Direction;
            var site=Powered(Mathf.Repeat(Mathf.Round(Mathf.Atan2(low.x,low.z)*Mathf.Rad2Deg/5)*5+90,360));
            Stand(site,HomeKind.Solar,new Vector3(-7.5f,0,-1.5f),0,out _);
            Fill(site,9);
            yield return Settle(60);
            // Aim the held furnace at the floor.
            Stand(World(site,new Vector3(.9f,.05f,.4f)));
            yield return frames(20);
            yield return CraftAndHold(HomeKind.Furnace);
            var floor=World(site,new Vector3(-.6f,.02f,1.6f));
            yield return Aim(floor);
            yield return frames(6);
            Tell($"builder: {game.Build.Kind} ready {game.Build.Ready} why {game.Build.Why} says '{game.Build.Card}' '{game.Build.Note}'");
            yield return hold("craft-ghost");
            yield return Push();
            yield return Drop();
            yield return Settle(60);
            game.Pack.Stow();
            Require(site.Has(HomeKind.Furnace),"one click sets the furnace");
            var oven=site.Fittings.Values.First(f=>f.Kind==HomeKind.Furnace);
            yield return Aim(World(site,oven.Position+Vector3.up*.9f));
            yield return frames(10);
            yield return hold("craft-furnace-cold");
            Tell($"prompt '{game.Prompt}'");
            yield return Tap(Key.E);
            Require(game.Pack.Oven!=null,"E opens the furnace, "+game.Prompt);
            // One charge of copper alone, and somebody stands in front of it from the first glow to the bars.
            for(int i=0;i<Inventory.SlotCount;i++) if(game.Pack[i]==Stuff.Item(Matter.Copper)) yield return Slot(i);
            Tell($"in: {Holds(site.Lockers[oven.Id])}; pack {Holds(game.Pack.Store)}");
            yield return frames(6);
            yield return hold("craft-furnace-first");
            yield return Tap(Key.Tab);
            Stand(World(site,oven.Position+oven.Rotation*new Vector3(.25f,.05f,1.75f)));
            yield return Aim(World(site,oven.Position+Vector3.up*.75f));
            var fire=Furnaces.Of(site,oven.Id);
            int lumps=site.Lockers[oven.Id].Holds(Stuff.Item(Matter.Copper)), charge=0;
            float was2=0;
            var seen=new HashSet<string>();
            void See(string what) { if(!seen.Add(what)) return; Tell($"melt {what}: {100*fire.State.Done:0}% '{game.Prompt}' {Holds(site.Lockers[oven.Id])}"); Snap("craft-melt-"+what); }
            int since=0;
            for(int i=0;i<30*60*4 && charge<lumps;i++,since++)
            {
                yield return frames(1);
                float done=fire.State.Done;
                if(fire.State.Recipe==0 && was2>0 || done<was2-.4f) { charge++; since=0; Tell($"charge {charge} through at frame {i}, {Holds(site.Lockers[oven.Id])}"); }
                was2=done;
                if(charge==0 && fire.State.Running && since>0 && done>.02f) See("lid");
                if(charge==0 && done>.3f) See("glow");
                if(charge==0 && done>.42f && game.Home.Of(site).Stoves[oven.Id].root.Find("Stream").gameObject.activeSelf) See("pour");
                if(charge==0 && done>.9f) See("nearly");
                if(charge==1 && since==45) See("bars-1");
                if(charge==1 && since==120) See("bars-4");
            }
            Require(charge==lumps && site.Lockers[oven.Id].Holds(Tool.Wire)>0,$"all copper is melted into wire, {charge} of {lumps}");
            for(int i=0;i<60;i++) yield return frames(1);
            See("out");
            for(int i=0;i<240;i++) yield return frames(1);
            See("after");
            yield return Aim(World(site,oven.Position+Vector3.up*.9f));
            yield return frames(4);
            yield return Tap(Key.E);
            for(int i=0;i<Inventory.SlotCount;i++) if(Stuff.IsOre(game.Pack[i])) yield return Slot(i);
            Tell($"in: {Holds(site.Lockers[oven.Id])}; pack {Holds(game.Pack.Store)}");
            yield return frames(20);
            yield return hold("craft-furnace-open");
            double was=site.Power.Stored;
            for(int i=0;i<900;i++) yield return frames(1);
            yield return hold("craft-furnace-work");
            Tell($"after 30 s: {HomeField.Fire(site,oven.Id)}, heat {site.Power.Now.Heat:F2} kW, bank {was:F2} to {site.Power.Stored:F2} kWh, {Holds(site.Lockers[oven.Id])}, paused {game.Paused} halted {game.Halted}");
            yield return Tap(Key.Tab);
            yield return frames(10);
            yield return hold("craft-furnace-hot");
            // Away for an hour. The home works on as the press does.
            var view=game.Home.Of(site);
            view.Dormant=true;
            BinarySystem.Reset(BinarySystem.Time+3600);
            yield return frames(30);
            Tell($"after an hour away: {Holds(site.Lockers[oven.Id])}, bank {site.Power.Stored:F2}, {HomeField.Fire(site,oven.Id)}");
            yield return Aim(World(site,oven.Position+Vector3.up*.9f));
            yield return Tap(Key.E);
            yield return frames(6);
            yield return hold("craft-furnace-done");
            for(int i=Inventory.SlotCount;i<Inventory.Total;i++) if(Stuff.IsMaterial(game.Pack.At(i).Item)) yield return Slot(i);
            Tell($"out: {Holds(game.Pack.Store)}, says '{game.Message}'");
            yield return Tap(Key.Tab);
            yield return frames(4);
            yield return Print();
            yield return Keep(site,oven.Id);
        }

        static IEnumerator Print()
        {
            Require(MakerPlaces.Of(game.Hull,out var pose),"the ship has a printer");
            var front=pose.position+pose.forward*1.15f;
            Stand(new Vector3(front.x,.06f,front.z));
            yield return frames(40);
            var middle=pose.position+pose.up*.33f+pose.forward*.2f;
            yield return Aim(middle);
            yield return frames(10);
            Tell($"at the printer: prompt '{game.Prompt}', outside {game.Outside}, feet {game.transform.position:F2}");
            yield return hold("craft-printer");
            yield return Tap(Key.E);
            Require(game.Pack.Printer!=null,"E opens the printer, "+game.Prompt);
            yield return frames(10);
            yield return hold("craft-page");
            // The strap is the last row. The rows close up when there are many.
            int known=Array.FindAll(Heliopause.Print.Table,p=>!p.Home && game.Goods.Knows(p)).Length;
            yield return Choose(new Vector2(200,104+(known-1)*Mathf.Min(75,480f/known)+20));
            yield return hold("craft-strap");
            int row=0;
            for(int i=0;i<Heliopause.Print.Table.Length;i++) { if(Heliopause.Print.Table[i].Makes==Tool.Lamp) break; if(game.Goods.Knows(Heliopause.Print.Table[i])) row++; }
            yield return Choose(new Vector2(200,104+row*75+30));
            yield return Choose(new Vector2(874,614));
            Require(game.Goods.State.Recipe==Heliopause.Print.Row(Tool.Lamp) && game.Goods.State.Running,"a mouse click on Print starts the lamp");
            Tell($"printing {game.Goods.State.Recipe} {game.Goods.State.Done:F2} running {game.Goods.State.Running}, pack {Holds(game.Pack.Store)}");
            for(int i=0;i<270;i++) yield return frames(1);
            yield return hold("craft-page-print");
            yield return Tap(Key.Tab);
            yield return Aim(middle);
            yield return frames(6);
            yield return hold("craft-printer-work");
            Tell($"prompt '{game.Prompt}'");
            for(int i=0;i<500 && !game.Goods.State.Finished;i++) yield return frames(1);
            yield return Aim(middle);
            yield return frames(6);
            yield return hold("craft-printer-done");
            Tell($"prompt '{game.Prompt}' says '{game.Message}'");
            yield return Tap(Key.E);
            int at=Array.FindIndex(game.Pack.Store.Slots,s=>s.Item==Tool.Lamp);
            Require(at>=0,"the lamp is in the pack");
            Tell($"lamp in slot {at}, tray {game.Goods.State.Recipe}");
            yield return Tap(at<8?Key.Digit1+at:Key.Digit1);
            face(180,0);
            yield return frames(40);
            Tell($"in hand {game.Pack.Held}, {game.Tools.Current}");
            yield return hold("craft-lamp");
        }

        static IEnumerator Keep(HomeSite site,ushort oven)
        {
            var store=site.Lockers[oven];
            for(int i=0;i<4;i++) store.Add(Stuff.Lump(Matter.Quartz,.5f));
            game.Pack.Store.Add(Stuff.Item(Substance.Steel),Inventory.BeltSize);
            Require(game.Goods.Begin(Heliopause.Print.Row(Tool.Cartridge)-1) || game.Goods.Begin(Heliopause.Print.Row(Tool.Monocular)-1),"another print begins");
            for(int i=0;i<300;i++) yield return frames(1);
            var state=Journey.Portrait(game);
            string text=JsonUtility.ToJson(state);
            Tell($"before: {HomeField.Fire(site,oven)}, {Holds(store)}; printer {game.Goods.Own.Recipe} at {game.Goods.Own.Done:F2}; knows {game.Goods.Held.Count}; {Holds(game.Pack.Store)}");
            var back=JsonUtility.FromJson<JourneyRecord>(text);
            Require(Inventory.ValidPack(back),"the pack in the save is sound");
            game.RestoreJourney(back);
            yield return frames(3);
            var again=Ledger.Sites.First(h=>h.Id==site.Id);
            Require(again.Lockers[oven].Holds(Stuff.Item(Matter.Quartz))==store.Holds(Stuff.Item(Matter.Quartz)) && game.Goods.Own.Recipe>0 && game.Goods.Held.Count>1 && game.Pack.Store.Holds(Tool.Lamp)==1,"furnace, print, knowledge and lamp are back");
            Tell($"after:  {HomeField.Fire(again,oven)}, {Holds(again.Lockers[oven])}; printer {game.Goods.Own.Recipe} at {game.Goods.Own.Done:F2}; knows {game.Goods.Held.Count}; {Holds(game.Pack.Store)}");
            for(int i=0;i<700;i++) yield return frames(1);
            Tell($"home is {game.Home.Of(again)?.Distance:F0} m away, ship at {game.Local.Position.y:F0}");
            game.Home.Settle();
            Tell($"and on: {HomeField.Fire(again,oven)}, {Holds(again.Lockers[oven])}; printer {game.Goods.Own.Recipe} at {game.Goods.Own.Done:F2}");
            // A save from before: none of the new fields are in it.
            var old=System.Text.RegularExpressions.Regex.Replace(text,"\"(Learned)\":\\[[^\\]]*\\],|\"Print(ing|ed)\":[^,}]*,|,\"Fire\":\\{[^}]*\\}","");
            Require(!old.Contains("Learned") && !old.Contains("Fire") && old.Length<text.Length,"an old save is made");
            game.RestoreJourney(JsonUtility.FromJson<JourneyRecord>(old));
            yield return frames(3);
            Tell($"old:    printer {game.Goods.Own.Recipe}, knows {game.Goods.Held.Count}, homes {Ledger.Sites.Count}, unread {Ledger.Unread.Count}, {Holds(game.Pack.Store)}");
        }

        // Free walls in both cabins, and the pages with invented goods.
        static IEnumerator Walls()
        {
            foreach(var at in new[]{new Vector3(0,1.4f,3),new Vector3(0,1.4f,1),new Vector3(0,1.4f,-1),new Vector3(0,1.4f,-3),new Vector3(0,1.4f,-5),new Vector3(0,1.4f,-7)})
                Tell($"from {at:F1}: {string.Join(" ",new[]{Vector3.right,Vector3.left,Vector3.forward,Vector3.back,Vector3.down}.Select(d=>Physics.Raycast(at,d,out var hit,9)?$"{hit.distance:F2} {hit.collider.name}":"-"))}");
            yield return frames(1);
        }

        static IEnumerator Rooms()
        {
            var pack=game.Pack.Store;
            foreach(var (s,n) in new[]{(Substance.Steel,3),(Substance.Glass,2),(Substance.Wire,2),(Substance.Carbon,1),(Substance.Aluminium,2),(Substance.Cells,1),(Substance.Circuits,1),(Substance.Alloy,1)})
                for(int i=0;i<n;i++) pack.Add(Stuff.Item(s),Inventory.BeltSize);
            // Without meteoric iron, which makes steel as iron does: the lamp needs the last free place.
            for(var ore=Matter.Quartz;ore<=Matter.Diamond;ore++) if(Smelt.Uses(ore) && ore!=Matter.Meteorite) pack.Add(Stuff.Lump(ore,.7f),Inventory.BeltSize);
            yield return frames(6);
            yield return Tap(Key.Tab);
            yield return frames(6);
            yield return hold("craft-goods");
            yield return Tap(Key.Tab);
            yield return Print();
        }
    }
}
#endif
