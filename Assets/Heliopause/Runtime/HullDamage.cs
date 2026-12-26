using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class HullDamage : MonoBehaviour
    {
        public DentableHull skin;
        public AudioSource impact,vent;
        public AudioClip buckle;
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
            internal Opening(Vector3 point,Vector3 normal,string fault,float rate,Pane pane,bool hatch)
            {
                Point=point; Normal=normal; Fault=fault; Rate=rate; Pane=pane; Hatch=hatch;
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
        float Flow => Mathf.Sqrt(Mathf.Abs(PressureDelta)/101.3f);
        public float LeakGain => Flow*Mathf.Clamp01(LeakRate*.09f);
        public string Fault { get; private set; } = "";
        public int LegsIntact { get; private set; } = 4;
        readonly bool[] broken=new bool[4];
        public bool LegIntact(int i) => !broken[i];
        float ambient, overloadTime;
        bool venting;
        public float GearLoad { get; private set; }
        internal const float WaterLimit=7, GearLimit=3, ShearSpeed=6;
        public const float SolarLimit=5*SolarSystem.ReferenceFlux;
        public static float SolarHeat(float flux) =>
            Mathf.InverseLerp(3*SolarSystem.ReferenceFlux,7*SolarSystem.ReferenceFlux,flux);
        LandingGear gear;
        Expedition game;
        void Awake()
        {
            game=FindAnyObjectByType<Expedition>();
            gear=skin.GetComponent<LandingGear>();
            if(game && game.Model)
            {
                skin.Bind(game.Model);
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
            hit=forward;
            var zone=hit.Trace(point,inward,reach,out contact);
            if(zone!=Pane.None) return zone;
            hit=observation;
            return hit.Trace(point,inward,reach,out contact);
        }

        void ImpactSound(Vector3 point,float speed,bool leg)
        {
            if(game && game.sounds) game.sounds.Collision(impact,point,speed,leg);
            else if(impact && impact.clip) impact.PlayOneShot(impact.clip,.72f);
        }

        // Used only by the sweep's glazing proxies. Damage requires a second
        // surface test at the actual point where the obstacle reached the pane.
        public bool ProjectPane(Vector3 point,Vector3 normal,out Vector3 panePoint)
        {
            panePoint=point;
            return float.IsFinite(point.sqrMagnitude) && float.IsFinite(normal.sqrMagnitude) &&
                normal.sqrMagnitude>.0001f && Window(point,normal.normalized,.85f,out panePoint,out _)!=Pane.None;
        }

        public void AirCycle(float dt,bool ventilate,bool open,float altitude,float storm=0)
        {
            if(!(dt>0) || !float.IsFinite(dt)) return;
            ambient=WorldAtmosphere.Pressure(OceanWorld.World,altitude,storm);
            // Exterior gas equalizes pressure. Expedition tracks breathable
            // oxygen independently, including mixing at equal pressure.
            if(open || !CanSeal)
                Pressure=Mathf.MoveTowards(Pressure,ambient,(open?90:LeakRate*Flow)*dt);
            else if(Integrity>0 && ventilate)
                Pressure=Mathf.MoveTowards(Pressure,101.3f,4.2f*dt);
            UpdateVent();
        }

        void UpdateVent()
        {
            bool audible=LeakGain>(venting?.005f:.02f);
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
            float before=Integrity;
            Integrity=Mathf.Max(0,(float)(Integrity-corrosion));
            corrosion-=before-Integrity;
            if(Integrity>0) return;
            LossTime=Time.time;
            LossPoint=new Vector3(0,2.7f,0);
            if(CanSeal) Fault="Hull erosion exhausted the frame";
        }

        public void SolarExposure(SolarLight sun,float dt)
        {
            if(Debris || Integrity<=0 && !sun.Fatal || !(dt>0) || !float.IsFinite(dt)) return;
            if(!sun.Fatal && (!(sun.Flux>SolarLimit) || !float.IsFinite(sun.Flux))) return;
            // Thermal protection rejects the rated incident power. Integrate
            // only excess flux, already attenuated by any intervening planet.
            Integrity=sun.Fatal ? 0 : Mathf.Max(0,Integrity-2*(sun.Flux/SolarLimit-1)*dt);
            if(Integrity>0) return;
            var game=FindAnyObjectByType<Expedition>();
            var toward=game ? Quaternion.Inverse(game.Rotation)*sun.Direction : sun.Direction;
            Fault="Stellar heat destroyed the hull";
            LossTime=Time.time;
            LossPoint=new Vector3(0,1,-1.46f)+toward;
            Debris=gameObject.AddComponent<Wreckage>();
            Debris.Disintegrate(game,LossPoint,-toward);
        }

        // Dynamic pressure relative to a 60 kPa mounting limit. The link
        // presents less area and a shorter moment arm as it folds inboard.
        public void AirLoad(float density,Vector3 relativeVelocity,float dt)
        {
            if(!(dt>0) || !float.IsFinite(dt) || Integrity<=0) return;
            float speed2=relativeVelocity.sqrMagnitude;
            float extension=gear.Extension;
            GearLoad=LegsIntact>0 && density>0 && float.IsFinite(density) && float.IsFinite(speed2)
                ? .5f*1.225f*Mathf.Clamp01(density)*speed2*extension*extension/60000 : 0;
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
                BreakLeg(first,Vector3.down-relativeVelocity.normalized*3);
                ImpactSound(LandingGear.Feet[first],Mathf.Sqrt(speed2),true);
            }
            if(LegsIntact==0) GearLoad=overloadTime=0;
        }

        public void Contact(Vector3 point,Vector3 normal,float speed,int section)
        {
            if(!float.IsFinite(speed) || speed<=2 || Debris || section<0 || section==1 || section>5 ||
                !float.IsFinite(point.sqrMagnitude) || !float.IsFinite(normal.sqrMagnitude) || normal.sqrMagnitude<.0001f) return;
            normal.Normalize();
            if(section==0) Strike(point,normal,speed,true);
            // The strut shears before its shoe can load the pressure liner.
            // Remaining velocity drives a separate contact if the keel hits.
            else if(speed>ShearSpeed && LegIntact(section-2))
            {
                BreakLeg(section-2,normal);
                ImpactSound(point,speed,true);
            }
        }
        void BreakLeg(int i,Vector3 normal)
        {
            if(broken[i]) return;
            broken[i]=true;
            LegsIntact--;
            Mark(LandingGear.Feet[i]+Vector3.up*.35f,"Strut lost",.95f,true);
            var parts=gear.Parts(i);
            Shed(parts,LandingGear.Feet[i]+Vector3.up*.25f,normal);
            foreach(var part in parts) part.gameObject.SetActive(false);
        }

        void Shed(Transform[] parts,Vector3 center,Vector3 impulse)
        {
            var wreck=new GameObject("Sheared "+parts[0].name);
            wreck.transform.position=center;
            foreach(var part in parts)
            {
                var copy=Instantiate(part,part.position,part.rotation,wreck.transform);
                copy.localScale=part.lossyScale;
                if(Surveying && part.TryGetComponent<MeshRenderer>(out var source) && copy.TryGetComponent<MeshRenderer>(out var shed))
                    shed.sharedMaterials=Finishes(source);
            }
            var collider=wreck.AddComponent<BoxCollider>();
            collider.size=new(.95f,.72f,1.2f);
            var body=wreck.AddComponent<Rigidbody>();
            body.mass=43;
            body.linearVelocity=impulse*2.4f+Vector3.right*Mathf.Sign(center.x)*3.5f;
            body.angularVelocity=new(2.4f,-1,3);
            foreach(var c in GetComponentsInChildren<Collider>()) Physics.IgnoreCollision(c,collider);
            Destroy(wreck,12);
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
            var point=Kestrel.Active ? new Vector3(0,normal.y<0?3.22f:-1.31f,1) :
                normal.y<0 ? new Vector3(0,2.74f,-2.73f) : new Vector3(0,-.56f,-1.46f);
            Strike(point,normal,speed,false);
        }

        // Project the swept side proxy onto the actual rounded seal in
        // hull.py. A dent in the door centre or an adjacent rail cannot
        // rupture the gasket. Use only closing speed into the jamb.
        static bool HatchSeal(Vector3 point,Vector3 inward,float speed,out Vector3 seal)
        {
            if(Kestrel.Active) return KestrelLiner.Seal(point,inward,speed,out seal);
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

        static bool LoadsLiner(Vector3 point,Vector3 inward)
        {
            // The fairings and engine bells lie outside the pressure vessel.
            // Reject interior points and strikes directed away from its liner.
            if(Kestrel.Active) return KestrelLiner.Loads(point,inward);
            if(Mathf.Abs(point.x)>2.25f || point.z< -6.65f) return false;
            var liner=new Vector3(Mathf.Clamp(point.x,-1.72f,1.72f),
                Mathf.Clamp(point.y,-.11f,2.46f),Mathf.Clamp(point.z,-6.09f,3.92f));
            return Vector3.Dot(inward,(liner-point).normalized)>.4f;
        }

        void Strike(Vector3 point,Vector3 normal,float speed,bool direct,bool restoring=false,bool patched=false)
        {
            if(Integrity<=0) return;
            // Normal kinetic energy above the 2 m/s elastic limit. Local
            // crumpling saturates at 10 m/s. The whole frame has a much
            // larger reserve, exhausted by a 50 m/s normal strike.
            float energy=speed*speed-4;
            float force=Mathf.Clamp01(energy/(10*10-4));
            if(!restoring)
            {
                float loss=100*Mathf.Clamp01(energy/(50*50-4));
                Integrity=Mathf.Max(0,Integrity-loss);
                RecordStrike(point,normal,speed,direct);
                ImpactSound(point,speed,false);
            }
            if(direct && game) game.VesselLights?.Impact(point,speed);
            var zone=Window(point,normal,.025f,out var contact,out var glazing);
            if(direct && zone!=Pane.None)
            {
                if(speed>=5)
                {
                    bool opened=glazing.Fracture(zone,contact,force,!patched && speed>=13,out var hole);
                    if(!opened) Mark(contact,"Glass fracture",.57f);
                    if(!restoring && buckle) impact.PlayOneShot(buckle,.3f+.4f*force);
                    if(opened) Breach(hole,normal,zone switch
                    {
                        Pane.Observation=>"Observation pane breached",
                        Pane.Port=>"Windscreen port breach",
                        Pane.Starboard=>"Windscreen starboard breach",
                        _=>"Windscreen centre breach"
                    },21,zone);
                }
            }
            else if(direct && HatchSeal(point,normal,speed,out var seal))
            {
                if(patched) Mark(seal,"Gasket patch",.72f);
                else Breach(seal,Vector3.left,"Hatch gasket ruptured",10,hatch:true);
            }
            else
            {
                // A major strike can cut the pressure shell only when the
                // deformable mesh actually loses material at the contact.
                bool tear=!patched && direct && speed>=30 && LoadsLiner(point,normal);
                if(skin.Dent(point,normal,force,tear,out var hole))
                    Breach(hole,normal,hole.z>3?"Forward hull punctured":
                        hole.z< -3?"Aft hull punctured":"Pressure hull punctured",25);
                else if(skin.ContactPoint is Vector3 dent) Mark(dent,"Plate deformation",.36f+force);
            }
            if(Integrity<=0)
            {
                // Loss of load-bearing strength disables propulsion, even
                // when the surviving pressure liner is still airtight.
                LossTime=Time.time;
                LossPoint=point;
                if(CanSeal) Fault="Structural frame failed";
            }
        }

        void Breach(Vector3 point,Vector3 normal,string fault,float rate,Pane pane=Pane.None,bool hatch=false)
        {
            foreach(var opening in openings)
                if(opening.Fault==fault && (opening.Point-point).sqrMagnitude<.0064f) return;
            var breach=new Opening(point,normal,fault,rate,pane,hatch);
            openings.Add(breach);
            Mark(point,fault,.96f,true);
            LeakRate=Mathf.Min(55,LeakRate+rate);
            if(rate>StrongestLeak.Rate)
            {
                StrongestLeak=breach;
                Fault=fault;
                vent.transform.position=point;
            }
            UpdateVent();
        }

        void SealOpenings()
        {
            Fault="";
            openings.Clear();
            StrongestLeak=default;
            LeakRate=0;
            UpdateVent();
        }

        public void Patch()
        {
            if(Debris || Integrity>0 && CanSeal) return;
            Integrity=Mathf.Max(Integrity,10);
            LossPoint=Vector3.zero;
            LossTime=0;

            // Close the holes but keep the creases and crazing. Future
            // contacts can puncture the same panel again. A repaired gasket
            // never warrants rebuilding the rest of the vessel.
            bool rebuild=false;
            foreach(var opening in openings)
            {
                rebuild|=!opening.Hatch;
                sites.RemoveAll(site=>site.Label==opening.Fault);
                if(opening.Hatch) Mark(opening.Point,"Gasket patch",.72f);
            }
            SealOpenings();
            if(rebuild)
            {
                skin.RestoreHull();
                forward?.Repair();
                observation?.Repair();
            }
            for(int i=0;i<strikes.Count;i++)
            {
                var hit=strikes[i];
                hit.Patched=true;
                strikes[i]=hit;
                if(rebuild) Strike(hit.Point,hit.Normal,hit.Speed,hit.Direct,true,true);
            }
        }

        public void Service()
        {
            if(Debris) return;
            skin.RestoreHull();
            if(game) game.VesselLights?.Repair();
            sites.Clear();
            strikes.Clear();
            Integrity=100;
            corrosion=0;
            LossPoint=Vector3.zero;
            LossTime=0;
            SealOpenings();
            overloadTime=GearLoad=0;
            LegsIntact=4;
            System.Array.Clear(broken,0,4);
            gear.Refresh();
            forward?.Repair();
            observation?.Repair();
        }

        void OnDestroy()
        {
            if(survey) Destroy(survey);
            if(structure) Destroy(structure);
            forward?.Repair();
            observation?.Repair();
        }
    }
}
