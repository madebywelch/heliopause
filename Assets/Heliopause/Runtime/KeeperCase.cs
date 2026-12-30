using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Change=Heliopause.CrewPlants.Change;
using UnityEngine.Rendering;
using static Heliopause.FreightCase;

namespace Heliopause
{
    // The standard freight envelope on its side, with the window towards the keeper.
    internal sealed class KeeperCase
    {
        internal const double CapacityWh=200-40, HoldW=20;
        internal const float LeadW=100;

        internal static string Status(in Change plug) => Status(plug.reserveWh,plug.suppliedW,HoldW);

        internal static string Status(double reserveWh,float suppliedW,double watts)
        {
            if(reserveWh<=0) return suppliedW>0
                ? $"Sealed     Lead connected     Need over {watts} W to recharge"
                : "Sealed     Connect power to recover";
            int minutes=(int)System.Math.Ceiling(reserveWh*60/watts);
            string lead=suppliedW>0?$"Lead {suppliedW:0} W":"Reserve";
            return $"{lead}     {minutes/60} h {minutes%60:00} min"+(minutes<=15?"     Critical":minutes<=60?"     Low":"");
        }

        // Share a constrained source across all holding loads before charging any shell.
        internal sealed class Circuit
        {
            readonly List<Change> cases=new();
            readonly List<FounderCargo> beds=new();
            double hours,chargeWh;
            double HoldingWh => (cases.Count*HoldW+beds.Count*FounderCargo.HoldW)*hours;
            internal double DemandKWh => (HoldingWh+chargeWh)/1000;

            internal void Begin(double seconds)
            {
                cases.Clear();
                beds.Clear();
                hours=seconds/3600;
                chargeWh=0;
            }

            double Room(in Change plug) => System.Math.Min(CapacityWh-plug.reserveWh,(LeadW-HoldW)*hours);

            internal void Add(in Change plug)
            {
                cases.Add(plug);
                chargeWh+=Room(plug);
            }

            double Room(in FounderCargo bed) => System.Math.Min(bed.spentWh,(LeadW-FounderCargo.HoldW)*hours);

            internal void Add(in FounderCargo bed)
            {
                beds.Add(bed);
                chargeWh+=Room(bed);
            }

            internal void Deliver(FloraField field,double kWh,CrewPlants guest=null)
            {
                if(!(HoldingWh>0)) return;
                double wh=kWh*1000,hold=HoldW*hours;
                double share=System.Math.Min(1,wh/HoldingWh);
                double paid=hold*share;
                double fraction=chargeWh>0?System.Math.Clamp((wh-HoldingWh)/chargeWh,0,1):0;
                foreach(var bed in beds)
                    field.game.MeterBed(bed,hours,FounderCargo.HoldW*hours*share+Room(bed)*fraction);
                foreach(var old in cases)
                {
                    var plug=old;
                    double charge=Room(old)*fraction;
                    plug.reserveWh=System.Math.Clamp(old.reserveWh-(hold-paid)+charge,0,CapacityWh);
                    plug.suppliedW=(float)((paid+charge)/hours);
                    if(guest!=null)
                    {
                        guest.Paid(plug,paid+charge,hours);
                        continue;
                    }
                    if(plug.reserveWh!=old.reserveWh || plug.suppliedW!=old.suppliedW) field.UpdateMeter(old,plug);
                }
            }
        }

        internal const float Kilograms=6+2.3f; // Shell and a wet 1.5 litre plug.
        internal static readonly Vector3 Half=new(.23f,.13f,.18f);
        // Local socket for the supply lead, on the right end behind the latch.
        internal static readonly Vector3 Socket=new(.227f,0,.08f);

        // Deck coordinates travel with the ship. A home floor stays in planet axes.
        internal struct Spot
        {
            internal const int Home=-1,Bed=-2;
            internal int deck;
            internal Perch point;
            internal Pose Local => new(new Vector3((float)point.East,point.Level,(float)point.North),point.Pose);
            internal bool Valid => deck==Bed || deck==Home && point.Valid && !point.Sunk ||
                deck>=0 && Local.position.sqrMagnitude<2500 && point.Level is >.07f and <.26f &&
                Quaternion.Dot(point.Pose,point.Pose) is >.99f and <1.01f;

            internal void Write(BinaryWriter w)
            {
                w.Write(deck); w.Write(point.World);
                w.Write(point.East); w.Write(point.North); w.Write(point.Level);
                w.Write(point.Pose.x); w.Write(point.Pose.y); w.Write(point.Pose.z); w.Write(point.Pose.w);
            }

