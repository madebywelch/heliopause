using System;
using System.IO;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // A host issues one case number before either visit. Its two channels
    // identify the adults for life, independently of the rotating worker seats.
    [Serializable]
    internal struct FounderBed
    {
        public string id;
        public PairClaim claim;
        public int evening;
        public byte visits;
        public bool departing,sealedBed;
        // The sealed load always includes the covered starter and the nuts.
        internal bool Valid(int door) => visits<=2 && (!departing || visits==2) &&
            (!(sealedBed || claim.Held) || departing && door!=0) && (string.IsNullOrEmpty(id)
                ? visits==0 && !departing : Guid.TryParseExact(id,"N",out var key) && key!=Guid.Empty);

        // Only the presentation needs a 32-bit ID. Keep it outside the worker range.
        internal uint Animal(uint town,int seat)
        {
            uint pair=unchecked((uint)Guid.ParseExact(id,"N").GetHashCode()) & 0x7ffffffc;
            return unchecked(town+CellarerCrowd.Most+pair+(uint)seat);
        }

        internal PairLoad Load(uint town) => new(FaunaKinds.Cellarer,FounderCargo.Grams,
            claim.Held?claim.first:Animal(town,0),claim.Held?claim.second:Animal(town,1));

        internal bool Matches(uint town) => !claim.Held || claim.Matches(Animal(town,0),Animal(town,1));

        internal void Claim(uint town,CrewSession crew=null,int peer=0) =>
            claim=PairClaim.Take(Animal(town,0),Animal(town,1),crew,peer);

        internal const int Bytes=16+4+1+2+PairClaim.Bytes;
        internal void Write(BinaryWriter w)
        {
            w.Write((string.IsNullOrEmpty(id)?Guid.Empty:Guid.ParseExact(id,"N")).ToByteArray());
            w.Write(evening);
            w.Write(visits);
            w.Write(departing);
            w.Write(sealedBed);
            claim.Write(w);
        }

        internal static FounderBed Read(BinaryReader r)
        {
            var key=new Guid(r.ReadBytes(16));
            return new FounderBed {id=key==Guid.Empty?null:key.ToString("N"),evening=r.ReadInt32(),
                visits=r.ReadByte(),departing=r.ReadBoolean(),sealedBed=r.ReadBoolean(),claim=PairClaim.Read(r)};
        }
    }

    internal sealed partial class ColonyField
    {
        int readyFrame=-2,visitFrame=-2;
        string visiting,departing;
        int departureFrame=-2;
        double departureStart;
        float feeding;
        LifeTown readyTown;
        int readyDoor;
        LifeTown forecastTown;
        WorldClimate.Day forecastDay;
        Vector3 leftFounder,rightFounder;
        internal bool ReadyFounders(LifeTown town,int door) => readyFrame>=Time.frameCount-1 &&
            readyTown==town && readyDoor==door;

        bool Store(KeeperTray tray)
        {
            if(game.Crew?.Get<CrewTrays>() is {} net) return net.UpdateFounders(tray);
            game.Trays[tray.town]=tray;
            return true;
        }

        void Founders(CellarerCrowd crowd,FaunaModels models,float dt)
        {
            var town=crowd.Town;
            if(!game.Trays.TryGetValue(town.Seed,out var tray) || tray.founders.sealedBed ||
                tray.door==0 || tray.door>town.Mouths.Length || !tray.founders.claim.Held && crowd.Displaced) return;
            int i=tray.door-1;
            var mouth=town.Mouths[i];
            var pan=TrayOffset(town,i,false);
            double x=mouth.East+pan.x,z=mouth.North+pan.y,now=game.EcologyTime;
            var feet=game.Rotation*game.transform.position;
            double dx=game.Latitude*Radius+feet.x-x,dz=ImpactField.Wrap(Ochre,game.SurfaceAngle*Radius+feet.z-z);
            bool host=game.Crew is not {Active:true,IsHost:false};
            ref var bed=ref tray.founders;
            bool kept=bed.claim.Held;
            if(!kept)
            {
                bool nearby=!game.Lost && !game.Paused && game.Outside && dx*dx+dz*dz<=4 &&
                    dt>0 && game.Feet.Momentum.sqrMagnitude<=.0025f;
                if(!nearby)
                {
                    foreach(var visitor in visitors)
                        if(visitor.walks && visitor.peer>=0 && RangeSquared(visitor.east-x,visitor.north-z)<=4 &&
                            game.Crew.Pilot(visitor.peer) is {Heard:true,Away:false} pilot &&
                            pilot.Frame.Walking.sqrMagnitude<=.0025f) nearby=true;
                    if(!nearby || dt<=0 || game.Paused) return;
                }
                if(!crowd.Open(i) || Tend(town,now).Lost(now) || !Dry(x,z,out _,out _)) return;
            }

            if(!kept && (forecastTown!=town || now<forecastDay.Epoch || now-forecastDay.Epoch>=1))
            {
                forecastTown=town;
                forecastDay=WorldClimate.DayAt(Ochre,town.East/Radius,town.North/Radius,town.Height,now);
            }
            var day=forecastDay;
            int evening=kept?bed.evening:town.PaneDay(day);
            if(bed.visits<2 && (day.Length-day.Sunrise)/3600>=PanewortPlant.FirstHour) return;
            if(host && !kept)
            {
                if(bed.departing && bed.evening!=evening)
                {
                    // A missed departure cannot be invited a second time.
                    bed=default;
                    Store(tray);
                    return;
                }
                if(tray.count==0) return;
                if(bed.visits<2)
                {
                    if(string.IsNullOrEmpty(bed.id))
                    {
                        bed.id=Guid.NewGuid().ToString("N");
                        if(!Store(tray)) return;
                    }
                }
                else if(!bed.departing)
                {
                    double weather=game.weather.Airflow.SeaTime;
                    if(day.Sunlit || evening<=bed.evening || weather<=0 || !town.PaneRain(evening,day,weather)) return;
                    bed.evening=evening;
                    bed.departing=true;
                    if(!Store(tray)) return;
                }
            }
            if(string.IsNullOrEmpty(bed.id) || tray.count==0 || bed.visits==2 && !bed.departing) return;
            bool both=bed.departing;
            if(both && !kept)
            {
                // After a disturbance the pair must come out again before a new hold.
                if(departing!=bed.id || departureFrame<Time.frameCount-1 || now<departureStart)
                    departureStart=now;
                (departing,departureFrame)=(bed.id,Time.frameCount);
            }
            bool close=true;
            Vector3 left=default,right=default;
            for(int seat=0;seat<2;seat++)
            {
                if(!both && seat!=bed.visits) continue;
                var s=CellarerCrowd.Founder(pan,seat,both && !kept?(float)(now-departureStart):(float)(now%10),both && !kept);
                if(s.Act!=FaunaAct.Lick) close=false;
                if(s.Under) continue;
                double e=mouth.East+s.At.x,n=mouth.North+s.At.y;
                if(!Dry(e,n,out float ground,out var normal)) return;
                var frame=Surface(e,n,ground+Lip(s.At.magnitude),normal,game);
                var at=frame.MultiplyPoint3x4(Vector3.down*s.Depth);
                var way=Bearing(s.Heading);
                var turn=Quaternion.LookRotation(new Vector3(way.x,0,way.y))*Quaternion.Euler(-s.Pitch,0,0);
                var pose=new FaunaContact {
                    Species=FaunaKinds.Cellarer,Herd=town.Seed,Id=bed.Animal(town.Seed,seat),
                    Position=at,Normal=frame.MultiplyVector(turn*Vector3.up),Forward=frame.MultiplyVector(turn*Vector3.forward),
                    Up=Quaternion.Inverse(game.Rotation)*Vector3.up,Scale=1,FullScale=1,Maturity=1,Vitality=1,
                    Act=s.Act,ActAge=s.Age,Speed=s.Speed,Phase=s.Phase
                };
                models.Draw(in pose,true);
                if(seat==0) left=at;
                else right=at;
            }
            if(both)
            {
                if(close && (!kept || dx*dx+dz*dz<=4))
                {
                    (readyFrame,readyTown,readyDoor)=(Time.frameCount,town,i);
                    (leftFounder,rightFounder)=(left,right);
                }
                return;
            }
            if(!host) return;
            // Each adult makes its own feeding stop. Only completed visits
            // survive a scare, a walk away or a save.
            if(visitFrame!=Time.frameCount-1 || visiting!=bed.id) feeding=0;
            (visitFrame,visiting)=(Time.frameCount,bed.id);
            feeding+=Mathf.Min(dt,.1f);
            if(feeding<6) return;
            bed.visits++;
            bed.evening=evening;
            tray.count--;
            if(Store(tray)) feeding=0;
        }

        bool WithinReach(Vector3 feet,Vector3 eye)
        {
            bool Near(Vector3 at) => (at-feet).sqrMagnitude<=1 &&
                !Physics.Linecast(eye,at+Quaternion.Inverse(game.Rotation)*Vector3.up*.06f,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            return Near(leftFounder) && Near(rightFounder);
        }

        internal bool ReachFounders(Ray ray,Vector3 feet,int peer,bool beginning,out KeeperTray tray)
        {
            tray=default;
            if(readyFrame<Time.frameCount-(beginning?1:0) || !WithinReach(feet,ray.origin) ||
                !game.Trays.TryGetValue(readyTown.Seed,out tray) || tray.door!=readyDoor+1 ||
                !tray.founders.departing || tray.founders.sealedBed || tray.count==0 ||
                peer!=0 && tray.founders.claim.Held) return false;
            var m=readyTown.Mouths[readyDoor];
            var offset=TrayOffset(readyTown,readyDoor,false);
            double x=m.East+offset.x,z=m.North+offset.y;
            if(!Dry(x,z,out float y,out var up)) return false;
            var to=Surface(x,z,y,up,game).GetPosition()-ray.origin;
            return Vector3.Dot(to,ray.direction)>0 && Vector3.Cross(to,ray.direction).sqrMagnitude<.22f*.22f;
        }

        internal bool LocalFounders(HomeSite site,ushort fitting,out KeeperTray nearest)
        {
            nearest=default;
            if(World!=Ochre || site.Anchor.World!=Ochre || lookedSeed!=Seed(Ochre) ||
                !site.Fittings.TryGetValue(fitting,out var bed) || bed.Kind!=HomeKind.SandBed ||
                !HomeShape.Host(bed,out var cell)) return false;
            var centre=HomeShape.Centre(cell);
            site.Plan(centre,out double east,out double north);
            double best=16*16;
            foreach(var town in cellars)
            {
                if(!town.Alive || !game.Trays.TryGetValue(town.Seed,out var tray) ||
                    !tray.founders.claim.Held || tray.founders.sealedBed || tray.count==0 ||
                    !tray.Valid || tray.door>town.Mouths.Length) continue;
                int i=tray.door-1;
                var mouth=town.Mouths[i];
                var offset=TrayOffset(town,i,false);
                double x=mouth.East+offset.x-east,z=ImpactField.Wrap(Ochre,mouth.North+offset.y-north);
                double y=mouth.Height-site.Anchor.Level-centre.y;
                double distance=x*x+y*y+z*z;
                if(distance>best) continue;
                best=distance;
                nearest=tray;
            }
            return nearest.founders.claim.Held;
        }

        internal void KeepFounders(KeeperTray tray,int peer)
        {
            if(!tray.founders.claim.Held) tray.founders.Claim(tray.town,game.Crew,peer);
            else
            {
                tray.count--;
                tray.founders.sealedBed=true;
            }
            if(!Store(tray)) game.CrewNotice("Tray busy, try again");
        }

        readonly System.Collections.Generic.Dictionary<string,KeeperBed> twins=new();
        void DrawBed(LifeTown.Mouth mouth,Vector2 offset,in KeeperTray tray)
        {
            double x=mouth.East+offset.x,z=mouth.North+offset.y;
            if(!Dry(x,z,out float y,out var up)) return;
            DrawBed(Surface(x,z,y,up,game)*Matrix4x4.Rotate(Quaternion.LookRotation(new(-offset.y,0,offset.x))),
                new FounderCargo {town=tray.town,bed=tray.founders});
        }

        KeeperBed DrawBed(Matrix4x4 frame,in FounderCargo cargo)
        {
            bool known=twins.TryGetValue(cargo.bed.id,out var twin) && twin;
            if(known && !twin.Whole) UnityEngine.Object.Destroy(twin.gameObject);
            if(!known || !twin.Whole)
                twins[cargo.bed.id]=twin=FreightCase.BuildBed(game.weather.transform);
            twin.Place(frame);
            twin.Show(game,cargo);
            return twin;
        }

        void ClearTwins()
        {
            foreach(var twin in twins.Values) if(twin) UnityEngine.Object.Destroy(twin.gameObject);
            twins.Clear();
        }
    }
}
