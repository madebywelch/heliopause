using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using PumpAction=Heliopause.GroundTool.PumpAction;

namespace Heliopause
{
    // A guest can ask for an action on their own rig. The host finds the
    // deposit from the last accepted ship pose, advances the pump and sends
    // the resulting tank and drawdown together. No guest writes a quantity.
    internal sealed class CrewWells : CrewReplica
    {
        // Host records are distinct from every one-byte pilot order.
        enum Report : byte { Taken=128, Reset, Bed, Rig, Ready, Pillow, Filled, Tripod, Receipt, Pouring, Stroke }
        sealed class Rig
        {
            internal string Pilot;
            internal WellState State, Sent;
            internal float Pending;
        }
        readonly Drilling drill;
        readonly Dictionary<int,Rig> ships=new();
        readonly Dictionary<string,int> captains=new();
        // One outstanding action per guest. Replay its receipt before Ready
        // if the cable broke after the pillow was debited.
        readonly Dictionary<int,(int number,byte[] reply)> receipts=new();
        int pending;
        float waiting;

        // A guest's canister. He says which one and for how many strokes he held it.
        // The host pours into the pack he keeps for that guest and answers in grams,
        // so a request that is said twice pours once.
        const byte Dip=64, Paid=65;
        internal const int Most=10; // Strokes in one request, a second of holding.
        const float Reach=3.25f, Again=1.5f; // The arm's 2.5 m and a step on the line.
        enum Word : byte { Fine, Later, Reach, Dry, Added, Full, Moved }
        readonly Dictionary<int,(int number,byte[] reply)> settled=new();
        readonly Dictionary<int,(float left,float at)> pace=new();
        int dips=System.Environment.TickCount;
        byte[] asked;
        float again;
        Word word;
        internal int Dipping {get;private set;}
        internal bool Dry => word==Word.Dry;
        internal string Refusal => word==Word.Reach?"Step closer to the seep":word==Word.Dry?"The seep is dry":null;
        internal bool Settled(int peer,int number) => settled.TryGetValue(peer,out var last) && last.number==number;

        // A pump transfer and a dip cannot overlap. Share the pack marker so
        // an update sent before either receipt cannot undo the host's debit.
        internal int OilOrder => pending!=0 && game.Pack.Store.Reserved>=0?pending:Dipping;
        internal bool OilSettled(int peer,int number) => Settled(peer,number) ||
            receipts.TryGetValue(peer,out var receipt) && receipt.number==number;

        internal bool Awaiting => waiting>Time.unscaledTime;
        internal bool Operating => pending!=0;
        internal bool Taken {get;private set;}
        internal CrewWells(CrewSession crew,Expedition game):base(crew,game)
        {
            drill=game==null ? new Drilling() : game.Drill;
            if(!crew.IsHost) { Interrupted(); return; }
            if(game==null) drill.Open(LandingSite.Host);
            drill.Store.Availability+=ChangedBed;
            if(game!=null && game.Hull==ShipType.Turnstone) ships.Add(crew.LocalPeer,new Rig());
        }

        // A replacement line starts from a fresh Reset, even if the last
        // line broke partway through a replay.
        internal void Interrupted()
        {
            game.Cutter.RestoreTripod(default);
            drill.Store.Survey=PoolStore.Replay.Waiting;
        }

        public override void Dispose()
        {
            if(crew.IsHost) drill.Store.Availability-=ChangedBed;
            else
            {
                game.Cutter.RestoreTripod(default);
                drill.Store.Survey=PoolStore.Replay.Local;
                game.Pack.Store.Reserved=-1;
            }
        }

        void ChangedBed(Pool bed,int used)
        {
            if(bed.Seep && Strata.Regional(bed.World)) drill.Finder.Remember(bed);
            Send(BedReport(bed,used));
        }

        // The expedition keeps its first seep even if the berth was surveyed
        // elsewhere on reload. Usually both sides already know the address.
        static byte[] Reset(in Pool first)
        {
            if(!first.Seep || first.Key==Drilling.Starter(LandingSite.Host).Key) return new[]{(byte)Report.Reset};
            using var stream=new MemoryStream(9);
            using var w=new BinaryWriter(stream);
            w.Write((byte)Report.Reset);
            w.Write(first.East);
            w.Write(first.North);
            return stream.ToArray();
        }

        // Preserve the original ordinary/seep byte in every well packet.
        static void WriteBed(BinaryWriter w,in Pool bed)
        {
            w.Write((byte)bed.Kind); w.Write(bed.East); w.Write(bed.North);
            w.Write((byte)(bed.Deep?2:bed.Seep?1:0));
        }

