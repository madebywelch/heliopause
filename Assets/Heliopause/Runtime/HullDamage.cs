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
        public bool DishIntact { get; private set; } = true;
        public int LegsIntact { get; private set; } = 4;
        readonly bool[] broken=new bool[4];
        public bool LegIntact(int i) => !broken[i];
        float gasket, forwardStress, sideStress, leak, overloadTime;
        public float GearLoad { get; private set; }
        public const float SolarLimit=5*SolarSystem.ReferenceFlux;
        public static float SolarHeat(float flux) =>
            Mathf.InverseLerp(3*SolarSystem.ReferenceFlux,7*SolarSystem.ReferenceFlux,flux);
        LandingGear gear;
        Transform dish;
        void Awake()
        {
            dish=skin.transform.Find("Dish");
            gear=skin.GetComponent<LandingGear>();
        }

        public void AirCycle(float dt,bool ventilate,bool open,float altitude)
        {
            float ambient=94*Mathf.Exp(-Mathf.Max(0,altitude)/7700);
            float pump=ventilate && !open && Pressure<101.3f ? 4.2f : 0;
            float loss=(open?70:leak)*Mathf.Sqrt(Mathf.Max(.01f,Pressure/101.3f));
            // Contaminated exterior air cannot replenish breathable pressure.
            Pressure=Mathf.Clamp(Pressure+(pump-loss)*dt,0,101.3f);
            if(open) Pressure=Mathf.MoveTowards(Pressure,ambient,90*dt);
            if(leak>0) vent.volume=Mathf.Sqrt(Pressure/101.3f)*Mathf.Clamp01(leak*.09f);
        }

        public void SolarExposure(SolarLight sun,float dt)
        {
            if(Integrity<=0 || !(dt>0) || !float.IsFinite(dt)) return;
            if(!sun.Fatal && (!(sun.Flux>SolarLimit) || !float.IsFinite(sun.Flux))) return;
            // Thermal protection rejects the rated incident power. Integrate
            // only excess flux, already attenuated by any intervening planet.
            Integrity=sun.Fatal ? 0 : Mathf.Max(0,Integrity-2*(sun.Flux/SolarLimit-1)*dt);
            if(Integrity>0) return;
            var game=FindAnyObjectByType<Expedition>();
            var toward=game ? Quaternion.Inverse(game.Rotation)*sun.Direction : sun.Direction;
            LoseHull(game,"Stellar heat destroyed the hull",new Vector3(0,1,-1.46f)+toward,-toward,0);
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
            if(!float.IsFinite(speed) || speed<2 || Integrity<=0 || section<0 || section>5 ||
                !float.IsFinite(point.sqrMagnitude) || !float.IsFinite(normal.sqrMagnitude) || normal.sqrMagnitude<.0001f) return;
            if(section==1 && speed>5) BreakDish(normal);
            if(section>=2 && speed>6) BreakLeg(section-2,normal);
            Strike(point,normal,section==0?speed:speed*.58f);
        }
        void BreakDish(Vector3 normal)
        {
            if(!DishIntact) return;
            DishIntact=false;
            if(!dish) return;
            Shed(new[]{dish},new(0,3.54f,-2.73f),normal);
            dish.gameObject.SetActive(false);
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
            collider.size=parts.Length==1 ? new(1.3f,.83f,.9f) : new(.95f,.72f,1.2f);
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
                float overload=Mathf.Max(0,speed-7);
                float fatigue=13*overload*overload/(overload*overload+225);
                Integrity-=Mathf.Min(Mathf.Max(0,Integrity-1),fatigue);
                return;
            }
            if(!gearDown || LegsIntact<3) speed+=5;
            if(speed<=3) return;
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
                if(speed>8 && first>=0) BreakLeg(first,normal);
                if(speed>12 && second>=0) BreakLeg(second,normal);
            }
            var point=normal.y<0 ? new Vector3(0,2.74f,-2.73f) :
                first>=0 ? LandingGear.Feet[first]*.72f : new Vector3(0,-.56f,-1.46f);
            if(normal.y<0 && speed>4) BreakDish(normal);
            Strike(point,normal,speed*.86f);
        }

        public void Strike(Vector3 point,Vector3 normal,float speed)
        {
            if(!float.IsFinite(speed) || speed<2 || Integrity<=0) return;
            float energy=(speed*speed-4)/96;
            float force=Mathf.Clamp01(energy);
            Integrity=Mathf.Max(0,Integrity-45*Mathf.Min(2.3f,force+Mathf.Max(0,energy-1)*.35f));
            impact.PlayOneShot(impact.clip,.25f+.69f*force);
            skin.Dent(point,normal,force,energy>=1.12f);
            vent.transform.position=point;
            bool front=point.z>4.55f && point.y>.46f;
            bool side=point.x>1.4f && point.z> -2.27f && point.z<.65f && point.y>.57f;
            if(point.x>1.4f && Mathf.Abs(point.z+3.32f)<.94f)
            {
                gasket+=force;
                if(gasket>.48f) Breach("Hatch gasket ruptured",7);
            }
            else if(front || side)
            {
                var pane=front?(forward??=new PressurePane(skin.transform,false)):(port??=new PressurePane(skin.transform,true));
                float glazing=front?(forwardStress+=force):(sideStress+=force);
                pane.Fracture(point,glazing);
                if(buckle && force>.11f) impact.PlayOneShot(buckle,.3f+.4f*force);
                if(glazing>.45f) Breach(front?"Windscreen seal failed":"Observation seal failed",9+glazing*3);
                if(pane.Punctured) leak=Mathf.Max(leak,21);
            }
            else if(energy>=1.12f) Breach("Hull punctured",17);
            if(speed>=14.5f) BreakDish(normal);
            if(Integrity<=0)
                LoseHull(FindAnyObjectByType<Expedition>(),"Pressure hull lost",point,normal,speed);
        }

        void LoseHull(Expedition game,string reason,Vector3 point,Vector3 normal,float speed)
        {
            Fault=reason;
            LossTime=Time.time;
            LossPoint=point;
            Debris=gameObject.AddComponent<Wreckage>();
            Debris.Break(game,point,normal,speed);
        }

        void Breach(string fault,float loss)
        {
            Fault=fault;
            if(!vent.isPlaying) vent.Play();
            leak=Mathf.Min(55,leak+loss);
        }

        public void Service()
        {
            if(Debris) return;
            vent.Stop();
            skin.RestoreHull();
            Integrity=100;
            Fault="";
            gasket=forwardStress=sideStress=leak=overloadTime=GearLoad=0;
            DishIntact=true;
            if(dish) dish.gameObject.SetActive(true);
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
