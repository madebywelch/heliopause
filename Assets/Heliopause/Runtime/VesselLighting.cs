using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Heliopause
{
    // Where each room's reflection image applies, in deck metres. An image fades
    // out over the last Blend metres inside its box, and whatever weight is
    // missing comes from the open sky. Neighbours must overlap by twice that at
    // every door, or its leaves mirror the grass outside and glow in the dark.
    public static class RoomImages
    {
        public const float Blend=.17f;
        public static readonly Bounds Cabin=Box(new(-3.8f,-.23f,-5.95f),new(3.8f,2.66f,11.25f)),
            Machinery=Box(new(-2.4f,-.35f,-5.25f-4.7f),new(2.4f,2.5f,-5.25f)),
            Hold=Box(new(-2.25f,-.23f,-17.34f),new(2.25f,2.78f,-9.32f)),
            // The hauler's, from the bow: cell and cab over their steps, lock, hold.
            Cell=Box(new(-1.8f,-.2f,7.55f),new(1.8f,3.75f,16.4f)), Lock=Box(new(-2.4f,-.23f,4.43f),new(2.4f,3,7.9f)),
            Bay=Box(new(-2.4f,-.23f,-8.75f),new(2.4f,3,4.77f)),
            // The driller's: cab and loft, lock and workshop under the loft, drill room.
            House=Box(new(-2.05f,1.15f,4.5f),new(2.05f,3.95f,11.45f)), Shop=Box(new(-2.62f,-.23f,3.95f),new(2.62f,2.28f,6.9f)),
            Well=Box(new(-2.65f,0,-.05f),new(2.65f,2.42f,4.3f)),
            // The van's: helm, porch, and the cabin with its washroom.
            Helm=Box(new(-1.85f,-.45f,1),new(1.85f,2.6f,4.5f)), Porch=Box(new(-1.85f,-.2f,-1.2f),new(1.85f,2.6f,1.2f)), Berth=Box(new(-1.85f,-.2f,-3.9f),new(1.85f,2.55f,-1));

        // One image of a room: where it is taken, the box that it is seen in, its edge in
        // pixels and how far it reaches. Cabin first, then the lock, then what lies behind it.
        internal readonly struct Image
        {
            internal readonly string Name;
            internal readonly Vector3 At;
            internal readonly Bounds Box;
            internal readonly int Size;
            internal readonly float Range;
            internal Image(string name,Vector3 at,Bounds box,int size,float range) => (Name,At,Box,Size,Range)=(name,at,box,size,range);
        }

        static Bounds Box(Vector3 low,Vector3 high) => new((low+high)*.5f,high-low);

        static float Weight(Bounds box,Vector3 p)
        {
            var inside=Vector3.Min(p-box.min,box.max-p)/Blend;
            return Mathf.Clamp01(Mathf.Min(inside.x,Mathf.Min(inside.y,inside.z)));
        }

        // The share of a surface's reflections that comes from inside the ship.
        public static float Indoors(Vector3 p,bool sounder) =>
            Mathf.Min(1,Weight(Cabin,p)+Weight(Machinery,p)+(sounder ? Weight(Hold,p) : 0));
    }

    // The ship stays at the origin. Its interior is the only stable volume
    // to project a local reflection into as the world turns around it.
    sealed partial class VesselLighting
    {
        // The cabin comes first. Each room behind a door keeps its own image,
        // or its machinery mirrors the windows of another compartment.
        readonly List<ReflectionProbe> rooms=new();
        readonly int[] drawn={-1,-1,-1};
        int active;
        static readonly string[] Circuits={
            "Cabin","Galley","Washroom","Reading","Chart","Deck","Instruments","Porch","Forward hob","Aft hob","Hold","Cab","Night"
        };
        Vector3 direction;
        float sunlight, elapsed;
        int pending=-1;
        internal HullShade Shade;

        internal bool Capturing => pending>=0;
        // Every room has its first image, and the one around the viewer.
        internal bool Lit {get;private set;}
        internal bool Near {get;private set;}

        public VesselLighting(Expedition game)
        {
            var weather=game.weather;
            Bind(game);
            weather.BindLighting(this);
            var daylight=weather.daylight.GetUniversalAdditionalLightData();
            daylight.usePipelineSettings=false;
            daylight.customShadowLayers=true;
            daylight.shadowRenderingLayers=HullFinish.Default|HullFinish.Sunlit;
            foreach(var lamp in weather.cabin)
            {
                if(lamp.shadows==LightShadows.None) continue;
                var data=lamp.GetUniversalAdditionalLightData();
                data.customShadowLayers=true;
                data.shadowRenderingLayers=HullFinish.Default|HullFinish.Lamplit;
                data.usePipelineSettings=false;
                data.additionalLightsShadowResolutionTier=UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierMedium;
            }
            // The two vestibule lights cover only 3 m. Giving them the same
            // tiles as the cabin keeps the exterior porch at full resolution
            // even with all three cargo shadows in the 2048 px atlas.
            foreach(var fixture in fixtures)
                if(fixture.circuit=="Porch" && fixture.lamp)
                {
                    var data=fixture.lamp.GetUniversalAdditionalLightData();
                    data.customShadowLayers=true;
                    data.shadowRenderingLayers=HullFinish.Default|HullFinish.Lamplit|HullFinish.Sunlit;
                    if(fixture.lamp.range<=3f)
                        data.additionalLightsShadowResolutionTier=UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierMedium;
                }

            if(!QualitySettings.realtimeReflectionProbes || SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null) return;
            if(Fleet.Active.Radiance is { } images)
                foreach(var image in images) Probe(image.Name,image.At,image.Box,image.Size,image.Range,image.Size==64 ? .6f : .68f);
            else if(Kestrel.Active)
            {
                Probe("Cabin radiance",new(0,1.48f,3.6f),RoomImages.Cabin,256,14,.68f);
                Probe("Machinery radiance",new(0,1.25f,-7.55f),RoomImages.Machinery,64,5,.6f);
            }
            else Probe("Cabin radiance",new(0,1.35f,.61f),new(new(0,1.13f,0),new(3.66f,2.32f,9.2f)),128,6.8f,.68f);
            if(Fleet.Active.Stern) Probe("Hold radiance",new(0,1.4f,-13.3f),RoomImages.Hold,128,9,.68f);
            // Keep the first-person suit and glass out of the cached image.
            int fx=LayerMask.NameToLayer("TransparentFX");
            foreach(var r in weather.GetComponentsInChildren<Renderer>(true))
                if(r is ParticleSystemRenderer || (game.pilot && r.transform.IsChildOf(game.pilot))
                    || r.name is "WindowSide" or "WindowFront")
                    r.gameObject.layer=fx;
            if(game.suit)
                foreach(var r in game.suit.GetComponentsInChildren<Renderer>(true)) r.gameObject.layer=fx;
            foreach(var room in rooms)
            {
                room.cullingMask=~(1<<fx);
                room.gameObject.SetActive(true);
            }

            void Probe(string name,Vector3 eye,Bounds reaches,int resolution,float reach,float intensity)
            {
                var go=new GameObject(name);
                go.transform.SetParent(weather.transform,false);
                go.transform.localPosition=eye;
                go.SetActive(false);
                var room=go.AddComponent<ReflectionProbe>();
                room.mode=ReflectionProbeMode.Realtime;
                room.refreshMode=ReflectionProbeRefreshMode.ViaScripting;
                room.timeSlicingMode=ReflectionProbeTimeSlicingMode.IndividualFaces;
                room.resolution=resolution;
                room.hdr=true;
                room.boxProjection=true;
                room.center=reaches.center-eye;
                room.size=reaches.size;
                room.blendDistance=RoomImages.Blend;
                room.intensity=intensity;
                room.clearFlags=ReflectionProbeClearFlags.SolidColor;
                room.backgroundColor=Color.black;
                room.nearClipPlane=.045f;
                room.farClipPlane=reach;
                room.shadowDistance=7;
                rooms.Add(room);
            }
        }

        // Rotate the diffuse sky, horizon and ground with the planet.
        // Along t = dot(normal, up), fit H + D*t + C*t*t through the three
        // linear radiances, expressed in Unity's preconvolved SH basis.
        // shine is the radiance of the lit planet, seen from this height.
        public static void Ambient(Vector3 up,Color sky,Color horizon,Color ground,float space,Color shine=default,float height=0)
        {
            var sh=new SphericalHarmonicsL2();
            float x=up.x,y=up.y,z=up.z;
            sky=sky.linear*(1-.91f*space);
            ground=ground.linear;
            horizon=horizon.linear*(1-.78f*space);
            // How much of a disc of this size a surface sees that faces it, and one that stands on edge to it.
            float half=Mathf.Asin((float)(OceanWorld.Radius/(OceanWorld.Radius+height)));
            ground+=shine*(Mathf.Sin(half)*Mathf.Sin(half));
            horizon+=shine*((half-Mathf.Sin(half)*Mathf.Cos(half))/Mathf.PI);
            for(int i=0;i<3;i++)
            {
                float d=(sky[i]-ground[i])*.5f;
                float c=(sky[i]+ground[i])*.5f-horizon[i];
                sh[i,0]=horizon[i]+c/3;
                sh[i,1]=d*y;
                sh[i,2]=d*z;
                sh[i,3]=d*x;
                sh[i,4]=2*c*x*y;
                sh[i,5]=2*c*y*z;
                sh[i,6]=c*(3*z*z-1)/6;
                sh[i,7]=2*c*x*z;
                sh[i,8]=c*(x*x-y*y)*.5f;
            }
            RenderSettings.ambientMode=AmbientMode.Custom;
            RenderSettings.ambientProbe=sh;
        }

        public void Update(Expedition game,float dt)
        {
            Nearest(game);
            if(rooms.Count==0) { Lit=Near=true; return; }
            // A hull with a plan gathers its own fittings, and rooms behind shut doors cast nothing.
            if(game.Model && game.Model.Rig==null) Shade??=new HullShade(game.Model);
            elapsed+=dt;
            // Behind the menu nobody sees these. A room met before its shaders are built
            // compiles all of them in one frame, which kept the screen dark for ten seconds.
            if(game.AtTitle && !Pipelines.Ready) return;
            // One room at a time keeps the cost to a single face per frame.
            if(pending>=0)
            {
                if(!rooms[active].IsFinishedRendering(pending)) return;
                pending=-1;
                if(active==0)
                {
                    var cabin=rooms[0];
                    Shader.SetGlobalTexture("_CabinRadiance",cabin.texture);
                    Shader.SetGlobalVector("_CabinMin",cabin.bounds.min);
                    Shader.SetGlobalVector("_CabinMax",cabin.bounds.max);
                    var p=cabin.transform.position;
                    Shader.SetGlobalVector("_CabinProbe",new Vector4(p.x,p.y,p.z,1));
                }
            }
            int lamps=0;
            foreach(var circuit in Circuits)
                lamps=(lamps<<1) | (game.systems.IsOn(circuit) ? 1 : 0);
            int stern=game.CargoRamp is SternGate ramp ? ramp.Safe ? 0 : ramp.Open ? 2 : 1 : 0;
            var sun=game.weather.daylight;
            // Ignore transient flashes. A change to a circuit has priority
            // over slower, continuous solar drift.
            if(elapsed>=2 && game.weather.Airflow.Flash<=.01f && (Mathf.Abs(sun.intensity-sunlight)>=.14f ||
                sun.intensity>=.05f && Vector3.Dot(direction,sun.transform.forward)<=.96f))
            {
                drawn[0]=-1;
                // The machinery has no window, and the hold only its ramp.
                if(stern>0) drawn[2]=-1;
            }
            // The room around the viewer catches up with its own lamps first.
            int here=game.AirRoom switch { ShipAir.Room.Engineering=>1, ShipAir.Room.Cargo=>2, _=>0 };
            for(int i=0;i<rooms.Count;i++)
            {
                active=(here+i)%rooms.Count;
                int now=active switch { 0=>(game.joinery.Shade<<20) | (lamps<<3) | (stern<<1) | (game.DoorOpen ? 1 : 0), 1=>lamps, _=>(lamps<<2) | stern };
                if(drawn[active]==now) { Near|=i==0; continue; }
                drawn[active]=now;
                if(active==0)
                {
                    elapsed=0;
                    direction=sun.transform.forward;
                    sunlight=sun.intensity;
                }
                pending=rooms[active].RenderProbe();
                return;
            }
            Lit=true;
        }

        public void Dispose()
        {
            ReleaseFixtures();
            Shade?.Dispose();
            foreach(var room in rooms) Object.Destroy(room.gameObject);
            RenderSettings.ambientMode=AmbientMode.Trilight;
            Shader.SetGlobalTexture("_CabinRadiance",null);
            Shader.SetGlobalVector("_CabinProbe",Vector4.zero);
        }
    }
}
