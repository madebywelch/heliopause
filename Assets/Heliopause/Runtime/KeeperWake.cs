using System;
using UnityEngine;
using Condition=Heliopause.CellarerRoom.Condition;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    internal readonly struct KeeperBand
    {
        readonly double low,high,margin;
        internal KeeperBand(double low,double high,double margin) =>
            (this.low,this.high,this.margin)=(low,high,margin);

        // Keep the first explanation at the highest severity. Missing readings
        // block placement and suspend exposure until the site can be sampled.
        internal bool Check(ref KeeperReading worst,string name,double? value,bool? celsius=null,string unit="")
        {
            if(value>=low && value<=high) return false;
            var state=value is not double v || !double.IsFinite(v)?Condition.Unsupported:
                v>=low-margin && v<=high+margin?Condition.Copes:Condition.Suffers;
            if(state<=worst.Pair) return false;
            // A missing pan pauses the clock, but show a measured hazard first.
            if(state==Condition.Unsupported && worst.Suffers)
            {
                worst=new KeeperReading(state,worst.Issue);
                return false;
            }
            string issue;
            if(celsius is bool useC) issue=CellarerRoom.TemperatureIssue(name,value,low,high,useC);
            else
            {
                string actual=state==Condition.Unsupported?"unknown":$"{value:0.###}{unit}";
                string needed=double.IsInfinity(high)?$"at least {low}":$"{low} to {high}";
                issue=$"{name} {actual}, needs {needed}{unit}";
            }
            worst=new KeeperReading(state,issue);
            return true;
        }
    }

    internal readonly struct KeeperReading
    {
        internal readonly Condition Pair;
        internal readonly string Issue;
        internal KeeperReading(Condition pair,string issue) => (Pair,Issue)=(pair,issue);
        internal bool Suffers => Pair==Condition.Suffers;
        internal bool Suitable => Pair==Condition.Fine && Issue==null;
        internal bool CanSettle(bool allowRisk=false) => Suitable || allowRisk && Pair!=Condition.Unsupported;

        internal string Status(double exposure)
        {
            string text=Pair switch {
                Condition.Fine=>exposure>0?"Recovering":"Settled",
                Condition.Suffers=>exposure>=KeeperVisit.Critical?"Critical":"Suffering",
                Condition.Copes=>"Sheltering",
                _=>"Check shelter"
            };
            return Suffers?text+$"   {Math.Ceiling((KeeperVisit.Limit-exposure)/60)} min left":text;
        }

        internal string Warning(string name,string rescue,bool returning,double exposure)
        {
            if(Issue==null) return exposure>0?name+" recovering":null;
            return name+"    "+Issue+"    "+(returning && Suffers?"5 min to repair":rescue);
        }
    }

    // Live attendance only. A save retains the debt, never elapsed time away.
    internal struct KeeperVisit
    {
        internal const int Limit=4*3600,Critical=Limit/2;
        internal bool present;
        internal Condition state;
        double grace;

        internal void Attend(ref double exposure,double dt,Condition reading)
        {
            if(!(dt>0) || exposure>=Limit) return;
            if(!present) grace=300;
            present=true;
            state=reading;
            double safe=Math.Min(grace,dt);
            grace-=safe;
            if(state==Condition.Suffers) exposure=Math.Min(Limit,exposure+(dt-safe));
            else if(state==Condition.Fine) exposure=Math.Max(0,exposure-dt);
        }

        internal static void Notify(Expedition game,string name,string rescue,double prior,double exposure)
        {
            if(exposure>=Limit) game.CrewNotice(name+" died of exposure",7);
            else if(prior<Critical && exposure>=Critical) game.CrewNotice(name+" critical    "+rescue,7);
            else if(prior>0 && exposure==0) game.CrewNotice(name+" recovered");
        }
    }

    public sealed partial class FloraField
    {
        // A keeper can use a fern the wild settlement lottery passed over.
        // Only a loaded patch can tell us that a fern really is absent.
        internal bool PairShelter(double x,double z,out float water,out float rain,out ThimbleNest bank)
        {
            water=rain=0;
            bank=default;
            float best=.55f*.55f;
            uint chosen=0;
            int i=0,j=0;
            for(int u=(int)Math.Floor((x-.55)/ShrubSide);u<=Math.Floor((x+.55)/ShrubSide);u++)
            for(int v=(int)Math.Floor((z-.55)/ShrubSide);v<=Math.Floor((z+.55)/ShrubSide);v++)
            {
                var patch=layers[1].At(u,v);
                if(patch.x!=u || patch.z!=v) return false;
                for(int k=0;k<patch.count;k++)
                {
                    ref var fern=ref patch.plants[k];
                    if(fern.buried) continue;
                    double e=u*ShrubSide+fern.root.x,n=v*ShrubSide+fern.root.z;
                    float d=(float)((e-x)*(e-x)+(n-z)*(n-z));
                    if(d>=best) continue;
                    best=d;
                    chosen=fern.lineageSite;
                    water=fern.water;
                    rain=Moisture(e,n)*fern.adultScale;
                    i=(int)Math.Floor(e/GrassSide);
                    j=(int)Math.Floor(n/GrassSide);
                }
            }
            if(chosen!=0)
            {
                var grass=layers[3].At(i,j);
                if(grass.x!=i || grass.z!=j) return false;
                if(!Bank(i,j,out bank,chosen)) bank=default;
            }
            return true;
        }
    }

    public sealed partial class FaunaField
    {
        const int Kept=-2;
        SleepingPair destination;
        bool released=true;
        KeeperVisit visit;
        internal uint PairKey(int bank) => bank==Kept?flora.Sleepers.key:nests[bank].key;

        // Preview, drawing and the host clock use the same sample this frame.
        (int frame,double x,double z,KeeperReading reading,ThimbleNest bank) sample;
        bool ReadBank(double x,double z,out KeeperReading reading,out ThimbleNest bank)
        {
            if(sample.frame==Time.frameCount && sample.x==x && sample.z==z && sample.frame!=0)
            {
                (reading,bank)=(sample.reading,sample.bank);
                return true;
            }
            if(!MeasureBank(x,z,out reading,out bank)) return false;
            sample=(Time.frameCount,x,z,reading,bank);
            return true;
        }

        static readonly KeeperBand bankHeat=new(5,32,5),bankPressure=new(80,105,5),bankOxygen=new(15,22,2),
            fernWater=new(.52f,1,.15f),bankMean=new(7,29,5),bankRain=new(.28f,double.PositiveInfinity,.15f);

        bool MeasureBank(double x,double z,out KeeperReading reading,out ThimbleNest bank)
        {
            reading=default;
            bank=default;
            bool family=flora.Sleepers.Family;
            float water=0,rain=0;
            if(!flora.Foraging || !TryFloor(x,z,out float y) ||
                !family && !flora.PairShelter(x,z,out water,out rain,out bank)) return false;
            var air=WorldAtmosphere.Sample(0,y,game.weather.Airflow.PressureSeverity);
            var day=WorldClimate.DayAt(0,x/Radius,z/Radius,y,LifeClock.Now);
            float roof=water>0?1:0;
            float heat=WorldClimate.Felt(day.Now,day.Mean,roof,roof,day.Sun()>0);
            float mean=WorldClimate.Zone(0,x/Radius,z/Radius,y).Celsius;
            bankHeat.Check(ref reading,"Heat",heat,game.Settings.celsius);
            bankPressure.Check(ref reading,"Air",air.PressureKPa,unit:" kPa");
            bankOxygen.Check(ref reading,"Oxygen",air.OxygenKPa,unit:" kPa");
            if(family)
            {
                if(reading.Suitable && Habitat.Sample(0,x,z,y,Vector3.up).BiomeName!="Meadow")
                    reading=new KeeperReading(Condition.Copes,"Needs a meadow with Knotbloom");
                return true;
            }
            fernWater.Check(ref reading,"Fern water",water);
            bankMean.Check(ref reading,"Mean",mean,game.Settings.celsius);
            bankRain.Check(ref reading,"Rain",rain);
            if(reading.Suitable && bank.key==0) reading=new KeeperReading(Condition.Copes,"Needs a marsh bank with Ribbon Sedge");
            return true;
        }

        bool AimKept(Ray ray,Vector3 feet,int peer,out SleepingPair next,out string hint,bool continuing=false)
        {
            next=default;
            hint=null;
            var pair=flora.Sleepers;
            if(flora.Keeper!=peer || pair.seed!=seed || pair.exposure>=SleepingPair.Limit) return false;
            if(pair.awake)
            {
                if(!TryFloor(pair.bedEast,pair.bedNorth,out float y)) return false;
                var lip=inverse*Relative(pair.bedEast,pair.bedNorth,y+.05f);
                float along=Vector3.Dot(lip-ray.origin,ray.direction);
                if((feet-lip).sqrMagnitude>2.25f ||
                    Physics.Linecast(ray.origin,lip,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) return false;
                if(along>0 && along<=Expedition.HandReach && (ray.GetPoint(along)-lip).sqrMagnitude<=.32f*.32f)
                {
                    if(pair.Family && FoldrayFamily.Saved(pair.Origin)?.Flying==true)
                    {
                        hint="Foldrays     Wait for the family to return";
                        return true;
                    }
                    next=pair;
                    next.awake=false;
                    bool measured=ReadBank(pair.bedEast,pair.bedNorth,out var bed,out _);
                    string status=measured?
                        bed.Status(pair.exposure)+(bed.Issue==null?"":"    "+bed.Issue):"Checking bank";
                    hint=pair.Family?$"Hold E   Foldray family into cold sleep     {status}":$"Hold E   Rewrap both     {status}";
                    if(!pair.Family && measured && bed.Suitable)
                        hint+=$"    Stay nearby for pellets   {pair.PelletMinutes} min";
                    return true;
                }
            }
            if(!Physics.Raycast(ray,out var hit,Expedition.HandReach,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                !GroundBed.Terrain(hit.collider) || (feet-hit.point).sqrMagnitude>2.25f || (game.Rotation*hit.normal).y<.88f) return false;
            var offset=game.Rotation*hit.point;
            double x=east+offset.x,z=north+offset.z;
            if(continuing)
            {
                // A small aim wobble must not validate a different fern.
                if(DistanceSq(destination.bedEast-x,destination.bedNorth-z)>.01f) return false;
                (x,z)=(destination.bedEast,destination.bedNorth);
            }
            if(!TryFloor(x,z,out float level) || level+OpenOcean.Draft<Waterline(x,z)+.1f || OverlapsRock(x,z,.2f) ||
                !ReadBank(x,z,out var reading,out var bank)) return false;
            if(pair.Family && FamilyNearby(x,z))
            {
                hint="Foldrays already live here";
                return true;
            }
            if(pair.Family && pair.awake && FoldrayFamily.Saved(pair.Origin)?.Flying==true) return false;
            for(int i=0;i<banks;i++)
                if(!flora.EmptyBank(seed,nests[i].key) && (nests[i].key==bank.key || DistanceSq(nests[i].east-x,nests[i].north-z)<.36f))
                {
                    hint="Thimblebacks already live here";
                    return true;
                }
            if(!reading.CanSettle(!pair.awake))
            {
                hint="Cannot settle here    "+reading.Issue;
                return true;
            }
            next=pair;
            next.awake=true;
            next.bedEast=x;
            next.bedNorth=z;
            var toward=game.Rotation*(-ray.direction);
            next.heading=Mathf.Atan2(toward.x,toward.z);
            hint=pair.awake?"Hold E   Move both awake to this bank":
                "Hold E   Wake both     "+(reading.Suitable?"Good bank":(reading.Suffers?"Danger   ":"Coping   ")+reading.Issue);
            if(pair.Family) hint=pair.awake?"Hold E   Move Foldray family awake":
                "Hold E   Wake Foldray family     "+(reading.Suitable?"Meadow":(reading.Suffers?"Danger   ":"Coping   ")+reading.Issue);
            return true;
        }

        internal static void Exposure(ref SleepingPair pair,double dt,bool suffers,bool fine)
        {
            if(!pair.awake || pair.exposure>=SleepingPair.Limit || dt<=0) return;
            var active=new KeeperVisit {present=true};
            active.Attend(ref pair.exposure,dt,suffers?Condition.Suffers:fine?Condition.Fine:Condition.Copes);
        }

        void AttendPair(float dt,CrewSleep net)
        {
            if(!flora) return;
            bool guest=game.Crew is {Active:true,IsHost:false};
            if(guest && (net==null || flora.Keeper!=game.Crew.LocalPeer || game.Crew.Pilot(0)!=null)) return;
            var pair=flora.Sleepers;
            if(!pair.awake || pair.exposure>=SleepingPair.Limit || World!=0 || world!=0 || pair.seed!=seed || game.Lost || game.InOrbit ||
                !TryFloor(pair.bedEast,pair.bedNorth,out float y))
            {
                visit=default;
                return;
            }
            var bed=inverse*Relative(pair.bedEast,pair.bedNorth,y);
            if(!(guest || flora.Keeper==0 ? game.Outside && (game.transform.position-bed).sqrMagnitude<=16*16 :
                net?.Present(flora.Keeper,bed)==true))
            {
                visit=default;
                return;
            }
            if(dt<=0 || !ReadBank(pair.bedEast,pair.bedNorth,out var reading,out _)) return;
            if(guest)
            {
                net.Climate(pair.key,reading.Suffers,reading.Suitable);
                return;
            }
            string rescue=pair.Family?"Cold sleep":"Rewrap both";
            if(flora.Keeper==0 && (!visit.present || visit.state!=reading.Pair) &&
                reading.Warning(pair.Name,rescue,!visit.present,pair.exposure) is string warning)
                game.CrewNotice(warning,6);
            double prior=pair.exposure;
            dt=Mathf.Min(.1f,dt);
            visit.Attend(ref pair.exposure,dt,reading.Pair);
            int minutes=pair.PelletMinutes;
            bool feeding=!pair.Family && reading.Suitable;
            if(feeding) pair.Feed(dt,game,game.Crew);
            if(prior==pair.exposure && !feeding) return;
            if(flora.Keeper==0 || pair.exposure>=SleepingPair.Limit)
                KeeperVisit.Notify(game,pair.Name,rescue,prior,pair.exposure);
            flora.SetSleepers(pair,flora.Keeper);
            if(pair.exposure>=SleepingPair.Limit) net?.ReportLoss(pair);
            else if(minutes!=pair.PelletMinutes || (int)prior!=(int)pair.exposure || prior>0 && pair.exposure==0) net?.Report();
        }

        void DrawKeptPair()
        {
            if(World!=0 || !flora) return;
            var pair=flora.Sleepers;
            double x=pair.bedEast,z=pair.bedNorth;
            if(pair.Family || !pair.awake || pair.seed!=seed || DistanceSq(x-eyeX,z-eyeZ)>16*16 ||
                pair.exposure>=SleepingPair.Limit || !ReadBank(x,z,out var reading,out _)) return;
            var forward=new Vector3(Mathf.Sin(pair.heading),0,Mathf.Cos(pair.heading));
            for(int seat=0;seat<2;seat++)
            {
                float side=seat==0?.105f:-.105f;
                double e=x+side*forward.z,n=z-side*forward.x;
                if(!TryFloor(e,n,out float y)) continue;
                float pulse=Mathf.Sin((float)(LifeClock.Now%60)*(reading.Suffers?9:3)+seat*2);
                var pose=new FaunaContact {
                    Id=pair.Id(seat),Herd=pair.key,Seat=(byte)seat,FamilySize=2,Maturity=1,Vitality=1,
                    Species=FaunaKinds.Thimbleback,Scale=FaunaModels.Build(FaunaKinds.Thimbleback).Size,
                    East=e,North=n,Position=inverse*Relative(e,n,y),Normal=inverse*Vector3.up,Up=inverse*Vector3.up,
                    Forward=inverse*forward,Act=FaunaAct.Watch,Travel=Vector2.up,
                    Rest=reading.Suffers?.94f+.06f*pulse:!reading.Suitable?.55f:.1f,
                    Vigilance=reading.Suffers?0:.5f+.4f*pulse,Alarm=reading.Suffers?.5f+.5f*pulse:0
                };
                models.Draw(in pose,true);
            }
        }
    }
}
