using System;
using Heliopause;
using UnityEngine;
using UnityEngine.Rendering;
using static Heliopause.DriveLayout;

public sealed class EngineWash : MonoBehaviour
{
    [Serializable]
    sealed class Bell
    {
        public Transform exit;
        public Light glow;
        public Renderer flame;
        public Vector3 axis;
        [NonSerialized] public float drive;
        // The scene has four main outlets. Not every ship does.
        [NonSerialized] public bool present=true;
        [NonSerialized] public Transform body;
        [NonSerialized] public Vector3 mouth;
        // From the pose of that body to the frame that the flame was built in, and
        // which way it blows now.
        [NonSerialized] public Quaternion hold=Quaternion.identity;
        [NonSerialized] public Vector3 way;
        public ParticleSystemForceField momentum;
    }

    [Serializable]
    sealed class Bank
    {
        public Renderer[] outlets;
        public Light lamp;
        public Circuit circuit;
        public float side;
        [NonSerialized] public float drive;
    }
    [SerializeField] Bank[] controls = Array.Empty<Bank>();
    [SerializeField] Renderer nozzles;
    [SerializeField] int lightSlot = -1;
    [SerializeField] Bell[] bells = Array.Empty<Bell>();
    [SerializeField] ParticleSystem plume;
    [SerializeField] Transform jets;
    readonly System.Random random = new(9231);
    readonly RaycastHit[] ground = new RaycastHit[12];
    MaterialPropertyBlock emission, pulse;
    float start, carry, transfer;
    // Four fixed main outlets followed by two pairs of vertical lift jets.
    // ShoreReflection, Flora and the CPU water solver consume this layout.
    public const int OutletCount = 8;
    // Unity fixes a global array's capacity on its first upload, even across
    // script reloads. Keep the eight-jet layout distinct from six-jet sessions.
    public static readonly int JetMouth = Shader.PropertyToID("_JetMouth8");
    public static readonly int JetDirection = Shader.PropertyToID("_JetDirection8");
    readonly Vector4[] outlets = new Vector4[OutletCount];
    readonly Vector4[] directions = new Vector4[OutletCount];
    public bool GetOutlet(int index, out Vector3 origin, out Vector3 axis, out float strength)
    {
        origin = outlets[index];
        axis = directions[index];
        strength = outlets[index].w;
        return strength > .001f;
    }
    // Submerged lift jets force gas back to the surface around the keel.
    // Pass the same venting depth to the spray and displacement solvers.
    internal float VentDepth(int index) => directions[index].w;
    public float MainDrive { get; private set; }
    public float ChamberDrive { get; private set; }
    public float LiftDrive { get; private set; }
    public float PortDrive { get; private set; }
    public float StarboardDrive { get; private set; }

#if UNITY_EDITOR
    public void Initialize(Transform hull, ParticleSystem rain)
    {
        foreach (var part in hull.GetComponentsInChildren<Renderer>(true))
        {
            if (!part.name.StartsWith("Nozzles", StringComparison.Ordinal)) continue;
            int slot = Array.FindIndex(part.sharedMaterials, m => m && m.name == "HullLight");
            if (slot < 0) continue;
            nozzles = part;
            lightSlot = slot;
            break;
        }
        if (!nozzles)
            throw new InvalidOperationException("Missing emissive nozzle throats on " + hull.name);
        Transform Child(string title, Vector3 position, Transform parent=null)
        {
            var child = new GameObject(title).transform;
            child.SetParent(parent ? parent : transform, false);
            child.localPosition = position;
            return child;
        }
        jets = Child("Exhaust cones", Vector3.zero);
        var shader = ShoreBuilder.MaterialAsset("Exhaust", "Exhaust");
        Renderer Outlet(Transform group, Vector3 port, Vector3 exhaust, float radius, float reach=1)
        {
            // The shader integrates a canonical jet with a .46 radius and -Z axis.
            float scale = radius / .46f;
            var volume = GameObject.CreatePrimitive(PrimitiveType.Cube);
            volume.name = "Plasma";
            DestroyImmediate(volume.GetComponent<Collider>());
            volume.transform.SetParent(group,false);
            volume.transform.localPosition = port + exhaust * (4.7f * scale * reach);
            volume.transform.localRotation = Quaternion.FromToRotation(Vector3.back,exhaust);
            volume.transform.localScale = new Vector3(2.6f, 2.6f, 10*reach) * scale;
            var r = volume.GetComponent<Renderer>();
            r.sharedMaterial = shader;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return r;
        }
        var forces = rain.externalForces;
        forces.enabled = true;
        forces.influenceFilter = ParticleSystemGameObjectFilter.List;
        Bell Attach(string name, Vector3 position, Vector3 axis, float radius)
        {
            var exit=Child(name,position,jets);
            var flame=Outlet(exit,Vector3.zero,axis,radius);
            var glow=Child("Exhaust light",axis*.47f,exit).gameObject.AddComponent<Light>();
            glow.type=LightType.Point;
            glow.range=4.8f;
            glow.intensity=0;
            var field=Child("Plume momentum",axis*1.85f,exit).gameObject.AddComponent<ParticleSystemForceField>();
            field.shape=ParticleSystemForceFieldShape.Sphere;
            field.endRange=1.85f;
            field.enabled=false;
            forces.AddInfluence(field);
            return new Bell { exit=exit, axis=axis, flame=flame, glow=glow, momentum=field };
        }
        Bell Main(string name,float x) => Attach(name,new Vector3(x,Height,Exit),Vector3.back,.321f);
        bells=new[]
        {
            Main("Port outer",-Outer), Main("Port inner",-Inner),
            Main("Starboard inner",Inner), Main("Starboard outer",Outer),
            Attach("Port fore lift",new(-1.151f,-.622f,ForeArm),Vector3.down,Lift),
            Attach("Starboard fore lift",new(1.151f,-.622f,ForeArm),Vector3.down,Lift),
            Attach("Port aft lift",new(-2.62f,-.235f,-AftArm),Vector3.down,Lift),
            Attach("Starboard aft lift",new(2.62f,-.235f,-AftArm),Vector3.down,Lift)
        };
        ValidateMounts();

        var banks = new System.Collections.Generic.List<Bank>();
        void Mount(Circuit circuit,float side,Vector3 center,Vector3 axis,float radius,int count=1,Vector3 step=default)
        {
            var root=Child((side<0?"Port ":"Starboard ")+circuit,center,jets);
            var bank=new Bank { circuit=circuit, side=side, outlets=new Renderer[count] };
            for(int i=0;i<count;i++)
            {
                bank.outlets[i]=Outlet(root,step*(i-(count-1)*.5f),axis,radius,1.65f);
                bank.outlets[i].enabled=false;
            }
            bank.lamp=Child("Jet glow",axis*(1.6f*radius),root).gameObject.AddComponent<Light>();
            bank.lamp.type=LightType.Point;
            bank.lamp.color=new Color(.52f,.78f,1);
            bank.lamp.range=radius*8;
            bank.lamp.enabled=false;
            banks.Add(bank);
        }
        foreach(float s in new[]{-1f,1f})
        {
            var pair=Vector3.forward*.175f;
            Mount(Circuit.LateralAft,s,new(AftRcs*s,1.425f,-SideAft),Vector3.right*s,.054f,2,pair);
            Mount(Circuit.LateralFore,s,new(2.065f*s,1.425f,SideFore),Vector3.right*s,.054f,2,pair);
            Mount(Circuit.Trim,s,new(.594f*s,-.260f,5.0625f),Vector3.down,Trim,2,pair);
            Mount(Circuit.RollUp,s,new(RollArm*s,-.18f,ChineFore),Vector3.down,Chine);
            Mount(Circuit.RollDown,s,new(RollArm*s,.81f,ChineFore),Vector3.up,Chine);
            Mount(Circuit.Dorsal,s,new(2.62f*s,2.70f,-AftArm),Vector3.up,Dorsal);
            Mount(Circuit.Reverse,s,new(3.125f*s,1.32f,-4.575f),Vector3.forward,Reverse);
            var axis=new Vector3(s*.911f,0,.412f).normalized;
            Mount(Circuit.Brake,s,new Vector3(s*1.690f,.703f,5.629f)+axis*.118f,axis,Brake,3,
                new Vector3(s*.410f,0,-.912f).normalized*.172f);
        }
        controls=banks.ToArray();
        plume=Child("Entrained spray",Vector3.zero).gameObject.AddComponent<ParticleSystem>();
        plume.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = plume.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 450;
        var emit = plume.emission;
        emit.enabled = false;
        var shape = plume.shape;
        shape.enabled = false;
        var size = plume.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1,AnimationCurve.Linear(0,.3f,1,1));
        var alpha = plume.colorOverLifetime;
        alpha.enabled = true;
        var fade = new Gradient { alphaKeys = new[] { new GradientAlphaKey(1, .12f), new GradientAlphaKey(0, 1) } };
        alpha.color = fade;
        var particles = plume.GetComponent<ParticleSystemRenderer>();
        particles.sharedMaterial = ShoreBuilder.MaterialAsset("Spray", "Spray");
        particles.shadowCastingMode = ShadowCastingMode.Off;
        jets.gameObject.SetActive(false);
    }

    // The FBX and jet layout are built by different tools. Measure the imported
    // throat centres in ship coordinates before saving a newly assembled scene.
    void ValidateMounts()
    {
        var vertices=nozzles.GetComponent<MeshFilter>().sharedMesh.vertices;
        foreach(var bell in bells)
        {
            if(bell.axis!=Vector3.back) continue;
            var exit=bell.exit.position;
            Bounds throat=default;
            bool found=false;
            foreach(var vertex in vertices)
            {
                var p=nozzles.transform.TransformPoint(vertex);
                if (Mathf.Abs(p.x-exit.x)>.5f*(DriveLayout.Outer-DriveLayout.Inner)) continue;
                if (found) throat.Encapsulate(p);
                else throat=new Bounds(p,Vector3.zero);
                found=true;
            }
            var delta=throat.center-exit;
            if (!found || new Vector2(delta.x,delta.y).magnitude>.002f || delta.z<0 || delta.z>.48f)
                throw new InvalidOperationException($"{bell.exit.name} exhaust at {exit:F4} does not align with the imported throat at {throat.center:F4}. Check Hull.fbx and DriveLayout.");
        }
    }
