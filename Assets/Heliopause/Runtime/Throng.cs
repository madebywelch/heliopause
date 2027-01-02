using System;
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;
using float4=Unity.Mathematics.float4;

namespace Heliopause
{
    public sealed partial class Expedition
    {
        internal Throng Throng { get; set; }
    }

    // Everybody else. The two people nearest the player are complete suits with
    // hands, tools and their own mirrored picture. All others, however many,
    // are rows in three buffers and at most one draw for each level of detail.
    // Whoever climbs, sits or needs a special grip keeps a rig that solves the pose. Only the
    // joints of it come here, and the suit is drawn with everybody else.
    //
    // What a person costs is set by their height on screen, so a scope brings
    // the detail back. A pose is solved less often far away and the graphics
    // card moves between the last two, so nobody is seen to step.
    internal sealed class Throng : IDisposable
    {
        internal const int Capacity=2048, Bones=SuitPose.Bones;
        // Then one figure for every class of ship, by its number.
        internal const int People=0, Trikes=1;
        internal static int Vessel(ShipType ship) => Trikes+ship.Id;
        // Everybody who does not wear the field suit has a silhouette of their own.
        static readonly int Bare=Vessel(ShipType.All[^1])+1, Clothes=Bare+1, Cabin=Bare+2, Cold=Bare+3, Figures=Bare+4;
        static bool Human(int figure) => figure==People || figure>=Bare;
        static int Dressed(Outfit outfit) => outfit switch { Outfit.None=>Bare, Outfit.Clothes=>Clothes, Outfit.Cabin=>Cabin, Outfit.Cold=>Cold, _=>People };
        const int Levels=6, Card=5, Hidden=255;
        const float Change=.3f; // seconds for one level to give way to the next

        // A median field suit chest triangle covers two pixels face on at
        // sqrt(2 / 0.00001217) pixels per metre. End fine detail there even
        // when walking away. Come closer before restoring it.
        internal const float Retain=.93f, EnterFine=1.07f, FineSuit=405/Retain;
        internal static float Focus(Camera eyes)
        {
            var pipeline=UnityEngine.Rendering.Universal.UniversalRenderPipeline.asset;
            return eyes.scaledPixelHeight*(pipeline?pipeline.renderScale:1)/(2*Mathf.Tan(eyes.fieldOfView*Mathf.Deg2Rad*.5f));
        }
        // Pixels per metre where each level gives way to the next.
        static readonly float[][] Reach=
        {
            new[]{FineSuit,96,40,17,7}, new[]{42f,14,5,0,0}, new[]{5.5f,2.2f,.8f,0,0}, // every ship
            new[]{250f,96,40,0,0} // no suit
        };
        // Beyond this many at a level, everyone's hand-over moves closer.
        static readonly float[] Room={10,40,150,1e9f,1e9f,1e9f};

        struct Body
        {
            internal float3 At, Travel;
            internal quaternion Turn, FloorFacing;
            internal SuitGait Gait;
            internal SuitPose.Grip Grip;
            internal bool Working, Climbing;
            internal float4 Tint;
            internal float2 Slope;
            internal float Breath, Effort, Pitch, Share, Blend, Near, Radius, Middle;
            internal int Id, Figure, Row, Due, Span, Stamp;
            internal byte Level, Last, Shade, Flip, Raised;
            internal uint Lamps;
            internal bool Used, Fresh, Crouched, Grounded, Outside, Standing, Seen, Drawn, Posed, Person, Rigged;
        }

        readonly Expedition game;
        readonly Dictionary<int,int> places=new();
        readonly Stack<int> free=new();
        readonly ThrongFigure[] figures=new ThrongFigure[Figures];
        readonly bool[] refused=new bool[Figures];
        Vector4 hair;
        readonly Vector4[] paint=new Vector4[160], gloss=new Vector4[160]; // as in Crowd.hlsl
        readonly Dictionary<(Vector4,Vector4),byte> paints=new();
        NativeArray<Body> bodies;
        NativeArray<SuitPose.Ladder> ladders;
        NativeArray<SuitPose.Bone> bones;
        NativeArray<float4> rows;
        NativeArray<float2> draws;
        NativeArray<int> starts;
        NativeArray<float> tight;
        readonly GraphicsBuffer people, joints, shown, mirrored;
        readonly Material near, loose, far, glass, looseGlass, hood, looseHood, card, glove;
        readonly Mesh quad;
        readonly MaterialPropertyBlock[] blocks=new MaterialPropertyBlock[Buckets*2+Figures];
        readonly Plane[] planes=new Plane[6];
        readonly DomeSky sky;
        NativeArray<float4> frustum;
        NativeArray<int> prominent;
        // From the rest pose to the mesh of each part of a suit.
        readonly Matrix4x4[] unrest=new Matrix4x4[Bones];
        float3 rest;
        int top, frame, probe;

        const int Kinds=3; // solid, changing, shadow
        static readonly int Buckets=Figures*Levels*Kinds;
        static int Bucket(int figure,int level,int kind) => (figure*Levels+level)*Kinds+kind;

        internal int Count => places.Count;
        internal int Submitted { get; private set; }
        internal long Triangles { get; private set; }
        internal int At(int figure,int level) => starts.IsCreated?starts[Bucket(figure,level,0)+1]-starts[Bucket(figure,level,0)]+
            starts[Bucket(figure,level,1)+1]-starts[Bucket(figure,level,1)]:0;
        internal ThrongFigure Figure(int figure) => figures[figure];
        internal bool Ready(int figure) => figures[figure]?.Ready==true;

        // Null when there is nothing to draw with. Everybody then stays a
        // complete suit. A fault in here must never end a session.
        internal static Throng Create(Expedition game)
        {
            if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null || !game.suit) return null;
            Throng crowd=null;
            try
            {
                crowd=new Throng(game);
                // Learn the field mesh even when the observer joined in cabin clothes.
                var source=game.suit;
                try
                {
                    if(game.Outfit!=Outfit.Field && game.Suits!=null)
                    {
                        source=Object.Instantiate(game.suit);
                        source.gameObject.SetActive(false);
                        game.Suits.Dress(source,Outfit.Field);
                    }
                    crowd.figures[People]=crowd.Suit(source);
                }
                finally { if(source!=game.suit) Object.Destroy(source.gameObject); }
                crowd.Bind();
                return crowd;
            }
            catch(Exception error)
            {
                Debug.LogError("No crowd. Everybody stays a complete suit. "+error);
                crowd?.Dispose();
                return null;
            }
        }