            internal static Spot Read(BinaryReader r) => new()
            {
                deck=r.ReadInt32(),
                point=new Perch {World=r.ReadInt32(),East=r.ReadDouble(),North=r.ReadDouble(),Level=r.ReadSingle(),
                    Pose=new Quaternion(r.ReadSingle(),r.ReadSingle(),r.ReadSingle(),r.ReadSingle())}
            };
        }

        readonly Stamp shell;
        MeshRenderer[] beds;
        SleepingPair shown;
        readonly Material glass,liner;
        internal static readonly Vector3 HandleCentre=new(0,-.203f,-.115f);
        internal readonly Transform Frame;

        internal KeeperCase(Transform mount)
        {
            glass=Lens("Cold sleep window",0x9bd5e7,.48f,0);
            glass.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            var tint=glass.GetColor("_BaseColor");
            tint.a=.045f;
            glass.SetColor("_BaseColor",tint);
            glass.SetOverrideTag("RenderType","Transparent");
            glass.SetFloat("_Surface",1);
            glass.SetInt("_SrcBlend",(int)BlendMode.SrcAlpha);
            glass.SetInt("_DstBlend",(int)BlendMode.OneMinusSrcAlpha);
            glass.SetInt("_ZWrite",0);
            glass.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            glass.renderQueue=(int)RenderQueue.Transparent;

            liner=Lens("Cold sleep diffuser",0x79aabe,.24f,.48f);
            var paints=new Material[Palette.Length+2];
            Palette.CopyTo(paints,0);
            paints[Palette.Length]=glass;
            paints[Palette.Length+1]=liner;
            var c=new FreightCasting();
            c.Body(Shell,new(0,0,100),452,252,152,24,10);
            c.Body(Alloy,new(0,0,22),454,254,12,23,4);
            c.Body(Boot,new(0,0,14),450,250,6,22,2);
            c.Body(Palette.Length+1,new(0,0,7),430,230,10,18,4);

            // Leave knuckle room below the seal, with the freight grip across the palm.
            var handle=HandleCentre*1000;
            var across=Quaternion.Euler(0,90,0);
            c.Body(Boot,handle,36,34,128,15,4,across);
            for(int side=-1;side<=1;side+=2)
            {
                c.Body(Alloy,new(side*80,-167,handle.z),36,108,46,17,7);
                c.Body(Lock,handle+Vector3.right*(side*60),36,36,5,18,1,across);
                c.Body(Shell,new(0,side*112,-82),452,34,178,15,7);
                c.Body(Shell,new(side*210,0,-82),32,218,178,13,6);
                c.Body(Boot,new(0,side*96,-168),408,10,14,5,3);
                c.Body(Boot,new(side*194,0,-168),10,198,14,5,3);
                c.Body(Lock,new(side*212,0,-173),29,60,13,7,3);
                c.Body(Steel,new(side*212,5,-179),20,8,2,3,1);
                for(int end=-1;end<=1;end++)
                    c.Body(Boot,new(side*211,end*106,100),38,48,160,12,7);
            }
            c.Body(Palette.Length,new(0,0,-165),390,194,5,9,2);
            shell=new Stamp("Cold sleep case",c,paints);
            Frame=shell.Instance(mount);

            // Aim into the case from under the upper seal so the pane stays clear.
            var lamp=new GameObject("Case inspection light").AddComponent<Light>();
            lamp.transform.SetParent(Frame,false);
            lamp.transform.localPosition=new(0,.087f,-.155f);
            lamp.transform.localRotation=Quaternion.Euler(46,0,0);
            lamp.type=LightType.Spot;
            lamp.spotAngle=135;
            lamp.innerSpotAngle=105;
            lamp.range=.26f;
            lamp.intensity=.055f;
        }

        internal void Show(SleepingPair pair,FaunaRig rig)
        {
            if(shown.From(pair.seed,pair.key)) return;
            shown=pair;
            beds??=new MeshRenderer[2];
            for(int seat=0;seat<2;seat++)
            {
                if(!beds[seat])
                {
                    var bed=new GameObject("Sleeping Thimbleback",typeof(MeshFilter),typeof(MeshRenderer));
                    bed.transform.SetParent(Frame,false);
                    bed.transform.localPosition=new Vector3(0,seat==0?-.046f:.046f,-.025f);
                    bed.transform.localRotation=Quaternion.LookRotation(seat==0?Vector3.right:Vector3.left,Vector3.back);
                    bed.transform.localScale=Vector3.one*FaunaModels.Build(FaunaKinds.Thimbleback).Size;
                    beds[seat]=bed.GetComponent<MeshRenderer>();
                }
                beds[seat].enabled=true;
                rig.Resting(beds[seat],pair.Id(seat));
            }
        }

