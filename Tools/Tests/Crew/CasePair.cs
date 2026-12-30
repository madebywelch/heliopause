using System;
using System.Collections;
using System.IO;
using UnityEngine;
using Change=Heliopause.CrewPlants.Change;

namespace Heliopause
{
    public sealed partial class TwoPilots
    {
        IEnumerator CasePair()
        {
            yield return Wait("two decks",()=>crew.Pilots.Length==2 && Find(1)?.Heard==true && game.Keeping && !game.Outside,120);
            var field=game.weather.GetComponent<FloraField>();
            var plants=crew.Get<CrewPlants>();
            var plug=new Change {kind=Change.Sedge,seed=OceanWorld.Seed(0),caseId=1,revision=2,keeper=1,
                line=3*FloraField.LinesPerSpecies,size=1,clipped=1,reserveWh=40,carrier=Change.Parked,
                spot=new KeeperCase.Spot {deck=1,point=new Perch {Level=.13f,Pose=Quaternion.identity}}};
            Change Case()=>field.sedges[plug.Donor];
            Verdict Receipt(double seconds)
            {
                using var bytes=new MemoryStream();
                using var w=new BinaryWriter(bytes);
                w.Write((byte)0); w.Write((byte)255); w.Write(1); w.Write(2);
                w.Write(100*seconds/3600); w.Write(seconds/3600);
                bytes.Position=0;
                return plants.Receive(1,new BinaryReader(bytes));
            }
            yield return Sync("ready");
            if(IsHost)
            {
                Verify(plug.Valid(),"valid deck case");
                field.PutSedge(plug);
                plants.MeterChanged(plug);
            }
            yield return Wait("case replicated",()=>field.sedges.ContainsKey(plug.Donor));
            yield return Sync("deck");
            if(IsHost)
            {
                field.TickCases(1);
                Verify(Math.Abs(Case().reserveWh-(40-20d/3600))<1e-8,"reserve carries missing receipt");
            }
            yield return Sync("spent");
            if(!IsHost)
            {
                double before=game.Power.Room;
                field.TickCases(.4);
                field.TickCases(.6);
                double paid=(game.Power.Room-before)*1000;
                Verify(Math.Abs(paid-100d/3600)<1e-8,$"guest pack debit {paid:R} Wh");
            }
            yield return Wait("meter reaches both pilots",()=>Case().reserveWh>40);
            double charged=Case().reserveWh;
            Verify(Math.Abs(charged-40-80d/3600)<1e-8,$"case gain {charged-40:R} Wh after hold");
            yield return Sync("paid");
            if(!IsHost)
            {
                game.SetPaused(true);
                double before=game.Power.Room;
                field.TickCases(60);
                Verify(game.Power.Room==before,"paused pack holds");
            }
            if(IsHost)
            {
                yield return Wait("guest paused",()=>!plants.Keeping(1));
                field.TickCases(60);
                Verify(Case().reserveWh==charged,"paused case holds");
            }
            yield return Sync("paused");
            if(!IsHost) game.SetPaused(false);
            if(IsHost)
            {
                yield return Wait("guest back",()=>plants.Keeping(1));
                Verify(Receipt(1)==Verdict.Ignored && Case().reserveWh==charged,"duplicate ignored");
                var take=Case();
                take.carrier=1;
                Verify(field.AcceptSedge(ref take,1),"pickup");
                Verify(Receipt(2)==Verdict.Ignored && Case().reserveWh==charged,"no credit in hand");
                take.carrier=Change.Parked;
                take.spot=plug.spot;
                Verify(field.AcceptSedge(ref take,1),"set back on same deck");
                var empty=plug;
                empty.caseId=2;
                empty.site=empty.bedSite=1;
                empty.spot.point.East=1;
                empty.reserveWh=0;
                field.PutSedge(empty);
                plants.MeterChanged(empty);
                field.TickCases(1);
                double parked=Case().reserveWh;
                Verify(Receipt(3)==Verdict.Ignored && Case().reserveWh==parked,"old placement ignored");
                plants.MeterChanged(Case());
            }
            yield return Wait("new placement",()=>Case().revision==4 && field.ParkedCase(2,out _));
            yield return Sync("two");
            if(!IsHost)
            {
                double removed=game.Power.Give(game.Power.ServiceBudget-30d/3600000);
                double before=game.Power.Room;
                field.TickCases(1);
                double paid=(game.Power.Room-before)*1000;
                game.Power.Take(removed);
                Verify(Math.Abs(paid-30d/3600)<1e-8,$"limited debit {paid:R} Wh for two cases");
            }
            yield return Wait("both holds",()=>Case().suppliedW>0 && field.ParkedCase(2,out var other) && other.suppliedW>0);
            Verify(field.ParkedCase(2,out var flat) && flat.reserveWh==0 && Math.Abs(flat.suppliedW-15)<.001 &&
                Math.Abs(Case().suppliedW-15)<.001,"both cases get 15 W before any recharge");
            yield return Sync("leave");
            if(!IsHost) crew.Disconnect();
            else
            {
                yield return Wait("guest left",()=>crew.Pilots.Length==1);
                Verify(Case().spot.deck==KeeperCase.Spot.Bed && Math.Abs(Case().reserveWh-40-75d/3600)<1e-8,"returned to bed with remaining Wh");
            }
            finished=true;
            Debug.Log("CREW DONE "+Role);
            Application.Quit(0);
        }
    }
}