        static Pool ReadBed(BinaryReader r)
        {
            var bed=new Pool { Kind=r.ReadByte(), East=r.ReadInt32(), North=r.ReadInt32() };
            byte type=r.ReadByte();
            if(type>2) bed.Kind=-1;
            bed.Seep=type==1;
            bed.Deep=type==2;
            return bed;
        }

        static byte[] BedReport(in Pool bed,int used)
        {
            using var stream=new MemoryStream(15);
            using var w=new BinaryWriter(stream);
            w.Write((byte)Report.Bed);
            WriteBed(w,bed);
            w.Write(used);
            return stream.ToArray();
        }

        GroundPump last;
        float lastDrop;
        bool lastShake;
        Vector3 lastLead;
        int lastSupplier;
        string lastStatus;

        void Pillow(int to=-1)
        {
            var kit=drill.Portable;
            if(to<0)
            {
                if(!kit.Set && !last.Set) return;
                if(last.Set && kit.Set && last.Site.Same(kit.Site) && last.Bed.Key==kit.Bed.Key &&
                    last.Intake==kit.Intake && last.Grams==kit.Grams && last.Plugged==kit.Plugged &&
                    last.Surface==kit.Surface && lastSupplier==supplier && lastStatus==drill.PumpStatus &&
                    lastDrop==drill.Drop && lastShake==drill.Shake && (lastLead-drill.Lead).sqrMagnitude<.01f) return;
                last=kit;
                lastSupplier=supplier;
                lastStatus=drill.PumpStatus;
                lastDrop=drill.Drop;
                lastShake=drill.Shake;
                lastLead=drill.Lead;
            }
            using var stream=new MemoryStream();
            using var w=new BinaryWriter(stream);
            w.Write((byte)Report.Pillow);
            if(kit.Set)
            {
                var site=kit.Site;
                w.Write(site.East); w.Write(site.North); w.Write(site.Level);
                w.Write(site.Pose.x); w.Write(site.Pose.y); w.Write(site.Pose.z); w.Write(site.Pose.w);
                w.Write(kit.Intake.x); w.Write(kit.Intake.y); w.Write(kit.Intake.z);
                w.Write(kit.Grams); w.Write(kit.Plugged);
                WriteBed(w,kit.Bed);
                w.Write(drill.Store.Used(kit.Bed));
                w.Write(drill.Drop); w.Write(drill.Shake);
                w.Write(drill.Lead.x); w.Write(drill.Lead.y); w.Write(drill.Lead.z);
                w.Write(kit.Surface);
                w.Write(supplier);
                w.Write(drill.PumpStatus??"");
            }
            Send(stream.ToArray(),to);
        }

        Verdict ReadPillow(BinaryReader r)
        {
            if(r.BaseStream.Length==1) { drill.Portable=default; return Verdict.Applied; }
            if(r.BaseStream.Length is <91 or >192) return Verdict.Malformed;
            var site=new Perch { East=r.ReadDouble(),North=r.ReadDouble(),Level=r.ReadSingle(),
                Pose=new Quaternion(r.ReadSingle(),r.ReadSingle(),r.ReadSingle(),r.ReadSingle()) };
            var kit=new GroundPump { Set=true,Site=site,Intake=new(r.ReadSingle(),r.ReadSingle(),r.ReadSingle()),
                Grams=r.ReadInt32(),Plugged=r.ReadBoolean(),
                Bed=ReadBed(r) };
            int used=r.ReadInt32();
            float drop=r.ReadSingle();
            bool shake=r.ReadBoolean();
            var lead=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
            kit.Surface=r.ReadBoolean();
            int ship=r.ReadInt32();
            string status=r.ReadString();
            if(r.BaseStream.Position!=r.BaseStream.Length || ship<0 || !kit.Valid || used<0 || used>kit.Bed.Stock || !(drop is >=0 and <=400) ||
                !(lead.magnitude<=HomeCable.Length+.01f)) return Verdict.Malformed;
            drill.Portable=kit;
            drill.PumpShip=ship;
            drill.PumpStatus=status;
            drill.Drop=drop;
            drill.Shake=shake;
            drill.Lead=lead;
            if(kit.Laid) drill.Store.SetUsed(kit.Bed,used);
            return Verdict.Applied;
        }