        Throng(Expedition game)
        {
            this.game=game;
            rest=game.Feet.SuitRest;
            ladders=new(Capacity,Allocator.Persistent);
            bodies=new(Capacity,Allocator.Persistent);
            bones=new(Capacity*2*Bones,Allocator.Persistent);
            rows=new(Capacity*4,Allocator.Persistent);
            draws=new(Capacity*3,Allocator.Persistent);
            starts=new(Buckets+1,Allocator.Persistent);
            frustum=new(6,Allocator.Persistent);
            tight=new(Levels,Allocator.Persistent);
            prominent=new(1,Allocator.Persistent);
            for(int i=0;i<Levels;i++) tight[i]=1;
            people=new(GraphicsBuffer.Target.Structured,rows.Length,16) {name="Crowd bodies"};
            joints=new(GraphicsBuffer.Target.Structured,bones.Length*2,16) {name="Crowd bones"};
            shown=new(GraphicsBuffer.Target.Structured,draws.Length,8) {name="Crowd draws"};
            mirrored=new(GraphicsBuffer.Target.Structured,Capacity,8) {name="Crowd in a dome"};
            Material Make(string shader,string keyword)
            {
                var m=new Material(Resources.Load<Shader>(shader)){name="Crowd "+keyword,hideFlags=HideFlags.HideAndDontSave};
                if(keyword!=null) m.EnableKeyword(keyword);
                if(m.HasProperty("_Kind") || shader=="BubbleGlass") m.SetMatrix("_Rest",Matrix4x4.identity);
                m.SetBuffer("_CrowdBodies",people);
                m.SetBuffer("_CrowdBones",joints);
                return m;
            }
            near=Make("SuitSurface","_CROWD");
            glove=Make("SuitSurface","_CROWD_HAND");
            loose=Make("SuitSurface","_CROWD_LOOSE");
            foreach(var m in new[]{near,loose})
            {
                m.SetTexture("_CrowdSkin",Resources.Load<Texture2D>("ManSkin"));
                m.SetTexture("_CrowdLashes",Resources.Load<Texture2D>("ManLashes"));
            }
            far=Make("SuitSurface","_CROWD_FAR");
            glass=Make("BubbleGlass","_CROWD");
            looseGlass=Make("BubbleGlass","_CROWD_LOOSE");
            hood=Make("HoodGlass","_CROWD");
            looseHood=Make("HoodGlass","_CROWD_LOOSE");
            card=Make("CrowdCard",null);
            for(int i=0;i<blocks.Length;i++) blocks[i]=new MaterialPropertyBlock();
            quad=new Mesh{name="Crowd card",hideFlags=HideFlags.HideAndDontSave};
            quad.SetVertices(new Vector3[]{new(-1,-1),new(1,-1),new(-1,1),new(1,1)});
            quad.SetTriangles(new[]{0,2,1,1,2,3},0);
            sky=new DomeSky();
        }

        // Crew colours, suit panels and a hood that disappears when lowered.
        const float Tab=1, Panel=2, Hood=-1;
        byte Paint(Material m,float part=0,bool face=false)
        {
            if(!m) return Paint(new(.2f,.2f,.2f,2),Vector4.zero);
            var color=m.HasProperty("_BaseColor")?m.GetColor("_BaseColor").linear:Color.grey;
            float smooth=m.HasProperty("_Smoothness")?m.GetFloat("_Smoothness"):.3f, metal=m.HasProperty("_Metallic")?m.GetFloat("_Metallic"):0;
            // Other shaders name no kind. A plain guess is enough at this range.
            // Glass and lenses keep only their gloss, and a lens its light.
            if(m.shader.name=="Heliopause/Pressure glass") (color,smooth,metal)=(new Color(.012f,.014f,.016f),.92f,0);
            int lens=m.name switch { "Driving lights"=>1, "Rear markers"=>2, _=>0 };
            // Negative values mark the four Man.shader layers on the head.
            if(face)
            {
                int layer=(int)m.GetFloat("_Layer");
                lens=-1-layer;
                if(layer==4) hair=color;
            }
            float kind=m.HasProperty("_Kind")?m.GetFloat("_Kind"):metal>.5f?3:smooth<.4f?1:2;
            return Paint(new Vector4(color.r,color.g,color.b,kind),new Vector4(smooth,metal,lens,part));
        }

        // Model parts can have individual materials with identical crowd shader inputs.
        byte Paint(Vector4 coat,Vector4 finish)
        {
            if(paints.TryGetValue((coat,finish),out byte at)) return at;
            int next=paints.Count+1; // slot zero is the helmet mirror
            if(next>=paint.Length) throw new InvalidOperationException("The crowd has run out of paints");
            at=(byte)next;
            paints.Add((coat,finish),at);
            paint[at]=coat;
            gloss[at]=finish;
            return at;
        }

        // The bone that a part of a suit hangs from, or -1.
        internal static int Bone(string part) => part switch
        {
            "Chest"=>SuitPose.Chest,"SuitHelmet" or "PilotHelmet" or BubbleHelmet.Ring=>SuitPose.Helmet, BubbleHelmet.Face=>SuitPose.Face,
            "LeftArm"=>SuitPose.Arm,"RightArm"=>SuitPose.Arm+1,"LeftForearm"=>SuitPose.Forearm,"RightForearm"=>SuitPose.Forearm+1,
            "LeftGlove"=>SuitPose.Glove,"RightGlove"=>SuitPose.Glove+1,"LeftLeg"=>SuitPose.Leg,"RightLeg"=>SuitPose.Leg+1,
            "LeftShin"=>SuitPose.Shin,"RightShin"=>SuitPose.Shin+1,"LeftBoot"=>SuitPose.Boot,"RightBoot"=>SuitPose.Boot+1,_=>-1
        };

        ThrongFigure Suit(Transform suit)
        {
            const byte mirror=0;
            paint[mirror]=new(.1f,.1f,.1f,7);
            var source=new List<(Mesh,Matrix4x4,byte,byte[],bool)>();
            var tabs=new Dictionary<string,byte>();
            foreach(var part in suit.GetComponentsInChildren<MeshRenderer>(true))
            {
                int bone=Bone(part.name);
                if(bone<0) continue;
                var layers=part.sharedMaterials;
                var used=new byte[layers.Length];
                bool dome=part.name=="SuitHelmet";
                for(int i=0;i<layers.Length;i++)
                {
                    // The same two layers that CrewSuit marks with a crew colour.
                    string name=layers[i]?layers[i].name:"";
                    bool tab=name=="Wool" && bone/2==SuitPose.Arm/2 || name=="Orange" && part.name==BubbleHelmet.Ring;
                    if(dome) used[i]=mirror;
                    else if(!tab) used[i]=Paint(layers[i],face:bone==SuitPose.Face);
                    else if(!tabs.TryGetValue(name,out used[i])) tabs[name]=used[i]=Paint(layers[i],Tab);
                }
                // A face has paints of its own. It hangs in the dome, whose glass knows its place.
                var known=Array.Find(layers,m=>m && m.HasProperty("_Rest"));
                if(!known) known=part.transform.parent.GetComponent<MeshRenderer>().sharedMaterial;
                if(part.name=="RightGlove") glovePaint=used;
                var pose=known.GetMatrix("_Rest");
                unrest[bone]=pose.inverse;
                var mesh=part.GetComponent<MeshFilter>().sharedMesh;
                if(bone==SuitPose.Face) mesh=SuitFace(pose);
                source.Add((mesh,pose,(byte)bone,used,dome));
            }
            Vector3 V(float x,float y,float z) => new(x,y,z);
            var limbs=new List<(int,Vector3,Vector3,int)>{(SuitPose.Chest,V(0,.85f,0),V(0,1.4f,0),9),(SuitPose.Helmet,V(0,1.38f,.01f),V(0,1.45f,.01f),1),
                (SuitPose.Helmet+128,V(0,1.43f,.012f),V(0,1.75f,.012f),6)};
            for(int k=0;k<2;k++)
            {
                Vector3 J(int bone) => SuitPose.Pivot(bone+k);
                limbs.Add((SuitPose.Arm+k,J(SuitPose.Arm),J(SuitPose.Forearm),4));
                limbs.Add((SuitPose.Forearm+k,J(SuitPose.Forearm),J(SuitPose.Glove),4));
                limbs.Add((SuitPose.Glove+k,J(SuitPose.Forearm),J(SuitPose.Glove),3));
                limbs.Add((SuitPose.Leg+k,J(SuitPose.Leg),J(SuitPose.Shin),5));
                limbs.Add((SuitPose.Shin+k,J(SuitPose.Shin),J(SuitPose.Boot),5));
                limbs.Add((SuitPose.Boot+k,J(SuitPose.Boot)+V(0,-.09f,-.1f),J(SuitPose.Boot)+V(0,-.09f,.2f),4));
            }
            return new ThrongFigure("Crowd suit",new(){FaceBone=SuitPose.Face,SeparateSuit=true,Whole=true,Targets=new[]{36000,7000,2200,-6},Limbs=limbs.ToArray()},source);
        }

