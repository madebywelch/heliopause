using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using Tool=Heliopause.Inventory.Tool;
using State=Heliopause.GroundBore.State;

namespace Heliopause
{
    // One deployment per host. The pack slot keeps the folded kit and its
    // reusable string of forty rods together between deployments.
    internal sealed class GroundTripod : IDisposable
    {
        readonly Expedition game;
        internal readonly Perch Site;
        internal readonly GroundBore Bore;
        internal State Status { get; private set; }
        readonly int slot;
        internal bool Remote => slot<0;
        float remoteOil;
        internal bool InPack => slot>=0 && game.Pack.Store.Slots[slot].Item==Tool.Tripod;
        ref ItemStack Kit => ref game.Pack.Store.Slots[slot];
        internal float OilMl => Remote?remoteOil:(float)Kit.Charge;
        internal bool Connected { get; private set; }
        HomeCord cord;
        readonly List<Vector3> path=new();
        Vector3 end;
        const double StrokeKWh=GroundBore.KW*WellState.Step/3600d;
        GroundDrill model;
        float pending, open, turn, fall;
        Vector3 reach, landing;
        Matter falling;
        bool dirty=true, tilted, buried;

        bool unfolding, seating;

        internal GroundTripod(Expedition game,Perch site,bool unfolding=false,int? savedSlot=null)
        {
            this.game=game;
            slot=savedSlot??Array.FindIndex(game.Pack.Store.Slots,s=>s.Item==Tool.Tripod);
            this.unfolding=unfolding;
            Site=site;
            Bore=new GroundBore(site.World,new double3(site.East,site.Level,site.North),game.Goods);
            GroundLedger.Published+=Changed;
            ImpactField.Changed+=Changed;
        }

        [Serializable]
        internal struct Record
        {
            public bool Present, Connected;
            public int Slot;
            public Perch Site;
            public GroundBore.Record Bore;
            public State Status;
            public float Pending, Open, Fall, Oil;
            public Vector3 Landing;
            public Matter Falling;

            internal readonly bool Valid => !Present || Site.Valid && !Site.Sunk && Site.Radius>1 &&
                Slot is >=0 and <Inventory.SlotCount && Bore.Valid() && Status<=State.Blocked &&
                Pending is >=0 and <WellState.Step && Open is >=0 and <=1 && Fall is >=0 and <=.52f &&
                Landing.sqrMagnitude<16 && Falling<=Matter.Diamond && Oil is >=0 and <=ItemStack.DrillMl;
        }

        // The pack owns the oil. Only the remote display uses the gauge copy.
        internal Record Capture() => new() { Present=true, Slot=slot, Site=Site, Bore=Bore.Capture(),
            Connected=Connected, Status=Status, Pending=pending, Open=open, Fall=fall, Landing=landing,
            Falling=falling, Oil=OilMl };

        internal void Restore(in Record r)
        {
            Bore.Restore(r.Bore);
            Connected=r.Connected;
            Status=r.Status;
            pending=r.Pending;
            open=r.Open;
            fall=r.Fall;
            landing=r.Landing;
            falling=r.Falling;
            remoteOil=r.Oil;
        }

        internal bool FitRod()
        {
            if(!Bore.AddRod()) return false;
            seating=true;
            return true;
        }

        public void Dispose()
        {
            GroundLedger.Published-=Changed;
            ImpactField.Changed-=Changed;
            cord?.Dispose();
            model?.Dispose();
        }

        void Changed(int world,double east,double north,float radius)
        {
            if(world!=Site.World) return;
            if(Math.Abs(east-Site.East)<=radius+2) dirty=true;
            if(Connected && Math.Abs(east-Site.East)<=radius+HomeCable.Length) path.Clear();
        }

        float Height(Vector3 local)
        {
            var p=Site.Pose*local;
            double x=Site.East+p.x, z=Site.North+p.z;
            float top=GroundLedger.Top(x,z,OceanWorld.IntactHeight(x,z));
            return GroundLedger.Floor(x,Site.Level+.5f,z,top)-Site.Level;
        }