        internal void Operate(PumpAction action,Perch site,Vector3 mouth,int slot)
        {
            if(crew.IsHost || !drill.Store.SurveyReady || crew.Returning || Operating || Dipping!=0 || crew.Get<CrewHomes>().AwaitingLocker) return;
            if(action==PumpAction.Plug && Pilot(0)==null && !game.Cutter.Cable(out _))
            {
                game.CrewNotice("Park within 30 m with a free port");
                return;
            }
            if(action==PumpAction.Pack) slot=game.Pack.Store.Free(Inventory.Tool.OilPump);
            if(slot<0 || game.Pack.Store.Reserved>=0) return;
            pending=++dips;
            if(pending==0) pending=++dips;
            if(action is PumpAction.Place or PumpAction.Pack or PumpAction.Fill) game.Pack.Store.Reserved=slot;
            crew.Get<CrewGear>().Tick(0,true);
            using var stream=new MemoryStream();
            using var w=new BinaryWriter(stream);
            w.Write((byte)action);
            w.Write(pending);
            w.Write(site.East); w.Write(site.North); w.Write(site.Level);
            w.Write(site.Pose.x); w.Write(site.Pose.y); w.Write(site.Pose.z); w.Write(site.Pose.w);
            w.Write(mouth.x); w.Write(mouth.z);
            w.Write((byte)slot);
            Send(stream.ToArray(),0);
        }

        Verdict Operate(int source,PumpAction action,BinaryReader r)
        {
            if(r.BaseStream.Length!=50) return Verdict.Malformed;
            int number=r.ReadInt32();
            var site=new Perch { Radius=OceanWorld.RadiusOf(0),East=r.ReadDouble(),North=r.ReadDouble(),Level=r.ReadSingle(),
                Pose=new Quaternion(r.ReadSingle(),r.ReadSingle(),r.ReadSingle(),r.ReadSingle()) };
            var mouth=new Vector3(r.ReadSingle(),0,r.ReadSingle());
            int slot=r.ReadByte();
            if(number==0 || !site.Valid || site.Sunk || !(mouth.sqrMagnitude<=64) || slot>=Inventory.SlotCount ||
                action!=PumpAction.Pack && slot>=Inventory.BeltSize) return Verdict.Malformed;
            if(receipts.TryGetValue(source,out var receipt) && receipt.number==number)
            {
                Send(receipt.reply,source);
                return Verdict.Applied;
            }
            var gear=crew.Get<CrewGear>().For(source);
            string Apply()
            {
                if(Pilot(source) is not { Heard:true,Away:false } pilot || pilot.Aboard!=source ||
                    !pilot.Frame.Outside || pilot.Frame.Floating || pilot.Frame.Lost || pilot.Frame.InTransfer ||
                    !site.Locate(pilot.Frame,out var pose))
                    return "Stand outside beside the pump";
                if(gear.Pack==null) return "Pack unavailable";
                if(action==PumpAction.Place)
                {
                    if(gear.Held!=Inventory.Tool.OilPump || gear[slot]!=Inventory.Tool.OilPump) return "Hold the oil pump";
                    if((site.Pose*Vector3.up-Vector3.up).sqrMagnitude>.0001f ||
                        !OceanWorld.TryLand(0,site.East,site.North,out float deck,out var normal) || normal.y<.94f ||
                        Mathf.Abs(deck+LandingGear.Feet[0].y-site.Level)>.4f) return "Place the pump on level ground";
                }
                if(action==PumpAction.Fill && gear[slot]!=Inventory.Tool.Canister) return "Put a canister on your belt";
                var target=action switch
                {
                    PumpAction.Fill=>GroundPumpView.Tank,
                    PumpAction.Plug or PumpAction.Lower=>mouth,
                    _=>Vector3.zero
                };
                var eye=pilot.Frame.Feet+Vector3.up*1.6f;
                if((pose.position+pose.rotation*target-eye).sqrMagnitude>6*6) return "Move closer to the pump";
                if(game==null)
                {
                    bool connected=drill.Portable.Plugged;
                    var result=drive.Apply(drill,action,site,mouth,ref gear.Pack[slot],
                        action==PumpAction.Plug?Port(source):null,Storm(site));
                    if(!connected && drill.Portable.Plugged) supplier=source;
                    if(connected && !drill.Portable.Plugged) Disconnect();
                    return result;
                }
                if(!site.Locate(game,out _)) return "Stand outside beside the pump";
                return game.Cutter.ApplyPump(action,site,mouth,ref gear.Pack[slot]);
            }
            var prior=gear[slot];
            double before=gear[slot]==Inventory.Tool.Canister?gear.Pack[slot].Charge:0;
            string result=Apply();
            if(prior==Inventory.Tool.OilPump && gear[slot]==Inventory.Tool.None)
                crew.Get<CrewGear>().SpentTool(source);
            Pillow();
            using var stream=new MemoryStream();
            using var w=new BinaryWriter(stream);
            w.Write((byte)Report.Receipt);
            w.Write(number);
            w.Write((byte)slot);
            w.Write(gear[slot]==Inventory.Tool.Canister && gear.Pack[slot].Charge>before?(int)(gear.Pack[slot].Charge-before):0);
            w.Write((sbyte)(gear[slot]==prior?0:prior==Inventory.Tool.OilPump?-1:1));
            w.Write(result);
            receipts[source]=(number,stream.ToArray());
            Send(receipts[source].reply,source);
            return Verdict.Applied;
        }