        internal void ClearPair()
        {
            if(shown.key==0) return;
            shown=default;
            foreach(var bed in beds) bed.enabled=false;
        }

        internal void Dispose()
        {
            shell.Dispose();
            Object.Destroy(glass);
            Object.Destroy(liner);
        }
    }

    public sealed partial class FloraField
    {
        readonly KeeperCase.Circuit deckPower=new(), portable=new(), floorPower=new();

        internal void UpdateMeter(in Change old,in Change plug)
        {
            sedges[plug.Donor]=plug;
            if(plug.carrier==Change.Parked) parked[plug.caseId]=plug;
            if(plug.keeper==Gardener)
            {
                if(old.reserveWh>0 && plug.reserveWh<=0) game.CrewNotice(KeeperCase.Status(plug));
                else if(old.reserveWh>5 && plug.reserveWh<=5 || old.reserveWh>20 && plug.reserveWh<=20)
                    game.CrewNotice(plug.Name+"     "+KeeperCase.Status(plug));
            }
            if(game.Crew?.Active==true && game.Crew.IsHost) game.Crew.Get<CrewPlants>().MeterChanged(plug);
        }

        bool Attending(int peer,out int deck)
        {
            deck=-1;
            if(peer<0) return false;
            if(peer==Gardener)
            {
                if(!game.Outside) deck=game.Crew?.Visiting==true?game.Crew.Me.Aboard:peer;
                return game.Keeping;
            }
            if(game.Crew?.Pilot(peer) is not { Heard:true, Away:false } pilot || pilot.Frame.Lost ||
                !game.Crew.Get<CrewPlants>().Keeping(peer)) return false;
            if(!pilot.Frame.Outside) deck=pilot.Aboard;
            return true;
        }

        internal bool OnDeck(in Change plug) =>
            Attending(plug.keeper,out int aboard) && aboard==plug.spot.deck;

        internal bool ParkedCase(int id,out Change plug) => parked.TryGetValue(id,out plug);

        readonly List<Change> guestDecks=new();

        internal void TickCases(double seconds)
        {
            if(!HasCases || !(seconds>0)) return;
            var plants=game.Crew?.Active==true?game.Crew.Get<CrewPlants>():null;
            if(plants!=null && !game.Crew.IsHost)
            {
                if(!game.Keeping || game.Outside || game.Crew.Visiting || game.Crew.Returning) return;
                deckPower.Begin(seconds);
                foreach(var plug in parked.Values)
                    if(plug.spot.deck==Gardener && OnDeck(plug)) deckPower.Add(plants.Load(plug));
                deckPower.Deliver(this,game.Power.Give(deckPower.DemandKWh),plants);
                return;
            }
            if(LifeLedger.Foldrays is {Cased:true} family && Attending(0,out int aboard))
            {
                double before=family.ReserveWh,hours=seconds/3600;
                double demand=FoldrayFamily.HoldW*hours;
                double supply=aboard==0?1000*game.Power.Give(System.Math.Min(KeeperCase.LeadW*hours,
                    demand+FoldrayFamily.CapacityWh-before)/1000):0;
                family.Power(supply-demand);
                if(before>0 && family.ReserveWh<=0) game.CrewNotice("Foldray case sealed     Board ship to recharge");
                else if(before>10 && family.ReserveWh<=10) game.CrewNotice("Foldray case     One hour of power left");
                if(System.Math.Ceiling(before)!=System.Math.Ceiling(family.ReserveWh) || before==0 && family.ReserveWh>0)
                    game.Crew?.Get<CrewFoldray>()?.Share();
            }
            guestDecks.Clear();
            portable.Begin(seconds);
            deckPower.Begin(seconds);
            // A single manifest entry spans both receivers. Only the Drover's
            // connected service reel feeds it, even when both cells are full.
            if(game.TendingBeds && game.FounderCases.Count!=0 && game.Drover is {Available:true} rover &&
                (game.Outside ? (rover.Root.position-game.transform.position).sqrMagnitude<=12*12 : rover.Aboard) &&
                game.Manifest.StrappedTo(VehicleBed.Receivers) is {Bridge:true} job &&
                game.FounderCases.TryGetValue(job.Id,out var bed) && bed.fitting==0)
            {
                bool connected=game.Hull==ShipType.Dray && rover.Docked && rover.Servicing;
                (connected?deckPower:portable).Add(bed);
            }
            foreach(var pair in hands)
                if(Attending(pair.Key,out _)) portable.Add(sedges[pair.Value]);
            foreach(var plug in parked.Values)
            {
                if(plug.spot.deck<0) continue;
                if(plug.spot.deck==0)
                {
                    if(OnDeck(plug)) deckPower.Add(plug);
                }
                else if(plants!=null) guestDecks.Add(plug);
            }
            foreach(var plug in guestDecks) plants.Drain(plug,seconds);
            portable.Deliver(this,0);
            deckPower.Deliver(this,game.Power.Give(deckPower.DemandKWh));
        }