        void Feet()
        {
            dirty=false;
            buried=Height(Vector3.zero)>GroundKit.HeadLow;
            tilted=false;
            float slope=Mathf.Cos(GroundKit.Lean*Mathf.Deg2Rad);
            for(int i=0;i<3;i++)
            {
                float leg=0;
                for(int pass=0;pass<3;pass++)
                {
                    var foot=GroundKit.LegFoot(i,1,leg);
                    float error=foot.y-Height(foot);
                    if(Mathf.Abs(error)<.01f) break;
                    leg=Mathf.Clamp(leg+error/slope,-.25f,.25f);
                }
                var end=GroundKit.LegFoot(i,1,leg);
                tilted|=Mathf.Abs(end.y-Height(end))>.04f;
                reach[i]=leg;
            }
        }

        Vector3 Local(Perch spot) => Quaternion.Inverse(Site.Pose)*new Vector3((float)(spot.East-Site.East),spot.Level-Site.Level,
            (float)Math.IEEERemainder(spot.North-Site.North,2*Math.PI*OceanWorld.RadiusOf(Site.World)));

        internal Shipment Catch()
        {
            var manifest=Remote?game.Crew?.Pilot(0)?.Mirror:game.Manifest;
            if(manifest==null) return null;
            for(int i=0;i<manifest.Capacity;i++)
            {
                if(manifest[i] is not { Kind:FreightKind.Ore, Stage:FreightStage.Ground } box || box.Spot.World!=Site.World || box.Spot.Sunk) continue;
                var offset=Local(box.Spot)-GroundKit.BoxSpot;
                var delta=Quaternion.Inverse(box.Spot.Pose)*Site.Pose*offset;
                if(Mathf.Abs(delta.x)<.20f && Mathf.Abs(delta.z)<.11f && Mathf.Abs(delta.y)<.17f) return box;
            }
            return null;
        }

        Perch Chute()
        {
            var p=Site.Pose*GroundKit.BoxSpot;
            var target=Site;
            target.East+=p.x;
            target.North=Math.IEEERemainder(target.North+p.z,2*Math.PI*Site.Radius);
            target.Level+=Height(GroundKit.BoxSpot)+LeftCases.Stoop;
            return target;
        }

        internal bool Align(ref Perch spot)
        {
            if(spot.World!=Site.World || spot.Floored || (Local(spot)-GroundKit.BoxSpot).sqrMagnitude>.35f*.35f || Catch()!=null) return false;
            var target=Chute();
            if(!target.Valid || Mathf.Abs(target.Level-spot.Level)>.15f) return false;
            spot=target;
            return true;
        }

        internal bool UnderChute(Vector3 feet,out Perch spot)
        {
            spot=default;
            if(Site.World!=OceanWorld.World || Catch()!=null) return false;
            spot=Chute();
            return spot.Valid && spot.Locate(game,out var pose) && (pose.position-feet).magnitude<=LeftCases.Reach+.6f &&
                Mathf.Abs(spot.Level-Site.Level-GroundKit.BoxSpot.y)<.17f;
        }

        string CableFault()
        {
            if(!game.Model || game.Lost || game.Crew?.Visiting==true || !HomeField.Lying(game) || game.PilotSpeed>.3f)
                return "Land the ship first";
            if(game.Drill.Portable.Plugged || game.Home.Fed(game.FreightPeer)!=null) return "Ship port in use";
            if(!Site.Locate(game,out var pose) ||
                Vector3.Distance(pose.position+pose.rotation*GroundKit.Socket.At,game.Hull.Port.Contact)>HomeCable.Length)
                return $"Ship port beyond {HomeCable.Length} m";
            return null;
        }

        internal void Cable()
        {
            if(!Connected && CableFault() is string why) { game.CrewNotice(why); return; }
            SetConnected(!Connected);
            game.CrewNotice(Connected?"Tripod plugged into ship":"Tripod unplugged");
        }

        void SetConnected(bool connected)
        {
            Connected=connected;
            if(!Connected) Status=State.Off;
            if(game.sounds && Site.Locate(game,out var pose)) game.sounds.TripodPlug(pose,Connected);
        }