        // A pilotless server has no battery. Like a home cable, the ship
        // owner meters the actual service bus. Allow one unpaid stroke at a
        // time and discard late replies when the cable changes hands.
        readonly GroundPumpDrive drive=new();
        int supplier,stroke,due;
        internal bool PumpAt(int ship) => drill.Portable.Plugged && supplier==ship;
        float elapsed;

        float Storm(in Perch site)
        {
            var point=OceanWorld.PointOn(0,site.Latitude,site.Longitude);
            var air=new Squall.FrontReading(0,point,(float)crew.WeatherTime,site.Level);
            return air.Hazard.Severity(air.Storm);
        }

        Vector3? Port(int peer)
        {
            if(crew.Absent(peer) || Pilot(peer) is not { Heard:true,Away:false } pilot || pilot.Aboard!=peer || pilot.Hull==null) return null;
            if(crew.Get<CrewHomes>().ShipConnected(peer)) return null;
            var f=pilot.Frame;
            if(!f.Landed || f.Afloat || f.Lost || f.InTransfer || f.Velocity.sqrMagnitude>.09f ||
                !drill.Portable.Site.Locate(f,out var pose)) return null;
            var end=Quaternion.Inverse(pose.rotation)*(pilot.Hull.Port.CableEnd-pose.position);
            return end.magnitude<=HomeCable.Length?end:null;
        }

        void Disconnect()
        {
            supplier=due=0;
            elapsed=0;
            drill.Portable.Plugged=false;
            drill.Lead=default;
            drill.Shake=false;
        }

        void PumpTick(float dt)
        {
            if(Port(supplier) is not Vector3 lead) { Disconnect(); return; }
            drill.Lead=lead;
            elapsed=Mathf.Min(2*GroundPump.Step,elapsed+dt);
            if(due!=0 || elapsed<GroundPump.Step) return;
            elapsed-=GroundPump.Step;
            if(!drive.Inspect(drill,Storm(drill.Portable.Site))) return;
            due=++stroke;
            if(due==0) due=++stroke;
            var request=new byte[5];
            request[0]=(byte)Report.Stroke;
            BinaryPrimitives.WriteInt32LittleEndian(request.AsSpan(1),due);
            Send(request,supplier);
        }

        Verdict Supply(BinaryReader r)
        {
            int number=r.ReadInt32();
            if(number==0 || Pilot(0)!=null) return Verdict.Malformed;
            bool connected=!crew.Visiting && drill.Portable.Plugged && game.Cutter.Cable(out _);
            bool paid=connected && GroundPumpDrive.Pay(game.Power,1);
            if(!paid) game.CrewNotice(connected?"Low ship power. Pump unplugged":"Pump cable pulled loose");
            var reply=new byte[6];
            reply[0]=Paid;
            BinaryPrimitives.WriteInt32LittleEndian(reply.AsSpan(1),number);
            reply[5]=(byte)(paid?1:0);
            Send(reply,0);
            return Verdict.Applied;
        }

        Verdict Settle(int source,BinaryReader r)
        {
            int number=r.ReadInt32(),paid=r.ReadByte();
            if(number==0 || paid>1 || r.BaseStream.Length!=6) return Verdict.Malformed;
            if(source!=supplier || number!=due) return Verdict.Ignored;
            due=0;
            if(paid==0 || !Port(source).HasValue) Disconnect();
            else if(drive.Inspect(drill,Storm(drill.Portable.Site)))
                drive.PaidStroke(drill,1);
            Pillow();
            return Verdict.Applied;
        }

