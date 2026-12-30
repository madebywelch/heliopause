using System;
using System.Collections.Generic;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // A run of quantised steps in arc metres, exactly as it is sent. Whoever
    // lays it into a FloraTread gets the same marks.
    internal sealed class FloraPassage
    {
        internal const int Grid=32, Most=48; // Steps to the metre, steps to a message
        internal enum Kind : byte { Wheels, Marks }

        // A wheeled step carries the load of each tyre in sixteenths, in the
        // order of the vehicle's sheet. A mark is one disc, in sixteenths of a metre.
        internal struct Step
        {
            internal short east,north;
            internal byte yaw,sweep,radius;
            internal ushort press;
            internal byte wait; // Ticks since the step before

            internal readonly byte Tyre(int wheel) => (byte)Math.Min(FloraTread.Plate-1,17*(press>>(4*wheel)&15));
        }

        internal Kind kind;
        internal VehicleKind ride;
        internal int world,east,north,time,count;
        internal uint seed;
        internal readonly Step[] steps=new Step[Most];

        internal bool Follows(int world,uint seed,Kind kind,int time,VehicleKind ride=default) => count>0 && count<Most && this.world==world &&
            this.seed==seed && this.kind==kind && this.ride==ride && time>=this.time;

        internal void Begin(Kind kind,int world,uint seed,int east,int north,int time,VehicleKind ride=default)
        {
            (this.kind,this.world,this.seed,this.east,this.north,this.time,this.ride)=(kind,world,seed,east,north,time,ride);
            count=0;
        }

        // Lay the steps from one index on. The first wheeled step is only the
        // place where the path begins.
        internal void Lay(FloraTread tread,int from=0)
        {
            int x=east,z=north,t=time;
            var spec=VehicleSpec.Of(ride);
            for(int i=0;i<count;i++)
            {
                ref var s=ref steps[i];
                int px=x,pz=z;
                x+=s.east;
                z+=s.north;
                t+=s.wait;
                if(kind==Kind.Marks)
                {
                    if(i>=from) tread.Disc(world,seed,x/(double)Grid,z/(double)Grid,s.radius/16f,(byte)s.press,s.yaw,(s.yaw&64)!=0,t);
                    (x,z)=(east,north);
                    continue;
                }
                if(i==0 || i<from) continue;
                byte way=FloraTread.Way(x-px,z-pz);
                double ae=px/(double)Grid,an=pz/(double)Grid,be=x/(double)Grid,bn=z/(double)Grid;
                tread.Strip(world,seed,ae,an,be,bn,spec.Sweep,0,s.sweep,way,t);
                float a=steps[i-1].yaw*(Mathf.PI/128), b=s.yaw*(Mathf.PI/128);
                for(int wheel=0;wheel<spec.Wheels.Length;wheel++)
                {
                    float side=spec.Wheels[wheel].X, fore=spec.Wheels[wheel].Z;
                    tread.Strip(world,seed,ae+side*Mathf.Cos(a)+fore*Mathf.Sin(a),an-side*Mathf.Sin(a)+fore*Mathf.Cos(a),
                        be+side*Mathf.Cos(b)+fore*Mathf.Sin(b),bn-side*Mathf.Sin(b)+fore*Mathf.Cos(b),.10f,s.Tyre(wheel),0,way,t);
                }
            }
        }
    }

    public sealed partial class FloraField
    {
        internal FloraTread tread => history.tread;
        readonly FloraBody[] bodies=new FloraBody[LineCount];
        readonly FloraShreds shreds=new();
        readonly FloraPassage path=new(), mark=new();
        readonly List<Vector4> jets=new(8), vents=new(8);
        readonly Vector3[] planted=new Vector3[5];
        readonly double[] renewed=new double[5];
        (int x,int z,float yaw,Vector4 load,float speed) wheeled;
        bool rolling,airborne;
        int rolledFrame=-2;
        float jetClock;

        // Joules the last strides took from the vehicle, and how much wet or
        // woody growth they went through. Read once by the drive and the ear.
        float toll;
        internal float Rustle { get; private set; }
        internal float Crackle { get; private set; }
        internal int Broken { get; private set; }
        // Sap on the rider's tyres, wiped off over the next few metres.
        internal float Stain { get; private set; }

        internal float Toll()
        {
            float spent=toll;
            toll=0;
            return spent;
        }

        internal void Hush() => Rustle=Crackle=0;

        ref readonly FloraBody Body(int line)
        {
            if(line>=LineCount) return ref FloraBody.Fungus;
            if(bodies[line].Height==0) bodies[line]=FloraGeometry.Body(lines[line]);
            return ref bodies[line];
        }

        internal float Hold(FloraTrunk tree)
        {
            for(int i=0;i<LinesPerSpecies;i++)
                if(stems[i] && stems[i]==tree.shape.sharedMesh) return Body(i).Hold(tree.transform.localScale.y);
            return float.PositiveInfinity;
        }

        // Settle what the marks have done to a plant. The adult size decides
        // rather than the day's growth, so the verdict cannot waver.
        void Injure(ref Specimen plant,Patch patch,int side,int species,double now)
        {
            ref readonly var body=ref Body(plant.line);
            float size=.9f*plant.adultScale;
            float reach=species==1?Mathf.Clamp(.4f*size,.2f,.5f):0;
            var under=tread.Look(world,seed,patch.x*(double)side+plant.root.x,patch.z*(double)side+plant.root.z,reach);
            plant.harm=FloraHarm.From(under,body,size,plant.water,plant.ecology.LifetimeSeconds,plant.lineageSite,FloraTread.Tick(now));
        }

        // Only the plants beside a fresh step are looked at again. The others
        // are refreshed with the rest of their patch every few seconds.
        void Trample(double left,double low,double right,double high,bool driven)
        {
            TrampleHeath(left,low,right,high);
            BrushBrooms(left,low,right,high);
            double now=game.EcologyTime;
            const float pad=.6f;
            var eye=game.Rotation*game.eyes.transform.position;
            for(int species=1;species<layers.Length;species++)
            {
                var layer=layers[species];
                int side=layer.side;
                for(int z=(int)Math.Floor((low-pad)/side);z<=(int)Math.Floor((high+pad)/side);z++)
                for(int x=(int)Math.Floor((left-pad)/side);x<=(int)Math.Floor((right+pad)/side);x++)
                {
                    var patch=layer.At(x,z);
                    if(patch.x!=x || patch.z!=z) continue;
                    float l=(float)(left-x*(double)side)-pad,r=(float)(right-x*(double)side)+pad;
                    float b=(float)(low-z*(double)side)-pad,t=(float)(high-z*(double)side)+pad;
                    var plants=patch.plants;
                    for(int i=0;i<patch.count;i++)
                    {
                        ref var plant=ref plants[i];
                        if(plant.root.x<l || plant.root.x>r || plant.root.z<b || plant.root.z>t) continue;
                        // Down its tube before the boot is.
                        if(plant.shy || plant.ecology.Role==FloraRole.Cushion) continue;
                        bool dead=plant.harm.Dead;
                        float stood=1-plant.harm.Lie(now);
                        Injure(ref plant,patch,side,species,now);
                        if(!plant.harm.Any) continue;
                        patch.trodden=true;
                        float fell=stood-(1-plant.harm.Lie(now));
                        bool broke=plant.harm.Dead && !dead;
                        if(broke) Broken++;
                        if(!broke && fell<.3f) continue;
                        var at=new Vector3((float)(x*(double)side+plant.root.x-east),plant.ground-height,(float)(z*(double)side+plant.root.z-north));
                        Felt(in plant,at,broke,Mathf.Clamp01(fell),driven,(at-eye).sqrMagnitude);
                        Resize(ref plant,species);
                    }
                }
            }
        }

        void Felt(in Specimen plant,Vector3 at,bool broke,float fell,bool driven,float square)
        {
            ref readonly var body=ref Body(plant.line);
            float bulk=plant.scale*body.Height, hold=body.Hold(plant.scale);
            if(driven)
            {
                // The stem yields over two thirds of a metre, the leaves drag.
                toll+=broke?Mathf.Min(900,670*hold)+30*bulk:12*bulk*fell;
                Rustle+=bulk*fell;
                if(broke) Stain=Mathf.Max(Stain,Mathf.Clamp01(8*body.Soft*plant.scale*Mathf.Max(body.Stem,body.Pulp)));
                if(broke && plant.harm.snapped) Crackle=Mathf.Max(Crackle,Mathf.Clamp01(.35f+.25f*hold));
            }
            if(broke && square<24*24 && batches[plant.Model*3+2] is var batch)
                shreds.Burst(plant.line,batch.mesh,east,north,height,at,bulk,plant.harm.way,plant.lineageSite);
        }

        // A vehicle on bare ground has nothing to tell anyone.
        bool Grown(double x,double z,float reach)
        {
            if(world==Ochre)
            {
                foreach(var town in bedTowns)
                {
                    double dx=town.East-x,dz=ImpactField.Wrap(Ochre,town.North-z);
                    if(dx*dx+dz*dz<(town.Radius+reach)*(town.Radius+reach)) return true;
                }
                foreach(var site in brooms)
                    if(site!=null && (site.x-x)*(site.x-x)+(site.z-z)*(site.z-z)<reach*reach) return true;
                return false;
            }
            if(HeathGrown(x,z,reach)) return true;
            for(int species=1;species<layers.Length;species++)
            {
                var layer=layers[species];
                for(int k=(int)Math.Floor((z-reach)/layer.side);k<=(int)Math.Floor((z+reach)/layer.side);k++)
                for(int i=(int)Math.Floor((x-reach)/layer.side);i<=(int)Math.Floor((x+reach)/layer.side);i++)
                {
                    var patch=layer.At(i,k);
                    if(patch.x!=i || patch.z!=k) continue;
                    float u=(float)(x-i*(double)layer.side),v=(float)(z-k*(double)layer.side);
                    var plants=patch.plants;
                    for(int n=0;n<patch.count;n++)
                    {
                        var root=plants[n].root;
                        if((root.x-u)*(root.x-u)+(root.z-v)*(root.z-v)<reach*reach) return true;
                    }
                }
            }
            return false;
        }

        static int Snap(double metres) => (int)Math.Round(metres*FloraPassage.Grid);

        // The rider's own vehicle, once a frame, from the contacts and loads that
        // cut its ruts. A step is laid at once here and sent with the next batch.
        internal void Wheels(in RollingGear gear,Footprints.Rolling wheels,float dt)
        {
            Stain=Mathf.MoveTowards(Stain,0,.3f*Mathf.Abs(wheels.Speed)*dt);
            if(world!=World || seed!=Seed(world) || !forest) return;
            var load=wheels.Weight;
            var p=game.Rotation*gear.Position;
            var ahead=game.Rotation*(gear.Rotation*Vector3.forward);
            double x=game.Latitude*Radius+p.x,z=game.SurfaceAngle*Radius+p.z;
            float yaw=Mathf.Atan2(ahead.x,ahead.z);
            int a=Snap(x),b=Snap(z);
            bool fresh=!rolling || rolledFrame<Time.frameCount-2 || Math.Abs(a-wheeled.x)+Math.Abs(b-wheeled.z)>3*FloraPassage.Grid;
            rolledFrame=Time.frameCount;
            // A bank of thin air under a tyre presses nothing.
            var tyres=gear.Spec.Wheels;
            for(int i=0;i<tyres.Length;i++)
            {
                float half=tyres[i].Half;
                load[i]=gear.Clear[i]>.012f?0:.92f*Mathf.Sqrt(Mathf.Max(0,load[i])/(2000*half))*(1+.35f*Mathf.Clamp01(wheels.Slip));
            }
            if(fresh)
            {
                rolling=true;
                path.count=0;
                wheeled=(a,b,yaw,load,0);
                return;
            }
            wheeled.load=Vector4.Max(wheeled.load,load);
            wheeled.speed=Mathf.Max(wheeled.speed,Mathf.Abs(wheels.Speed));
            float moved=new Vector2(a-wheeled.x,b-wheeled.z).magnitude/FloraPassage.Grid;
            float turned=Mathf.Abs(Mathf.DeltaAngle(yaw*Mathf.Rad2Deg,wheeled.yaw*Mathf.Rad2Deg));
            if(moved<.5f && (moved<.12f || turned<7)) return;
            // A rolling axle shakes nearby roots even on a bare strip of ground.
            if(load.sqrMagnitude>0) Tremor.Feel(x,z,Tremor.Run);
            if(!Grown(x,z,1.7f))
            {
                path.count=0;
                wheeled=(a,b,yaw,load,0);
                return;
            }
            int now=FloraTread.Tick(game.EcologyTime);
            if(!path.Follows(world,seed,FloraPassage.Kind.Wheels,now,gear.Spec.Kind) || now-pathTime>15)
            {
                path.Begin(FloraPassage.Kind.Wheels,world,seed,wheeled.x,wheeled.z,now,gear.Spec.Kind);
                path.steps[path.count++]=new FloraPassage.Step{yaw=Turn(wheeled.yaw)};
                pathTime=now;
            }
            int press=0;
            for(int i=0;i<tyres.Length;i++) press|=Mathf.Clamp(Mathf.RoundToInt(FloraTread.Full/17f*wheeled.load[i]),0,15)<<(4*i);
            // The step is taken from the rounded place, so errors never add up.
            path.steps[path.count++]=new FloraPassage.Step{east=(short)(a-wheeled.x),north=(short)(b-wheeled.z),yaw=Turn(yaw),
                sweep=FloraTread.Load(FloraBody.Push(gear.Spec.Kilograms(0,CellLedger.Bays)+gear.Spec.RiderKg+gear.CargoKg,Orbit.GravityAt(height),wheeled.speed)/FloraBody.Shove),
                press=(ushort)press,wait=(byte)(now-pathTime)};
            pathTime=now;
            path.Lay(tread,path.count-1);
            game.Crew?.Get<CrewTread>()?.Add(path,path.count-1);
            const float around=1.3f;
            Trample(Math.Min(x,wheeled.x/(double)FloraPassage.Grid)-around,Math.Min(z,wheeled.z/(double)FloraPassage.Grid)-around,
                Math.Max(x,wheeled.x/(double)FloraPassage.Grid)+around,Math.Max(z,wheeled.z/(double)FloraPassage.Grid)+around,true);
            wheeled=(a,b,yaw,load,0);
        }

        int pathTime;

        static byte Turn(float yaw) => (byte)(Mathf.RoundToInt(yaw*(128/Mathf.PI))&255);

        // Anything that comes down on one spot.
        bool Press(double x,double z,float radius,float press,byte way) => Press(x,z,radius,FloraTread.Weigh(press),way);

        // False where nothing grows, or where the patches have not arrived yet.
        bool Press(double x,double z,float radius,byte press,byte way)
        {
            if(!Grown(x,z,radius+.35f)) return false;
            int now=FloraTread.Tick(game.EcologyTime);
            mark.Begin(FloraPassage.Kind.Marks,world,seed,Snap(x),Snap(z),now);
            mark.steps[mark.count++]=new FloraPassage.Step{yaw=way,radius=(byte)Mathf.Clamp(Mathf.RoundToInt(16*radius),1,255),press=press};
            mark.Lay(tread);
            game.Crew?.Get<CrewTread>()?.Add(mark,0);
            Trample(x-radius,z-radius,x+radius,z+radius,false);
            return true;
        }

        // The belts of a robot, 95 kg on two broad strips. The leaves go down once and are not ground to bits.
        internal void Belt(double x,double z,float heading)
        {
            if(world!=World || seed!=Seed(world) || !forest) return;
            Press(x,z,.5f,.62f*Orbit.GravityAt(height)/9.81f,FloraTread.Way(Mathf.Sin(heading*Mathf.Deg2Rad),Mathf.Cos(heading*Mathf.Deg2Rad)));
        }

        // A suited astronaut brings two fifths of a tyre's pressure.
        internal void Tread(Vector3 sole,Vector3 forward,bool remote=false)
        {
            if(world!=World || seed!=Seed(world) || !forest) return;
            var p=game.Rotation*sole;
            var way=game.Rotation*forward;
            if(remote) return;
            if(world==2) BrushPlumes(p,way);
            Press(game.Latitude*Radius+p.x,game.SurfaceAngle*Radius+p.z,.15f,.42f*Orbit.GravityAt(height)/9.81f,FloraTread.Way(way.x,way.z));
        }

        const int SavedBytes=128*1024;

        internal static string[] CaptureTread(FloraTread tread,int now)
        {
            var records=new List<byte[]>();
            tread.Write(records,now,SavedBytes);
            return records.ConvertAll(Convert.ToBase64String).ToArray();
        }

        internal void Capture(JourneyRecord state,string[] trodden=null)
        {
            if(game.Crew?.Active!=true || game.Crew.IsHost)
            {
                state.PlantDamage=CaptureDamage();
                state.Thimblebacks=Sleepers;
                state.Reedhart=pairs.hart;
                state.SpentThimbleBanks=new long[spentBanks.Count];
                spentBanks.CopyTo(state.SpentThimbleBanks);
            }
            state.Trodden=trodden??CaptureTread(tread,FloraTread.Tick(game.EcologyTime));
        }

        internal void Restore(JourneyRecord state)
        {
            RestoreDamage(state.PlantDamage);
            spentBanks.Clear();
            foreach(long donor in state.SpentThimbleBanks??Array.Empty<long>())
                if((uint)donor!=0) spentBanks.Add(donor);
            pairs.hart=state.Reedhart.Valid?state.Reedhart:default;
            SetSleepers(state.Thimblebacks.Valid ? state.Thimblebacks : default,0);
            tread.Clear();
            var buffer=new byte[64*1024];
            foreach(var text in state.Trodden??Array.Empty<string>())
                if(!Convert.TryFromBase64String(text??"",buffer,out int size) ||
                    !tread.Read(buffer.AsSpan(0,size).ToArray(),FloraTread.Tick(game.EcologyTime)))
                    Debug.LogWarning("Trodden ground in this save is damaged. Those plants stand again.");
            Regrown();
        }

        // A save or a host's ground arrives at once. Look at every patch again.
        internal void Regrown()
        {
            foreach(var layer in layers)
                foreach(var patch in layer.patches) patch.nextGrowth=0;
            foreach(var group in heath) if(group!=null) group.looked=float.NegativeInfinity;
        }

        internal void RefreshPassage(FloraPassage passage)
        {
            if(passage.world!=world || passage.seed!=seed) return;
            int x=passage.east,z=passage.north,l=x,r=x,b=z,t=z,reach=0;
            for(int i=0;i<passage.count;i++)
            {
                ref var s=ref passage.steps[i];
                (x,z)=passage.kind==FloraPassage.Kind.Marks?(passage.east+s.east,passage.north+s.north):(x+s.east,z+s.north);
                (l,r,b,t)=(Math.Min(l,x),Math.Max(r,x),Math.Min(b,z),Math.Max(t,z));
                reach=Math.Max(reach,s.radius);
            }
            double pad=1.3+reach/16d, scale=1d/FloraPassage.Grid;
            Trample(l*scale-pad,b*scale-pad,r*scale+pad,t*scale+pad,false);
        }

        // The observer's own ship. A foot marks the ground once, where it comes
        // to rest. The lift jets comb the plants outward and singe the middle.
        void Settle()
        {
            if(game.InOrbit || game.Crew is { Visiting:true }) return;
            if(game.Local.Clearance>40)
            {
                airborne=true;
                return;
            }
            double now=game.EcologyTime;
            var stern=game.CargoRamp is { Progress:>.95f } ramp?ramp:null;
            var tip=stern!=null?stern.Tip:game.steps.RampTip;
            bool grounded=game.damage.LegsIntact<3; // On its keel
            float clearance=float.PositiveInfinity;
            float keel=game.Hull.Plan!=null ? -.35f : -.6f;
            for(int i=0;i<5;i++)
            {
                var (center,extent)=i<4?pressure.Foot(i):grounded?(new Vector4(0,keel,-1,1),new Vector4(1.9f,.3f,1.9f)):
                    (new Vector4(tip.x,tip.y,tip.z,1),new Vector4(.6f,.2f,.6f));
                if(center.w==0) continue;
                var p=game.Rotation*(Vector3)center;
                if(!TryFloor(east+p.x,north+p.z,out float floor)) continue;
                float gap=height+p.y-extent.y-floor;
                // Count the legs or keel together, before pressure retries. Ignore the ramp.
                if(i<4 || grounded) clearance=Mathf.Min(clearance,gap);
                if(gap>.1f) continue;
                var place=new Vector3((float)(east%4096+p.x),i,(float)(north%4096+p.z));
                if((place-planted[i]).sqrMagnitude<.04f && now-renewed[i]<600 && now>=renewed[i]) continue;
                planted[i]=place;
                // The case ramp is as wide as the hold and stands on its lip.
                bool fell=i<4 && game.Hull.Gear!=null ? Plate(center,game.Hull.Gear.Toe(i),game.Hull.Shoe.Half) :
                    i==4 && stern!=null ? Plate(tip+new Vector3(0,0,.12f),Vector3.right,stern.Foot) :
                    Press(east+p.x,north+p.z,Mathf.Max(extent.x,extent.z)+.08f,1.5f,FloraTread.Way(p.x,p.z));
                // Behind its lip the ramp hangs too low for a cactus or a shrub.
                if(i==4 && stern!=null)
                    for(int side=-2;side<=2;side++) fell|=Bear(tip+new Vector3(.7f*side,0,.75f),.5f);
                // A ship can stand here before its plants have been streamed in.
                renewed[i]=fell || grounded ? now : now-596;
                if(i==4 && grounded)
                    for(int z=-7;z<=5;z+=2) Bear(new Vector3(0,keel,z),1.9f);
            }
            if(clearance<=.1f)
            {
                if(airborne) Tremor.Feel(east,north,2*Tremor.Run);
                airborne=false;
            }
            else if(game.Hovering && clearance>.35f && float.IsFinite(clearance)) airborne=true;
            if((jetClock-=Time.deltaTime)>0) return;
            jetClock=.5f;
            Shader.GetGlobalVectorArray(EngineWash.JetMouth,jets);
            Shader.GetGlobalVectorArray(EngineWash.JetDirection,vents);
            for(int i=0;i<Math.Min(jets.Count,vents.Count);i++)
            {
                if(jets[i].w<.08f) continue;
                var mouth=game.Rotation*(Vector3)jets[i];
                var axis=game.Rotation*(Vector3)vents[i];
                if(axis.y>-.4f || !TryFloor(east+mouth.x,north+mouth.z,out float bed)) continue;
                float along=(height+mouth.y-bed)/-axis.y;
                if(along is <0 or >11) continue;
                var hit=mouth+axis*along;
                float push=Mathf.Clamp01(1.6f*jets[i].w)*(1-along/11);
                // Not enough to flatten a blade that the wind would not.
                if(push<.12f) continue;
                Press(east+hit.x,north+hit.z,.8f+.36f*along,.9f*push,(byte)(64|(along<4.5f && push>.3f?FloraTread.Scorched:0)));
            }
        }

        // A row of discs covers a long plate and little beside it.
        bool Plate(Vector3 middle,Vector3 along,Vector2 half)
        {
            float radius=half.x+.06f, reach=Mathf.Max(0,half.y-radius);
            bool fell=false;
            for(int n=Mathf.CeilToInt(2*reach/Mathf.Max(.25f,.7f*radius)),k=0;k<=n;k++)
            {
                var p=game.Rotation*(middle+along*(n==0?0:reach*(2f*k/n-1)));
                if(!TryFloor(east+p.x,north+p.z,out float floor)) continue;
                bool loose=GroundBed.Of(Habitat.Sample(east+p.x,north+p.z,floor,Vector3.up)).Bear>.01f;
                fell|=Press(east+p.x,north+p.z,radius,(byte)(loose?FloraTread.Buried:FloraTread.Plate),FloraTread.Way(p.x,p.z));
            }
            return fell;
        }

        bool Bear(Vector3 spot,float radius)
        {
            var p=game.Rotation*spot;
            return TryFloor(east+p.x,north+p.z,out float floor) && height+p.y<floor+.35f &&
                Press(east+p.x,north+p.z,radius,1.2f,FloraTread.Way(p.x,p.z));
        }
    }
}