        // Every outfit hangs on the joints of the field suit. The jacket comes with
        // the man's own head and hands. Keep the complete wearer visible until every
        // reduction is uploaded.
        internal bool ReadyToWalk(Outfit outfit)
        {
            int figure=Dressed(outfit);
            if(figure<=Bare) return Ready(People);
            if(!refused[figure] && game.Suits!=null)
            {
                refused[figure]=true;
                try
                {
                    var source=new List<(Mesh,Matrix4x4,byte,byte[],bool)>();
                    (int bone,int slot) window=(-1,-1);
                    foreach(var (part,mesh,coat,pose) in game.Suits.Rack(outfit))
                    {
                        int bone=Bone(part);
                        bool helmet=part=="SuitHelmet", soft=outfit==Outfit.Cabin, dome=helmet && !soft;
                        // Slot zero is the mirror. The other marks are those of CrewSuit.Mark.
                        bool face=bone==SuitPose.Face;
                        source.Add((face?SuitFace(pose):mesh,pose,(byte)bone,Array.ConvertAll(coat,m=>dome?(byte)0:Paint(m,
                            m && (m.name=="Wool" && bone/2==SuitPose.Arm/2 || m.name=="Orange" && part==BubbleHelmet.Ring)?Tab:
                            m && soft && m.name=="SuitShell" && (bone==SuitPose.Chest || bone/2==SuitPose.Arm/2)?Panel:
                            soft && helmet?Hood:0,face)),dome));
                        if(soft && helmet) window=(bone,Array.FindIndex(coat,m=>m && m.name=="Shield"));
                    }
                    if(outfit==Outfit.Clothes)
                        foreach(var (mesh,bone,coat) in PilotBody.Pieces(true))
                        {
                            source.Add((mesh,Matrix4x4.identity,(byte)bone,Array.ConvertAll(coat,m=>Paint(m,face:bone==SuitPose.Helmet)),false));
                            handsAndHead.Add(mesh);
                        }
                    figures[figure]=new ThrongFigure("Crowd "+Outfits.Of(outfit).Name,new(){FaceBone=outfit==Outfit.Clothes?SuitPose.Helmet:SuitPose.Face,Pane=window,Whole=true,Targets=new[]{36000,7000,2200,900}},source);
                    Bind();
                }
                catch(Exception error) { Debug.LogError($"Friends in the {Outfits.Of(outfit).Name} keep their complete figures. {error}"); }
            }
            return Ready(figure);
        }

        // The field, cabin and cold suits share the same rest pose.
        Mesh crowdFace;
        Mesh SuitFace(Matrix4x4 pose)
        {
            if(!crowdFace) crowdFace=ManModel.Get().CrowdFace(pose.inverse);
            return crowdFace;
        }

        readonly List<Mesh> handsAndHead=new();

        // The man without a suit, standing on the same bones.
        void Undress()
        {
            if(figures[Bare]!=null || refused[Bare]) return;
            refused[Bare]=true;
            try
            {
                var source=new List<(Mesh,Matrix4x4,byte,byte[],bool)>();
                foreach(var (mesh,bone,coats) in PilotBody.Pieces()) source.Add((mesh,Matrix4x4.identity,(byte)bone,Array.ConvertAll(coats,m=>Paint(m,face:bone==SuitPose.Helmet)),false));
                figures[Bare]=new ThrongFigure("Crowd without suits",new(){FaceBone=SuitPose.Helmet,Whole=true,Targets=new[]{5000,2400,900}},source);
                Bind();
            }
            catch(Exception error) { Debug.LogError($"Nobody in the crowd is seen without a suit. {error}"); }
        }

        // Rigid parts of another model, all seen from one frame.
        internal void Learn(int figure,IEnumerable<(Mesh mesh,Matrix4x4 place,int bone,Material[] layers)> parts,int[] targets,float cell)
        {
            if(figures[figure]!=null || refused[figure]) return;
            // Tried once. A machine the crowd cannot learn keeps its real model.
            refused[figure]=true;
            try
            {
                var source=new List<(Mesh,Matrix4x4,byte,byte[],bool)>();
                foreach(var (mesh,place,bone,layers) in parts)
                    source.Add((mesh,place,(byte)bone,Array.ConvertAll(layers,m=>Paint(m)),false));
                figures[figure]=new ThrongFigure("Crowd figure "+figure,new(){Targets=targets,Cell=cell},source);
                Bind();
            }
            catch(Exception error) { Debug.LogError($"Crowd figure {figure} stays as it is. {error}"); }
        }

        int Enter(int id,int figure)
        {
            if(places.TryGetValue(id,out int at)) return at;
            if(free.Count>0) at=free.Pop();
            else if(top<Capacity) at=top++;
            else return -1;
            places[id]=at;
            bodies[at]=new Body{Used=true,Fresh=true,Id=id,Figure=figure,Row=at*2*Bones,Level=Hidden,Last=Hidden,Share=1,
                Breath=Mathf.Repeat(id*.618f,1),Gait=new SuitGait{Length=.6f}};
            return at;
        }

        // Say where somebody is, once a frame. Drawn is false for a person who
        // is a complete suit right now. Their stride is kept up to date for the
        // moment they step back into the crowd.
        internal void Walk(int id,int peer,Vector3 feet,Quaternion facing,Vector3 velocity,float pitch,
            bool crouched,bool grounded,bool outside,bool drawn,float shut=1,Outfit outfit=Outfit.Field,
            Quaternion? floorFacing=null,CrewSuit previous=null)
        {
            int at=Enter(id,People);
            if(at<0) return;
            if(outfit==Outfit.None) Undress();
            ref var b=ref Ref(at);
            b.Figure=outfit==Outfit.None && !Ready(Bare)?People:Dressed(outfit);
            b.Person=true;
            b.At=feet;
            b.Turn=facing;
            b.FloorFacing=floorFacing??facing;
            if(drawn && previous!=null)
            {
                b.Gait=previous.Stride;
                b.Fresh=b.Posed=false;
            }
            b.Travel=math.rotate(math.conjugate(facing),velocity);
            b.Pitch=pitch;
            b.Crouched=crouched;
            b.Grounded=grounded || Mathf.Abs(b.Travel.y)<.45f;
            b.Outside=outside;
            b.Raised=(byte)Mathf.RoundToInt(255*(1-shut));
            b.Drawn=drawn;
            b.Climbing=b.Working=b.Standing=b.Rigged=false;
            b.Stamp=frame;
            b.Radius=1.15f;
            b.Middle=.9f;
            Color tab=((Color)CrewSuit.Tab(peer)).linear;
            b.Tint=new(tab.r,tab.g,tab.b,0);
        }

        bool working;
        internal void Hold(int peer,SuitPose.Grip grip)
        {
            if(!places.TryGetValue(peer,out int at)) return;
            ref var b=ref Ref(at);
            b.Grip=grip;
            working=b.Working=true;
            b.Radius=1.3f;
        }

        internal bool CanClimb => Takes && TakesHands && glovePaint!=null && Ready(People);

        internal void Climb(int peer,Rungway way,Vector3 feet,Quaternion turn)
        {
            if(!places.TryGetValue(peer,out int at)) return;
            ref var b=ref Ref(at);
            ladders[at]=SuitPose.Targets(way,feet);
            b.Turn=turn*way.Facing;
            working=b.Working=b.Climbing=true;
            b.Radius=1.3f;
        }

        // CrewHose and CrewTracks run before Draw. Advance workers once here
        // and submit their finished rows just like the rigs of nearby people.
        internal void Work(float dt)
        {
            if(!working) return;
            working=false;
            Tables();
            new Advance {
                workersOnly=true,bodies=bodies,ladders=ladders,bones=bones,rows=rows,frustum=frustum,tight=tight,reach=reachTable,
                rest=rest,dt=math.min(.15f,dt),frame=frame,lope=Legs.Lope(Orbit.GravityAt(game.Altitude))
            }.Schedule(top,16).Complete();
        }