        internal KeeperCase.Circuit FloorCases(HomeSite site,double seconds)
        {
            floorPower.Begin(seconds);
            foreach(var plug in parked.Values)
            {
                var p=plug.spot.point;
                if(plug.spot.deck!=KeeperCase.Spot.Home || p.World!=site.Anchor.World ||
                    !Attending(plug.keeper,out int deck) || deck>=0) continue;
                var flat=site.Local(p.East,p.North);
                var local=new Vector3(flat.x,p.Level-site.Anchor.Level,flat.y);
                if(HomeShape.CellAt(local,out var cell) && site.Parts.ContainsKey(cell) &&
                    Mathf.Abs(local.y-HomeShape.Centre(cell).y-KeeperCase.Half.y)<.2f &&
                    game.Home.Beside(plug.keeper,site,local,12)) floorPower.Add(plug);
            }
            if(game.TendingBeds && game.Outside)
                foreach(var bed in game.FounderCases.Values)
                    if(!bed.Awake && bed.fitting!=0 && bed.site==site.Id && site.Fittings.TryGetValue(bed.fitting,out var sand) &&
                        sand.Kind==HomeKind.SandBed && game.Home.Beside(Gardener,site,sand.Position,12))
                        floorPower.Add(bed);
            return floorPower;
        }

        readonly Dictionary<int,Change> parked=new();
        readonly Dictionary<int,HeldTools.SedgeModel> caseModels=new();

        internal bool HasCases => game.FounderCases.Count!=0 || parked.Count!=0 || hands.Count!=0 ||
            Sleepers.key!=0 || LifeLedger.Foldrays is {Cased:true};
        internal Dictionary<int,Change>.ValueCollection ParkedCases => parked.Values;
        internal Dictionary<int,(int,int,int)>.KeyCollection CaseCarriers => hands.Keys;

        void ReleaseModel(int id)
        {
            if(!caseModels.Remove(id,out var model)) return;
            if(model.Frame) Destroy(model.Frame.gameObject);
            model.Dispose();
        }

        void RemoveCase(int id)
        {
            if(game.Crew?.Active==true) game.Crew.Get<CrewPlants>()?.Unplug(id);
            parked.Remove(id);
            ReleaseModel(id);
        }

        void ClearCases()
        {
            foreach(int id in parked.Keys) ReleaseModel(id);
            parked.Clear();
        }

        internal bool TransferReach(in Change move,in CrewFrame ship,in CrewFrame pilot,int aboard)
        {
            if(pilot.Lost) return false;
            var spot=move.spot;
            if(move.carrier!=Change.Parked)
            {
                if(!sedges.TryGetValue(move.Donor,out var old) || old.carrier!=Change.Parked)
                    return move.WithinReach(ship,pilot);
                spot=old.spot;
                if(spot.deck==KeeperCase.Spot.Bed) return old.WithinReach(ship,pilot);
            }
            if(spot.deck>=0) return !pilot.Outside && aboard==spot.deck &&
                (spot.Local.position-pilot.Feet).sqrMagnitude<25;
            return pilot.Outside && !ship.InTransfer && spot.point.Locate(ship,out var pose) &&
                (pose.position-pilot.Feet).sqrMagnitude<25;
        }

        internal bool CaseRoom(KeeperCase.Spot spot)
        {
            foreach(var other in parked.Values)
            {
                var at=other.spot;
                if(at.deck!=spot.deck || at.point.World!=spot.point.World) continue;
                double dx=at.point.East-spot.point.East,dz=at.point.North-spot.point.North;
                if(at.deck<0) dz=System.Math.IEEERemainder(dz,2*System.Math.PI*OceanWorld.RadiusOf(at.point.World));
                if(dx*dx+dz*dz<.59*.59 && Mathf.Abs(at.point.Level-spot.point.Level)<.28f) return false;
            }
            return true;
        }

