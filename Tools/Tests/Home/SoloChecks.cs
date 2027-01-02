using System;
using System.IO;
using System.Linq;
using Tool=Heliopause.Inventory.Tool;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // One robot on a charger beside the pairs of every older save.
    public static partial class HomeChecks
    {
        static void Solos() => All(PairBytes,MixedYard,SoloQueue,SoloBarred,SoloSpoiled,SoloFile,SoloWire,SoloGrows,SoloPrice,SoloPad);

        static readonly ushort SoloFace=K(0,0,2,HomeShape.South), PairFace=K(0,1,2,HomeShape.South);

        // The bay of one robot is number 1, a pair has number 2 and half a pad.
        static HomeLedger SoloYard(out HomeSite site,bool pair)
        {
            var ledger=Room(new Hill(),out var yard,1,1,1200,0);
            site=yard;
            void Bay(ushort id,float x,byte state)
            {
                var bay=new HomeFitting { Id=id, Kind=HomeKind.Charger, Mount=HomeMount.Ground, State=state };
                bay.Set(new Vector3(x,0,-7),0);
                yard.Fittings.Add(id,bay);
                yard.Crews[id]=new RobotCrew(id,bay.Solo);
            }
            Bay(1,0,HomeFitting.OneBay);
            site.Crews[1].Units[0].Charge=.93651f;
            if(!pair) return ledger;
            Bay(2,8,0);
            var bed=new HomeFitting { Id=3, Kind=HomeKind.Pad, Mount=HomeMount.Ground };
            bed.Set(new Vector3(20,0,0),0);
            site.Fittings.Add(3,bed);
            site.Pads[3]=new PadWork { Laid=7, Seams=1, Sided=true };
            var crew=site.Crews[2];
            crew.Pad=3;
            (crew.Units[0].Charge,crew.Units[1].Charge)=(.71234f,.86133f);
            var u=crew.Units[1];
            u.Begin(RobotTask.Plate);
            (u.Half,u.Order,u.Laden,u.Leg)=(1,2,true,2);
            return ledger;
        }
        static HomeRefusal Send(HomeLedger ledger,HomeSite site,ushort key) => ledger.Commit(new HomeEdit { Action=HomeAction.Frame, Site=site.Id, Revision=site.Revision,
            Key=key, Found=site.Parts[key].Kind, FoundState=site.Parts[key].State },new BuilderYard(),out _);
        static int SchemaOf(HomeRecord homes) => new JourneyRecord { Version=JourneyRecord.Schema, Homes=homes }.SchemaForOrders();
        static HomeRecord Saved(HomeRecord record) => JsonUtility.FromJson<HomeRecord>(JsonUtility.ToJson(record));

        static void PairBytes()
        {
            // Build 0159 wrote these 51 bytes for a parked pair (work/firstcrew160, base.log).
            var site=new HomeSite { Id=1 };
            var crew=site.Crews[1]=new RobotCrew(1);
            (crew.Units[0].Charge,crew.Units[1].Charge)=(.93651f,.86133f);
            using var sha=SHA256.Create();
            var bytes=RobotCode.Write(site);
            string hash=BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();
            Check(bytes.Length==51 && hash=="b130ff34d63105560016a77eaf2163195d3056816024c5634dcdd11a575b7fc7","a pair has the same bytes as in build 0159");

            var ledger=SoloYard(out site,true);
            site.Fittings.Remove(1);
            site.Crews.Remove(1);
            using var old=new MemoryStream();
            using var w=new BinaryWriter(old);
            var pad=new byte[PadWork.Bytes];
            site.Pads[3].Write(pad,3);
            w.Write((byte)1); w.Write((byte)1); w.Write(pad); w.Write((byte)1);
            w.Write((ushort)2); w.Write((ushort)3); w.Write(RobotCrew.None);
            foreach(var u in site.Crews[2].Units) u.Write(w);
            var record=Saved(HomeRecord.Capture(ledger,0));
            Check(old.ToArray().SequenceEqual(Convert.FromBase64String(record.Sites[0].Works)) && SchemaOf(record)==14 && !record.Sites[0].Chargers[0].Single,
                "a working pair with its pad is still schema 14, byte for byte");
            record.Sites[0].Chargers=null;
            Check(HomeRecord.Read(record.Sites[0],0,out var back) && back.Crews[2].Units[1].Laden && back.Pads[3].Laid==7 && SchemaOf(record)==14,
                "and a yard of pairs without a battery record still loads");
        }

        static void MixedYard()
        {
            var ledger=SoloYard(out var site,true);
            Quiet(Send(ledger,site,SoloFace)==HomeRefusal.None,"the solo takes a frame");
            var one=site.Crews[1].Units[0];
            one.Laden=true;
            var record=Saved(HomeRecord.Capture(ledger,0));
            Check(SchemaOf(record)==17,"a solo beside a pair needs schema 17");
            var restored=new HomeLedger();
            HomeRecord.Restore(record,restored,0,new BuilderYard());
            Quiet(restored.Unread.Count==0,"the mixed yard is read");
            var yard=restored.Sites.Single();
            var solo=yard.Crews[1].Units;
            var pair=yard.Crews[2].Units;
            Check(solo.Length==1 && solo[0].Laden && solo[0].Frame.Key==SoloFace && solo[0].Charge==one.Charge &&
                pair.Length==2 && pair[0].Charge==.71234f && pair[1].Charge==.86133f && pair[1].Laden && pair[1].Order==2 && pair[1].Leg==2 &&
                yard.Crews[2].Pad==3 && yard.Pads[3].Laid==7 && yard.Pads[3].Seams==1 && yard.Stock==site.Stock && restored.Stock(0)==ledger.Stock(0) &&
                yard.StandingKg==site.StandingKg,"charges, loads, plates and stock of a solo and a pair come back");
            Check(JsonUtility.ToJson(HomeRecord.Capture(restored,0).Sites[0].Works)==JsonUtility.ToJson(record.Sites[0].Works) &&
                HomeRecord.Capture(restored,0).Sites[0].Works==record.Sites[0].Works,"and the next save has the same robots");
        }

        static void SoloQueue()
        {
            var ledger=SoloYard(out var site,false);
            int stock=ledger.Stock(0);
            Quiet(Send(ledger,site,SoloFace)==HomeRefusal.None && Send(ledger,site,PairFace)==HomeRefusal.None,"one order and one that waits");
            Check(site.Queued?.Key==PairFace && ledger.Stock(0)==stock-60 && SchemaOf(HomeRecord.Capture(ledger,0))==17,"a solo keeps one paid order waiting");
            var restored=new HomeLedger();
            HomeRecord.Restore(Saved(HomeRecord.Capture(ledger,0)),restored,0,new BuilderYard());
            var yard=restored.Sites.Single();
            Check(yard.Crews[1].Solo && yard.WorkingOn(SoloFace)==yard.Crews[1].Units[0] && yard.Queued?.Key==PairFace && restored.Stock(0)==stock-60,"and Continue has both");

            var door=site.Parts.Values.Single(p=>p.Kind==HomeKind.Door).Key;
            site.Waiting(out int due);
            Check(Send(ledger,site,door)==HomeRefusal.None && Send(ledger,site,door)==HomeRefusal.Busy &&
                ledger.Stock(0)==stock-100,"a third face is paid once");
            var world=new BuilderYard();
            var resume=new HomeLedger();
            HomeRecord.Restore(Saved(HomeRecord.Capture(ledger,0)),resume,0,world);
            var back=resume.Sites.Single();
            back.Waiting(out int left);
            Check(back.Reserved(door) && left==due-40 && resume.Stock(0)==stock-100,"Continue counts both paid faces");

            var guest=new HomeSite { Id=site.Id };
            Check(HomeCode.Panels(guest,HomeCode.Panels(site)) && HomeCode.Fittings(guest,HomeCode.Fittings(site)) &&
                RobotCode.Read(guest,RobotCode.Write(site)) && guest.Queued?.Key==PairFace && guest.Reserved(door),
                "a joining crew sees both waiting frames");
            HomeRefusal Cancel() => ledger.Commit(new HomeEdit { Action=HomeAction.Frame, Site=site.Id, Revision=site.Revision,
                Key=door, Found=site.Parts[door].Kind, FoundState=site.Parts[door].State, State=1 },world,out _);
            Check(Cancel()==HomeRefusal.None && Cancel()==HomeRefusal.Changed && ledger.Stock(0)==stock-60 &&
                site.Queued?.Key==PairFace && !site.Reserved(door),"only the recalled door comes back, once");
            var pack=new ItemStore(ItemStore.Pack);
            pack.Put(Inventory.Tool.Steel,10,-1,Inventory.BeltSize);
            HomeRefusal Ours(byte recall) => ledger.Commit(new HomeEdit { Action=HomeAction.Frame, Site=site.Id, Revision=site.Revision,
                Key=door, Found=site.Parts[door].Kind, FoundState=site.Parts[door].State, State=recall },world,out _,pack);
            Check(Ours(0)==HomeRefusal.None && site.OrderIndex(door)==1 && ledger.Stock(0)==stock-90 && pack.Empty,"a door behind another order takes 30 blocks and ten steel");
            Check(Ours(1)==HomeRefusal.None && Ours(1)==HomeRefusal.Changed && ledger.Stock(0)==stock-60 && pack.Holds(Inventory.Tool.Steel)==10 &&
                site.Queued?.Key==PairFace,"and gives back just those, once");

            var robot=back.Crews[1].Units[0];
            int standing=back.StandingKg;
            foreach(var key in new[]{SoloFace,PairFace,door})
            {
                Quiet(back.WorkingOn(key)==robot,"the next paid face goes to the same builder");
                var frame=robot.Frame;
                robot.Begin(RobotTask.Parked);
                resume.FinishFrame(back,frame);
                HomeLedger.Claim(back,world);
            }
            Check(back.Orders.Count==0 && back.StandingKg==standing+100 && resume.Stock(0)==stock-100,
                "three frames close in order without another payment");
        }

        // A wall built after the order closes the way to the first waiting face.
        static void SoloBarred()
        {
            var ledger=SoloYard(out var site,false);
            var world=new BuilderYard();
            var door=site.Parts.Values.Single(p=>p.Kind==HomeKind.Door).Key;
            int stock=ledger.Stock(0), standing=site.StandingKg;
            foreach(var key in new[]{SoloFace,PairFace,door}) Quiet(Send(ledger,site,key)==HomeRefusal.None,"three paid faces");
            var robot=site.Crews[1].Units[0];
            void Finish()
            {
                var frame=robot.Frame;
                robot.Begin(RobotTask.Parked);
                ledger.FinishFrame(site,frame);
            }
            world.Walled=PairFace;
            HomeLedger.Claim(site,world);
            Quiet(site.Barred.Count==0,"a busy builder bars no face");
            Finish();
            HomeLedger.Claim(site,world);
            HomeLedger.Claim(site,world);
            Check(site.WorkingOn(door)==robot && site.Orders.Count==1 && site.Queued?.Key==PairFace &&
                site.Barred[PairFace]==HomeRefusal.Lane && ledger.Stock(0)==stock-100,"a barred face lets the next one go first and says why");
            HomeLedger.Claim(site,world);
            Check(site.Barred[PairFace]==HomeRefusal.Lane && site.Delay==HomeRefusal.Busy,"it still says why while the builder is away");
            var guest=new HomeLedger();
            HomeRecord.Restore(Saved(HomeRecord.Capture(ledger,0)),guest,0,new BuilderYard());
            var far=guest.Sites.Single();
            bool Hear(byte[] packet)
            {
                using var r=new BinaryReader(new MemoryStream(packet));
                r.ReadByte();
                return CrewHomes.Await(guest,r);
            }
            var waits=CrewHomes.Waits(site);
            far.Delay=HomeRefusal.None;
            Check(far.Barred.Count==0 && Hear(waits) && far.Barred.Count==1 && far.Barred[PairFace]==HomeRefusal.Lane && far.Delay==HomeRefusal.Busy,
                "a guest reads the same reasons on the same frames");
            waits[^1]=byte.MaxValue;
            Quiet(!Hear(waits) && far.Barred[PairFace]==HomeRefusal.Lane,"an unknown reason is turned down and changes nothing");
            Finish();
            HomeLedger.Claim(site,world);
            Quiet(robot.Task==RobotTask.Parked && site.Rest>0,"with no way to any face the builder stays and the search rests");
            world.Walled=null;
            HomeLedger.Claim(site,world);
            Quiet(site.WorkingOn(PairFace)==robot && site.Orders.Count==0 && site.Barred.Count==0,"an open way brings the builder");
            Finish();
            Check(site.StandingKg==standing+100 && ledger.Stock(0)==stock-100,"all three stand and were paid once");
        }

        static void SoloSpoiled()
        {
            var ledger=SoloYard(out _,true);
            string json=JsonUtility.ToJson(HomeRecord.Capture(ledger,0));
            void Spoil(string what,Func<HomeRecord.SiteRecord,HomeRecord.SiteRecord> with)
            {
                var record=JsonUtility.FromJson<HomeRecord>(json);
                record.Sites[0]=with(record.Sites[0]);
                Quiet(!HomeRecord.Read(record.Sites[0],0,out _),what+" is turned down");
                Quiet(SchemaOf(record)==-1,what+" is never written as a flight");
                var kept=new HomeLedger();
                HomeRecord.Restore(record,kept,0,new BuilderYard());
                Quiet(kept.Sites.Count==0 && JsonUtility.ToJson(HomeRecord.Capture(kept,0).Sites[0])==JsonUtility.ToJson(record.Sites[0]),what+" stays as it was");
            }
            void Batteries(string what,Func<HomeRecord.ChargerRecord[],HomeRecord.ChargerRecord[]> with) =>
                Spoil(what,s=> { s.Chargers=with(s.Chargers); return s; });
            void Battery(string what,int at,Func<HomeRecord.ChargerRecord,HomeRecord.ChargerRecord> with) =>
                Batteries(what,b=> { b[at]=with(b[at]); return b; });
            Batteries("no batteries",_=>null);
            for(int at=0;at<2;at++)
            {
                int i=at;
                string who=i==0?"solo":"pair";
                Batteries($"the battery of the {who} twice",b=>new[]{b[i],b[i]});
                Batteries($"the battery of the {who} alone",b=>new[]{b[i]});
                Batteries($"the battery of the {who} once more",b=>new[]{b[0],b[1],b[i]});
                Battery($"a {who} battery for nobody",i,b=> { b.Id=9; return b; });
                Battery($"a {who} battery with a wrapped number",i,b=> { b.Id+=1<<16; return b; });
                Battery($"another charge of the {who}",i,b=> { b.Left-=.1f; return b; });
                Battery($"another second charge of the {who}",i,b=> { b.Right+=.1f; return b; });
                Battery($"no number as a charge of the {who}",i,b=> { b.Left=float.NaN; return b; });
                Battery($"the wrong count on the battery of the {who}",i,b=> { b.Single=!b.Single; return b; });
                Spoil($"the wrong count on the bay of the {who}",s=>
                {
                    var f=Convert.FromBase64String(s.Fittings);
                    f[i*HomeCode.FittingBytes+3]^=HomeFitting.OneBay;
                    s.Fittings=Convert.ToBase64String(f);
                    return s;
                });
                Spoil($"no bay for the {who}",s=>
                {
                    var f=Convert.FromBase64String(s.Fittings).ToList();
                    f.RemoveRange(i*HomeCode.FittingBytes,HomeCode.FittingBytes);
                    s.Fittings=Convert.ToBase64String(f.ToArray());
                    return s;
                });
            }
            Check(true,"a battery that is missing, doubled or of another charger spoils nothing but its own load");
            int length=Convert.FromBase64String(JsonUtility.FromJson<HomeRecord>(json).Sites[0].Works).Length;
            for(int n=0;n<=length+1;n++)
            {
                if(n==length) continue;
                int size=n;
                Spoil($"{n} of {length} bytes",s=> { var b=Convert.FromBase64String(s.Works); Array.Resize(ref b,size); s.Works=Convert.ToBase64String(b); return s; });
            }
            Check(true,$"all {length} short records and a long one are turned down whole");
        }

        static JourneyRecord FlightWith(HomeRecord homes) => new() { Version=JourneyRecord.Schema, Seed=7, Ship=ShipType.Dray.Id, Credits=640, Target=1, Epoch=5000, Weather=6000, Charge=900, Integrity=88, Pressure=94, Suit=600, Oxygen=90,
            Port=new Mooring { World=1, East=40, North=-90, Deck=6, Pose=Quaternion.identity }, Cargo=Array.Empty<Shipment>(), Strikes=Array.Empty<HullDamage.StrikeRecord>(),
            Pack=(ItemStack[])new Inventory().Store.Slots.Clone(), Homes=homes };

        static JourneyRecord Reopen(HomeRecord homes,string root,int legacyVersion)
        {
            var data=FlightWith(homes);
            data.Pack[1]=ItemStack.Of(Tool.Monocular);
            data.Pack[2]=ItemStack.Of(Tool.Detector);
            data.Pack[3]=ItemStack.Of(Tool.Builder);
            data.Pack[6]=ItemStack.Of(Tool.Mover);
            Quiet(new JourneyStore(root).Write(data),"write a home with four loose tools");
            var old=new JourneyStore(root).Latest;
            Check(old?.Version==legacyVersion && old.Pack.SequenceEqual(data.Pack),
                $"a home with loose tools reopens as schema {legacyVersion}");
            var current=FlightWith(homes);
            Quiet(new JourneyStore(root).Write(current),"write the same home with a multi-tool");
            var loaded=new JourneyStore(root).Latest;
            Check(loaded is { Version:JourneyRecord.Grips } && loaded.Pack[6].Item==Tool.Grip,
                "the multi-tool raises the home save to schema 24 and reopens on key 7");
            return loaded;
        }

        static void SoloFile()
        {
            var dir=Directory.CreateDirectory(Path.Combine(Application.temporaryCachePath,Guid.NewGuid().ToString("N")));
            try
            {
                var ledger=SoloYard(out _,true);
                var homes=HomeRecord.Capture(ledger,0);
                var loaded=Reopen(homes,dir.FullName,17);
                Check(loaded.Homes.Sites[0].Works==homes.Sites[0].Works,"a flight with a solo keeps its work");
                loaded.Homes.Sites[0].Chargers[1].Id=1;
                string file=Path.Combine(dir.FullName,"Journey.sav");
                var payload=Encoding.UTF8.GetBytes(JsonUtility.ToJson(loaded));
                using(var sha=SHA256.Create()) File.WriteAllBytes(file,payload.Concat(sha.ComputeHash(payload)).ToArray());
                var before=File.ReadAllBytes(file);
                var store=new JourneyStore(dir.FullName);
                Check(store.Latest==null && !store.Recovered && store.Problem=="Invalid queued work","a flight with a doubled battery is not opened, nor an older one in its place");
                Check(!store.Write(loaded) && File.ReadAllBytes(file).SequenceEqual(before),"and nothing is written over it");
            }
            finally { dir.Delete(true); }
        }

        static void SoloWire()
        {
            var ledger=SoloYard(out var site,true);
            var guest=new HomeLedger();
            HomeRecord.Restore(Saved(HomeRecord.Capture(ledger,0)),guest,0,new BuilderYard());
            var far=guest.Sites.Single();
            bool Hear(RobotCrew crew)
            {
                using var r=new BinaryReader(new MemoryStream(CrewHomes.Robots(site,crew)));
                r.ReadByte();
                return CrewHomes.Hears(guest,r);
            }
            site.Crews[1].Units[0].Charge=.5f;
            site.Crews[2].Units[1].Charge=.25f;
            Check(Hear(site.Crews[1]) && Hear(site.Crews[2]) && Hear(site.Crews[1]) && far.Crews[1].Units.Length==1 && far.Crews[2].Units.Length==2 &&
                Mathf.Abs(far.Crews[1].Units[0].Charge-.5f)<.003f && Mathf.Abs(far.Crews[2].Units[1].Charge-.25f)<.003f,"a guest hears of a solo and of a pair");
            Check(Hear(new RobotCrew(2,true)) && !Hear(new RobotCrew(1)) && far.Crews[1].Units.Length==1 && far.Crews[2].Units.Length==2,
                "and ignores a late solo update and rejects two for a solo");
        }

        // One dock becomes two while a guest looks on, through the real receiver.
        static void SoloGrows()
        {
            var game=new GameObject("Guest").AddComponent<Expedition>();
            game.weather=TestHull();
            using var home=new HomeField(game);
            typeof(Expedition).GetProperty("Home",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Public).SetValue(game,home);
            var saved=OceanWorld.FloorProbe;
            try
            {
                OceanWorld.FloorProbe=(double east,double north,out float y)=>{ y=20; return true; };
                Crowded(game,home);
                home.Ledger.Clear();
                RetiredFittings(game,home);
                home.Ledger.Clear();
                LargeHome(game,home);
                home.Ledger.Clear();
                TwoChargers(game,home);
                home.Ledger.Clear();
                foreach(var (pair,waits) in new[]{(false,false),(false,true),(true,false)}) Grow(game,home,pair,waits);
            }
            finally
            {
                OceanWorld.FloorProbe=saved;
                Object.DestroyImmediate(game.weather.gameObject);
                Object.DestroyImmediate(game.gameObject);
                home.ClearTestRoot();
            }
        }

        static void RetiredFittings(Expedition game,HomeField home)
        {
            var hill=new Hill();
            var ledger=Started(hill,out var site,500);
            site.Fittings[3]=new HomeFitting { Id=3, Kind=(HomeKind)65, Mount=HomeMount.Ground };
            var dir=Directory.CreateDirectory(Path.Combine(Application.temporaryCachePath,Guid.NewGuid().ToString("N")));
            try
            {
                var store=new JourneyStore(dir.FullName);
                Quiet(store.Write(FlightWith(HomeRecord.Capture(ledger,0))),"write a flight without retired parts");
                var old=new JourneyStore(dir.FullName).Latest;
                Check(old.Homes.Stock==ledger.Stock(0) && !(old.Stores?.Length>0),"older home gets no refund");
                site.Fittings[1]=new HomeFitting { Id=1, Kind=(HomeKind)63, State=HomeFitting.On, Mount=HomeMount.Ground };
                site.Fittings[2]=new HomeFitting { Id=2, Kind=(HomeKind)64, Mount=HomeMount.Ground };
                var data=old;
                data.Homes=HomeRecord.Capture(ledger,0);
                // Keep the version of the original flight when adding the old fittings.
                var payload=Encoding.UTF8.GetBytes(JsonUtility.ToJson(data));
                using(var sha=SHA256.Create()) File.WriteAllBytes(Path.Combine(dir.FullName,"Journey.sav"),payload.Concat(sha.ComputeHash(payload)).ToArray());
                for(int pass=0;pass<2;pass++)
                {
                    var disk=new JourneyStore(dir.FullName);
                    var loaded=disk.Latest;
                    var ship=new ItemStore(ItemStore.Ship);
                    Quiet(loaded!=null && !disk.Recovered,"open original flight: "+disk.Problem);
                    Check(loaded.Homes.Stock==ledger.Stock(0)+3 && ship.Load(loaded.Stores) &&
                        ship.Holds(Stuff.Item(Substance.Steel))==2 && ship.Holds(Stuff.Item(Substance.Glass))==1,"Continue refunds both fittings exactly once");
                    var host=new HomeLedger();
                    HomeRecord.Restore(loaded.Homes,host,0,hill);
                    var back=host.Sites.Single();
                    using var guest=new CrewHomes(new CrewSession(game),game);
                    using var packet=new BinaryReader(new MemoryStream(CrewHomes.Encode(back,default,null,null,true)));
                    Quiet(guest.Receive(0,packet)==Verdict.Applied,"guest joins after fitting refund");
                    foreach(var yard in new[]{back,home.Ledger.Sites.Single()})
                        Check(yard.Fittings.Count==1 && yard.Fittings[3].Kind==HomeKind.Greenhouse && yard.Stock==site.Stock,"host and guest keep only greenhouse 65");
                    loaded.Homes=HomeRecord.Capture(host,0);
                    Quiet(disk.Write(loaded),"save the cleared home");
                }
                data.Stores=Enumerable.Repeat(ItemStack.Of(Tool.Monocular),ItemStore.Ship).ToArray();
                data.RetireFoldrayFittings();
                Check(data.Homes.Stock==ledger.Stock(0)+6 && data.Stores.All(s=>s.Item==Tool.Monocular),"full ship receives all six kilograms in stock");
            }
            finally { dir.Delete(true); }
        }

        static void LargeHome(Expedition game,HomeField home)
        {
            var hill=new Hill();
            var ledger=Started(hill,out var site);
            for(int i=0;i<HomeShape.Parts;i++)
            {
                ushort key=HomeShape.Key(i%31,i/31%31,2+i/(31*31),0);
                site.Parts[key]=new HomePart(key,HomeKind.Deck);
            }
            for(ushort id=1;id<=HomeShape.Fittings;id++)
            {
                int i=id-1;
                var at=HomeShape.Centre(HomeShape.Key(i%31,i/31%31,2+i/(31*31),0));
                if(id==129)
                {
                    Check(Fit(ledger,hill,site,HomeKind.Lamp,at)==HomeRefusal.None && site.Fittings.ContainsKey(id),"place lamp 129");
                    continue;
                }
                var lamp=new HomeFitting { Id=id, Kind=HomeKind.Lamp, State=HomeFitting.On, Mount=HomeMount.Floor };
                lamp.Set(at,0);
                site.Fittings.Add(id,lamp);
            }
            Quiet(Fit(ledger,hill,site,HomeKind.Lamp,Vector3.zero)==HomeRefusal.FittingsFull,"full fitting rack refuses a new lamp");
            var saved=Saved(HomeRecord.Capture(ledger,0));
            var dir=Directory.CreateDirectory(Path.Combine(Application.temporaryCachePath,Guid.NewGuid().ToString("N")));
            try
            {
                saved=Reopen(saved,dir.FullName,JourneyRecord.LargeHomes).Homes;
            }
            finally { dir.Delete(true); }
            var resume=new HomeLedger();
            HomeRecord.Restore(saved,resume,0,hill);
            var back=resume.Sites.Single();
            using var guest=new CrewHomes(new CrewSession(game),game);
            var bytes=CrewHomes.Encode(back,default,null,null,true);
            using var packet=new BinaryReader(new MemoryStream(bytes));
            Quiet(guest.Receive(0,packet)==Verdict.Applied,"guest joins the large home");
            foreach(var s in new[]{back,home.Ledger.Sites.Single()})
                Quiet(s.Parts.Count==HomeShape.Parts && s.Fittings.Count==HomeShape.Fittings && s.Fittings[129].Kind==HomeKind.Lamp,"large home survives Continue and join");
            Debug.Log($"HOME large join {bytes.Length} bytes, home JSON {Encoding.UTF8.GetByteCount(JsonUtility.ToJson(saved))} bytes");
        }

        static void TwoChargers(Expedition game,HomeField home)
        {
            var ledger=SoloYard(out var site,false);
            var bay=site.Fittings[1];
            bay.Id=2;
            bay.Set(new Vector3(8,0,-7),0);
            site.Fittings.Add(2,bay);
            site.Crews.Add(2,new RobotCrew(2,true));
            var door=site.Parts.Values.Single(p=>p.Kind==HomeKind.Door).Key;
            int stock=ledger.Stock(0), standing=site.StandingKg;
            foreach(var key in new[]{SoloFace,PairFace,door})
                Quiet(Send(ledger,site,key)==HomeRefusal.None,"two chargers accept three orders");
            Quiet(Send(ledger,site,door)==HomeRefusal.Busy && ledger.Stock(0)==stock-100,"the waiting door is paid once");

            var saved=Saved(HomeRecord.Capture(ledger,0));
            var bytes=RobotCode.Write(site);
            var last=site.Crews[2].Write();
            var partial=bytes[..^last.Length];
            site.Crews.Clear();
            site.Orders.Clear();
            Quiet(!RobotCode.Read(site,partial) && !RobotCode.Read(site,partial.Concat(last).Concat(last).ToArray()) &&
                site.Crews.Count==0 && !site.Queued.HasValue,"missing or doubled crews install no orders");
            var world=new BuilderYard();
            var resume=new HomeLedger();
            Quiet(SchemaOf(saved)==17,"both batteries validate");
            HomeRecord.Restore(saved,resume,0,world);
            var back=resume.Sites.Single();
            using var guest=new CrewHomes(new CrewSession(game),game);
            using var packet=new BinaryReader(new MemoryStream(CrewHomes.Encode(back,default,null,null,true)));
            Quiet(guest.Receive(0,packet)==Verdict.Applied,"a guest rejoins after Continue");
            foreach(var yard in new[]{back,home.Ledger.Sites.Single()})
                Quiet(yard.WorkingOn(SoloFace)==yard.Crews[1].Units[0] && yard.WorkingOn(PairFace)==yard.Crews[2].Units[0] &&
                    yard.Queued?.Key==door,"two active builders and a waiting door");
            foreach(var key in new[]{PairFace,SoloFace,door})
            {
                var robot=back.WorkingOn(key);
                var frame=robot.Frame;
                robot.Begin(RobotTask.Parked);
                resume.FinishFrame(back,frame);
                HomeLedger.Claim(back,world);
            }
            Check(back.Orders.Count==0 && back.StandingKg==standing+100 && resume.Stock(0)==stock-100,
                "two solo chargers finish three frames for one payment each");
        }

        static void Grow(Expedition game,HomeField home,bool pair,bool waits)
        {
            string yard=pair?"a mixed yard":waits?"a solo with an order that waits":"a solo";
            using var guest=new CrewHomes(new CrewSession(game),game);
            var ledger=SoloYard(out var site,pair);
            if(waits) site.Id=301;
            Quiet(Send(ledger,site,SoloFace)==HomeRefusal.None,"the solo takes a frame");
            if(waits) Quiet(Send(ledger,site,PairFace)==HomeRefusal.None && site.Queued.HasValue,"another order waits");
            var parts=site.Parts.ToDictionary(p=>p.Key,p=>p.Value);
            var fittings=site.Fittings.ToDictionary(f=>f.Key,f=>f.Value);
            var change=new HomeLedger.HomeChange { Action=HomeAction.Frame };
            byte[] Word(bool whole,System.Collections.Generic.Dictionary<ushort,int> seen=null) => CrewHomes.Encode(site,change,parts,fittings,whole,seen);
            Verdict Hear(byte[] packet)
            {
                using var r=new BinaryReader(new MemoryStream(packet));
                try { return guest.Receive(0,r); }
                catch(Exception e) when(e is IOException or ArgumentException) { return Verdict.Malformed; }
            }
            HomeSite Far() => home.Ledger.Sites.Single();
            string State(HomeSite s) => $"{s.Revision} {s.Stock} {s.StandingKg} {s.Queued?.Key} {string.Join(",",s.Fittings.Values.OrderBy(f=>f.Id).Select(f=>f.Id+":"+f.State))} {Convert.ToBase64String(RobotCode.Write(s))}";
            bool Same() => Far().Id==site.Id && State(Far())==State(site);
            var old=Word(true);
            Quiet(Hear(old)==Verdict.Applied && Same() && Far().Crews[1].Solo,yard+" arrives whole");
            var crew=site.Crews[1];
            var first=crew.Units[0];
            RobotPlan.Compile(first,0,site.Fittings[1],default,null);
            (first.Leg,first.Laden,first.Charge)=((byte)(first.Legs.FindIndex(l=>l.Kind==RobotLeg.Sort.Take)+1),true,.61f);
            crew.Revision++;
            Quiet(Hear(Word(waits))==Verdict.Applied && Same(),yard+" is followed by a change");
            var worker=Far().Crews[1];
            var place=worker.At[0]=new Vector2(3,-4);

            // The guest has heard this very revision of the crew.
            int heard=crew.Revision+1;
            var bay=site.Fittings[1];
            var late=CrewHomes.Robots(site,crew);
            var before=State(Far());
            void Refused(byte[] packet,string what) => Quiet(Hear(packet)==Verdict.Malformed && State(Far())==before,$"{yard}: {what} is turned down and changes nothing");
            if(!waits)
            {
                bay.State=0;
                site.Fittings[1]=bay;
                Refused(Word(false),"two docks with one robot");
                site.Crews.Remove(1);
                Refused(Word(false),"two docks without their robots");
                Refused(Word(true),"a whole yard missing its robots");
                site.Crews[1]=crew;
                site.Fittings[1]=bay=fittings[1];
            }
            var world=new BuilderYard();
            var buy=new HomeEdit { Action=HomeAction.Expand, Site=site.Id, Revision=site.Revision, Fitting=1, Kind=HomeKind.Charger };
            using var reader=new BinaryReader(new MemoryStream(CrewHomes.Encode(buy)));
            reader.ReadByte();
            Quiet(CrewHomes.Decode(reader,out buy),"the second dock request decodes");
            int stock=ledger.Stock(0);
            string pending=State(site);
            void Reject(HomeRefusal why)
            {
                int kg=ledger.Stock(0);
                Quiet(ledger.Commit(buy,world,out _)==why && pending==State(site) && ledger.Stock(0)==kg,"no change on "+why);
            }
            buy.Revision--;
            Reject(HomeRefusal.Changed);
            buy.Revision++;
            buy.Peer=1;
            Reject(HomeRefusal.Owner);
            buy.Peer=0;
            world.Near=false;
            Reject(HomeRefusal.Reach);
            world.Near=true;
            foreach(var reason in new[]{HomeRefusal.Occupied,HomeRefusal.BayUneven,HomeRefusal.BayWater,HomeRefusal.BayBlocked,HomeRefusal.BayUnsupported})
            {
                world.Bay=reason;
                Reject(reason);
            }
            world.Bay=HomeRefusal.None;
            world.Room=false;
            Reject(HomeRefusal.Busy);
            world.Room=true;
            ledger.Provision(0,119);
            Reject(HomeRefusal.Stock);
            ledger.Provision(0,stock);
            var route=first.Way;
            Quiet(ledger.Commit(buy,world,out _)==HomeRefusal.None && ledger.Stock(0)==stock-120 &&
                site.Crews[1]==crew && crew.Units[0]==first && first.Way==route && first.Laden && first.Charge==.61f &&
                !site.Fittings[1].Solo && site.Queued.HasValue==waits,"buy a second dock during delivery");
            pending=State(site);
            Reject(HomeRefusal.Changed);
            buy.Revision=site.Revision;
            Reject(HomeRefusal.Changed);
            change.Action=HomeAction.Expand;
            Quiet(crew.Units.Length==2 && crew.Revision==heard,"a second dock is added once");
            var seen=site.Crews.ToDictionary(c=>c.Key,c=>c.Value.Revision);
            var grown=Word(waits,waits?null:seen);
            for(int n=1;n<grown.Length;n++) Refused(grown[..n],$"{n} of {grown.Length} bytes");
            for(int again=0;again<2;again++)
            {
                Quiet(Hear(grown)==Verdict.Applied && Same(),yard+" has its second dock");
                var units=Far().Crews[1].Units;
                Quiet(units.Length==2 && units[0].Task==RobotTask.Frame && units[0].Frame.Key==SoloFace && units[0].Laden && Mathf.Abs(units[0].Charge-.61f)<.003f &&
                    units[1].Task==RobotTask.Parked && !units[1].Laden,yard+" keeps the first robot and has one new one");
            }
            Quiet(Far().Crews[1]==worker && worker.At[0]==place && worker.At[1]==RobotPlan.Bay(bay,1),"the first robot stays in its place and the new one stands in its bay");
            before=State(Far());
            Quiet(Hear(old)==Verdict.Applied && Hear(late)==Verdict.Applied && State(Far())==before,yard+" does not go back to an old word");
            if(waits)
            {
                HomeLedger.Claim(site,world);
                var back=new HomeLedger();
                HomeRecord.Restore(Saved(HomeRecord.Capture(ledger,0)),back,0,world);
                var resumed=back.Sites.Single();
                Quiet(resumed.Queued==null && resumed.WorkingOn(SoloFace)==resumed.Crews[1].Units[0] &&
                    resumed.WorkingOn(PairFace)==resumed.Crews[1].Units[1] && resumed.Crews[1].Units[0].Laden &&
                    back.Stock(0)==stock-120,"Continue keeps both claims and the paid stock");
                home.Ledger.Clear();
                Quiet(Hear(Word(true))==Verdict.Applied && Hear(late)==Verdict.Applied && Same(),"rejoin keeps both claims after a stale solo update");
            }
            crew.Units[1].Charge=.42f;
            crew.Revision++;
            (parts,fittings)=(site.Parts.ToDictionary(p=>p.Key,p=>p.Value),site.Fittings.ToDictionary(f=>f.Key,f=>f.Value));
            Check(Hear(Word(waits,waits?null:seen))==Verdict.Applied && Same(),$"a guest follows {yard} to a second dock and beyond, and no short, wrong or old word changes it");
        }

        static void SoloPrice()
        {
            var hill=new Hill();
            var ledger=Started(hill,out var site);
            int All() => ledger.Stock(0)+site.Stock;
            HomeRefusal Buy() => Fit(ledger,hill,site,HomeKind.Charger,new Vector3(0,-.4f,-9),0,HomeMount.Ground);
            HomeRefusal Return(ushort id) => ledger.Commit(new HomeEdit { Action=HomeAction.Remove, Site=site.Id, Revision=site.Revision, Fitting=id, Found=HomeKind.Charger },hill,out _);
            int full=ledger.Stock(0), stands=site.StandingKg;
            ledger.Provision(0,119-site.Stock);
            var no=Buy();
            Check(no==HomeRefusal.Stock && All()==119 && site.Crews.Count==0 && !site.Fittings.Values.Any(f=>f.Kind==HomeKind.Charger),"119 kg buy no robot and stay whole, "+no);
            ledger.Provision(0,full);
            int before=All();
            no=Buy();
            Quiet(no==HomeRefusal.None,"a charger beside the deck, "+no);
            var bay=site.Fittings.Values.Single(f=>f.Kind==HomeKind.Charger);
            Check(bay.Solo && site.Crews[bay.Id].Units.Length==1 && before-All()==120 && site.StandingKg==stands+120,"an order is one robot for 120 kg");
            Check(Buy()==HomeRefusal.Room && before-All()==120,"and the same click again pays nothing");
            no=Return(bay.Id);
            Check(no==HomeRefusal.None && All()==before && site.Crews.Count==0,"an idle solo gives 120 kg back, "+no);
            // As an older save has it.
            Quiet(Buy()==HomeRefusal.None,"the place is free again");
            bay=site.Fittings.Values.Single(f=>f.Kind==HomeKind.Charger);
            bay.State=0;
            site.Fittings[bay.Id]=bay;
            site.Crews[bay.Id]=new RobotCrew(bay.Id);
            before=All();
            Check(site.StandingKg==stands+240,"a pair still weighs 240 kg");
            no=Return(bay.Id);
            Check(no==HomeRefusal.None && All()==before+240,"and gives 240 kg back, "+no);
            Check(RobotPlan.Minutes(null,8,1) is var alone && RobotPlan.Minutes(null,8,2) is var both && alone>both*1.6f && alone<both*2,$"one robot needs {alone:F1} minutes for a pad and two need {both:F1}");
        }

        static void SoloPad()
        {
            var game=new GameObject("Pilot").AddComponent<Expedition>();
            game.weather=TestHull();
            using var home=new HomeField(game);
            var saved=OceanWorld.FloorProbe;
            try
            {
                OceanWorld.FloorProbe=(double east,double north,out float y)=>{ y=20; return true; };
                home.TestSoloPad(Quiet,new BuilderYard());
            }
            finally
            {
                OceanWorld.FloorProbe=saved;
                Object.DestroyImmediate(game.weather.gameObject);
                Object.DestroyImmediate(game.gameObject);
                home.ClearTestRoot();
            }
            Debug.Log("PASS one robot lays both halves of a pad");
        }
    }

    internal sealed partial class HomeField
    {
        // Unattended, with a save and a Continue while a plate is on its rack.
        internal void TestSoloPad(Action<bool,string> check,IHomeWorld world)
        {
            var bay=new HomeFitting { Id=1, Kind=HomeKind.Charger, Mount=HomeMount.Ground, State=HomeFitting.OneBay };
            var spot=new HomeFitting { Id=2, Kind=HomeKind.Pad, Mount=HomeMount.Ground };
            var padWork=new PadWork { Sided=true, Lift=80 };
            bay.Set(new Vector3(-4.5f,0,-8),0);
            check(!RobotPlan.AcrossBay(bay,spot,padWork),"the missing right exit leaves the pad lane free");
            bay.State=0;
            check(RobotPlan.AcrossBay(bay,spot,padWork),"the second exit crosses the pad lane");
            bay.State=HomeFitting.OneBay;
            bay.Set(new Vector3(0,0,-9),0);
            var site=new HomeSite { Id=1, Stock=30, Name="Sample", Revision=1, Anchor=new HomeAnchor { World=OceanWorld.World, Level=20 } };
            site.Fittings[1]=bay;
            site.Fittings[2]=spot;
            site.Crews[1]=new RobotCrew(1,true);
            site.Pads[2]=padWork;
            Ledger.Adopt(site,world);
            var v=new View { Site=site };
            int lanes=0, tick=0;
            bool resumed=false, supplied=false;
            for(;tick<24000;tick++)
            {
                Builders(v,.05f,true);
                var (crew,pad)=(site.Crews[1],site.Pads[2]);
                var u=crew.Units[0];
                if(u.Laden) lanes|=1<<u.Half;
                if(!supplied && crew.Idle && pad.Count==1)
                {
                    check(site.Stock==0 && !u.Laden,"one crate paid for one plate");
                    site.Stock+=970;
                    supplied=true;
                }
                if(pad.Full && crew.Idle) break;
                if(resumed || !u.Laden || pad.Count<pad.Capacity/2) continue;
                resumed=true;
                int stock=site.Stock;
                check(HomeRecord.Read(HomeRecord.Capture(Ledger,0).Sites.Single(),0,out var next) && next.Crews[1].Units[0].Laden && next.Stock==stock,"half a pad and the plate on the rack are saved");
                Ledger.Clear();
                Ledger.Adopt(next,world);
                v=new View { Site=site=next };
            }
            var done=site.Pads[2];
            var robot=site.Crews[1];
            check(done.Full && robot.Solo && robot.Idle && lanes==3 && supplied && resumed && site.Stock==1000-done.Capacity*30,
                $"one robot lays the whole pad, {done.Count} plates, {site.Stock} kg, {robot.Units[0].Task}, held {robot.Units[0].Held}, charge {robot.Units[0].Charge}");
            check((robot.At[0]-RobotPlan.Bay(bay,0)).magnitude<.03f,"the solo returned to its left dock");
            Debug.Log($"HOME solo pad {done.Count} plates in {tick*.05f:F0} s");
        }
    }
}
