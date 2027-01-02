using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    public sealed partial class TwoPilots
    {
        static readonly ushort NurseryFloor=HomeShape.Key(HomeShape.First,HomeShape.First+1,HomeShape.Ground,HomeShape.Floor);

        // Start with one ripe portion in a two-bed room. The guest still
        // needs to stand inside it and collect through the numbered order.
        void BreadRoom()
        {
            var plot=Plot(0);
            plot.Level+=1;
            var yard=new Flat { Level=plot.Level-1.2f };
            HomeSite site=null;
            void Put(ushort key,HomeKind kind,short x=0)
            {
                var edit=new HomeEdit { Action=HomeAction.Place, Anchor=plot, Site=site?.Id??0,
                    Revision=site?.Revision??0, Key=key, Kind=kind,
                    Spot=new HomeFitting {Kind=kind,Mount=HomeMount.Floor,X=x} };
                var no=Land.Commit(edit,yard,out site);
                Verify(no==HomeRefusal.None,$"nursery {kind} {no}");
            }
            // The two beds leave only 12 cm between them. Give both pilots
            // a clear deck beside the first bed, inside the same room.
            var cells=new[] { HomeShape.Origin,
                HomeShape.Key(HomeShape.First+1,HomeShape.First,HomeShape.Ground,HomeShape.Floor),
                NurseryFloor };
            foreach(var cell in cells) Put(cell,HomeKind.Deck);
            foreach(var cell in cells)
                for(int side=0;side<4;side++)
                    if(!HomeShape.Next(cell,side,out var next) || !cells.Contains(next))
                        Put(HomeShape.Edge(cell,side,HomeShape.Ground),HomeKind.Wall);
            foreach(var cell in cells) Put((ushort)(cell+(1<<10)),HomeKind.Roof);
            Put(0,HomeKind.SandBed);
            Put(0,HomeKind.SandBed,60);
            var beds=site.Fittings.Keys.OrderBy(id=>id).ToArray();
            var bed=new FounderBed { id="389aa664693d4e478af82e046ad6e447", visits=2, departing=true };
            const uint town=3196677835;
            bed.Claim(town);
            game.FounderCases.Add(bed.id,new FounderCargo { town=town,bed=bed,site=site.Id,fitting=beds[0],
                tray=beds[1],breadSeconds=FounderCargo.PortionTime });
        }

        IEnumerator NurseryPart()
        {
            yield return Wait("both pilots landed",()=>!game.Boarding && crew.Me.Frame.Landed);
            FounderCargo Cargo()=>game.FounderCases.Values.Single();
            int Portions()=>game.Pack.Store.Holds(Tool.Cellarbread);
            yield return Wait("one ripe portion",()=>game.FounderCases.Count==1 && Cargo().Bread && Land.Find(Cargo().site)!=null);
            var cargo=Cargo();
            var site=Land.Find(cargo.site);
            // The headless listener has no shelf. Give the saving host
            // equivalent guest-owned animals before exercising Continue.
            if(IsHost)
            {
                var pair=new SleepingPair { seed=OceanWorld.Seed(0),key=37,tips=88,
                    east=KeeperX,north=KeeperZ };
                pair.Claim(new ThimbleNest {path=Vector2.up},crew,guest);
                var field=crew.LocalFlora;
                field.SetSleepers(pair,guest);
                var hart=new PastureHart {seed=pair.seed,herd=501,scale=1,
                    x=KeeperX/FloraField.GrassSide,z=KeeperZ/FloraField.GrassSide};
                hart.claim.first=FaunaPopulation.Identity(0,hart.herd,0,0);
                Verify(hart.Take(field.pairs,crew,guest),"guest pasture on saving host");
                crew.Get<CrewSleep>().Report();
                crew.Get<CrewSleep>().ReportHart();
            }
            yield return Wait("guest owns all three",()=>crew.LocalFlora.Keeper==guest && crew.LocalFlora.pairs.hart.claim.Held);
            var adults=crew.LocalFlora.Sleepers;
            var grazer=crew.LocalFlora.pairs.hart;
            Verify(Portions()==0,"empty hands before collection");
            if(game.Seat!=Expedition.Station.Walking) yield return Tap(Key.E);
            yield return Wait("on foot",()=>game.Seat==Expedition.Station.Walking && !game.ChangingSeat);
            yield return Wait("nursery floor solid",()=>
                game.Home.Of(site) is { Awake:true } view && view.Standing.Any(block=>block.Key==NurseryFloor));
            StandBy(site.Anchor,HomeShape.Centre(NurseryFloor)+new Vector3(IsHost?-.6f:.6f,.2f,-.6f));
            if(IsHost) yield return Wait("both within reach of sand bed",()=>
                game.Home.AtBed(guest,site,site.Fittings[cargo.fitting]) && game.Home.AtBed(host,site,site.Fittings[cargo.fitting]));
            yield return Sync("at-bed");
            IEnumerator Ask()
            {
                var edit=new HomeEdit {Action=HomeAction.TakeBread,Site=site.Id,Revision=site.Revision,
                    Fitting=cargo.fitting,Kind=HomeKind.SandBed};
                Verify(game.Home.Submit(edit)==HomeRefusal.None,"guest asks for bread");
                yield return Wait("bread receipt",()=>!crew.Get<CrewHomes>().Busy);
            }
            if(!IsHost)
            {
                yield return Ask();
                yield return Ask();
                Verify(Portions()==1,"only one guest portion");
            }
            yield return Wait("portion removed",()=>!Cargo().Bread);
            yield return Sync("collected");
            if(IsHost)
            {
                Verify(game.TakeBread(cargo.bed.id,game.Pack.Store)==HomeRefusal.Changed && Portions()==0,"no second helping for host");
                // Advance just the harvest. Race both real collection paths.
                game.FounderCases[cargo.bed.id]=cargo;
                crew.Get<CrewTrays>().PublishCase(cargo);
            }
            yield return Wait("second harvest",()=>Cargo().Bread);
            yield return Sync("race");
            if(IsHost) game.TakeBread(cargo.bed.id,game.Pack.Store);
            else yield return Ask();
            yield return Wait("contested portion gone",()=>!Cargo().Bread);
            int kept=Portions();
            File.WriteAllText(Path.Combine(Run,Role+".portions"),kept.ToString());
            yield return Sync("counted");
            Verify(kept+int.Parse(File.ReadAllText(Path.Combine(Run,(IsHost?"guest":"host")+".portions")))==2,
                "two harvests across both packs");
            if(IsHost) yield return Wait("guest gone",()=>crew.Pilots.Length==1);
            crew.Disconnect();
            yield return Title();
            yield return Sync("saved");
            if(!IsHost) yield return Wait("host reopened",()=>File.Exists(Path.Combine(Run,"reopened")));
            yield return Connect(continuing:IsHost,announce:false);
            if(IsHost) File.WriteAllText(Path.Combine(Run,"reopened"),"");
            yield return Wait("colony restored",()=>crew.Pilots.Length==2 && game.FounderCases.Count==1);
            yield return Wait("keeper returned after Continue",()=>!game.Boarding && crew.LocalFlora.Keeper==guest &&
                crew.LocalFlora.pairs.hart.claim.Held);
            Verify(crew.LocalFlora.Sleepers.Equals(adults) && crew.LocalFlora.pairs.hart.Equals(grazer),
                "same guest, adults, bank, food and pasture across Continue");
            Verify(Cargo().bed.claim.Equals(cargo.bed.claim) && !Cargo().Bread && Portions()==kept,
                "same founders and portions across Continue");
            yield return Sync("complete");
        }
    }
}