        Verdict Receipt(BinaryReader r)
        {
            if(r.BaseStream.Length>256) return Verdict.Malformed;
            int number=r.ReadInt32(),slot=r.ReadByte(),charge=r.ReadInt32();
            int pump=r.ReadSByte();
            string notice=r.ReadString();
            if(slot>=Inventory.SlotCount || pump is <-1 or >1 || pump!=0 && charge!=0 || charge<0 || charge>ItemStack.OilCapacity ||
                r.BaseStream.Position!=r.BaseStream.Length) return Verdict.Malformed;
            if(number!=pending || pending==0) return Verdict.Ignored;
            if(charge>0 && (slot!=game.Pack.Store.Reserved || game.Pack[slot]!=Inventory.Tool.Canister ||
                game.Pack.Store.Slots[slot].Charge+charge>ItemStack.OilCapacity)) return Verdict.Malformed;
            if(pump!=0)
            {
                if(slot!=game.Pack.Store.Reserved || game.Pack[slot]!=(pump<0?Inventory.Tool.OilPump:Inventory.Tool.None))
                    return Verdict.Malformed;
                game.Pack.Store.Slots[slot]=pump<0?default:ItemStack.Of(Inventory.Tool.OilPump);
                if(pump<0 && game.Pack.Held==Inventory.Tool.OilPump) game.Pack.Stow();
                game.Pack.Store.Revision++;
            }
            pending=0;
            game.Pack.Store.Reserved=-1;
            if(charge>0)
            {
                game.Pack.Store.Slots[slot].Charge+=charge;
                game.Pack.Store.Revision++;
            }
            game.CrewNotice(notice);
            return Verdict.Applied;
        }

        internal WellState See(int peer) => peer==crew.LocalPeer ? drill.Own :
            ships.TryGetValue(peer,out var rig) ? rig.State : default;

        internal bool Request(WellOrder order)
        {
            if(Awaiting || Taken || crew.IsHost) return false;
            waiting=Time.unscaledTime+3;
            Send(new[]{(byte)order},0);
            return true;
        }

        // Zero strokes reverses the transfer at the named tripod.
        internal bool TopUp(int slot,in Perch site) => RequestOil(slot,0,site.East,site.North);
        internal bool Fill(int slot,int strokes,double east,double north) => strokes>0 && RequestOil(slot,strokes,east,north);

        bool RequestOil(int slot,int strokes,double east,double north)
        {
            if(crew.IsHost || Operating || Dipping!=0 || crew.Returning || crew.Get<CrewHomes>().Building!=0 || crew.Get<CrewHomes>().AwaitingLocker ||
                game.Goods.OilReserved(slot)) return false;
            word=Word.Fine;
            Dipping=++dips;
            if(Dipping==0) Dipping=++dips;
            using var stream=new MemoryStream(23);
            using var w=new BinaryWriter(stream);
            w.Write(Dip); w.Write(Dipping); w.Write((byte)slot); w.Write((byte)System.Math.Min(strokes,Most));
            w.Write(east); w.Write(north);
            asked=stream.ToArray();
            game.Pack.Store.Reserved=slot;
            // The pack goes ahead of the request, so the host pours into this very canister.
            crew.Get<CrewGear>().Tick(0,true);
            Ask();
            return true;
        }

        void Ask()
        {
            again=Time.unscaledTime+Again;
            Send(asked,0);
        }

        Verdict Pour(int source,BinaryReader r)
        {
            int number=r.ReadInt32(), slot=r.ReadByte(), strokes=r.ReadByte();
            double east=r.ReadDouble(), north=r.ReadDouble();
            if(number==0 || slot>=Inventory.BeltSize || strokes>Most || !double.IsFinite(east) || !double.IsFinite(north) ||
                r.BaseStream.Position!=r.BaseStream.Length) return Verdict.Malformed;
            if(!Settled(source,number))
            {
                int grams=0;
                var said=Judge(source,number,slot,strokes,east,north,ref grams);
                using var stream=new MemoryStream(10);
                using var w=new BinaryWriter(stream);
                w.Write((byte)Report.Filled); w.Write(number); w.Write(grams); w.Write((byte)said);
                settled[source]=(number,stream.ToArray());
            }
            Send(settled[source].reply,source);
            return Verdict.Applied;
        }