        internal Pose Mount(int peer,CrewMount mount,CrewTracks tracks)
        {
            if(!places.TryGetValue(peer,out int at)) return default;
            var b=bodies[at];
            Vector3 World(float3 point) => b.At+math.rotate(b.Turn,point);
            Vector3 Joint(int k) => World(SuitPose.Point(bones[b.Row+k],k));
            Vector3 Sole(int k)
            {
                var boot=bones[b.Row+k];
                return World(SuitPose.Point(boot,k)-math.rotate(boot.Turn,new float3(0,.171f,0)));
            }
            var chest=bones[b.Row+SuitPose.Chest];
            if(b.Climbing)
            {
                var ladder=ladders[at];
                Give(0,ladder.A);
                Give(1,ladder.B);
                void Give(int k,SuitPose.HoldPoint point)
                {
                    bool left=k==0;
                    var group=hands[left?3:2]??=new Hands(glovePaint,left,true);
                    var glove=bones[b.Row+SuitPose.Glove+k];
                    var wrist=World(glove.Shift.xyz);
                    group.Add(new Hands.Entry { centre=wrist,palm=math.mul(b.Turn,glove.Turn),
                        fore=(wrist-Joint(SuitPose.Forearm+k)).normalized,bar=point.Bar,shut=point.Shut });
                }
            }
            else mount.Place(World(bones[b.Row+SuitPose.Glove+1].Shift.xyz),math.mul(b.Turn,b.Grip.Rotation),
                Joint(SuitPose.Chest),math.mul(b.Turn,chest.Turn));
            tracks?.Walker(b.At,Sole(SuitPose.Boot),Joint(SuitPose.Shin),Sole(SuitPose.Boot+1),
                Joint(SuitPose.Shin+1),math.rotate(b.Turn,new float3(0,0,1)),b.Crouched);
            return new Pose(Joint(SuitPose.Chest),math.mul(b.Turn,chest.Turn));
        }

        // Somebody whose joints a rig has worked out. Parts are in the order of the
        // bones, with the helmet itself for the ring as well. The gloves in Away are
        // put away for a hand at work. The stride is kept for the step back into the crowd.
        internal bool Rig(int peer,Transform body,Transform[] parts,uint away,in SuitGait stride,float swell,float shut,bool outside,Outfit outfit=Outfit.Field,bool kept=false)
        {
            if(!Takes || outfit==Outfit.None || !ReadyToWalk(outfit)) return false;
            int at=Enter(peer,People);
            if(at<0) return false;
            ref var b=ref Ref(at);
            b.Figure=Dressed(outfit);
            body.GetPositionAndRotation(out var place,out var turn);
            (b.At,b.Turn)=(place,turn);
            b.Gait=stride;
            kept&=!b.Fresh;
            b.Fresh=b.Posed=false;
            b.Drawn=b.Standing=b.Rigged=b.Person=true;
            b.Outside=outside;
            b.Raised=(byte)Mathf.RoundToInt(255*(1-Mathf.Clamp01(shut)));
            // The phase and effort that give this swell.
            (b.Breath,b.Effort)=(Mathf.Acos(1-Mathf.Clamp(swell,0,2))/(2*Mathf.PI),1);
            b.Stamp=frame;
            b.Radius=1.3f;
            b.Middle=.9f;
            Color tab=((Color)CrewSuit.Tab(peer)).linear;
            b.Tint=new(tab.r,tab.g,tab.b,0);
            // The joints lie in the frame of the body and are still in their row.
            if(kept) return true;
            var to=bones.AsSpan().Slice(b.Row,Bones);
            var frameOf=body.worldToLocalMatrix;
            for(int k=0;k<Bones;k++)
            {
                var m=frameOf*parts[k].localToWorldMatrix*unrest[k];
                if((away>>k&1)!=0) to[k]=new(){Turn=quaternion.identity,Shift=new(m.MultiplyPoint3x4(SuitPose.Pivot(k)),-1)};
                else to[k]=new(){Turn=Quaternion.LookRotation(m.GetColumn(2),m.GetColumn(1)),
                    Shift=new(m.m03,m.m13,m.m23,((Vector3)m.GetColumn(0)).magnitude-1)};
            }
            return true;
        }

        // Grips can be stretched and mirrored. Fingers on a rung blend two
        // joints. Neither fits the single uniform scale of a suit bone.
        byte[] glovePaint;
        readonly Hands[] hands=new Hands[4];
        internal bool TakesHands { get; set; } = true;

        internal bool Hand(Renderer part,bool left,Glove.Hand moving=null)
        {
            if(!TakesHands || !part || !part.enabled || !part.gameObject.activeInHierarchy || glovePaint==null) return false;
            int index=(moving==null?0:2)+(left?1:0);
            var group=hands[index]??=new Hands(glovePaint,left,moving!=null);
            group.Add(new Hands.Entry { centre=part.transform.position,part=part,moving=moving });
            return true;
        }

        sealed class Hands : IDisposable
        {
            readonly Mesh mesh;
            readonly Matrix4x4[] bind;
            readonly MaterialPropertyBlock block=new();
            readonly int stride, triangles;
            Vector4[] data;
            GraphicsBuffer buffer;
            // Unity culls a RenderMeshPrimitives call as one box in each
            // cascade. Keep nearby gloves together, even outside the view
            // where a shadow can still reach it.
            readonly bool left;
            internal struct Entry : IComparable<Entry>
            {
                internal Vector3Int cell;
                internal Vector3 centre;
                internal Renderer part;
                internal Glove.Hand moving;
                internal Quaternion palm;
                internal Vector3 fore;
                internal bool bar;
                internal float shut;
                public int CompareTo(Entry other)
                {
                    int x=cell.x.CompareTo(other.cell.x);
                    if(x!=0) return x;
                    int z=cell.z.CompareTo(other.cell.z);
                    return z!=0?z:cell.y.CompareTo(other.cell.y);
                }
            }
            Entry[] entries=new Entry[16];
            int count;

            internal Hands(byte[] paints,bool left,bool moving)
            {
                this.left=left;
                mesh=Glove.Crowd(paints,moving,left);
                triangles=(int)mesh.GetIndexCount(0)/3;
                if(moving) bind=Glove.Skin(left).bindposes;
                stride=moving?3*bind.Length:6;
                data=new Vector4[stride*16];
                block.SetInteger("_HandStride",stride);
            }

            void Write(int at,Matrix4x4 m)
            {
                for(int i=0;i<3;i++) data[at+i]=m.GetRow(i);
            }

            internal void Add(Entry entry)
            {
                if(count==entries.Length)
                {
                    Array.Resize(ref entries,count*2);
                    Array.Resize(ref data,data.Length*2);
                }
                entry.cell=Vector3Int.FloorToInt(entry.centre/6);
                entries[count++]=entry;
            }

            void Pose(int at,in Entry entry)
            {
                var part=entry.part;
                var moving=entry.moving;
                if(part==null)
                {
                    Glove.Rows(data,at,left,entry.centre,entry.palm,entry.fore,entry.bar,entry.shut);
                    return;
                }
                if(moving==null)
                {
                    Write(at,part.localToWorldMatrix);
                    Write(at+3,part.worldToLocalMatrix.transpose);
                }
                else for(int i=0;i<bind.Length;i++)
                    Write(at+3*i,moving.parts[i].localToWorldMatrix*bind[i]);
            }

