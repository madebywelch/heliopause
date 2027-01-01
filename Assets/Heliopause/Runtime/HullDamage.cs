using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class HullDamage : MonoBehaviour
    {
        public DentableHull skin;
        public AudioSource impact,vent;
        public AudioClip buckle;
        AudioSource doorBuckle;
        public Wreckage Debris { get; private set; }
        public float LossTime { get; private set; }
        public Vector3 LossPoint {get;private set;}
        public enum Pane { None, Windscreen, Port, Starboard, Observation }
        PressurePane forward,observation;
        bool Glazing(Pane zone,bool punctured) => zone is >=Pane.Windscreen and <=Pane.Observation &&
            (forward?.Damaged(zone,punctured)==true || observation?.Damaged(zone,punctured)==true);
        public bool GlassCracked(Pane zone) => Glazing(zone,false);
        public bool GlassPunctured(Pane zone) => Glazing(zone,true);
        public bool GlassOpen => GlassPunctured(Pane.Windscreen) || GlassPunctured(Pane.Port) ||
            GlassPunctured(Pane.Starboard) || GlassPunctured(Pane.Observation);
        public float Integrity { get; private set; } = 100;
        public float Pressure { get; private set; } = 101.3f;
        public readonly struct Opening
        {
            // The ship is the stationary physics frame. Normals point inward.
            public readonly Vector3 Point,Normal;
            public readonly string Fault;
            public readonly float Rate;
            public readonly Pane Pane;
            public readonly bool Hatch;
            // From 0 to 1, and the contact that made it.
            internal readonly float Size;
            internal readonly Vector3 Source;
            internal readonly HullGash Gash; // none in the panes of a Kestrel
            internal Opening(Vector3 point,Vector3 normal,string fault,float rate,Pane pane,bool hatch,float size=1,Vector3 source=default,HullGash gash=default)
            {
                Gash=gash;
                Point=point; Normal=normal; Fault=fault; Rate=rate; Pane=pane; Hatch=hatch; Size=size; Source=source;
            }
        }
        readonly List<Opening> openings=new();
        public IReadOnlyList<Opening> Leaks => openings;
        public int LeakCount => openings.Count;
        public bool CanSeal => LeakCount==0;
        public Opening StrongestLeak { get; private set; }
        public Vector3 LeakPoint => StrongestLeak.Point;
        // Rated flow at a full atmosphere of differential, in kPa/s.
        public float LeakRate { get; private set; }
        public float PressureDelta => Pressure-ambient;
        public float LeakGain { get; private set; }
        internal float Outside => ambient;
        internal bool LocalHull => !game || guestHull==(game.Crew?.Visiting==true);
        // Airworthiness and airtightness fail independently. An emergency
        // brace permits another engine start even on an airtight vessel.
        public bool FrameFailed => Integrity<=0 && !Debris;
        public bool CanPatch => !guestHull && game?.Crew?.Visiting!=true && !Debris && FrameFailed;
        public string PatchAction => CanPatch ? "Brace frame" : "";
        internal Vector3 FrameAnchor { get; private set; }
        internal bool FrameEroded { get; private set; }
        internal string FrameLabel => FrameEroded?"Frame eroded":"Structural frame failed";
        public string Fault => Debris ? "Stellar heat destroyed the hull" : !FrameFailed ?
            StrongestLeak.Fault??"" : CanSeal ? FrameLabel : FrameLabel+" / "+StrongestLeak.Fault;
        public int LegsIntact { get; private set; } = 4;
        readonly bool[] broken=new bool[4];
        readonly List<ShearedGear> looseGear=new(4);
        public bool LegIntact(int i) => !broken[i];
        float ambient, overloadTime;
        bool venting;
        public float GearLoad { get; private set; }
        internal float PeakGearAirspeed { get; private set; }
        readonly string[] legLoss=new string[4];
        internal string[] LegLoss()
        {
            var causes=new string[4];
            for(int i=0;i<4;i++) causes[i]=!broken[i]?"intact":guestHull?"remote":legLoss[i]??"prior save";
            return causes;
        }

        internal bool GearRisk { get; private set; }
        internal bool GearLow { get; private set; }=true;
        float resetLoad;
        internal const float WaterLimit=7, GearLimit=3, ShearSpeed=6;
        public const float SolarLimit=5*SolarSystem.ReferenceFlux;
        public static float SolarHeat(float flux) =>
            Mathf.InverseLerp(3.6f*SolarSystem.ReferenceFlux,7*SolarSystem.ReferenceFlux,flux);
        LandingGear gear;
        Expedition game;
        void Awake()
        {
            game=FindAnyObjectByType<Expedition>();
            gear=skin.GetComponent<LandingGear>();
            if(game && game.Model)
            {
                skin.Bind(game.Model,KestrelDrives.Ports(game,game.Model),null,game.Model);
                foreach(var part in game.Model.Parts)
                {
                    if(part.Material!="K / silica laminate" || part.Path!="Kestrel/Observation glazing") continue;
                    var pane=new PressurePane(part.Transform.GetComponent<MeshFilter>(),false,game.Model);
                    if(part.Bounds.center.x<0) forward=pane;
                    else observation=pane;
                }
            }
            else
            {
                forward=new PressurePane(skin.transform,false);
                observation=new PressurePane(skin.transform,true);
            }
        }

        Pane Window(Vector3 point,Vector3 inward,float reach,out Vector3 contact,out PressurePane hit)
        {
            contact=point;
            hit=forward;
            var zone=hit?.Trace(point,inward,reach,out contact)??Pane.None;
            if(zone!=Pane.None) return zone;
            // The panes of a hull with a plan belong to its plating, see HullPlating.Glazed.
            hit=observation;
            return hit?.Trace(point,inward,reach,out contact)??Pane.None;
        }

        // Share of an instrument's reach that is left behind the glass here.
        // Crazing and running water scatter light but never hide a whole animal.
        internal float PaneClarity(Vector3 point)
        {
            float haze=LocalHull?Mathf.Max(forward?.Haze(point)??0,observation?.Haze(point)??0):0;
            float water=game.InOrbit?0:Mathf.InverseLerp(.35f,1,game.weather.Airflow.Rain);
            return (1-.35f*haze)*(1-.2f*water);
        }

        void ImpactSound(Vector3 point,float speed,bool leg)
        {
            if(game && game.sounds) game.sounds.Collision(point,speed,leg);
            else if(impact && impact.clip) impact.Strike(impact.clip,.72f);
        }

        // Used only by the sweep's glazing proxies. Damage requires a second
        // surface test at the actual point where the obstacle reached the pane.
        public bool ProjectPane(Vector3 point,Vector3 normal,out Vector3 panePoint)
        {
            panePoint=point;
            return float.IsFinite(point.sqrMagnitude) && float.IsFinite(normal.sqrMagnitude) &&
                normal.sqrMagnitude>.0001f && Window(point,normal.normalized,.85f,out panePoint,out _)!=Pane.None;
        }

        internal void ReadPressure(float local,float outside)
        {
            Pressure=local;
            ambient=outside;
            UpdateVent();
        }

        // A puncture draws gas from its own room, even if the listener
        // stands on the protected side of a closed bulkhead.
        internal ShipType ObservedHull => game ? game.ObservedHull : Fleet.Active;
        // Ignore sub-display differences, including the crew wire's .025 kPa steps.
        internal static float Gain(Opening hole,float delta) =>
            Mathf.Sqrt(Mathf.Max(0,Mathf.Abs(delta)-.1f)/101.3f)*Mathf.Clamp01(hole.Rate*.09f);

        // Only the outer end of a puncture can touch soil. A tunnel may
        // expose it even while the hillside above the ship stays put.
        internal Color EarthAt(in Opening hole)
        {
            if(hole.Hatch || hole.Pane!=Pane.None || !game || game.InOrbit || !game.Local.InGround || game.Local.Digging)
                return Color.clear;
            var offset=game.Rotation*hole.Point;
            double east=game.Latitude*OceanWorld.Radius+offset.x, north=game.SurfaceAngle*OceanWorld.Radius+offset.z;
            float depth=-GroundLedger.Gap(east,game.Local.Position.y+offset.y,north) ?? game.Local.SoilSeen(game.Rotation,hole.Point);
            if(depth<=0) return Color.clear;
            var earth=CrashPlume.Tint(OceanWorld.World,east,north,0);
            earth.a=Mathf.Clamp01(depth/.08f);
            return earth;
        }

        // How far the side door has taken a hole in its leaf along.
        internal Vector3 Carried(in Opening hole) => hole.Hatch ? Vector3.zero : Carried(hole.Point);
        internal Vector3 Carried(Vector3 rest) => skin.Plating is { Leafed:true } hull && ObservedHull.Walls.OnLeaf(rest) ? hull.LeafShift : Vector3.zero;

        internal float VentFlow(Opening hole,out float delta)
        {
            delta=0;
            if(Carried(hole)!=Vector3.zero) return 0;
            delta=game ? game.Atmosphere.Pressure(ObservedHull.Air.At(hole.Point))-ambient
                : PressureDelta;
            return Gain(hole,delta);
        }

        void UpdateVent()
        {
            skin.Gaskets(openings);
            // The loudest opening may change after an individual room
            // equalizes with the exterior. Keep the fault indication intact.
            LeakGain=0;
            if(openings.Count>0 || mouths.Count>0) _=Mouths;
            float pitch=1;
            Vector3 source=LeakPoint;
            if(LocalHull)
                foreach(var hole in openings)
                {
                    float gain=VentFlow(hole,out _), choke=MouthOf(hole)?.Choke??0;
                    // Pressed through a narrower hole it is louder first, and then gone.
                    gain*=(1+.3f*Mathf.Sin(Mathf.PI*choke))*(1-Mathf.Pow(choke,6));
                    if(gain<=LeakGain) continue;
                    source=hole.Point;
                    LeakGain=gain;
                    pitch=1+1.1f*choke*choke;
                }
            if(!CanSeal && vent.transform.position!=source) vent.transform.position=source;
            if(vent.pitch!=pitch) vent.pitch=pitch;
            bool audible=LeakGain>0;
            if(venting==audible) return;
            venting=audible;
            if(venting) vent.Play();
            else vent.Stop();
        }

        // Keep fractional coating loss across short ticks. Surface erosion
        // cannot create a puncture or toggle an existing pressure seal.
        double corrosion;
        public void Corrode(float loss)
        {
            if(!(loss>0) || !float.IsFinite(loss) || Integrity<=0 || Debris) return;
            corrosion+=loss;
            Weather(loss);
            float before=Integrity;
            Integrity=Mathf.Max(0,(float)(Integrity-corrosion));
            corrosion-=before-Integrity;
            if(Integrity>0) return;
            corrosion=0; // Do not apply excess loss to a future field brace.
            // The thinnest plates are on the shoulder beside the boarding stair,
            // where a crew can walk up to them.
            if(!skin.Surface(new Vector3(9,1.95f,-1.2f),Vector3.left,out var worn)) worn=new Vector3(0,2.7f,0);
            LossPoint=worn;
            FailFrame(worn,true);
        }

        public void SolarExposure(SolarLight sun,float dt)
        {
            if(Debris || Integrity<=0 && !sun.Fatal || !(dt>0) || !float.IsFinite(dt)) return;
            if(!sun.Fatal && (!(sun.Flux>SolarLimit) || !float.IsFinite(sun.Flux))) return;
            // Thermal protection rejects the rated incident power. Integrate
            // only excess flux, already attenuated by any intervening planet.
            float burnt=sun.Fatal ? Integrity : Mathf.Min(Integrity,2*(sun.Flux/SolarLimit-1)*dt);
            Integrity-=burnt;
            Weather(burnt);
            if(Integrity>0) return;
            var game=FindAnyObjectByType<Expedition>();
            var toward=game ? Quaternion.Inverse(game.Rotation)*sun.Direction : sun.Direction;
            LossTime=Time.time;
            LossPoint=new Vector3(0,1,-1.46f)+toward;
            Debris=gameObject.AddComponent<Wreckage>();
            Debris.Disintegrate(game,LossPoint,-toward);
        }

        // Dynamic pressure relative to a 60 kPa mounting limit. The link
        // presents less area and a shorter moment arm as it folds inboard.
        public void AirLoad(float density,Vector3 relativeVelocity,float dt,float scale=1)
        {
            if(!(dt>0) || !float.IsFinite(dt) || Integrity<=0) return;
            float speed2=relativeVelocity.sqrMagnitude;
            float extension=gear.Extension;
            GearLoad=LegsIntact>0 && density>0 && float.IsFinite(density) && float.IsFinite(speed2)
                ? .5f*1.225f*Mathf.Clamp01(density)*speed2*extension*extension/60000 : 0;
            if(extension>0 && LegsIntact>0 && float.IsFinite(speed2))
                PeakGearAirspeed=Mathf.Max(PeakGearAirspeed,Mathf.Sqrt(speed2));

            bool wasAtRisk=GearRisk;
            GearRisk=false;
            if(GearLoad>0 && game && game.GearDown)
            {
                float speed=Mathf.Sqrt(speed2);
                float limit=speed/Mathf.Sqrt(GearLoad);
                float caution=ProximityFlight.GearCautionSpeed(limit,scale);
                GearRisk=GearLoad>=.8f || speed>=caution;
                // Keep the low mark tied to the first call. Releasing
                // boost changes the forecast without unloading the legs.
                if(GearRisk && !wasAtRisk) resetLoad=Mathf.Min(.45f,.6f*GearLoad);
            }
            GearLow=!GearRisk && (resetLoad==0 || GearLoad<resetLoad);


            if(GearLoad<=1)
            {
                overloadTime=Mathf.Max(0,overloadTime-dt);
                return;
            }

            // A transient spike strains the mounts. Under sustained loading
            // the windward strut goes first, then the next exposed attachment.
            overloadTime+=dt*Mathf.Min(2,GearLoad-1);
            while(overloadTime>=1 && LegsIntact>0)
            {
                overloadTime-=1;
                int first=-1;
                for(int i=0;i<broken.Length;i++)
                    if(!broken[i] && (first<0 || Vector3.Dot(relativeVelocity,LandingGear.Feet[i]-LandingGear.Feet[first])>0))
                        first=i;
                legLoss[first]="air load";
                BreakLeg(first,Vector3.down-relativeVelocity.normalized*3,true);
                ImpactSound(LandingGear.Feet[first],Mathf.Sqrt(speed2),true);
            }
            if(LegsIntact==0)
            {
                GearLoad=overloadTime=0;
                GearRisk=false;
            }
        }

        internal const int OuterDoor=1;

        // A blow of 30 m/s opens the metal and one of 13 a window, unless the caller knows better.
        public void Contact(Vector3 point,Vector3 normal,float speed,int section,bool? tears=null,string cause="impact")
        {
            if(!float.IsFinite(speed) || speed<=2 || Debris || section<0 || section>5 ||
                !float.IsFinite(point.sqrMagnitude) || !float.IsFinite(normal.sqrMagnitude) || normal.sqrMagnitude<.0001f) return;
            normal.Normalize();
            if(section==OuterDoor)
            {
                if(!game || !game.steps || !game.steps.OuterPlate) return;
                Strike(new StrikeRecord { Point=point,Normal=normal,Speed=speed,Direct=true,OuterDoor=true });
            }
            else if(section==0)
            {
                bool glass=false, leaf=false;
                if(!HatchSeal(point,normal,speed,out _) && skin.Plating is { Leafed:true } hull && hull.OnLeaf(point,normal,.42f,out var rest,out glass))
                    (leaf,point)=(true,rest);
                if(!leaf) glass=skin.Plating?.Glazed(point,normal,out _)==true;
                Strike(new StrikeRecord { Point=point,Normal=normal,Speed=speed,Direct=true,OuterDoor=leaf,
                    Torn=Fleet.Active.Skin.Rends && (tears ?? (speed>=30 || speed>=13 && glass)) },wind:cause=="wind");
            }
            // The strut shears before its shoe can load the pressure liner.
            // Remaining velocity drives a separate contact if the keel hits.
            else if(speed>ShearSpeed && LegIntact(section-2))
            {
                legLoss[section-2]=cause;
                BreakLeg(section-2,normal);
                ImpactSound(point,speed,true);
            }
        }
        // Set down on her skin. It is scored at a walking pace and dented above that,
        // and more of the same in the same place adds nothing.
        internal void Scrape(Vector3 point,Vector3 inward,float speed)
        {
            if(!(speed>=.7f) || !float.IsFinite(speed) || Debris || !(inward.sqrMagnitude>.0001f)) return;
            foreach(var old in strikes) if(old.Speed>=speed-.5f && (old.Point-point).sqrMagnitude<.5f) return;
            Strike(new StrikeRecord { Point=point,Normal=inward.normalized,Speed=speed,Direct=true });
        }

        void BreakLeg(int i,Vector3 normal,bool airborne=false)
        {
            if(broken[i]) return;
            Revision++;
            broken[i]=true;
            LegsIntact--;
            if(game && LocalHull)
            {
                game.Hands.Bump(12);
                game.LegBroken();
            }
            var parts=gear.Parts(i);
            if(game && !game.InOrbit)
                looseGear.Add(new ShearedGear(game,parts,normal,airborne));
            foreach(var part in parts) part.gameObject.SetActive(false);
        }

        internal void DriftGear(float dt)
        {
            for(int i=looseGear.Count-1;i>=0;i--)
            {
                var leg=looseGear[i];
                if(!Debris && leg.Advance(game,dt)) continue;
                leg.Dispose();
                looseGear.RemoveAt(i);
            }
        }

        void ClearGear()
        {
            foreach(var leg in looseGear) leg.Dispose();
            looseGear.Clear();
        }

        public void Touchdown(float speed,Vector3 normal,bool gearDown,bool water)
        {
            if(!float.IsFinite(speed) || speed<0 || !float.IsFinite(normal.sqrMagnitude) || Integrity<=0) return;
            if(water)
            {
                // Distributed slamming loads fatigue the frame. They cannot cut
                // an opening, fracture a pane or unseat an attachment like rock.
                if(speed<=WaterLimit) return;
                float ratio=15/(speed-WaterLimit);
                float fatigue=13/(1+ratio*ratio);
                Integrity-=Mathf.Min(Mathf.Max(0,Integrity-1),fatigue);
                // It still dishes the plates that took the load.
                if(Kestrel.Active && normal.sqrMagnitude>.0001f)
                    Strike(new StrikeRecord { Point=Keel(normal=normal.normalized),Normal=normal,Speed=Mathf.Min(speed,100),Slap=true });
                return;
            }
            if(speed<=GearLimit || normal.sqrMagnitude<.0001f) return;
            normal.Normalize();
            int first=-1,second=-1;
            if(gearDown && normal.y>0)
            {
                for(int i=0;i<LandingGear.Feet.Length;i++)
                {
                    if(broken[i]) continue;
                    float depth=Vector3.Dot(normal,LandingGear.Feet[i]);
                    if(first<0 || depth<Vector3.Dot(normal,LandingGear.Feet[first]))
                    {
                        second=first;
                        first=i;
                    }
                    else if(second<0 || depth<Vector3.Dot(normal,LandingGear.Feet[second])) second=i;
                }
                if(first>=0)
                {
                    if(speed>8) Contact(LandingGear.Feet[first],normal,speed,first+2);
                    if(speed>12 && second>=0) Contact(LandingGear.Feet[second],normal,speed,second+2);
                    return;
                }
            }
            // A distributed load has no measured intersection to pierce.
            Strike(new StrikeRecord { Point=Keel(normal),Normal=normal,Speed=speed });
        }

        static Vector3 Keel(Vector3 normal) => Fleet.Active.Plan!=null ? Fleet.Active.Walls.Middle(normal.y<0) : Kestrel.Active ? new Vector3(0,normal.y<0?3.22f:-1.31f,1) :
            normal.y<0 ? new Vector3(0,2.74f,-2.73f) : new Vector3(0,-.56f,-1.46f);

        // Project the swept side proxy onto the actual rounded seal in
        // hull.py. A dent in the door centre or an adjacent rail cannot
        // rupture the gasket. Use only closing speed into the jamb.
        bool HatchSeal(Vector3 point,Vector3 inward,float speed,out Vector3 seal)
        {
            if(Fleet.Active.Walls is HullWalls walls) return walls.Seal(point,inward,speed,game && (wrenched || game.CargoRamp?.Safe==true),out seal);
            seal=default;
            if(point.x<1.85f || point.x>2.25f || inward.x>-.65f || -inward.x*speed<16) return false;
            var rim=point+inward*((1.98f-point.x)/inward.x);
            var offset=new Vector2(rim.z+3.32f,rim.y-1.03f);
            var core=new Vector2(Mathf.Clamp(offset.x,-.427f,.427f),Mathf.Clamp(offset.y,-.897f,.897f));
            var edge=offset-core;
            // The outer lip sits 2 mm proud of the 133 mm corner radius.
            const float radius=.135f;
            if(Mathf.Abs(edge.magnitude-radius)>.04f) return false;
            var lip=core+edge.normalized*radius;
            seal=new Vector3(1.98f,1.03f+lip.y,lip.x-3.32f);
            return true;
        }

        // A frame that stops this hard twists. The hatch collar is the largest
        // hole in the pressure hull, so its gasket is the first seal to go.
        internal void RackHatch()
        {
            foreach(var hole in openings) if(hole.Hatch) return;
            if(Fleet.Active.Plan is string plan)
            {
                var door=ShipPlan.Load(plan).Door(Fleet.Active.Air.Leaf(ShipAir.Control.Hatch));
                float side=Mathf.Sign(door.center.x);
                float height=Fleet.Active==ShipType.Heron ? door.center.y : 1.06f;
                Contact(new(door.center.x+.19f*side,height,door.center.z+.5f*door.size.z),Vector3.left*side,18,0,cause:"wind");
                return;
            }
            Contact(Kestrel.Active ? new(2.9f,1.0215f,-3.183f) : new(2.1f,1.03f,-2.758f),Vector3.left,18,0,cause:"wind");
        }

        // Too much wind on an open ramp, where nothing has struck it. The rim that the
        // shut leaf would press on goes with the hinges, and the hood over it buckles.
        bool wrenched;
        internal void Wrench(Vector3 rim,Vector3 inward)
        {
            wrenched=true;
            Contact(rim,inward,18,0,cause:"wind");
            wrenched=false;
            Contact(new Vector3(0,3.4f,rim.z+.8f),Vector3.down,12,0,cause:"wind");
        }

        static bool LoadsLiner(Vector3 point,Vector3 inward)
        {
            // The fairings and engine bells lie outside the pressure vessel.
            // Reject interior points and strikes directed away from its liner.
            if(Fleet.Active.Walls is HullWalls walls) return walls.Loads(point,inward);
            if(Mathf.Abs(point.x)>2.25f || point.z< -6.65f) return false;
            var liner=new Vector3(Mathf.Clamp(point.x,-1.72f,1.72f),
                Mathf.Clamp(point.y,-.11f,2.46f),Mathf.Clamp(point.z,-6.09f,3.92f));
            return Vector3.Dot(inward,(liner-point).normalized)>.4f;
        }

        // The skin at a contact of the hull with the ground, and whether a room lies behind it.
        // Under the wheel arches, the legs and the engines there is none.
        internal bool Tears(Vector3 near,Vector3 inward,out Vector3? at)
        {
            at=null;
            if(skin.Plating?.OnLeaf(near,inward,1.2f,out var rest,out _)==true)
            {
                at=rest+skin.Plating.LeafShift;
                return LoadsLiner(rest,inward);
            }
            if(skin.Plating?.Touch(near,inward,1.2f,out var found)!=true) return false;
            at=found;
            return LoadsLiner(found,inward) && skin.Plating.Opens(found,inward,true,out _,out _);
        }

        void Strike(StrikeRecord hit,bool restoring=false,bool wind=false)
        {
            var point=hit.Point;
            var normal=hit.Normal;
            float speed=hit.Speed;
            bool direct=hit.Direct,patched=hit.Patched;
            // A side door that can tear keeps the blow in its own pose. Kestrel's cover only dents.
            bool cover=hit.OuterDoor && skin.Plating?.Leafed!=true;
            if(!restoring && !cover) Loosen(hit);
            if(!restoring && game && !hit.Slap)
            {
                // Metal is dragged and scored the way the hull was sliding, and
                // keeps some of what it slid on.
                hit.Slide=Slip(Vector3.ProjectOnPlane(Quaternion.Inverse(game.Rotation)*game.Local.Velocity,normal));
                hit.Ground=HullWound.Ground.Under(game);
            }
            if(hit.Slap)
            {
                skin.Dent(hit,false,out _);
                if(skin.ContactPoint is Vector3 dish) Mark(dish,"Plates dished",1.4f);
                if(restoring) return;
                Revision++;
                RecordStrike(hit);
                return;
            }
            // A disabled ship can keep tumbling. Later contacts still deform
            // metal and break glass without moving the original failure site.
            bool carryingLoad=Integrity>0;
            // Normal kinetic energy above the 2 m/s elastic limit. The skin at
            // the contact is crumpled at 10 m/s. The frame has a much larger
            // reserve, exhausted by a 50 m/s normal strike. HullWound shows both.
            float energy=speed*speed-4;
            float force=HullWound.Dent(speed);
            var bearing=point;
            var zone=Window(point,normal,.025f,out var contact,out var glazing);
            if(cover)
            {
                // Only the cover was hit. Never project through it to the jamb
                // or to the pressure shell behind its open position.
                if(!restoring) hit.Point-=game.steps.OuterPlate.transform.localPosition;
                skin.Dent(hit,false,out _);
            }
            else if(direct && zone!=Pane.None)
            {
                bearing=contact;
                if(speed>=5)
                {
                    bool opened=glazing.Fracture(zone,contact,force,!patched && speed>=13,out var hole);
                    if(!opened) Mark(contact,"Glass fracture",.57f);
                    if(!restoring && buckle) impact.Strike(buckle,.12f+.22f*force);
                    if(opened) Breach(Hole(hole,normal,zone,false,Mathf.InverseLerp(13,45,speed),point));
                }
            }
            else if(direct && !hit.OuterDoor && HatchSeal(point,normal,speed,out var seal))
            {
                // Wind loads the rim and sometimes the hood too. Only the seal
                // gives the audible buckle, with no collision or impact rumble.
                if(wind && buckle && (!game || !game.sounds || game.sounds.Listening))
                {
                    // A one-shot on impact also lists its default clip as audible.
                    if(!doorBuckle) doorBuckle=gameObject.AddComponent<AudioSource>();
                    doorBuckle.Strike(buckle,.34f);
                }
                bearing=seal;
                if(patched) Mark(seal,"Gasket patch",.72f);
                else Breach(Hole(seal,Fleet.Active.Walls?.Stern(seal)==true?Vector3.forward:Vector3.left*Mathf.Sign(seal.x),Pane.None,true,1,point));
            }
            else
            {
                // A major strike can cut the pressure shell only when the
                // deformable mesh actually loses material at the contact.
                bool tear=direct && hit.Rends && LoadsLiner(point,normal);
                if(skin.Dent(hit,tear,out var hole))
                {
                    bearing=hole;
                    var window=!skin.ContactGlass ? Pane.None : hole.z>2.9f ? Pane.Windscreen : Pane.Observation;
                    Breach(Hole(hole,normal,window,false,0,point,HullGash.Of(hit)));
                }
                else if(skin.ContactPoint is Vector3 dent)
                {
                    bearing=dent;
                    if(skin.ContactGlass) Mark(dent,"Glass fracture",.57f);
                    else Mark(dent,speed<10?"Plate dented":speed<22?"Plates buckled":"Plates torn",.36f+force+.5f*HullWound.Wreck(speed));
                }
                // A rigid fairing or a fully crushed sheet still transmits a
                // load. A missed sweep beyond all bearing surfaces does not.
                else if(direct && !FrameBearing(point,out bearing)) return;
            }
            if(direct)
            {
                if(restoring) Jar(hit,forward,observation);
                else later.Enqueue(()=>Jar(hit,forward,observation));
                if(game) game.VesselLights?.Impact(point,speed);
            }
            if(restoring) return;
            float loss=100*Mathf.Clamp01(energy/(50*50-4));
            Integrity=Mathf.Max(0,Integrity-loss);
            Revision++;
            RecordStrike(hit);
            if(!wind) ImpactSound(point,speed,false);
            if(carryingLoad && Integrity<=0)
            {
                // Loss of load-bearing strength disables propulsion, even
                // when the surviving pressure liner is still airtight.
                LossPoint=point;
                FailFrame(bearing,false);
            }
        }

        // Cracks spread through one pane after another, a frame apart.
        readonly Queue<System.Action> later=new();

        static Vector3 Slip(Vector3 v)
        {
            v=Vector3.ClampMagnitude(v,300);
            return new Vector3(Mathf.Round(v.x*100),Mathf.Round(v.y*100),Mathf.Round(v.z*100))/100;
        }

        // A disabled frame is always a broken frame that the crew can find. The
        // skin round it folds, inside and out, until a depot replaces it.
        void FailFrame(Vector3 bearing,bool eroded)
        {
            LossTime=FailedAt=Time.time;
            FrameAnchor=bearing;
            FrameEroded=eroded;
            var frame=new FrameRecord { Point=bearing,Eroded=eroded };
            for(int i=frames.Count-1;i>=0;i--)
            {
                if((frames[i].Eroded!=eroded || Mathf.Abs(frames[i].Point.z-bearing.z)>=1) && (i>0 || frames.Count<FrameLimit)) continue;
                skin.Forget(frames[i]);
                frames.RemoveAt(i);
            }
            frames.Add(frame);
            Show(frame,false);
        }

        void Show(FrameRecord frame,bool restoring=true)
        {
            skin.Fail(frame);
            if(restoring) Craze(frame,forward,observation);
            else
            {
                later.Enqueue(()=>Craze(frame,forward,null));
                later.Enqueue(()=>Craze(frame,null,observation));
            }
            if(!frame.Eroded && game) game.VesselLights?.Shake(frame.Point);
        }

        // Quartz cannot follow the frame that holds it, and crazes on both sides.
        static void Craze(in FrameRecord frame,PressurePane left,PressurePane right)
        {
            if(frame.Eroded || !Kestrel.Active) return;
            foreach(var pane in new[]{ left,right })
                for(int side=-1;side<=1;side+=2)
                {
                    var from=new Vector3(side*4.6f,1.1f,Mathf.Clamp(frame.Point.z,2.2f,10.5f));
                    if(pane==null || Mathf.Abs(from.z-frame.Point.z)>2.4f) continue;
                    var zone=pane.Trace(from,Vector3.left*side,3.4f,out var contact);
                    if(zone!=Pane.None) pane.Fracture(zone,contact,.55f,false,out _);
                }
            // The racked bow panes crack in the pilot's view.
            foreach(var pane in new[]{ left,right })
                for(int side=-1;side<=1;side+=2)
                {
                    if(pane==null) continue;
                    var zone=pane.Trace(new Vector3(side*.95f,1.45f+.15f*side,15),Vector3.back,4,out var contact);
                    if(zone!=Pane.None) pane.Fracture(zone,contact,.9f,false,out _);
                }
        }

        // A hard blow to the metal crazes the quartz beside it.
        static void Jar(in StrikeRecord hit,PressurePane left,PressurePane right)
        {
            if(hit.Speed<15 || !Kestrel.Active) return;
            float reach=.75f*HullWound.Blow(hit.Point,hit.Normal,default,hit.Speed,0,false,false).radius;
            foreach(var pane in new[]{ left,right })
            {
                if(pane==null) continue;
                for(int k=0;k<(hit.Point.z>9?6:3);k++)
                {
                    float height=k%3==0 ? .55f : k%3==1 ? 1.15f : 1.8f;
                    bool bow=k>2;
                    var from=bow ? new Vector3(hit.Point.x,height,15) : new Vector3(Mathf.Sign(hit.Point.x)*4.8f,height,Mathf.Clamp(hit.Point.z,1.1f,12));
                    var way=bow ? Vector3.back : Vector3.left*Mathf.Sign(hit.Point.x);
                    if((from-hit.Point).sqrMagnitude>49) continue;
                    var zone=pane.Trace(from,way,4,out var contact);
                    if(zone==Pane.None) continue;
                    if((contact-hit.Point).sqrMagnitude>reach*reach)
                    {
                        if(hit.Point.y<height) k+=2-k%3; // higher glass is further still
                        continue;
                    }
                    pane.Fracture(zone,contact,.25f+.6f*HullWound.Wreck(hit.Speed),false,out _);
                    break;
                }
            }
        }

        void Weather(float loss)
        {
            Erosion=Mathf.Min(1,Erosion+loss*.01f);
            skin.Weather(Erosion,Scour);
        }

        internal float Erosion { get; private set; }
        internal float FailedAt { get; private set; }=float.NegativeInfinity;
        internal IReadOnlyList<FrameRecord> Frames => frames;

        static bool FrameBearing(Vector3 point,out Vector3 bearing)
        {
            // The side threshold and upper glazing supports stand proud of
            // the collision boxes. Keep their surveyed positions as well.
            float nearest=float.PositiveInfinity;
            bearing=point;
            foreach(var station in LandingSupport.Stations)
            {
                float distance=(point-station).sqrMagnitude;
                if(distance>=nearest) continue;
                nearest=distance;
                bearing=station;
                if(nearest==0) return true;
            }
            // Reuse the sweep's load-bearing shapes, including engine mounts.
            // Allow one contact footprint for the proxy-to-surface offset.
            for(int group=0;group<2;group++)
            {
                var sections=group==0?HullSweep.Hull:HullSweep.Fairings;
                foreach(var section in sections)
                {
                    var contact=Vector3.Max(section.min,Vector3.Min(section.max,point));
                    float distance=(point-contact).sqrMagnitude;
                    if(distance>=nearest) continue;
                    nearest=distance;
                    bearing=contact;
                    if(nearest==0) return true;
                }
            }
            return nearest<=.36f*.36f;
        }

        internal static Opening Hole(Vector3 p,Vector3 n,Pane zone,bool hatch,float size=1,Vector3 source=default,HullGash gash=default)
        {
            if(hatch) return new(p,n,n.z>.5f?"Cargo gate gasket ruptured":"Door gasket ruptured",10,Pane.None,true,1,source,HullGash.Rim(n));
            // A small tear leaves time to find it. A large one empties the room in seconds.
            float rate=zone==Pane.None ? 25 : 21;
            if(gash.Any) rate=Mathf.Lerp(8,50,size=gash.Size);
            else if(zone==Pane.None) gash=HullGash.Round(n,size,p);
            if(zone==Pane.None) return new(p,n,p.z>3?"Forward hull punctured":
                p.z< -3?"Aft hull punctured":"Pressure hull punctured",rate,zone,false,size,source,gash);
            return new(p,n,zone switch
            {
                Pane.Observation=>"Observation pane breached",
                Pane.Port=>"Windscreen port breach",
                Pane.Starboard=>"Windscreen starboard breach",
                _=>"Windscreen centre breach"
            },rate,zone,false,size,source,gash);
        }

        void Breach(Opening breach)
        {
            var point=breach.Point;
            var fault=breach.Fault;
            float rate=breach.Rate;
            foreach(var opening in openings)
                if(opening.Fault==fault && (opening.Point-point).sqrMagnitude<.0064f) return;
            if(!guestHull)
                for(int i=marks.Count-1;i>=0;i--)
                    if((marks[i].Point-point).sqrMagnitude<.09f) marks.RemoveAt(i);
            if(!guestHull) game?.Foam?.Forget(point);
            openings.Add(breach);
            LeakRate=Mathf.Min(55,LeakRate+rate);
            if(rate>StrongestLeak.Rate) StrongestLeak=breach;
            UpdateVent();
        }

        void SealOpenings()
        {
            openings.Clear();
            StrongestLeak=default;
            LeakRate=0;
            UpdateVent();
        }

        // A brace for the frame. Holes stay open until somebody seals them by hand.
        public void Patch()
        {
            if(!CanPatch) return;
            Revision++;
            later.Clear();
            Integrity=10;
            for(int i=0;i<frames.Count;i++)
            {
                var frame=frames[i];
                frame.Braced=true;
                frames[i]=frame;
            }
            LossPoint=FrameAnchor=Vector3.zero;
            FrameEroded=false;
            LossTime=0;

            skin.RestoreHull();
            forward?.Repair();
            observation?.Repair();
            foreach(var hit in strikes) Strike(hit,true);
            foreach(var frame in frames) Show(frame);
            if(game && game.Hull==ShipType.Swift && game.sounds) game.sounds.FrameBraced();
        }

        public void Service()
        {
            if(Debris) return;
            Revision++;
            later.Clear();
            skin.RestoreHull();
            if(game) game.VesselLights?.Repair();
            marks.Clear();
            strikes.Clear();
            frames.Clear();
            Erosion=0;
            Scour=default;
            skin.Weather(0,Scour);
            FailedAt=float.NegativeInfinity;
            game?.Foam?.Scrub();
            Integrity=100;
            corrosion=0;
            LossPoint=FrameAnchor=Vector3.zero;
            FrameEroded=false;
            LossTime=0;
            SealOpenings();
            overloadTime=GearLoad=PeakGearAirspeed=resetLoad=0;
            GearRisk=false;
            GearLow=true;
            System.Array.Clear(legLoss,0,4);
            LegsIntact=4;
            ClearGear();
            System.Array.Clear(broken,0,4);
            gear.Refresh();
            forward?.Repair();
            observation?.Repair();
        }

        void OnDestroy()
        {
            ClearGear();
            foreach(var m in mouths) m.Probe?.Dispose();
            if(survey) Destroy(survey);
            if(structure) Destroy(structure);
            forward?.Repair();
            observation?.Repair();
        }
    }
}