        // The guest gauge rounds to float. Only the host computes the debit.
        int RoomGrams => (int)Math.Floor((ItemStack.DrillMl-(Remote?remoteOil:Kit.Charge))*
            Pool.Density(Pool.Oil)/1000+(Remote?1e-5:1e-9));

        int PourGrams()
        {
            int can=game.Pack.CanisterSlot;
            if(can<0 || game.Pack.Held!=Tool.Canister) return 0;
            return Math.Min((int)game.Pack.Store.Slots[can].Charge,RoomGrams);
        }

        internal float PourTime { get; private set; }
        internal const float PourReach=1.45f;
        internal Vector3 Lip => model.Root.TransformPoint(GroundKit.OilLip);
        bool WithinReach => model!=null && model.Root.gameObject.activeInHierarchy &&
            Vector3.Distance(game.eyes.transform.position,Lip)<=PourReach;

        internal void StartPour()
        {
            if(PourTime>0 || !WithinReach || game.Tools.Current!=Tool.Canister || PourGrams()<=0) return;
            if(Remote)
            {
                if(!game.Crew.Get<CrewWells>().TopUp(game.Pack.CanisterSlot,Site)) game.CrewNotice("Waiting for canister");
                return;
            }
            Pour();
        }

        internal void Pour()
        {
            if(!InPack || PourGrams()<=0) return;
            int grams=Accept(ref game.Pack.Store.Slots[game.Pack.CanisterSlot]);
            Poured(grams);
            if(game.Crew is { Active:true, IsHost:true } crew) crew.Get<CrewWells>().ShowPour(crew.LocalPeer);
        }

        // Both balances commit together. The motion never holds oil across a save.
        internal int Accept(ref ItemStack can)
        {
            if(!InPack || can.Item!=Tool.Canister) return 0;
            int grams=Math.Min((int)can.Charge,RoomGrams);
            if(grams<=0) return 0;
            can.Charge-=grams;
            Kit.Charge=Math.Min(ItemStack.DrillMl,Kit.Charge+grams*1000d/Pool.Density(Pool.Oil));
            game.Pack.Store.Revision++;
            return grams;
        }

        internal void Poured(int grams)
        {
            if(WithinReach) PourTime=1;
            game.CrewNotice($"Added {grams} g of oil   {OilMl:0.0} mL in drill");
        }

        readonly Dictionary<int,float> pours=new();
        internal void Watch(int peer) => pours[peer]=Time.time+1;
        internal float Remaining(int peer) => pours.TryGetValue(peer,out float end) && end>Time.time &&
            model!=null && model.Root.gameObject.activeInHierarchy?end-Time.time:0;

        internal void Tick(float dt)
        {
            if(!Remote && Connected && CableFault()!=null)
            {
                SetConnected(false);
                game.CrewNotice("Tripod cable pulled loose");
            }
            if(Site.World!=OceanWorld.World || !(dt>0 && float.IsFinite(dt))) return;
            if(PourTime>0)
                PourTime=game.Pack.Held==Tool.Canister && game.Tools.Current==Tool.Canister && WithinReach
                    ?Mathf.Max(0,PourTime-dt):0;
            open=Mathf.MoveTowards(open,1,dt*2);
            fall=Mathf.Max(0,fall-dt);
            if(dirty) Feet();
            if(Remote || GroundLog.Guest)
            {
                if(Status==State.Feeding) turn=(turn+dt*720)%360;
                return;
            }
            if(open<1) return;
            pending+=Mathf.Min(1,dt);
            while(pending>=WellState.Step)
            {
                pending-=WellState.Step;
                var box=Catch();
                int before=box?.Filled??0;
                // The host checks the full stroke before the synchronous cut.
                // A refusal spends neither the reserved energy nor the oil.
                float kw=Connected && game.Power.ServiceBudget>=StrokeKWh?GroundBore.KW:0;
                float beforeOil=OilMl, oil=beforeOil;
                Status=Bore.Advance(GroundTool.Clock(game),kw,tilted,buried,ref oil,box);
                if(Status is State.Feeding or State.Sorting)
                {
                    game.Power.Motor(kw,WellState.Step);
                    Kit.Charge=Math.Max(0,Kit.Charge-(beforeOil-oil));
                    game.Pack.Store.Revision++;
                }
                if(box!=null && box.Filled>before)
                {
                    falling=Bore.Delivered;
                    landing=Local(box.Spot);
                    fall=.52f;
                }
            }
            if(Status==State.Feeding) turn=(turn+dt*720)%360;
        }