        Word Judge(int source,int number,int slot,int strokes,double east,double north,ref int grams)
        {
            var gear=crew.Get<CrewGear>().For(source);
            if(gear.Dipping!=number || gear.Held!=Inventory.Tool.Canister || gear[slot]!=Inventory.Tool.Canister) return Word.Later;
            if(Pilot(source) is not CrewPilot pilot) return Word.Reach;
            var f=pilot.Frame;
            if(strokes==0)
            {
                var rig=game?.Cutter.Tripod;
                if(rig?.InPack!=true || rig.Site.East!=east || rig.Site.North!=north || rig.Site.World!=f.Spot.World ||
                    !pilot.Heard || pilot.Away || !f.Outside || !f.Grounded || f.Lost) return Word.Moved;
                // Perch uses the visitor's flat ground grid. Undo CrewFrame.Stand on that deck.
                if(Pilot(pilot.Aboard) is not CrewPilot deck || !rig.Site.Locate(deck.Frame,out var pose) ||
                    !CrewCoordinates.Relative(deck.Frame,f.Spot,out var feet,out var up)) return Word.Moved;
                var eye=feet+up*Vector3.up*(f.Crouched?1.12f:1.59f);
                if(Vector3.Distance(eye,pose.position+pose.rotation*GroundKit.OilLip)>GroundTripod.PourReach+.25f) return Word.Moved;
                grams=rig.Accept(ref gear.Pack[slot]);
                if(grams==0) return Word.Full;
                ShowPour(source);
                return Word.Added;
            }
            if(!pilot.Heard || pilot.Away || !f.Outside || !f.Grounded || f.Lost) return Word.Reach;
            float x=(float)(f.Spot.East-east), z=(float)ImpactField.Wrap(f.Spot.World,f.Spot.North-north);
            var bed=drill.Vent(f.Spot.World,east,north);
            if(bed.Seep && drill.Store.Used(bed)>=bed.Stock) return Word.Dry;
            if(!(x*x+z*z<=Reach*Reach) || !Drilling.Wet(drill.Seep(f.Spot.World,east,north))) return Word.Reach;
            // No faster than a captain fills his own, whatever a guest claims to have held.
            float now=Time.unscaledTime;
            float left=pace.TryGetValue(source,out var last)?Mathf.Min(Most,last.left+(now-last.at)*10):Most;
            int due=Mathf.Min(strokes,(int)(left+.01f));
            grams=drill.Store.Fill(bed,due*Drilling.Dip,ref gear.Pack[slot]);
            pace[source]=(left-(float)grams/Drilling.Dip,now);
            return Word.Fine;
        }

        internal void ShowPour(int peer)
        {
            TellTripod();
            if(peer!=crew.LocalPeer) game.Cutter.Tripod.Watch(peer);
            Send(new[]{(byte)Report.Pouring,(byte)peer,(byte)(peer>>8)});
        }

        bool Filled(BinaryReader r)
        {
            int number=r.ReadInt32(), grams=r.ReadInt32();
            var said=(Word)r.ReadByte();
            if(grams<0 || said>Word.Moved || said==Word.Added && grams==0 || said is not (Word.Added or Word.Fine) && grams!=0) return false;
            if(number!=Dipping) return true;
            var store=game.Pack.Store;
            int slot=store.Reserved;
            if((uint)slot<(uint)store.Slots.Length && store.Slots[slot].Item==Inventory.Tool.Canister)
            {
                double after=store.Slots[slot].Charge+(said==Word.Added?-grams:grams);
                if(after<0 || after>ItemStack.OilCapacity) return false;
                store.Slots[slot].Charge=after;
                store.Revision++;
            }
            store.Reserved=-1;
            Dipping=0;
            asked=null;
            word=said;
            if(said==Word.Added) game.Cutter.Tripod?.Poured(grams);
            if(said==Word.Full) game.CrewNotice("Oil full");
            if(said==Word.Moved) game.CrewNotice("Tripod out of reach");
            return true;
        }

        internal override void Joined(int peer)
        {
            if(!crew.IsHost) return;
            // A replacement connection has no outstanding meter request.
            if(supplier!=0 && peer==supplier) Disconnect();
            // Saved beds can predate the current survey, including idle
            // drills with zero drawdown. Replay those and newly dry beds.
            Send(Reset(drill.Finder.First),peer);
            TellTripod(peer);
            foreach(var bed in drill.Finder.Known)
            {
                int used=drill.Store.Used(bed);
                if(used<bed.Stock) Send(BedReport(bed,used),peer);
            }
            foreach(var row in drill.Store.Capture())
                if(row.Grams==row.Bed.Stock) Send(BedReport(row.Bed,row.Grams),peer);
            if(Pilot(peer) is { } pilot && pilot.Hull==ShipType.Turnstone && !ships.ContainsKey(peer))
            {
                // As with home stores, returning guests are known by pilot
                // name. A second pilot cannot spend the same load.
                if(!captains.TryAdd(pilot.GuestKey,peer)) Send(new[]{(byte)Report.Taken},peer);
                else
                {
                    drill.Visitors.TryGetValue(pilot.GuestKey,out var state);
                    if(state.Running) state.Phase=Pump.Stopped;
                    ships.Add(peer,new Rig { Pilot=pilot.GuestKey, State=drill.Measured(state) });
                }
            }
            foreach(var pair in ships) Tell(pair.Key,peer);
            Pillow(peer);
            if(receipts.TryGetValue(peer,out var receipt)) Send(receipt.reply,peer);
            // History can take several frames to deliver. An empty bed list
            // is authoritative only after the last record has arrived.
            Send(new[]{(byte)Report.Ready},peer);
        }

