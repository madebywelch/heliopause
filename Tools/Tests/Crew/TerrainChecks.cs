using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class TwoPilots
    {
        (double x,double z,float deck) craterSite,skidSite;
        float craterDepth,skidDepth;

        (double x,double z,float deck) FindImpact(int pilot)
        {
            var own=Find(pilot).Frame;
            var other=Find(pilot==host?guest:host).Frame;
            // The highest ground within reach. A ship may come down near a shore, beside a herd that drinks there.
            (double x,double z,float deck) best=(0,0,4);
            for(int i=0;i<24;i++)
            {
                double angle=i*Math.PI/12;
                double x=Math.Round(own.Latitude*OceanWorld.Radius+30*Math.Cos(angle));
                double z=Math.Round(own.Longitude*OceanWorld.Radius+30*Math.Sin(angle));
                double dx=x-other.Latitude*OceanWorld.Radius,dz=z-other.Longitude*OceanWorld.Radius;
                if(dx*dx+dz*dz<42*42) continue;
                if(OceanWorld.TryLand(x,z,out var deck,out _) && deck>best.deck && Math.Abs(deck-own.Altitude)<30) best=(x,z,deck);
            }
            if(best.deck>4) return best;
            throw new InvalidOperationException("No dry crew impact fixture beside berth "+pilot);
        }

        IEnumerator SharedTerrain()
        {
            CheckSharedSea();
            craterSite=FindImpact(host);
            skidSite=FindImpact(guest);
            RejectInvalidTerrain();
            yield return Sync("impact-sites");
            if(IsHost)
                Verify(ImpactField.Strike(craterSite.x,craterSite.z,new Vector3(0,-19,0),Vector3.up,.15f),
                    "host cuts a crater beside its berth");
            else
                Verify(ImpactField.Strike(skidSite.x,skidSite.z,new Vector3(12,-4,0),Vector3.up,.2f,3,false,true) &&
                    ImpactField.Sample(skidSite.x,skidSite.z)==0,"guest defers its skid until the host commits");
            yield return Wait("host crater and guest skid on both ships",()=>ImpactField.Sample(craterSite.x,craterSite.z)<0 &&
                ImpactField.Sample(skidSite.x,skidSite.z)<0);
            craterDepth=ImpactField.Sample(craterSite.x,craterSite.z);
            skidDepth=ImpactField.Sample(skidSite.x,skidSite.z);
            Verify(ImpactField.Sample(skidSite.x-4,skidSite.z)<0 &&
                OceanWorld.TryLand(craterSite.x,craterSite.z,out var deck,out _) &&
                Math.Abs(deck-craterSite.deck-craterDepth)<.001f &&
                OceanWorld.TryLand(skidSite.x,skidSite.z,out deck,out _) &&
                Math.Abs(deck-skidSite.deck-skidDepth)<.001f,"shared collision follows crater and directional furrow");
            yield return Sync("impacts-applied");
            yield return SharedWreck();
            yield return SharedDigging();
            for(int turn=0;turn<3;turn++) yield return SharedPlace(turn);
            dug=GroundLedger.Count;
            digest=GroundLedger.Log(0)[^1];
        }

        // The guest's ship is pressed into the ground, then leaves its hole. The
        // host orders both, and the second takes the place of the first.
        IEnumerator SharedWreck()
        {
            var own=Find(guest).Frame;
            double x=0,z=0;
            for(int i=0;i<24;i++)
            {
                double angle=i*Math.PI/12;
                x=Math.Round(own.Latitude*OceanWorld.Radius+80*Math.Cos(angle));
                z=Math.Round(own.Longitude*OceanWorld.Radius+80*Math.Sin(angle));
                if(OceanWorld.TryLand(x,z,out var deck,out _) && deck>9 && !ImpactField.Intersects(x-24,z-24,x+24,z+24)) break;
            }
            int before=ImpactField.Count;
            // Each side knows this berth to its own rounding. The guest's choice counts.
            string site=Path.Combine(Run,"wreck.place");
            if(!IsHost) File.WriteAllText(site,FormattableString.Invariant($"{x:R} {z:R}"));
            yield return Sync("wreck-site");
            var chosen=Array.ConvertAll(File.ReadAllText(site).Split(' '),part=>double.Parse(part,System.Globalization.CultureInfo.InvariantCulture));
            Debug.Log(FormattableString.Invariant($"CREW wreck site {x} {z}, chosen {chosen[0]} {chosen[1]}, strokes {before}"));
            (x,z)=(chosen[0],chosen[1]);
            double bank=x+7;
            if(!IsHost) Verify(ImpactField.Lay(0,new GroundStroke(GroundStroke.Op.Press,0,x,z,6,4,Vector2.up,8,1,1.4f,10))==
                ImpactField.Laid.Asked,"guest asks the host for the ground its hull pushed up");
            yield return Wait("soil swells round the guest's hull on both ships",()=>
                ImpactField.Count==before+1 && ImpactField.Sample(bank,z)>.5f);
            yield return Sync("wreck-buried");
            float heap=ImpactField.Sample(bank,z);
            GroundStroke rift=default;
            if(!IsHost)
            {
                Verify(ImpactField.TryPress(0,x,z,5,out var press) && (rift=press.Loosen(0,600)).depth is >1 and <6 &&
                    ImpactField.Lay(0,rift.Slump(0,.5f))==ImpactField.Laid.Asked,"guest pulls and half of the heap goes back into the hole");
            }
            yield return Wait("both ships see the ground half way down",()=>ImpactField.TryPress(0,x,z,5,out var press) && press.Opening && ImpactField.Sample(x,z)<heap-.5f);
            Verify(ImpactField.Count==before+1 && ImpactField.Sample(x,z)>-3,"the ground on its way is still the one stroke");
            yield return Sync("wreck-rising");
            if(!IsHost) Verify(ImpactField.Lay(0,rift.Vacate(0))==ImpactField.Laid.Asked,"guest vacates its own stroke");
            yield return Wait("both ships see the empty hole",()=>ImpactField.Sample(x,z)<-1 && !ImpactField.TryPress(0,x,z,5,out _));
            Verify(ImpactField.Count==before+1,"a hull and its hole share one stroke");
            yield return Sync("wreck-left");
        }

        static (double x,double z) FreePlace(in CrewFrame own,int turn)
        {
            double x=0,z=0;
            for(int i=0;i<48;i++)
            {
                double angle=(i+16*turn)*Math.PI/24;
                x=Math.Round(own.Latitude*OceanWorld.Radius+110*Math.Cos(angle));
                z=Math.Round(own.Longitude*OceanWorld.Radius+110*Math.Sin(angle));
                if(OceanWorld.TryLand(x,z,out var deck,out _) && deck>6 && Math.Abs(deck-own.Altitude)<100 &&
                    !ImpactField.Intersects(x-24,z-24,x+24,z+24) && !GroundLedger.Opened(0,x,z,24)) break;
            }
            return (x,z);
        }

        // Leave one complete batch of fine tool cuts between mixed records.
        // The returning guest gets these in history while DigMeanwhile runs.
        void RoundHistory()
        {
            var (x,z)=FreePlace(Find(host).Frame,3);
            const int batch=96;
            int count=batch+(batch-GroundLog.Order.Count%batch)%batch;
            for(int i=0;i<count;i++)
            {
                double e=x+(i%16-8)*.45,n=z+(i/16-6)*.45;
                var at=new Unity.Mathematics.double3(e,OceanWorld.IntactHeight(e,n)-.2,n);
                var run=new Unity.Mathematics.float3(.01f*(i%7),0,-.15f);
                if(!GroundLedger.Commit(0,new GroundChange(GroundKind.Dig,GroundForm.Round,at,run,.32f,0,0)))
                    throw new InvalidOperationException("Could not seed round cut "+i);
            }
        }

        // Nobody waits for a guest. While he is away, connects and gets the
        // history, the host digs on in one hole and a hull ploughs through it.
        IEnumerator DigMeanwhile()
        {
            var (x,z)=FreePlace(Find(host).Frame,3);
            var dice=new System.Random(23);
            for(int i=0;i<240;i++)
            {
                double e=x+8*dice.NextDouble()-4,n=z+8*dice.NextDouble()-4;
                float top=OceanWorld.Height(e,n);
                if(i%60==59) ImpactField.Lay(0,new GroundStroke(GroundStroke.Op.Furrow,0,e,n,1.5f,3,new Vector2(.6f,.8f),8,.3f,.5f,3));
                else if(i%5==4) GroundJudge.Now(0,GroundJudge.Heap(e,top,n,1.5f,0,0,0));
                else GroundJudge.Now(0,new GroundChange(GroundKind.Dig,e,top-.2,n,new Unity.Mathematics.float3(1,-.4f,.5f),.8f));
                yield return new WaitForSeconds(.08f);
            }
            yield return Wait("the ground has come to rest",()=>GroundDigest.Ready,60);
            string file=Path.Combine(Run,"dug-meanwhile");
            File.WriteAllText(file+".part",FormattableString.Invariant($"{x} {z} {GroundLedger.Count} {GroundLog.Order.Count}"));
            File.Move(file+".part",file);
        }

        // The guest's hull and the host's cutter work in one place: first into a
        // pit that is there, then with the crater first, then both at once. The
        // host orders them. Both pilots must then hold the same order, the same
        // kept strokes and squares, and the same ground to the last bit.
        IEnumerator SharedPlace(int turn)
        {
            var (x,z)=FreePlace(Find(guest).Frame,turn);
            float turf=OceanWorld.IntactHeight(x,z);
            int digs=GroundLedger.Count, hulls=ImpactField.Count;
            yield return Sync("place-"+turn);
            string file=Path.Combine(Run,"place-count-"+turn);
            if(IsHost)
            {
                if(turn==1) yield return Wait("the guest's hull was there first",()=>ImpactField.Count>=hulls+2);
                float freed=0;
                for(int i=0;i<6;i++)
                {
                    freed+=GroundJudge.Now(0,new GroundChange(GroundKind.Dig,x-3+i*1.2,turf-.8f-.55f*i,z,new Unity.Mathematics.float3(1.2f,-.5f,0),1.3f)).Volume;
                    yield return null;
                }
                Verify(freed>8,$"host digs {freed:F1} m3");
                yield return Wait("every stroke of the guest's hull",()=>ImpactField.Count>=hulls+2 &&
                    !ImpactField.TryPress(0,x,z+2,5,out _) && ImpactField.Sample(x,z)<-2);
                yield return Wait("the ground has come to rest",()=>GroundDigest.Ready);
                File.WriteAllText(file+".part",GroundLog.Order.Count.ToString());
                File.Move(file+".part",file);
            }
            else
            {
                if(turn==0) yield return Wait("the host's pit was there first",()=>GroundLedger.Count>=digs+6);
                Verify(ImpactField.Lay(0,new GroundStroke(GroundStroke.Op.Furrow,0,x,z-3,1.6f,3,Vector2.up,9,.3f,.5f,3))==ImpactField.Laid.Asked,
                    "the guest's hull ploughs across the place");
                yield return null;
                Verify(ImpactField.Lay(0,new GroundStroke(GroundStroke.Op.Press,0,x,z+2,5,3.5f,Vector2.up,7,1,1.1f,8))==ImpactField.Laid.Asked,
                    "and comes to rest in it");
                yield return Wait("the guest's hull lies there",()=>ImpactField.TryPress(0,x,z+2,5,out _));
                ImpactField.TryPress(0,x,z+2,5,out var press);
                Verify(ImpactField.Lay(0,press.Vacate(0))==ImpactField.Laid.Asked,"then it leaves");
            }
            yield return TerrainFile(file);
            int expected=int.Parse(File.ReadAllText(file));
            yield return Wait($"one length of the order on both ships, turn {turn}, expected {expected}",()=>GroundLog.Order.Count==expected);
            yield return Wait("the ground lies still on both ships",()=>GroundDigest.Ready);
            var mine=GroundDigest.Of(x,z);
            yield return Exchange("digest-"+turn,mine,"one ground on both ships, "+(turn==0 ? "pit first" : turn==1 ? "crater first" : "both at once"));
            // The hull went through the floor of the pit and left no core in it.
            float floor=GroundLedger.Top(x,z+2,OceanWorld.IntactHeight(x,z+2));
            Verify(floor<turf-2.5f,$"{turf-floor:F1} m deep where both have been");
            places[turn]=(x,z,mine);
        }

        // run.py watches both processes and bounds the wait for publication.
        // Start the replication clock only once the host has finished digging.
        IEnumerator TerrainFile(string path)
        {
            stage="terrain file "+Path.GetFileName(path);
            if(!File.Exists(path)) Debug.Log("CREW WAIT "+Role+" "+stage);
            while(!File.Exists(path)) yield return null;
        }

        IEnumerator Exchange(string key,(ulong order,ulong kept,ulong shape) mine,string label)
        {
            string file=Path.Combine(Run,Role+"."+key), theirs=Path.Combine(Run,(IsHost?"guest":"host")+"."+key);
            File.WriteAllText(file+".part",mine.ToString());
            File.Move(file+".part",file);
            yield return TerrainFile(theirs);
            string other=File.ReadAllText(theirs);
            Verify(other==mine.ToString(),$"{label}. Here {mine}, there {other}");
        }

        readonly (double x,double z,(ulong order,ulong kept,ulong shape) digest)[] places=new (double,double,(ulong,ulong,ulong))[3];

        // Both sides dig the same place. The host's cut is real at once. The
        // guest sits in his ship, so his stroke is out of reach and must
        // neither appear on his own screen nor reach the record.
        IEnumerator SharedDigging()
        {
            double x=craterSite.x+9,z=craterSite.z-9;
            float turf=OceanWorld.IntactHeight(x,z);
            var cut=new GroundChange(GroundKind.Dig,x,turf-1.2f,z,new Unity.Mathematics.float3(3,-1,1),1.1f);
            int before=GroundLedger.Count;
            if(!IsHost)
            {
                Verify(GroundLedger.Submit(new GroundChange(GroundKind.Dig,x+4,turf-1,z,default,1)) && GroundLedger.Count==before,
                    "guest asks and waits for the owner of the ground");
                using var bytes=new MemoryStream(new byte[32]);
                using var reader=new BinaryReader(bytes);
                Verify(crew.Get<CrewTerrain>().Receive(host,reader)==Verdict.Malformed,"a malformed change is refused");
            }
            yield return Sync("guest-asked-aboard");
            // Fallen pieces get their own records after the original cut.
            string file=Path.Combine(Run,"trench-count");
            if(IsHost)
            {
                var got=GroundJudge.Now(0,cut);
                int after=GroundLedger.Count;
                Verify(got.Volume>3 && after>before && GroundLedger.Log(0)[before].Equals(cut),
                    $"host digs {got.Volume:F1} m3, ledger {before} to {after}");
                got=GroundJudge.Now(0,cut);
                Verify(got.Volume==0 && GroundLedger.Count==after,
                    $"repeat frees {got.Volume} m3, ledger {after} to {GroundLedger.Count}");
                File.WriteAllText(file+".part",after.ToString());
                File.Move(file+".part",file);
            }
            // The host drains the ground jobs twice before publishing the count.
            yield return Wait("the host records the trench",()=>File.Exists(file),120);
            int records=int.Parse(File.ReadAllText(file));
            yield return Wait("the host's trench on both ships",()=>GroundLedger.Count==records);
            // Its bank slides for two seconds. What a late guest finds is the ground at rest.
            yield return Wait("the trench has come to rest",()=>GroundDigest.Ready,60);
            trench=GroundLedger.Top(x+1,z,OceanWorld.IntactHeight(x+1,z));
            Verify(trench<turf-1.5f && GroundLedger.Log(0)[before].Equals(cut),"both ships hold the same record and the same trench");
            yield return Exchange("ground-dug",GroundDigest.Of(x,z),"both ships agree on the trench and fallen pieces");
            Verify(GroundLedger.Count==records,"a stroke from inside a parked ship never lands");
            yield return GuestDigs(records);
        }

        // On foot beside his ship the guest digs and pours. The host decides,
        // keeps the hopper and answers, and both hold the same list.
        IEnumerator GuestDigs(int records)
        {
            var aboard=game.transform.position;
            if(!IsHost)
            {
                var side=Quaternion.Inverse(game.Rotation)*new Vector3(0,-game.Local.Position.y,-19);
                double x=game.Latitude*OceanWorld.Radius,z=game.SurfaceAngle*OceanWorld.Radius-19;
                float turf=OceanWorld.Height(x,z);
                Place(side+Quaternion.Inverse(game.Rotation)*new Vector3(0,turf+.05f,0));
                yield return Wait("guest stands on the ground",()=>game.Outside && game.Feet.Grounded);
                yield return new WaitForSeconds(1);
                DrawDigTool();
                Verify(game.Cutter.Hopper==0 && GroundLedger.Submit(new GroundChange(GroundKind.Dig,x+1.8,turf-.2,z,default,.8f)),"guest asks for a bite");
                yield return Wait("the host's receipt",()=>game.Cutter.Hopper>.5f);
                float held=game.Cutter.Hopper;
                yield return new WaitForSeconds(3);
                string said=null;
                void Hear(string text) => said=text;
                game.Cutter.Said+=Hear;
                Verify(GroundLedger.Submit(GroundJudge.Heap(x,turf,z,.6f,0,0,0)),"guest asks to pour on his own feet");
                yield return Wait("the reason of the host",()=>said!=null);
                game.Cutter.Said-=Hear;
                Verify(said=="Step back to pour here" && game.Cutter.Hopper>held-.02f,$"the guest reads '{said}' and keeps his {game.Cutter.Hopper:F2} m3");
                Verify(GroundLedger.Submit(GroundJudge.Heap(x-2.2,turf,z,.6f,0,0,0)),"guest asks to pour");
                yield return new WaitForSeconds(2);
                Verify(game.Cutter.Hopper<held-.3f,$"the pour is on the bill, {held:F2} m3 before and {game.Cutter.Hopper:F2} m3 after it. {game.Message}");
                Verify(GroundLedger.Submit(new GroundChange(GroundKind.Dig,x+40,turf-.2,z,default,.8f)),"guest asks for a bite out of reach");
            }
            yield return Wait("the guest's bite and heap on both ships",()=>GroundLedger.Count>=records+2);
            yield return Sync("guest-dug");
            if(!IsHost) Place(aboard);
            yield return new WaitForSeconds(1);
            yield return Sync("guest-back");
            yield return GuestFineFill();
        }

        void DrawDigTool()
        {
            int slot=game.Pack.GripIndex;
            if(slot<0)
            {
                slot=game.BeltTool(Inventory.Tool.Mover);
                Verify(slot>=0,"guest has a digging tool on the belt");
                game.Pack.Store.Slots[slot]=ItemStack.Of(Inventory.Tool.Grip);
            }
            game.Pack.Store.Slots[slot].Mode=GripMode.Dig;
            if(!game.Pack.Holding(slot)) game.Pack.Use(game,slot);
            Verify(game.Cutter.Ready,"guest holds the digging tool");
        }

        // A stationary grading stroke spends the earth it adds. The guest
        // sees a refusal in its own tool, never a speculative terrain edit.
        IEnumerator GuestFineFill()
        {
            const string refusal="Not enough earth. Use a smaller brush";
            var aboard=game.transform.position;
            float initial=game.Cutter.Hopper;
            if(!IsHost)
            {
                // Select undisturbed soil beside both ships, away from their ramps.
                double east=game.Latitude*OceanWorld.Radius,north=game.SurfaceAngle*OceanWorld.Radius;
                var captain=Find(host).Frame;
                bool found=false;
                for(int i=0;i<96;i++)
                {
                    double angle=i*2.399963, radius=22+i%17;
                    double x=Math.Round(east+radius*Math.Cos(angle)), z=Math.Round(north+radius*Math.Sin(angle));
                    double dx=x-captain.Latitude*OceanWorld.Radius, dz=z-captain.Longitude*OceanWorld.Radius;
                    if(dx*dx+dz*dz<24*24 || GroundLedger.Opened(OceanWorld.World,x,z,7) ||
                        ImpactField.Intersects(x-7,z-7,x+7,z+7) || OceanWorld.OverlapsRock(x,z,1) ||
                        !OceanWorld.TryGround(x,z,out float top) || top<1) continue;
                    float left=OceanWorld.Height(x-3,z),right=OceanWorld.Height(x+3,z);
                    if(Mathf.Max(Mathf.Abs(top-left),Mathf.Abs(top-right))>.25f) continue;
                    var at=new Vector3((float)(x-east),top+.05f-game.Local.Position.y,(float)(z-north));
                    Place(Quaternion.Inverse(game.Rotation)*at);
                    found=true;
                    break;
                }
                Verify(found,"dry site for a guest grading stroke");
                yield return Wait("guest on foot at the grading site",()=>game.Outside && game.Feet.Grounded);
            }
            yield return Wait("guest feet known before grading",()=>Find(guest).Frame.Outside && GroundDigest.Ready,60);
            int before=GroundLog.Order.Count;
            yield return Sync("fine-ready");
            if(!IsHost)
            {
                var feet=game.Rotation*game.transform.position;
                double x=Math.Round(game.Latitude*OceanWorld.Radius+feet.x)-3,z=Math.Round(game.SurfaceAngle*OceanWorld.Radius+feet.z);
                var cut=new GroundChange(GroundKind.Dig,GroundForm.Plane,
                    new Unity.Mathematics.double3(x,OceanWorld.Height(x,z)-.30,z),default,.7f,0,0);
                DrawDigTool();
                Verify(GroundLedger.Submit(cut),"guest asks for a stationary cut");
                yield return Wait("receipt for real earth",()=>game.Cutter.Hopper>initial+.15f);
            }
            yield return Wait("one settled cut",()=>GroundLog.Order.Count==before+1 && GroundDigest.Ready,60);
            var bite=GroundLog.Order[^1].Change;
            Verify(bite.Fine && bite.Kind==GroundKind.Dig && bite.Form==GroundForm.Plane,"both hold the guest cut");
            double e=bite.X+6,n=bite.Z;
            float ground=OceanWorld.Height(e,n), held=game.Cutter.Hopper;
            var start=GroundDigest.Of(e,n,7);
            yield return Exchange("fine-cut",start,"same ground before the fill");
            GroundChange Pour(float rise,float radius,float crest) => new(GroundKind.Fill,GroundForm.Pad,
                new Unity.Mathematics.double3(e,ground+rise,n),default,radius,crest,0);
            // The mover spaces voice and text hints three seconds apart.
            yield return new WaitForSeconds(3.2f);
            string said=null;
            void Hear(string text) => said=text;
            game.Cutter.Said+=Hear;
            try
            {
                yield return Sync("fine-listening");
                if(!IsHost)
                {
                    Verify(GroundLedger.Submit(Pour(1,2,1.5f)),$"guest submits oversized fill with {held:F2} m3");
                    yield return Wait("guest receives a decision",()=>said!=null || game.Cutter.Hopper!=held || GroundLog.Order.Count!=before+1);
                    Verify(said==refusal,$"guest heard '{said}', hopper {held:F2} to {game.Cutter.Hopper:F2}, records {GroundLog.Order.Count-before}");
                }
                yield return Sync("fine-refused");
                Verify(!IsHost || said==null && game.Message!=refusal,"no host refusal");
                Verify(game.Cutter.Hopper==held && GroundLog.Order.Count==before+1 && GroundDigest.Of(e,n,7)==start,
                    $"no movement or charge after refusal, hopper {held:F2}");
                yield return Sync("fine-unchanged");
                var small=Pour(.16f,.5f,.2f);
                if(!IsHost)
                {
                    yield return new WaitForSeconds(3.2f);
                    said=null;
                    Verify(GroundLedger.Submit(small),"guest queues an affordable fill");
                    // Publish Build while the pour is still waiting for the next terrain tick.
                    int slot=game.Pack.GripIndex;
                    game.Pack.Use(game,game.BeltTool(Inventory.Tool.Builder));
                    crew.Get<CrewGear>().Tick(0,true);
                    yield return Wait("late pour receipt",()=>said!=null || game.Cutter.Hopper!=held);
                    Verify(said=="Pour stopped. Release the hose and try again" && game.Cutter.Hopper==held &&
                        GroundLog.Order.Count==before+1,"switching to Build left the guest's soil and ground unchanged");
                    game.Pack.Use(game,slot);
                    crew.Get<CrewTerrain>().LetGo();
                    Verify(GroundLedger.Submit(small),"guest asks for an affordable fill");
                    yield return Wait("second receipt debits the guest",()=>game.Cutter.Hopper<held-.01f);
                    Verify(game.Cutter.Hopper>0,$"guest keeps the rest, {held:F2} to {game.Cutter.Hopper:F2} m3");
                }
                yield return Wait("one settled fill",()=>GroundLog.Order.Count==before+2 && GroundDigest.Ready,60);
                Verify(GroundLog.Order[^1].Change.Same(small) && OceanWorld.Height(e,n)>ground+.05f,"only the small fill raised the bed");
                Verify(!IsHost || said==null && game.Cutter.Hopper==initial,"host tool stays quiet and unchanged");
                yield return Exchange("fine-fill",GroundDigest.Of(e,n,7),"identical paid terrain after the fill");
            }
            finally { game.Cutter.Said-=Hear; }
            if(!IsHost) Place(aboard);
            yield return Sync("fine-back");
        }

        int dug;
        GroundChange digest;
        float trench;

        void CheckSharedSea()
        {
            var live=game.weather.Airflow;
            Verify((float)live.SeaTime==live.Seconds,"crew waves use the shared weather clock");
            var local=new Squall();
            var arrival=new Squall();
            local.Seek(63000,0,OceanWorld.Point(0,.1));
            local.Tick(80,0,OceanWorld.Point(0,.1));
            arrival.Seek(63080,68000,OceanWorld.Point(.2,-.5));
            var a=new SeaState();
            var b=new SeaState();
            a.Sample(0,434000,local,local.SeaTime);
            b.Sample(0,434000,arrival,arrival.SeaTime);
            float wave=a.Surface(Vector3.zero,out float depth);
            Verify(depth>0 && local.Drift!=arrival.Drift && a.SurfaceWind==b.SurfaceWind &&
                wave==b.Surface(Vector3.zero) && a.Surface(Vector3.right*4)==b.Surface(Vector3.right*4),
                "late arrival and surface pilot resolve the same waterline and slope");
            arrival.Tick(1,0,OceanWorld.Point(0,.1));
            b.Sample(0,434000,arrival,arrival.SeaTime);
            Verify(Mathf.Abs(wave-b.Surface(Vector3.zero))>.0001f,"shared ocean advances over time");
        }

        void RejectInvalidTerrain()
        {
            int before=ImpactField.Count;
            var replica=crew.Get<CrewTerrain>();
            using var bytes=new MemoryStream();
            using var writer=new BinaryWriter(bytes);
            if(IsHost)
            {
                writer.Write(1u);
                writer.Write((byte)0);
                writer.Write(skidSite.x);
                writer.Write(skidSite.z);
                foreach(float value in new[]{12f,-4,0,0,float.NaN,0,.2f,3}) writer.Write(value);
                writer.Write((byte)2);
            }
            else
            {
                // The second record is not a kind of stroke.
                writer.Write((byte)GroundChange.Version);
                writer.Write((byte)2);
                writer.Write(GroundLog.Order.Count);
                foreach(byte kind in new byte[]{4,8})
                {
                    writer.Write((byte)0);
                    writer.Write(kind);
                    writer.Write((int)(craterSite.x*100));
                    writer.Write((int)(craterSite.z*100));
                    foreach(short value in new short[]{100,0,0,0,600}) writer.Write(value);
                    writer.Write((byte)255);
                    writer.Write(0u);
                    writer.Write((ushort)0);
                    writer.Write((ushort)before);
                }
            }
            bytes.Position=0;
            using var reader=new BinaryReader(bytes);
            Verify(replica.Receive(IsHost?guest:host,reader)==Verdict.Malformed && ImpactField.Count==before,
                "malformed impact or bad tail cannot partially modify terrain");
        }

        IEnumerator ReplayedTerrain()
        {
            yield return Wait("returning guest receives crater and skid exactly once",()=>
                craterDepth<0 && skidDepth<0 && ImpactField.Sample(craterSite.x,craterSite.z)==craterDepth &&
                ImpactField.Sample(skidSite.x,skidSite.z)==skidDepth);
            double x=craterSite.x+10,z=craterSite.z-9;
            string file=Path.Combine(Run,"dug-meanwhile");
            yield return Wait("the host has dug on meanwhile",()=>File.Exists(file),120);
            var told=File.ReadAllText(file).Split(' ');
            double At(int i) => double.Parse(told[i],System.Globalization.CultureInfo.InvariantCulture);
            yield return Wait("returning guest receives the trench once",()=>GroundLedger.Count==(int)At(2) && GroundLog.Order.Count==(int)At(3) &&
                GroundLedger.Log(0)[dug-1].Equals(digest) && GroundLedger.Top(x,z,OceanWorld.IntactHeight(x,z))==trench);
            yield return Wait("the ground of the late guest lies still",()=>GroundDigest.Ready,60);
            var meanwhile=GroundDigest.Of(At(0),At(1));
            yield return Exchange("meanwhile",meanwhile,$"one ground where the host dug on, {GroundLedger.Count-dug} strokes");
            if(!IsHost)
            {
                // The host may tell the order again after a broken line, but never leave a gap in it.
                int held=GroundLog.Order.Count;
                Verdict Told(int start,int count)
                {
                    using var bytes=new MemoryStream();
                    using var writer=new BinaryWriter(bytes);
                    writer.Write((byte)GroundChange.Version);
                    writer.Write((byte)count);
                    writer.Write(start);
                    for(int i=0;i<count;i++) GroundLog.Order[i].Write(writer);
                    bytes.Position=0;
                    using var reader=new BinaryReader(bytes);
                    return crew.Get<CrewTerrain>().Receive(host,reader);
                }
                Verify(Told(0,60)==Verdict.Applied && Told(0,60)==Verdict.Applied && Told(held+1,1)==Verdict.Malformed,"a history told again is taken, one with a gap is not");
                yield return new WaitForSeconds(.5f);
                Verify(GroundLog.Order.Count==held && GroundDigest.Of(At(0),At(1))==meanwhile,$"and the ground stays the same, {held} records");
            }
            // Each compares with what it saw while it happened, then with the other.
            for(int turn=0;turn<places.Length;turn++)
            {
                var late=GroundDigest.Of(places[turn].x,places[turn].z);
                Verify(late.shape==places[turn].digest.shape,$"the place where hull and cutter met is as it was, {turn}");
                yield return Exchange("late-"+turn,late,"one ground for the late guest too");
            }
            yield return Sync("impacts-replayed");
        }
    }
}