        internal void Draw()
        {
            if(!Site.Locate(game,out var pose) || (pose.position-game.eyes.transform.position).sqrMagnitude>220*220)
            {
                if(model!=null) model.Root.gameObject.SetActive(false);
                return;
            }
            model??=new GroundDrill(game.weather.transform);
            model.Root.gameObject.SetActive(true);
            model.Root.SetPositionAndRotation(pose.position,pose.rotation);
            bool fitted=Bore.Rods>Bore.Depth;
            model.Pose(open,Bore.Feed,turn,fitted,fitted && Bore.Depth==0,reach);
            if(unfolding && open>0)
            {
                unfolding=false;
                if(game.sounds) game.sounds.TripodHinge(pose,true);
            }
            if(seating && fitted)
            {
                seating=false;
                if(game.sounds) game.sounds.SeatRod(pose,GroundKit.HeadHeight(open,Bore.Feed));
            }
            model.Drop(game.Tools,falling,landing,1-fall/.52f);
            if(cord!=null) cord.Visible=Connected;
            if(!Connected) return;
            var deck=Vector3.zero;
            var rotation=Quaternion.identity;
            if(Remote && !game.Crew.DeckPose(0,out deck,out rotation)) { if(cord!=null) cord.Visible=false; return; }
            var port=(Remote?game.Crew.Pilot(0).Hull:game.Hull).Port;
            var way=Quaternion.Inverse(pose.rotation)*rotation*port.Facing*Vector3.forward;
            var to=model.Root.InverseTransformPoint(deck+rotation*port.Contact)+way*.205f;
            if(path.Count>0 && (end-to).sqrMagnitude<.0001f) return;
            end=to;
            cord??=new HomeCord("Tripod cable",model.Root);
            const float radius=.0225f;
            HomeCord.Route(path,GroundKit.Socket.At,GroundKit.Socket.Out,to,way,radius,.25f,Height);
            cord.Clear();
            cord.Add(path,radius);
            cord.Present();
        }

        internal enum Action { Fold, Cable, Pour, Rod }

        internal bool Aim(Ray ray,out Action action)
        {
            action=default;
            if(!Site.Locate(game,out var pose)) return false;
            var back=Quaternion.Inverse(pose.rotation);
            var local=new Ray(back*(ray.origin-pose.position),back*ray.direction);
            if(!new Bounds(new(0,.85f,0),new(.8f,1.7f,.8f)).IntersectRay(local,out float d) || d>Expedition.HandReach) return false;
            if(Physics.Raycast(ray,d,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) return false;
            var horizontal=Vector3.ProjectOnPlane(local.direction,Vector3.up);
            float axis=-Vector3.Dot(local.origin,horizontal)/Mathf.Max(.0001f,horizontal.sqrMagnitude);
            float height=local.GetPoint(Mathf.Max(d,axis)).y;
            action=game.Pack.Held==Tool.Canister?Action.Pour:height>=1.4f?Action.Cable:height<.48f?Action.Fold:Action.Rod;
            return true;
        }

        internal string Prompt(Action aim)
        {
            if(Remote && aim!=Action.Pour) return $"Host tripod     {Bore.Depth+Bore.Feed:0.00} m   {OilMl:0.0} mL oil   {Bore.Contact}     {Status}";
            int grams=aim==Action.Pour?PourGrams():0;
            string action=aim switch
            {
                Action.Pour when Remote && game.Crew.Get<CrewWells>().Dipping!=0=>"Waiting for canister",
                Action.Pour when PourTime>0=>"Pouring oil",
                Action.Pour when grams>0 && !WithinReach=>"Move closer to the oil inlet",
                Action.Pour when RoomGrams==0=>"Oil full",
                Action.Pour=>grams>0?$"E   Add {grams} g oil":"Canister empty",
                Action.Cable=>Connected?"E   Unplug power cable":CableFault()??"E   Plug into ship",
                Action.Fold=>"E   Fold tripod",
                _=>Bore.Depth==Bore.Rods && Bore.Depth<GroundBore.Reach?"E   Fit 1 m rod":"Aim low to fold"
            };
            string state=Remote?Status.ToString():Status switch
            {
                State.Off=>Connected?"Needs 31 kW":"Aim at top to plug in", State.Dry=>"Equip oil canister", State.Box=>Catch()==null?"Box under chute":"Change box",
                State.Blocked=>Bore.Trouble??"Waiting for ground", _=>Status.ToString()
            };
            return $"{action}     {Bore.Depth+Bore.Feed:0.00} m   {OilMl:0.0} mL oil   {Bore.Contact}     {state}";
        }
    }