            internal void Submit(Throng crowd)
            {
                if(count==0) return;
                if(buffer==null || buffer.count<data.Length)
                {
                    buffer?.Dispose();
                    buffer=new GraphicsBuffer(GraphicsBuffer.Target.Structured,data.Length,16);
                    block.SetBuffer("_HandRows",buffer);
                }
                Array.Sort(entries,0,count);
                for(int i=0;i<count;i++) Pose(i*stride,entries[i]);
                buffer.SetData(data,0,0,count*stride);
                var render=new RenderParams(crowd.glove) {
                    matProps=block,shadowCastingMode=ShadowCastingMode.On,
                    receiveShadows=true,lightProbeUsage=LightProbeUsage.Off,layer=FloraField.Scenery };
                for(int first=0,end;first<count;first=end)
                {
                    var box=new Bounds(entries[first].centre,Vector3.zero);
                    end=first+1;
                    while(end<count && entries[end].cell==entries[first].cell)
                        box.Encapsulate(entries[end++].centre);
                    box.Expand(1);
                    render.worldBounds=box;
                    block.SetInteger("_HandStart",first*stride);
                    Graphics.RenderMeshPrimitives(render,mesh,0,end-first);
                    crowd.Submitted++;
                }
                Array.Clear(entries,0,count);
                crowd.Triangles+=(long)triangles*count;
                count=0;
            }

            public void Dispose()
            {
                buffer?.Dispose();
                Object.Destroy(mesh);
            }
        }

        // Tests draw every rig as a complete suit again.
        internal bool Takes { get; set; } = true;

        // A thing whose joints the caller works out. Fill in the bones returned.
        internal Span<SuitPose.Bone> Stand(int id,int figure,int peer,Vector3 at,Quaternion turn,float radius,float middle)
        {
            int slot=Enter(id,figure);
            if(slot<0) return default;
            ref var b=ref Ref(slot);
            b.Figure=figure;
            b.At=at;
            b.Turn=turn;
            b.Drawn=b.Standing=b.Outside=true;
            b.Person=Human(figure);
            b.Stamp=frame;
            b.Radius=radius;
            b.Middle=middle;
            Color tab=((Color)CrewSuit.Tab(peer)).linear;
            b.Tint=new(tab.r,tab.g,tab.b,0);
            return bones.AsSpan().Slice(b.Row,Bones);
        }

        // Everything but people, learnt from the models the game has loaded.
        TrikeModel sample;
        Transform bench;
        internal void Learn(Expedition game)
        {
            if(!Ready(People)) return;
            if(figures[Trikes]==null && !refused[Trikes])
            {
                bench=new GameObject("Crowd bench").transform;
                bench.gameObject.SetActive(false);
                sample=new TrikeModel(bench);
                // A rider at rest, hands on the bars. Limbs are read off once.
                if(game.pilot)
                {
                    var rider=new TrikeRider(game.pilot,sample,1);
                    rider.Show(sample.Fork);
                    Read(sample.Body.Find("Trike rider"),sample.Root,riding);
                    Object.DestroyImmediate(sample.Body.Find("Trike rider").gameObject);
                }
                var parts=new List<(Mesh,Matrix4x4,int,Material[])>();
                foreach(var part in sample.Root.GetComponentsInChildren<Renderer>(true))
                {
                    var mesh=part is SkinnedMeshRenderer skin?skin.sharedMesh:part.TryGetComponent<MeshFilter>(out var filter)?filter.sharedMesh:null;
                    // The moving lines are wires. They change shape every frame.
                    if(!mesh || part.name.EndsWith("lines",StringComparison.Ordinal)) continue;
                    int bone=0;
                    for(var t=part.transform;t!=sample.Root && bone==0;t=t.parent)
                        bone=t.name switch { "Front wheel"=>2,"Port motor"=>3,"Starboard motor"=>4,"Steering head"=>1,_=>0 };
                    parts.Add((mesh,sample.Root.worldToLocalMatrix*part.transform.localToWorldMatrix,bone,part.sharedMaterials));
                }
                float3 In(Transform t) => sample.Root.InverseTransformPoint(t.position);
                steering=In(sample.Fork);
                wheels[0]=In(sample.Fork.Find("Fork foot/Front wheel"));
                wheels[1]=In(sample.Body.Find("Port arm/Port motor"));
                wheels[2]=In(sample.Body.Find("Starboard arm/Starboard motor"));
                Learn(Trikes,parts,new[]{26000,6000,1300,260},0);
            }
            // The sample gave its meshes to the figure and has no other use.
            if(sample!=null && figures[Trikes]?.Settled!=false)
            {
                sample.Dispose();
                sample=null;
                Object.Destroy(bench.gameObject);
            }
            if(game.Model && Ready(Trikes)) LearnVessel(game.Model);
        }

        internal void LearnVessel(KestrelModel model)
        {
            int figure=Vessel(model.Type);
            // Its paints are not its own while the hull is being surveyed.
            if(figures[figure]!=null || refused[figure] || game.damage.Surveying || game.Hulls?.Type==model.Type) return;
            var parts=new List<(Mesh,Matrix4x4,int,Material[])>();
            foreach(var part in model.Parts)
            {
                if(model.Type.Skin.Within(part) || part.Path.StartsWith("Kestrel/Interior",StringComparison.Ordinal) ||
                    part.Path.StartsWith("Kestrel/Engineering/",StringComparison.Ordinal)) continue;
                parts.Add((part.Mesh,model.Rest(part),part.Path.StartsWith("Kestrel/Gear",StringComparison.Ordinal) || model.Rig?.Leg(part.Parent)==true?1:0,new[]{part.Renderer.sharedMaterial}));
            }
            Learn(figure,parts,new[]{60000,14000,3600,1100},.035f);
        }

        // Turn and shift of each limb of a posed suit, seen from a frame.
        static void Read(Transform body,Transform frame,SuitPose.Bone[] to)
        {
            var back=Quaternion.Inverse(frame.rotation);
            void Set(int bone,Transform t)
            {
                var turn=back*t.rotation;
                to[bone]=new(){Turn=turn,Shift=new((float3)(Vector3)frame.InverseTransformPoint(t.position)-math.rotate(turn,SuitPose.Pivot(bone)),0)};
            }
            var suit=body.Find("Suit");
            var spine=suit.Find("Spine");
            Set(SuitPose.Chest,spine);
            to[SuitPose.Face]=to[SuitPose.Helmet]=to[SuitPose.Chest];
            for(int k=0;k<2;k++)
            {
                string hand=k==0?"Left":"Right";
                var arm=spine.Find(hand+"Arm pivot");
                var elbow=arm.Find(hand+"Forearm pivot");
                var leg=suit.Find(hand+"Leg pivot");
                var knee=leg.Find(hand+"Shin pivot");
                Set(SuitPose.Arm+k,arm);
                Set(SuitPose.Forearm+k,elbow);
                Set(SuitPose.Glove+k,elbow.Find(hand+"Glove pivot"));
                Set(SuitPose.Leg+k,leg);
                Set(SuitPose.Shin+k,knee);
                Set(SuitPose.Boot+k,knee.Find(hand+"Boot pivot"));
            }
        }
        readonly SuitPose.Bone[] riding=new SuitPose.Bone[Bones];
        readonly float3[] wheels=new float3[3];
        float3 steering;

