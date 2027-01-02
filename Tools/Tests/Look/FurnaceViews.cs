#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // The electric furnace in each of its states: in a closed room, in the open and at night.
    // HELIOPAUSE_LOOK_VIEWS=home-electric-room, -full, -open, -screen and -night. None needs another, so run them side by side.
    public static partial class HomeViews
    {
        static IEnumerator ElectricFurnace()
        {
            Clear();
            bool night=only=="home-electric-night";
            BinarySystem.Reset(night?Dark():0);
            Ledger.Provision(0,50000);
            place(new Vector3(18,0,4),0);
            HomeSite site=null;
            var anchor=Find(3,3,2.2f);
            anchor.Level+=.1f;
            for(int x=0;x<3;x++) Must(ref site,anchor,HomeKind.Deck,K(x,0));
            Room(ref site,anchor,0,2,1,2,new Dictionary<ushort,HomeKind> { [K(0,1,0,2)]=HomeKind.Door, [K(0,2,0,1)]=HomeKind.Window });
            Fit(site,HomeKind.Lamp,new Vector3(1.5f,2.75f,4.5f),0,HomeMount.Ceiling);
            Fit(site,HomeKind.Lamp,new Vector3(4.5f,2.75f,4.5f),0,HomeMount.Ceiling);
            // A printer fetches the bars, so it stands only where they are to go nowhere.
            if(only=="home-electric-full") Fit(site,HomeKind.Printer,new Vector3(3,0,6.9f),180,HomeMount.Floor);
            Fit(site,HomeKind.Furnace,new Vector3(4.7f,0,6.95f),180,HomeMount.Floor);
            Fit(site,HomeKind.Battery,new Vector3(6.6f,0,1.9f),0,HomeMount.Floor);
            Fit(site,HomeKind.Furnace,new Vector3(6,0,.85f),180,HomeMount.Floor);
            Fill(site,0);
            yield return Settle(120);
            var inside=site.Fittings.Values.First(f=>f.Kind==HomeKind.Furnace);
            var outside=site.Fittings.Values.Last(f=>f.Kind==HomeKind.Furnace);
            var oven=Furnaces.Of(site,inside.Id);
            var store=site.Lockers[inside.Id];
            // The pilot stands aside and looks away, near enough for every part to be drawn.
            Vector3 eye=new(4.35f,1.64f,5.15f), aim=new(4.62f,.92f,6.9f);
            Stand(World(site,new Vector3(.6f,.05f,3)));
            face(180,0);
            IEnumerator Until(System.Func<bool> there,int most,string what)
            {
                for(int i=0;i<most && !there();i++) yield return frames(1);
                Require(there(),what+$" done={oven.State.Done} running={oven.State.Running} starved={oven.State.Starved} heat={oven.State.Heat} full={oven.Full}");
            }

            if(only=="home-electric-drawer")
            {
                store.Slots[Furnace.Half]=ItemStack.Of(Tool.Steel,6);
                store.Revision++;
                Fill(site,9);
                yield return Settle(200);
                yield return shot("finished-steel",World(site,new Vector3(4.48f,1.02f,5.86f)),World(site,new Vector3(4.7f,.36f,6.56f)),42);
                Clear();
                yield break;
            }
            if(only=="home-electric-round")
            {
                Stand(World(site,new Vector3(0,.05f,-.7f)));
                face(180,0);
                store=site.Lockers[outside.Id];
                store.Put(Stuff.Item(Matter.Iron),12,0);
                store.Put(Stuff.Item(Matter.Graphite),4,1);
                oven=Furnaces.Of(site,outside.Id);
                Fill(site,9);
                yield return Until(()=>oven.State.Running && oven.State.Heat>0,2400,"melting outdoors");
                foreach(string time in new[]{"day","night"})
                {
                    yield return ScreenLight(time);
                    yield return shot("smelter-"+time,World(site,new Vector3(6,1.64f,-.32f)),World(site,new Vector3(6,1.321f,.629f)),58);
                }
                Clear();
                yield break;
            }
            if(only is "home-electric-melt" or "home-electric-finish") { yield return FirstMelt(); Clear(); yield break; }
            if(only=="home-electric-screen") { yield return Screen(); yield break; }
            if(night || only=="home-electric-open") { yield return InTheOpen(); yield break; }
            if(only=="home-electric-full") { yield return Overfull(); yield break; }

            // No power: ore waits in the tray, the pot is empty.
            store.Put(Stuff.Item(Matter.Iron),12,0);
            store.Put(Stuff.Item(Matter.Graphite),4,1);
            yield return Settle(200);
            yield return shot("E1-no-power",World(site,eye),World(site,aim),62);
            Fill(site,9);
            yield return Until(() => oven.State.Running && oven.State.Done>.35f && oven.State.Heat>.2f,2400,"melting");
            yield return Settle(330);
            yield return Until(() => oven.State.Done is >.2f and <.6f,2400,"in the middle of a batch");
            yield return shot("E2-melting",World(site,eye),World(site,aim),62);
            yield return shot("E3-into-the-pot",World(site,new Vector3(4.45f,1.62f,5.75f)),World(site,new Vector3(4.55f,.84f,6.93f)),50);
            yield return Until(() => store.Holds(Tool.Steel)>=4,4000,"four bars");
            yield return Settle(230);
            yield return shot("E4-ready",World(site,eye),World(site,aim),62);
            Clear();

            // Nowhere to put the next bar.
            IEnumerator Overfull()
            {
                store.Slots[Furnace.Half]=ItemStack.Of(Tool.Steel,Stuff.Bars);
                store.Put(Stuff.Item(Matter.Iron),12,0);
                store.Put(Stuff.Item(Matter.Graphite),4,1);
                for(int i=0;i<store.Slots.Length;i++) if(store.Slots[i].Empty) store.Slots[i]=ItemStack.Of(Tool.Wire,Stuff.Bars);
                store.Revision++;
                Fill(site,9);
                yield return Until(() => oven.Full,4000,"full");
                yield return Settle(200);
                yield return shot("E5-full",World(site,eye),World(site,aim),62);
                Clear();
            }

            // Keep both the mouth and the glass in view from the same two places throughout.
            IEnumerator FirstMelt()
            {
                Stand(World(site,new Vector3(0,.05f,-.7f)));
                face(180,0);
                oven=Furnaces.Of(site,outside.Id);
                store=site.Lockers[outside.Id];
                IEnumerator Pair(string stage,string time)
                {
                    foreach(int metres in new[]{1,4})
                    {
                        var from=new Vector3(6,1.64f,.629f-Mathf.Sqrt(metres*metres-.319f*.319f));
                        var target=new Vector3(6,metres==1?1.08f:.86f,.75f);
                        yield return shot($"{stage}-{time}-{metres}m",World(site,from),World(site,target),58);
                    }
                }
                // Start each live melt after the clock change. Jumping to night can finish the whole tray.
                bool finish=only=="home-electric-finish";
                store.Put(Stuff.Item(Matter.Iron),12,0);
                store.Put(Stuff.Item(Matter.Graphite),3,1);
                if(!finish)
                {
                    foreach(string time in new[]{"day","night"})
                    {
                        yield return ScreenLight(time);
                        yield return Pair("01-cold",time);
                    }
                }
                string light=finish?"night":"day";
                yield return ScreenLight(light);
                Fill(site,9);
                yield return Until(()=>store.Holds(Tool.Steel)>0 && oven.State.Running && oven.State.Done is >.35f and <.65f,5000,"steel in drawer and pot");
                yield return Pair("02-melting",light);
                if(!finish) yield break;

                // Finish the remaining batches and leave two kinds of bars on the glass.
                store.Put(Stuff.Item(Matter.Graphite),1,1);
                oven.Run(store,2,false,false);
                Require(!oven.State.Running && store.Holds(Tool.Carbon)>0,"finished steel and carbon");
                foreach(string time in new[]{"night","day"})
                {
                    yield return ScreenLight(time);
                    Fill(site,9);
                    yield return Settle(100);
                    yield return Pair("03-done",time);
                }
            }

            // Eye height stays fixed. Measure both distances from the centre of the glass.
            IEnumerator Screen()
            {
                Stand(World(site,new Vector3(0,.05f,-.7f)));
                face(180,0);
                oven=Furnaces.Of(site,outside.Id);
                store=site.Lockers[outside.Id];
                IEnumerator Pair(string label)
                {
                    Vector3 glass=new(6,1.321f,.629f);
                    const float rise=1.64f-1.321f;
                    for(int metres=1;metres<=2;metres++)
                    {
                        var from=glass+new Vector3(0,rise,-Mathf.Sqrt(metres*metres-rise*rise));
                        yield return shot($"{label}-{metres}m",World(site,from),World(site,glass),58);
                    }
                }

                store.Put(Stuff.Item(Matter.Iron),12,0);
                yield return Settle(100);
                yield return Pair("01-no-power");
                Fill(site,9);
                yield return Settle(100);
                yield return Pair("02-graphite");
                store.Put(Stuff.Item(Matter.Graphite),3,1);
                yield return Until(()=>oven.State.Running && oven.State.Heat>0 && oven.State.Done>.35f,2400,"steel melting");
                yield return Pair("03-melting");

                // Stage the output without waiting for the remaining batches.
                oven.Run(store,2,false,false);
                System.Array.Clear(store.Slots,0,store.Slots.Length);
                store.Slots[Furnace.Half]=ItemStack.Of(Tool.Steel,2);
                store.Revision++;
                yield return Settle(160);
                yield return Pair("04-ready");

                store.Slots[Furnace.Half]=ItemStack.Of(Tool.Steel,Stuff.Bars);
                store.Put(Stuff.Item(Matter.Iron),12,0);
                store.Put(Stuff.Item(Matter.Graphite),4,1);
                for(int i=0;i<store.Slots.Length;i++)
                    if(store.Slots[i].Empty) store.Slots[i]=ItemStack.Of(Tool.Wire,Stuff.Bars);
                store.Revision++;
                oven.Run(store,2,false,false);
                yield return Settle(160);
                Require(oven.Full,"full drawer");
                yield return Pair("05-full");
            }

            // The other one, in the open.
            IEnumerator InTheOpen()
            {
                Fill(site,9);
                var second=site.Lockers[outside.Id];
                oven=Furnaces.Of(site,outside.Id);
                second.Put(Stuff.Item(Matter.Iron),20,0);
                second.Put(Stuff.Item(Matter.Graphite),6,1);
                Vector3 far=new(5.2f,1.6f,-1.35f), at=new(6,.88f,.8f);
                Stand(World(site,new Vector3(0,.05f,-.7f)));
                face(180,0);
                yield return Until(() => oven.State.Running,2400,"melting outside");
                yield return Settle(420);
                yield return shot(night?"E7-night":"E6-outside",World(site,far),World(site,at),58);
            }
        }
    }
}
#endif
