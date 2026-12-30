using System;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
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
        bool released=true,attended;
        float grace;
        internal uint PairKey(int bank) => bank==Kept?flora.Sleepers.key:nests[bank].key;

        readonly struct Reading
        {
            internal readonly string reason;
            internal readonly bool suffers;
            internal Reading(string reason,bool suffers=false) => (this.reason,this.suffers)=(reason,suffers);
            internal string State => reason==null?"Good bank":(suffers?"Suffering   ":"Coping   ")+reason;
        }

        // Preview, drawing and the host clock use the same sample this frame.
        (int frame,double x,double z,Reading reading,ThimbleNest bank) sample;
        bool ReadBank(double x,double z,out Reading reading,out ThimbleNest bank)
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

        bool MeasureBank(double x,double z,out Reading reading,out ThimbleNest bank)
        {
            reading=default;
            bank=default;
            if(!flora.Foraging || !TryFloor(x,z,out float y) ||
                !flora.PairShelter(x,z,out float water,out float rain,out bank)) return false;
            var air=WorldAtmosphere.Sample(0,y,game.weather.Airflow.PressureSeverity);
            var day=WorldClimate.DayAt(0,x/Radius,z/Radius,y,LifeClock.Now);
            float roof=water>0?1:0;
            float heat=WorldClimate.Felt(day.Now,day.Mean,roof,roof,day.Sun()>0);
            float mean=WorldClimate.Zone(0,x/Radius,z/Radius,y).Celsius;
            Reading worst=default;
            void Band(float value,float low,float high,float margin,string name)
            {
                float miss=Mathf.Max(low-value,value-high);
                if(miss<=0 || worst.suffers || worst.reason!=null && miss<=margin) return;
                worst=new Reading($"{name} {value:0.##}   needs {(value<low?">=":"<=")}{(value<low?low:high):0.##}",miss>margin);
            }
            Band(heat,5,32,5,"Heat C");
            Band(air.PressureKPa,80,105,5,"Air kPa");
            Band(air.OxygenKPa,15,22,2,"Oxygen kPa");
            Band(water,.52f,1,.15f,"Fern water");
            Band(mean,7,29,5,"Mean C");
            Band(rain,.28f,float.PositiveInfinity,.15f,"Rain");
            reading=worst.reason!=null?worst:bank.key==0?new Reading("Needs a marsh bank with Ribbon Sedge"):default;
            return true;
        }

        bool AimKept(Ray ray,Vector3 feet,int peer,out SleepingPair next,out string hint)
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
                if(along<=0 || (feet-lip).sqrMagnitude>2.25f || (ray.GetPoint(along)-lip).sqrMagnitude>.32f*.32f ||
                    Physics.Linecast(ray.origin,lip,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) return false;
                next=pair;
                next.awake=false;
                string status=ReadBank(pair.bedEast,pair.bedNorth,out var bed,out _)?bed.State:"Checking bank";
                int minutes=(int)Math.Ceiling((SleepingPair.Limit-pair.exposure)/60);
                hint=$"Hold E   Rewrap both     {status}";
                if(bed.suffers) hint+=(pair.exposure>=7200?"   Critical":"")+$"   {minutes} min left";
                return true;
            }
            if(!Physics.Raycast(ray,out var hit,2.45f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                !GroundBed.Terrain(hit.collider) || (feet-hit.point).sqrMagnitude>2.25f || (game.Rotation*hit.normal).y<.88f) return false;
            var offset=game.Rotation*hit.point;
            double x=east+offset.x,z=north+offset.z;
            if(!TryFloor(x,z,out float level) || level+OpenOcean.Draft<Waterline(x,z)+.1f || OverlapsRock(x,z,.2f) ||
                !ReadBank(x,z,out var reading,out var bank)) return false;
            for(int i=0;i<banks;i++)
                if(!flora.EmptyBank(seed,nests[i].key) && (nests[i].key==bank.key || DistanceSq(nests[i].east-x,nests[i].north-z)<.36f))
                {
                    hint="Thimblebacks already live here";
                    return true;
                }
            next=pair;
            next.awake=true;
            next.bedEast=x;
            next.bedNorth=z;
            var toward=game.Rotation*(-ray.direction);
            next.heading=Mathf.Atan2(toward.x,toward.z);
            hint="Hold E   Wake both     "+(reading.suffers?"Danger   "+reading.reason:reading.State);
            return true;
        }

        internal static void Exposure(ref SleepingPair pair,double dt,bool suffers,bool fine)
        {
            if(!pair.awake || pair.exposure>=SleepingPair.Limit || dt<=0) return;
            pair.exposure=Math.Clamp(pair.exposure+(suffers?dt:fine?-dt:0),0,SleepingPair.Limit);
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
                attended=false;
                return;
            }
            var bed=inverse*Relative(pair.bedEast,pair.bedNorth,y);
            if(!(guest || flora.Keeper==0 ? game.Outside && (game.transform.position-bed).sqrMagnitude<=16*16 :
                net?.Present(flora.Keeper,bed)==true))
            {
                attended=false;
                return;
            }
            if(dt<=0 || !ReadBank(pair.bedEast,pair.bedNorth,out var reading,out _)) return;
            if(guest)
            {
                net.Climate(pair.key,reading.suffers,reading.reason==null);
                return;
            }
            if(!attended)
            {
                grace=300;
                if(reading.suffers && flora.Keeper==0)
                    game.CrewNotice($"Thimblebacks   {reading.reason}   5 min before exposure resumes",6);
            }
            attended=true;
            dt=Mathf.Min(.1f,dt);
            grace=Mathf.Max(0,grace-dt);
            if(grace>0 && reading.suffers) return;
            double prior=pair.exposure;
            Exposure(ref pair,dt,reading.suffers,reading.reason==null);
            if(prior==pair.exposure) return;
            if(flora.Keeper==0 && prior<7200 && pair.exposure>=7200)
                game.CrewNotice($"Thimblebacks critical   {reading.reason}   Rewrap both",7);
            flora.SetSleepers(pair,flora.Keeper);
            if(pair.exposure>=SleepingPair.Limit)
            {
                game.CrewNotice("Both Thimblebacks died of exposure",7);
                net?.ReportLoss(pair);
            }
            else if((int)prior!=(int)pair.exposure || pair.exposure==0) net?.Report();
        }

        void DrawKeptPair()
        {
            if(World!=0 || !flora) return;
            var pair=flora.Sleepers;
            double x=pair.bedEast,z=pair.bedNorth;
            if(!pair.awake || pair.seed!=seed || DistanceSq(x-eyeX,z-eyeZ)>16*16 ||
                pair.exposure>=SleepingPair.Limit || !ReadBank(x,z,out var reading,out _)) return;
            var forward=new Vector3(Mathf.Sin(pair.heading),0,Mathf.Cos(pair.heading));
            for(int seat=0;seat<2;seat++)
            {
                float side=seat==0?.105f:-.105f;
                double e=x+side*forward.z,n=z-side*forward.x;
                if(!TryFloor(e,n,out float y)) continue;
                float pulse=Mathf.Sin((float)(LifeClock.Now%60)*(reading.suffers?9:3)+seat*2);
                var pose=new FaunaContact {
                    Id=pair.Id(seat),Herd=pair.key,Seat=(byte)seat,FamilySize=2,Maturity=1,Vitality=1,
                    Species=FaunaKinds.Thimbleback,Scale=FaunaModels.Build(FaunaKinds.Thimbleback).Size,
                    East=e,North=n,Position=inverse*Relative(e,n,y),Normal=inverse*Vector3.up,Up=inverse*Vector3.up,
                    Forward=inverse*forward,Act=FaunaAct.Watch,Travel=Vector2.up,
                    Rest=reading.suffers?.94f+.06f*pulse:reading.reason!=null?.55f:.1f,
                    Vigilance=reading.suffers?0:.5f+.4f*pulse,Alarm=reading.suffers?.5f+.5f*pulse:0
                };
                models.Draw(in pose,true);
            }
        }
    }
}
