#if CREW_ORE_RESTART
using System;
using System.Collections;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    sealed partial class IslandStream
    {
        // hp-52s69. Without Weather the server has no grid. Leave every tile
        // absent so Collect uses its normal distant-guest generator.
        internal IslandStream()
        {
            for(int i=0;i<cells.Length;i++) cells[i]=new Cell();
        }

        internal static OreBlock StoneNear(double east,double north)
        {
            var tile=new Groundwork(null);
            tile.Generate(0,(int)Math.Floor(east/Side),(int)Math.Floor(north/Side));
            return tile.blocks.FirstOrDefault(b=>!b.Gone && Math.Abs(b.east*.01-east)<3 && Math.Abs(b.north*.01-north)<3);
        }
    }

    sealed partial class GroundTool
    {
        // As in Hand, remember the contact so the live receipt treats a
        // collected stone as a block, even after the trigger was released.
        internal bool TakeOre(double3 at,Matter ore,bool block)
        {
            var cut=new GroundChange(GroundKind.Dig,GroundForm.Round,at,default,ChipRadius,
                block?GroundChange.BlockMark:0,Clock(game),only:ore);
            if(!GroundLedger.Submit(cut)) return false;
            aim=Scene(at);
            owed.Add((0,cut,at,GroundLog.Network.Submitted));
            GroundLog.Network.LetGo();
            return true;
        }
    }

    public sealed partial class CrewSession
    {
        internal JourneyRecord OreSave => notes.Committed;

        // The synthetic pilot admitted by ground-69e287a2b.bin.
        internal void OldMiner() => PlayerPrefs.SetString(Prefs+"orerestartguest.Secret.127.0.0.1",new string('1',32));
    }

    public sealed partial class TwoPilots
    {
        static readonly string OreCase=Environment.GetEnvironmentVariable("ORE_CASE");
        static readonly string Visit=Environment.GetEnvironmentVariable("ORE_VISIT");
        static string Marker(string name)=>Path.Combine(Run,name);

        IEnumerator OreServer()
        {
            GroundJudge.Islands??=new IslandStream();
            var file=GroundLog.Order.File;
            Verify(file!=null,"file-backed server");
            bool legacy=OreCase=="legacy";
            if(Visit!="0" || legacy)
            {
                var prior=file.Crew.For(1);
                int owed=Visit=="1" && OreCase=="before"?2:0;
                Verify(prior.Issued==2 && prior.Owed.Count==owed,
                    $"restored {prior.Issued} decisions, {prior.Owed.Count} outstanding");
            }
            File.WriteAllText(Marker("listening-"+Visit),"");
            yield return Wait("one returning identity",()=>Find(1)!=null && crew.Get<CrewGear>().For(1).Pack!=null,120);
            var balance=file.Crew.For(1);
            if(!legacy)
            {
                if(Visit=="0")
                {
                    yield return Wait("stone and seam committed",()=>balance.Issued>=2,180);
                    Verify(balance.Issued==2 && balance.Saved==0 && balance.Owed.Count==2,"two paying decisions before save");
                    foreach(var award in balance.Owed) File.WriteAllBytes(Marker("slip-"+award.id),award.slip);
                    File.WriteAllText(Marker("issued"),"");
                    if(OreCase=="boxed")
                    {
                        yield return Wait("last landing reached server Gear",()=>
                            crew.Get<CrewGear>().For(1) is { Mined:2, Pending:null, Boxes:{ Length:1 } } gear &&
                            gear.Boxes[0].lumps.Length>0,60);
                        File.WriteAllText(Marker("boxed"),"");
                    }
                }
                yield return Wait("guest reported the saved inventory",()=>balance.Saved==2,240);
                Verify(balance.Owed.Count==0,"saved awards retired");
                File.WriteAllText(Marker("settled-"+Visit),"");
            }
            while(true) yield return null;
        }

        IEnumerator OreGuest()
        {
            var terrain=crew.Get<CrewTerrain>();
            yield return Wait("guest inventory restored",()=>!game.Boarding && !crew.RestoringFlight &&
                crew.Get<CrewGear>().Ready && crew.LocalPeer==1 && !crew.Returning,90);
            bool legacy=OreCase=="legacy";
            if(Visit=="0")
            {
                Verify(crew.Keep(true) && crew.MinedOnDisk==0,"initial guest checkpoint");
                CheckOre(crew.OreSave,0);
                if(!legacy) yield return MineReef(terrain);
                else yield return new WaitForSecondsRealtime(2);
            }
            else
            {
                if(!legacy) yield return Wait("award inventory returned",()=>terrain.Mined==2,60);
                yield return new WaitForSecondsRealtime(2);
            }
            uint expected=legacy?0u:2u;
            Verify(terrain.Mined==expected,"last award "+terrain.Mined);
            if(Visit=="0" && (OreCase is "before" or "live" or "boxed"))
            {
                Verify(crew.MinedOnDisk==0,"no award in guest save");
                // Do not let an autosave race the runner's SIGKILL.
                File.WriteAllText(Marker("checked-"+Visit),"");
                System.Threading.Thread.Sleep(System.Threading.Timeout.Infinite);
            }
            Verify(crew.Keep(true) && crew.MinedOnDisk==expected,"inventory and award number on disk");
            CheckOre(crew.OreSave,(int)expected);
            File.WriteAllText(Marker("checked-"+Visit),"");
            while(true) yield return null;
        }

        IEnumerator MineReef(CrewTerrain terrain)
        {
            if(game.Seat!=Expedition.Station.Walking) yield return Tap(Key.E);
            yield return Wait("standing",()=>game.Seat==Expedition.Station.Walking && !game.ChangingSeat);
            foreach(var (x,z,_,ore) in Reefs())
            {
                float y=OceanWorld.IntactHeight(0,x,z,0)-.5f;
                if(ore==Matter.Gold || !Smelt.Uses(ore) || Strata.Identify(0,x,z,y,out _)!=ore) continue;
                var stone=IslandStream.StoneNear(x,z);
                if(stone.ore<Matter.Quartz || Math.Abs(stone.centre.y-y)>3) continue;
                LandingSite site=default;
                for(int d=32;d<=120 && !site.Valid;d+=4)
                    for(int dz=-24;dz<=24;dz+=4)
                        if(LandingSite.Survey(0,(int)x+d,(int)z+dz,OceanWorld.Height(x+d,z+dz),out site,out _)) break;
                if(!site.Valid) continue;
                game.Local.Park(site);
                game.StopTurn(site.Pose);
                yield return null;
                yield return StandAt(x-1.5,z);
                yield return new WaitForSecondsRealtime(1);
                Verify(game.Outside && crew.Me.Frame.Outside,"at the reef");
                DrawDigTool();
                if(OreCase=="boxed")
                {
                    var spot=Perch.Capture(game,Spot(x,z+2),Quaternion.identity);
                    Verify(game.Manifest.Box(crew.LocalPeer) &&
                        game.Manifest.Act(game,0,FreightAction.SetDown,crew.LocalPeer,-1,spot,default),
                        "set down an empty box within reach of both cuts");
                }
                Verify(crew.Keep(true),"checkpoint before the first cut");
                if(OreCase=="boxed")
                {
                    Verify(crew.OreSave.Cargo.Single().Filled==0,"checkpoint has the empty box");
                    File.WriteAllText(Marker("box-id"),game.Manifest[0].Id);
                }
                Verify(game.Cutter.TakeOre(new double3(stone.east*.01,stone.centre.y,stone.north*.01),stone.ore,true),"take whole stone");
                yield return Wait("stone receipt",()=>terrain.Mined==1);
                if(OreCase=="boxed") yield return Wait("stone landed in box",()=>
                    game.Manifest[0].Filled>0 && crew.Get<CrewGear>().Pending()==null);
                Verify(game.Cutter.TakeOre(new double3(x,y,z),ore,false),"cut seam");
                yield return Wait("seam receipt and journal",()=>terrain.Mined==2 && File.Exists(Marker("issued")));
                if(OreCase=="boxed") yield return Wait("server saw the filled box",()=>File.Exists(Marker("boxed")),60);
                yield break;
            }
            throw new InvalidOperationException("No accessible reef with a stone");
        }

        void CheckOre(JourneyRecord data,int awards)
        {
            int Count(ItemStack[] slots)=>slots?.Where(s=>Stuff.IsOre(s.Item)).Sum(s=>s.Count)??0;
            int pack=Count(data.Pack), ship=Count(data.Stores), waiting=Count(data.Stay.WaitingOre);
            var expected=new Dictionary<Matter,(int count,double grade)>();
            int total=0;
            float seam=0;
            for(int id=1;id<=awards;id++)
            {
                var slip=File.ReadAllBytes(Marker("slip-"+id));
                float volume=BitConverter.ToUInt16(slip,20)*.001f;
                bool block=(slip[13]&32)!=0;
                Verify(CrewTerrain.Numbered(slip,(uint)id) && block==(id==1) && volume>.01f,"journal award "+id);
                int paid;
                if(block) paid=volume>1.5f*IslandStream.OreBlock.Lump?2:1;
                else
                {
                    seam+=volume/game.Goods.Face;
                    int lumps=(int)seam;
                    Verify(lumps>0,"seam paid whole lumps");
                    paid=Math.Min(lumps,OreFlight.Waiting);
                    seam-=lumps;
                }
                var ore=(Matter)slip[14];
                expected.TryGetValue(ore,out var prior);
                expected[ore]=(prior.count+paid,prior.grade+paid*(slip[15]/255f));
                total+=paid;
            }
            var boxes=(data.Cargo??Array.Empty<Shipment>()).Where(c=>c.Kind==FreightKind.Ore).ToArray();
            var boxed=boxes.SelectMany(c=>c.Lumps??Array.Empty<ItemStack>()).ToArray();
            if(OreCase=="boxed" && awards>0)
                Verify(boxes.Single().Id==File.ReadAllText(Marker("box-id")) && Count(boxed)==total,
                    "all awards returned to the original box");
            var slots=(data.Pack??Array.Empty<ItemStack>()).Concat(data.Stores??Array.Empty<ItemStack>()).Concat(data.Stay.WaitingOre??Array.Empty<ItemStack>()).Concat(boxed);
            foreach(var pair in expected)
            {
                var stacks=slots.Where(s=>s.Item==Stuff.Item(pair.Key));
                Verify(stacks.Sum(s=>s.Count)==pair.Value.count && Math.Abs(stacks.Sum(s=>s.Charge)-pair.Value.grade)<.0001,
                    $"journal count and grade for {pair.Key}");
            }
            Debug.Log($"CREW ORE {OreCase} visit {Visit} pack {pack} ship {ship} waiting {waiting} boxed {Count(boxed)} expected {total} seam {data.Stay.Seam}");
            Verify(pack+ship+waiting+Count(boxed)==total && Mathf.Abs(data.Stay.Seam-seam)<.0001f,"each award once");
        }
    }
}
#endif
