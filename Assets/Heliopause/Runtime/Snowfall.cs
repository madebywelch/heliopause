using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // Snow around the observer. The flakes are drawn by the GPU from a number, a
    // place and the clock, so a blizzard costs no more script time than one flake.
    // What lies on the ground, the ship and the crew goes to Snow.hlsl.
    internal sealed class Snowfall : IDisposable
    {
        // Boxes of flakes ahead of the eye, each wider and coarser than the last.
        static readonly float[] Span={6.4f,21,58};
        internal static readonly int[] Count={4500,30000,46000};
        const int Gusts=500;
        static readonly int Ground=Shader.PropertyToID("_Snow"), Coats=Shader.PropertyToID("_SnowCoat"),
            Up=Shader.PropertyToID("_SnowUp"), Way=Shader.PropertyToID("_SnowWay"), Frame=Shader.PropertyToID("_FlakeFrame"),
            Eye=Shader.PropertyToID("_FlakeEye"), Rush=Shader.PropertyToID("_FlakeRush"), Look=Shader.PropertyToID("_FlakeLook"), Aim=Shader.PropertyToID("_FlakeAim"),
            Course=Shader.PropertyToID("_FlakeCourse"), Holes=Shader.PropertyToID("_FlakeHoles");
        static readonly int[] Base={Shader.PropertyToID("_FlakeNear"),Shader.PropertyToID("_FlakeMiddle"),Shader.PropertyToID("_FlakeFar")};

        readonly SnowField field=new();
        readonly double[] wander=new double[3];
        readonly Vector4[] holes=new Vector4[8];
        Material flakes;
        RainShelter roof, lee;
        int drawn=-1, blown=-1;
        Vector3 flow=Vector3.down, was;
        SnowLoad hull, drives, suit;
        SnowLoad oldHull, oldDrives;
        // Snow that has fallen since the ship came to stand here.
        float under;
        int planet=-1;
        double lastEast, lastNorth;
        bool known;
        double? parkedSince;
        float warmed, floor, look;

        internal readonly Shader Paint=Resources.Load<Shader>("HullSurface");
        internal SnowReading Air { get; private set; }
#if UNITY_EDITOR
        internal bool SettleMaps(int waited=-1) => field.Settle(lastEast/Radius,lastNorth/Radius,waited);
#endif
        // Under the observer. Every other place has its own, see On.
        internal float Lying { get; private set; }
        internal float Wet { get; private set; }
        internal bool Ready => known;
        // Added to the marine extinction, per metre.
        internal float Veil { get; private set; }
        internal float Hull => hull.Depth;
        internal float Suit => suit.Depth;
        // Flakes that melt on warm glass, as a share of heavy rain.
        internal float Melt => Air.Fall*.12f;
        // New snow swallows sound, in the air and even more on the ground.
        internal float Hush => Mathf.Clamp01(.55f*Mathf.Min(1,Lying)+.45f*Mathf.Sqrt(Air.Fall));

        // Snow and water in the ground of one spot of this world, for boots, tyres and
        // ears. It is what the shaders draw there.
        internal (float depth,float wet) On(double east,double north,float height,Vector3 normal,float rock=0,float shade=0) =>
            field.Lie(east/Radius,north/Radius,height,normal,rock,shade);

        // Runs before anything asks for rain, because it says how much of it is snow.
        internal void Sense(Expedition game,Squall ship,Squall local,Vector3 observer,float altitude,float dt)
        {
            double east=game.Latitude*Radius+observer.x, north=game.SurfaceAngle*Radius+observer.z;
            float eye=Mathf.Max(0,(game.InOrbit ? game.Altitude : game.Local.Position.y)+observer.y);
            var front=local.Conditions;
            bool near=!game.InOrbit && front.Density>0 && altitude<front.CloudTop+1500;
            if(planet!=World || Math.Abs(east-lastEast)+Math.Abs(north-lastNorth)>4000)
            {
                (planet,known)=(World,false);
                // Whoever wakes up on the ground elsewhere was parked there.
                parkedSince=game.FreightLanded ? local.Seconds-dt : null;
                if(parkedSince.HasValue)
                {
                    hull=drives=default;
                    oldHull.Depth=oldDrives.Depth=1;
                }
                Lying=Wet=look=under=0;
            }
            (lastEast,lastNorth)=(east,north);
            field.Tick(east/Radius,north/Radius,local.Seconds,dt);
            if(!near)
            {
                Air=default;
                Veil=look=0;
            }
            else
            {
                // Clouds and cold change slowly. Ten looks a second are plenty.
                if((look-=dt)<=0)
                {
                    look=.1f;
                    floor=Mathf.Max(0,Height(east,north));
                    Air=new SnowReading(World,east,north,floor,eye,local.Seconds,front);
                    warmed=SnowReading.Temperature(World,east,north,0,0);
                    known=field.Ready;
                    if(known) (Lying,Wet)=On(east,north,floor,Vector3.up);
                }
                Veil=Extinction(World,Air.Fall,front);
            }
            ship.Frozen=local.Frozen=Air.Frozen;
            Settle(game,ship,dt);
        }

        internal static float Extinction(int world,float s,in Squall.FrontReading front)
        {
            float gale=SnowReading.Rise(9,24,front.SurfaceWind.magnitude);
            float veil=front.Density*(.0028f*s+.010f*s*s+.022f*s*gale);
            if(world!=2 && world!=3) return veil;
            // Dry flurries reach .17 even without precipitation. Let individual
            // flakes show against distant ridges until a squall or heavier fall.
            float whiteout=Mathf.Max(SnowReading.Rise(.17f,.35f,s),SnowReading.Rise(.2f,.35f,front.Severity));
            return Mathf.Lerp(front.Density*.00035f*s,veil,whiteout);
        }

        void Settle(Expedition game,Squall air,float dt)
        {
            bool aloft=game.InOrbit || air.Density<=0;
            float wind=aloft ? 0 : (air.Wind-game.Local.Velocity).magnitude;
            float celsius=aloft ? -40 : Air.Celsius;
            // Bare metal loses its snow to the vacuum in a few minutes.
            float heat=aloft ? .02f : EntryHeat.Heating(wind,air.Density)*8;
            float driveHeat=heat+.25f*game.EngineSpool+.75f*game.Output;
            bool parked=game.FreightLanded;
            // Add only the old snow. The ship has already caught every
            // flake since arrival while its surroundings were loading.
            if(!parked) parkedSince=null;
            if(parkedSince is double at && known && field.Parked(game.Latitude,game.SurfaceAngle,at) is float depth)
            {
                parkedSince=null;
                float coat=Mathf.Min(1,depth);
                hull.Depth+=coat*oldHull.Depth;
                drives.Depth+=coat*oldDrives.Depth;
                under+=depth;
            }
            else if(parkedSince.HasValue)
            {
                // Wind and heat take a fraction of whatever was there.
                // Track the surviving share until we know the initial depth.
                oldHull.Advance(dt,0,wind,celsius,heat);
                oldDrives.Advance(dt,0,wind,celsius,driveHeat);
            }
            hull.Advance(dt,Air.Fall,wind,celsius,heat);
            drives.Advance(dt,Air.Fall,wind,celsius,driveHeat);
            under=parked ? Mathf.Min(SnowCover.Deep,under+SnowCover.Gain*Air.Fall*dt) : 0;
            bool open=game.Outside && !aloft;
            // Shoulders catch more than a slope of plating and shed it at a run.
            float pace=open ? air.SurfaceWind.magnitude*.5f+3*(game.Feet?.Pace ?? 0) : 0;
            suit.Advance(dt,open ? Air.Fall : 0,pace,open ? celsius : 18,open ? 0 : .3f,1.7f);
        }

        // Pictures of the ship from above and from upwind tell the shaders where
        // the sky is open. They are taken again when a door or the wind moves.
        void Shelter(Expedition game,RainContact contact,Vector3 down,Vector3 rush,float dt)
        {
            if(roof==null)
            {
                var brush=contact.GetComponent<ParticleSystemRenderer>().sharedMaterial;
                roof=new RainShelter(brush,"_SnowRoof","_SnowToRoof");
                lee=new RainShelter(brush,"_SnowLee","_SnowToLee");
            }
            contact.Sync();
            // The hold takes what drives in over the open ramp. The rest of its
            // lining still closes the hairlines between the plates.
            if(contact.Hold is { } hold && game.ObservedRamp is { } ramp)
            {
                var room=new Bounds(hold.center,hold.size);
                room.min+=Vector3.forward*(3.6f*ramp.Aperture);
                lee.Trim=(hold,room);
            }
            if(drawn!=contact.Version || Vector3.Dot(roof.Down,down)<.9995f)
            {
                roof.Draw(down,contact.Catchment);
                drawn=contact.Version;
            }
            // Behind a wall the wind curls down, so no flake keeps level for long.
            var course=rush.normalized;
            float drop=Vector3.Dot(course,down);
            if(drop<.55f) course=(Vector3.ProjectOnPlane(course,down).normalized*.835f+down*.55f).normalized;
            flow=Vector3.Slerp(flow,course,1-Mathf.Exp(-1.5f*dt));
            if(blown!=contact.Version || Vector3.Dot(lee.Down,flow.normalized)<.9991f)
            {
                lee.Draw(flow.normalized,contact.Catchment);
                blown=contact.Version;
            }
        }

        internal void Render(Expedition game,Squall air,RainContact contact,Quaternion inverse,Vector3 observer,float altitude,float dt)
        {
            // In orbit keep the surviving coat and its roof mask fixed to the deck as she turns.
            var up=game.InOrbit ? Vector3.up : inverse*Vector3.up;
            var wind=game.weather.InTube ? Vector3.zero : air.Wind;
            float speed=air.SurfaceWind.magnitude;
            var way=inverse*(speed>.01f ? air.SurfaceWind/speed : Vector3.forward);
            Shader.SetGlobalVector(Ground,new Vector4(Lying,warmed,Lying>0 ? Mathf.Clamp01(under/Lying) : 0,Lying));
            Shader.SetGlobalVector(Coats,new Vector4(hull.Depth,drives.Depth,Air.Fall,Melt));
            Shader.SetGlobalVector(Up,new Vector4(up.x,up.y,up.z,SnowReading.Rise(5,18,speed)));
            Shader.SetGlobalVector(Way,new Vector4(way.x,way.y,way.z,speed));
            if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null || !contact) return;

            bool falling=Air.Fall>.004f;
            // The air near the ground is slower, and that is where people stand.
            float height=altitude-floor;
            float drop=Mathf.Lerp(4.6f,1.15f+.35f*Air.Fall,Air.Frozen);
            wind*=Mathf.Lerp(.36f,1,SnowReading.Rise(0,45,height));
            var velocity=new Vector3(wind.x,wind.y-drop,wind.z);
            var eye=game.eyes.transform.position;
            var pace=(eye-was)/dt;
            was=eye;
            if(pace.sqrMagnitude>40*40) pace=Vector3.zero;
            var rush=inverse*(velocity-game.Local.Velocity);
            if(falling || hull.Depth>0 || drives.Depth>0 || HullFrost.Any || Lying>.01f && altitude<900) Shelter(game,contact,-up,rush,dt);
            if(!flakes)
                flakes=new Material(Resources.Load<Shader>("Snowfall")){name="Snowfall"};
            for(int k=0;k<3;k++) wander[k]+=velocity[k]*(double)dt;
            // One speck out of sight builds the pipeline behind the title.
            if((!falling || game.Below) && Time.frameCount>600) return;
            var at=game.InOrbit ? Vector3.zero : Quaternion.Inverse(inverse)*eye;
            double x=wander[0]-(game.Latitude*Radius+at.x), y=wander[1]-(game.Local.Position.y+at.y),
                z=wander[2]-(game.SurfaceAngle*Radius+at.z);
            // Most of each box lies ahead, where the flakes are seen.
            var aim=Quaternion.Inverse(inverse)*game.eyes.transform.forward*.36f;
            float share=falling ? Mathf.Pow(Air.Fall,.8f) : 0;
            int total=1;
            for(int i=0;i<3;i++)
            {
                double wide=Span[i];
                int n=(int)(Count[i]*share);
                total+=n;
                static float Within(double at) => (float)(at-Math.Floor(at));
                flakes.SetVector(Base[i],new Vector4(Within(x/wide-aim.x),Within(y/wide-aim.y),Within(z/wide-aim.z),n));
            }
            // A strong wind blows the finest snow along in veils.
            int gusts=falling ? (int)(Gusts*share*SnowReading.Rise(6,17,wind.magnitude)) : 0;
            total+=gusts;
            flakes.SetMatrix(Frame,Matrix4x4.Rotate(inverse));
            flakes.SetVector(Aim,aim);
            int torn=0;
            var leaks=game.damage.Leaks;
            for(int i=0;i<leaks.Count && torn<holes.Length;i++)
                if(!leaks[i].Hatch) holes[torn++]=new Vector4(leaks[i].Point.x,leaks[i].Point.y,leaks[i].Point.z,.3f);
            flakes.SetVectorArray(Holes,holes);
            var course=flow.normalized;
            flakes.SetVector(Course,new Vector4(course.x,course.y,course.z,torn));
            flakes.SetVector(Eye,new Vector4(eye.x,eye.y,eye.z,Span[0]));
            var past=rush-pace;
            flakes.SetVector(Rush,new Vector4(past.x,past.y,past.z,Span[1]));
            flakes.SetVector(Look,new Vector4(Air.Frozen,1-SnowReading.Rise(90,320,past.magnitude),falling ? 1+gusts : 0,Span[2]));
            // URP drops this draw when it is given a camera, so the shader checks.
            var options=new RenderParams(flakes)
            {
                worldBounds=new Bounds(eye,Vector3.one*2*Span[2]),
                shadowCastingMode=ShadowCastingMode.Off, receiveShadows=false
            };
            Graphics.RenderPrimitives(options,MeshTopology.Triangles,6,total);
        }

        // The catchment belongs to one hull. Boarding another starts over.
        internal void Board()
        {
            roof?.Dispose();
            lee?.Dispose();
            roof=lee=null;
            drawn=blown=-1;
        }

        internal void Hide()
        {
            Shader.SetGlobalVector(Ground,Vector4.zero);
            Shader.SetGlobalVector(Coats,Vector4.zero);
        }

        public void Dispose()
        {
            field.Dispose();
            Hide();
            Board();
            if(flakes) UnityEngine.Object.Destroy(flakes);
        }
    }

    // Snow on a trike or another ship. The renderers carry it to Snow.hlsl.
    internal sealed class SnowCoat
    {
        const uint Own=1u<<30, Machine=1u<<29;
        readonly List<MeshRenderer> faces=new();
        readonly List<SkinnedMeshRenderer> skins=new();
        static readonly int SkinSnow=Shader.PropertyToID("_SkinSnow");
        MaterialPropertyBlock block;
        internal readonly List<Transform> Wheels=new();
        internal bool Rolled;
        SnowLoad tread;
        DriftLoad packed;
        uint treadShown;
        readonly Transform body;
        readonly uint bare;
        SnowLoad load;
        DriftLoad drift;
        Vector3 was;
        uint shown;
        float sweep;
        bool met;

        // For one that is drawn without a renderer of its own.
        internal static uint Loose(float depth) => Own | Machine | (uint)Mathf.RoundToInt(255*Mathf.Clamp01(depth/SnowCover.Deep));

        // What its faces carry now, for one that is drawn without them.
        internal uint Value => shown;

        // A ship keeps its hold dry. A trike has no inside.
        internal SnowCoat(Transform body,bool machine=false) => (this.body,bare)=(body,machine ? Own | Machine : Own);
        // Everything is seen from the deck, which moves with the player's ship.
        internal void Tick(Expedition game,bool indoors,float heat,float dt,DriftLoad? owner=null)
        {
            if(!(dt>0) || !body) return;
            var snow=game.weather.Snow;
            if(snow==null) return;
            var air=game.weather.Airflow;
            var at=body.position;
            var pace=(at-was)/dt;
            was=at;
            if(pace.sqrMagnitude>400*400) pace=Vector3.zero;
            var relative=game.Rotation*pace+game.Local.Velocity-air.Wind;
            if(!met && !indoors && snow.Lying>0)
            {
                met=true;
                if((relative+air.Wind).sqrMagnitude<1) {
                    load.Depth=Mathf.Min(1,snow.Lying);
                    if(!owner.HasValue) drift=DriftLoad.After(Quaternion.Inverse(game.Rotation*body.rotation)*air.SurfaceWind,load.Depth);
                    (tread,packed)=(load,drift);
                }
            }
            bool aloft=game.InOrbit || air.Density<=0;
            float fall=indoors || aloft ? 0 : snow.Air.Fall;
            float wind=indoors || aloft ? 0 : relative.magnitude;
            var local=indoors || aloft ? Vector3.zero : Quaternion.Inverse(game.Rotation*body.rotation)*-relative;
            float celsius=indoors ? 18 : aloft ? -40 : snow.Air.Celsius;
            heat=indoors ? .1f : aloft ? .02f : heat;

            uint Settle(ref SnowLoad top,ref DriftLoad sides,DriftLoad? supplied=null)
            {
                top.Advance(dt,fall,wind,celsius,heat);
                if(supplied.HasValue) sides=supplied.Value;
                else sides.Advance(dt,fall,local,celsius,heat);
                return bare | DriftLoad.Pack(sides.Seen(body.rotation))<<8 | (uint)Mathf.RoundToInt(255*top.Depth/SnowCover.Deep);
            }

            uint value=Settle(ref load,ref drift,owner);
            uint wheelValue=bare;
            // Once the tyres turn, only fresh snowfall can cover them again.
            if(Rolled)
            {
                tread=default;
                packed=default;
                Rolled=false;
            }
            else if(Wheels.Count>0) wheelValue=Settle(ref tread,ref packed);
            // Parts come and go, so look for new ones now and then.
            sweep-=dt;
            if(value==shown && wheelValue==treadShown && (value==bare || sweep>0)) return;
            if(sweep<=0 || faces.Count==0)
            {
                sweep=2;
                body.GetComponentsInChildren(true,faces);
                // A rider's suit keeps a value of its own.
                for(int i=faces.Count-1;i>=0;i--)
                    if(!faces[i].sharedMaterial || faces[i].sharedMaterial.shader!=snow.Paint) faces.RemoveAt(i);
                if(Wheels.Count>0)
                {
                    body.GetComponentsInChildren(true,skins);
                    for(int i=skins.Count-1;i>=0;i--)
                        if(!skins[i].sharedMaterial || skins[i].sharedMaterial.shader!=snow.Paint) skins.RemoveAt(i);
                }
            }
            // Only MeshRenderer has SetShaderUserValue. Each detail level of
            // a tyre has its own skin, all sharing the rotating root bone.
            foreach(var skin in skins) if(skin)
            {
                block??=new MaterialPropertyBlock();
                skin.GetPropertyBlock(block);
                block.SetInteger(SkinSnow,(int)(Wheels.Contains(skin.rootBone)?wheelValue:value));
                skin.SetPropertyBlock(block);
            }
            treadShown=wheelValue;
            shown=value;
            foreach(var face in faces) if(face) face.SetShaderUserValue(value);
        }
    }
}