#endif

    KestrelDrives kestrel,visited;

    // Reuse the scene's plasma volumes and rain force fields. The eight
    // outlets are the same ones consumed by sea, dust, vegetation and spray.
    internal void UseKestrel(KestrelModel model)
    {
        if (kestrel!=null) return;
        kestrel=new KestrelDrives(model,transform);
        nozzles=null;
        plume.GetComponent<ParticleSystemRenderer>().enabled=true;
        for(int i=0;i<bells.Length;i++)
        {
            var bell=bells[i];
            var bore=model.Type.Outlets[i];
            bell.present=bore.Radius>0;
            if(!bell.present) continue;
            // A gimballed nozzle carries its flame and its light with it.
            // Her table gives the mouths as the parked ship has them.
            if(model.Type==ShipType.Heron)
            {
                // Heron's four lift outlets are the main bells. In the mesh
                // they point aft. Both their cant and turn live on the body.
                var plan=model.Rig.Plan;
                var drawn=plan.Find(plan.main,o=>o.body==bore.Body,bore.Body);
                bell.body=model.Rig.Body(drawn.body);
                bell.mouth=drawn.point;
                bell.hold=Quaternion.FromToRotation(bell.axis,drawn.axis);
            }
            else if(bore.Body!=null)
            {
                var root=model.Rig.Root;
                bell.body=model.Rig.Body(bore.Body);
                bell.mouth=bell.body.InverseTransformPoint(root.TransformPoint(bore.Point));
                bell.hold=Quaternion.Inverse(bell.body.rotation)*root.rotation;
            }
            bell.exit.localPosition=bore.Point;
            KestrelDrives.Volume(bell.flame,bell.axis,bore.Radius,bore.Reach);
        }
        foreach(var bank in controls)
        {
            var socket=kestrel.Seat(bank.circuit,bank.side);
            if(socket.radius==0)
            {
                bank.lamp.enabled=false;
                foreach(var outlet in bank.outlets) outlet.enabled=false;
                bank.outlets=Array.Empty<Renderer>();
                continue;
            }
            bank.lamp.transform.parent.localPosition=socket.mouth;
            bank.lamp.transform.localPosition=socket.axis*.13f;
            bank.lamp.range=socket.radius*9;
            // Each Kestrel circuit has one full-bore exit per side.
            for(int i=1;i<bank.outlets.Length;i++) bank.outlets[i].enabled=false;
            Array.Resize(ref bank.outlets,1);
            KestrelDrives.Volume(bank.outlets[0],socket.axis,socket.radius,true);
        }
        SeatMainLight(model.Type);
        if(model.Type.Plan==null) kestrel.Finish();
    }

    void SeatMainLight(ShipType ship)
    {
        // Swift's fixed bell flares for 46 cm. Light the inner wall from
        // inside the lip and keep the unshadowed light out of the cabin.
        var main=bells[0];
        bool recessed=ship==ShipType.Swift;
        main.glow.transform.localPosition=main.axis*(recessed ? -.15f : .47f);
        main.glow.range=recessed ? .75f : 4.8f;
    }

    // A visitor borrows the captain's shell and engines. The axes and bore
    // sizes match on both hulls, but every lamp and exhaust has a new seat.
    internal void UseVessel(ShipType ship,KestrelDrives drives)
    {
        if(kestrel==null) return;
        visited=drives;
        SeatMainLight(ship);
        for(int i=0;i<bells.Length;i++) bells[i].exit.localPosition=ship.Outlets[i].Point;
        foreach(var bank in controls)
            bank.lamp.transform.parent.localPosition=KestrelDrives.Socket(bank.circuit,bank.side,ship).mouth;
    }

    readonly JetDust dust = new();
    internal RegolithSpray Regolith { get; } = new();
    public int DustCount => dust.Count;
    public int DustEmitted => dust.Emitted;

    void Awake()
    {
        dust.Initialize(transform);
        SetThroats(0);
    }
    void OnDestroy()
    {
        dust.Dispose();
        Regolith.Dispose();
        kestrel?.Dispose();
    }

    void SetThroats(float heat)
    {
        if(kestrel!=null)
        {
            kestrel.Heat(heat,bells[4].drive,bells[6].drive);
            visited?.Heat(heat,bells[4].drive,bells[6].drive);
            return;
        }
        if(!nozzles) return;
        emission??=new MaterialPropertyBlock();
        // The shared running-light material is emissive by default. Keep the
        // unlit chamber dark, including the first frame before flight ticks.
        emission.SetColor("_BaseColor",new Color(.13f,.11f,.10f));
        Vector3 color=Vector3.Lerp(new Vector3(1,.41f,.13f),new Vector3(.42f,.74f,1),
            Mathf.SmoothStep(0,1,heat*1.85f));
        emission.SetVector("_EmissionColor",color*(4.6f*Mathf.Sqrt(heat)));
        nozzles.SetPropertyBlock(emission,lightSlot);
    }

    void OnDisable()
    {
        dust.Clear();
        Regolith.Clear();
        MainDrive=ChamberDrive=LiftDrive=PortDrive=StarboardDrive=transfer=0;
        foreach(var bell in bells) bell.drive=0;
        SetThroats(0);
        Shader.SetGlobalVector("_Exhaust",Vector4.zero);
        Array.Clear(outlets,0,outlets.Length);
        Shader.SetGlobalVectorArray(JetMouth,outlets);
        if (jets) jets.gameObject.SetActive(false);
    }

    public void Simulate(Expedition game,float density,Vector3 wind,float dt)
    {
        if(!isActiveAndEnabled || dt<=0) return;
        dt=Mathf.Min(dt,.1f);
        density=Mathf.Clamp01(density);
        bool active=game.EngineOn && !game.Lost;
        float spool=active ? game.EngineSpool : 0;
        var command=game.Translation;
        // The lift keys are gravity-relative. Resolve them into nozzle axes
        // on the hull. HoldJets already contains the body-frame trim.
        if(game.Waterborne) command.y=0;
        else if(game.Hovering || game.InOrbit)
        {
            var inverse=Quaternion.Inverse(game.Rotation);
            var velocity=game.InOrbit?game.Path.LocalVelocity:game.Local.Velocity;
            float radial=0;
            if(game.Powered && game.Altitude<=ProximityFlight.DeepAltitude &&
                (game.Holding || command.sqrMagnitude>0))
                radial=-ProximityFlight.TurnLoad(velocity,game.Altitude);
            if(game.Holding)
            {
                // Brake opposite the current motion. Avoid lighting the
                // retrorockets at a stationary hover or during liftoff.
                if(!game.Local.Lifting) command-=inverse*Vector3.ClampMagnitude(velocity/17,1);
            }
            else
            {
                radial+=command.y;
                command.y=0;
            }
            command+=inverse*Vector3.up*radial;
        }
        else command.z=game.Output;
        if(game.Local.Lifting) command.y=Mathf.Max(.78f,command.y)*game.Local.LiftPressure;
        var loads=new Loads(command,game.Torque.x,game.Torque.y,game.RollTorque,game.RollCommand,kestrel!=null,game.Hull.LiftArms,game.Hull.SideArms);
        float main=loads.forward*spool;
        // In a neutral hover the power plant is loaded even though forward
        // translation is zero. A transfer draws additional field power.
        // Neither draws propulsive pressure from a coasting main bell.
        float fieldLoad=game.Route.Active ? .36f+.22f*Mathf.Clamp01(game.Route.SpeedKm/1350) : 0;
        transfer=active ? Mathf.MoveTowards(transfer,fieldLoad*spool,dt*2.8f) : 0;
        float charged=active ? Mathf.Lerp(game.Output,1,transfer) : 0;
        float ignition=Mathf.Clamp01(3*spool);
        start=3*ignition*(1-ignition);
        // Swift hands over to her stern bell at speed. Heron's aft pair
        // carries on pushing her all the way into orbit.
        bool turning=game.Hull.Turning, builder=game.Hull==ShipType.Heron;
        float far=!turning ? 1 : game.InOrbit || game.Route.Active ? 1 : Mathf.SmoothStep(0,1,Mathf.InverseLerp(110,260,game.PilotSpeed));
        float push=builder ? main : turning ? main*(1-.45f*far) : 0;
        main*=far;
        bool visible=false;
        float sum=0;
        pulse??=new MaterialPropertyBlock();
        pulse.SetFloat("_Control",1);
        float differential=0;
        foreach(var bank in controls)
        {
            if(bank.outlets.Length==0) continue;
            // The second pair of end jets faces aft on the Heron.
            float target=builder && bank.circuit==Circuit.Brake
                ? push : spool*loads.Demand(bank.circuit,bank.side);
            float previous=bank.drive;
            bank.drive=active ? Mathf.MoveTowards(previous,target,dt*14) : 0;
            if(bank.circuit==Circuit.RollUp) differential+=bank.side*bank.drive;
            if(bank.circuit==Circuit.RollDown) differential-=bank.side*bank.drive;
            bool on=bank.drive>.012f;
            visible|=on;
            if(previous==bank.drive) continue;
            bank.lamp.enabled=on;
            bank.lamp.intensity=bank.drive*.39f;
            pulse.SetFloat("_JetDrive",bank.drive);
            foreach(var outlet in bank.outlets)
            {
                outlet.enabled=on;
                if(on) outlet.SetPropertyBlock(pulse);
            }
        }
        PortDrive=Mathf.Clamp01(-.5f*differential);
        StarboardDrive=Mathf.Clamp01(.5f*differential);
        pulse.SetFloat("_Control",0);
        for(int i=0;i<bells.Length;i++)
        {
            var bell=bells[i];
            float demand=!bell.present ? 0 : i<4?main:Mathf.Max(spool*(i<6?loads.foreLift:loads.aftLift),(i<6?.35f:1)*push);
            bell.drive=active ? Mathf.MoveTowards(bell.drive,demand,dt*(demand>bell.drive?4:6)) : 0;
            float heat=i<4 && bell.present ? Mathf.Max(bell.drive,charged) : bell.drive;
            bool on=heat>.003f;
            visible|=on;
            bell.flame.enabled=bell.glow.enabled=on;
            if(i>=4 && on)
            {
                pulse.SetFloat("_JetDrive",bell.drive);
                bell.flame.SetPropertyBlock(pulse);
            }
            bell.glow.color=Color.Lerp(new Color(1,.48f,.18f),new Color(.43f,.72f,1),Mathf.Clamp01(heat*1.8f));
            bell.glow.intensity=heat*(i<4?3.2f:1.2f);
            if(bell.body) bell.exit.SetPositionAndRotation(bell.body.TransformPoint(bell.mouth),bell.body.rotation*bell.hold);
            bell.way=bell.exit.localRotation*bell.axis;
            var p=bell.exit.position;
            float pressure=bell.drive*density;
            outlets[i]=new Vector4(p.x,p.y,p.z,pressure);
            directions[i]=bell.way;
            if(i>=4 && game.WaterSite) directions[i].w=1.35f;
            sum+=bell.drive;
            var field=bell.momentum;
            bool blowing=bell.drive>.003f && density>.04f;
            if(field.enabled!=blowing) field.enabled=blowing;
            if(!blowing) continue;
            if(builder) field.directionX=bell.way.x*225*pressure;
            field.directionZ=bell.way.z*225*pressure;
            field.directionY=bell.way.y*225*pressure;
            field.gravity=-51*pressure;
        }
        MainDrive=builder ? Mathf.Max(0,-bells[6].way.z*bells[6].drive) : bells[0].drive;
        ChamberDrive=Mathf.Max(MainDrive,charged);
        LiftDrive=bells[4].drive;
        Shader.SetGlobalVector("_Exhaust",new Vector4(MainDrive,density,transfer,ChamberDrive));
        Shader.SetGlobalVectorArray(JetMouth,outlets);
        Shader.SetGlobalVectorArray(JetDirection,directions);
        if(jets.gameObject.activeSelf!=visible) jets.gameObject.SetActive(visible);
        SetThroats(ChamberDrive);
        dust.Advance(game,dt);
        Regolith.Advance(game,dt);
        for(int i=4;i<bells.Length;i++) Regolith.Blow(game,bells[i].exit.position,bells[i].way,bells[i].drive,dt);
        Regolith.Submit(game,transform);
        if(sum>0 && density>.04f)
        {
            var spray=plume.main;
            spray.gravityModifier=.3f*Orbit.GravityAt(0); // .54 on Vesper
            float ground=game.Local.Lifting && !game.WaterSite ?
                Mathf.SmoothStep(1,0,game.Local.Clearance/2.5f) : 0;
            // World-space particles live in the ship frame. A surface impact
            // travels with the receding ground, even when hovering into wind.
            var groundFlow=Quaternion.Inverse(game.Rotation)*Vector3.ClampMagnitude(
                game.weather.Airflow.Wind*.28f-game.Local.Velocity,36);
            Scatter(game,dt,wind,groundFlow,density,sum,ground);
        }
        dust.Submit(game.Rotation);
    }

    static float Wetness(Expedition game,GroundBed bed) =>
        bed.Surface==GroundBed.Kind.Snow ? 0 : Mathf.Clamp01(Mathf.InverseLerp(.45f,.95f,bed.Dark)+4*game.weather.Airflow.Rain);

    internal void TouchdownDust(Expedition game,Vector3 foot,Vector3 normal,GroundBed bed,float strength)
    {
        if(isActiveAndEnabled) dust.Sheet(game,foot,normal,strength,(1-bed.Hard)*(1-Wetness(game,bed)));
    }

    // What a heavy edge from a to b drives out of the ground as it comes down.
    // Dry grains and powder snow hang in the air, wet ground throws drops.
    internal void Squeeze(Expedition game,Vector3 a,Vector3 b,Vector3 ahead,Vector3 up,GroundBed bed,float strength,bool dropsOnly=false)
    {
        if(!isActiveAndEnabled || strength<=0) return;
        float Sample() => (float)random.NextDouble();
        bool snow=bed.Surface==GroundBed.Kind.Snow;
        float wet=Wetness(game,bed);
        float loose=1-bed.Hard;
        int puffs=dropsOnly ? 0 : Mathf.RoundToInt((3+9*strength*loose)*(1-wet));
        for(int i=0;i<puffs;i++)
        {
            float t=(i+Sample())/puffs;
            dust.Breathe(game,Vector3.Lerp(a,b,t)+up*.05f,ahead*((.35f+.7f*Sample())*strength)+up*(.12f+.25f*Sample()),
                (snow?1.5f:1)*strength*(.5f+.35f*Sample())*(.35f+.65f*loose),.20f+.13f*Sample(),snow);
        }
        int drops=Mathf.RoundToInt(110*wet*strength);
        for(int i=0;i<drops;i++)
        {
            float t=(i+Sample())/drops;
            plume.Emit(new ParticleSystem.EmitParams
            {
                position=Vector3.Lerp(a,b,t)+up*.03f,
                velocity=ahead*((.3f+1.6f*Sample())*strength)+up*(.8f+1.8f*Sample()*strength)+(b-a)*(.10f*(Sample()-.5f)),
                startLifetime=.38f+.27f*Sample(),
                startSize=.022f+.05f*Sample()*Sample(),
                startColor=new Color(.33f,.24f,.16f,1)
            },1);
        }
    }

    void Scatter(Expedition game,float dt,Vector3 wind,Vector3 groundFlow,float density,float sum,float groundEffect)
    {
        float Sample() => (float)random.NextDouble();
        carry+=dt*density*((30.5f+64*groundEffect)*sum+260*start);
        for(;carry>=1;carry--)
        {
            float ticket=Sample()*sum;
            int index=0;
            while(index<bells.Length-1 && (ticket-=bells[index].drive)>=0) index++;
            var bell=bells[index];
            float power=bell.drive;
            float phase=Sample()*2*Mathf.PI;
            var axis=bell.way;
            var radial=Vector3.right*Mathf.Cos(phase)+Vector3.Cross(axis,Vector3.right)*Mathf.Sin(phase);
            var origin=bell.exit.position;
            Vector3 position=origin+axis*.12f+radial*(.18f*Sample());
            Vector3 velocity=axis*(4+power*8)+radial*(Sample()*1.5f);
            bool spray=false;
            if (Sample()>.31f*(1-groundEffect))
            {
                // Constrain entrainment to the first surface inside this bell's cone.
                var direction=axis+radial*(.37f*Sample());
                float range=4+power*6;
                // Resolve the lower edge of a grazing exhaust cone rather
                // than missing almost all ground contacts along a level axis.
                if(index<4 && game.weather.Airflow.Rain<.10f && !game.WaterSite)
                {
                    var down=Quaternion.Inverse(game.Rotation)*Vector3.down;
                    direction+=Vector3.ProjectOnPlane(down,axis)*(.27f*power);
                    range+=4*power;
                }
                direction.Normalize();
                int closest=-1;
                int count=Physics.RaycastNonAlloc(origin,direction,ground,range,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                for(int i=0;i<count;i++)
                {
                    ref var hit=ref ground[i];
                    if (hit.collider is not MeshCollider || hit.distance>=range) continue;
                    range=hit.distance;
                    closest=i;
                }
                if(closest>=0)
                {
                    ref var hit=ref ground[closest];
                    var tangent=Vector3.ProjectOnPlane(direction+radial*.31f,hit.normal).normalized;
                    if(dust.Raise(game,hit,tangent,power*density)) continue;
                    spray=true;
                    position=hit.point+hit.normal*.08f;
                    velocity=tangent*(2+power*(5+4*groundEffect))+hit.normal*(1.1f-.5f*groundEffect);
                }
            }
            plume.Emit(new ParticleSystem.EmitParams
            {
                position = position,
                velocity = (spray ? groundFlow : wind*.35f) + velocity,
                startLifetime = spray ? .25f+Sample()*.29f : .46f+Sample()*.65f,
                startSize = spray ? .36f+Sample()*1.09f : .56f+Sample()*1.43f,
                startColor = spray ? new Color(.81f,.86f,.88f,.105f)
                    : Color.Lerp(new Color(.69f,.78f,.89f,.09f), new Color(1,.59f,.23f,.57f),start)
            },1);
        }
    }
}