    sealed partial class GroundTool
    {
        internal GroundTripod Tripod { get; private set; }
        Perch placement;
        GroundTripod.Action drillAction;

        internal string AimDrill(Ray ray)
        {
            if(!game.Outside || game.InOrbit || game.Pack.Open || game.Home.Carried!=null) return null;
            if(Tripod!=null)
            {
                if(Tripod.Aim(ray,out drillAction)) return Tripod.Prompt(drillAction);
                return null;
            }
            if(GroundLog.Guest || game.Pack.Held!=Tool.Tripod || !Physics.Raycast(ray,out var hit,Expedition.HandReach,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                !GroundBed.Terrain(hit.collider)) return null;
            placement=Perch.Capture(game,hit.point,Quaternion.identity);
            var forward=Vector3.ProjectOnPlane(game.Rotation*ray.direction,Vector3.up);
            placement.Pose=forward.sqrMagnitude<.001f?Quaternion.identity:Quaternion.LookRotation(-forward);
            return placement.Valid?"E   Unfold tripod":null;
        }

        internal GroundTripod.Record SaveTripod() => Tripod?.InPack==true?Tripod.Capture():default;

        internal void RestoreTripod(in GroundTripod.Record r,bool remote=false)
        {
            if(!remote || !r.Present || Tripod?.Remote!=true || !Tripod.Site.Same(r.Site))
            {
                Tripod?.Dispose();
                Tripod=null;
            }
            if(!r.Present || !remote && game.Pack.Store.Slots[r.Slot].Item!=Tool.Tripod) return;
            Tripod??=new GroundTripod(game,r.Site,savedSlot:remote?-1:r.Slot);
            Tripod.Restore(r);
        }

        internal void Deploy(Perch site,bool unfolding=false)
        {
            Tripod?.Dispose();
            Tripod=new GroundTripod(game,site,unfolding);
        }

        internal void UseDrill()
        {
            if(Tripod!=null && drillAction==GroundTripod.Action.Pour)
            {
                if(Tripod.Remote || Tripod.InPack) Tripod.StartPour();
                return;
            }
            if(GroundLog.Guest) return;
            if(Tripod==null)
            {
                if(game.Pack.Held!=Tool.Tripod || !placement.Valid) return;
                game.Pack.Stow();
                Deploy(placement,unfolding:true);
                game.CrewNotice("Tripod set down. Aim at the head to fit a rod.");
            }
            else if(!Tripod.InPack) return;
            else if(drillAction==GroundTripod.Action.Cable) Tripod.Cable();
            else if(drillAction==GroundTripod.Action.Fold)
            {
                if(game.sounds && Tripod.Site.Locate(game,out var pose)) game.sounds.TripodHinge(pose,false);
                Tripod.Dispose();
                Tripod=null;
                game.CrewNotice("Tripod folded into pack");
            }
            else if(Tripod.FitRod()) game.CrewNotice($"Rod {Tripod.Bore.Rods} fitted");
        }
    }
}
