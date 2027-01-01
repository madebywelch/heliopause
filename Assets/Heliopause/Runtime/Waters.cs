using System;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // The water around whoever is in it. The first half answers how deep a
    // point is and how the water moves there, from the same surface the ship
    // floats on. The second half is what bodies do to it: rings, wakes, spray,
    // bubbles and steam. All of it follows from poses and the shared clock,
    // so every observer raises their own and nothing is sent.
    internal sealed class Waters : IDisposable
    {
        readonly Expedition game;
        readonly SeaState sea=new();
        internal readonly PackIce Ice=new();
        readonly System.Random dice=new(7719);
        // The moment and the place that the sea was last worked out for. A
        // landing or a jump can change the place within a frame.
        (int frame,int world,double east,double north) sampled=(-1,-1,0,0);
        bool open;
        Vector3 current;

        internal Waters(Expedition game) => this.game=game;

        internal float Gravity => Orbit.GravityAt(game.Altitude);

        bool Sample()
        {
            var ship=game.Underfoot;
            var now=(Time.frameCount,OceanWorld.World,ship.latitude,ship.angle);
            if(sampled==now) return open;
            sampled=now;
            open=!game.InOrbit && !game.Route.Active && OceanWorld.HasSea(OceanWorld.World) && game.OverGround<OceanWorld.LocalRange;
            if(!open) return false;
            var air=game.weather.Airflow;
            sea.Sample(ship.latitude*OceanWorld.Radius,ship.angle*OceanWorld.Radius,air,air.SeaTime);
            current=OceanCurrent.Sample(OceanWorld.World,ship.latitude,ship.angle,air.SeaTime);
            return true;
        }

        // Metres of water over a point in the ship's frame. Zero in the air,
        // on dry land and in the trough between two waves on a flat shore.
        internal float Depth(Vector3 point) => Mathf.Max(0,Under(point));

        // The same with a sign, for an eye close to the surface.
        internal float Under(Vector3 point)
        {
            if(!Sample() || !float.IsFinite(point.sqrMagnitude)) return -100;
            var ship=game.Underfoot;
            var p=ship.turn*point;
            float height=ship.height+p.y;
            float y=height+OpenOcean.Draft;
            // No wave stands this far above its own water, at sea or in a lake,
            // and a crater inland stays dry however deep it is.
            double x=ship.latitude*OceanWorld.Radius+p.x, z=ship.angle*OceanWorld.Radius+p.z;
            if(LifeLake.InBell(x,height,z,out _) && LifeLake.Nearest(x,z,6,out var mouth) is LifeLake lake)
                return lake.PoolLevel(mouth,BinarySystem.Time)-height;
            float standing=OceanWorld.Waterline(x,z);
            if(y>standing+6 || OceanWorld.DryAt(x,height,z)) return -100;
            float level=sea.Surface(p,out float column);
            // The hold of a ship in a hollow is below the sea and still dry.
            // There is never more water over a point than over the ground.
            return Mathf.Min(level-y,column+level-standing);
        }

        // Metres of a point over the still water, and how far waves run up there.
        internal float Rise(Vector3 point,out float reach)
        {
            reach=0;
            if(!Sample()) return 100;
            var ship=game.Underfoot;
            var p=ship.turn*point;
            double east=ship.latitude*OceanWorld.Radius+p.x, north=ship.angle*OceanWorld.Radius+p.z;
            reach=sea.Reach(east,north);
            return ship.height+p.y+OpenOcean.Draft-OceanWorld.Waterline(east,north);
        }

        // Current and wave surge at a point, in the ship's frame.
        internal Vector3 Flow(Vector3 point,ref Surge surge,float dt)
        {
            if(!Sample()) { surge.Still(); return Vector3.zero; }
            var ship=game.Underfoot;
            var p=ship.turn*point;
            if(LifeLake.InBell(ship.latitude*OceanWorld.Radius+p.x,ship.height+p.y,ship.angle*OceanWorld.Radius+p.z,out _))
            {
                surge.Still();
                return Vector3.zero;
            }
#if UNITY_EDITOR
            if(Freshwater.Water(ship.latitude*OceanWorld.Radius+p.x,ship.angle*OceanWorld.Radius+p.z,out _))
            {
                surge.Still();
                float z=(float)(ship.angle*OceanWorld.Radius+p.z-Freshwater.Origin.z);
                if(z<0 && z>=-23) return Vector3.zero;
                sea.Surface(p,out float freshDepth);
                if(freshDepth<=0) return Vector3.zero;
                float dx=Freshwater.Centre(z-.5f)-Freshwater.Centre(z+.5f);
                return Quaternion.Inverse(ship.turn)*new Vector3(dx,0,-1).normalized*(z>=0 ? 1.4f : .5f);
            }
#endif
            const float d=.4f;
            float here=sea.Surface(p,out float column);
            if(column<=0)
            {
                // Over dry sand only a sheet moves, up the beach and back.
                surge.Still();
                float standing=OceanWorld.Waterline(ship.latitude*OceanWorld.Radius+p.x,ship.angle*OceanWorld.Radius+p.z);
                return column+here-standing>0 ? Quaternion.Inverse(ship.turn)*sea.Sheet(p) : Vector3.zero;
            }
            double east=ship.latitude*OceanWorld.Radius+p.x, north=ship.angle*OceanWorld.Radius+p.z;
            if(OceanWorld.Waterline(east,north)>0)
            {
                surge.Still();
                if(ReliefMap.Revision!=3) return Vector3.zero;
                var drift=Relief.RiverFlow((float)(east-OceanWorld.RiverEast),(float)(north-OceanWorld.RiverNorth));
                return Quaternion.Inverse(ship.turn)*new Vector3(drift.x,0,drift.y);
            }
            var slope=new Vector3(sea.Surface(p+Vector3.right*d)-here,0,sea.Surface(p+Vector3.forward*d)-here)/d;
            surge.Step(slope,Gravity,dt);
            // A current is slowed by the bed long before the waves are, and the
            // chart of the currents knows no land. Off a steep coast one that
            // ran straight out to sea would hold a swimmer there for good.
            float off=OceanWorld.Coast(ship.latitude*OceanWorld.Radius+p.x,ship.angle*OceanWorld.Radius+p.z).x;
            var flow=surge.Velocity+current*(Mathf.SmoothStep(0,1,column/4)*Mathf.SmoothStep(0,1,off/Shoreline.Range));
            return Quaternion.Inverse(ship.turn)*flow;
        }

        // Rings and wakes. A wave equation on a window of the surface around
        // the observer, in planet metres so that it stays put as they move.
        const int Resolution=512, Sources=64;
        // Rings are gone after a quarter of a minute, wet sand after minutes.
        const float Span=25.6f, Texel=Span/Resolution, Beat=1f/60, Drying=.25f, Calm=14, Dry=130;
        static readonly int MapId=Shader.PropertyToID("_WadeMap"), FrameId=Shader.PropertyToID("_WadeFrame"),
            StepId=Shader.PropertyToID("_WadeStep"), BodyId=Shader.PropertyToID("_WadeBodies"),
            MotionId=Shader.PropertyToID("_WadeMotion"), LampId=Shader.PropertyToID("_DiveLamp"), BeamId=Shader.PropertyToID("_DiveBeam");
        readonly Vector4[] bodies=new Vector4[Sources], motions=new Vector4[Sources];
        int count;
        RenderTexture field, spare;
        Material rings;
        double east=double.NaN, north;
        int world=-1;
        float beat, calm, dry;

        // The surface moves in steps of its own, and a frame may see none or two
        // of them. Each body carries the seconds it pushed for and waits for
        // the next step, so the frame rate neither loses nor doubles it.
        const float Blow=1f/30; // for as long as a single impact pushes

        bool Leave(Vector3 point,Vector3 velocity,float radius,float lift,float air,float wet,float seconds)
        {
            if(count>=Sources || (point-game.eyes.transform.position).sqrMagnitude>Span*Span*.25f) return false;
            var p=game.Rotation*point;
            var v=game.Rotation*velocity;
            bodies[count]=new Vector4(p.x,p.z,radius,lift*seconds);
            motions[count++]=new Vector4(v.x*seconds,v.z*seconds,air,wet);
            return true;
        }

        // A body that cuts the surface at this point. Lift throws the water
        // under it up or down at metres per second, air is whipped into foam.
        void Disturb(Vector3 point,Vector3 velocity,float radius,float lift,float air,float seconds)
        {
            if(Leave(point,velocity,radius,lift,air,0,seconds)) calm=0;
        }

        // Water that lands on dry ground, thrown there or dripping off a suit.
        internal void Soak(Vector3 point,float radius,float wet)
        {
            if(wet>.02f && Leave(point,Vector3.zero,radius,0,0,Mathf.Min(1,wet),0)) dry=0;
        }

        static RenderTexture Field() => new(Resolution,Resolution,0,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear)
        {
            name="Wading ripples", wrapMode=TextureWrapMode.Clamp, filterMode=FilterMode.Bilinear, hideFlags=HideFlags.HideAndDontSave
        };

        void Ripple(float dt)
        {
            (calm,dry)=(calm+dt,dry+dt);
            if(!open || calm>Calm && dry>Dry || SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                if(world!=-1) Shader.SetGlobalVector(FrameId,Vector4.zero);
                world=-1;
                count=0;
                return;
            }
            if(!rings) rings=new Material(Resources.Load<Shader>("Ripples"));
            if(!field) (field,spare)=(Field(),Field());
            double shipEast=game.Latitude*OceanWorld.Radius, shipNorth=game.SurfaceAngle*OceanWorld.Radius;
            var eye=game.Rotation*game.eyes.transform.position;
            double x=shipEast+eye.x, z=shipNorth+eye.z;
            Vector2 shift=default;
            var prior=RenderTexture.active;
            if(world!=OceanWorld.World || !field.IsCreated() || Math.Abs(x-east)+Math.Abs(z-north)>Span)
            {
                RenderTexture.active=field;
                GL.Clear(false,true,Color.clear);
                world=OceanWorld.World;
                (east,north)=(Math.Round(x/Texel)*Texel,Math.Round(z/Texel)*Texel);
            }
            else if(Math.Abs(x-east)>2 || Math.Abs(z-north)>2)
            {
                // Whole texels, so a recentred ring keeps its edge.
                double nextEast=Math.Round(x/Texel)*Texel, nextNorth=Math.Round(z/Texel)*Texel;
                shift=new Vector2((float)(nextEast-east),(float)(nextNorth-north))/Span;
                (east,north)=(nextEast,nextNorth);
            }
            var centre=new Vector4((float)(east-shipEast),(float)(north-shipNorth),1/Span,1f/Resolution);
            Shader.SetGlobalVector(FrameId,centre);
            // Flat water needs no waves. Now and then the ground dries a little.
            bool quiet=calm>Calm;
            beat=Mathf.Min(beat+dt,quiet?Drying:3*Beat);
            // Drying is exact for a step of any length, so a drop on dry sand
            // need not wait for the slow beat.
            float pace=!quiet?Beat:count>0?Mathf.Max(beat,.0001f):Drying;
            if(count>Sources/2) beat=Mathf.Max(beat,pace);
            bool moved=shift!=Vector2.zero;
            rings.SetVectorArray(BodyId,bodies);
            rings.SetVectorArray(MotionId,motions);
            for(;beat>=pace || moved;moved=false)
            {
                bool still=beat<pace;
                rings.SetVector(StepId,new Vector4(shift.x,shift.y,still?0:pace,quiet?0:Gravity));
                rings.SetInt("_WadeCount",still?0:count);
                if(!still) count=0;
                Graphics.Blit(field,spare,rings);
                (field,spare)=(spare,field);
                shift=default;
                if(still) break;
                beat-=pace;
            }
            RenderTexture.active=prior;
            Shader.SetGlobalTexture(MapId,field);
        }

        // Particles live in the frame of the sea, which stands still while a
        // ship is parked and rolls with the horizon otherwise.
        ParticleSystem drops, sheets, mist, bubbles, drift;
        Material thrown, risen;
        float pull;

        float Unit() => (float)dice.NextDouble();
        float Around(float r) => (2*Unit()-1)*r;

        ParticleSystem Cloud(string name,int most,float pull,bool streaks,float swell,Material finish)
        {
            var ocean=game.weather.sea;
            var child=new GameObject(name);
            child.transform.SetParent(ocean.transform,false);
            var system=child.AddComponent<ParticleSystem>();
            system.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=system.main;
            main.playOnAwake=false;
            main.maxParticles=most;
            main.simulationSpace=ParticleSystemSimulationSpace.Local;
            main.startSpeed=0;
            var emission=system.emission;
            emission.enabled=false;
            var shape=system.shape;
            shape.enabled=false;
            var force=system.forceOverLifetime;
            force.enabled=pull!=0;
            force.space=ParticleSystemSimulationSpace.Local;
            force.y=pull;
            var fade=system.colorOverLifetime;
            fade.enabled=true;
            var ramp=new Gradient();
            ramp.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},
                new[]{new GradientAlphaKey(swell>1?0:1,0),new GradientAlphaKey(1,.18f),new GradientAlphaKey(streaks?.8f:.55f,.7f),new GradientAlphaKey(0,1)});
            fade.color=ramp;
            var size=system.sizeOverLifetime;
            size.enabled=swell!=1;
            size.size=new ParticleSystem.MinMaxCurve(1,AnimationCurve.Linear(0,swell>1?1/swell:1,1,1));
            var drag=system.limitVelocityOverLifetime;
            drag.enabled=swell>1 && name!="Spindrift";
            drag.dampen=.06f;
            drag.limit=.35f;
            var look=system.GetComponent<ParticleSystemRenderer>();
            look.sharedMaterial=finish;
            look.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            look.renderMode=streaks?ParticleSystemRenderMode.Stretch:ParticleSystemRenderMode.Billboard;
            // A drop in front of the visor must not become a needle.
            look.lengthScale=1;
            look.velocityScale=.012f;
            if(name=="Sheets")
            {
                look.renderMode=ParticleSystemRenderMode.Stretch;
                look.velocityScale=.09f;
            }
            look.maxParticleSize=streaks?.009f:.6f;
            system.Play();
            return system;
        }

        bool Clouds()
        {
            var ocean=game.weather.sea;
            if(!ocean || !ocean.isActiveAndEnabled) return false;
            if(drops)
            {
                if(Mathf.Abs(pull-Gravity)<.01f) return true;
                // The next world pulls harder or softer on the same clouds.
                pull=Gravity;
                var fall=drops.forceOverLifetime; fall.y=-pull;
                var fold=sheets.forceOverLifetime; fold.y=-.8f*pull;
                var blow=drift.forceOverLifetime; blow.y=-.12f*pull;
                return true;
            }
            pull=Gravity;
            var shader=Resources.Load<Shader>("Splash");
            if(!shader || !shader.isSupported) return false;
            thrown=new Material(shader) { name="Thrown water" };
            thrown.SetShaderPassEnabled("DepthNormalsOnly",false);
            // Bubbles stand in the depth of the scene, or the murk behind
            // them would be laid over them as well.
            risen=new Material(shader) { name="Bubbles", renderQueue=(int)UnityEngine.Rendering.RenderQueue.AlphaTest };
            risen.EnableKeyword("_BUBBLE");
            risen.SetFloat("_Write",1);
            drops=Cloud("Drops",1400,-Gravity,true,1,thrown);
            sheets=Cloud("Sheets",220,-.8f*Gravity,false,1.9f,thrown);
            mist=Cloud("Steam",160,.12f,false,2.6f,thrown);
            bubbles=Cloud("Bubbles",420,.15f,false,1,risen);
            drift=Cloud("Spindrift",260,-.12f*Gravity,false,2.2f,thrown);
            return true;
        }

        void Throw(ParticleSystem system,Vector3 point,Vector3 velocity,float size,float life,float alpha,float kind)
        {
            var ocean=game.weather.sea;
            system.Emit(new ParticleSystem.EmitParams
            {
                position=ocean.transform.InverseTransformPoint(point), velocity=ocean.transform.InverseTransformDirection(velocity),
                startSize=size, startLifetime=life, startColor=new Color(kind,Unit(),0,alpha),
                rotation=kind>0?360*Unit():0
            },1);
        }

        void Drop(Vector3 at,Vector3 v,float size,float life,float alpha=.7f) { if(Clouds()) Throw(drops,at,v,size,life,alpha,0); }
        void Sheet(Vector3 at,Vector3 v,float size,float life,float alpha) { if(Clouds()) Throw(sheets,at,v,size,life,alpha,.75f); }
        // Mist that the wind has hold of. It flies on instead of hanging about.
        void Blown(Vector3 at,Vector3 v,float size,float life,float alpha) { if(Clouds()) Throw(drift,at,v,size,life,alpha,1); }
        void Fog(Vector3 at,Vector3 v,float size,float life,float alpha) { if(Clouds()) Throw(mist,at,v,size,life,alpha,1); }

        Vector3 Ball(float r) => new(Around(r),Around(r),Around(r));
        Vector3 Up => Quaternion.Inverse(game.Rotation)*Vector3.up;
        bool Near(Vector3 point,float range=45) => (point-game.eyes.transform.position).sqrMagnitude<range*range;
        int Few(float expected) => (int)(expected+Unit());

        // A crown of drops around whatever has just struck the water.
        internal void Splash(Vector3 point,Vector3 along,float speed,float radius)
        {
            float depth=Under(point);
            if(depth<-.6f || !Near(point)) return;
            var up=Up;
            var top=point+up*depth;
            speed=Mathf.Min(speed,7);
            Disturb(top,along*.4f,radius*1.4f,-Mathf.Min(1.4f,.5f*speed),Mathf.Min(1,.25f*speed),Blow);
            int n=Few(Mathf.Min(110,8+34*speed*Mathf.Sqrt(radius/.12f)));
            var side=Vector3.Cross(up,game.eyes.transform.forward).normalized;
            var ahead=Vector3.Cross(side,up);
            for(int i=0;i<n;i++)
            {
                float a=2*Mathf.PI*Unit();
                var way=side*Mathf.Cos(a)+ahead*Mathf.Sin(a);
                float reach=.25f+.75f*Unit();
                Drop(top+way*(radius*(.6f+.6f*Unit())),along*.35f+way*(speed*.34f*reach)+up*(speed*(.30f+.42f*Unit())),
                    .005f+.012f*Unit()*Unit(),.35f+.45f*Unit()+.10f*speed);
            }
            for(int i=Few(Mathf.Min(16,3*speed*radius/.12f));i>0;i--)
            {
                float a=2*Mathf.PI*Unit();
                var way=side*Mathf.Cos(a)+ahead*Mathf.Sin(a);
                Sheet(top+way*radius,along*.35f+way*(.30f*speed)+up*(speed*(.22f+.22f*Unit())),(.07f+.06f*speed)*(.7f+.6f*Unit()),.32f+.10f*speed,.7f);
            }
            for(int i=Few(speed*1.4f);i>0;i--)
                Fog(top+(side*Around(1)+ahead*Around(1))*radius,along*.3f+up*(.25f+.2f*speed),.10f+.12f*speed*Unit(),.4f+.4f*Unit(),.07f);
            // What falls beside the water darkens the sand, farther ahead.
            Soak(top+along*.25f,2*radius+.17f*speed,.45f*speed);
        }

        // A person walking, standing or swimming where the surface crosses
        // them. Called once a frame for everyone in sight.
        internal void Wade(Vector3 feet,Vector3 up,Vector3 velocity,float dt)
        {
            float depth=Depth(feet);
            if(depth<.004f || depth>2 || !Near(feet)) return;
            var across=Vector3.ProjectOnPlane(velocity,up);
            float speed=across.magnitude;
            if(speed<.03f) return;
            var top=feet+up*depth;
            if(depth<.04f)
            {
                // Soles in the last of a sheet push a lip of water before them.
                Disturb(top,across,.12f,0,.30f*Mathf.Min(1,speed),dt);
                return;
            }
            // Shins make two thin wakes, a trunk pushes one broad hump.
            float trunk=Mathf.InverseLerp(.6f,1.1f,depth);
            Disturb(top,across,Mathf.Lerp(.13f,.27f,trunk),0,Mathf.Min(.9f,.75f*speed*speed)*Mathf.InverseLerp(.05f,.3f,depth),dt);
            var way=across/speed;
            float effort=speed*speed*(1-.8f*Mathf.InverseLerp(.7f,1.4f,depth))*Mathf.InverseLerp(.04f,.25f,depth);
            Kick(top,way,speed,.20f,effort,dt);
        }

        // Drops and torn sheets off the front of a leg that pushes along.
        void Kick(Vector3 top,Vector3 way,float speed,float width,float effort,float dt)
        {
            var up=Up;
            var side=Vector3.Cross(up,way);
            for(int i=Few(dt*9*effort);i>0;i--)
                Sheet(top+way*(.14f+.08f*Unit())+side*Around(width),way*(speed*(.6f+.3f*Unit()))+side*Around(.4f*speed)+up*(speed*(.16f+.2f*Unit())),
                    .09f+.07f*speed*Unit(),.35f+.3f*Unit(),.55f);
            for(int i=Few(dt*60*effort);i>0;i--)
                Drop(top+way*(.12f+.1f*Unit())+side*Around(1.1f*width),way*(speed*(.5f+.5f*Unit()))+side*Around(.7f*speed)+up*(speed*(.25f+.5f*Unit())),
                    .004f+.009f*Unit(),.3f+.4f*Unit());
        }

        // Water runs off a dipped suit and collects under the boots.
        internal void Drip(Vector3 sole,float soaked)
        {
            if(soaked>0) Soak(sole,.15f+.05f*soaked,.35f+.6f*soaked);
        }

        // Something that stands where the sea can reach it: a landing leg or
        // a hoof. It cuts what flows past and throws a crown as it comes down.
        internal struct Post
        {
            internal Surge Surge;
            internal float Was;
        }

        internal void Stand(Vector3 foot,Vector3 velocity,float radius,ref Post post,float dt)
        {
            float under=Near(foot,Span*.5f) ? Under(foot) : -100, was=post.Was;
            post.Was=under;
            if(under<=.004f || under>3) return;
            // Give the ground time to load before calling it a plunge.
            float fall=-Vector3.Dot(velocity,Up);
            if(was is >-50 and <=.004f && fall>.4f) Splash(foot,velocity,fall,radius);
            var past=velocity-Flow(foot,ref post.Surge,dt);
            float speed=past.magnitude;
            if(speed<.05f) return;
            Disturb(foot+Up*under,past,radius,0,Mathf.Min(.7f,.5f*speed*speed),dt);
        }

        LandingGear gear;
        // By ship, however many there are. Zero is the one around the player.
        readonly System.Collections.Generic.Dictionary<int,Post[]> berths=new();

        internal void Berth(int ship,int leg,Vector3 sole,Vector3 velocity,float dt) =>
            Stand(sole,velocity,.24f,ref Legs(ship)[leg],dt);

        Post[] Legs(int ship)
        {
            if(berths.TryGetValue(ship,out var legs)) return legs;
            // Ships that left long ago take their marks with them.
            if(berths.Count>=64) berths.Clear();
            legs=new Post[4];
            for(int i=0;i<4;i++) legs[i].Was=-100;
            return berths[ship]=legs;
        }

        void Legs(float dt)
        {
            if(!gear) gear=game.damage.skin.GetComponent<LandingGear>();
            for(int i=0;gear && i<4;i++)
                if(gear.Sole(i,out var sole)) Berth(0,i,sole,Quaternion.Inverse(game.Rotation)*game.Local.Velocity,dt);
                else Legs(0)[i].Was=-100;
        }

        // Hooves at the edge of the water. A foot that swings pushes it along,
        // and a sheet that runs past parts around one that stands.
        void Hooves(float dt)
        {
            var herd=game.Fauna;
            for(int i=0;herd!=null && i<herd.Count;i++)
            {
                ref readonly var p=ref herd.Pose(i);
                if(!Near(p.Position,Span*.5f) || Under(p.Position)<-.12f) continue;
                var side=Vector3.Cross(p.Normal,p.Forward);
                var way=side*p.Travel.x+p.Forward*(p.Travel.sqrMagnitude>.0001f?p.Travel.y:1);
                int feet=2*FaunaModels.Build(p.Species).Rows;
                for(int k=0;k<feet;k++)
                {
                    var at=FaunaModels.Step(in p,k);
                    var hoof=p.Position+(side*at.x+p.Forward*at.z)*p.Scale;
                    float deep=Under(hoof), swing=1-FaunaModels.Stance(in p,k);
                    if(deep<=.004f) continue;
                    var still=new Surge();
                    var past=way*(1.6f*p.Speed*swing)-Flow(hoof,ref still,dt);
                    if(past.sqrMagnitude>.0025f) Disturb(hoof+Up*deep,past,.10f*p.Scale,0,Mathf.Min(.6f,.4f*past.magnitude),dt);
                    if(swing*p.Speed<.05f) continue;
                    Kick(hoof+Up*deep,way,p.Speed*swing,.08f*p.Scale,Mathf.Min(6,p.Speed*p.Speed)*swing*Mathf.InverseLerp(.004f,.06f,deep),dt);
                    if(p.Speed>1) Soak(hoof,.16f*p.Scale+.1f*p.Speed,.2f*p.Speed*swing);
                }
            }
        }

        // Rocks in the wash. Each parts the water that runs past it, wears a
        // collar of foam and throws up spray as a breaker reaches it. They
        // take turns, two in a frame, for a look at the sea is not free.
        struct Rock { internal double East, North; internal float Bed, Radius, Behind; internal Surge Surge; }
        readonly Rock[] rocks=new Rock[8];
        readonly Vector3[] found=new Vector3[96];
        int stones, turn;
        double rockEast=double.NaN, rockNorth;
        float looked;

        void Survey(float dt)
        {
            var eye=game.Rotation*game.eyes.transform.position;
            double x=game.Latitude*OceanWorld.Radius+eye.x, z=game.SurfaceAngle*OceanWorld.Radius+eye.z;
            // Ask again after a few steps, and now and then where there was
            // nothing, for the ground may still have been loading.
            looked+=dt;
            if(Math.Abs(x-rockEast)+Math.Abs(z-rockNorth)<3 && (stones>0 || looked<2)) return;
            (rockEast,rockNorth,looked,stones)=(x,z,0,0);
            int all=OceanWorld.RockSurvey?.Invoke(x,z,Span*.5f-1,found) ?? 0;
            for(int i=0;i<all && stones<rocks.Length;i++)
            {
                double east=x+found[i].x, north=z+found[i].y;
                if(!OceanWorld.TryFloor(east,north,out float bed) ||
                   OceanWorld.Waterline(east,north)-OpenOcean.Draft-bed is < -.5f or > 2.5f) continue;
                rocks[stones++]=new Rock { East=east, North=north, Bed=bed, Radius=found[i].z };
            }
        }

        void Rocks(float dt)
        {
            Survey(dt);
            int now=Mathf.Min(2,stones);
            for(int k=0;k<now;k++)
            {
                turn=(turn+1)%stones;
                ref var rock=ref rocks[turn];
                float r=rock.Radius, step=Mathf.Min(.1f,dt*stones/now);
                var p=new Vector3((float)(rock.East-game.Latitude*OceanWorld.Radius),rock.Bed-game.Local.Position.y,(float)(rock.North-game.SurfaceAngle*OceanWorld.Radius));
                var at=Quaternion.Inverse(game.Rotation)*p;
                float under=Under(at), was=rock.Behind;
                rock.Behind=sea.Breaker(p,out var front) ? front.Behind : 0;
                if(was< -r && rock.Behind>=-r && rock.Behind<r) Strike(at+Up*Mathf.Max(under,0),r,front);
                if(under<=.01f || under>2.5f) continue;
                var past=-Flow(at,ref rock.Surge,step);
                float speed=past.magnitude;
                if(speed>.05f) Disturb(at+Up*under,past,Mathf.Clamp(1.25f*r,.25f,1.4f),0,Mathf.Min(1,.25f+.9f*speed*speed),step);
            }
        }

        Vector3 Wind => Quaternion.Inverse(game.Rotation)*sea.SurfaceWind;

        void Strike(Vector3 at,float radius,in SeaState.Front front)
        {
            var up=Up;
            var way=Quaternion.Inverse(game.Rotation)*front.Way;
            var side=Vector3.Cross(up,way);
            var wind=Wind;
            float power=front.Power*front.Height, speed=(1.1f+2.4f*front.Height)*SeaState.WaveRate;
            radius=Mathf.Clamp(radius,.3f,1.6f);
            var face=at-way*(.8f*radius);
            Disturb(face,way,radius,.7f,1,Blow);
            for(int i=Few(Mathf.Min(70,110*power*radius));i>0;i--)
                Drop(face+side*Around(radius)+up*(.3f*Unit()*front.Height),up*(speed*(.4f+.9f*Unit()))+side*Around(.5f*speed)-way*(.35f*speed*Unit())+wind*.10f,
                    .005f+.014f*Unit()*Unit(),.5f+.7f*Unit());
            for(int i=Few(Mathf.Min(14,24*power*radius));i>0;i--)
                Sheet(face+side*Around(radius),up*(speed*(.35f+.45f*Unit()))+side*Around(.3f*speed)-way*(.15f*speed),.18f+.35f*front.Height*Unit(),.4f+.3f*Unit(),.7f);
            for(int i=Few(6*power);i>0;i--)
                Blown(face+side*Around(radius)+up*.2f,up*(.4f*speed)+wind*.35f,.4f+.6f*Unit(),.9f+.8f*Unit(),.12f);
        }

        // Spray off the lip of every breaker around the eye, and in a storm the
        // smoke that the wind tears off the open sea.
        const float SprayReach=26;

        void Crests(float dt)
        {
            var eye=game.Rotation*game.eyes.transform.position;
            if(Mathf.Abs(game.Local.Position.y+eye.y)>12) return;
            var wind=Wind;
            float gale=Mathf.InverseLerp(14,40,wind.magnitude);
            var up=Up;
            var back=Quaternion.Inverse(game.Rotation);
            Vector3 Top(Vector3 p,out float column)
            {
                p.y=sea.Surface(p,out column)-game.Local.Position.y-OpenOcean.Draft;
                return back*p;
            }
            for(int i=Mathf.Min(8,Few(240*dt));i>0;i--)
            {
                float a=2*Mathf.PI*Unit(), d=SprayReach*Mathf.Sqrt(Unit());
                var p=eye+new Vector3(d*Mathf.Cos(a),0,d*Mathf.Sin(a));
                Vector3 at;
                float column;
                if(!sea.Breaker(p,out var front) || Mathf.Abs(front.Behind)>8)
                {
                    if(Unit()>.4f*gale) continue;
                    at=Top(p,out column);
                    if(column>.5f) Blown(at+up*.1f,wind*(.35f+.3f*Unit())+up*(.3f+.5f*Unit()),.5f+1.1f*Unit(),.7f+.8f*Unit(),.05f+.09f*gale);
                    continue;
                }
                at=Top(p+front.Way*front.Behind,out column);
                float power=front.Power*front.Height;
                if(column<.04f || power<.04f) continue;
                var way=back*front.Way;
                var side=Vector3.Cross(up,way);
                // The crest carries the spray. Scale its throw with the
                // breaker speed so it clears the same height above the lip.
                float rate=SeaState.WaveRate, pace=(1.1f+1.4f*front.Height)*rate;
                for(int k=Few(1+9*power);k>0;k--)
                    Drop(at+side*Around(.5f)+way*Around(.12f),way*(pace*(.6f+.8f*Unit()))+side*Around(.35f*rate)+up*((.3f+2.2f*power*Unit())*rate)+wind*.05f,
                        .004f+.010f*Unit()*Unit(),.3f+.5f*Unit());
                for(int k=Few(1.6f*power);k>0;k--)
                    Sheet(at+side*Around(.4f),way*(pace*(.8f+.4f*Unit()))+up*((.25f+1.2f*power*Unit())*rate),.10f+.25f*power+.08f*Unit(),.3f+.25f*Unit(),.5f);
                for(int k=Few(.15f+.8f*power+1.2f*gale);k>0;k--)
                    Blown(at+side*Around(.5f),way*(.5f*pace)+up*((.25f+.6f*power)*rate)+wind*(.12f+.35f*gale),.3f+.9f*power+.4f*Unit(),.7f+.8f*Unit(),.05f+.08f*gale);
            }
        }

        // Spent breath, or gas let out of a suit. Litres a second.
        internal void Breathe(Vector3 point,float litres,float dt)
        {
            float depth=Under(point);
            if(depth<=.02f || litres<=0 || !Near(point,25)) return;
            for(int i=Few(dt*litres*26);i>0;i--) Bubble(point,.05f,depth);
        }

        void Bubble(Vector3 point,float spread,float depth)
        {
            // Large ones flatten and hurry. Lighter worlds let them all dawdle.
            float size=.008f+.040f*Unit()*Unit(), rise=(.28f+5*size)*Mathf.Sqrt(Gravity/1.8f);
            if(Clouds()) Throw(bubbles,point+Ball(spread),Up*rise+Ball(.06f),size,Mathf.Clamp(depth/rise,.05f,6),1,0);
        }

        // What a vehicle remembers: heat in its motors and water in its frame.
        internal struct Wash
        {
            internal float Heat, Wet, Was;
            internal Surge Surge;
        }

        internal void Roll(VehicleModel model,ref Wash wash,float depth,float speed,float throttle,TrikeFlood.Stage stage,float dt)
        {
            var root=model.Root;
            var wheels=model.Spec.Wheels;
            Vector3 Contact(int wheel) => root.TransformPoint(wheels[wheel].X,0,wheels[wheel].Z);
            float before=wash.Was;
            wash.Was=depth;
            wash.Heat=Mathf.Lerp(wash.Heat,Mathf.Clamp01(.25f*Mathf.Abs(speed)/9+Mathf.Abs(throttle)),1-Mathf.Exp(-dt/28));
            wash.Wet=depth>.3f ? 1 : Mathf.Max(0,wash.Wet-dt/9);
            if(!Near(root.position)) return;
            var up=Up;
            float pace=Mathf.Abs(speed);
            var velocity=root.forward*speed;
            // Wheels off the ramp or out of the sea leave wet tracks.
            bool ashore=wash.Wet>0 && depth<.02f;
            for(int i=0;ashore && i<wheels.Length;i++) Soak(Contact(i),.13f,.9f*wash.Wet);
            if(ashore) Soak(root.position,.38f,.75f*wash.Wet*wash.Wet);
            if(depth>0)
            {
                var past=velocity-Flow(root.position+up*Mathf.Min(.4f,.5f*depth),ref wash.Surge,dt);
                float hub=model.Spec.Radius, top=Mathf.InverseLerp(1.5f,.9f,depth);
                for(int i=0;i<wheels.Length;i++)
                {
                    var wheel=Contact(i);
                    float deep=Depth(wheel);
                    if(deep<=.006f) continue;
                    var line=wheel+up*deep;
                    float cut=past.magnitude;
                    if(top>0 && cut>.05f) Disturb(line,past,.20f,0,top*Mathf.Min(1,.16f*cut*cut),dt);
                    if(deep<.35f && pace>1) Soak(line+velocity*.12f,.24f+.13f*pace,.16f*pace);
                    // A tyre throws two sheets forward and out, and a rooster
                    // tail behind while its crown is still in the air.
                    float bite=Mathf.InverseLerp(.02f,.2f,deep)*Mathf.InverseLerp(3.2f*hub,1.2f*hub,deep);
                    for(int k=Few(dt*bite*Mathf.Min(230,34*pace*pace));k>0;k--)
                    {
                        float s=Unit()<.5f?-1:1;
                        bool tail=Unit()<.3f;
                        var from=line+root.forward*((tail?-.24f:.20f)*Mathf.Sign(speed))+root.right*(s*.10f);
                        var fling=tail ? velocity*.25f+up*(pace*(.25f+.45f*Unit())) :
                            velocity*(.55f+.5f*Unit())+root.right*(s*pace*(.25f+.5f*Unit()))+up*(pace*(.12f+.34f*Unit()));
                        Drop(from,fling,.005f+.013f*Unit()*Unit(),.35f+.5f*Unit());
                    }
                    for(int k=Few(dt*bite*Mathf.Min(60,11*pace*pace));k>0;k--)
                    {
                        // The sheet peels off beside the tread and folds outward.
                        float s=Unit()<.5f?-1:1;
                        Sheet(line+root.forward*(.12f*Mathf.Sign(speed)+Around(.14f))+root.right*(s*.12f),
                            velocity*(.45f+.35f*Unit())+root.right*(s*pace*(.22f+.22f*Unit()))+up*(pace*(.14f+.17f*Unit())),
                            (.10f+.035f*pace)*(.7f+.7f*Unit()),.32f+.34f*Unit(),.75f);
                    }
                    for(int k=Few(dt*bite*Mathf.Min(16,1.4f*pace*pace));k>0;k--)
                        Fog(line+up*.06f,velocity*.5f+up*(.2f+.12f*pace)+root.right*Around(.4f*pace),.16f+.2f*Unit(),.5f+.5f*Unit(),.06f);
                    float quench=wheels[i].Drive==0?0:wash.Heat*Wading.Quench(deep);
                    if(quench<=.004f || deep>.75f) continue;
                    var motor=wheel+up*Mathf.Max(deep,hub);
                    for(int k=Few(dt*160*quench);k>0;k--)
                        Fog(motor+root.right*Around(.14f)+root.forward*Around(.2f),velocity*.3f+up*(.35f+.5f*Unit()),.18f+.34f*Unit(),1.0f+1.4f*Unit(),.13f*Mathf.Clamp01(3*quench));
                    for(int k=Few(dt*90*quench);k>0;k--) Bubble(wheel+up*Mathf.Min(hub,deep),.13f,Mathf.Max(.02f,deep-hub));
                }
                // The frame ploughs once the water is over the axles.
                float frame=Mathf.InverseLerp(.34f,.6f,depth)*top;
                if(frame>0 && pace>.05f)
                {
                    var nose=root.TransformPoint(0,0,Mathf.Sign(speed)*(model.Spec.HalfBase-.245f))+up*depth;
                    Disturb(nose,velocity,.42f,0,frame*Mathf.Min(1,.25f*pace*pace),dt);
                    for(int k=Few(dt*frame*Mathf.Min(40,16*pace*pace));k>0;k--)
                        Sheet(nose+root.right*Around(.40f)+root.forward*(Mathf.Sign(speed)*.18f),velocity*(.8f+.3f*Unit())+root.right*Around(.6f*pace)+up*(pace*(.14f+.2f*Unit())),
                            .16f+.10f*pace*Unit(),.35f+.3f*Unit(),.7f);
                    for(int k=Few(dt*frame*55*pace*pace);k>0;k--)
                        Drop(nose+root.right*Around(.36f)+root.forward*(Mathf.Sign(speed)*.2f),velocity*(.8f+.5f*Unit())+root.right*Around(.8f*pace)+up*(pace*(.2f+.45f*Unit())),
                            .005f+.013f*Unit()*Unit(),.35f+.4f*Unit());
                }
                if(depth-before>.35f*dt && depth is >.12f and <.9f) Disturb(root.position+up*depth,velocity,.5f,-Mathf.Min(1.2f,2*(depth-before)/dt),.4f,dt);
                // Air leaves the housings as they fill, and brine boils where
                // the cells short.
                float loss=stage switch { TrikeFlood.Stage.Leaking=>16, TrikeFlood.Stage.Tripped=>38, TrikeFlood.Stage.Dead=>3, _=>0 };
                for(int k=Few(dt*loss);k>0;k--)
                {
                    var at=root.TransformPoint(Around(.26f),.42f+.2f*Unit(),Around(.35f)-.05f);
                    float over=Under(at);
                    if(over>0) Bubble(at,.05f,over);
                }
                wash.Heat*=Mathf.Exp(-dt*Wading.Quench(depth));
            }
            if(wash.Wet>0 && depth<.25f)
                for(int k=Few(dt*150*wash.Wet*wash.Wet);k>0;k--)
                    Drop(root.TransformPoint(Around(.34f),.30f+.38f*Unit(),Around(.75f)),velocity*.9f+up*Around(.05f),.006f+.012f*Unit(),
                        Mathf.Sqrt(.9f/Mathf.Max(.4f,Gravity)),.55f);
            Lamp(model.Beam);
        }

        // One headlamp lights the water itself, the nearest that is under it.
        Vector4 lamp,beam;
        float range;

        void Lamp(Light light)
        {
            if(!light.isActiveAndEnabled) return;
            var at=light.transform.position;
            float d=(at-game.eyes.transform.position).sqrMagnitude;
            if(d>40*40 || d>=range || Under(at)<=0) return;
            range=d;
            lamp=new Vector4(at.x,at.y,at.z,light.intensity);
            var way=light.transform.forward;
            beam=new Vector4(way.x,way.y,way.z,Mathf.Cos(.5f*light.spotAngle*Mathf.Deg2Rad));
        }

        // Metres of water over the player's eye, negative above it.
        internal float Eye { get; private set; }=-100;
        // The same over the helmet, which the view from behind a vehicle has left.
        internal float Head { get; private set; }=-100;

        internal void Tick(float dt)
        {
            Ice.Follow(game);
            Eye=game.Outside ? Under(game.eyes.transform.position) : -100;
            var head=game.eyes.transform;
            if(game.Behind && game.Mounted is { } ride) { head=ride.Helmet; Head=game.Outside ? Under(head.position) : -100; }
            else Head=Eye;
            if(Head>.05f && Outfits.Suited(game.Outfit))
            {
                var lungs=game.Visor.Lungs;
                // The pack vents behind the collar, first one side then the other.
                float side=Mathf.Sin(Time.time*.7f)>0?1:-1;
                Breathe(head.position+head.right*(.19f*side)-head.up*.10f+head.forward*.02f,lungs.Flow,dt);
            }
            if(Sample() && dt>0)
            {
                Legs(dt);
                Hooves(dt);
                Rocks(dt);
                Crests(dt);
            }
            Ripple(dt);
            Shader.SetGlobalVector(LampId,lamp);
            Shader.SetGlobalVector(BeamId,beam);
            lamp=default;
            range=float.PositiveInfinity;
        }

        public void Dispose()
        {
            Ice.Dispose();
            Shader.SetGlobalVector(FrameId,Vector4.zero);
            Shader.SetGlobalVector(LampId,Vector4.zero);
            Shader.SetGlobalTexture(MapId,null);
            if(rings) Object.Destroy(rings);
            if(thrown) Object.Destroy(thrown);
            if(risen) Object.Destroy(risen);
            if(field) Object.Destroy(field);
            if(spare) Object.Destroy(spare);
        }
    }
}