        internal override void Left(int peer)
        {
            if(supplier!=0 && peer==supplier) Disconnect();
            receipts.Remove(peer);
            settled.Remove(peer);
            pace.Remove(peer);
            if(ships.Remove(peer,out var rig) && rig.Pilot!=null)
            {
                captains.Remove(rig.Pilot);
                drill.Visitors[rig.Pilot]=rig.State;
            }
        }

        static bool Changed(in WellState a,in WellState b) => a.Phase!=b.Phase || a.Clock!=b.Clock ||
            a.Grams!=b.Grams || a.Front!=b.Front || a.Used!=b.Used || a.Throttled!=b.Throttled || a.Returning!=b.Returning;

        CrewFrame Frame(CrewPilot pilot)
        {
            var f=pilot.Frame;
            f.Landed&=pilot.Heard && !pilot.Away && pilot.Aboard==pilot.Peer &&
                (crew.Get<CrewDamage>()?.For(pilot.Peer)?.LostGear??0)==0;
            return f;
        }

        (GroundTripod rig, int rods, bool cable, float oil, GroundBore.State state) sentTripod;

        void TellTripod(int peer=-1)
        {
            var rig=game?.Cutter.Tripod;
            if(rig?.InPack!=true) rig=null;
            // Each feed or sorting step spends oil. Idle rigs send nothing.
            var next=(rig,rig?.Bore.Rods??0,rig?.Connected??false,rig?.OilMl??0,rig?.Status??default);
            if(peer<0)
            {
                if(next==sentTripod) return;
                sentTripod=next;
            }
            using var stream=new MemoryStream();
            using var w=new BinaryWriter(stream);
            w.Write((byte)Report.Tripod);
            if(rig!=null) w.Write(JsonUtility.ToJson(rig.Capture()));
            Send(stream.ToArray(),peer);
        }

        internal override void Tick(float dt,bool publish)
        {
            if(!crew.IsHost)
            {
                if(crew.Returning) again=Time.unscaledTime+.5f;
                else if(Dipping!=0 && publish && Time.unscaledTime>=again) Ask();
                return;
            }
            if(supplier!=0) PumpTick(dt);
            if(publish) Pillow();
            if(publish && game!=null && crew.Pilots.Length>1) TellTripod();
            if(crew.Visiting && drill.Own.Running) drill.Own.Phase=Pump.Stopped;
            foreach(var pair in ships)
            {
                var rig=pair.Value;
                if(pair.Key==crew.LocalPeer || !rig.State.Running || Pilot(pair.Key) is not CrewPilot pilot) continue;
                if(pilot.Away || pilot.Aboard!=pair.Key) rig.State.Phase=Pump.Stopped;
                else drill.Run(ref rig.State,Frame(pilot),dt,ref rig.Pending,(uint)BinarySystem.Time);
                if(!rig.State.Attached) drill.Visitors[rig.Pilot]=rig.State;
            }

            // A later pump can take the last gram, or give some back.
            // Read all gauges after settling the transfers in host order.
            foreach(var pair in ships)
            {
                int peer=pair.Key;
                var rig=pair.Value;
                if(peer==crew.LocalPeer) rig.State=drill.Own=drill.Measured(drill.Own);
                else if(rig.State.Attached) drill.Visitors[rig.Pilot]=rig.State=drill.Measured(rig.State);
                if(publish && Changed(rig.State,rig.Sent))
                {
                    Tell(peer);
                    rig.Sent=rig.State;
                }
            }
        }

        void Tell(int peer,int to=-1)
        {
            Send(Encode(peer,drill.Measured(See(peer))),to);
        }

        internal static byte[] Encode(int peer,in WellState ship)
        {
            using var stream=new MemoryStream(48);
            using var w=new BinaryWriter(stream);
            w.Write((byte)Report.Rig);
            w.Write((ushort)peer);
            WriteBed(w,ship.Bed);
            w.Write((byte)ship.Kind); w.Write(ship.Grams); w.Write(ship.Used);
            w.Write(ship.Clock); w.Write(ship.Front);
            w.Write((byte)ship.Phase); w.Write(ship.Throttled); w.Write(ship.Returning);
            return stream.ToArray();
        }