        // Degrees of steering and of rolling. The rider is a person in the
        // crowd who happens to sit.
        const int Second=1<<20;
        internal void Trike(int peer,Transform root,float steer,float roll,bool ridden,bool powered,bool headlamp,Outfit outfit=Outfit.Field,float shut=1)
        {
            var bones=Stand(peer+Second,Trikes,peer,root.position,root.rotation,1.5f,.6f);
            if(bones.IsEmpty) return;
            Ref(places[peer+Second]).Lamps=(powered && headlamp?1u:0) | (powered?2u:0);
            static SuitPose.Bone About(quaternion turn,float3 pivot) => new(){Turn=turn,Shift=new(pivot-math.rotate(turn,pivot),0)};
            var fork=About(quaternion.RotateY(math.radians(steer)),steering);
            var spin=quaternion.RotateX(math.radians(roll%360));
            bones[0]=About(quaternion.identity,0);
            bones[1]=fork;
            bones[2]=new(){Turn=math.mul(fork.Turn,spin),
                Shift=new(math.rotate(fork.Turn,wheels[0]-math.rotate(spin,wheels[0]))+fork.Shift.xyz,0)};
            bones[3]=About(spin,wheels[1]);
            bones[4]=About(spin,wheels[2]);
            if(!ridden) return;
            int rider=outfit!=Outfit.None && ReadyToWalk(outfit)?Dressed(outfit):People;
            var sits=Stand(peer+2*Second,rider,peer,root.position,root.rotation,1.2f,1.1f);
            if(sits.IsEmpty) return;
            riding.CopyTo(sits);
            Ref(places[peer+2*Second]).Raised=(byte)Mathf.RoundToInt(255*(1-shut));
        }

        internal void Vessel(int peer,int figure,Vector3 position,Quaternion rotation,bool gear)
        {
            var bones=Stand(peer+3*Second,figure,peer,position,rotation,15,1);
            if(bones.IsEmpty) return;
            bones[0]=new(){Turn=quaternion.identity};
            // Folded legs lie inside the hull.
            bones[1]=new(){Turn=quaternion.identity,Shift=new(0,gear?0:1.1f,0,0)};
        }

        internal bool Gait(int id,out SuitGait gait)
        {
            gait=default;
            if(!places.TryGetValue(id,out int at) || bodies[at].Fresh) return false;
            gait=bodies[at].Gait;
            return true;
        }

        ref Body Ref(int at) => ref bodies.AsSpan()[at];

        // Choose levels, move the strides on and solve the poses that are due.
        [BurstCompile(FloatMode=FloatMode.Fast)]
        struct Advance : IJobParallelFor
        {
            // Everybody writes only their own rows.
            internal NativeArray<Body> bodies;
            [ReadOnly] internal NativeArray<SuitPose.Ladder> ladders;
            [NativeDisableParallelForRestriction] internal NativeArray<SuitPose.Bone> bones;
            [NativeDisableParallelForRestriction] internal NativeArray<float4> rows;
            [ReadOnly] internal NativeArray<float4> frustum;
            [ReadOnly] internal NativeArray<float> tight, reach;
            internal float3 eye, sun, rest;
            internal float dt, focus, shade, lope;
            internal float wet;
            internal int frame, forced, bare;
            internal float suitFocus;
            internal bool workersOnly;
            internal int ready; // bit per figure

            int Choose(int figure,float size,int old)
            {
                int level=0;
                for(;level<5;level++)
                {
                    float edge=reach[figure*5+level]*tight[level];
                    if(edge<=0) break;
                    // A little slack each way, so nobody flickers on a boundary.
                    if(size>edge*(old<=level?Retain:EnterFine)) break;
                }
                return level;
            }

            public void Execute(int i)
            {
                var b=bodies[i];
                if(!b.Used) return;
                if(workersOnly)
                {
                    if(!b.Working || b.Stamp!=frame) return;
                    // Draw advances the frame counter after Work. A walker
                    // taking a tool can still have a prediction due next frame.
                    b.Posed=false;
                    b.Flip=0;
                    Stride(ref b,!b.Climbing,0);
                    if(b.Climbing)
                    {
                        float breath=(.5f-.5f*math.cos(2*math.PI*b.Breath))*math.lerp(1,2,b.Effort);
                        SuitPose.Climb(ladders[i],SuitGait.Nod(b.Gait.Look),rest,breath,bones,b.Row);
                    }
                    else SuitPose.Hold(b.Gait,ref b.Grip,bones,b.Row);
                    b.Standing=true;
                    b.Working=false;
                    bodies[i]=b;
                    return;
                }
                var middle=b.At+math.rotate(b.Turn,new float3(0,b.Middle,0));
                var delta=middle-eye;
                b.Near=math.length(delta);
                // A shadow reaches the picture from outside it.
                bool seen=true, cast=b.Near<shade+b.Radius;
                float fall=math.min(12,2*b.Radius/math.max(.15f,math.abs(sun.y)));
                for(int k=0;k<6;k++)
                {
                    float d=math.dot(frustum[k].xyz,middle)+frustum[k].w;
                    seen&=d>-b.Radius;
                    cast&=d>-b.Radius || math.dot(frustum[k].xyz,middle+sun*fall)+frustum[k].w>-b.Radius;
                }
                bool can=b.Drawn && (ready>>b.Figure&1)!=0;
                seen&=can;
                cast&=can;
                float size=(b.Person && b.Figure!=bare?suitFocus:focus)/math.max(.3f,b.Near-(b.Person?0:b.Radius*.7f));
                int level=forced>=0?forced:Choose(b.Figure,size,b.Level==Hidden?9:b.Level);
                if(!seen || !b.Seen || b.Level==Hidden) { b.Level=(byte)level; b.Share=1; }
                else if(level!=b.Level && b.Share>=1) { b.Last=b.Level; b.Level=(byte)level; b.Share=0; }
                b.Share=math.min(1,b.Share+dt/Change);
                b.Seen=seen;
                // A shadow has no use for a finer shape than its map can hold.
                b.Shade=(byte)(cast?!b.Person?math.min(level+1,3):b.Near<5?math.max(level,1):b.Near<16?2:b.Near<42?3:4:Hidden);

                if(!b.Standing) Stride(ref b,seen || cast || b.Near<40,level);
                else { b.Blend=1; b.Flip=1; }

                // Flat is shown at Next. The pose before it lies in the other half.
                int next=b.Row+(b.Flip==0?Bones:0), last=b.Row+(b.Flip==0?0:Bones);
                if(b.Standing) next=last=b.Row;
                float swell=(.5f-.5f*math.cos(2*math.PI*b.Breath))*math.lerp(1,2,b.Effort);
                uint worn=(b.Person?1u<<31:0) | (b.Outside?1u<<24:0) | b.Lamps<<26 | (uint)b.Raised<<16 | (uint)(b.Outside?255*wet+.5f:0)<<8 | (uint)(255*math.saturate(swell*.5f)+.5f);
                // As in SuitSkin, only the field suit needs room for a neck ring.
                if(b.Figure==People) worn|=1u<<25;
                // The cloth of all the others is modelled with folds of its own.
                else if(b.Figure>bare) worn|=1u<<28;
                rows[4*i]=new float4(b.At,0);
                rows[4*i+1]=b.Turn.value;
                rows[4*i+2]=new float4(math.asfloat(worn),2*last,2*next,b.Blend);
                rows[4*i+3]=b.Tint;
                bodies[i]=b;
            }

            void Stride(ref Body b,bool wanted,int level)
            {
                bool fresh=b.Fresh;
                float carries=b.Outside?lope:1;
                b.Gait.Step(b.Travel,b.FloorFacing,b.Grounded,b.Crouched,b.Pitch,carries,fresh,dt);
                b.Effort=math.lerp(b.Effort,math.saturate(math.length(b.Travel)/5.2f),1-math.exp(-dt/20));
                b.Breath=math.frac(b.Breath+dt*math.lerp(13,38,b.Effort)/60);
                b.Fresh=false;
                if(!wanted) { b.Posed=false; return; }
                int span=level<2 || b.Gait.Turning?1:level==2?2:level==3?3:5;
                float breath=(.5f-.5f*math.cos(2*math.PI*b.Breath))*math.lerp(1,2,b.Effort);
                if(b.Posed && b.Span==span && frame<b.Due) { b.Blend=1-(b.Due-frame)/(float)b.Span; return; }
                bool still=b.Posed && b.Span==span;
                b.Flip^=1;
                int next=b.Row+(b.Flip==0?Bones:0);
                int last=b.Row+(b.Flip==0?0:Bones);
                if(span==1) { SuitPose.Solve(b.Gait,b.Slope,rest,breath,bones,next,b.Figure!=bare); b.Blend=1; }
                else
                {
                    // Solve for the moment this pose will be reached, so the
                    // feet stay with the ground they stand on.
                    if(!still) SuitPose.Solve(b.Gait,b.Slope,rest,breath,bones,last,b.Figure!=bare);
                    var ahead=b.Gait;
                    ahead.Step(b.Travel,b.FloorFacing,b.Grounded,b.Crouched,b.Pitch,carries,false,dt*span);
                    SuitPose.Solve(ahead,b.Slope,rest,breath,bones,next,b.Figure!=bare);
                    b.Blend=0;
                }
                b.Span=span;
                b.Due=frame+span;
                b.Posed=true;
            }
        }

