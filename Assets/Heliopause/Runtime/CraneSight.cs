using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // A crane as whoever drives it needs to know it, whatever ship it is in. All
    // places are in the axes of that ship, starboard, up and ahead.
    interface ICraneView : IDisposable
    {
        Transform Deck { get; }
        // Where the control rests while nobody has it.
        Pose Holder { get; }
        Vector3 Control { get; }
        bool Empty { set; }
        Pose Case();
        CranePose Pose { get; }
        void Settle(in CranePose at);
        bool Moving { get; }
        // The point directly below the trolley.
        Vector3 Hook { get; }
        // The lens and its lamp, up on what moves across.
        Vector3 Lens { get; }
        // Where the hook can go now, and the walls round it, seen from above.
        Rect Reach { get; }
        Rect Room { get; }
        // Under this height there is nothing of the machine but her line.
        float Cut { get; }
        // The stern is open, and the country shows in it.
        bool Out { get; }
    }

    interface ICrane : ICraneView
    {
        new bool Out { get; set; }
        void Follow(in CranePose to,float dt);
        void Tick(float dt);
        void Take(float turn);
        float Load { get; set; }
        Func<Vector3,Vector3,Quaternion,bool> Touches { get; set; }
        bool Owns(Transform part);
        VehicleSpec Carried { get; }
        Vector3 Push { set; }
        float? Facing { set; }
    }

    // What there is to say about the next press of the key, for the picture.
    internal struct CraneMarks
    {
        internal bool Loaded, Powered, Fits;
        // The height of what lies straight below.
        internal float Ground;
        internal bool Roof;
        internal Matrix4x4? Join;
        // The middle of the case that would be grabbed, or where the load would stand.
        internal Pose? Target;
        internal string Does;
        // The sheet of the vehicle that hangs or would be grabbed, nothing for a case.
        internal VehicleSpec Vehicle;
    }

    // The picture of the crane's own lens. It looks down on the hold with the bow
    // up. Everything above the lens' floor is cut away.
    // The picture plane lies level and is shifted, as in a drawing of a house: no
    // deck and no case is distorted, but whatever is higher moves towards the
    // bow. So the hook and the spot under it stand apart by its height, and one
    // sees her come down. Straight from above both are one point.
    sealed class CraneSight : IDisposable
    {
        const float Lean=.30f, High=14, Tall=4.6f, Under=11;
        const int Sheet=5; // The layer of the picture before the eyes, which no other lens draws.
        static readonly Color Bright=CabinLight.Porcelain, Teal=CabinLight.Sounding, Amber=CabinLight.Flare,
            Faint=CabinLight.Alpha(Teal,.42f), Plate=CabinLight.Alpha(CabinLight.Hull,.98f), Dark=CabinLight.Hull;
        readonly Expedition game;
        readonly Camera lens;
        readonly UniversalAdditionalCameraData data;
        readonly RenderTexture small;
        readonly Material glass, full, ink;
        readonly Panel marks;
        readonly Mesh quad;
        readonly MeshRenderer sheet, drawing;
        readonly Light lamp;
        RenderTexture large;
        ICraneView crane;
        int corner=-1;
        Vector3 socket;
        float linger;
        Vector2 focus;
        Vector3 eye;
        float lean, away, scale;
        bool fresh=true, shaded, shining;
        int turn, mask;
        // From the own eyes, 0, to the picture over the whole view, 1.
        internal float Share { get; private set; }
        internal Material Glass => glass;

        internal CraneSight(Expedition game)
        {
            this.game=game;
            lens=SideView.Make("Crane lens");
            data=lens.GetUniversalAdditionalCameraData();
            lens.allowMSAA=true;
            small=Picture(640,360,"Crane picture");
            var shader=Resources.Load<Shader>("CranePicture");
            glass=new Material(shader) { name="Crane picture on glass", renderQueue=2990 };
            full=new Material(shader) { name="Crane picture" };
            full.SetFloat("_Depth",(float)CompareFunction.Always);
            ink=new Material(game.avionics.Graphics);
            var board=new GameObject("Crane marks").transform;
            marks=new Panel(board,game.avionics.Typeface,ink);
            // Drawn for the lens alone. See Shade.
            drawing=board.GetComponent<MeshRenderer>();
            drawing.forceRenderingOff=true;
            quad=Square();
            var front=new GameObject("Crane view") { layer=Sheet };
            front.transform.SetParent(game.eyes.transform,false);
            front.AddComponent<MeshFilter>().sharedMesh=quad;
            sheet=front.AddComponent<MeshRenderer>();
            sheet.sharedMaterial=full;
            sheet.shadowCastingMode=ShadowCastingMode.Off;
            sheet.receiveShadows=false;
            sheet.enabled=false;
            lamp=new GameObject("Crane lamp").AddComponent<Light>();
            lamp.type=LightType.Spot;
            (lamp.range,lamp.intensity,lamp.spotAngle,lamp.innerSpotAngle)=(6.5f,8,84,40);
            lamp.color=new Color(1,.95f,.87f);
            lamp.shadows=LightShadows.Soft;
            lamp.shadowStrength=.85f;
            lamp.enabled=false;
            RenderPipelineManager.beginCameraRendering+=Shade;
            RenderPipelineManager.endCameraRendering+=Unshade;
        }

        internal static Mesh Square()
        {
            var mesh=new Mesh { name="Picture", vertices=new[]{ new Vector3(-.5f,-.5f),new Vector3(-.5f,.5f),new Vector3(.5f,.5f),new Vector3(.5f,-.5f) },
                uv=new[]{ Vector2.zero,Vector2.up,Vector2.one,Vector2.right }, triangles=new[]{0,1,2,0,2,3} };
            mesh.RecalculateBounds();
            return mesh;
        }

        static RenderTexture Picture(int width,int height,string name)
        {
            // The format of the other small pictures, so that their shaders are warm.
            var image=new RenderTexture(width,height,24,RenderTextureFormat.RGB111110Float,RenderTextureReadWrite.Linear)
                { name=name,wrapMode=TextureWrapMode.Clamp,antiAliasing=4,hideFlags=HideFlags.HideAndDontSave };
            image.Create();
            return image;
        }

        // Her lamp burns for whoever has the control, this player or a friend.
        internal void Light(ICraneView crane,bool on)
        {
            if(lamp.enabled!=on) lamp.enabled=on;
            if(!on) return;
            // Over the line, so that the shadow of a load lies straight below it. The
            // machine round the lamp is too near to throw one.
            var at=crane.Lens;
            lamp.shadowNearPlane=at.y-crane.Cut+.1f;
            lamp.transform.SetPositionAndRotation(crane.Deck.TransformPoint(at),crane.Deck.rotation*Quaternion.LookRotation(Vector3.down,Vector3.forward));
        }

        // Nobody here has the control in his hand.
        internal void Close()
        {
            corner=-1;
            Share=0;
            fresh=true;
            lens.enabled=sheet.enabled=false;
            Unmask();
            if(!large) return;
            full.mainTexture=null;
            large.Release();
            UnityEngine.Object.Destroy(large);
            large=null;
        }

        // Once a frame while the control is in his hand, after the hand has moved.
        // From the glass the picture grows over the view in a third of a second.
        internal void Tick(ICraneView crane,bool over,Transform screen,Vector2 size,in CraneMarks now,bool moving,float dt)
        {
            this.crane=crane;
            Share=MoveTowards(Share,over ? 1 : 0,dt*3);
            var eyes=game.eyes;
            bool whole=Share>0;
            // On the glass every third picture is enough, and every other while she moves.
            bool due=whole || fresh || ++turn%(moving ? 2 : 3)==0;
            lens.enabled=due;
            if(whole)
            {
                int width=Max(640,eyes.pixelWidth), height=Max(360,eyes.pixelHeight);
                if(!large || large.width!=width || large.height!=height)
                {
                    if(large) { large.Release(); UnityEngine.Object.Destroy(large); }
                    large=Picture(width,height,"Crane view");
                    full.mainTexture=large;
                }
            }
            glass.mainTexture=whole ? large : small;
            var into=whole ? large : small;
            if(due && !(crane is HeronCrane frame && Corner(frame,now,into)))
            {
                corner=-1;
                Aim(crane,into,dt);
                Draw(crane,now);
            }
            Spread(screen,size);
        }

        void Spread(Transform screen,Vector2 size)
        {
            sheet.enabled=Share>0;
            if(!sheet.enabled) { Unmask(); return; }
            var eyes=game.eyes;
            float t=SmoothStep(0,1,Share);
            var from=eyes.transform.InverseTransformPoint(screen.position);
            var turned=Quaternion.Inverse(eyes.transform.rotation)*screen.rotation;
            float far=Max(eyes.nearClipPlane*2,from.z), tall=2.02f*far*Tan(eyes.fieldOfView*Deg2Rad*.5f), wide=tall*eyes.aspect, own=screen.lossyScale.x;
            sheet.transform.SetLocalPositionAndRotation(Vector3.Lerp(from,new(0,0,far),t),Quaternion.Slerp(turned,Quaternion.identity,t));
            var spread=Vector2.Lerp(size*own,new Vector2(wide,tall),t);
            sheet.transform.localScale=new(spread.x,spread.y,1);
            // Nothing behind it has to be drawn for his own eyes.
            if(Share<1) Unmask();
            else if(eyes.cullingMask!=1<<Sheet) (mask,eyes.cullingMask)=(eyes.cullingMask,1<<Sheet);
        }

        void Unmask()
        {
            if(mask==0) return;
            game.eyes.cullingMask=mask;
            mask=0;
        }

        // The middle of the picture along one side. What fits as a whole stands still.
        static float Middle(float hook,float least,float most,float half) => most-least<=2*half ? .5f*(least+most) : Clamp(hook,least+half,most-half);

        void Aim(ICraneView crane,RenderTexture into,float dt)
        {
            // Keep both ends of the six metre load in the lens at roof height.
            float half=crane is HeronCrane && game.Cargo.House.State!=0 ? Tall : .5f*Tall;
            float side=half*into.width/into.height;
            Rect room=crane.Room, reach=crane.Reach;
            float aft=Min(room.yMin,reach.yMin-.7f), fore=room.yMax;
            var hook=crane.Hook;
            var want=new Vector2(Middle(hook.x,Min(room.xMin,reach.xMin),Max(room.xMax,reach.xMax),side),Middle(hook.z,aft,fore+.5f,half));
            focus=fresh ? want : Vector2.Lerp(focus,want,1-Exp(-7*dt));
            fresh=false;
            // In front of a shut stern she looks straight down, or its wall would hide the floor.
            lean=crane is HeronCrane ? 0 : Lean*(crane.Out ? 1 : InverseLerp(room.yMin+.1f,room.yMin+2.6f,hook.z));
            eye=new Vector3(focus.x,High,focus.y-lean*High);
            var deck=crane.Deck;
            lens.transform.SetPositionAndRotation(deck.TransformPoint(eye),deck.rotation*Quaternion.LookRotation(Vector3.down,Vector3.forward));
            float near=High-crane.Cut, k=near/High, up=lean*High;
            lens.targetTexture=into;
            lens.aspect=side/half;
            lens.fieldOfView=2*Rad2Deg*Atan(half/High);
            lens.nearClipPlane=near;
            lens.farClipPlane=High+Under;
            lens.projectionMatrix=Matrix4x4.Frustum(-side*k,side*k,(up-half)*k,(up+half)*k,near,High+Under);
            Show();
        }

        void Show()
        {
            int seen=(mask!=0 ? mask : game.eyes.cullingMask) & ~(1<<Sheet | 1<<FloraField.Scenery | 1<<WetMirror.Silvered);
            lens.cullingMask=crane.Out ? seen | Sightlines.Outdoors : seen & ~Sightlines.Outdoors;
            data.renderShadows=Share>0;
            SideView.Show(lens);
        }

        // Stay with the end that missed, even when the other end becomes
        // the worse of the two during a turn. Keep contact visible after release.
        bool Corner(HeronCrane frame,in CraneMarks now,RenderTexture into)
        {
            if(now.Join is Matrix4x4 target)
            {
                float gap=frame.RoofCentre.y-now.Target.Value.position.y;
                if(Abs(gap)>.501f) return false;
                if(corner<0)
                {
                    float worst=-1;
                    for(int i=0;i<4;i++)
                    {
                        var miss=Greenhouse.RoofCorner(target,i)-frame.Pin(i);
                        float distance=miss.x*miss.x+miss.z*miss.z;
                        if(distance>worst) (corner,worst)=(i,distance);
                    }
                }
                socket=Greenhouse.RoofCorner(target,corner);
                linger=Time.time+.65f;
            }
            else if(corner<0 || now.Loaded || frame.Moving || Time.time>linger) return false;

            // The fixed corner eyes normally look outboard. Shift the downward
            // view back over the pin, keeping the bow up like the overhead view.
            var pin=frame.Pin(corner);
            var deck=frame.Deck;
            eye=deck.InverseTransformPoint(frame.CornerEye(corner));
            var offset=pin-eye;
            var missAtPin=socket-pin;
            float half=Max(.19f,Abs(missAtPin.x)+.07f,Abs(missAtPin.z)+.07f);
            float side=half*into.width/into.height;
            const float near=.30f;
            float k=near/-offset.y;
            lens.transform.SetPositionAndRotation(deck.TransformPoint(eye),deck.rotation*Quaternion.LookRotation(Vector3.down,Vector3.forward));
            lens.targetTexture=into;
            lens.aspect=side/half;
            lens.fieldOfView=2*Rad2Deg*Atan(half/-offset.y);
            lens.nearClipPlane=near;
            lens.farClipPlane=Under;
            lens.projectionMatrix=Matrix4x4.Frustum((offset.x-side)*k,(offset.x+side)*k,
                (offset.z-half)*k,(offset.z+half)*k,near,Under);
            Show();

            // Project the socket onto the pin plane. Height must never read
            // as a lateral error through the off-centre lens.
            var aim=new Vector2(missAtPin.x,missAtPin.z)*1000;
            var tint=now.Join==null || now.Fits ? Teal : Amber;
            marks.Circle(aim,43,6,Dark);
            marks.Circle(aim,43,3,tint);
            marks.Circle(Vector2.zero,13,7,Dark);
            marks.Circle(Vector2.zero,13,4,Bright);
            marks.Circle(Vector2.zero,2,4,Bright);
            var type=game.avionics.Typeface;
            type.RequestCharactersInTexture("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789 .-",64);
            ink.mainTexture=type.material.mainTexture;
            float x=-side*1000+16, y=-half*1000+26;
            marks.Bar(x,y,180,32,Plate);
            marks.Text(x+6,y,$"{Max(0,-missAtPin.y):0.00} m",16,Bright,false,60);
            if(now.Join!=null && now.Does!=null) marks.Text(x+72,y,now.Does,14,tint,false,102);
            marks.Present();
            marks.Mount.SetPositionAndRotation(deck.TransformPoint(eye+offset*((near+.003f)/-offset.y)),lens.transform.rotation);
            marks.Mount.localScale=Vector3.one*((near+.003f)/-offset.y);
            return true;
        }

        // The sun belongs in the picture only through an open stern, and only with
        // its shadows. The scale of the window is not for the small one.
        void Shade(ScriptableRenderContext context,Camera camera)
        {
            if(camera!=lens || shaded) return;
            shaded=true;
            drawing.forceRenderingOff=false;
            // From up here he has a head.
            game.Feet.ShowHelmet(true);
            var pipeline=UniversalRenderPipeline.asset;
            scale=pipeline.renderScale;
            if(Share==0) pipeline.renderScale=1;
            var sun=game.weather.daylight;
            shining=sun && sun.enabled;
            if(sun && !(Share>0 && crane?.Out==true)) sun.enabled=false;
        }

        void Unshade(ScriptableRenderContext context,Camera camera)
        {
            if(camera!=lens || !shaded) return;
            shaded=false;
            drawing.forceRenderingOff=true;
            UniversalRenderPipeline.asset.renderScale=scale;
            if(!game) return;
            game.Feet.ShowHelmet(game.Exterior);
            if( game.weather.daylight is { } sun && sun) sun.enabled=shining;
        }

        // --- What is drawn over it ---

        float level;
        // Half the size of the load from above, and its underside from its middle.
        Vector2 foot;
        float sole;
        // A place in the ship as the lens sees it, in millimetres on the plane of the marks.
        Vector2 On(Vector3 p)
        {
            float t=(level-eye.y)/(p.y-eye.y);
            return new Vector2(eye.x+(p.x-eye.x)*t,eye.z+(p.z-eye.z)*t)*1000;
        }

        void Box(Pose at,float grow,float height,Color tint,float thick,float share=1)
        {
            var half=foot+Vector2.one*grow;
            Vector2 Corner(int i) => On(at.position+at.rotation*new Vector3(i is 0 or 3 ? -half.x : half.x,height,i<2 ? -half.y : half.y));
            for(int i=0;i<4;i++)
            {
                Vector2 a=Corner(i), b=Corner((i+1)%4);
                if(share>=1) { marks.Line(a,b,thick,tint); continue; }
                marks.Line(a,Vector2.Lerp(a,b,share),thick,tint);
                marks.Line(b,Vector2.Lerp(b,a,share),thick,tint);
            }
        }

        // From one edge to the other, where there is no room.
        void Hatch(in Pose at,Color tint)
        {
            var half=foot;
            int rows=CeilToInt((half.x+half.y)/.11f)-1;
            for(int i=-rows;i<=rows;i++)
            {
                float x=i*.11f, a=Clamp(x-half.y,-half.x,half.x), b=Clamp(x+half.y,-half.x,half.x);
                if(b-a<.02f) continue;
                marks.Line(On(at.position+at.rotation*new Vector3(a,sole,a-x)),On(at.position+at.rotation*new Vector3(b,sole,b-x)),13,tint);
            }
        }

        void Draw(ICraneView crane,in CraneMarks now)
        {
            marks.Mount.localScale=Vector3.one;
            level=crane.Cut-.003f;
            var sheet=now.Vehicle;
            foot=sheet!=null ? new(sheet.Shape.Half.x,sheet.Shape.Half.z) : new(.5f*FreightCase.Size.x,.5f*FreightCase.Size.z);
            sole=sheet!=null ? 0 : -.18f;
            float lid=sheet!=null ? -.36f : .18f;
            var type=game.avionics.Typeface;
            type.RequestCharactersInTexture("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789 .-",64);
            ink.mainTexture=type.material.mainTexture;
            Rect room=crane.Room, reach=crane.Reach;
            // Nothing outside the walls belongs to the picture.
            void Mat(float x0,float x1,float z0,float z1) { if(x1>x0 && z1>z0) marks.Bar(x0*1000,500*(z0+z1),(x1-x0)*1000,(z1-z0)*1000,Dark); }
            float stern=crane.Out ? room.yMin : -60;
            Mat(-30,room.xMin,stern,60);
            Mat(room.xMax,30,stern,60);
            Mat(room.xMin,room.xMax,room.yMax,60);
            if(!crane.Out) Mat(room.xMin,room.xMax,-60,room.yMin);

            // As far as the hook goes, and the side that she stands against.
            var hook=crane.Hook;
            void Limit(Vector2 a,Vector2 b,bool at) => marks.Line(On(new(a.x,0,a.y)),On(new(b.x,0,b.y)),at ? 26 : 9,at ? Amber : Faint);
            Vector2 sa=new(reach.xMin,reach.yMin), sb=new(reach.xMax,reach.yMin), fa=new(reach.xMin,reach.yMax), fb=new(reach.xMax,reach.yMax);
            const float stop=.03f;
            Limit(sa,sb,hook.z<reach.yMin+stop);
            Limit(fa,fb,hook.z>reach.yMax-stop);
            Limit(sa,fa,hook.x<reach.xMin+stop);
            Limit(sb,fb,hook.x>reach.xMax-stop);

            var tint=!now.Powered ? Faint : now.Loaded && !now.Fits ? Amber : Teal;
            var load=now.Loaded ? crane.Case() : default;
            var bottom=now.Loaded ? load.position+load.rotation*Vector3.up*sole : hook+Vector3.down*.05f;
            if(now.Roof && crane is HeronCrane frame)
            {
                hook=frame.RoofCentre;
                bottom=now.Loaded ? hook-Vector3.up*Greenhouse.Height : hook;
            }
            float height=Max(0,bottom.y-now.Ground);
            var spot=On(new(bottom.x,now.Ground,bottom.z));
            var ring=On(now.Loaded && !now.Roof ? sheet!=null ? hook : load.position+Vector3.up*.18f : hook);
            if(now.Target is Pose at)
            {
                if(now.Roof)
                {
                    marks.Circle(On(at.position),90,14,tint);
                    if(now.Loaded)
                    {
                        foot=Greenhouse.Footprint*.5f;
                        Box(at,0,-Greenhouse.Height,tint,18);
                        Box(new Pose(hook,load.rotation),0,-Greenhouse.Height,Bright,10,.22f);
                    }
                }
                else if(now.Loaded)
                {
                    if(!now.Fits) Hatch(at,Amber);
                    Box(at,0,sole,tint,18);
                }
                else
                {
                    Box(at,.035f,lid,new(tint.r,tint.g,tint.b,.45f),10);
                    Box(at,.035f,lid,tint,30,.30f);
                }
            }
            // The spot on what lies below, the way down to it, and the hook.
            marks.Circle(spot,26,52,tint);
            marks.Circle(spot,70,10,tint);
            if((ring-spot).sqrMagnitude>200*200)
            {
                var way=(spot-ring).normalized;
                marks.Line(ring+way*(now.Loaded ? 0 : 115),spot-way*75,9,new(tint.r,tint.g,tint.b,.7f));
            }
            marks.Circle(ring,115,20,Bright);
            marks.Circle(ring,14,28,Bright);
            // Beside it, on the side that has room.
            bool left=ring.x>eye.x*1000+900;
            float x=ring.x+(left ? -1010 : 330), y=ring.y-60;
            marks.Bar(x-50,y+45,730,now.Does!=null ? 330 : 190,Plate);
            marks.Text(x,y+(now.Does!=null ? 70 : 0),$"{height:0.0} m",150,Bright,false,620);
            if(now.Does!=null) marks.Text(x,y-75,now.Does,105,tint,false,640);
            marks.Present();
            marks.Mount.SetPositionAndRotation(crane.Deck.TransformPoint(new(0,level,0)),crane.Deck.rotation*Quaternion.LookRotation(Vector3.down,Vector3.forward));
        }

        public void Dispose()
        {
            RenderPipelineManager.beginCameraRendering-=Shade;
            RenderPipelineManager.endCameraRendering-=Unshade;
            if(game && game.eyes) Close();
            if(small) { small.Release(); UnityEngine.Object.Destroy(small); }
            marks.Dispose();
            if(marks.Mount) UnityEngine.Object.Destroy(marks.Mount.gameObject);
            if(lens) UnityEngine.Object.Destroy(lens.gameObject);
            if(lamp) UnityEngine.Object.Destroy(lamp.gameObject);
            if(sheet) UnityEngine.Object.Destroy(sheet.gameObject);
            UnityEngine.Object.Destroy(quad);
            UnityEngine.Object.Destroy(glass);
            UnityEngine.Object.Destroy(full);
            UnityEngine.Object.Destroy(ink);
        }
    }
}
