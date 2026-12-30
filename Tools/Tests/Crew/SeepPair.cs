using System;
using System.Collections;
using System.IO;
using UnityEngine;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // A guest fills a canister at the captain's seep. After every step the bed has lost
    // exactly what lies in the cans, on both machines.
    public sealed partial class TwoPilots
    {
        static bool Dipping=>Environment.GetEnvironmentVariable("CREW_SEEP")=="1";
        CrewWells Wells => crew.Get<CrewWells>();
        Pool Seepage => game.Drill.Finder.First;
        int Lost => game.Drill.Store.Used(Seepage);
        int InCan => (int)game.Pack.Store.Slots[0].Charge;
        int InBooks => crew.Get<CrewGear>().For(guest).Pack is { } pack && pack[0].Item==Tool.Canister?(int)pack[0].Charge:-1;

        void GiveCan(int grams)
        {
            var slots=game.Pack.Store.Slots;
            slots[0]=ItemStack.Of(Tool.Canister);
            slots[0].Charge=grams;
            game.Pack.Store.Revision++;
            typeof(Inventory).GetField("equipped",Inside).SetValue(game.Pack,Tool.Canister);
            typeof(Inventory).GetField("resting",Inside).SetValue(game.Pack,false);
        }

        (double east,double north) Vent()
        {
            var v=game.Drill.Seep(OceanWorld.World,Seepage.East,Seepage.North);
            return (Seepage.East+v.x,Seepage.North+v.y);
        }

        IEnumerator JoinSeep(bool resume=false)
        {
            crew.Shelf=Role+".";
            crew.OpenMenu();
            crew.Name=IsHost ? Captain : Visitor;
            crew.Address="127.0.0.1";
            if(resume && IsHost) crew.Continue();
            else if(IsHost) crew.Host(); else crew.Join();
            yield return Wait("connected",()=>crew.Active && !game.AtTitle && crew.Me!=null,60);
            if(crew.MenuOpen) crew.CloseMenu();
        }

        // Both machines agree, and the host's bed lost what the guest's can holds.
        IEnumerator Settle(string step,int before,int least,int most)
        {
            if(!IsHost)
            {
                yield return Wait(step+" answered",()=>Wells.Dipping==0 && !crew.Returning);
                Tell(step,Numbers(InCan));
            }
            string said=null;
            yield return Wait(step+" told",()=>(said=Said(step,false))!=null);
            int can=(int)Numbers(said)[0];
            if(IsHost)
            {
                yield return Wait(step+" in the books",()=>InBooks==can,5);
                Verify(Lost-before==can,$"{step}: the bed lost {Lost-before} g and the can holds {can} g");
            }
            Verify(can>=least && can<=most,$"{step}: {can} g, wanted {least} to {most}");
            yield return Sync(step+"-done");
        }

        IEnumerator PairAtSeep()
        {
            AudioListener.pause=true;
            yield return JoinSeep();
            if(IsHost) File.WriteAllText(Path.Combine(Run,"listening"),"");
            yield return Wait("both pilots connected",()=>crew.Pilots?.Length==2 && Find(0)!=null && Find(1)!=null,120);
            (host,guest)=(0,1);
            yield return Wait("both landed",()=>Find(host).Frame.Landed && Find(guest).Frame.Landed);
            yield return Wait("the loading view is gone",()=>!game.Boarding && game.Hands.Context!=Ctx.Entry,90);
            yield return Wait("the beds are known",()=>game.Drill.Store.SurveyReady && Seepage.Seep);
            int start=Lost;
            var (east,north)=Vent();
            HeldTrigger trigger=null;
            if(!IsHost)
            {
                if(game.Seat!=Expedition.Station.Walking) yield return Wait("on his feet",()=>{ if(game.Seat!=Expedition.Station.Walking && !game.ChangingSeat) Hand("Interact"); return game.Seat==Expedition.Station.Walking && !game.ChangingSeat; });
                yield return StandAt(east,north-1.2);
                if(game.Paused) typeof(Expedition).GetMethod("SetPaused",Inside).Invoke(game,new object[]{false});
                GiveCan(0);
                LookAt(Spot(east,north));
                yield return Wait("the can is in hand",()=>game.Tools.Current==Tool.Canister && game.Pack.Held==Tool.Canister);
                (trigger=game.gameObject.AddComponent<HeldTrigger>()).Game=game;
            }
            yield return Sync("can");

            // The button, held. The host's save in the middle of it holds as much as the cans.
            if(!IsHost)
            {
                trigger.Pulled=Heliopause.Act.Click;
                double end=now+2;
                bool poured=false;
                while(now<end) { poured|=game.Cutter.FillingOil; yield return null; }
                trigger.Pulled=null;
                Verify(poured,$"the guest pours, '{game.Message}'");
            }
            else
            {
                int most=0;
                while(Said("held",false)==null)
                {
                    int used=0;
                    foreach(var row in JsonUtility.FromJson<WellRecord>(JsonUtility.ToJson(game.Drill.Capture())).Beds) if(row.Bed.Key==Seepage.Key) used=row.Grams;
                    if(InBooks>=0 && used-start!=InBooks) throw new InvalidOperationException($"saved bed lost {used-start} g, can {InBooks} g");
                    most=Mathf.Max(most,used-start);
                    yield return null;
                }
                Verify(most>0,$"every save during the fill balances, up to {most} g");
            }
            yield return Settle("held",start,3000,8300);

            // The same claim twice, another beside it, and the can cannot leave meanwhile.
            int had=InCan;
            if(!IsHost)
            {
                Verify(Wells.Fill(0,2,east,north) && !Wells.Fill(0,2,east,north),"one claim at a time");
                typeof(CrewWells).GetMethod("Ask",Inside).Invoke(Wells,null);
                var pack=game.Pack.Store;
                Verify(!Items.Move(pack,0,pack.Revision,game.Stores,game.Stores.Free(Tool.Canister),game.Stores.Revision),"the can stays in its place");
                yield return Wait("the twin is answered",()=>Wells.Dipping==0);
                Verify(InCan==had+830,$"two claims pour once, {InCan-had} g");
            }
            yield return Settle("twice",start,had+(IsHost?0:830),ItemStack.OilCapacity);

            // Too far off, and a place that is dry.
            if(!IsHost)
            {
                had=InCan;
                yield return StandAt(east,north-9);
                yield return new WaitForSeconds(1);
                Verify(Wells.Fill(0,2,east,north),"asks from nine metres");
                yield return Wait("the far claim is answered",()=>Wells.Dipping==0);
                Verify(InCan==had && Wells.Refusal!=null,$"nothing from nine metres, '{Wells.Refusal}'");
                yield return StandAt(east,north-1.2);
                yield return new WaitForSeconds(1);
                Verify(Wells.Fill(0,2,east+8,north),"asks beside the seep");
                yield return Wait("the dry claim is answered",()=>Wells.Dipping==0);
                Verify(InCan==had && Wells.Refusal!=null,"nothing beside the seep");
            }
            yield return Settle("refused",start,830,ItemStack.OilCapacity);

            // The line breaks with a claim under way, before and after it has left.
            for(int i=0;i<2;i++)
            {
                if(!IsHost)
                {
                    had=InCan;
                    Verify(Wells.Fill(0,2,east,north),"asks before the break");
                    if(i==1) yield return new WaitForSecondsRealtime(.012f);
                    typeof(CrewSession).GetMethod("Interrupted",Inside).Invoke(crew,new object[]{"Test.",Time.unscaledTimeAsDouble});
                    Verify(crew.Returning,"the line is broken");
                    yield return Wait("the claim is answered after the break",()=>Wells.Dipping==0 && !crew.Returning,30);
                    Verify(InCan==had+830,$"a broken line pours once, {InCan-had} g");
                }
                else yield return Wait("the guest has settled",()=>Said("broken"+i,false)!=null,40);
                yield return Settle("broken"+i,start,830,ItemStack.OilCapacity);
                if(!IsHost) yield return Wait("the beds are known again",()=>game.Drill.Store.SurveyReady);
            }

            // Leaving with a claim under way. The host's pack comes back with him.
            int books=InBooks;
            yield return Sync("leaving");
            if(!IsHost)
            {
                trigger.Pulled=null;
                Verify(Wells.Fill(0,2,east,north),"asks and leaves");
                yield return null;
                crew.Disconnect();
                yield return Title();
                yield return JoinSeep();
                yield return Wait("he has his can again",()=>crew.Get<CrewGear>()?.Kept.Pack!=null && game.Pack.Store.Slots[0].Item==Tool.Canister,60);
            }
            else
            {
                yield return Wait("the guest is gone",()=>crew.Pilots.Length==1,60);
                yield return Wait("the guest is back",()=>crew.Pilots.Length==2 && InBooks>=0,60);
            }
            yield return Settle("rejoined",start,books,books+830);
            if(!IsHost)
            {
                yield return Wait("the rejoined survey is complete",()=>game.Drill.Store.SurveyReady);
                Verify(Lost==start+InCan,$"replayed seep lost {Lost-start} g and the can holds {InCan} g");
            }

            // A thousand grams are left. First the guest takes them all, then the captain is a stroke ahead of him.
            yield return Wait("landed again",()=>Find(guest).Frame.Landed && !game.Boarding && game.Hands.Context!=Ctx.Entry,90);
            if(!IsHost)
            {
                if(game.Seat!=Expedition.Station.Walking) yield return Wait("on his feet again",()=>{ if(game.Seat!=Expedition.Station.Walking && !game.ChangingSeat) Hand("Interact"); return game.Seat==Expedition.Station.Walking && !game.ChangingSeat; });
                yield return StandAt(east,north-1.2);
                if(game.Paused) typeof(Expedition).GetMethod("SetPaused",Inside).Invoke(game,new object[]{false});
            }
            foreach(bool shared in new[]{false,true})
            {
                string step=shared?"shared":"last";
                int left=Seepage.Stock-1000;
                if(IsHost) game.Drill.Store.SetUsed(Seepage,left);
                else
                {
                    GiveCan(0);
                    yield return Wait("the empty can is in hand",()=>game.Tools.Current==Tool.Canister && game.Pack.Held==Tool.Canister);
                }
                yield return Sync(step+"-ready");
                var own=ItemStack.Of(Tool.Canister);
                if(!IsHost) { yield return new WaitForSeconds(1); Verify(Wells.Fill(0,10,east,north),"asks for the last of it"); }
                else
                {
                    if(shared) Verify(game.Drill.Store.Fill(Seepage,415,ref own)==415,"the captain is a stroke ahead");
                    yield return Wait("the bed is dry",()=>Lost==Seepage.Stock,10);
                }
                yield return Settle(step,left+(int)own.Charge,shared?585:1000,shared?585:1000);
                if(!IsHost)
                {
                    yield return Wait("the guest sees it dry",()=>Lost==Seepage.Stock,5);
                    Verify(Wells.Fill(0,2,east,north),"asks a dry bed");
                    yield return Wait("the dry bed is answered",()=>Wells.Dipping==0);
                    Verify(InCan<=1000 && Wells.Refusal=="The seep is dry","a dry bed gives nothing");
                }
                yield return Sync(step+"-over");
            }
            yield return SharedTripod(east,north);
            finished=true;
            Debug.Log("CREW DONE "+Role);
            Application.Quit(0);
        }

        IEnumerator SharedTripod(double east,double north)
        {
            if(IsHost)
            {
                if(game.Seat!=Expedition.Station.Walking)
                    yield return Wait("captain standing",()=>{ if(game.Seat!=Expedition.Station.Walking && !game.ChangingSeat) Hand("Interact"); return game.Seat==Expedition.Station.Walking && !game.ChangingSeat; });
                yield return StandAt(east,north+1);
                if(game.Paused) typeof(Expedition).GetMethod("SetPaused",Inside).Invoke(game,new object[]{false});
                GiveCan(585);
                game.Pack.Store.Slots[1]=ItemStack.Of(Tool.Tripod);
                game.Cutter.Deploy(Perch.Capture(game,Spot(east,north),Quaternion.identity));
            }
            else GiveCan(23);
            yield return Wait("tripod and can",()=>game.Cutter.Tripod!=null && game.Tools.Current==Tool.Canister);
            var rig=game.Cutter.Tripod;
            yield return null;
            yield return AimControl(rig.Lip);
            string Aim() => game.Cutter.AimDrill(new Ray(game.eyes.transform.position,(rig.Lip-game.eyes.transform.position).normalized));
            Verify(Aim()?.Contains(IsHost?"83 g":"23 g")==true,"tripod prompt "+Aim());
            yield return Sync("both-aimed");
            if(!IsHost)
            {
                game.Cutter.UseDrill();
                Verify(Wells.Dipping!=0,"can reserved for tripod");
                typeof(CrewWells).GetMethod("Ask",Inside).Invoke(Wells,null);
                yield return Wait("guest tipped once",()=>Wells.Dipping==0 && InCan==0 && rig.PourTime>0);
            }
            else
            {
                yield return Wait("captain sees guest tip",()=>rig.Remaining(guest)>0 && InBooks==0);
                Verify(Aim()?.Contains("60 g")==true,"only 60 g fit after the guest, "+Aim());
                game.Cutter.UseDrill();
            }
            yield return Wait("both see full sump",()=>rig.OilMl==100 && (IsHost || rig.Remaining(host)>0));
            Verify(rig.PourTime>0 && crew.Keep(true),"write during pour");
            var saved=Journey.Shelf(Role+(IsHost?".Host":".Guest"))?.Latest;
            Verify(saved!=null && saved.Pack[0].Charge==(IsHost?525:0) &&
                (!IsHost || saved.Tripod.Present && saved.Pack[saved.Tripod.Slot].Charge==100),
                "disk holds 525 g captain, 0 g guest and 83 g in deployed drill");
            yield return Sync("oil-written");
            if(IsHost) yield return Wait("guest left drill",()=>crew.Pilots.Length==1,60);
            crew.Disconnect();
            yield return Title();
            if(IsHost)
            {
                yield return JoinSeep(resume:true);
                // Reproduce a restored sky behind the world clock on every run.
                crew.SetWeatherOffset(-.25);
            }
            yield return Sync("oil-reopened");
            if(!IsHost) yield return JoinSeep();
            yield return Wait("both return to full drill",()=>!game.Boarding && crew.Pilots.Length==2 &&
                game.Pack.Store.Slots[0].Item==Tool.Canister && InCan==(IsHost?525:0) &&
                game.Cutter.Tripod?.OilMl==100 && (!IsHost || InBooks==0),90);
            Verify(Math.Abs(crew.WeatherTime-BinarySystem.Time+.25)<1e-6,"restored sky trails world time by a quarter second");
            Verify(game.Cutter.Tripod.PourTime==0,"reload retained 608 g without repeating the pour");
            yield return Sync("oil-rejoined");
        }
    }
}
