using UnityEngine;

namespace Heliopause
{
    public sealed class HullDamage : MonoBehaviour
    {
        public DentableHull skin;
        public AudioSource impact,vent;
        public AudioClip buckle;
        public Wreckage Debris { get; private set; }
        public float LossTime { get; private set; }
        public Vector3 LossPoint {get;private set;}
        PressurePane forward,port;
        public bool GlassOpen => (forward?.Punctured??false) || (port?.Punctured??false);
        public float Integrity { get; private set; } = 100;
        public float Pressure { get; private set; } = 101.3f;
        public bool CanSeal => Integrity>0 && leak==0;
        public string Fault { get; private set; } = "";
        public int LegsIntact { get; private set; } = 4;
        readonly bool[] broken=new bool[4];
        public bool LegIntact(int i) => !broken[i];
        float gasket, forwardStress, sideStress, leak, overloadTime;
        public float GearLoad { get; private set; }
        internal const float WaterLimit=7, GearLimit=3, ShearSpeed=6;
        public const float SolarLimit=5*SolarSystem.ReferenceFlux;
        public static float SolarHeat(float flux) =>
            Mathf.InverseLerp(3*SolarSystem.ReferenceFlux,7*SolarSystem.ReferenceFlux,flux);
        LandingGear gear;
        void Awake()
        {
            gear=skin.GetComponent<LandingGear>();
        }

        public void AirCycle(float dt,bool ventilate,bool open,float altitude)
        {
            float ambient=94*Mathf.Exp(-Mathf.Max(0,altitude)/7700);
            float pump=Integrity>0 && ventilate && !open && Pressure<101.3f ? 4.2f : 0;
            float loss=(open?70:leak)*Mathf.Sqrt(Mathf.Max(.01f,Pressure/101.3f));
            // Contaminated exterior air cannot replenish breathable pressure.
            Pressure=Mathf.Clamp(Pressure+(pump-loss)*dt,0,101.3f);
            if(open) Pressure=Mathf.MoveTowards(Pressure,ambient,90*dt);
            if(leak>0) vent.volume=Mathf.Sqrt(Pressure/101.3f)*Mathf.Clamp01(leak*.09f);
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
                impact.PlayOneShot(impact.clip,.72f);
            }
            if(LegsIntact==0) GearLoad=overloadTime=0;
        }

        public void Contact(Vector3 point,Vector3 normal,float speed,int section)
        {
            if(!float.IsFinite(speed) || speed<=2 || Debris || section<0 || section==1 || section>5 ||
                !float.IsFinite(point.sqrMagnitude) || !float.IsFinite(normal.sqrMagnitude) || normal.sqrMagnitude<.0001f) return;
            normal.Normalize();
            if(section==0) Strike(point,normal,speed);
            // The strut shears before its shoe can load the pressure liner.
            // Remaining velocity drives a separate contact if the keel hits.
            else if(speed>ShearSpeed && LegIntact(section-2))
            {
                BreakLeg(section-2,normal);
                impact.PlayOneShot(impact.clip,.72f);
            }
        }
        void BreakLeg(int i,Vector3 normal)
        {
            if(broken[i]) return;
            broken[i]=true;
            LegsIntact--;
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
            var point=normal.y<0 ? new Vector3(0,2.74f,-2.73f) : new Vector3(0,-.56f,-1.46f);
            Strike(point,normal,speed);
        }

        void Strike(Vector3 point,Vector3 normal,float speed)
        {
            if(Integrity<=0) return;
            // Normal kinetic energy above the 2 m/s elastic limit. Local
            // crumpling saturates at 10 m/s. The whole frame has a much
            // larger reserve, exhausted by a 50 m/s normal strike.
            float energy=speed*speed-4;
            float force=Mathf.Clamp01(energy/(10*10-4));
            float loss=100*Mathf.Clamp01(energy/(50*50-4));
            Integrity=Mathf.Max(0,Integrity-loss);
            impact.PlayOneShot(impact.clip,.25f+.69f*force);
            // The outboard fairings and engine bells are outside the pressure vessel.
            bool shell=Mathf.Abs(point.x)<=2.25f && point.z>=-6.65f;
            bool front=shell && point.z>4.55f && point.y>.46f && point.y<2.45f;
            bool side=shell && point.x>1.4f && point.z> -2.27f && point.z<.65f && point.y>.57f && point.y<2.19f;
            bool hatch=shell && point.x>1.4f && Mathf.Abs(point.z+3.32f)<.94f && point.y>=0 && point.y<2.2f;
            bool puncture=shell && !front && !side && !hatch && speed>=10.6f;
            skin.Dent(point,normal,force,puncture);
            if(hatch)
            {
                gasket+=force;
                if(gasket>.48f) Breach(point,"Hatch gasket ruptured",7);
            }
            else if(front || side)
            {
                var pane=front?(forward??=new PressurePane(skin.transform,false)):(port??=new PressurePane(skin.transform,true));
                float glazing=front?(forwardStress+=force):(sideStress+=force);
                pane.Fracture(point,glazing);
                if(buckle && force>.11f) impact.PlayOneShot(buckle,.3f+.4f*force);
                if(glazing>.45f) Breach(point,front?"Windscreen seal failed":"Observation seal failed",9+glazing*3);
                if(pane.Punctured) leak=Mathf.Max(leak,21);
            }
            else if(puncture) Breach(point,"Hull punctured",17);
            if(Integrity<=0)
            {
                // The damaged frame stays in one piece, with its cabin,
                // gear, collision surfaces and external repair point intact.
                LossTime=Time.time;
                LossPoint=point;
                Breach(point,front?"Windscreen frame collapsed":side?"Observation frame collapsed":
                    hatch?"Hatch frame collapsed":point.z>3?"Forward hull ruptured":
                    point.z< -3?"Aft hull ruptured":"Pressure hull ruptured",45);
            }
        }

        void Breach(Vector3 point,string fault,float loss)
        {
            Fault=fault;
            vent.transform.position=point;
            if(!vent.isPlaying) vent.Play();
            leak=Mathf.Min(55,leak+loss);
        }

        public void Service()
        {
            if(Debris) return;
            vent.Stop();
            skin.RestoreHull();
            Integrity=100;
            LossPoint=Vector3.zero;
            LossTime=0;
            Fault="";
            gasket=forwardStress=sideStress=leak=overloadTime=GearLoad=0;
            LegsIntact=4;
            System.Array.Clear(broken,0,4);
            gear.Refresh();
            forward?.Repair();
            port?.Repair();
        }

        void OnDestroy()
        {
            forward?.Repair();
            port?.Repair();
        }
    }
}
