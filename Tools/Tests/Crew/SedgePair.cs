using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine.InputSystem;
using Change=Heliopause.CrewPlants.Change;

namespace Heliopause
{
    public sealed partial class TwoPilots
    {
        // Pick a native donor near the first ship using the listener's terrain rules.
        Change WildDonor()
        {
            var port=Heliopause.Place.Of(crew.Me.Frame);
            int x=(int)Math.Floor(port.East/FloraField.GrassSide);
            int z=(int)Math.Floor(port.North/FloraField.GrassSide);
            for(int dx=2;dx<=4;dx++)
            for(int dz=-1;dz<=1;dz++)
            for(int i=0;i<FloraField.GrassRows*FloraField.GrassRows;i++)
            {
                var plant=new Change {kind=Change.Sedge,seed=OceanWorld.Seed(0),x=x+dx,z=z+dz,site=i,
                    bedX=x+dx,bedZ=z+dz,bedSite=i,clipped=1,carrier=1,suitable=true};
                if(FloraField.WildGrass(ref plant) && !plant.bloom && plant.Valid()) return plant;
            }
            throw new InvalidOperationException("No wild sedge near berth");
        }

        IEnumerator SedgePair()
        {
            bool first=Role=="first";
            Change plant=default;
            void Send(int carrier,bool loose=false,bool injured=false)
            {
                var move=plant;
                move.carrier=carrier;
                move.loose=loose;
                move.injured=injured;
                move.time=game.EcologyTime;
                crew.Get<CrewPlants>().MoveSedge(move);
            }
            IEnumerator Stand()
            {
                yield return Wait("landed gardener",()=>!game.Boarding && crew.Me.Frame.Landed,60);
                if(game.Seat!=Expedition.Station.Walking) yield return Tap(Key.E);
                yield return Wait("walking",()=>game.Seat==Expedition.Station.Walking && !game.ChangingSeat);
                FloraField.SedgePoint(plant.Bed,out var e,out var n);
                yield return StandAt(e,n+(first?1:-1));
                yield return Wait("within reach",()=>plant.WithinReach(crew.Me.Frame,crew.Me.Frame));
            }
            IEnumerator Observe(int revision,int carrier,bool loose=false,bool injured=false)
            {
                var roots=crew.Flora.sedges;
                yield return Wait($"plant revision {revision}",()=>roots.Values.Any(p=>p.revision>=revision),60);
                var p=roots.Values.Single();
                bool held=carrier>0 || carrier==Change.Parked;
                Verify(p.revision==revision && p.caseId==1 && p.Bed==p.Donor &&
                    (plant.kind==0 || plant.Donor==p.Donor) && (carrier==0?p.carrier is 1 or 2:p.carrier==carrier) &&
                    p.loose==loose && p.injured==injured && (held && !loose?p.reserveWh>0:p.reserveWh==0 && p.suppliedW==0) &&
                    (carrier!=Change.Parked || p.spot.deck==KeeperCase.Spot.Bed),
                    $"one plant r{p.revision} carrier {p.carrier} loose {p.loose} injured {p.injured} Wh {p.reserveWh}");
                plant=p;
                if(!IsHost)
                {
                    var field=crew.LocalFlora;
                    Verify(field.CarriedSedge(1,out _)==(p.carrier==1) && field.CarriedSedge(2,out _)==(p.carrier==2) &&
                        field.ParkedCase(1,out _)==(carrier==Change.Parked),"hands and case agree");
                }
                string key="root"+revision;
                if(IsHost) File.WriteAllText(Path.Combine(Run,key),"");
                else
                {
                    yield return Wait("listener saw "+key,()=>File.Exists(Path.Combine(Run,key)));
                    if(revision>1) yield return Sync(key);
                }
            }
            IEnumerator Rejoin(int revision,int carrier)
            {
                if(Role=="guest")
                {
                    crew.Disconnect();
                    yield return Title();
                    yield return Connect();
                    Verify(crew.LocalPeer==2,"same gardener returned");
                }
                yield return Observe(revision,carrier,injured:true);
            }

            if(first)
            {
                yield return Wait("first landed",()=>!game.Boarding && crew.Me.Frame.Landed,60);
                plant=WildDonor();
                yield return Stand();
                Send(1);
            }
            yield return Observe(1,1,true);
            if(first) File.WriteAllText(Path.Combine(Run,"first.joined"),"");
            if(Role=="guest") yield return Stand();
            if(!IsHost) yield return Sync("late");
            if(first) Send(-1);
            yield return Observe(2,-1);
            if(first) Send(-2);
            yield return Observe(3,-2);
            // Both submit the same revision, before either reads the winner.
            if(!IsHost) Send(crew.LocalPeer);
            yield return Observe(4,0,true);
            if(!IsHost && plant.carrier==crew.LocalPeer) Send(-1);
            yield return Observe(5,-1);
            if(first) Send(-2);
            yield return Observe(6,-2);
            if(Role=="guest") Send(2);
            yield return Observe(7,2,true);
            if(Role=="guest") Send(2,true,true);
            yield return Observe(8,2,true,true);
            if(Role=="guest") Send(2,false,true);
            yield return Observe(9,2,false,true);
            if(Role=="guest") Send(2,true,true);
            yield return Observe(10,2,true,true);
            if(Role=="guest") Send(-1);
            yield return Observe(11,-1,injured:true);
            if(Role=="guest") Send(-2);
            yield return Observe(12,-2,injured:true);
            if(Role=="guest") Send(2);
            yield return Observe(13,2,true);
            if(Role=="guest") Send(2,true,true);
            yield return Observe(14,2,true,true);
            yield return Rejoin(15,-1);
            if(Role=="guest")
            {
                yield return Stand();
                Send(-2);
            }
            yield return Observe(16,-2,injured:true);
            if(Role=="guest") Send(2);
            yield return Observe(17,2,true);
            if(Role=="guest") Send(2,true,true);
            yield return Observe(18,2,true,true);
            if(Role=="guest") Send(2,false,true);
            yield return Observe(19,2,false,true);
            yield return Rejoin(20,Change.Parked);
        }
    }
}
