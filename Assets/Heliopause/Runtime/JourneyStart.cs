using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // A new journey begins with little on Vesper.
    public sealed partial class Expedition
    {
        // What the ship may carry on such a journey, in kilograms of goods.
        internal const float PoorLoad=1000;
        // A furnace and the post for the cable that feeds it, with 10 blocks left.
        internal const int PoorStock=180;
        // One of each part with a pair of builders takes 95 steel plus six frames.
        internal static int FreeBars(Tool item) => item==Tool.Steel?95+6*HomeShape.FrameKg:Stuff.Bars;
        internal static readonly Tool[] FreeGoods={Tool.Steel,Tool.Glass,Tool.Aluminium,Tool.Wire,Tool.Carbon,Tool.Cells,Tool.Circuits,Tool.Alloy};
        internal bool Poor { get; private set; }

        internal bool Creative => Home?.Ledger.Creative==true;

        internal void StartFailed()
        {
            OpenTitle();
            JourneyError=Journey.CopyFailure;
        }

        internal void Equip(bool poor)
        {
            Poor=poor;
            Home.Ledger.Creative=!poor;
            if(!poor)
            {
                // Keep the starter cargo for pilots who want to use the stores.
                foreach(var item in FreeGoods) Stores.Put(item,FreeBars(item)-Stores.Holds(item),-1);
                return;
            }
            PackLight();
            Home.Ledger.Provision(FreightPeer,PoorStock);
        }

        void PackLight()
        {
            avionics.OpenOreScanner();
            Pack.LoadBelt(true);
            Pack.Stow();
            Stores.Clear();
            // The first suit may already lie in the hold that was just emptied.
            FurnishCloset();
            clues=0;
            // A guest stands beside the clearing that the marks belong to.
            foreach(var (name,latitude,longitude) in LandingSite.Showings(LandingSite.Host))
                Map.AddPlace(OceanWorld.World,latitude,longitude,name,PlaceKind.Ore);
        }

        // The crew's ledger already has its homes and stock. A returning pilot gets his own pack later.
        internal void EquipCrew(bool fresh)
        {
            Poor=!Creative;
            if(Poor && fresh) PackLight();
            firstCrewMorning=Boarding && Poor && fresh;
        }

        bool firstCrewMorning;

        internal void WakeInSwift(float seconds=3.45f)
        {
            if(Hull!=ShipType.Swift || Outside || Seat!=Station.Walking || Crew.Visiting || steps.Overturned) return;
            // Each newcomer has a ship. A returning visitor may already be in it.
            if(Crew.Me!=null)
                foreach(var other in Crew.Pilots)
                    if(other!=Crew.Me && other.Aboard==Crew.Me.Aboard && !other.Frame.Outside &&
                        (other.Frame.Feet-Hull.Deck.BerthApproach).sqrMagnitude<1.7f) return;
            if(!Bunk.Wake(seconds)) return;
            Seat=Station.Berth;
            Bunk.Tick(0,ref yaw,ref pitch);
        }

        internal Matter PinnedOre()
        {
            if(Creative || QuestsHidden || QuestDone(QuestPin)) return Matter.Air;
            return QuestPin switch
            {
                Quest.Iron=>Matter.Iron,
                Quest.Graphite=>Matter.Graphite,
                Quest.Lamp or Quest.Copper or Quest.Canister or Quest.Oil or Quest.Linger or Quest.SuitWorkshop=>QuestOre(QuestPin),
                _=>Matter.Air
            };
        }

        void CreativeWelcome() => Suggest("Use the scanner at the helm to find ore.",()=>!Outside && !InOrbit);
    }

    public readonly partial struct LandingSite
    {
        // The original fixed landing, also used for replays.
        internal const uint First=0x0F1257;

        // Surveyed iron in sight of the helm, then ore at the three map
        // pins. The earlier sites are under water on the new Vesper. Keep
        // each set so a returning pilot can still identify the old marks.
        readonly struct Start
        {
            internal readonly int East,North;
            internal readonly (string name,int east,int north)[] Marks;

            // Continue converts saved angles back to metres. Allow roundoff
            // only for this lookup, leaving the recovered port untouched.
            internal bool Matches(LandingSite at) =>
                at.World==0 && Math.Abs(at.East-East)<1e-4 && Math.Abs(at.North-North)<1e-4;

            internal Start(int east,int north,(int x,int z) copper,(int x,int z) quartz,(int x,int z) graphite)
            {
                (East,North)=(east,north);
                Marks=new[]{ ("Copper",copper.x,copper.z), ("Quartz",quartz.x,quartz.z), ("Graphite",graphite.x,graphite.z) };
            }
        }

        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        static readonly Start[] original={
            new(15824,18600,(-21,-905),(-44,-597),(-233,163)),
            new(3636,-39132,(422,143),(361,-504),(787,85)),
            new(59028,-5204,(-103,-358),(626,-82),(168,896))
        };
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        static readonly Start[] uplands={
            new(-20640,-64364,(-45,-423),(-434,260),(-250,-139)),
            new(7460,46996,(512,-560),(-601,7),(343,-853)),
            new(-35940,-44488,(562,-384),(-110,-144),(762,-350))
        };
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        static readonly Start[] spurs={
            new(-49972,37708,(740,-404),(-9,374),(-1561,2146)),
            new(-49608,26348,(738,994),(-244,-299),(1010,108))
        };
        // Rounded pulse outcrops of Strata.BaySchist, measured on both lands.
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        static readonly Start[] bay={
            new(-49972,37708,(740,-404),(-9,374),(111,590)),
            new(-49608,26348,(738,994),(-244,-299),(-119,682))
        };
        // Leave room beside the exposed sheet for Swift and her ramp.
        static bool SchistClearing(double east,double north,float radius,bool rocks=false)
        {
            foreach(var site in bay)
            {
                var mark=site.Marks[2];
                double x=east-site.East-mark.east, z=north-site.North-mark.north;
                // Keep the vein's exposed flakes at the mark. Trees stay out of
                // the whole clearing, including the rock the player scans.
                double distance=x*x+z*z;
                if(distance<(24+radius)*(24+radius) && (!rocks || distance>=5*5)) return true;
            }
            return false;
        }

        static Start[] Starts=>!OceanWorld.Highland(0)?original:ReliefMap.Revision switch
        {
            > 3 => Array.Empty<Start>(),
            2 or 3 => Strata.BaySchist?bay:spurs, // Same bay, backup clearing and ore marks on both lands.
            _ => uplands
        };
        internal (string name,int east,int north)[] Finds
        {
            get
            {
                foreach(var site in Starts) if(site.Matches(this)) return site.Marks;
                return Array.Empty<(string,int,int)>();
            }
        }

        // The same as places on the globe, of one beginning or of all of them.
        internal static System.Collections.Generic.IEnumerable<(string name,double latitude,double longitude)> Showings(LandingSite? at)
        {
            foreach(var site in Starts)
            {
                if(at is { } here && !site.Matches(here)) continue;
                foreach(var (name,east,north) in site.Marks) yield return (name,(site.East+east)/OceanWorld.RadiusOf(0),(site.North+north)/OceanWorld.RadiusOf(0));
            }
        }

        // Old saves may have rescaled their angles when the planets grew.
        internal static string SurveyName(double latitude,double longitude)
        {
            double radius=OceanWorld.RadiusOf(0);
            foreach(var (name,lat,lon) in Showings(null))
                if(Math.Abs(latitude-lat)*radius<.01 && Math.Abs(longitude-lon)*radius<.01) return name;
            return null;
        }

        static bool Beginning(out LandingSite site)
        {
            site=default;
            if(OceanWorld.World!=0 || Strata.Regional(0)) return false;
            foreach(var start in Starts) if(Appraise(start.East,start.North,out site,out _)) return true;
            Debug.LogWarning("No first place is fit to land on. The journey begins anywhere.");
            return false;
        }

        // A new crew begins where a new journey does, with room for the first guests.
        // Homes from the host's solo flight are not in the ledger yet, so keep well clear of them.
        static bool CrewBeginning(uint seed,LandingSite[] sites,List<HomeSite> buildings)
        {
            if(OceanWorld.World!=0 || Strata.Regional(0)) return false;
            foreach(var start in Starts)
            {
                if(Journey.HomeNear(0,start.East,start.North,250) || BlockedByHome(buildings,start.East,start.North)) continue;
                if(!Appraise(start.East,start.North,out sites[0],out _)) continue;
                (range,cell,survey)=(NearRange,0,seed);
                if(SurveyGroup(sites,1,buildings)==sites.Length) return true;
            }
            return false;
        }
    }

    public static partial class Journey
    {
        // The flight that a new one replaces stays beside it with its date, for whoever clicked too fast.
        const string Former="Journey before ";
        internal const string CopyFailure="Could not copy your saved flight. Check disk space and permissions.";

        internal static bool PrepareStart(Expedition game)
        {
            if(game.TestFlight || (store??=Open())==null) return true;
            // Finish any pending checkpoint before choosing the file to keep.
            // Commit archives newer formats separately.
            bool required=HasFlight;
            return store.NewerVersion || KeepFormer(Root,store.Recovered,required);
        }

        internal static bool KeepFormerCrew(string shelf,out JourneyStore host)
        {
            host=null;
            if(Root is not string root) return true;
            string directory=Path.Combine(root,"Crew",shelf);
            host=new JourneyStore(directory);
            return KeepFormer(directory,host.Recovered,host.Latest!=null);
        }

        static bool KeepFormer(string root,bool recovered=false,bool required=false)
        {
            if(root==null) return !required;
            string file=Path.Combine(root,recovered?"Journey.sav.bak":"Journey.sav");
            try
            {
                string stamp=DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss.fffffff",System.Globalization.CultureInfo.InvariantCulture);
                File.Copy(file,Path.Combine(root,Former+stamp+".sav"));
                return true;
            }
            catch(Exception error) when(!required && (error is FileNotFoundException or DirectoryNotFoundException)) { return true; }
            catch(Exception error) when(error is IOException or UnauthorizedAccessException)
            {
                Debug.LogWarning("The former flight could not be kept. "+error.Message);
                return false;
            }
        }
    }
}