        internal override Verdict Receive(int source,BinaryReader r)
        {
            if(crew.IsHost)
            {
                var command=r.ReadByte();
                if((PumpAction)command is >=PumpAction.Lower and <=PumpAction.Place) return Operate(source,(PumpAction)command,r);
                if(command==Paid) return Settle(source,r);
                if(command==Dip) return Pour(source,r);
                var order=(WellOrder)command;
                if(order>WellOrder.Return || r.BaseStream.Position!=r.BaseStream.Length) return Verdict.Malformed;
                if(!ships.TryGetValue(source,out var rig) || Pilot(source) is not CrewPilot p ||
                    p.Hull!=ShipType.Turnstone || p.Away || p.Aboard!=source) return Verdict.Ignored;
                // Only the host-accepted deck pose can put a walking owner at the controls.
                bool station=p.Frame.Seated || p.Heard && !p.Frame.Floating && !p.Frame.Lost && p.Frame.Power>0 &&
                    Drilling.AtConsole(p.Frame.Feet) && crew.Get<CrewSystems>()?.IsOn(source,"Instruments",false)==true;
                bool done=station && !p.Frame.Outside && drill.Ask(ref rig.State,Frame(p),order);
                drill.Visitors[rig.Pilot]=rig.State;
                Tell(source,source);
                return done ? Verdict.Applied : Verdict.Ignored;
            }

            if(source!=0) return Verdict.Malformed;
            switch((Report)r.ReadByte())
            {
                case Report.Stroke when r.BaseStream.Length==5: return Supply(r);
                case Report.Receipt: return Receipt(r);
                case Report.Pillow: return ReadPillow(r);
                case Report.Taken when r.BaseStream.Length==1:
                    Taken=true;
                    return Verdict.Applied;
                case Report.Reset when r.BaseStream.Length is 1 or 9:
                    var first=r.BaseStream.Length==1 ? Drilling.Starter(LandingSite.Host) :
                        new Pool { Kind=Pool.Oil, Seep=true, East=r.ReadInt32(), North=r.ReadInt32() };
                    if(first.Kind!=0 && !first.Valid) return Verdict.Malformed;
                    drill.Finder.First=first;
                    drill.Store.Restore(null);
                    drill.Store.Survey=PoolStore.Replay.Receiving;
                    return Verdict.Applied;
                case Report.Ready when r.BaseStream.Length==1 && drill.Store.Survey==PoolStore.Replay.Receiving:
                    pending=0;
                    if(Dipping==0 && !crew.Get<CrewHomes>().AwaitingLocker) game.Pack.Store.Reserved=-1;
                    drill.Store.Survey=PoolStore.Replay.Complete;
                    return Verdict.Applied;
                case Report.Bed when r.BaseStream.Length==15:
                    var bed=ReadBed(r);
                    int used=r.ReadInt32();
                    if(!bed.Valid || used<0 || used>bed.Stock) return Verdict.Malformed;
                    if(drill.Store.Survey==PoolStore.Replay.Receiving) drill.Finder.Remember(bed);
                    drill.Store.SetUsed(bed,used);
                    return Verdict.Applied;
                case Report.Pouring when r.BaseStream.Length==3:
                    int pouring=r.ReadUInt16();
                    if(pouring!=crew.LocalPeer) game.Cutter.Tripod?.Watch(pouring);
                    return Verdict.Applied;
                case Report.Tripod:
                    GroundTripod.Record tripod=default;
                    if(r.BaseStream.Length>1)
                    {
                        try { tripod=JsonUtility.FromJson<GroundTripod.Record>(r.ReadString()); }
                        catch(System.ArgumentException) { return Verdict.Malformed; }
                        if(!tripod.Present || !tripod.Valid || r.BaseStream.Position!=r.BaseStream.Length) return Verdict.Malformed;
                    }
                    game.Cutter.RestoreTripod(tripod,true);
                    return Verdict.Applied;
                case Report.Filled when r.BaseStream.Length==10:
                    return Filled(r) ? Verdict.Applied : Verdict.Malformed;
                case Report.Rig: break;
                default: return Verdict.Malformed;
            }
            int owner=r.ReadUInt16();
            var state=new WellState
            {
                Bed=ReadBed(r),
                Kind=r.ReadByte(), Grams=r.ReadInt32(), Used=r.ReadInt32(),
                Clock=r.ReadSingle(), Front=r.ReadSingle(),
                Phase=(Pump)r.ReadByte(), Throttled=r.ReadBoolean(), Returning=r.ReadBoolean()
            };
            if(!state.Valid || r.BaseStream.Position!=r.BaseStream.Length) return Verdict.Malformed;
            if(Pilot(owner)?.Hull!=ShipType.Turnstone) return Verdict.Ignored;
            if(state.Attached) drill.Store.SetUsed(state.Bed,state.Used);
            if(owner==crew.LocalPeer) { waiting=0; drill.Own=state; }
            else
            {
                if(!ships.TryGetValue(owner,out var rig)) ships.Add(owner,rig=new Rig());
                rig.State=state;
            }
            return Verdict.Applied;
        }
    }
}
