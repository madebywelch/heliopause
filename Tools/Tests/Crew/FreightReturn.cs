using System;
using System.Collections;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class CrewSession
    {
        internal bool RefusesDistantLash(CrewPilot helper,Shipment job)
        {
            var body=helper.Frame;
            body.Seated=body.Outside=body.Grounded=false;
            body.Feet=job.Rest+Vector3.back*5;
            return Handle(helper,new CrewRequest { Body=body,Slot=job.Slot,Cargo=Guid.ParseExact(job.Id,"N"),
                Revision=job.Revision,Handling=FreightAction.Lash })==CrewAnswer.Reach;
        }

        internal bool CutShare;
        internal bool Paid(int peer) => !unpaid.Exists(s=>s.Helper==peer);
        bool holdReceipt;
        internal bool ReceiptRetried;
        partial void BeforeShare(int peer,ref bool drop)
        {
            if(holdReceipt) { ReceiptRetried=drop=true; return; }
            if(!CutShare) return;
            holdReceipt=!IsHost;
            drop=true;
            CutShare=false;
            link.Disconnect(members[peer].Socket,"Dropped freight payment");
        }
    }

    public sealed partial class TwoPilots
    {
        static readonly string FreightPhase=Environment.GetEnvironmentVariable("CREW_FREIGHT");
        static bool FreightRun=>FreightPhase is "save" or "resume" or "paid";
        static readonly Pose Stowed=new(new Vector3(-1.5f,.2f,-11.15f),Quaternion.Euler(0,-90,0));
        static readonly Pose Parcel=new(new Vector3(.65f,.2f,-11.15f),Quaternion.Euler(0,90,0));
        static int Cases=>IsHost?4:CourierManifest.Limit;

        void LoadHold()
        {
            var m=game.Manifest;
            int peer=crew.LocalPeer;
            Verify(m.Credits==1200 && m.Count==0,"fresh LAN account");
            LoadTrade();
            int units=IsHost?3:5;
            Verify(m.Box(peer) && m[1].Take(ItemStack.Of(Inventory.Tool.Ore,units))==units &&
                m.Act(game,1,FreightAction.Secure,peer,-1,default,Stowed),"distinct sample in hold");
            Verify(m.Box(peer) && m.Act(game,2,FreightAction.Strap,peer,VehicleBed.Receivers),"box strapped to the Drover");
            for(int i=3;i<Cases;i++)
            {
                var at=game.Ashore(new Pose(new Vector3(6+i%4,0,4-i/4),Quaternion.identity));
                if(!m.Box(peer) || !m.Act(game,i,FreightAction.SetDown,peer,-1,at,default))
                    throw new InvalidOperationException($"Cannot set down case {i}");
            }
        }

        void LoadTrade()
        {
            var m=game.Manifest;
            int peer=crew.LocalPeer;
            Verify(CourierManifest.CargoFixture.RestorePickup(game,IsHost?2:1,FreightKind.Trade),"paid trade at local terminal");
            m[0].Condition=.91f;
            Verify(m.Act(game,0,FreightAction.PickUp,peer) &&
                m.Act(game,0,FreightAction.Secure,peer,-1,default,Parcel),"trade ready for the guest");
        }

        void CheckHold(JourneyRecord saved,bool paid)
        {
            var m=game.Manifest;
            // Continue settles loaded historical orders and keeps the captain's own boxes.
            int balance=saved.Credits;
            if(!paid)
            {
                var order=saved.Cargo[0];
                Verify(balance==640 && order.Slot==0 && !order.Own && order.LoadedOnce && order.Condition==.91f &&
                    order.Destination==(IsHost?2:1) && order.Carrier==-1,"loaded trade saved with helper released");
                balance+=order.Value;
            }
            int count=Cases-(paid && !IsHost?0:1);
            Verify(saved.Stay.Account && balance==m.Credits && m.Count==count,
                $"account={saved.Stay.Account} saved={saved.Credits} credits={m.Credits}/{balance} cases={m.Count}/{count}");
            Verify(m[1].Own && m[1].Filled==(IsHost?3:5) && (m[1].Rest-Stowed.position).magnitude<.02f &&
                Quaternion.Angle(m[1].Turn,Stowed.rotation)<.1f,"ore, pose and condition survived");
            Verify(m[2].Stage==FreightStage.Strapped && m[2].Bed==VehicleBed.Receivers && saved.Drover.Present,
                "a strapped box still has its own vehicle");
            foreach(var job in saved.Cargo)
            {
                if(!paid && job.Slot==0) continue;
                var actual=m[job.Slot];
                if(actual?.Id!=job.Id || job.Condition!=actual.Condition || job.Away && !actual.Spot.Same(job.Spot))
                    throw new InvalidOperationException($"Changed case {job.Slot}");
            }
            Verify(m[3].Stage==FreightStage.Ground && m[3].Spot.World==0,"boxes on Vesper stay there");
            if(!paid) Verify(m[0]==null && m.Focus==null,"settled trade removed");
            else if(IsHost) Verify(m[0]==null && m.Credits>1200,"captain paid once, no delivered case");
            else Verify(m.CarriedBy(crew.LocalPeer)==m[0] && m[0].Carrier!=0 && saved.Cargo[0].Carrier==0 &&
                m.Credits>640 && !m.PayCrew(saved.Stay.Receipts,1),
                "guest captain owns their carried box and cannot collect twice");
        }

        IEnumerator HandleTrade(bool deliver)
        {
            if(IsHost) Act(CrewAction.Invite,guest);
            yield return Wait("invitation",()=>Find(guest).InvitedBy==host);
            yield return Sync("invited");
            if(!IsHost) Act(CrewAction.Accept,host);
            yield return Wait("one party",()=>Find(guest).Leader==host);
            if(!IsHost) Act(CrewAction.Board,host);
            yield return Wait("guest sees the host's order",()=>Find(guest).Aboard==host &&
                game.Freight?[0]?.Destination==2 && game.FreightLanded);
            var order=game.Freight[0];
            if(deliver)
            {
                if(IsHost)
                {
                    int x=(int)Math.Round(order.DropEast-FreightRoute.Apron), z=(int)Math.Round(order.DropNorth);
                    float height=OceanWorld.IntactHeight(order.Destination,x,z,0);
                    Verify(LandingSite.Survey(order.Destination,x,z,height,out var site,out _),"receiver landing");
                    game.Local.Park(site);
                    game.StopTurn(site.Pose);
                }
                yield return Wait("at the receiver",()=>OceanWorld.World==2 && game.FreightLanded &&
                    game.Depot.Terminal(0) && Find(host).Frame.World==2);
            }
            yield return Sync("arrival");
            if(!IsHost)
            {
                Place(new Vector3(0,.09f,-11.15f));
                Verify(crew.RequestFreight(0,FreightAction.Release),"guest takes the host's order");
            }
            yield return Wait("one case held by the visitor",()=>game.Freight[0]?.Carrier==guest);
            if(!deliver) yield break;
            int credit=IsHost?order.Value:order.Profit/5;
            // Lose the host payment, then withhold receipts until both restart.
            int expected=game.Manifest.Credits+credit;
            crew.CutShare=true;
            yield return Sync("unloaded");
            if(!IsHost)
            {
                Terminal();
                Verify(crew.RequestFreight(0,FreightAction.Deliver) && crew.RequestFreight(0,FreightAction.Deliver),
                    "repeat delivery requests");
            }
            yield return Wait("exact settlement",()=>game.Freight[0]==null && game.Manifest.Credits==expected);
            yield return Wait("payment connection interrupted",()=>!crew.CutShare);
            crew.Keep(true);
            Verify(crew.SavedForTest.Credits==expected,"payment recorded even on a visit");
            if(IsHost) Verify(crew.SavedForTest.Stay.Unpaid.Length==1,"host saved the unconfirmed share");
            yield return Sync("paid");
            if(!IsHost)
            {
                yield return Wait("helper reconnected and retried receipt",()=>crew.ReceiptRetried);
                Verify(!game.Manifest.PayCrew(order.Id,credit),"duplicate helper receipt refused");
                Act(CrewAction.Return,guest);
            }
            yield return Wait("visitor returned",()=>Find(guest).Aboard==guest && !crew.Visiting);
            if(!IsHost)
                Verify(game.Manifest.Act(game,0,FreightAction.Release,guest),"guest captain takes own box home");
        }

        IEnumerator Rigging(bool first,JourneyRecord prior)
        {
            var m=game.Manifest;
            int peer=crew.LocalPeer;
            bool swift=game.Hull==ShipType.Swift;
            yield return Wait("rig ready",()=>swift?game.Cargo.Slings!=null:game.Cargo.Crane!=null);
            var stage=swift?FreightStage.Slung:FreightStage.Hoisted;
            if(first)
            {
                Verify(m.Box(peer) && m[0].Take(ItemStack.Of(Inventory.Tool.Ore,peer+2))==peer+2,"box for the rig");
                if(swift)
                {
                    var slot=new Pose(game.Hull.Slings.Place(peer),Quaternion.identity);
                    Verify(m.Act(game,0,FreightAction.Sling,peer,peer,default,slot),"mounted on Swift");
                    m[0].Haul=1;
                }
                else
                {
                    var hook=game.Cargo.Crane.Case();
                    Verify(m.Act(game,0,FreightAction.Secure,peer,-1,default,hook) &&
                        m.Act(game,0,FreightAction.Hook,peer,-1,default,hook),"on the Dray crane");
                }
            }
            yield return Wait("both rigs visible",()=>m[0]?.Stage==stage && Find(Other)?.Mirror?[0]?.Stage==stage);
            Verify(m[0].Filled==peer+2 && Find(Other).Mirror[0].Filled==Other+2 &&
                (swift ? m.SlungAt(peer)?.Haul==1 : m.Hoisted==m[0]),"individual rig and load");
            if(!first) Verify(m[0].Id==prior.Cargo[0].Id,"same suspended case in new process");
        }

        IEnumerator LashTrade()
        {
            if(IsHost)
            {
                var m=game.Manifest;
                Verify(m.Box(host) && m.Act(game,1,FreightAction.Secure,host,-1,default,
                    new Pose(ShipType.Dray.Floor,Quaternion.identity)),"case on the Dray floor");
                Act(CrewAction.Invite,guest);
            }
            yield return Wait("invitation",()=>Find(guest).InvitedBy==host);
            yield return Sync("invited");
            if(!IsHost) Act(CrewAction.Accept,host);
            yield return Wait("one party",()=>Find(guest).Leader==host);
            if(!IsHost) Act(CrewAction.Board,host);
            yield return Wait("case between rails",()=>Find(guest).Aboard==host && game.Cargo.Lashable(game.Freight?[1]));
            if(IsHost) Verify(crew.RefusesDistantLash(Find(guest),game.Freight[1]) && !game.Freight[1].Lashed,
                "captain refuses a distant strap");
            if(!IsHost) Place(game.Freight[1].Rest+Vector3.left+Vector3.down*.1f);
            yield return Wait("guest beside case",()=>Vector3.Distance(Find(guest).Frame.Feet,game.Freight[1].Rest)<2);
            yield return Sync("ready to lash");
            foreach(bool tied in new[]{true,false})
            {
                if(!IsHost)
                    Verify(crew.RequestFreight(1,tied?FreightAction.Lash:FreightAction.Unlash),"guest requests strap "+tied);
                yield return Wait("strap visible "+tied,()=>game.Freight[1].Lashed==tied &&
                    game.Cargo.Body(game.Freight[1]).parent.Find("Case lashing")?.gameObject.activeSelf==tied);
                yield return Sync("strap "+tied);
            }
            if(!IsHost) Act(CrewAction.Return,guest);
            yield return Wait("visitor returned",()=>Find(guest).Aboard==guest && !crew.Visiting);
        }

        IEnumerator FreightReturn()
        {
            bool first=FreightPhase=="save", paid=FreightPhase=="paid";
            host=0;
            guest=1;
            var prior=Journey.Shelf(Role+(IsHost?".Host":".Guest"))?.Latest;
            Verify(!Journey.Available && (prior==null)==first,"independent shelves, no solo journey");
            yield return Connect(continuing:IsHost && !first);
            yield return Wait("two landed ships",()=>!game.Boarding && crew.Pilots.Length==2 && !crew.Visiting &&
                Find(host)?.Frame.Landed==true && Find(guest)?.Frame.Landed==true && game.FreightLanded,60);
            var m=game.Manifest;
            if(game.Hull!=ShipType.Sounder) yield return Rigging(first,prior);
            else yield return SounderHolds(first,paid,prior);
            if(!first && game.Hull==ShipType.Dray) yield return LashTrade();
            yield return Sync("handled");
            crew.Keep(true);
            var state=crew.SavedForTest;
            Verify(state.Cargo.Length==m.Count && state.Credits==m.Credits && state.Cargo[0].Id==m[state.Cargo[0].Slot].Id,
                "disk contains this captain's cargo and balance");
            if(first && game.Hull==ShipType.Sounder) Verify(game.Freight[0].Carrier==guest && state.Cargo[0].Carrier==-1,
                "saving releases the helper only on disk");
            Debug.Log($"CREW ACCOUNT {game.Hull.Name} {Role} {FreightPhase} live={m.Count} credits={m.Credits} disk={state.Cargo.Length} saved={state.Credits} peer={Find(Other)?.Freight?.Length}");
            yield return Sync("written");
            if(IsHost) crew.Disconnect();
            yield return Title();
            Verify(!Journey.Available && game.Manifest.Count==0 && game.Manifest.Credits==1200,"solo flight untouched");
            finished=true;
            Debug.Log("CREW DONE "+Role);
            Application.Quit(0);
        }

        IEnumerator SounderHolds(bool first,bool paid,JourneyRecord prior)
        {
            var m=game.Manifest;
            if(first)
            {
                m.RestoreCrew(new JourneyRecord { Stay=new StayRecord { Present=true }, Credits=11,
                    Cargo=Array.Empty<Shipment>() },crew.LocalPeer);
                LoadHold();
            }
            else
            {
                yield return Wait("paid accounts returned",()=>m.Count>0);
                CheckHold(prior,paid);
                if(!paid)
                {
                    if(IsHost) LoadTrade();
                    else Verify(m.Box(crew.LocalPeer) &&
                        m.Act(game,0,FreightAction.Secure,crew.LocalPeer,-1,default,Parcel),"guest stows a personal box");
                }
            }
            yield return Wait("other hold reached the roster",()=>Find(Other)?.Freight?.Length==
                (IsHost?CourierManifest.Limit:paid?3:4));
            yield return Sync("observed");
            if(!paid) yield return HandleTrade(!first);
            else
            {
                if(IsHost)
                {
                    Verify(prior.Stay.Unpaid.Length==1,"payment survived host restart");
                    yield return Wait("restarted helper confirmed payment",()=>crew.Paid(guest));
                }
                yield return Sync("confirmed");
                Verify(m.Credits==prior.Credits,"replaying after restart paid neither pilot twice");
            }
        }
    }
}