        bool LocateCase(in Change plug,out Pose pose)
        {
            var spot=plug.spot;
            pose=default;
            if(spot.deck==KeeperCase.Spot.Home) return spot.point.Locate(game,out pose);
            if(spot.deck==KeeperCase.Spot.Bed)
            {
                if(world!=0 || game.InOrbit || game.Route.Active) return false;
                SedgePoint(plug.Bed,out double e,out double n);
                var offset=FreightRoute.Offset(game,e,n);
                if(offset.sqrMagnitude>100*100 || !CachedFloor(e,n,out float y,out var normal)) return false;
                var inv=Quaternion.Inverse(game.Rotation);
                pose=new Pose(inv*(new Vector3(offset.x,y-game.Local.Position.y,offset.y)+normal*KeeperCase.Half.y),
                    inv*Quaternion.FromToRotation(Vector3.up,normal));
                return true;
            }
            pose=spot.Local;
            if(spot.deck!=(game.Crew?.Visiting==true?game.Crew.Me.Aboard:Gardener))
            {
                if(game.Crew?.DeckPose(spot.deck,out var deck,out var turn)!=true) return false;
                pose=new Pose(deck+turn*pose.position,turn*pose.rotation);
            }
            return true;
        }

        void DrawCases()
        {
            foreach(var plug in parked.Values)
            {
                if(!LocateCase(plug,out var pose) || (pose.position-game.eyes.transform.position).sqrMagnitude>100*100)
                {
                    ReleaseModel(plug.caseId);
                    continue;
                }
                if(!caseModels.TryGetValue(plug.caseId,out var model))
                {
                    caseModels.Add(plug.caseId,model=new HeldTools.SedgeModel(null,this));
                    model.Show(this,plug);
                }
                model.Frame.SetPositionAndRotation(pose.position,pose.rotation);
            }
        }

        internal bool AimCase(Ray ray,float reach,out Change move)
        {
            move=default;
            if(CaseBusy(Gardener)) return false;
            foreach(var plug in parked.Values)
            {
                if(!LocateCase(plug,out var pose)) continue;
                var inv=Quaternion.Inverse(pose.rotation);
                var local=new Ray(inv*(ray.origin-pose.position),inv*ray.direction);
                if(!new Bounds(Vector3.zero,KeeperCase.Half*2).IntersectRay(local,out float d) || d>=reach) continue;
                reach=d;
                move=plug;
                move.carrier=Gardener;
                move.time=game.EcologyTime;
            }
            return move.kind==Change.Sedge;
        }
    }

    public sealed partial class Expedition
    {
        internal bool Keeping => !AtTitle && !Paused && !Lost && !Boarding;
        Change caseMove;

        bool AimKeeperCase(Ray ray)
        {
            if(Pack.Open || Pack.Held!=Inventory.Tool.None || Full || Home?.Carried!=null ||
                !weather.TryGetComponent<FloraField>(out var field) || !field.HasCases) return false;
            const float reach=2.6f;
            bool hit=Physics.Raycast(ray,out var surface,reach,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            if(!field.InHand(out var plug))
            {
                if(!field.AimCase(ray,hit?surface.distance:reach,out caseMove)) return false;
                focus=Use.Keeper;
                Prompt="E   Pick up sealed "+caseMove.Name+" case     "+KeeperCase.Status(caseMove);
                return true;
            }
            if(!hit || Vector3.Dot(surface.normal,transform.up)<.9f) return false;
            var p=surface.point;
            if(Outside)
            {
                if(surface.collider.name!="Home shell") return false;
            }
            else if(p.y is <=-.05f or >=.12f || ObservedHull.Walls.Outside(p) ||
                ObservedHull.Ramped && p.z<=ObservedHull.Aft.Sill.z+.55f) return false;
            var forward=Vector3.ProjectOnPlane(ray.direction,surface.normal);
            if(forward.sqrMagnitude<.0001f) forward=Vector3.ProjectOnPlane(eyes.transform.up,surface.normal);
            var turn=Quaternion.LookRotation(forward,surface.normal);
            var center=p+surface.normal*KeeperCase.Half.y;
            var spot=Outside ? new KeeperCase.Spot {deck=KeeperCase.Spot.Home,point=Perch.Capture(this,center,turn)} :
                new KeeperCase.Spot {deck=Crew?.Visiting==true?Crew.Me.Aboard:FreightPeer,
                    point=new Perch {East=center.x,North=center.z,Level=center.y,Pose=turn}};
            if(!spot.Valid || !field.CaseRoom(spot) ||
                Physics.CheckBox(center+surface.normal*.012f,KeeperCase.Half,turn,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
            {
                Prompt="Leave room for the case";
                return true;
            }
            caseMove=plug;
            caseMove.carrier=Change.Parked;
            caseMove.spot=spot;
            caseMove.time=EcologyTime;
            focus=Use.Keeper;
            Prompt="E   Set down sealed "+plug.Name+" case and connect power     "+KeeperCase.Status(plug);
            return true;
        }
    }
}
