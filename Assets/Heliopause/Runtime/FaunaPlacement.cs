using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using static Heliopause.FaunaKinds;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    public sealed partial class FaunaField
    {
        // Keepers have their own renderer and no herd species in LifeContract.
        internal const int Hearthkeeper=103;
        const int Fish=100;
        static bool IsFish(int species) => species>=Fish && species<=Fish+2;
        internal const uint HearthSlot=123;
        const int Wickwing=207; // Placement choice only, outside the herd table.
        static readonly int[] choices={Reedhart,Frostback,Riftstalker,Ledgehorn,Ferndiver,Lowmane,Stonepip,Cellarer,Hearthkeeper,Thatchcurl,Fish,Fish+1,Fish+2,Mender,Hemling,Longhand,Thimbleback,Stitchcase,StitchcaseAdult,Galekite,Tuftling,Leafturner,FaunaKinds.Dewneck,Foldray,Pocketbill,Wickwing};
        internal static ReadOnlySpan<int> AnimalChoices => choices;
        internal const uint RimeSlot=122;
        internal static string AnimalName(int species) => species switch {
            int fish when IsFish(fish)=>new MarineContact{Species=(MarineSpecies)(fish-Fish)}.Name,
            Hearthkeeper=>"Hearthkeeper family",Thatchcurl=>"Thatchcurl ring",Cellarer=>"Cellarer town",
            Galekite=>"Galekite colony",Stonepip=>"Stonepip colony",Mender=>"Mender family",Hemling=>"Hemling colony",Longhand=>"Longhand",
            Thimbleback=>"Thimbleback nest",Stitchcase=>"Stitchcase larva",StitchcaseAdult=>"Stitchcase adult",
            Tuftling=>"Tuftling flock with Lowmane",
            Leafturner=>"Leafturner colony",FaunaKinds.Dewneck=>"Dewneck colony",
            Foldray=>"Foldray family",Pocketbill=>"Pocketbill flock",Wickwing=>"Wickwing",
            _=>FaunaModels.Build(species).Name
        };
        internal static bool RimeAnimal(int species) => species is Mender or Hemling or Longhand;
        internal LifeFrost IceWildlife => frost;

        // Tuftlings have no herd seats. The adult carries their shared key,
        // and Tuftlings() raises the same flock on every crew member's field.
        static int PlacementHost(int species) => species==Tuftling?Lowmane:species;

        internal static Vector3 AnimalSize(int species)
        {
            if(species==Foldray) return new Vector3(.38f,.12f,.32f);
            if(species==Wickwing) return new Vector3(.06f,.06f,.06f);
            if(species==Cellarer) return new Vector3(64,.4f,64);
            if(species==Hearthkeeper) return new Vector3(132,2.5f,132);
            if(species==Thatchcurl) return new Vector3(13,.1f,13);
            if(species==Galekite) return new Vector3(260,1,48);
            if(species==Stonepip) return new Vector3(114,.25f,114);
            if(species==Leafturner) return new Vector3(2.8f,.04f,2.8f);
            if(species==FaunaKinds.Dewneck) return new Vector3(16,.9f,16);
            if(species==Mender) return new Vector3(20,2,20);
            if(species==Hemling) return new Vector3(10,1,10);
            if(species==Longhand) return new Vector3(.1f,.1f,2.5f);
            if(IsFish(species))
                return species==Fish+1?new Vector3(3.5f,.48f,3.25f):
                    2*new MarineContact{Species=(MarineSpecies)(species-Fish),Scale=1}.Body;
            if(species==Thimbleback) return new Vector3(1.04f,.15f,1.04f);
            var b=FaunaModels.Build(PlacementHost(species));
            return b.Size*new Vector3(2*b.Girth.x,Mathf.Max(b.Chest.y+b.Girth.y,b.Head.y+b.Cranium.y),
                b.Head.z+b.Cranium.z-b.Chest.z+b.Girth.z);
        }

        uint placementSerial;
        float frameSeconds;
        int measuredFrame=-1;

        // Sample real rendered frames once, even when the field steps several times.
        void MeasureFrame()
        {
            if(measuredFrame==Time.frameCount || Time.timeScale==0 || Time.captureDeltaTime>0) return;
            measuredFrame=Time.frameCount;
            float seconds=Mathf.Min(Time.unscaledDeltaTime,.1f);
            frameSeconds=Mathf.Lerp(frameSeconds,seconds,.05f);
        }

        bool GuestPlacing => game.Crew is {Active:true,IsHost:false};

        static bool Drowning(int species,double x,double z,float floor) =>
            HasSea(World) && !DryPit(x,z) && Depth(x,z,floor)>FaunaModels.Build(species).Head.y*FaunaModels.Build(species).Size;

        // Use attended simulation time, never elapsed journey time. A wader
        // that gets its head back above water can recover on the bank.
        void Exposure(int index,float dt)
        {
            ref var a=ref animals[index];
            ref var p=ref a.pose;
            float limit=!HasAir(world)?15:Drowning(p.Species,p.East,p.North,a.ground)?60:
                !LifeNiche.Native(p.Species,world)?300:0;
            a.exposure=Mathf.Clamp01(a.exposure+(limit>0?dt/limit:-dt/30));
            if(a.exposure>=1) Collapse(index,default,default,dt,hardship:true);
        }

        internal string AnimalSite(int species,Place point,out string warning,float heading=0) =>
            AnimalSite(species,point,out warning,heading,out _,out _,out _,out _);

        string AnimalSite(int species,Place point,out string warning,float heading,out ShoreSite site,out LifeSite cliff,out FeedingSite bed,out WickNest nest)
        {
            nest=null;
            bed=default;
            cliff=default;
            site=default;
            warning=null;
            if(GuestPlacing) return "Only the host can place animals";
            if(Array.IndexOf(choices,species)<0) return "Animal unavailable";
            bool feedingAnimal=species is Leafturner or FaunaKinds.Dewneck;
            if((!feedingAnimal && species!=Cellarer && !RimeAnimal(species) && world!=World) || point.World!=World || game.InOrbit || game.Route.Active || game.Lost)
                return "Choose nearby ground";
            if(!float.IsFinite(heading)) return "Choose a direction";
            if(frameSeconds>1f/30) return "Below 30 frames per second. Wait or remove an animal";
            if(feedingAnimal) return FeedingGround(species,point,out warning,out bed);
            if(RimeAnimal(species))
            {
                if(World!=LifeLake.Home) return "Only on Rime";
                if(frost==null) return "Choose a nearby lake mouth";
                return frost.Site(species,point,out _,out warning);
            }
            if(species==Cellarer)
            {
                if(World!=Ochre) return "Only on Ochre";
                warning="Stay over 25 m from every hole for three quiet minutes";
                return Colonies.CellarSite(point.East,point.North);
            }
            double x=point.East,z=LifeLand.Nearest(point.North,eyeZ);
            if(Away(x,z)>ActShy || !TryFloor(x,z,out float y)) return "Choose nearby ground";
            if(species is Foldray or Pocketbill or Wickwing)
            {
                if(world!=0) return "Only on Vesper";
                if(y+OpenOcean.Draft<Waterline(x,z)) return "Choose dry ground";
                if(species==Foldray) return RaySite(x,z,y,out warning);
                if(species==Pocketbill)
                {
                    warning="Step back to let the flock come out";
                    return BillSite(x,z,out _,out _);
                }
                warning="Flies at dusk in calm, warm weather";
                return WickSite(x,z,out nest);
            }
            if(species==Galekite)
            {
                if(!LifeNiche.Native(species,world)) return "Only on Vesper";
                if(y+OpenOcean.Draft<Waterline(x,z)) return "Choose dry ground";
                if(!LifeAtlas.Cliff(x,z,LifeLand.Slope(x,z),ref cliff) || cliff.Height+OpenOcean.Draft-Waterline(x,z)<8)
                    return "Choose a steep cliff high above the water";
                if(Blocked(x,z,y,1) || GroundLedger.Disturbed(x,z)) return "Needs an open cliff face";
                warning="Galekites roam for kilometres by day and roost here at night";
                return Kites.RoostSite(x,z);
            }
            if(species is Thimbleback or Stitchcase or StitchcaseAdult)
                return world==0?ShoreHabitat(species,x,z,out site):"Only on Vesper";
            if(IsFish(species))
                return game.Marine.Release((MarineSpecies)(species-Fish),point,heading,0,out warning);
            if(species is Hearthkeeper or Thatchcurl)
            {
                if(world!=2) return "Only on Lumen";
                if(y+OpenOcean.Draft<Waterline(x,z)) return "Choose dry ground";
                if(Hearths==null) return "Choose nearby ground";
                if(Hearths.PlacedCount==2) return "Two Hearthkeeper families already nearby";
                warning=species==Thatchcurl?"Includes a Hearthkeeper family 44 m behind the ring":"Back away 27 m to let workers return";
                if(Blocked(x,z,y,4)) return "Needs more room";
                return HearthRange.CheckAim(species,x,z);
            }
            if(species==Stonepip)
            {
                if(!LifeNiche.Native(species,world)) return "Only on Vesper";
                if(y+OpenOcean.Draft<Waterline(x,z)) return "Choose dry ground";
                warning="Back away 46 m from the burrows to see them emerge by day";
                if(Blocked(x,z,y,.25f)) return "Needs more room";
                return Colonies.TownSite(x,z);
            }
            // The flock simulation only runs on Lumen.
            if(species==Tuftling && !LifeNiche.Native(Lowmane,world)) return "Only on Lumen";
            species=PlacementHost(species);
            if(Count>=Capacity) return "Too many animals nearby";
            bool submerged=HasSea(world) && Depth(x,z,y)>0;
            if(!submerged && HasAir(world) && !Holds(species,x,z,out _,out _)) return "Needs firm footing";
            float size=FaunaModels.Build(species).Size;
            if(Occupied(x,z,0,1.4f*size) || Blocked(x,z,y,size)) return "Needs more room";
            if(!HasAir(world)) warning="Vacuum will kill it";
            else if(Drowning(species,x,z,y)) warning="It can drown here";
            else if(!LifeNiche.Native(species,world)) warning="Cannot survive this climate";
            else if(LifeLand.Sample(x,z,out var ground) && !LifeNiche.Allowed(species,world,in ground))
                warning="Outside its usual habitat";
            return null;
        }

        internal string PlaceAnimal(int species,Place point,float heading,out uint key)
        {
            key=0;
            string why=AnimalSite(species,point,out _,heading,out var shoreSite,out var cliff,out var bed,out var nest);
            if(why!=null) return why;
            double now=LifeClock.Now;
            if(species==Foldray)
            {
                do key=(LifeHash.Of(++placementSerial,(uint)now)&~127u)|116u;
                while(PlacedRay(key)!=null);
                var family=new FoldrayFamily {cell=((int)(key>>16),(int)(key&65535)),
                    bed=(point.East,LifeLand.Nearest(point.North,eyeZ))};
                placedRays.Add(new RayHome {key=key,family=family,heading=heading,report=float.PositiveInfinity});
                return null;
            }
            if(species==Pocketbill)
            {
                why=BillSite(point.East,LifeLand.Nearest(point.North,eyeZ),out var flock,out var root);
                if(why!=null) return why;
                key=(LifeHash.Of(++placementSerial,(uint)now)&~127u)|117u;
                flock.call=new BillCall{key=key,root=root,start=now};
                return null;
            }
            if(species==Wickwing)
            {
                key=nest.key=(LifeHash.Of(++placementSerial,(uint)now)&~127u)|107u;
                wickNests.Add(nest);
                return null;
            }
            if(species is Leafturner or FaunaKinds.Dewneck)
            {
                bed.key=key=(LifeHash.Of(++placementSerial,(uint)now)&~127u)|118u;
                feedingWorld=World;
                feedingSeed=Seed(World);
                feedingGuest=false;
                feeding.Add(bed);
                return null;
            }
            if(species==Galekite)
            {
                uint roost=(LifeHash.Of(++placementSerial,(uint)now)&~127u)|KiteField.RoostSlot;
                if(!Kites.SettleRoost(cliff,roost)) return "Choose another cliff";
                key=roost;
                return null;
            }
            if(RimeAnimal(species))
            {
                uint id;
                do id=(LifeHash.Of(++placementSerial,(uint)now)&~127u)|RimeSlot;
                while(frost.HasKey(id));
                return frost.Add(species,point,id,out key);
            }
            if(species is Hearthkeeper or Thatchcurl)
            {
                uint family=(LifeHash.Of(++placementSerial,(uint)now)&~127u)|HearthSlot;
                var aim=new LifeSite{Species=species,East=Spacing*Math.Round(point.East/Spacing),
                    North=Spacing*Math.Round(LifeLand.Nearest(point.North,eyeZ)/Spacing),Heading=heading*Mathf.Deg2Rad};
                var home=HearthRange.Planted(aim,family);
                if(home==null) return "Needs level moss with room for eight trails";
                if(!TryFloor(home.East,home.North,out float ground) || Blocked(home.East,home.North,ground,4) ||
                    GroundLedger.Opened(2,home.East,home.North,7) || ImpactField.Intersects(2,home.East-7,home.North-7,home.East+7,home.North+7))
                    return "Needs clear ground for the hearth";
                if(species==Thatchcurl && home.Thatchcurls(0,Math.Floor(game.EcologyTime/60)*60)==0)
                    return "Needs damp peat with enough litter and frost-free nights";
                if(!Hearths.Settle(home,aim)) return "Too close to another hearth";
                key=family;
                return null;
            }
            if(species==Cellarer)
            {
                for(int attempt=0;attempt<12;attempt++)
                {
                    uint seed=(LifeHash.Of(++placementSerial,(uint)now)&~127u)|124u;
                    if(!Colonies.DigCellar(point.East,point.North,seed,heading*Mathf.Deg2Rad)) continue;
                    key=seed;
                    return null;
                }
                return "Needs a wider stretch of undisturbed sand";
            }
            if(shoreSite.fern!=0 || shoreSite.slot!=0)
            {
                do key=(LifeHash.Of(++placementSerial,(uint)now)&~127u)|ShoreSlot;
                while(ShoreIndex(key)>=0);
                shoreReport=0;
                shoreSite.key=key;
                shore[shoreCount++]=shoreSite;
                surveyAt=0;
                return null;
            }
            if(species==Stonepip)
            {
                uint town=(LifeHash.Of(++placementSerial,(uint)now)&~127u)|126u;
                var site=new LifeSite{East=point.East,North=LifeLand.Nearest(point.North,eyeZ),Heading=heading*Mathf.Deg2Rad};
                if(!Colonies.SettleTown(site,town,eyeX,eyeZ)) return "Needs more open ground for burrows";
                key=town;
                return null;
            }
            species=PlacementHost(species);
            // Surveyed herds leave slot 127 free. Give each newcomer a
            // separate unscripted band and a real seat the crew can reconstruct.
            for(int attempt=0;attempt<32;attempt++)
            {
                uint roll=LifeHash.Of(++placementSerial,(uint)now);
                if(IsFish(species))
                {
                    // Disjoint from herd keys, including after a crew handoff.
                    uint school=(roll&~PlacedSlot)|MarineContact.ReleaseSlot;
                    if(game.Marine.HasGroup(school)) continue;
                    string reason=game.Marine.Release((MarineSpecies)(species-Fish),point,heading,school,out _);
                    if(reason==null) key=school;
                    return reason;
                }
                uint group=roll|PlacedSlot;
                // A single back has just two perches when the alarm sounds.
                if(species==Lowmane && TuftlingFlock.Size(group)>2) continue;
                if(LifeLedger.Of(group)!=null || AlreadyPlaced(group)) continue;
                var p=new FaunaContact{Herd=group,Species=species};
                if(!FaunaPopulation.Profile(ref p,now) || p.Age!=FaunaAge.Adult || Live(p.Id)>=0) continue;
                p.Rank=0;
                p.Sentinel=false;
                p.Role=p.Predator?FaunaRole.Hunter:FaunaRole.Leader;
                Place(p,point.East,LifeLand.Nearest(point.North,eyeZ),heading*Mathf.Deg2Rad);
                key=group;
                return null;
            }
            return "No adult available";
        }

        // Keep the fern identity for hunts and claims. Only the placement
        // handle belongs to Creative. One nest per sedge catchment as in Gather.
        const uint ShoreSlot=119;
        const int ShoreLimit=12;
        struct ShoreSite
        {
            internal uint key,fern;
            internal Vector2Int cell;
            internal byte slot,stem;
            internal float turn;
            internal double emerge;
        }
        readonly ShoreSite[] shore=new ShoreSite[ShoreLimit];
        int shoreCount;
        float shoreReport;

        int ShoreIndex(uint key)
        {
            for(int i=0;i<shoreCount;i++) if(shore[i].key==key) return i;
            return -1;
        }

        uint ShoreFern(int x,int z)
        {
            for(int i=0;i<shoreCount;i++)
                if(shore[i].fern!=0 && shore[i].cell.x==x && shore[i].cell.y==z) return shore[i].fern;
            return 0;
        }

        string ShoreHabitat(int species,double x,double z,out ShoreSite site)
        {
            site=default;
            if(shoreCount>=ShoreLimit) return "Too many shore animals nearby";
            if(!flora || !flora.Foraging) return "Choose nearby ground";
            if(species!=Thimbleback) return ReedSite(x,z,species==StitchcaseAdult,out site);
            if(Away(x,z)>15 || !flora.PairShelter(x,z,out _,out _,out var nest) || nest.key==0 ||
                flora.EmptyBank(seed,nest.key)) return "Choose a wet marsh fern near Ribbon Sedge";
            var cell=nest.cell;
            var pair=flora.Sleepers;
            if(ShoreFern(cell.x,cell.y)!=0 || flora.Bank(cell.x,cell.y,out _) ||
                pair.awake && DistanceSq(pair.bedEast-nest.east,pair.bedNorth-nest.north)<.36f)
                return "Thimblebacks already live here";
            if(Blocked(nest.east,nest.north,nest.ground,.18f)) return "Needs more room";
            site.fern=nest.key;
            site.cell=cell;
            return null;
        }

        void DropShore(int index)
        {
            shore[index]=shore[--shoreCount];
            surveyAt=0;
        }

        void UpdateShore()
        {
            if(shoreCount==0) return;
            if(shoreReport>0 && (!GuestPlacing || Time.unscaledTime>shoreReport))
            {
                shoreCount=0;
                shoreReport=0;
                surveyAt=0;
                return;
            }
            if(GuestPlacing) return;
            for(int i=shoreCount-1;i>=0;i--)
            {
                ref var s=ref shore[i];
                if(s.fern!=0 ? flora && flora.EmptyBank(seed,s.fern) :
                    LifeClock.Now-s.emerge>=.375*ReliefOutlet.Year) DropShore(i);
            }
        }

        void AimShore(Ray ray,ref float limit,ref uint key)
        {
            float nearest=limit;
            uint hit=key;
            void Test(uint handle,Vector3 at,float size)
            {
                if(!new Bounds(at,Vector3.one*size).IntersectRay(ray,out float d) || d>nearest) return;
                nearest=d;
                hit=handle;
            }
            for(int i=0;i<shoreCount;i++)
            {
                var s=shore[i];
                if(s.slot!=0)
                {
                    ref var target=ref caseTargets[s.slot];
                    if(target.key!=s.key || Time.frameCount-target.frame>1) continue;
                    Test(s.key,target.shell,.09f);
                    if(target.alive) Test(s.key,target.adult,.09f);
                    continue;
                }
                for(int j=0;j<banks;j++)
                {
                    ref var nest=ref nests[j];
                    if(nest.key!=s.fern || flora.EmptyBank(seed,nest.key)) continue;
                    if(TryFloor(nest.east,nest.north,out float y))
                        Test(s.key,inverse*Relative(nest.east,nest.north,y),.58f);
                    for(int k=2*j;k<2*j+2;k++)
                        if(pairPoses[k].Id!=0) Test(s.key,BankPosition(pairPoses[k]),.21f);
                }
            }
            limit=nearest;
            key=hit;
        }

        bool AlreadyPlaced(uint key)
        {
            for(int i=0;i<Count;i++) if(animals[i].pose.Herd==key) return true;
            return false;
        }

        internal uint PlacedAnimalAt(Ray ray,float distanceToObstruction)
        {
            if(World==LifeLake.Home) return frost?.Aimed(ray,distanceToObstruction)??0;
            uint key=game.Marine.AimRelease(ray,ref distanceToObstruction);
            void Hit(in FaunaContact p)
            {
                if(p.Forward==Vector3.zero) return;
                var b=FaunaModels.Build(p.Species);
                var local=Quaternion.Inverse(Quaternion.LookRotation(p.Forward,p.Normal));
                var aim=new Ray(local*(ray.origin-p.Position),local*ray.direction);
                var body=new Bounds(b.Chest*p.Scale,2*p.Scale*b.Girth);
                if(!body.IntersectRay(aim,out float d) || d>distanceToObstruction) return;
                distanceToObstruction=d;
                key=p.Herd;
            }
            foreach(var home in placedRays)
            {
                var f=home.family;
                if(DistanceSq(eyeX-f.E,eyeZ-f.N)>32*32 || !TryGround(f.E,f.N,out float h)) continue;
                var lip=inverse*Relative(f.E,f.N,h+FoldrayNest.Lip.y);
                var local=Quaternion.Inverse(inverse*Quaternion.Euler(0,home.heading,0));
                var aim=new Ray(local*(ray.origin-lip)+FoldrayNest.Lip,local*ray.direction);
                var nest=new Bounds(new Vector3(0,.05f,-.06f),AnimalSize(Foldray));
                if(nest.IntersectRay(aim,out float d) && d<=distanceToObstruction)
                {
                    distanceToObstruction=d;
                    key=home.key;
                }
                if(f.Flying && f.flierPosition is Vector3 at &&
                    new Bounds(at,Vector3.one*.09f).IntersectRay(ray,out d) && d<=distanceToObstruction)
                {
                    distanceToObstruction=d;
                    key=home.key;
                }
            }
            foreach(var flock in pocketbills.Values)
                flock.Aim(ray,ref distanceToObstruction,ref key);
            foreach(var nest in wickNests)
            {
                if(!nest.visible) continue;
                if(new Bounds(nest.body,Vector3.one*.06f).IntersectRay(ray,out float d) && d<=distanceToObstruction)
                {
                    distanceToObstruction=d;
                    key=nest.key;
                }
                if(new Bounds(nest.tube,Vector3.one*.08f).IntersectRay(ray,out d) && d<=distanceToObstruction)
                {
                    distanceToObstruction=d;
                    key=nest.key;
                }
            }
            uint bed=AimedFeedingSite(ray,ref distanceToObstruction);
            if(bed!=0) key=bed;
            for(int i=0;i<Count;i++)
                if(animals[i].placed) Hit(in animals[i].pose);
            foreach(var bird in TuftlingEyes)
                if((bird.Herd&PlacedSlot)==PlacedSlot && AlreadyPlaced(bird.Herd)) Hit(in bird);
            if(kites!=null) kites.Aim(ray,ref distanceToObstruction,ref key,east,north,height,inverse);
            AimShore(ray,ref distanceToObstruction,ref key);
            uint family=Hearths?.AimedHome(ray,distanceToObstruction)??0;
            if(family!=0) return family;
            uint town=World==Ochre
                ? colonies?.AimedCellar(ray,distanceToObstruction)??0
                : colonies?.AimedTown(ray,distanceToObstruction,east,north,height,inverse)??0;
            return town!=0?town:key;
        }

        // Only the host chooses the sites. The ordinary town clock supplies
        // the animals even for a guest who walks into range later.
        internal void FollowTowns(ReadOnlySpan<uint> keys,Span<LifeSite> sites)
        {
            if(world!=0) return;
            var towns=Colonies;
            for(int i=towns.Count-1;i>=0;i--)
            {
                var t=towns[i];
                if(!t.placed) continue;
                if(keys.IndexOf(t.key)<0) towns.RemoveTown(t.key);
                else t.report=Time.unscaledTime;
            }
            for(int i=0;i<keys.Length;i++)
            {
                sites[i].North=LifeLand.Nearest(sites[i].North,eyeZ);
                towns.SettleTown(sites[i],keys[i],eyeX,eyeZ,true);
            }
        }

        // The drift and the rim supply the orientation, food and population.
        // Only their addresses travel. No extra herd seats or saved animals.
        internal struct FeedingSite
        {
            internal uint key;
            internal double x,z;
        }
        internal const int FeedingLimit=9;
        internal readonly System.Collections.Generic.List<FeedingSite> feeding=new(FeedingLimit);
        int feedingWorld;
        uint feedingSeed;
        float feedingReport;
        bool feedingGuest;

        void CheckFeedingSites()
        {
            if(feeding.Count==0) return;
            if(World!=feedingWorld || Seed(World)!=feedingSeed || GuestPlacing!=feedingGuest ||
                game.InOrbit || game.Route.Active || game.Lost || game.OverGround>60 ||
                feedingGuest && Time.unscaledTime-feedingReport>2)
            {
                feeding.Clear();
                return;
            }
            if(feedingGuest) return;
            for(int i=feeding.Count-1;i>=0;i--)
            {
                var site=feeding[i];
                if(DistanceSq(site.x-game.Latitude*Radius,ImpactField.Wrap(World,site.z-game.SurfaceAngle*Radius))>60*60)
                    feeding.RemoveAt(i);
            }
        }

        internal void FollowFeedingSites(ReadOnlySpan<FeedingSite> sites)
        {
            feeding.Clear();
            feedingWorld=World;
            feedingSeed=Seed(World);
            feedingReport=Time.unscaledTime;
            feedingGuest=true;
            foreach(var site in sites) feeding.Add(site);
        }

        uint FeedingKey(double x,double z)
        {
            foreach(var site in feeding)
                if(Math.Abs(site.x-x)<.1 && Math.Abs(ImpactField.Wrap(World,site.z-z))<.1) return site.key;
            return 0;
        }

        string FeedingGround(int species,Place point,out string warning,out FeedingSite site)
        {
            warning=null;
            site=default;
            bool leaves=species==Leafturner;
            if(World!=(leaves?0:Ochre)) return leaves?"Only on Vesper":"Only on Ochre";
            if(!flora || game.OverGround>60) return "Choose nearby ground";
            if(feeding.Count>=FeedingLimit) return "Too many colonies nearby";
            if(leaves)
            {
                var litter=flora.Litter(out var bed,out float radius);
                double dz=ImpactField.Wrap(World,point.North-bed.z);
                if(!litter || Math.Abs(point.Level-bed.y)>.45 || DistanceSq(point.East-bed.x,dz)>radius*radius)
                    return "Aim at wet Tidewillow leaves in a cave";
                leafturners??=new Leafturners(game);
                leafturners.Settle(litter,bed,radius);
                if(!leafturners.Room) return "No spare wet leaves";
                site=new FeedingSite{x=bed.x,z=bed.z};
                warning="Stand still and turn your light aside";
            }
            else
            {
                float best=2.85f*2.85f;
                bool found=false;
                foreach(var rim in flora.rims)
                {
                    if(rim?.spare==null) continue;
                    foreach(var neck in rim.spare)
                    {
                        float d=DistanceSq(point.East-neck.east,ImpactField.Wrap(World,point.North-neck.north));
                        if(d>=best || Math.Abs(point.Level-neck.ground)>1) continue;
                        best=d;
                        found=true;
                        site=new FeedingSite{x=rim.x,z=rim.z};
                    }
                }
                if(!found) return "Aim at unoccupied Dawnflush on a salt pan rim";
                warning="Watch from 12 to 16 m as mornings warm to 5 °C";
            }
            return FeedingKey(site.x,site.z)==0?null:"Colony already placed here";
        }

        uint AimedFeedingSite(Ray ray,ref float distance)
        {
            if(feeding.Count==0 || !flora) return 0;
            var turn=game.Rotation;
            var aim=new Ray(turn*ray.origin,turn*ray.direction);
            Vector3 Local(double x,double z,float y) => new((float)(x-game.Latitude*Radius),
                y-game.Local.Position.y,(float)ImpactField.Wrap(World,z-game.SurfaceAngle*Radius));
            if(World==0)
            {
                if(!flora.Litter(out var bed,out float radius)) return 0;
                uint placed=FeedingKey(bed.x,bed.z);
                if(placed==0) return 0;
                var centre=Local(bed.x,bed.z,(float)bed.y);
                if(!new Bounds(centre,new Vector3(2*radius,.3f,2*radius)).IntersectRay(aim,out float hit) ||
                    hit>distance) return 0;
                var delta=aim.GetPoint(hit)-centre;
                if(delta.x*delta.x+delta.z*delta.z>radius*radius) return 0;
                distance=hit;
                return placed;
            }
            uint key=0;
            foreach(var rim in flora.rims)
            {
                if(rim?.spare==null) continue;
                uint placed=FeedingKey(rim.x,rim.z);
                if(placed==0) continue;
                foreach(var neck in rim.spare)
                {
                    var basePoint=Local(neck.east,neck.north,neck.ground);
                    var along=neck.forward.normalized;
                    var local=Quaternion.Inverse(Quaternion.LookRotation(along,neck.normal));
                    var test=new Ray(local*(aim.origin-basePoint),local*aim.direction);
                    var bounds=FaunaModels.Build(FaunaKinds.Dewneck).MotionBounds.Value;
                    if(!bounds.IntersectRay(test,out float hit) || hit>distance) continue;
                    distance=hit;
                    key=placed;
                }
            }
            return key;
        }

        // A full report includes the current flights, including for a late guest.
        const int RayLimit=6;
        readonly List<RayHome> placedRays=new();
        readonly Dictionary<(int,int),bool> wildSites=new();

        RayHome PlacedRay(uint key)
        {
            foreach(var home in placedRays) if(home.key==key) return home;
            return null;
        }

        string RaySite(double x,double z,float y,out string warning)
        {
            warning=null;
            if(!MeadowPair.Arrived || flora==null || DistanceSq(x-eyeX,z-eyeZ)>32*32) return "Choose closer ground";
            if(placedRays.Count>=RayLimit) return "Six Foldray families already placed";
            if(y<3 || !Support(x,z,out _,out var up) || up.y<.98f || GroundLedger.Disturbed(x,z))
                return "Needs level ground above the beach";
            if(Blocked(x,z,y,.2f)) return "Needs more room";
            const int side=FloraField.RaySide;
            bool Near(double e,double n) => DistanceSq(x-e,z-n)<side*side;
            const string crowded="Leave 40 m between Foldray nests";
            var pair=flora.Sleepers;
            if(pair.Family && pair.awake && pair.seed==seed && Near(pair.bedEast,pair.bedNorth)) return crowded;
            foreach(var home in placedRays) if(Near(home.family.E,home.family.N)) return crowded;
            var old=FoldrayFamily.Here?LifeLedger.Foldrays:null;
            bool Vacant((int,int) cell) => pair.Family && pair.Origin==cell || flora.pairs.Spent(seed,FoldrayFamily.Key(cell));
            if(old!=null && !Vacant(old.cell) && Near(old.E,old.N)) return crowded;
            // The feeding disc can reach beyond the 32 m visible family cache.
            int a=(int)Math.Floor(x/side),b=(int)Math.Floor(z/side);
            for(int i=a-1;i<=a+1;i++)
            for(int j=b-1;j<=b+1;j++)
            {
                double e=(i+.5)*side,n=(j+.5)*side;
                if(!Near(e,n) || Vacant((i,j))) continue;
                if(old!=null && DistanceSq(FoldrayFamily.East-e,FoldrayFamily.North-n)<side*side) continue;
                if(LifeLedger.Meadows.ContainsKey((i,j))) return crowded;
                if(!wildSites.TryGetValue((i,j),out bool wild))
                    wildSites[(i,j)]=wild=FloraField.FoldrayMeadow(i,j).size>0;
                if(wild) return crowded;
            }
            warning="Flights need open Knotbloom and calm, warm daylight";
            return null;
        }

        internal int PlacedRayCount => placedRays.Count;

        internal void WritePlacedRays(BinaryWriter writer)
        {
            writer.Write((byte)placedRays.Count);
            foreach(var home in placedRays)
            {
                writer.Write(home.key);
                writer.Write(home.family.E);
                writer.Write(home.family.N);
                writer.Write(home.heading);
                home.family.Write(writer);
            }
        }

        internal bool FollowPlacedRays(BinaryReader reader)
        {
            int count=reader.ReadByte();
            if(count>RayLimit) return false;
            var incoming=new List<RayHome>(count);
            for(int i=0;i<count;i++)
            {
                uint key=reader.ReadUInt32();
                double x=reader.ReadDouble(),z=reader.ReadDouble();
                float heading=reader.ReadSingle();
                var family=FoldrayFamily.Read(reader);
                if((key&127)!=116 || !double.IsFinite(x) || !double.IsFinite(z) ||
                    !float.IsFinite(heading) || family==null) return false;
                family.bed=(x,LifeLand.Nearest(z,eyeZ));
                incoming.Add(new RayHome {key=key,family=family,heading=heading,report=Time.unscaledTime});
            }
            if(reader.BaseStream.Position!=reader.BaseStream.Length) return false;
            foreach(var home in placedRays) home.search?.Dispose();
            placedRays.Clear();
            placedRays.AddRange(incoming);
            return true;
        }

        internal string RemoveAnimal(uint key)
        {
            if(GuestPlacing) return "Only the host can remove animals";
            var home=PlacedRay(key);
            if(home!=null)
            {
                home.search?.Dispose();
                placedRays.Remove(home);
                return null;
            }
            foreach(var flock in pocketbills.Values)
                if(key!=0 && flock.call.key==key)
                {
                    flock.call=default;
                    return null;
                }
            for(int i=0;i<wickNests.Count;i++)
                if(wickNests[i].key==key)
                {
                    wickNests.RemoveAt(i);
                    return null;
                }
            for(int i=0;i<feeding.Count;i++)
                if(feeding[i].key==key)
                {
                    feeding.RemoveAt(i);
                    return null;
                }
            if(kites?.RemoveRoost(key)==true) return null;
            if(frost?.Undo(key)==true) return null;
            if(Hearths?.RemoveHome(key)==true) return null;
            if(colonies?.RemoveCellar(key)==true) return null;
            int index=ShoreIndex(key);
            if(index>=0)
            {
                DropShore(index);
                return null;
            }
            if(colonies?.RemoveTown(key)==true) return null;
            for(int i=0;i<Count;i++)
                if(animals[i].placed && animals[i].pose.Herd==key)
                {
                    Detector.Forget(animals[i].pose.Id);
                    Remove(i);
                    return null;
                }
            return game.Marine.RemoveRelease(key)?null:"Animal no longer here";
        }
    }

    public sealed partial class MarineField
    {
        internal bool HasGroup(uint key)
        {
            for(int i=0;i<Count;i++) if(animals[i].contact.Group==key) return true;
            return false;
        }

        // A zero key previews exactly the same stroke and clearance as release.
        internal string Release(MarineSpecies kind,Place point,float heading,uint key,out string warning)
        {
            warning=null;
            if(world!=World) return "Choose nearby ground";
            // A full reef can have schools far beyond the 100 m draw range.
            // Reuse a hidden wild slot without evicting a player's release.
            int slot=Count;
            if(slot==Capacity)
            {
                float far=100*100;
                for(int i=0;i<Count;i++)
                {
                    ref var q=ref animals[i].contact;
                    float distance=Square(q.East-eyeX,q.North-eyeZ);
                    if(q.Placed || distance<=far) continue;
                    far=distance;
                    slot=i;
                }
                if(slot==Capacity) return "Too many swimmers nearby";
            }
            double x=point.East,z=LifeLand.Nearest(point.North,eyeZ);
            if(Square(x-eyeX,z-eyeZ)>100*100 || !Bed(x,z,out float floor)) return "Choose nearby ground";
            var dir=Direction(heading*Mathf.Deg2Rad);
            var p=new MarineContact{Id=key,Group=key,Species=kind,Scale=1,East=x,North=z,Phase=Tau*Unit(key>>16)};
            var body=p.Body;
            float radius=Mathf.Max(body.x,body.z);
            float y=floor+body.y;
            if(HasSea(world) && !HasSeaLife(world) && Count==0)
                waves.Sample(east,north,game.weather.Airflow,game.weather.Airflow.SeaTime);
            if(HasSea(world) && !DryPit(x,z) && WaterColumn(p,dir,x,z,out float bottom,out float top))
            {
                y=Mathf.Clamp((float)point.Level,bottom,top);
                if(!HasSeaLife(world)) warning="Cannot survive in this sea";
            }
            else
            {
                p.Stranded=true;
                warning=!HasAir(world)?"Vacuum will kill it":"Stranded here, it will die";
            }
            if(OverlapsRock(x,z,radius)) return "Needs more room";
            for(int i=0;i<Count;i++)
            {
                ref var a=ref animals[i];
                var other=a.contact.Body;
                float gap=radius+Mathf.Max(other.x,other.z);
                if(Mathf.Abs(y-a.y)<body.y+other.y &&
                    Square(x-a.contact.East,z-a.contact.North)<gap*gap) return "Needs more room";
            }
            if(key!=0)
            {
                animals[slot]=new Swimmer{contact=p,heading=dir,homeX=x,homeZ=z,y=y,turn=1,offset=p.Phase};
                if(slot==Count) Count++;
            }
            return null;
        }

        internal uint AimRelease(Ray ray,ref float distance)
        {
            uint key=0;
            for(int i=0;i<Count;i++)
            {
                ref var p=ref animals[i].contact;
                if(!p.Placed || p.Forward==Vector3.zero) continue;
                var local=Quaternion.Inverse(Quaternion.LookRotation(p.Forward,p.Up));
                var aim=new Ray(local*(ray.origin-p.Position),local*ray.direction);
                if(!new Bounds(Vector3.zero,2*p.Body).IntersectRay(aim,out float d) || d>distance) continue;
                distance=d;
                key=p.Group;
            }
            return key;
        }

        internal bool RemoveRelease(uint key)
        {
            for(int i=0;i<Count;i++)
                if(animals[i].contact.Placed && animals[i].contact.Group==key)
                {
                    animals[i]=animals[--Count];
                    return true;
                }
            return false;
        }
    }

    // A mouth already has wild residents. Reserve one additional family,
    // grazing band or bore there, leaving the original inhabitants in place.
    internal sealed partial class LifeFrost
    {
        internal const int Limit=16;
        internal readonly struct Addition
        {
            internal readonly uint Key,Mouth;
            internal readonly int Species;
            internal Addition(uint key,uint mouth,int species) => (Key,Mouth,Species)=(key,mouth,species);
        }
        readonly List<Addition> additions=new();
        readonly List<(uint key,Bounds body)> targets=new();
        float expires=float.PositiveInfinity;

        uint AtMouth(uint mouth,int species)
        {
            foreach(var a in additions) if(a.Mouth==mouth && a.Species==species) return a.Key;
            return 0;
        }

        internal bool HasKey(uint key)
        {
            foreach(var a in additions) if(a.Key==key) return true;
            return false;
        }

        internal string Site(int species,Place point,out uint mouth,out string warning)
        {
            mouth=0;
            warning=null;
            if(additions.Count>=Limit) return "Too many Rime animals nearby";
            bool family=species==FaunaKinds.Mender;
            var lake=LifeLake.Nearest(point.East,point.North,6,out var m);
            if(lake==null || m.Tower!=family || (Root(m.East,m.North,m.Height)-game.eyes.transform.position).sqrMagnitude>50*50)
                return family?"Aim at the foot of an ice tower":"Aim inside a tidal hall";
            if(AtMouth(m.Seed,species)!=0) return "Already placed here";
            var tide=lake.Tide(BinarySystem.Time);
            if(family)
            {
                if(Math.Abs(point.Level-m.Height)>3 || !collars.TryGetValue(m.Seed,out var c) || c.count==0 ||
                    Homes.Inside(LifeLake.Home,m.East,m.North,2)>0) return "Needs a frosted tower base";
                warning="Workers emerge in mild, calm daylight on an outward tide";
            }
            else
            {
                double level=point.Level-m.Height+LifeLake.Hall;
                if(level<RimePit.Bed-.5 || level>RimePit.Roof+.5 || hem==null || hem.herd.Mouth.Seed!=m.Seed ||
                    hem.herd.Count<2 || Array.FindIndex(hem.wall,r=>r>0)<0) return "Enter a tidal hall with Tidefelt";
                if(species==FaunaKinds.Longhand)
                {
                    var axis=Root(m.East,m.North,m.Height+BoreHeight-LifeLake.Hall);
                    if(Wall(axis,WallPoint(m,Mathf.PI-BoreAngle,1,0),out _)<=0) return "Needs an intact ledge wall";
                    warning=tide.Out(m.Set) && BinarySystem.Time-tide.Start<7200?
                        "Watch the opposite ledge":"Hunts in the first two hours of outward flow";
                }
                else warning=tide.Out(m.Set)?"Keep still to hear them rasp":"Underwater while the hall draws air in";
            }
            mouth=m.Seed;
            return null;
        }

        internal string Add(int species,Place point,uint id,out uint key)
        {
            key=0;
            string why=Site(species,point,out uint mouth,out _);
            if(why!=null) return why;
            expires=float.PositiveInfinity;
            additions.Add(new Addition(id,mouth,species));
            key=id;
            return null;
        }

        internal bool Undo(uint key)
        {
            for(int i=0;i<additions.Count;i++)
                if(additions[i].Key==key) { additions.RemoveAt(i); return true; }
            return false;
        }

        void Target(uint key,Vector3 center,float size)
        {
            if(key!=0) targets.Add((key,new Bounds(center,Vector3.one*size)));
        }

        internal uint Aimed(Ray ray,float limit)
        {
            uint key=0;
            foreach(var t in targets)
                if(t.body.IntersectRay(ray,out float d) && d<=limit && HasKey(t.key))
                    (key,limit)=(t.key,d);
            return key;
        }

        internal int PlacedCount=>additions.Count;
        internal void WriteSites(BinaryWriter writer)
        {
            writer.Write((byte)additions.Count);
            foreach(var a in additions)
            {
                writer.Write(a.Key);
                writer.Write(a.Mouth);
                writer.Write((byte)a.Species);
            }
        }

        internal void FollowSites(ReadOnlySpan<Addition> sites)
        {
            additions.Clear();
            foreach(var a in sites) additions.Add(a);
            expires=Time.unscaledTime+2;
        }
    }

    internal sealed partial class KiteField
    {
        internal const uint RoostSlot=121;
        readonly (uint key,Vector3 center,float scale)[] target=new (uint,Vector3,float)[Drawn];
        int targets;

        internal string RoostSite(double x,double z)
        {
            if(colonyCount>=Colonies) return "Four Galekite colonies already nearby";
            for(int i=0;i<colonyCount;i++)
                if(Far(colonies[i].site.East-x,colonies[i].site.North-z)<260) return "Too close to another Galekite colony";
            return null;
        }

        internal bool SettleRoost(in LifeSite site,uint key)
        {
            int before=colonyCount;
            Found(site,key,true);
            return colonyCount>before;
        }

        internal void Aim(Ray ray,ref float limit,ref uint key,double east,double north,float height,Quaternion inverse)
        {
            for(int i=0;i<colonyCount;i++)
            {
                ref var c=ref colonies[i];
                if(!c.placed) continue;
                var center=inverse*new Vector3((float)(c.site.East-east),c.site.Height-height,(float)(c.site.North-north));
                if(!new Bounds(center,Vector3.one*3).IntersectRay(ray,out float d) || d>limit) continue;
                limit=d;
                key=c.key;
            }
            for(int i=0;i<targets;i++)
            {
                var t=target[i];
                if(!new Bounds(t.center,Vector3.one*t.scale).IntersectRay(ray,out float d) || d>limit) continue;
                limit=d;
                key=t.key;
            }
        }

        internal bool RemoveRoost(uint key)
        {
            for(int i=0;i<colonyCount;i++)
                if(colonies[i].placed && colonies[i].key==key) { Disband(i); return true; }
            return false;
        }

        void Disband(int index)
        {
            // Carcasses can be shared. Remove just these guests and shift
            // their seats out of every feeding turn before moving bird indices.
            foreach(var t in tables)
            {
                if(t.id==0) continue;
                for(int j=t.count-1;j>=0;j--)
                {
                    if(birds[t.guests[j].bird].colony!=index) continue;
                    Array.Copy(t.guests,j+1,t.guests,j,t.count-j-1);
                    t.count--;
                    int lower=(1<<j)-1;
                    for(int s=0;s<Slices;s++)
                    {
                        int seats=t.turns[s];
                        t.turns[s]=(ushort)((seats&lower)|((seats>>1)&~lower));
                    }
                    if(t.count==0) t.id=0;
                }
            }
            for(int k=Count-1;k>=0;k--) if(birds[k].colony==index) Drop(k);
            for(int i=targets-1;i>=0;i--) if(target[i].key==colonies[index].key) target[i]=target[--targets];
            colonies[index]=colonies[--colonyCount];
            for(int k=0;k<Count;k++) if(birds[k].colony==colonyCount) birds[k].colony=index;
        }

        internal int PlacedRoosts(Span<uint> keys,Span<LifeSite> sites)
        {
            int n=0;
            for(int i=0;i<colonyCount;i++)
                if(colonies[i].placed)
                {
                    keys[n]=colonies[i].key;
                    sites[n++]=colonies[i].site;
                }
            return n;
        }

        internal void FollowRoosts(ReadOnlySpan<uint> keys,Span<LifeSite> sites,double x,double z)
        {
            for(int i=colonyCount-1;i>=0;i--)
                if(colonies[i].placed && keys.IndexOf(colonies[i].key)<0) Disband(i);
            for(int j=0;j<keys.Length;j++)
            {
                int existing=-1,farthest=-1;
                float distance=-1;
                for(int i=0;i<colonyCount;i++)
                {
                    ref var c=ref colonies[i];
                    if(c.key==keys[j]) { existing=i; break; }
                    float d=Far(c.site.East-x,c.site.North-z);
                    if(!c.placed && d>distance) { farthest=i; distance=d; }
                }
                if(existing<0)
                {
                    if(colonyCount==Colonies && farthest>=0) Disband(farthest);
                    ref var site=ref sites[j];
                    site.North=LifeLand.Nearest(site.North,z);
                    site.Score=1; // Every qualifying cliff saturates the colony size rule.
                    site.Species=FaunaKinds.Galekite;
                    site.Kind=LifeStation.Refuge;
                    if(!SettleRoost(site,keys[j])) continue;
                    existing=colonyCount-1;
                }
                colonies[existing].report=Time.unscaledTime;
            }
        }
    }

    internal sealed partial class ColonyField
    {
        readonly System.Collections.Generic.List<LifeTown> nearbyCellars=new();
        uint cellarPlanet;

        double CellarDistance(double x,double z)
        {
            var eye=game.Rotation*game.eyes.transform.position;
            return RangeSquared(x-game.Latitude*Radius-eye.x,z-game.SurfaceAngle*Radius-eye.z);
        }

        static bool OpenSand(double x,double z) => Dry(x,z,out _,out _) &&
            !GroundLedger.Disturbed(x,z) && !Homes.Occupied(Ochre,x,z,.7f);

        internal string CellarSite(double x,double z)
        {
            if(game.OverGround>=60 || CellarDistance(x,z)>90*90) return "Choose nearby ground";
            if(LifeTown.Placed.Count>=Towns) return "Two Cellarer towns already nearby";
            if(!OpenSand(x,z)) return "Needs undisturbed dry ground";
            switch(LifeTown.Judge(x,z,out _))
            {
                case LifeTown.Refusal.None: break;
                case LifeTown.Refusal.Cold: return "Too cold for Cellarers";
                case LifeTown.Refusal.Hot:
                case LifeTown.Refusal.Noon: return "Too hot for Cellarers";
                case LifeTown.Refusal.Dry: return "Needs frost or fog at night";
                default: return "Needs level, deep sand";
            }
            // Panewort has four bed strips. Count even hidden towns that could
            // share the 180 m survey when a building is taken away.
            if(!LifeTown.Around(x,z,360,nearbyCellars,true)) return "Checking nearby towns";
            if(nearbyCellars.Count>=4) return "Too many Panewort beds nearby";
            foreach(var town in nearbyCellars)
                if(RangeSquared(x-town.East,z-town.North)<64*64) return "Too close to another Cellarer town";
            return null;
        }

        internal bool DigCellar(double x,double z,uint key,float heading,bool guest=false)
        {
            foreach(var t in LifeTown.Placed) if(t.Seed==key) return false;
            if(!guest)
            {
                if(game.Trays.ContainsKey(key)) return false;
                foreach(var t in nearbyCellars) if(t.Seed==key) return false;
            }
            var town=LifeTown.Settle(x,z,key,heading);
            if(town==null) return false;
            if(!guest)
                foreach(var m in town.Mouths) if(!OpenSand(m.East,m.North)) return false;
            cellarPlanet=Seed(Ochre);
            town.Report=guest?Time.unscaledTime:float.PositiveInfinity;
            LifeTown.Placed.Add(town);
            nextLook=nextDistant=0;
            return true;
        }

        internal void FollowCellars(ReadOnlySpan<uint> keys,Span<LifeSite> sites)
        {
            for(int i=LifeTown.Placed.Count-1;i>=0;i--)
            {
                var town=LifeTown.Placed[i];
                if(keys.IndexOf(town.Seed)<0) RemoveCellar(town.Seed);
                else town.Report=Time.unscaledTime;
            }
            for(int i=0;i<keys.Length;i++)
                DigCellar(sites[i].East,sites[i].North,keys[i],sites[i].Heading,true);
        }

        internal void ExpireCellars()
        {
            for(int i=LifeTown.Placed.Count-1;i>=0;i--)
            {
                var t=LifeTown.Placed[i];
                if(World!=Ochre || cellarPlanet!=Seed(Ochre) || game.InOrbit || game.Route.Active || game.Lost ||
                    Time.unscaledTime-t.Report>2 || float.IsPositiveInfinity(t.Report) &&
                    (game.OverGround>=60 || CellarDistance(t.East,t.North)>400*400)) RemoveCellar(t.Seed);
            }
        }

        internal bool RemoveCellar(uint key)
        {
            for(int i=0;i<LifeTown.Placed.Count;i++)
            {
                var t=LifeTown.Placed[i];
                if(t.Seed!=key) continue;
                LifeTown.Placed.RemoveAt(i);
                cellars.Remove(t);
                chimneys.Remove(t);
                crowds.Remove(key);
                gardens.Remove(key);
                swarms.Remove(key);
                nextLook=nextDistant=0;
                return true;
            }
            return false;
        }

        internal uint AimedCellar(Ray ray,float limit)
        {
            uint key=0;
            foreach(var t in LifeTown.Placed)
            {
                void Hit(double x,double z,float size,float lift)
                {
                    if(!Dry(x,z,out float y,out var up)) return;
                    var center=Surface(x,z,y+lift,up,game).GetPosition();
                    if(!new Bounds(center,Vector3.one*size).IntersectRay(ray,out float d) || d>limit) return;
                    limit=d;
                    key=t.Seed;
                }
                Hit(t.East,t.North,1.35f,.15f);
                foreach(var m in t.Mouths) Hit(m.East,m.North,.52f,0);
                if(!TryCrowd(t,out var crowd)) continue;
                foreach(var seat in crowd.Seats)
                    if(!seat.Under) Hit(t.East+seat.At.x,t.North+seat.At.y,.32f,.06f-seat.Depth);
            }
            return key;
        }

        internal string TownSite(double x,double z)
        {
            if(active>=Towns) return "Two Stonepip colonies already nearby";
            if(!Dry(x,z,out _,out _) || GroundLedger.Disturbed(x,z)) return "Needs undisturbed dry ground";
            for(int i=0;i<active;i++)
                if(Far(towns[i],x,z)<57) return "Too close to another Stonepip colony";
            return null;
        }

        Town spare;

        internal bool SettleTown(in LifeSite site,uint key,double x,double z,bool guest=false)
        {
            // The guest may have surveyed a different pair of wild towns.
            // Give the shared town priority once its ground is loaded.
            bool displaced=active>=Towns;
            if(displaced)
            {
                if(!guest) return false;
                int farthest=-1;
                for(int i=0;i<active;i++)
                {
                    if(towns[i].key==key) return false;
                    if(!towns[i].placed && (farthest<0 || Far(towns[i],x,z)>Far(towns[farthest],x,z))) farthest=i;
                }
                if(farthest<0 || !TryFloor(site.East,site.North,out _)) return false;
                (towns[farthest],towns[active-1])=(towns[active-1],towns[farthest]);
                active--;
                (spare,towns[active])=(towns[active],spare??new Town());
            }
            int before=active;
            Found(site,key,x,z,true);
            if(active==before)
            {
                if(displaced)
                {
                    (spare,towns[active])=(towns[active],spare);
                    active++;
                }
                return false;
            }
            towns[before].report=guest?Time.unscaledTime:float.PositiveInfinity;
            return true;
        }

        internal bool RemoveTown(uint key)
        {
            for(int i=0;i<active;i++)
                if(towns[i].placed && towns[i].key==key)
                {
                    (towns[i],towns[active-1])=(towns[active-1],towns[i]);
                    active--;
                    if(active==0) Silence();
                    return true;
                }
            return false;
        }

        internal uint AimedTown(Ray ray,float limit,double east,double north,float height,Quaternion inverse)
        {
            uint key=0;
            for(int i=0;i<active;i++)
            {
                var t=towns[i];
                if(!t.placed) continue;
                var origin=inverse*new Vector3((float)(t.east-east),-height,(float)(t.north-north));
                void Hit(Vector2 at,float y,float size)
                {
                    var center=origin+inverse*new Vector3(at.x,y,at.y);
                    if(!new Bounds(center,Vector3.one*size).IntersectRay(ray,out float d) || d>limit) return;
                    limit=d;
                    key=t.key;
                }
                for(int h=0;h<t.holes;h++) if(!t.lost[h]) Hit(t.hole[h],t.height[h],.6f);
                for(int j=0;j<t.pips;j++)
                {
                    ref var p=ref t.pip[j];
                    if(p.sink<1) Hit(p.at,p.y+.06f,.3f);
                }
            }
            return key;
        }
    }
}