        // Sort everybody into draws: figure, level, and whether they are
        // settled, changing or only a shadow.
        [BurstCompile]
        struct Deal : IJob
        {
            [ReadOnly] internal NativeArray<Body> bodies;
            internal NativeArray<float2> draws;
            internal NativeArray<int> starts;
            internal NativeArray<float> tight;
            [ReadOnly] internal NativeArray<float> room;
            internal NativeArray<int> prominent;
            internal int top, cold;

            public void Execute()
            {
                int buckets=starts.Length-1;
                Span<int> count=stackalloc int[buckets];
                count.Clear();
                for(int i=0;i<top;i++) Visit(i,count,false);
                // Whose dome is large enough to look into?
                prominent[0]=-1;
                float best=60;
                for(int i=0;i<top;i++)
                    if(bodies[i].Used && bodies[i].Seen && (bodies[i].Figure==People || bodies[i].Figure==cold) && bodies[i].Near<best) { best=bodies[i].Near; prominent[0]=i; }
                int sum=0;
                for(int k=0;k<buckets;k++) { starts[k]=sum; sum+=count[k]; count[k]=starts[k]; }
                starts[buckets]=sum;
                for(int i=0;i<top;i++) Visit(i,count,true);
                // Too many at one level: bring its edge closer, a little a frame.
                // Count everybody, whatever they wear.
                Span<int> people=stackalloc int[Levels];
                people.Clear();
                for(int i=0;i<top;i++)
                {
                    var b=bodies[i];
                    if(!b.Used || !b.Seen || !b.Person) continue;
                    people[b.Level]++;
                    if(b.Share<1 && b.Last!=Hidden) people[b.Last]++;
                }
                for(int l=0;l<Levels;l++)
                {
                    float crowd=people[l];
                    tight[l]=math.clamp(tight[l]*(crowd>room[l]?1.02f:crowd<room[l]*.8f?.99f:1),1,6);
                }
            }

            void Visit(int i,Span<int> at,bool write)
            {
                var b=bodies[i];
                if(!b.Used) return;
                if(b.Seen)
                {
                    if(b.Share>=1 || b.Last==Hidden) Put(i,b.Figure,b.Level,0,1,at,write);
                    else
                    {
                        Put(i,b.Figure,b.Level,1,b.Share,at,write);
                        Put(i,b.Figure,b.Last,1,b.Share-1,at,write);
                    }
                }
                if(b.Shade!=Hidden) Put(i,b.Figure,b.Shade,2,1,at,write);
            }

            void Put(int i,int figure,int level,int kind,float share,Span<int> at,bool write)
            {
                int k=Bucket(figure,level,kind);
                if(write && at[k]<draws.Length) draws[at[k]]=new float2(i,share);
                at[k]++;
            }
        }

        NativeArray<float> reachTable, roomTable;

        void Tables()
        {
            if(!reachTable.IsCreated)
            {
                reachTable=new(Figures*5,Allocator.Persistent);
                for(int f=0;f<Figures;f++) for(int l=0;l<5;l++) reachTable[f*5+l]=Reach[f>Bare?People:f==Bare?3:math.min(f,Trikes+1)][l];
                roomTable=new(Room,Allocator.Persistent);
            }
        }

        // After everyone has said where they are.
        internal void Draw(Camera eyes,float dt)
        {
            int ready=0;
            for(int f=0;f<Figures;f++)
            {
                if(figures[f]==null || figures[f].Ready) { if(figures[f]!=null) ready|=1<<f; continue; }
                try { if(figures[f].Tick()) ready|=1<<f; }
                catch(Exception error)
                {
                    Debug.LogError($"{figures[f].Name} cannot be drawn. {error}");
                    figures[f]=null;
                }
            }
            if(crowdFace && figures[People]?.Settled!=false && figures[Cabin]?.Settled!=false && figures[Cold]?.Settled!=false) { Object.Destroy(crowdFace); crowdFace=null; }
            if(handsAndHead.Count>0 && figures[Clothes]?.Settled!=false)
            {
                foreach(var mesh in handsAndHead) Object.Destroy(mesh);
                handsAndHead.Clear();
            }
            Forget();
            frame++;
            if(places.Count==0) { Submitted=0; Triangles=0; return; }
            Tables();
            Slopes(eyes.transform.position);
            GeometryUtility.CalculateFrustumPlanes(eyes,planes);
            for(int i=0;i<6;i++) frustum[i]=new float4(planes[i].normal,planes[i].distance);
            var pipeline=UnityEngine.Rendering.Universal.UniversalRenderPipeline.asset;
            float shade=pipeline?pipeline.shadowDistance:0;
            Shader.SetGlobalFloat("_CrowdSnow",Mathf.Clamp01(game.weather.Snow?.Suit ?? 0));
            var job=new Advance
            {
                bodies=bodies,ladders=ladders,bones=bones,rows=rows,
                frustum=frustum,tight=tight,reach=reachTable,eye=eyes.transform.position,rest=rest,dt=dt,shade=shade,
                sun=RenderSettings.sun?(float3)RenderSettings.sun.transform.forward:new float3(0,-1,0),
                lope=Legs.Lope(Orbit.GravityAt(game.Altitude)),suitFocus=Focus(eyes),focus=eyes.pixelHeight/(2*math.tan(math.radians(eyes.fieldOfView)*.5f))*QualitySettings.lodBias,
                wet=game.Visor.Wetness,frame=frame,forced=Forced,bare=Bare,ready=ready
            }.Schedule(top,32);
            new Deal{bodies=bodies,draws=draws,starts=starts,tight=tight,room=roomTable,prominent=prominent,top=top,cold=Cold}.Schedule(job).Complete();
            people.SetData(rows,0,0,top*4);
            joints.SetData(bones.Reinterpret<float4>(32),0,0,top*4*Bones);
            int total=math.min(starts[Buckets],draws.Length);
            if(total>0) shown.SetData(draws,0,0,total);
            Submit(eyes);
            foreach(var group in hands) group?.Submit(this);
            sky.Tick();
        }

        // The shader poses each person around their own root. Give Unity the
        // extent of this group so distant walkers can miss near cascades.
        Bounds SuitShadows(int first,int count)
        {
            Vector3 Root(int index) => rows[4*(int)draws[index].x].xyz;
            var box=new Bounds(Root(first),Vector3.zero);
            for(int i=1;i<count;i++) box.Encapsulate(Root(first+i));
            // Three metres each way for outstretched limbs and seated rigs.
            box.Expand(6);
            return box;
        }

