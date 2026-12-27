using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    public sealed partial class TwoPilots
    {
        HomeLedger Land => game.Home.Ledger;

        // The captain has a solo flight with a home on another planet.
        internal sealed class Flat : IHomeWorld
        {
            public bool Ground(int world,double east,double north,out float height) { height=5; return true; }
            public HomeRefusal Blocked(HomeSite site,ushort key,HomeKind kind) => HomeRefusal.None;
            public bool Reaches(int peer,HomeSite site,Vector3 local) => true;
            public bool ShipNear(int peer,int world,double east,double north) => true;
            public bool MayBuild(int peer,int owner) => true;
            public HomeRefusal Standing(HomeSite site,in HomeFitting spot) => HomeRefusal.None;
            public bool Celled(int slot) => false;
            public bool AtPort(int peer,int ship,HomeSite site) => false;
            public bool Trodden(HomeSite site,in HomeFitting spot) => false;
            public bool Present(int peer,HomeSite site) => true;
        }
        static string Saves => Environment.GetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT");
        static void SaveFlight()
        {
            var ledger=new HomeLedger();
            ledger.Provision(0);
            var ask=new HomeEdit { Action=HomeAction.Bundle, Kind=HomeKind.FieldFloor, Key=HomeShape.Origin, Amount=2, Anchor=new HomeAnchor { World=2, East=1200, North=-800, Level=5.2f } };
            if(ledger.Commit(ask,new Flat(),out var site)!=HomeRefusal.None) throw new InvalidOperationException("No home for the solo flight");
            site.Name="Far Camp";
            var data=new JourneyRecord { Version=JourneyRecord.Schema, Seed=7, Sounder=true, Credits=640, Target=1, Epoch=5000, Weather=6000, Charge=900, Integrity=88, Pressure=94, Suit=600, Oxygen=90,
                Port=new Mooring { World=1, East=40, North=-90, Deck=6, Pose=Quaternion.identity }, Cargo=Array.Empty<Shipment>(), Strikes=Array.Empty<HullDamage.StrikeRecord>(),
                Pack=(ItemStack[])new Inventory().Store.Slots.Clone(), Homes=HomeRecord.Capture(ledger,0) };
            var store=new JourneyStore(Saves);
            if(!store.Write(data)) throw new InvalidOperationException("No solo flight for the captain. "+store.Problem);
        }

        // Level ground beside this pilot's own ship, clear of trees and hulls.
        HomeAnchor Plot(float heading)
        {
            for(int i=0;i<700;i++)
            {
                float r=17+i%35, a=i*2.399963f;
                var draft=new HomeSite { Anchor=new HomeAnchor { World=OceanWorld.World, East=game.Latitude*OceanWorld.Radius+Mathf.Sin(a)*r,
                    North=game.SurfaceAngle*OceanWorld.Radius+Mathf.Cos(a)*r, Heading=heading } };
                if(!HomeLedger.Relief(draft,HomeShape.Origin,game.Home,out float low,out float high) || low<.5f || high-low>1) continue;
                draft.Anchor.Level=high+.2f;
                if(HomeLedger.Grounded(draft,HomeShape.Origin,game.Home) && game.Home.Blocked(draft,HomeShape.Origin,HomeKind.Deck)==HomeRefusal.None &&
                    game.Home.Blocked(draft,HomeShape.Key(HomeShape.First+1,HomeShape.First,HomeShape.Ground,HomeShape.Floor),HomeKind.Deck)==HomeRefusal.None) return draft.Anchor;
            }
            throw new InvalidOperationException("No plot beside the ship");
        }

        void StandBy(HomeAnchor anchor,Vector3 local)
        {
            game.Home.Locate(new HomeSite { Anchor=anchor },out var at,out var turn);
            Place(at+turn*local);
        }

        // Each pilot starts a home beside their own ship. The host decides, and
        // both see the same walls, stock, names and lockers.
        IEnumerator SharedHome()
        {
            var home=game.transform.position;
            yield return Wait("both ships bring building stock",()=>Land.Stock(host)==HomeLedger.Issued && Land.Stock(guest)==HomeLedger.Issued);
            yield return Wait("the captain's own home stands in the shared world",()=>Land.Sites.Count==1 && Land.Sites[0] is { Name:"Far Camp" } old && old.Parts.Count==6 && old.Anchor.World==2 && old.Owner==host);
            var plot=Plot(IsHost?20:55);
            StandBy(plot,new Vector3(0,.35f,-3.4f));
            yield return Wait("both pilots stand outside",()=>Find(host).Frame.Outside && Find(guest).Frame.Outside);
            yield return new WaitForSeconds(.4f);
            yield return Sync("home-outside");
            HomeEdit Deck() => new() { Action=HomeAction.Place, Kind=HomeKind.Deck, Key=HomeShape.Origin, Anchor=plot };
            if(!IsHost) game.Home.Submit(Deck());
            yield return Wait("the guest's deck stands on both machines",()=>Land.Sites.Count==2 && Land.Sites.Any(s=>s.Parts.Count==1 && s.Owner==guest) &&
                Land.Stock(guest)==HomeLedger.Issued-60 && Land.Stock(host)==HomeLedger.Issued);
            yield return Sync("home-first");
            if(IsHost) Verify(game.Home.Submit(new HomeEdit { Action=HomeAction.Bundle, Kind=HomeKind.FieldFloor, Key=HomeShape.Origin, Anchor=plot, Amount=2 })==HomeRefusal.None,"the captain unfolds a shelter");
            yield return Wait("both see the captain's shelter closed",()=>Land.Sites.Count==3 && Land.Sites.Count(s=>s.Parts.Count==6 && s.Rooms.Count==1)==2);
            yield return Sync("home-shelter");
            var mine=Land.Sites.First(s=>s.Owner==guest);
            ushort wall=HomeShape.Key(HomeShape.First,HomeShape.First,HomeShape.Ground,HomeShape.West);
            if(!IsHost)
            {
                var ask=new HomeEdit { Action=HomeAction.Place, Kind=HomeKind.Wall, Key=wall, Site=mine.Id, Revision=mine.Revision };
                game.Home.Submit(ask);
                yield return Wait("the guest's wall comes back solid",()=>mine.Parts.ContainsKey(wall));
                int stock=Land.Stock(guest), revision=mine.Revision;
                // The same ask again, from the old picture.
                game.Home.Submit(ask);
                yield return Wait("the second ask is turned down in words",()=>game.Message==HomeLedger.Explain(HomeRefusal.Changed));
                Verify(Land.Stock(guest)==stock && mine.Revision==revision,"and changes nothing");
                game.Home.Submit(new HomeEdit { Action=HomeAction.Name, Site=mine.Id, Revision=mine.Revision, Name="Two Pilots" });
            }
            yield return Wait("wall and name on both machines",()=>mine.Parts.ContainsKey(wall) && mine.Name=="Two Pilots" && Land.Stock(guest)==HomeLedger.Issued-95);
            yield return Sync("home-wall");
            if(!IsHost)
            {
                var spot=new HomeFitting { Kind=HomeKind.Locker, Mount=HomeMount.Floor };
                game.Home.Submit(new HomeEdit { Action=HomeAction.Place, Kind=HomeKind.Locker, Site=mine.Id, Revision=mine.Revision, Spot=spot });
            }
            yield return Wait("a locker on both machines",()=>mine.Lockers.Count==1);
            ushort id=mine.Lockers.Keys.First();
            if(!IsHost)
            {
                int slot=Array.FindIndex(game.Pack.Store.Slots,s=>s.Item==Tool.Kit);
                game.Pack.Unlock(game,mine,id);
                game.Pack.Remote=crew.Get<CrewHomes>().Swap;
                Verify(slot>=0 && game.Pack.BeginDrag(slot) && game.Pack.Drop(Inventory.SlotCount+3) && game.Pack.Store.Holds(Tool.Kit)==0,"the guest hands a kit over");
            }
            yield return Wait("both see it in the locker",()=>mine.Lockers[id].Slots[3].Item==Tool.Kit);
            yield return Sync("home-locker");
            if(!IsHost)
            {
                yield return new WaitForSeconds(.3f);
                Verify(game.Pack.BeginDrag(Inventory.SlotCount+3) && game.Pack.Drop(4),"the guest reaches for it again");
                yield return Wait("and has it",()=>game.Pack.Store.Holds(Tool.Kit)==1);
                game.Pack.Close(game);
            }
            yield return Wait("the locker is empty for both",()=>mine.Lockers[id].Empty);
            Verify(game.Home.Of(mine).Pieces.Count>6,"both machines draw it with its own legs and rims");
            yield return Sync("home-done");
            yield return FedHome(mine);
            if(IsHost)
            {
                JourneyRecord Disk() => new JourneyStore(Saves).Latest;
                yield return Wait("all three homes are in the captain's solo flight",()=>Disk()?.Homes.Sites.Length==3 && Disk().Homes.Sites.Any(s=>s.Name=="Two Pilots"),30);
                Verify(Disk() is { Credits:640, Integrity:88 } solo && solo.Port.World==1 && solo.Homes.Sites.All(s=>s.Epoch==5000) && crew.Get<CrewHomes>().Keeping.Contains("solo flight"),"and nothing else of it has changed");
            }
            else Verify(crew.Get<CrewHomes>().Keeping.Contains("host"),"the guest is told whose world it is");
            Place(home);
            yield return new WaitForSeconds(.3f);
        }

        // The guest's ship feeds a home whose bus the host runs, then takes some
        // of it back. Each side counts what passes its own end of the cable.
        IEnumerator FedHome(HomeSite site)
        {
            if(!IsHost)
            {
                game.Home.Submit(new HomeEdit { Action=HomeAction.Place, Kind=HomeKind.Battery, Site=site.Id, Revision=site.Revision,
                    Spot=new HomeFitting { Kind=HomeKind.Battery, Mount=HomeMount.Floor, X=18, Z=-18 } });
                yield return Wait("the guest's battery stands",()=>site.Has(HomeKind.Battery));
                var port=game.Home.Into(site,PowerPort.Contact);
                bool set=false;
                string why="";
                for(int i=0;i<200 && !set;i++)
                {
                    // Round the middle of the way, wider with every try.
                    var p=new Vector3(port.x,0,port.z)*.45f+Quaternion.Euler(0,i*137.5f,0)*Vector3.right*(.55f*Mathf.Sqrt(i));
                    site.Plan(p,out double e,out double n);
                    if(!game.Home.Ground(OceanWorld.World,e,n,out float y)) continue;
                    var spot=new HomeFitting { Kind=HomeKind.PowerPost, Mount=HomeMount.Ground };
                    spot.Set(new Vector3(p.x,y-site.Anchor.Level,p.z),0);
                    StandBy(site.Anchor,spot.Position+new Vector3(0,.1f,1.4f));
                    var no=Land.TestFit(site,spot,guest,game.Home);
                    if(no!=HomeRefusal.None) { if(i<12) why+=no+" "; continue; }
                    yield return new WaitForSeconds(.4f);
                    game.Home.Submit(new HomeEdit { Action=HomeAction.Place, Kind=HomeKind.PowerPost, Site=site.Id, Revision=site.Revision, Spot=spot });
                    yield return new WaitForSeconds(1.7f);
                    set=site.Has(HomeKind.PowerPost);
                }
                Verify(set,FormattableString.Invariant($"the guest sets up a post, port at {port:F1}, {why}"));
            }
            yield return Wait("a post and a battery on both machines",()=>site.Has(HomeKind.PowerPost) && site.Has(HomeKind.Battery),60);
            yield return Sync("power-post");
            if(!IsHost) game.Home.Ask(site,CableAsk.Take);
            yield return Wait("both see the plug in the guest's hands",()=>site.Cable.Carrier==guest && (IsHost || game.Home.Carried==site));
            if(!IsHost)
            {
                Place(new Vector3(5.6f,-2,-1.9f));
                yield return new WaitForSeconds(.5f);
                game.Home.Ask(site,CableAsk.Connect,guest,HomeLever.FromShip);
            }
            yield return Wait("the plug sits in the guest's ship",()=>site.Cable.Ship==guest && site.Cable.Lever==HomeLever.FromShip);
            yield return Sync("power-plugged");
            double before=site.Power.Received;
            yield return Wait("the guest's ship fills the home",()=>site.Power.Batteries.Count==1 && site.Power.Batteries[0].Charge>.12,40);
            Verify(IsHost || crew.Get<CrewHomes>().Of(site).Given>.12 && game.Power.Draw>40,"and shows it on its own bus");
            yield return Sync("power-fed");
            string note=Path.Combine(Run,"cable-given");
            if(!IsHost)
            {
                StandBy(site.Anchor,site.Fittings.Values.First(f=>f.Kind==HomeKind.PowerPost).Position+new Vector3(0,.1f,1.4f));
                yield return new WaitForSeconds(.5f);
                game.Home.Ask(site,CableAsk.Lever,0,HomeLever.Off);
            }
            yield return Wait("the lever is off on both machines",()=>site.Cable.Lever==HomeLever.Off);
            yield return new WaitForSeconds(1.5f);
            if(!IsHost) File.WriteAllText(note,crew.Get<CrewHomes>().Of(site).Given.ToString("R",System.Globalization.CultureInfo.InvariantCulture));
            yield return Sync("power-off");
            if(IsHost)
            {
                double paid=double.Parse(File.ReadAllText(note),System.Globalization.CultureInfo.InvariantCulture), got=site.Power.Received-before;
                Verify(got<=paid+1e-9 && got>paid*.8,FormattableString.Invariant($"{paid:F4} kWh left the guest's ship and {got:F4} arrived"));
                site.Power.Set(site.Power.Batteries[0].Id,true,9);
            }
            double pack=game.Power.Charge;
            if(!IsHost) { game.Power.Give(30); pack=game.Power.Charge; game.Home.Ask(site,CableAsk.Lever,0,HomeLever.ToShip); }
            yield return Wait("the home feeds the guest's ship",()=>site.Cable.Lever==HomeLever.ToShip && (IsHost?site.Power.Batteries[0].Charge<8.9:crew.Get<CrewHomes>().Of(site).Taken>.05),40);
            Verify(crew.Get<CrewHomes>().Of(site).Taken<=crew.Get<CrewHomes>().Of(site).Sent+1e-9,"which takes no more than was sent");
            yield return Sync("power-back");
            if(!IsHost) { yield return new WaitForSeconds(.3f); game.Home.Ask(site,CableAsk.Stow); }
            yield return Wait("the cable is back on its reel for both",()=>site.Cable.Free);
            yield return Sync("power-done");
        }

        // Somebody who comes back gets every home whole.
        IEnumerator ReplayedHomes()
        {
            yield return Wait("homes replayed on rejoin",()=>Land.Sites.Count==3 && Land.Stock(guest) is >0 and <HomeLedger.Issued-200 && Land.Sites.Any(s=>s.Name=="Two Pilots" && s.Owner==host && s.Parts.Count==2 && s.Lockers.Count==1 && s.Has(HomeKind.PowerPost) && s.Power.Batteries.Count==1) &&
                Land.Sites.Any(s=>s.Parts.Count==6 && s.Rooms.Count==1));
            yield return Sync("homes-replayed");
        }
    }
}