        void Submit(Camera eyes)
        {
            Submitted=0;
            Triangles=0;
            for(int f=0;f<Figures;f++)
            {
                if(!Ready(f)) continue;
                for(int l=0;l<Levels;l++)
                for(int kind=0;kind<Kinds;kind++)
                {
                    int k=Bucket(f,l,kind), first=starts[k], n=starts[k+1]-first;
                    if(n<=0) continue;
                    bool flat=f==People && l==Card;
                    var level=flat?null:figures[f].Levels[math.min(l,figures[f].Levels.Length-1)];
                    var mesh=flat?quad:level.Mesh;
                    bool close=Human(f) && l<2;
                    var block=blocks[k];
                    block.SetInteger("_CrowdFirst",first);
                    block.SetBuffer("_CrowdDraws",shown);
                    var render=new RenderParams(flat?card:!close?far:kind==1?loose:near)
                    {
                        worldBounds=(f==People || f>=Bare) && kind==2 ? SuitShadows(first,n) : new Bounds(eyes.transform.position,Vector3.one*4000),matProps=block,
                        shadowCastingMode=kind==2?ShadowCastingMode.ShadowsOnly:ShadowCastingMode.Off,receiveShadows=true,
                        lightProbeUsage=LightProbeUsage.Off,layer=FloraField.Scenery
                    };
                    Graphics.RenderMeshPrimitives(render,mesh,0,n);
                    Submitted++;
                    Triangles+=(long)n*(flat?2:level.Triangles);
                    if(flat || mesh.subMeshCount<2) continue;
                    // Sun falls through the window of a hood.
                    if(f==Cabin && kind==2) continue;
                    render.material=f==Cabin?kind==1?looseHood:hood:kind==1?looseGlass:glass;
                    Graphics.RenderMeshPrimitives(render,mesh,1,n);
                    Submitted++;
                }
            }
        }

        // The helmet of the closest person in the picture.
        internal bool Nearest(out Vector3 eye)
        {
            int at=prominent[0];
            eye=default;
            if(at<0 || at>=top || !bodies[at].Used) return false;
            eye=bodies[at].At+math.rotate(bodies[at].Turn,new float3(0,1.585f,.014f));
            return true;
        }

        // Tests hold everybody at one level.
        internal int Forced { get; set; } = -1;

        // The crowd as one helmet sees it. Coarse shapes are enough there.
        internal void Reflect(Camera lens)
        {
            if(places.Count==0 || !Ready(People)) return;
            GeometryUtility.CalculateFrustumPlanes(lens,planes);
            var from=lens.transform.position;
            var list=new NativeArray<float2>(128,Allocator.Temp);
            for(int pass=0,n=0,first=0;pass<2;pass++,first=n)
            {
                for(int i=0;i<top && n<list.Length;i++)
                {
                    ref var b=ref Ref(i);
                    if(!b.Used || !b.Drawn || b.Figure!=People || !b.Posed && !b.Rigged) continue;
                    var middle=(Vector3)b.At+Vector3.up*.9f;
                    float square=(middle-from).sqrMagnitude;
                    // Nobody sees their own suit from the inside.
                    if(square<1 || square>40*40 || square<8*8!=(pass==0) ||
                        !GeometryUtility.TestPlanesAABB(planes,new Bounds(middle,Vector3.one*2.3f))) continue;
                    list[n++]=new float2(i,1);
                }
                if(n==first) continue;
                mirrored.SetData(list,first,first,n-first);
                var block=blocks[Buckets+pass];
                block.SetInteger("_CrowdFirst",first);
                block.SetBuffer("_CrowdDraws",mirrored);
                var render=new RenderParams(far) {
                    worldBounds=new Bounds(from,Vector3.one*200),matProps=block,camera=lens,layer=0,
                    shadowCastingMode=ShadowCastingMode.On,receiveShadows=true,lightProbeUsage=LightProbeUsage.Off };
                Graphics.RenderMeshPrimitives(render,figures[People].Levels[pass==0?3:4].Mesh,0,n-first);
            }
            list.Dispose();
        }

        // Feet already come at the height of the ground. Only its tilt is
        // missing, and only somebody close shows it. A few are felt out a frame.
        void Slopes(Vector3 eye)
        {
            for(int tried=0,cast=0;tried<top && cast<16;tried++)
            {
                probe=(probe+1)%top;
                ref var b=ref Ref(probe);
                if(!b.Used || b.Standing && !b.Posed || math.distancesq(b.At,eye)>30*30) continue;
                cast++;
                Vector3 up=math.rotate(b.Turn,new float3(0,1,0));
                if(!Physics.Raycast((Vector3)b.At+up*.4f,-up,out var hit,.8f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) continue;
                var n=math.rotate(math.conjugate(b.Turn),hit.normal);
                if(n.y>.72f) b.Slope=math.lerp(b.Slope,new float2(-n.x,-n.z)/n.y,.5f);
            }
        }

        void Forget()
        {
            if(places.Count==0) return;
            for(int i=0;i<top;i++)
            {
                ref var b=ref Ref(i);
                if(!b.Used || b.Stamp==frame) continue;
                places.Remove(b.Id);
                b.Used=false;
                free.Push(i);
            }
        }

        void Bind()
        {
            foreach(var m in new[]{near,loose,far,glove})
            {
                if(m!=far) m.SetVector("_CrowdHair",hair);
                m.SetVectorArray("_CrowdPaint",paint);
                m.SetVectorArray("_CrowdGloss",gloss);
            }
        }

        public void Dispose()
        {
            sky.Dispose();
            sample?.Dispose();
            if(bench) Object.Destroy(bench.gameObject);
            foreach(var figure in figures) figure?.Dispose();
            if(crowdFace) Object.Destroy(crowdFace);
            foreach(var mesh in handsAndHead) Object.Destroy(mesh);
            foreach(var group in hands) group?.Dispose();
            foreach(var m in new[]{near,loose,far,glove,glass,looseGlass,hood,looseHood,card}) Object.Destroy(m);
            Object.Destroy(quad);
            foreach(var b in new[]{people,joints,shown,mirrored}) b.Dispose();
            bodies.Dispose(); ladders.Dispose(); bones.Dispose(); rows.Dispose(); draws.Dispose(); starts.Dispose(); frustum.Dispose(); tight.Dispose(); prominent.Dispose();
            if(reachTable.IsCreated) { reachTable.Dispose(); roomTable.Dispose(); }
        }

        // The sky and the land that every small dome reflects. Weather moves
        // slowly, so one side is redrawn every few frames.
        sealed class DomeSky : IDisposable
        {
            const int Size=128;
            readonly RenderTexture cube;
            readonly Material fill;
            readonly CommandBuffer commands=new(){name="Crowd sky"};
            int side, wait;
            bool whole;

            internal DomeSky()
            {
                fill=new Material(Resources.Load<Shader>("CrowdSky")){hideFlags=HideFlags.HideAndDontSave};
                cube=new RenderTexture(Size,Size,0,RenderTextureFormat.RGB111110Float,RenderTextureReadWrite.Linear)
                {
                    name="Crowd sky",dimension=TextureDimension.Cube,useMipMap=true,autoGenerateMips=false,
                    filterMode=FilterMode.Trilinear,hideFlags=HideFlags.HideAndDontSave
                };
                cube.Create();
                Shader.SetGlobalTexture("_DomeSky",cube);
                Shader.SetGlobalFloat("_DomeSkyTexels",Size*2/Mathf.PI);
            }

            internal void Tick()
            {
                if(whole && ++wait<4) return;
                wait=0;
                commands.Clear();
                // A new picture seeps in, so no dome is seen to change.
                commands.SetGlobalFloat("_Share",whole?.4f:1);
                do
                {
                    commands.SetRenderTarget(cube,0,(CubemapFace)side);
                    commands.SetGlobalInteger("_Side",side);
                    commands.DrawProcedural(Matrix4x4.identity,fill,0,MeshTopology.Triangles,3);
                    side=(side+1)%6;
                }
                while(!whole && side!=0);
                if(side==0) commands.GenerateMips(cube);
                whole=true;
                Graphics.ExecuteCommandBuffer(commands);
            }

            public void Dispose()
            {
                commands.Release();
                cube.Release();
                Object.Destroy(cube);
                Object.Destroy(fill);
            }
        }
    }
}
