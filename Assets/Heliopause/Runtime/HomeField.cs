using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using static UnityEngine.Mathf;
using Object=UnityEngine.Object;
using Part=Heliopause.HomeParts.Part;

namespace Heliopause
{
    // The one public question about homes. Trees, rock and digging ask it.
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public static partial class Homes
    {
        internal static HomeLedger Ledger;
        // Raised over every new floor, so that the plants under it go at once
        // and nothing else has to grow again.
        internal static event Action<int,double,double,float> Cleared;
        internal static void Clear(int world,double east,double north,float radius) => Cleared?.Invoke(world,east,north,radius);

        internal static void Clear(HomeSite site,ushort key)
        {
            site.Plan(HomeShape.Centre(key),out double e,out double n);
            // Include the far corner of a rotated floor and its shrub margin.
            Clear(site.Anchor.World,e,n,(HomeShape.Cell*.5f+2.5f)*Mathf.Sqrt(2));
        }

        public static bool Occupied(int world,double east,double north,float radius) =>
            Occupied(world,east,north,radius,0);

        static bool Occupied(int world,double east,double north,float radius,float floorMargin)
        {
            if(Ledger==null) return false;
            var sites=Ledger.Sites;
            for(int i=0;i<sites.Count;i++)
            {
                var site=sites[i];
                if(site.Anchor.World==world && site.Covers(east,north,radius,floorMargin)) return true;
            }
            return false;
        }

        // Raised when a home stands or its floors and doors change. The title lays the
        // ground of a saved flight before its homes are read, so rock may be in their way.
        internal static event Action<HomeSite> Stood;
        internal static void Stand(HomeSite site) => Stood?.Invoke(site);

        internal static bool KeepClear(int world,double east,double north,float radius)
        {
            if(Ledger==null) return false;
            var sites=Ledger.Sites;
            for(int i=0;i<sites.Count;i++)
            {
                var site=sites[i];
                if(site.Anchor.World==world && site.KeepsClear(east,north,radius)) return true;
            }
            return false;
        }

        // How deep a body of this size would stand in a home. Animals ask before
        // every step. Zero is clear of it.
        internal static float Inside(int world,double east,double north,float margin)
        {
            if(Ledger==null) return 0;
            float deep=0;
            var sites=Ledger.Sites;
            for(int i=0;i<sites.Count;i++)
            {
                var site=sites[i];
                if(site.Anchor.World==world) deep=Max(deep,margin-site.Clearance(east,north,margin));
            }
            return deep;
        }

        internal static bool Overgrown(int world,double east,double north,int species)
        {
            if(Ledger==null || Ledger.Sites.Count==0) return false;
            // Keep half a metre clear around rooms, allowing for branches
            // and spreading leaves beyond the root. Plates keep their own rim.
            float floorMargin=.5f+(species switch { 0=>2.5f, 1=>2f, 2=>1.1f, 3=>.65f, _=>.5f });
            float radius=species switch { 0=>.25f, 1=>1.1f, _=>.1f };
            return Occupied(world,east,north,radius,floorMargin) || species==1 && Driven(world,east,north);
        }

        // Robots turn here with a plate on the rack. Grass lies down under them, a fern would stand through it.
        static bool Driven(int world,double east,double north)
        {
            var sites=Ledger.Sites;
            for(int i=0;i<sites.Count;i++)
            {
                var site=sites[i];
                if(site.Anchor.World==world && site.Pads.Count>0 && site.Driven(east,north)) return true;
            }
            return false;
        }
    }

    // Draws the homes near the player, makes them solid and runs their doors,
    // lamps and air. Nothing here is saved. It all follows from the ledger.
    internal sealed partial class HomeField : IDisposable, IHomeWorld
    {
        // Loose colliders and lights are kept within a depot's range.
        internal const float Solid=300, Far=2000, Working=400;
        const float Slide=.7f, Linger=1.6f, Unfold=.5f;
        const int Batched=128;

        internal struct Piece
        {
            internal Part Part;
            internal Matrix4x4 Pose;
            internal Vector4 Shift, Room;
            internal Vector3 Centre;
            internal float Radius;
            internal ushort Key, Fitting;
            internal bool Dark, NearLamp;
            // What was there before a panel came stays where it is while the panel
            // swings in. Bare steel goes once the skin has closed over it.
            internal bool Still, Bare;
        }

        internal class DoorMotion
        {
            internal float Aperture;
            float clear;

            internal bool ShouldClose(bool enabled,bool occupied,float dt)
            {
                clear=enabled && !occupied?clear+dt:0;
                if(clear<Linger) return false;
                clear=0;
                return true;
            }

            internal static bool Near(Vector3 gap,float radius) =>
                Abs(gap.y)<1.5f && gap.x*gap.x+gap.z*gap.z<radius*radius;

            internal float Radius(bool open,bool automatic) => open?(automatic?1.5f:0):Aperture>0?.62f:0;

            internal bool Step(bool open,bool automatic,bool occupied,bool powered,float dt)
            {
                if(open || !occupied) Aperture=MoveTowards(Aperture,open?1:0,dt/(powered?Slide:2*Slide));
                return ShouldClose(open && automatic,occupied,dt);
            }
        }

        internal sealed class Doorway : DoorMotion
        {
            internal ushort Key, Fitting, Inner, Outer; // Rooms, or HomeAir.Outdoors.
            internal AudioSource Sound;
            internal bool Opening;
            internal readonly BoxCollider[] Leaves=new BoxCollider[2];
            internal readonly int[] Pieces={-1,-1,-1,-1};
            internal Matrix4x4 Pose;
        }

        internal struct Block { internal Vector3 Centre, Half; internal Quaternion Turn; internal ushort Key, Fitting; internal bool Kept; }

        internal sealed class View
        {
            internal HomeSite Site;
            internal Transform Root;
            internal MeshCollider Shell;
            internal readonly List<Piece> Pieces=new();
            internal readonly List<(Matrix4x4 pose,bool beacon)> Outlines=new();
            internal readonly Dictionary<ushort,DraySlip> Slips=new();
            internal readonly Dictionary<ushort,HomeWiring> Wiring=new();
            internal readonly List<Doorway> Doors=new();
            internal readonly List<ushort> Windows=new();
            internal readonly List<Block> Blocks=new();
            internal readonly List<Block> Scars=new();
            internal readonly List<Block> Standing=new(); // As baked, in the order of the triangles.
            internal readonly Dictionary<ushort,(float start,float length)> Rising=new();
            // Of those, the ones that a frame carries already.
            internal readonly HashSet<ushort> Closing=new();
            internal readonly List<Block> Coming=new(); // For the shell that is being baked.
            internal float Baked=-9;
            internal readonly Dictionary<ushort,float> Steps=new();
            internal Vector3 Middle;
            internal float Reach, Distance=float.PositiveInfinity, Asleep;
            internal bool Awake, Stale=true, Hardening, Lively;
            internal bool WarnedParts, WarnedFittings, WarnedFurnace;
            internal bool StruckByTornado;
            internal float StormCheck;
            internal readonly HomeHearing Hearing=new();
            internal bool Unheard=true; // The plan changed since anybody listened in it.
            internal Mesh Hull;
            internal Task Bake;
            // Power: the sky over it, what turns, what glows and where cells sit.
            internal HomeSky Sky;
            internal OutsideAir Open; // As it comes in through a door.
            internal float CompostSeconds, Runoff;
            internal float Looked=-9, Probed, Checked;
            internal int Probe, Heap;
            internal bool Dark, Dormant=true;
            internal readonly List<Mover> Movers=new();
            internal readonly HashSet<ushort> Deploy=new();
            internal readonly List<(int piece,ushort battery,int number)> Lights=new();
            internal readonly List<(int piece,ushort unit)> Climate=new();
            // A socket in the wall of a shelter hangs on that wall.
            internal readonly List<(CellSocket socket,Transform mount,ushort wall)> Sockets=new();
            internal readonly Dictionary<ushort,(Transform root,MakerModel model)> Stoves=new();
            internal HomeCord Cords, Cord;
            internal FurnaceFeed Feed;
            internal (Vector3 from,Vector3 to,bool plugged,int floor) Laid;
            // The way of the ship cable, whether it is at its end, and when the reel took it in.
            internal readonly HomeWay Way=new();
            internal readonly List<Vector3> Line=new();
            internal (Vector3 at,Vector3 way) Tip;
            internal bool Taut;
            internal float Tautened=-9, Wound=-1;
            internal RobotYard Yard; // Robots and pads.
            internal double Owed; // Unattended seconds yet to be worked through.
            internal bool Unsafe; // Ground changed or an obstacle remained on departure.
        }

        // Copies of one part. The values that differ between them reach the
        // shader in blocks of a fixed size, written only when they change.
        sealed class Batch
        {
            // A shelter has only a few copies of each part. Keep the upload
            // slice full sized even when the backing arrays start small.
            const int Initial=8;
            internal Matrix4x4[] Pose=new Matrix4x4[Initial];
            internal Vector4[] Shift=new Vector4[Initial], Room=new Vector4[Initial];
            internal Vector4[] Daylight;
            readonly List<MaterialPropertyBlock> blocks=new();
            static readonly Vector4[] slice=new Vector4[Batched];
            internal int Count;
            internal bool Fresh;

            internal void Clear() => Count=0;
            internal void Grow()
            {
                Array.Resize(ref Pose,Pose.Length*2);
                Array.Resize(ref Shift,Pose.Length);
                Array.Resize(ref Room,Pose.Length);
                if(Daylight!=null) Array.Resize(ref Daylight,Pose.Length);
            }

            internal MaterialPropertyBlock Block(int index)
            {
                bool made=index<blocks.Count;
                if(!made) blocks.Add(new MaterialPropertyBlock());
                if(made && !Fresh) return blocks[index];
                int from=index*Batched, n=Math.Min(Batched,Count-from);
                Array.Copy(Shift,from,slice,0,n);
                blocks[index].SetVectorArray("_HomeShift",slice);
                Array.Copy(Room,from,slice,0,n);
                blocks[index].SetVectorArray("_HomeRoom",slice);
                if(Daylight!=null)
                {
                    Array.Copy(Daylight,from,slice,0,n);
                    blocks[index].SetVectorArray("_HomeDaylight",slice);
                }
                return blocks[index];
            }
        }

        readonly Expedition game;
        internal HomeLedger Ledger { get; }=new();
        readonly Dictionary<HomeSite,View> views=new();
        readonly List<View> order=new();
        readonly Batch[] solid=new Batch[HomeParts.Count*HomeParts.Levels], shade=new Batch[HomeParts.Count];
        readonly Matrix4x4[] ghost=new Matrix4x4[1];
        readonly Vector4[] verdict=new Vector4[1];
        MaterialPropertyBlock preview;
        const uint OwnLayer=1<<4; // Rendering layer of the parts of a home. HullFinish has the next three
        readonly Glim[] casting=new Glim[3], filling=new Glim[10], heating=new Glim[6];
        readonly List<Bulb> nearest=new(Casts), indoor=new(Fills), embers=new(Embers);
        readonly List<HomeAir.Door> openings=new();
        readonly Collider[] hits=new Collider[24];
        readonly Plane[] frustum=new Plane[6];
        readonly AudioSource[] voices=new AudioSource[4];
        readonly AudioSource swish;
        readonly AudioClip rail, drive, catchSound;
        readonly Takes setting, latching, lockers, unlockers, switching;
        readonly AudioClip sheet;
        AudioClip stroke;
        int voice;
        Texture2D cover;
        readonly Color[] columns=new Color[32*32];
        View covered;
        int ajar; // The doors that stand open in that picture.
        Transform root;
        // Where the player is, looked up once a frame.
        internal HomeAir.Gas Gas { get; private set; }
        internal HomeSite Here { get; private set; }
        internal bool Indoors => Gas!=null;
        // What the rooms and doors around the ear leave of the open air.
        internal Hearing.Passage Passage { get; private set; }=Hearing.Passage.Open;
        float walled, aired;
        internal bool Fresh => Of(Here) is View v && v.Open.Good;
        internal bool Unsaved { get; private set; }
        float saveAt;

        AudioSource Voice(string name)
        {
            var source=new GameObject(name).AddComponent<AudioSource>();
            source.transform.SetParent(Root,false);
            source.playOnAwake=false;
            source.spatialBlend=1;
            source.minDistance=1.2f;
            source.maxDistance=40;
            source.dopplerLevel=0;
            return source;
        }

        internal HomeField(Expedition game)
        {
            this.game=game;
            Homes.Ledger=Ledger;
            Ledger.Changed+=Edited;
            ImpactField.Changed+=Excavated;
            GroundLedger.Published+=Excavated;
            for(int i=0;i<voices.Length;i++) voices[i]=Voice("Home cue");
            rail=Resources.Load<AudioClip>("Ship/ShelterRail");
            drive=Resources.Load<AudioClip>("Ship/ShelterDrive");
            catchSound=Resources.Load<AudioClip>("Ship/ShelterCatch");
            setting=new Takes("Ship/CargoSet",3);
            latching=new Takes("Ship/CargoLatch",3);
            unlockers=new Takes("Ship/LockerOpen",3);
            lockers=new Takes("Ship/LockerClose",3);
            switching=new Takes("Ship/Relay",3);
            sheet=Resources.Load<AudioClip>("Suit/Fabric2");
            hiss=Voice("Panel leak");
            hiss.loop=true;
            hiss.rolloffMode=AudioRolloffMode.Linear;
            hiss.maxDistance=12;
            swish=Voice("Home turbine");
            swish.loop=true;
            swish.minDistance=1.5f;
            swish.maxDistance=10;
            swish.rolloffMode=AudioRolloffMode.Linear;
            // A new source starts at full volume, which would sound until it had faded.
            swish.volume=0;
        }

        Transform Root
        {
            get
            {
                if(!root) root=new GameObject("Homes").transform;
                return root;
            }
        }

        public void Dispose()
        {
            Ledger.Changed-=Edited;
            ImpactField.Changed-=Excavated;
            GroundLedger.Published-=Excavated;
            Shader.SetGlobalFloat("_HomeNear",0);
            foreach(var v in views.Values) Release(v);
            views.Clear();
            if(cover) Object.Destroy(cover);
            if(root) Object.Destroy(root.gameObject);
            if(Homes.Ledger==Ledger) Homes.Ledger=null;
            ReleaseScars();
            compostSteam?.Dispose();
            HomeParts.Dispose();
            ports.Dispose();
            HomeCord.Shed();
            pulled?.Dispose();
            Quench();
            if(stroke) Object.Destroy(stroke);
        }

        void Release(View v)
        {
            // Continue can replace a site between Tick and Draw. Do not let
            // a paused frame rebuild the old view with its disposed meshes.
            ClearHunger(v);
            order.Remove(v);
            if(covered==v)
            {
                Shader.SetGlobalFloat("_HomeNear",0);
                covered=null;
            }
            if(Here==v.Site) { Here=null; Gas=null; }
            foreach(var (socket,_,_) in v.Sockets) socket.Dispose();
            foreach(var wire in v.Wiring.Values) wire.Cord.Dispose();
            v.Wiring.Clear();
            v.Cords?.Dispose();
            v.Cord?.Dispose();
            v.Yard?.Dispose();
            foreach(var m in v.Movers) sails.Remove(m.Solid);
            v.Bake?.Wait();
            if(v.Hull) Object.Destroy(v.Hull);
            if(v.Shell && v.Shell.sharedMesh) Object.Destroy(v.Shell.sharedMesh);
            if(v.Root) Object.Destroy(v.Root.gameObject);
        }

        // The world, as the ledger asks about it.

        // Spans, bearing and legs ask for the same four corners. Share
        // absolute heights only during one wake, even if the deck moves.
        readonly (double east,double north,float height)[] wakeGround=new (double,double,float)[9];
        int wakeSamples=-1;

        public bool Ground(int world,double east,double north,out float height)
        {
            if(world==OceanWorld.World)
            {
                if(wakeSamples<0) return OceanWorld.TryGround(east,north,out height);
                for(int i=0;i<wakeSamples;i++)
                {
                    var sample=wakeGround[i];
                    if(sample.east!=east || sample.north!=north) continue;
                    height=sample.height;
                    return true;
                }
                if(!OceanWorld.TryGround(east,north,out height)) return false;
                if(wakeSamples<wakeGround.Length) wakeGround[wakeSamples++]=(east,north,height);
                return true;
            }
            return TerrainHeight(world,east,north,out height);
        }

        internal static bool TerrainHeight(int world,double east,double north,out float height)
        {
            height=0;
            if(!OceanWorld.TryLand(world,east,north,out float deck,out _)) return false;
            height=deck+LandingGear.Feet[0].y;
            return true;
        }

        internal static bool Lying(Expedition game) => !game.InOrbit && !game.Hovering && !game.WaterSite;

        public bool ShipNear(int peer,int world,double east,double north)
        {
            // While visiting, game follows the borrowed deck. Stock stays on the pilot's own ship.
            if(peer!=game.FreightPeer || game.Crew?.Visiting==true)
                return game.Crew?.Pilot(peer) is CrewPilot pilot && !pilot.Frame.Orbit &&
                    pilot.Frame.World==world && pilot.FreightLanded &&
                    FreightRoute.Offset(world,pilot.Frame.Latitude,pilot.Frame.Longitude,east,north).magnitude<=HomeLedger.Hose;
            return world==OceanWorld.World && Lying(game) && FreightRoute.Offset(game,east,north).magnitude<=HomeLedger.Hose;
        }

        public bool TransferArray(int peer,HomeSite site,in HomeFitting array,bool pack)
        {
            // The captain owns the load even when a guest works the yard.
            site.Plan(array.Position,out double e,out double n);
            if(!Host || !ShipNear(game.FreightPeer,site.Anchor.World,e,n) || game.Cargo==null) return false;
            if(!(pack?game.Cargo.TryPutSolar():game.Cargo.TryTakeSolar())) return false;
            if(game.Crew.Active) game.Crew.FreightChanged();
            return true;
        }

        // Everyone aboard one party builds together. Strangers come later.
        public bool HasFounders(ushort site,ushort fitting) => game.FoundersAt(site,fitting)!=null;
        public bool MayBuild(int peer,int owner) => peer==owner || game.Crew?.Active==true;

        public bool Reaches(int peer,HomeSite site,Vector3 local)
        {
            if(site.Anchor.World!=OceanWorld.World) return false;
            Vector3 feet=game.transform.position;
            if(peer!=game.FreightPeer)
            {
                if(game.Crew?.Pilot(peer) is not CrewPilot pilot || !game.Crew.DeckPose(pilot.Aboard,out var deck,out var turn)) return false;
                feet=deck+turn*pilot.Frame.Feet;
            }
            Locate(site,out var at,out var facing);
            return (at+facing*(local+Vector3.up*1.2f)-feet).sqrMagnitude<=15.5f*15.5f;
        }

        // Volume that one part fills, about its own centre.
        internal static Block Bounds(ushort key,HomeKind kind)
        {
            var at=HomeShape.Centre(key);
            if(HomeShape.Slot(key)==HomeShape.Floor)
                return new Block { Key=key, Centre=at-Vector3.up*(kind==HomeKind.FieldFloor?.05f:.125f), Turn=Quaternion.identity,
                    Half=new(1.5f,kind==HomeKind.FieldFloor?.05f:.125f,1.5f) };
            return new Block { Key=key, Centre=at+Vector3.up*1.375f, Turn=Quaternion.Euler(0,HomeShape.Slot(key)==HomeShape.West?90:0,0),
                Half=new(1.56f,1.375f,kind is HomeKind.FieldWall or HomeKind.FieldDoor?.045f:.055f) };
        }

        internal static Block PartClearance(Block block,HomeKind kind)
        {
            bool floor=HomeShape.Slot(block.Key)==HomeShape.Floor;
            block.Half+=new Vector3(floor?.25f:-.1f,-.04f,floor?.25f:0);
            if(floor && HomeShape.Legged(kind)) { block.Half.y+=.45f; block.Centre.y+=.45f; }
            return block;
        }

        public HomeRefusal Blocked(HomeSite site,ushort key,HomeKind kind)
        {
            if(site.Anchor.World!=OceanWorld.World) return HomeRefusal.None;
            Locate(site,out var at,out var facing);
            var block=Bounds(key,kind);
            bool floor=HomeShape.Slot(key)==HomeShape.Floor;
            if(floor)
            {
                site.Plan(HomeShape.Centre(key),out double e,out double n);
                if(HomeShape.Storey(key)<=HomeShape.Ground+1 && NearShip(at+facing*block.Centre,site.Anchor.Heading)) return HomeRefusal.Ship;
                if(HomeShape.Storey(key)<=HomeShape.Ground && OceanWorld.OverlapsRock(e,n,1.5f)) return HomeRefusal.Rock;
            }
            var volume=PartClearance(block,kind);
            int count=Physics.OverlapBoxNonAlloc(at+facing*volume.Centre,volume.Half,hits,facing*volume.Turn,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++)
            {
                var other=hits[i];
                if(other.transform==game.transform)
                {
                    if(!floor || block.Centre.y>.3f) return HomeRefusal.Occupied;
                    continue;
                }
                if(root && other.transform.IsChildOf(root)) continue;
                if(other.TryGetComponent<FloraTrunk>(out _)) return HomeRefusal.Tree;
                if(other.name=="Fractured basalt") { if(floor) return HomeRefusal.Rock; continue; }
                if(GroundBed.Terrain(other)) continue;
                return other.transform.IsChildOf(game.weather.transform)?HomeRefusal.Ship:HomeRefusal.Room;
            }
            return HomeRefusal.None;
        }

        // Hull, side stairs and stern ramp of every ship standing here, with
        // room to walk round them.
        internal static bool Over(ShipType ship,Vector3 p,float r=2.1f)
        {
            // A small ship has only her legs and her steps to walk round.
            static bool Small(ShipType ship,Vector3 p,float r) => Abs(p.x)<=.5f*ship.Size.x+.2f+r && Abs(p.z)<=.5f*ship.Size.z+.2f+r ||
                p.x*ship.Entry.Out is >=0 and var x && x<=ship.Entry.Seal+1.2f+r && Abs(p.z-ship.Entry.Z)<=1.2f+r;
            return ship.Size.z is >0 and <15 ? Small(ship,p,r) : Abs(p.x)<=7.3f+r && p.z>=-18-r && p.z<=(ship.Plan!=null?17.2f:15.5f)+r ||
                Abs(p.x)<=2.6f+r && p.z>=-25.5f-r && p.z<=-12+r || p.x>=0 && p.x<=10+r && Abs(p.z+4.1f)<=1.6f+r;
        }

        bool NearShip(Vector3 deck,float heading)
        {
            if(Lying(game) && Over(game.Hull,deck)) return true;
            if(game.Crew?.Active!=true) return false;
            foreach(var pilot in game.Crew.Pilots)
                if(pilot.Peer!=game.Crew.LocalPeer && game.Crew.DeckPose(pilot.Peer,out var at,out var turn) && Over(pilot.Hull,Quaternion.Inverse(turn)*(deck-at))) return true;
            return false;
        }

        // Fixed to the ground, seen from the deck that everything is drawn from.
        internal void Locate(HomeSite site,out Vector3 position,out Quaternion rotation)
        {
            var delta=FreightRoute.Offset(game,site.Anchor.East,site.Anchor.North);
            var level=Quaternion.Inverse(game.Rotation);
            position=level*new Vector3(delta.x,site.Anchor.Level-game.Local.Position.y,delta.y);
            rotation=level*Quaternion.Euler(0,site.Anchor.Heading,0);
        }

        // A point on the ground in the axes of a site.
        internal Vector3 Into(HomeSite site,Vector3 world)
        {
            Locate(site,out var at,out var facing);
            return Quaternion.Inverse(facing)*(world-at);
        }

        // The nearest place in an own home with air, power and a shut door, if it is nearer
        // than that. Beside the bunk where there is one.
        internal bool Refuge(float within,out Vector3 feet,out float heading)
        {
            const float radius=.36f;
            (feet,heading)=(default,0);
            foreach(var v in order)
            {
                if(!v.Awake || !v.Root) break;
                if(v.Site.Owner!=game.FreightPeer || (v.Root.position-game.transform.position).magnitude>=within || v.Site.Power.Share<.5f) continue;
                float best=float.PositiveInfinity;
                var bed=v.Site.Find(HomeKind.Bunk,out var bunk) ? bunk.Position : Vector3.zero;
                foreach(var gas in v.Site.Air.Rooms)
                {
                    if(gas.Exposed || !OutsideAir.Breathable((float)gas.Oxygen,(float)gas.Pressure,false)) continue;
                    // In sealed, breathable air Elements.Step feels the room temperature directly.
                    float room=(float)gas.Celsius;
                    if(Outfits.Suited(game.Outfit) ? Elements.Loses(game.Outfit,room) : Outfits.Beyond(game.Outfit,room)!=0) continue;
                    foreach(var cell in gas.Room.Cells)
                        for(int i=0;i<9;i++)
                        {
                            var p=HomeShape.Centre(cell)+new Vector3(.8f*(i%3-1),0,.8f*(i/3-1));
                            float far=(p-bed).sqrMagnitude;
                            if(far>=best || v.Site.RoomAt(p+Vector3.up*.35f)!=gas.Room) continue;
                            var at=v.Root.TransformPoint(p);
                            var up=v.Root.up;
                            if(!Physics.Raycast(at+up*.5f,-up,out var floor,.9f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) continue;
                            at=floor.point+up*.03f;
                            if(Physics.CheckCapsule(at+up*(radius+.06f),at+up*(1.8f-radius),radius,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) continue;
                            (best,feet)=(far,at);
                        }
                }
                if(best>1e9f) continue;
                var to=v.Root.TransformPoint(bed)-feet;
                heading=Mathf.Atan2(to.x,to.z)*Mathf.Rad2Deg;
                return true;
            }
            return false;
        }

        internal View Of(HomeSite site) => site!=null && views.TryGetValue(site,out var v)?v:null;

        // Only a host or solo pilot owns both the ledger and the pack.
        // Guest crates must first travel through the acknowledged stock transfer.
        internal int BuildStock(HomeSite site,bool carry=true)
        {
            int kg=site==null?Ledger.Stock(game.FreightPeer):Ledger.Within(game.FreightPeer,site,this);
            return carry && Host?kg+HomeLedger.Carried(game.Pack.Store):kg;
        }

        // The host keeps a copy of guest packs. Ship stores stay on the pilot’s machine.
        internal HomeCost Bars(HomeSite site)
        {
            return HomeLedger.Bars(game.Pack.Store,site==null && Host?game.Stores:Aboard(site));
        }
        // The stores that work at this home may draw on, or null.
        internal ItemStore Aboard(HomeSite site)
        {
            if(!Host || site==null) return null;
            site.Plan(Vector3.zero,out double e,out double n);
            return ShipNear(game.FreightPeer,site.Anchor.World,e,n)?game.Stores:null;
        }

        // Every change goes through here, alone or in a crew.
        internal HomeRefusal Submit(HomeEdit edit)
        {
            edit.Peer=game.FreightPeer;
            if(!Host) return game.Crew.Get<CrewHomes>().Request(edit);
            var no=Ledger.Commit(edit,this,out _,game.Pack.Store,game.Stores);
            if(Ledger.Spilled>0) game.CrewNotice($"{Ledger.Spilled} bars became blocks");
            return no;
        }

        // Runs on every machine, for its own edits and for those it hears of.
        internal void Edited(HomeSite site,HomeLedger.HomeChange change)
        {
            // Door edits need saving, but the leaves slide without rebuilding the home.
            bool door=change.Action==HomeAction.SetState && change.Faces==null &&
                (change.Fitting==0 || site.Fittings.TryGetValue(change.Fitting,out var changed) && changed.Kind==HomeKind.Greenhouse);
            Touch();
            if(change.Action is HomeAction.Place or HomeAction.Set or HomeAction.Bundle && Close(site) &&
                (change.Kind!=HomeKind.None || change.Faces!=null))
            {
                var view=Follow(site);
                if(!view.WarnedFittings && change.Fitting!=0 && site.Fittings.Count>=HomeShape.Fittings*7/8)
                {
                    view.WarnedFittings=true;
                    game.CrewNotice($"Room for {HomeShape.Fittings-site.Fittings.Count} more fittings."+(game.Creative?" Start another home nearby.":""));
                }
                if(!view.WarnedParts && change.Fitting==0 && site.Parts.Count>=HomeShape.Parts*7/8)
                {
                    view.WarnedParts=true;
                    game.CrewNotice($"Room for {HomeShape.Parts-site.Parts.Count} more building parts."+(game.Creative?" Start another home nearby.":""));
                }
            }
            // A plate more of a pad, or a robot on its tracks again. The house has nothing to do with it.
            if(change.Action==HomeAction.Lay)
            {
                Mow(site,change.Fitting,change.Key);
                if(site.Pads.TryGetValue(change.Fitting,out var pad) && pad.Full && Of(site) is View yard && yard.Outlines.Count>0)
                    yard.Stale=true;
                return;
            }
            if(change.Action==HomeAction.ShipOrder)
            {
                if(Of(site) is not View berth) return;
                berth.Slips.TryGetValue(change.Fitting,out var slip);
                if((slip?slip.State:0)!=site.SlipState(change.Fitting)) berth.Stale=true;
                else if(slip && site.Ships.TryGetValue(change.Fitting,out var ship))
                {
                    slip.Fit(ship.Stage,true);
                    if(ship.Stage==HomeShipOrder.Step.Complete && change.State==(byte)HomeShipOrder.Request.Helm)
                        game.CrewNotice(ship.Next);
                    foreach(var station in HomeShipOrder.Stations)
                        if((byte)station.request==change.State)
                            Cue(setting.Next(),slip.transform.TransformPoint(station.mount.center-HomeWiring.Floor),VesselAudio.Answer);
                }
                return;
            }
            if(change.Action is HomeAction.Lift or HomeAction.Strip or HomeAction.Frame or HomeAction.Print or HomeAction.Oil) return;
            if(change.Action==HomeAction.Cable) Plugged(site,change);
            if(change.Action is HomeAction.Move or HomeAction.Bundle && HomeShape.Level(change.Kind)) Homes.Clear(site,change.Key);
            // Nothing is mown for a frame, so what is drawn and taken back leaves no bald patch.
            if(change.Faces!=null)
                foreach(var (was,now) in change.Faces)
                    if(HomeShape.Level(now.Kind) && !now.Framed && (was.Framed || was.Kind==HomeKind.None)) Homes.Clear(site,now.Key);
            var v=Follow(site);
            v.Stale|=!door;
            if(change.Action==HomeAction.Place && change.Kind==HomeKind.Turbine) Shy(site,change.Fitting);
            // A new home has no view yet, but it unfolds in front of somebody. One
            // that came whole over the wire has nothing to show.
            if(change.Action==HomeAction.Place && change.Kind==HomeKind.None || !v.Awake && !Close(site)) return;
            Locate(site,out var at,out var facing);
            if(change.Faces!=null) Raise(v,change.Faces,at,facing);
            var spot=change.Fitting!=0 && site.Fittings.TryGetValue(change.Fitting,out var f)?f.Position:HomeShape.Centre(change.Key);
            var where=at+facing*(spot+Vector3.up*.6f);
            switch(change.Action)
            {
                case HomeAction.Place or HomeAction.Move or HomeAction.Expand:
                    if(change.Kind==HomeKind.SolarArray && change.Action==HomeAction.Place)
                        v.Deploy.Add(change.Fitting);
                    if(!HomeShape.Fitted(change.Kind)) v.Rising[change.Key]=(Time.time,Unfold);
                    // A crate or fitting often lands 4 to 6 metres from the builder.
                    // Level with the beam once the workshop is lifted.
                    Cue(setting.Next(),where,.55f,3.6f,workshop:true);
                    break;
                case HomeAction.Bundle or HomeAction.Remove: Cue(latching.Next(),where,.38f,3.6f,workshop:true); break;
                case HomeAction.Fold: Cue(sheet,where,.7f); break;
                case HomeAction.SetState:
                    if(change.Fitting!=0) Cue(switching.Next(),where,VesselAudio.Answer);
                    // Doors tell their own sound once they move.
                    break;
            }
        }

        // A run of panels goes up one after another, frames quickly and skins at
        // the pace of the hand that closes them. Each is heard when it lands.
        const float Follows=.028f, Swing=.42f, Beat=.15f;
        readonly List<(HomeSite site,ushort key,float at,bool heavy)> landing=new();
        void Raise(View v,(HomePart was,HomePart now)[] faces,Vector3 origin,Quaternion facing)
        {
            float at=Time.time;
            int n=0;
            bool released=false;
            foreach(var (was,now) in faces)
            {
                ushort key=now.Key;
                if(now.Kind==HomeKind.None)
                {
                    v.Rising.Remove(key);
                    v.Closing.Remove(key);
                    if(!released) Cue(latching.Next(),origin+facing*HomeShape.Centre(key),.36f);
                    released=true;
                    n++;
                    continue;
                }
                if(was.Kind==now.Kind && was.Framed==now.Framed) { if(n++==0) landing.Add((v.Site,key,at,false)); continue; }
                bool closes=was.Framed && !now.Framed;
                float length=closes?Swing:Unfold;
                v.Rising[key]=(at,length);
                if(closes) v.Closing.Add(key); else v.Closing.Remove(key);
                // Forty frames are one clatter and not forty blows.
                if(!now.Framed || n%3==0) landing.Add((v.Site,key,at+length*.62f,!now.Framed));
                at+=closes?Beat:Follows;
                n++;
            }
        }

        void Land()
        {
            for(int i=landing.Count-1;i>=0;i--)
            {
                var (site,key,at,heavy)=landing[i];
                if(Time.time<at) continue;
                landing.RemoveAt(i);
                if(Of(site) is View v && v.Root) Cue((heavy?setting:latching).Next(),v.Root.TransformPoint(HomeShape.Centre(key)+Vector3.up*.6f),heavy?.34f:.24f);
            }
        }

        bool Close(HomeSite site) => !game.InOrbit && site.Anchor.World==OceanWorld.World &&
            FreightRoute.Offset(game,site.Anchor.East,site.Anchor.North).magnitude<Solid;

        internal void Touch()
        {
            Unsaved=true;
            saveAt=Time.unscaledTime+5;
        }

        // The player's own home within reach of a stock hose.
        internal HomeSite NearestOwn(float range)
        {
            HomeSite best=null;
            var sites=Ledger.Sites;
            for(int i=0;i<sites.Count;i++)
            {
                var site=sites[i];
                if(site.Anchor.World!=OceanWorld.World || !MayBuild(game.FreightPeer,site.Owner) || game.InOrbit) continue;
                float d=FreightRoute.Offset(game,site.Anchor.East,site.Anchor.North).magnitude;
                if(d>range) continue;
                range=d;
                best=site;
            }
            return best;
        }

        internal bool Haul(HomeSite site,int kg)
        {
            var no=Submit(new HomeEdit { Action=HomeAction.Haul, Site=site.Id, Revision=site.Revision, Amount=kg });
            if(no!=HomeRefusal.None) { game.CrewNotice(HomeLedger.Explain(no)); return false; }
            game.SwitchSound(true);
            return true;
        }

        internal void Cue(AudioClip clip,Vector3 at,float gain,float near=1.2f,bool workshop=false)
        {
            if(!clip || game.Settings.steps<=0) return;
            var source=voices[voice=(voice+1)%voices.Length];
            source.transform.position=at;
            source.minDistance=near;
            source.outputAudioMixerGroup=workshop?VesselAudio.Workshop:null;
            source.volume=1;
            source.Strike(clip,gain*game.Settings.steps);
        }
        internal void Lockers(bool open,Vector3 at) => Cue((open?unlockers:lockers).Next(),at,VesselAudio.Answer);

        View Follow(HomeSite site)
        {
            if(views.TryGetValue(site,out var v)) return v;
            foreach(var pair in views)
                if(pair.Key.Id==site.Id) { Release(pair.Value); views.Remove(pair.Key); break; }
            return views[site]=new View { Site=site };
        }

        void Excavated(int world,double x,double z,float radius)
        {
            foreach(var v in views.Values)
            {
                if(v.Site.Anchor.World!=world) continue;
                var p=v.Site.Local(x,z);
                if(new Vector2(p.x-v.Middle.x,p.y-v.Middle.z).magnitude<v.Reach+radius+4) { v.Stale=true; v.Site.Unsettled=true; v.Unsafe=true; }
            }
        }

        // Nobody is lifted through a floor. The home waits until they are out.
        bool Manned(HomeSite site)
        {
            bool On(int peer) => Feet(peer,site,out var p) && Homes.Inside(site.Anchor.World,Plan(site,p).x,Plan(site,p).y,.5f)>0;
            if(game.Outside && On(game.FreightPeer)) return true;
            if(game.Crew?.Active==true)
                foreach(var pilot in game.Crew.Pilots) if(pilot.Peer!=game.FreightPeer && pilot.Frame.Outside && On(pilot.Peer)) return true;
            return false;
        }
        static (double x,double y) Plan(HomeSite site,Vector3 local) { site.Plan(local,out double e,out double n); return (e,n); }

        public bool Present(int peer,HomeSite site) => Feet(peer,site,out var p) && p.sqrMagnitude<120*120;

        internal static HomeRefusal BayGround(IHomeWorld world,HomeSite site,in HomeFitting charger,out Vector3 centre,out Vector3 bulk)
        {
            // Cover the right track box and the extra length of the beam behind it.
            centre=charger.Position+charger.Rotation*new Vector3(.66f,0,-.12f);
            bulk=new Vector3(.50f,.65f,.94f);
            bool uneven=false;
            for(int i=0;i<4;i++)
            {
                var corner=centre+charger.Rotation*new Vector3(i<2?-bulk.x:bulk.x,0,i%2==0?-bulk.z:bulk.z);
                site.Plan(corner,out double east,out double north);
                if(!world.Ground(site.Anchor.World,east,north,out float height)) return HomeRefusal.BayUnsupported;
                if(height<.25f) return HomeRefusal.BayWater;
                uneven|=Mathf.Abs(height-site.Anchor.Level-centre.y)>.3f;
            }
            return uneven?HomeRefusal.BayUneven:HomeRefusal.None;
        }

        public HomeRefusal CheckBay(HomeSite site,in HomeFitting charger)
        {
            var ground=BayGround(this,site,charger,out var centre,out var bulk);
            if(Trodden(site,centre,charger.Yaw*HomeFitting.Turn,bulk)) return HomeRefusal.Occupied;
            if(ground!=HomeRefusal.None) return ground;
            Locate(site,out var at,out var facing);
            int count=Physics.OverlapBoxNonAlloc(at+facing*(centre+Vector3.up*.35f),new Vector3(bulk.x,.31f,bulk.z),
                hits,facing*charger.Rotation,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++) if(!GroundBed.Terrain(hits[i])) return HomeRefusal.BayBlocked;
            return count<hits.Length?HomeRefusal.None:HomeRefusal.BayBlocked;
        }

        public bool Trodden(HomeSite site,in HomeFitting spot) =>
            Trodden(site,HomeShape.Bed(spot.Kind)?new Vector3(spot.Position.x,HomeShape.Low(spot),spot.Position.z):spot.Position,
                spot.Yaw*HomeFitting.Turn,HomeShape.Bulk(spot.Kind)*(HomeShape.Bed(spot.Kind)?1:.92f));

        bool Trodden(HomeSite site,Vector3 at,float yaw,Vector3 bulk)
        {
            bool On(int peer) => Feet(peer,site,out var p) && p.y<at.y+bulk.y && p.y+1.8f>at.y &&
                HomeShape.Crossed(new(at.x,at.z),yaw,new(bulk.x,bulk.z),new(p.x,p.z),yaw,Vector2.one*.3f);
            if(game.Outside && On(game.FreightPeer)) return true;
            if(game.Crew?.Active==true)
                foreach(var pilot in game.Crew.Pilots) if(pilot.Peer!=game.FreightPeer && pilot.Frame.Outside && On(pilot.Peer)) return true;
            return false;
        }

        internal void Tick(float dt)
        {
            // A long absence at several yards shares one catch-up budget.
            workSeconds=30;
            if(Host && !game.AtTitle && !game.TestFlight) DeliverShips();
            bool here=!game.InOrbit && game.OverGround<OceanWorld.LocalRange;
            var feet=game.transform.position;
            var eye=game.eyes.transform.position;
            order.Clear();
            for(int i=0;i<Ledger.Sites.Count;i++) Follow(Ledger.Sites[i]);
            HomeSite gone=null;
            foreach(var pair in views)
            {
                // Every home has a view by now, so equal numbers mean that none is gone.
                bool kept=views.Count==Ledger.Sites.Count;
                for(int i=0;i<Ledger.Sites.Count && !kept;i++) kept=Ledger.Sites[i]==pair.Key;
                if(!kept) { gone=pair.Key; continue; }
                var v=pair.Value;
                bool local=here && pair.Key.Anchor.World==OceanWorld.World;
                v.Distance=local?FreightRoute.Offset(game,pair.Key.Anchor.East,pair.Key.Anchor.North).magnitude:float.PositiveInfinity;
                if(local && game.Outside)
                {
                    var own=game.Rotation*feet;
                    v.Distance=Min(v.Distance,(FreightRoute.Offset(game,pair.Key.Anchor.East,pair.Key.Anchor.North)-new Vector2(own.x,own.z)).magnitude);
                }
                if(v.Distance<Far) order.Add(v);
                bool wake=v.Distance<Solid;
                if(wake!=v.Awake)
                {
                    if(!wake)
                    {
                        foreach(var door in v.Doors) if(door.Sound) { door.Sound.Stop(); door.Sound.clip=null; }
                        ClearHunger(v);
                        // A jump can skip every distance check in Turn.
                        foreach(var (_,mount,_) in v.Sockets) mount.gameObject.SetActive(false);
                        if(v.Cord!=null) v.Cord.Visible=false;
                        RetireFurnaces(v);
                    }
                    if(!wake && Host) Depart(v);
                    v.Awake=wake;
                    if(wake) { v.Stale=true; v.Site.Unsettled=true; }
                    if(v.Shell) v.Shell.enabled=wake;
                }
                bool drawn=v.Distance<Far;
                if(v.Root && v.Root.gameObject.activeSelf!=drawn) v.Root.gameObject.SetActive(drawn);
                // Seen from afar it still has to stay on its ground while the ship moves.
                if(!wake && drawn && v.Root) Pose(v);
                if(!wake) { v.Asleep+=dt; Run(v,dt); Robots(v,dt); v.Yard?.Hide(); continue; }
                // One shelter kit has six panels and one nine-point deck span.
                if(v.Site.Unsettled && !v.Root && Host && v.Site.Parts.Count<=6)
                {
                    wakeSamples=0;
                    try { SettleView(v,local,dt); }
                    finally { wakeSamples=-1; }
                }
                else SettleView(v,local,dt);
                Pose(v);
                Doors(v,dt);
                Harden(v);
                Run(v,dt);
                Breathe(v,dt);
                Turn(v,dt);
                Robots(v,dt);
            }
            if(gone!=null)
            {
                Release(views[gone]);
                views.Remove(gone);
            }
            order.Sort((a,b)=>a.Distance.CompareTo(b.Distance));
            Here=null;
            Gas=null;
            if(game.Outside && !game.Exterior)
                foreach(var v in order)
                {
                    if(!v.Awake) break;
                    var p=Into(v.Site,feet+game.transform.up*.35f);
                    if(v.Site.RoomAt(p) is not HomeShape.Room room || Rising(v,room)) continue;
                    Here=v.Site;
                    Gas=v.Site.Air.At(room);
                    break;
                }
            if(Host && game.FounderCases.Count!=0) game.AttendFounders(Here,dt);
            Unpulled();
            Land();
            ListenForLeaks();
            Swish(dt);
            Hark(dt);
            Cover();
            if(Unsaved && Time.unscaledTime>=saveAt)
            {
                Unsaved=false;
                if(game.Crew?.Active!=true) Journey.Save(game,true);
                else if(game.Crew.IsHost) Journey.KeepHomes(game,true);
            }
        }

        void Refresh(View v,double away,float share)
        {
            v.Asleep=0;
            if(!(away>0)) return;
            Openings(v);
            v.Site.Air.CatchUp(away,Ambient,openings,share,v.Open.Fresh);
        }

        double Ambient => WorldAtmosphere.Pressure(OceanWorld.World,Max(0,game.Altitude),game.weather.Airflow.PressureSeverity);

        // A view is only a room once every panel of a shelter stands.
        // The next wing that goes up beside it does not count.
        static bool Rising(View v,HomeShape.Room only=null)
        {
            bool Of(ushort cell) => v.Site.Cells.TryGetValue(cell,out var room) && (only==null || room==only);
            foreach(var pair in v.Rising)
            {
                if(Time.time>=pair.Value.start+pair.Value.length*.9f) continue;
                ushort key=pair.Key;
                if(HomeShape.Slot(key)==HomeShape.Floor?Of(key) || key>=1<<10 && Of((ushort)(key-(1<<10))):
                    HomeShape.Beside(key,0,out var a) && Of(a) || HomeShape.Beside(key,1,out var b) && Of(b)) return true;
            }
            return false;
        }

        void SettleView(View v,bool local,float dt)
        {
            // A guest is told the level. Only the ledger's owner may change it.
            if(v.Site.Unsettled && !(Host && Manned(v.Site)))
            {
                if(Host && Ledger.Reseat(v.Site,this)) v.Stale=true;
                v.Site.Unsettled=false;
            }
            if(Host && local && OceanWorld.World==OchreStorms.World && (v.StormCheck-=dt)<=0)
            {
                v.StormCheck=.5f;
                var anchor=v.Site.Anchor;
                var storm=OchreStorms.At(anchor.East,anchor.North,game.weather.Airflow.Seconds);
                Scour(v,storm.Tornado,storm.Wind);
            }
            if(v.Stale || v.Dark!=v.Site.Power.Dark) Rebuild(v);
        }

        // Same onset as airborne grit on a hull (StormExposure). One hit per
        // funnel, even if the pilot seals the wall while the wind is turning.
        void Scour(View v,float tornado,Vector3 wind)
        {
            if(tornado<.18f) v.StruckByTornado=false;
            if(v.StruckByTornado || tornado<=.22f || wind.sqrMagnitude<=40*40 || Rising(v)) return;
            var site=v.Site;
            wind=Quaternion.Euler(0,-site.Anchor.Heading,0)*wind;
            float strongest=0;
            ushort key=0;
            foreach(var p in site.Parts.Values)
            {
                if(p.Condition==PanelCondition.Torn) { v.StruckByTornado=true; return; }
                if(p.Kind is not (HomeKind.Wall or HomeKind.FieldWall) || !p.CanTear) continue;
                bool outside=site.Side(p.Key,0)==HomeAir.Outdoors;
                if(outside==(site.Side(p.Key,1)==HomeAir.Outdoors)) continue;
                float speed=HomeShape.Slot(p.Key)==HomeShape.West?wind.x:wind.z;
                if(outside) speed=-speed;
                if(speed>strongest || speed==strongest && p.Key<key) (strongest,key)=(speed,p.Key);
            }
            if(strongest>0) v.StruckByTornado=Tear(site.Id,key);
        }

        internal void StoneStrike(in RaycastHit hit,Vector3 velocity)
        {
            // Only speed into the face counts. Rolling clods stay below 4 m/s.
            const float hard=10;
            if(!Host || -Vector3.Dot(velocity,hit.normal)<hard || hit.triangleIndex<0) return;
            if(Struck(hit,out var view,out var key,out var fitting) && hit.collider==view.Shell && fitting==0)
                Tear(view.Site.Id,key);
        }

        internal bool Tear(ushort site,ushort key) => Host && Ledger.SetTorn(site,key,true);
        internal bool Mend(ushort site,ushort key) => Host && Ledger.SetTorn(site,key,false);

        // Crew drops have no collider. Locate the site even if its shell sleeps on the host.
        internal void Seal(Vector3 at,Vector3 normal,float seconds,Collider surface)
        {
            if(!Host || !(seconds>0)) return;
            const float radius=.3f, depth=.02f, needed=.9f;
            for(int i=0;i<Ledger.Sites.Count;i++)
            {
                var site=Ledger.Sites[i];
                if(site.Anchor.World!=OceanWorld.World || surface && Of(site)?.Shell!=surface) continue;
                Locate(site,out var origin,out var facing);
                var back=Quaternion.Inverse(facing);
                var point=back*(at-origin);
                const float extent=(HomeShape.First+1)*HomeShape.Cell;
                if(Abs(point.x)>extent || Abs(point.z)>extent) continue;
                var up=back*normal;
                foreach(var panel in site.Parts.Values)
                {
                    if(panel.Condition!=PanelCondition.Torn) continue;
                    var block=Bounds(panel.Key,panel.Kind);
                    int axis=HomeShape.Level(panel.Kind)?1:2;
                    var turn=Quaternion.Inverse(block.Turn);
                    var offset=turn*(point-block.Centre);
                    float side=(turn*up)[axis];
                    // Splash blends the face normal with the incoming jet, up to 45 degrees.
                    if(Abs(side)<.7f || Abs(offset[axis]-Sign(side)*block.Half[axis])>depth) continue;
                    offset[axis]=0;
                    if(offset.sqrMagnitude>radius*radius) continue;

                    var part=panel;
                    part.FoamSeconds+=seconds;
                    if(part.FoamSeconds>=needed) Mend(site.Id,part.Key);
                    else site.Parts[part.Key]=part;
                    return;
                }
            }
        }

        void Openings(View v)
        {
            openings.Clear();
            foreach(var d in v.Doors) if(d.Fitting==0) openings.Add(new HomeAir.Door { A=d.Inner, B=d.Outer, Aperture=d.Aperture });
            v.Site.Machines(openings);
        }

        void Breathe(View v,float dt)
        {
            v.Open.Read(v.Site.Anchor.World,v.Site.Anchor.Level,game.weather.Airflow,false,v.Open.Good);
            if(v.Site.Air.Rooms.Count==0 || Rising(v)) return;
            // On a guest's machine nothing else would top up what was asleep.
            if(v.Asleep>0) Refresh(v,v.Asleep,v.Site.Power.Share);
            Openings(v);
            v.Site.Air.Step(dt,Ambient,openings,v.Site.Power.Share,v.Open.Fresh);
            if(Host) FloraStarterTray.Step(v.Site,dt);
        }

        void Doors(View v,float dt)
        {
            v.Lively=false;
            foreach(var d in v.Doors)
            {
                bool open=v.Site.Parts.TryGetValue(d.Key,out var part) && part.Is(HomePart.Open);
                if(d.Fitting!=0) open=v.Site.Fittings.TryGetValue(d.Fitting,out var house) && house.State==Greenhouse.Open;
                bool automatic=d.Fitting==0 && Host && v.Site.Power.Closes(part);
                float radius=d.Radius(open,automatic), before=d.Aperture;
                bool close=d.Step(open,automatic,radius>0 && Standing(v,d,radius),v.Site.Power.Live,dt);
                DoorSound(d,before,v.Site.Power.Live);
                if(d.Aperture!=before)
                {
                    if(d.Fitting==0) v.Hearing.Swing(d.Key,d.Aperture);
                    Slides(v,d);
                    v.Lively=true;
                    edition++;
                }
                if(close) Ledger.CloseBehind(v.Site,d.Key);
            }
        }

        // The leaf transform stays at the jamb. Only its collider centre slides.
        // A single finite voice follows travel, then gives way to the seated catch.
        void DoorSound(Doorway d,float before,bool powered)
        {
            bool moved=d.Aperture!=before;
            float gain=game.Settings.cabin*.55f;
            if(!moved || gain<=0)
            {
                if(!d.Sound || !d.Sound.clip) return;
                if(gain>0 && d.Sound.clip==catchSound && d.Sound.isPlaying)
                {
                    d.Sound.volume=gain;
                    return;
                }
                d.Sound.Stop();
                d.Sound.clip=null;
                return;
            }
            if(!d.Sound)
            {
                d.Sound=Voice("Home door travel");
                d.Sound.transform.SetParent(d.Leaves[0].transform,false);
                d.Sound.transform.localPosition=Vector3.up;
            }
            var sound=d.Sound;
            sound.volume=gain;
            bool opening=d.Aperture>before;
            var clip=d.Aperture==0?catchSound:powered?drive:rail;
            if(sound.clip==clip && d.Opening==opening) return;
            d.Opening=opening;
            sound.Stop();
            sound.clip=clip;
            if(clip)
            {
                sound.pitch=clip==catchSound?1:clip.length/(powered?Slide:2*Slide);
                sound.Play();
            }
        }

        // Anybody within reach of the leaves holds them.
        bool Standing(View v,Doorway d,float radius)
        {
            var at=v.Root.TransformPoint(d.Pose.MultiplyPoint3x4(Vector3.zero));
            bool Near(Vector3 feet)
            {
                var gap=Quaternion.Inverse(v.Root.rotation)*(feet-at);
                return DoorMotion.Near(gap,radius);
            }
            if(game.Outside && Near(game.transform.position)) return true;
            if(v.Yard!=null && v.Yard.Solid.Count!=0)
            {
                // Sweep the opening, including a working arm whose tracks are outside.
                var middle=at+v.Root.up*1.05f;
                int count=Physics.OverlapBoxNonAlloc(middle,new(.5f,1.05f,Max(.16f,radius-.62f)),around,
                    v.Root.rotation*d.Pose.rotation,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                for(int i=0;i<count;i++)
                    if(Robotic(around[i],out var yard,out _) && yard!=null) return true;
            }
            if(game.Crew?.Active!=true) return false;
            foreach(var pilot in game.Crew.Pilots)
                if(pilot.Peer!=game.Crew.LocalPeer && pilot.Frame.Outside && game.Crew.DeckPose(pilot.Aboard,out var deck,out var turn) && Near(deck+turn*pilot.Frame.Feet)) return true;
            return false;
        }

        const float LeafMiddle=.09f; // Between the two skins in Tools/Blender/home.py leaf().

        // The far leaf is mirrored. Its glass only moves over, since a
        // mirrored pane would show its back.
        internal static Matrix4x4 Leaf(int i,float travel)
        {
            int side=i%2==0?1:-1;
            return i<2?Matrix4x4.TRS(Vector3.right*(side*travel),Quaternion.identity,new Vector3(side,1,1)):
                Matrix4x4.Translate(Vector3.right*(side*travel-(side<0?.6f:0)));
        }

        void Slides(View v,Doorway d)
        {
            // Retract behind the jamb. The blade is 990 mm across.
            float travel=.51f*SmoothStep(0,1,d.Aperture);
            for(int i=0;i<4;i++)
            {
                if(d.Pieces[i]<0) continue;
                var p=v.Pieces[d.Pieces[i]];
                p.Pose=d.Pose*Leaf(i,travel);
                v.Pieces[d.Pieces[i]]=p;
            }
            for(int i=0;i<2;i++)
                if(d.Leaves[i]) d.Leaves[i].center=new Vector3((i==0?1:-1)*(.278f+travel),1.05f,LeafMiddle);
        }

        void Pose(View v)
        {
            Locate(v.Site,out var at,out var facing);
            if(v.Root.localPosition!=at || v.Root.localRotation!=facing) v.Root.SetLocalPositionAndRotation(at,facing);
        }

        // Light that a cell takes from the sky. A closed room keeps three
        // quarters of it out, less for every window.
        internal static float Dim(HomeSite site,ushort cell,bool any=true)
        {
            if(!any) return 0;
            if(site.Cells.TryGetValue(cell,out var room)) return .75f*(1-.7f*Min(1,2.4f*room.Glass));
            bool roof=HomeShape.Storey(cell)+1<HomeShape.Storeys && site.Parts.TryGetValue((ushort)(cell+(1<<10)),out var over) && !over.Framed;
            return roof?.32f:0;
        }

        static Vector4 Dirt(int seed,float behind,float ahead)
        {
            uint h=(uint)seed*2654435761u;
            h=(h^(h>>15))*2246822519u;
            h^=h>>13;
            // The height stays as it is, since mud climbs from the floor.
            return new((h&1023)*.013f,behind,(h>>10&1023)*.017f,ahead);
        }

        // Light that comes back from the walls of a room with its lamps on.
        // One lamp serves about four cells.
        float Bounce(HomeSite site,ushort cell,bool any=true) => any && site.Cells.TryGetValue(cell,out var room) && glowing.TryGetValue(room.Id,out float lamps) ?
            Bounce(room,lamps) : 0;
        internal static float Bounce(HomeShape.Room room,float lamps) => .30f*Min(1,3*lamps/room.Cells.Count);
        readonly Dictionary<ushort,float> glowing=new();

        internal static void RoomLights(HomeSite site,Action<ushort,float> Burn)
        {
            foreach(var f in site.Fittings.Values)
                if(f.Kind==HomeKind.Lamp && (f.State&HomeFitting.On)!=0 && HomeShape.CellAt(f.Position+Turn(f)*Vector3.forward*.3f,out var lit)) Burn(lit,1);
            foreach(var p in site.Parts.Values)
                if(p.Kind==HomeKind.FieldDoor && HomeShape.Beside(p.Key,p.Is(HomePart.Flipped)?1:0,out var lit)) Burn(lit,.8f);
        }

        void Rebuild(View v)
        {
            HomeParts.Load();
            v.Stale=false;
            v.Hardening=v.Unheard=true;
            edition++;
            var site=v.Site;
            if(!v.Root)
            {
                v.Root=new GameObject("Home "+site.Id).transform;
                v.Root.SetParent(Root,false);
                var shell=new GameObject("Home shell");
                shell.transform.SetParent(v.Root,false);
                v.Shell=shell.AddComponent<MeshCollider>();
                v.Shell.enabled=v.Awake;
                v.Shell.cookingOptions=MeshColliderCookingOptions.EnableMeshCleaning|MeshColliderCookingOptions.UseFastMidphase|MeshColliderCookingOptions.CookForFasterSimulation;
            }
            v.Pieces.Clear();
            v.Blocks.Clear();
            v.Scars.Clear();
            v.Steps.Clear();
            var before=new Dictionary<(ushort,ushort),Doorway>();
            foreach(var d in v.Doors) before[(d.Key,d.Fitting)]=d;
            v.Doors.Clear();
            v.Windows.Clear();
            glowing.Clear();
            HashSet<ushort> pits=null;
            bool hasTable=false;
            foreach(var f in site.Fittings.Values)
            {
                if(f.Kind==HomeKind.Table) hasTable=true;
                if(f.Kind==HomeKind.SandBed && HomeShape.Host(f,out var deck)) (pits??=new()).Add(deck);
            }
            void Burn(ushort cell,float power)
            {
                if(site.Cells.TryGetValue(cell,out var room)) glowing[room.Id]=(glowing.TryGetValue(room.Id,out float now)?now:0)+power;
            }
            bool dark=v.Dark=site.Power.Dark;
            if(!dark) RoomLights(site,Burn);
            var bounds=new Bounds();
            bool first=true;

            void Add(Part part,Vector3 at,Quaternion turn,Vector3 scale,Vector4 room,ushort key=0,ushort fitting=0,bool dim=false,float warm=0,float back=0)
            {
                var pose=Matrix4x4.TRS(at,turn,scale);
                var box=HomeParts.Of(part,0).bounds;
                var size=Vector3.Scale(box.extents,new(Abs(scale.x),Abs(scale.y),Abs(scale.z)));
                var centre=pose.MultiplyPoint3x4(box.center);
                v.Pieces.Add(new Piece { Part=part, Pose=pose, Shift=Dirt(v.Pieces.Count*31+key*7+(int)part,back,warm), Room=room, Key=key, Fitting=fitting,
                    Centre=centre, Radius=size.magnitude, Dark=dim, NearLamp=HomeParts.Clear(part) && !dark && NearLamp(site,centre) });
            }
            // The steel that a panel closes over is seen until it has.
            void Bare(Part part,Vector3 at,Quaternion turn,Vector3 scale,Vector4 room,ushort key=0,ushort fitting=0,bool dim=false,float warm=0,float back=0)
            {
                Add(part,at,turn,scale,room,key,fitting,dim,warm,back);
                v.Pieces[^1]=Held(v.Pieces[^1],true);
            }
            void Steel(in HomePart part,Vector3 at,Quaternion turn,Vector4 room) =>
                Bare(HomeParts.Of(new HomePart(part.Key,part.Kind,HomePart.Frame)),at,turn,Vector3.one,room,part.Key);
            static Piece Held(Piece piece,bool bare) { piece.Still=true; piece.Bare=bare; return piece; }
            // The last number says which light a lamp gives, and in tens the colour of the cassettes.
            Vector4 Sides(float ahead,float behind,float middle=0,int colour=0) => new(ahead,behind,middle,1+10*colour);

            foreach(var part in site.Parts.Values)
            {
                if(part.Condition!=PanelCondition.Intact) v.Scars.Add(Bounds(part.Key,part.Kind));
                var at=HomeShape.Centre(part.Key);
                if(first) { bounds=new Bounds(at,Vector3.zero); first=false; }
                bounds.Encapsulate(at);
                float yaw=HomeShape.Yaw(part);
                // Read the actual door on rebuild, including shelters from older journeys.
                if(HomeParts.BootPath && part.Kind==HomeKind.FieldFloor)
                    for(int side=0;side<4;side++)
                        if(site.Parts.TryGetValue(HomeShape.Edge(part.Key,side,HomeShape.Storey(part.Key)),out var doorPanel)
                            && doorPanel.Kind==HomeKind.FieldDoor)
                        {
                            yaw=HomeShape.Yaw(doorPanel);
                            break;
                        }
                var turn=Quaternion.Euler(0,yaw,0);
                bool fabric=HomeShape.Fabric(part.Kind);
                if(HomeShape.Slot(part.Key)==HomeShape.Floor)
                {
                    bool under=HomeShape.Storey(part.Key)>0;
                    var below=under?(ushort)(part.Key-(1<<10)):part.Key;
                    var light=Sides(Dim(site,part.Key),Dim(site,below,under),-.12f,part.Colour);
                    if(pits==null || !pits.Contains(part.Key)) Add(HomeParts.Of(part),at,turn,Vector3.one,light,part.Key,0,false,Bounce(site,part.Key),Bounce(site,below,under));
                    bool carried=v.Closing.Contains(part.Key);
                    if(carried) Steel(part,at,turn,light);
                    var floor=Bounds(part.Key,part.Kind);
                    floor.Kept=carried;
                    v.Blocks.Add(floor);
                    int legs=v.Pieces.Count;
                    if(HomeShape.Legged(part.Kind)) Legs(v,part.Key,Add);
                    for(;carried && legs<v.Pieces.Count;legs++) v.Pieces[legs]=Held(v.Pieces[legs],false);
                    continue;
                }
                bool flipped=part.Is(HomePart.Flipped);
                float ahead=Dim(site,HomeShape.Beside(part.Key,flipped?1:0,out var inner)?inner:(ushort)0,HomeShape.Beside(part.Key,flipped?1:0,out _));
                float back=Dim(site,HomeShape.Beside(part.Key,flipped?0:1,out var outer)?outer:(ushort)0,HomeShape.Beside(part.Key,flipped?0:1,out _));
                float warm=Bounce(site,inner,ahead>0), cold=Bounce(site,outer,back>0);
                var room=Sides(ahead,back,0,part.Colour);
                if(part.Kind==HomeKind.Steps)
                {
                    Flight(v,part.Key,at,turn*Quaternion.Euler(0,180,0),Add,true);
                    continue;
                }
                bool closing=v.Closing.Contains(part.Key);
                Add(HomeParts.Of(part),at,turn,Vector3.one,room,part.Key,0,false,warm,cold);
                if(closing) Steel(part,at,turn,room);
                void Porch()
                {
                    // A door above the ground brings its own steps, and so does its frame.
                    int steps=v.Pieces.Count, blocks=v.Blocks.Count;
                    for(int side=0;side<2;side++)
                        if(!(HomeShape.Beside(part.Key,side,out var next) && site.Parts.ContainsKey(next)))
                            Flight(v,part.Key,at,Quaternion.Euler(0,(HomeShape.Slot(part.Key)==HomeShape.West?90:0)+(side==0?0:180),0),Add,false);
                    if(!closing) return;
                    for(;steps<v.Pieces.Count;steps++) v.Pieces[steps]=Held(v.Pieces[steps],false);
                    for(;blocks<v.Blocks.Count;blocks++) { var tread=v.Blocks[blocks]; tread.Kept=true; v.Blocks[blocks]=tread; }
                }
                // A boot goes through the frame of a wall, a window and a door.
                if(part.Framed) { if(part.Kind==HomeKind.Door) Porch(); continue; }
                if(part.Kind==HomeKind.Window)
                {
                    v.Windows.Add(part.Key);
                    Add(Part.Pane,at,turn,Vector3.one,Sides(ahead,back,0),part.Key);
                    // Facing the window from inside, local +X is on the left.
                    var rack=at+turn*new Vector3(1.265f,1.42f,.046f);
                    if(hasTable && part.Condition==PanelCondition.Intact && WorkshopWindow(site,at,turn,rack,yaw))
                        Add(Part.ToolRack,rack,turn,Vector3.one,Sides(ahead,ahead),part.Key,0,false,warm,warm);
                }
                if(!HomeShape.Doorway(part.Kind))
                {
                    var wall=Bounds(part.Key,part.Kind);
                    v.Blocks.Add(wall);
                    if(part.Condition==PanelCondition.Torn)
                    {
                        var offset=turn*Vector3.forward*wall.Half.z;
                        Add(Part.Rip,wall.Centre+offset,turn,Vector3.one,room,part.Key,0,false,warm,cold);
                        Add(Part.Rip,wall.Centre-offset,turn*Quaternion.Euler(0,180,0),Vector3.one,Sides(back,ahead),part.Key,0,false,cold,warm);
                    }
                    continue;
                }
                Door(part,0,at,turn,room,ahead,back,warm,cold,flipped,fabric);
                if(site.Rimmed(part))
                {
                    Add(Part.DoorRim,at,turn,Vector3.one,Sides(back,back),part.Key,0,false,cold,cold);
                    foreach(var (x,y,w,h) in RimBars)
                        v.Blocks.Add(new Block { Key=part.Key, Turn=turn, Centre=at+turn*new Vector3(x,y,-(HomeShape.RimDeep+.055f)/2),
                            Half=new Vector3(w,h,(HomeShape.RimDeep-.055f)/2) });
                }
                Porch();
            }
            void Door(HomePart part,ushort id,Vector3 at,Quaternion turn,Vector4 room,float ahead=0,float back=0,
                float warm=0,float cold=0,bool flipped=false,bool fabric=false)
            {
                var full=new Block { Key=part.Key, Fitting=id, Half=new Vector3(1.56f,1.375f,fabric?.045f:.055f) };
                foreach(var (x,y,w,h) in Jambs)
                {
                    var jamb=full;
                    jamb.Centre=at+turn*new Vector3(x,y,0);
                    jamb.Turn=turn;
                    jamb.Half=new Vector3(w,h,full.Half.z);
                    v.Blocks.Add(jamb);
                }
                if(!before.TryGetValue((part.Key,id),out var door)) door=new Doorway { Key=part.Key, Fitting=id, Aperture=part.Is(HomePart.Open) ? 1 : 0 };
                door.Pose=Matrix4x4.TRS(at,turn,Vector3.one);
                door.Inner=HomeShape.Beside(part.Key,flipped?1:0,out var a) && site.Cells.TryGetValue(a,out var ra)?ra.Id:HomeAir.Outdoors;
                door.Outer=HomeShape.Beside(part.Key,flipped?0:1,out var b) && site.Cells.TryGetValue(b,out var rb)?rb.Id:HomeAir.Outdoors;
                var leafRoom=Sides(ahead,back,LeafMiddle,part.Colour);
                for(int i=0;i<2;i++)
                {
                    if(!door.Leaves[i])
                    {
                        var leaf=new GameObject("Home door");
                        leaf.transform.SetParent(v.Root,false);
                        door.Leaves[i]=leaf.AddComponent<BoxCollider>();
                        door.Leaves[i].size=new Vector3(.57f,2.1f,.05f);
                    }
                    // The same collider stops the pilot and gives E its target.
                    door.Leaves[i].enabled=id!=0 || !v.Rising.ContainsKey(part.Key);
                    door.Leaves[i].transform.SetLocalPositionAndRotation(at,turn);
                    door.Pieces[i]=v.Pieces.Count;
                    Add(fabric?Part.FieldLeaf:Part.Leaf,at,turn,Vector3.one,leafRoom,part.Key,id,false,warm,cold);
                    door.Pieces[i+2]=v.Pieces.Count;
                    Add(Part.LeafGlass,at,turn,Vector3.one,Sides(ahead,back,0),part.Key,id);
                }
                if(fabric) Add(Part.FieldGlow,at,turn,Vector3.one,room,part.Key,0,dark);
                v.Doors.Add(door);
                Slides(v,door);
                before.Remove((part.Key,id));
            }
            Joints(site,Add,Bare,v.Closing,corner=>Bounce(site,corner));
            v.Lights.Clear();
            v.Climate.Clear();
            v.Outlines.Clear();
            if(v.Slips.Count>0)
                foreach(var id in new List<ushort>(v.Slips.Keys))
                    if(site.SlipState(id)==0)
                    {
                        if(v.Slips[id]) Object.Destroy(v.Slips[id].gameObject);
                        v.Slips.Remove(id);
                        if(v.Wiring.Remove(id,out var wire)) wire.Cord.Dispose();
                    }
            foreach(var f in site.Fittings.Values)
            {
                if(first || f.Kind is HomeKind.Pad or HomeKind.Charger or HomeKind.DrayOutline)
                {
                    if(first) { bounds=new Bounds(f.Position,Vector3.zero); first=false; }
                    bounds.Encapsulate(f.Position);
                }
                if(f.Kind==HomeKind.DrayOutline)
                {
                    site.DrayDeck(f,out var deck,out var heading);
                    var stage=site.SlipState(f.Id);
                    v.Outlines.Add((Matrix4x4.TRS(deck,heading,Vector3.one),stage>0));
                    if(stage>0)
                    {
                        if(!v.Slips.TryGetValue(f.Id,out var slip) || !slip)
                            v.Slips[f.Id]=slip=DraySlip.Raise(v.Root,game.eyes.transform);
                        slip.State=stage;
                        slip.Fit(site.Ships[f.Id].Stage,false);
                        if(stage==DraySlip.States && !v.Wiring.ContainsKey(f.Id))
                            v.Wiring.Add(f.Id,new HomeWiring(slip.transform));
                        slip.transform.SetLocalPositionAndRotation(deck+heading*HomeWiring.Floor,heading);
                    }
                    bounds.Encapsulate(new Bounds(f.Position,Vector3.one*38));
                    continue;
                }
                if(f.Kind==HomeKind.Greenhouse)
                {
                    site.DrayDeck(f,out var basePoint,out var rotation);
                    bool frame=f.State==Greenhouse.Frame;
                    bounds.Encapsulate(new Bounds(basePoint,Vector3.one*8));
                    foreach(var face in Greenhouse.Faces)
                    {
                        var centre=basePoint+rotation*face.at;
                        var facing=rotation*face.turn;
                        var panel=new HomePart(0,face.kind,frame?HomePart.Frame:f.State==Greenhouse.Open?HomePart.Open:(byte)0);
                        var light=Sides(0,0);
                        Add(HomeParts.Of(panel),centre,facing,Vector3.one,light,0,f.Id);
                        if(frame && face.kind!=HomeKind.Deck) continue;
                        if(face.kind==HomeKind.Door) { Door(panel,f.Id,centre,facing,light); continue; }
                        bool flat=HomeShape.Level(face.kind);
                        if(!flat) Add(Part.Pane,centre,facing,Vector3.one,light,0,f.Id);
                        v.Blocks.Add(GreenhouseBlock(f.Id,face.kind,centre,facing));
                    }
                    continue;
                }
                if(f.Kind==HomeKind.Pad) continue;
                var at=f.Position;
                var turn=Turn(f);
                float dim=Dim(site,HomeShape.CellAt(at+turn*Vector3.forward*.2f,out var cell)?cell:(ushort)0,HomeShape.CellAt(at+turn*Vector3.forward*.2f,out _));
                var room=Sides(dim,dim);
                float warm=Bounce(site,cell,dim>0);
                // A furnace and a printer move and glow, and a closet opens and shows what hangs in it,
                // so each is a thing of its own.
                if(f.PathLamp)
                {
                    Add(Part.Post,at,turn,PathPost,room,0,f.Id);
                    at+=turn*PathHead;
                    turn*=PathTurn;
                }
                if(f.Kind==HomeKind.SolarArray) bounds.Encapsulate(new Bounds(at+Vector3.up*4,Vector3.one*16));
                else if(f.Kind is not (HomeKind.Furnace or HomeKind.Printer or HomeKind.Closet)) Add(HomeParts.Of(f),at,turn,HomeShape.FittingScale(f.Kind),room,0,f.Id,false,warm,warm);
                if(f.Kind==HomeKind.Locker)
                {
                    // The saved fitting ID stays with this locker even if its neighbours go.
                    // Centre on the lower panel of the left door in home.py, facing +Z.
                    string number=f.Id.ToString("D2");
                    float scale=2f/number.Length;
                    for(int i=0;i<number.Length;i++)
                    {
                        float x=.216f+((number.Length-1)*.5f-i)*.116f*scale;
                        var origin=at+turn*new Vector3(x,HomeShape.LockerHeight*.52f/1.864f,.241f);
                        Add(Part.Digit0+(number[i]-'0'),origin,turn,Vector3.one*scale,room,0,f.Id,false,warm,warm);
                    }
                }
                if(f.Kind==HomeKind.Cooler)
                {
                    var outlet=f.Outlet;
                    Add(Part.Outlet,outlet.Position,outlet.Rotation,Vector3.one,room,0,f.Id);
                }
                if(f.Kind is HomeKind.Heater or HomeKind.Cooler)
                {
                    bool hot=f.Kind==HomeKind.Heater;
                    v.Climate.Add((v.Pieces.Count,f.Id));
                    Add(hot?Part.Rods:Part.Rime,at,turn,Vector3.one,hot?new Vector4(room.x,room.y,room.z,7):room,0,f.Id,true,warm,warm);
                }
                if(f.Kind==HomeKind.Lamp) Add(Part.Lens,at,turn,Vector3.one,room,0,f.Id,dark || (f.State&HomeFitting.On)==0);
                if(HomeShape.Wired(f.Kind)) Fixture(v,f,room,warm,Add);
                if(f.Kind==HomeKind.SolarArray)
                    v.Blocks.Add(ArrayBase(f));
                if(Solids(f,out var block)) v.Blocks.Add(block);
            }
            foreach(var d in before.Values) foreach(var leaf in d.Leaves) if(leaf) Object.Destroy(leaf.gameObject);
            v.Deploy.Clear();
            Yard(v);
            bounds.Expand(5);
            v.Middle=bounds.center;
            v.Reach=bounds.extents.magnitude;
            if(covered==v) covered=null;
        }

        internal static readonly Vector3 PathPost=new(1,HomeFitting.PostHeight/HomeShape.Clear,1);
        internal static readonly Vector3 PathHead=new(0,HomeFitting.PostHeight-.17f,.072f);
        internal static readonly Quaternion PathTurn=Quaternion.Euler(0,0,90);

        internal static Quaternion Turn(in HomeFitting f) => f.Mount switch
        {
            HomeMount.Floor when f.PathLamp=>f.Rotation,
            HomeMount.Ceiling when f.Kind==HomeKind.Lamp=>f.Rotation*Quaternion.Euler(90,0,0),
            HomeMount.Floor or HomeMount.Ground when f.Kind==HomeKind.Lamp=>f.Rotation*Quaternion.Euler(-90,0,0),
            _=>f.Rotation
        };

        internal static readonly (float x,float y,float w,float h)[] Jambs=
            { (-1.03f,1.375f,.53f,1.375f),(1.03f,1.375f,.53f,1.375f),(0f,2.42f,.5f,.33f) };

        // Two posts and the head of the raised frame outside a door.
        const float RimPost=(HomeShape.RimReach+HomeShape.RimHalf)/2, RimWide=(HomeShape.RimReach-HomeShape.RimHalf)/2;
        static readonly (float x,float y,float w,float h)[] RimBars=
        {
            (-RimPost,HomeShape.RimTop/2,RimWide,HomeShape.RimTop/2), (RimPost,HomeShape.RimTop/2,RimWide,HomeShape.RimTop/2),
            (0,(HomeShape.RimTop+HomeShape.RimHead)/2,HomeShape.RimHalf,(HomeShape.RimTop-HomeShape.RimHead)/2)
        };

        internal static Block GreenhouseBlock(ushort id,HomeKind kind,Vector3 centre,Quaternion facing)
        {
            bool flat=HomeShape.Level(kind);
            return new Block { Fitting=id, Turn=facing,
                Centre=centre+facing*Vector3.up*(flat?-.125f:1.375f),
                Half=flat?new(1.5f,.125f,1.5f):new(1.56f,1.375f,.055f) };
        }

        internal static Block ArrayBase(in HomeFitting f) =>
            new() { Centre=f.Position+Vector3.up*.16f, Half=new Vector3(1.25f,.16f,.9f), Turn=Turn(f), Fitting=f.Id };

        // The tools belong to the table kit. Leave them packed if another
        // fitting occupies the jamb or the table moves away from the sill.
        static bool WorkshopWindow(HomeSite site,Vector3 window,Quaternion turn,Vector3 rack,float yaw)
        {
            bool bench=false;
            var inverse=Quaternion.Inverse(turn);
            foreach(var f in site.Fittings.Values)
            {
                if(f.Kind==HomeKind.Table)
                {
                    var local=inverse*(f.Position-window);
                    if(Abs(local.y)<.05f && Abs(local.x)<.61f && local.z>0 && local.z<=.85f) bench=true;
                    continue;
                }
                var low=HomeShape.Low(f);
                var bulk=HomeShape.Bulk(f);
                if(low>=rack.y+.17f || low+bulk.y<=rack.y-.17f) continue;
                var p=f.Position;
                if(HomeShape.Crossed(new(rack.x,rack.z),yaw,new(.14f,.065f),
                    new(p.x,p.z),f.Yaw*HomeFitting.Turn,new(bulk.x,bulk.z))) return false;
            }
            return bench;
        }

        internal static bool Solids(in HomeFitting f,out Block block)
        {
            block=default;
            if(HomeShape.Bed(f.Kind))
            {
                var size=HomeShape.Bulk(f);
                size.y*=.5f;
                block=new Block { Centre=new(f.Position.x,HomeShape.Low(f)+size.y,f.Position.z), Half=size, Turn=f.Rotation, Fitting=f.Id };
                return true;
            }
            Vector3 bulk=f.Kind switch
            {
                HomeKind.Compost=>new(.41f,.38f,.35f), HomeKind.OilTank=>new(.31f,.47f,.31f), HomeKind.Locker=>new(.44f,HomeShape.LockerHeight/2,.235f), HomeKind.AirUnit=>new(.345f,.545f,.22f), HomeKind.Solar=>new(.17f,.7f,.17f),
                HomeKind.SolarArray=>new(.26f,1.25f,.26f), HomeKind.Turbine=>new(.16f,1.5f,.16f), HomeKind.Battery=>new(.42f,.53f,.24f), HomeKind.PowerPost=>new(.22f,.59f,.24f),
                HomeKind.Dock=>new(.43f,.56f,.2f), HomeKind.Press=>new(.54f,.79f,.4f),
                HomeKind.Bunk=>new(.98f,.26f,.4f), HomeKind.Table=>new(.6f,.37f,.35f), HomeKind.Chair=>new(.25f,.23f,.24f),
                HomeKind.SuitStand=>new(.41f,1.02f,.35f), HomeKind.Closet=>new(.71f,1.02f,.35f), HomeKind.Furnace=>new(.5f,.75f,.44f), HomeKind.Printer=>new(.85f,.67f,.42f), HomeKind.Charger=>new(.98f,.26f,.10f), _=>default
            };
            if(bulk==default) return false;
            block=new Block { Centre=f.Position+Vector3.up*bulk.y+f.Rotation*new Vector3(0,0,f.Kind is HomeKind.Closet or HomeKind.SuitStand?0:-.02f), Half=bulk, Turn=f.Rotation, Fitting=f.Id };
            if(f.Kind==HomeKind.Charger)
            {
                // The beam of one bay ends past the cable.
                if(f.Solo) block.Half.x=.565f;
                block.Centre=f.Position+f.Rotation*new Vector3(f.Solo?-.415f:0,bulk.y,-.96f);
            }
            return true;
        }

        delegate void Adder(Part part,Vector3 at,Quaternion turn,Vector3 scale,Vector4 room,ushort key=0,ushort fitting=0,bool dim=false,float warm=0,float back=0);
        static readonly Vector4 Outdoors=new(0,0,0,1);

        // Height of the ground under a point of the lattice, in its own axes.
        bool Under(HomeSite site,Vector3 p,out float y)
        {
            site.Plan(p,out double e,out double n);
            y=0;
            if(!Ground(site.Anchor.World,e,n,out float ground)) return false;
            y=ground-site.Anchor.Level;
            return true;
        }

        void Legs(View v,ushort key,Adder add)
        {
            var site=v.Site;
            for(int s=HomeShape.Storey(key)-1;s>=0;s--) if(site.Parts.ContainsKey(HomeShape.Key(HomeShape.X(key),HomeShape.Z(key),s,HomeShape.Floor))) return;
            var at=HomeShape.Centre(key);
            Span<float> drop=stackalloc float[4];
            for(int i=0;i<4;i++)
            {
                var corner=at+new Vector3(i is 0 or 3?-1.4f:1.4f,0,i<2?-1.4f:1.4f);
                drop[i]=0;
                if(!Under(site,corner,out float y) || at.y-y>HomeShape.HighLeg+.3f) continue;
                drop[i]=at.y-y;
                if(drop[i]>.24f)
                {
                    // Stand the pad on the slope that is really there.
                    Under(site,corner+Vector3.right*.2f,out float right);
                    Under(site,corner+Vector3.forward*.2f,out float ahead);
                    var normal=new Vector3(y-right,.2f,y-ahead).normalized;
                    if(normal.y<.5f) normal=Vector3.up;
                    add(Part.Pad,new Vector3(corner.x,y+.012f,corner.z),Quaternion.FromToRotation(Vector3.up,normal),Vector3.one,Outdoors,key);
                }
                float length=drop[i]-.10f;
                if(length>.12f) add(Part.Leg,corner-Vector3.up*.08f,Quaternion.identity,new Vector3(1,length,1),Outdoors,key);
            }
            // The folding shelter carries its own skirt. Bury the hem below
            // the lowest placement sample, including dips between the feet.
            if(site.Parts[key].Kind==HomeKind.FieldFloor && HomeLedger.Relief(site,key,this,out float lowest,out _))
            {
                float depth=Clamp(site.Anchor.Level+at.y-lowest+.2f,.15f,HomeShape.HighLeg+.5f);
                add(Part.FieldSkirt,at-Vector3.up*.018f,Quaternion.identity,new Vector3(1,depth,1),Outdoors,key);
            }
            // Tall legs are tied together on the open sides.
            for(int side=0;side<4;side++)
            {
                if(HomeShape.Next(key,side,out var next) && site.Parts.ContainsKey(next)) continue;
                var (a,b)=side switch { 0=>(3,2), 1=>(2,1), 2=>(1,0), _=>(0,3) };
                if(Min(drop[a],drop[b])<1.1f) continue;
                Vector3 Foot(int i,float y) => at+new Vector3(i is 0 or 3?-1.4f:1.4f,-y,i<2?-1.4f:1.4f);
                foreach(var (top,low) in new[]{(a,b),(b,a)})
                {
                    var from=Foot(top,.3f);
                    var to=Foot(low,drop[low]-.22f);
                    add(Part.Leg,from,Quaternion.FromToRotation(Vector3.down,to-from),new Vector3(.42f,(to-from).magnitude,.42f),Outdoors,key);
                }
            }
        }

        internal const float Riser=.2f, Going=.28f;
        const int Treads=26;

        // A flight down from an edge to whatever lies there. Every riser is the
        // same and none is taller than a boot can take without a jump.
        internal bool Flight(HomeSite site,Vector3 top,Vector3 way,out int treads,out float rise,out float going) =>
            Flight(this,site,top,way,out treads,out rise,out going);

        internal static bool Flight(IHomeWorld world,HomeSite site,Vector3 top,Vector3 way,out int treads,out float rise,out float going)
        {
            treads=0;
            rise=0;
            going=Going;
            HomeShape.CellAt(top+way*1.5f+Vector3.up*.1f,out var cell);
            float landing=float.NaN;
            for(int s=HomeShape.Storey(cell)-1;s>=0;s--)
                if(site.Parts.ContainsKey(HomeShape.Key(HomeShape.X(cell),HomeShape.Z(cell),s,HomeShape.Floor)))
                { landing=(s-HomeShape.Ground)*HomeShape.Pitch; break; }
            if(!float.IsNaN(landing))
            {
                // Land inside the cell below, short of its far wall.
                float drop=top.y-landing;
                treads=CeilToInt(drop/Riser-.001f)-1;
                rise=drop/(treads+1);
                going=Min(Going,2.9f/Max(1,treads));
                return drop<=HomeShape.Pitch+.01f;
            }
            for(int n=0;n<=Treads;n++)
            {
                site.Plan(top+way*(.14f+(n+.35f)*Going),out double e,out double north);
                if(!world.Ground(site.Anchor.World,e,north,out float y)) return false;
                float drop=top.y-(y-site.Anchor.Level);
                if(drop>Riser*(n+1)) continue;
                treads=n;
                rise=Max(0,drop)/(n+1);
                return true;
            }
            return false;
        }

        internal static Block StairBlock(ushort key,Vector3 top,Vector3 way,int treads,float rise,float going)
        {
            var flight=way*(.09f+(treads+1)*going)-Vector3.up*((treads+1)*rise);
            var face=Quaternion.LookRotation(flight,Vector3.up);
            return new Block { Centre=top+flight*.5f-face*Vector3.up*.06f, Half=new Vector3(.66f,.06f,flight.magnitude*.5f), Turn=face, Key=key };
        }

        void Flight(View v,ushort key,Vector3 top,Quaternion outward,Adder add,bool placed)
        {
            // Forward runs away from the edge. The rim is 8 cm wide.
            var way=outward*Vector3.forward;
            var turn=outward;
            if(!Flight(v.Site,top,way,out int treads,out float rise,out float going) || treads==0) return;
            const float lip=.09f;
            float narrow=going/Going;
            v.Steps[key]=rise;
            for(int i=1;i<=treads;i++)
            {
                var at=top+way*(lip+i*going)-Vector3.up*(i*rise);
                add(Part.Step,at,turn,new Vector3(1,1,narrow),Outdoors,key);
            }
            // Join the tread noses with one walkable face. Separate risers catch
            // the capsule on the next edge before it clears the one below.
            v.Blocks.Add(StairBlock(key,top,way,treads,rise,going));
            var run=way*(treads*going)-Vector3.up*(treads*rise);
            var slope=Quaternion.LookRotation(run,Vector3.up);
            var origin=top+way*lip-Vector3.up*.03f;
            add(Part.Stringer,origin,slope,new Vector3(1,1,run.magnitude),Outdoors,key);
            if(treads*rise<.75f) return;
            add(Part.Handrail,origin+Vector3.up*.03f,slope,new Vector3(1,1,run.magnitude),Outdoors,key);
            int posts=Max(1,RoundToInt(run.magnitude/1.4f));
            for(int i=0;i<=posts;i++) add(Part.Stanchion,origin+run*(i/(float)posts),turn,Vector3.one,Outdoors,key);
        }

        // Posts where walls meet and a closed edge round every floor and roof.
        static void Joints(HomeSite site,Adder add,Adder bare,HashSet<ushort> closing,Func<ushort,float> bounce)
        {
            var posts=new Dictionary<int,(bool fabric,bool closed,float warm)>();
            var nodes=new Dictionary<int,bool>();
            var used=new HashSet<ushort>();
            var breaths=new Dictionary<ushort,Vector3>();
            foreach(var f in site.Fittings.Values)
            {
                if(HomeShape.Host(f,out var host)) used.Add(host);
                if(f.Kind==HomeKind.AirUnit && HomeShape.CellAt(f.Position+Vector3.up*.3f,out var below)) breaths[(ushort)(below+(1<<10))]=f.Position+f.Rotation*Vector3.forward*.35f;
            }
            static int Corner(int x,int z,int s) => x|z<<6|s<<12;
            static Vector3 At(int corner) => new(((corner&63)-HomeShape.First)*HomeShape.Cell-1.5f,((corner>>12)-HomeShape.Ground)*HomeShape.Pitch,
                ((corner>>6&63)-HomeShape.First)*HomeShape.Cell-1.5f);
            HomeKind Of(ushort key) => HomeShape.Legal(key) && site.Parts.TryGetValue(key,out var p)?p.Kind:HomeKind.None;
            bool Skinned(ushort key) => HomeShape.Painted(Of(key)) && !site.Parts[key].Framed;
            foreach(var p in site.Parts.Values)
            {
                int x=HomeShape.X(p.Key), z=HomeShape.Z(p.Key), s=HomeShape.Storey(p.Key), slot=HomeShape.Slot(p.Key);
                bool fabric=HomeShape.Fabric(p.Kind);
                if(slot!=HomeShape.Floor)
                {
                    if(p.Kind==HomeKind.Steps) continue;
                    bool one=HomeShape.Beside(p.Key,0,out var a) && site.Cells.ContainsKey(a), two=HomeShape.Beside(p.Key,1,out var b) && site.Cells.ContainsKey(b);
                    bool shut=one || two;
                    float warm=Max(one?bounce(a):0,two?bounce(b):0);
                    for(int end=0;end<2;end++)
                    {
                        int corner=Corner(x+(slot==HomeShape.South?end:0),z+(slot==HomeShape.West?end:0),s);
                        posts[corner]=posts.TryGetValue(corner,out var had)?(had.fabric && fabric,had.closed || shut,Max(had.warm,warm)):(fabric,shut,warm);
                    }
                    // A wall that stands on a wall needs the joint between them closed.
                    if(s==0 || Of((ushort)(p.Key-(1<<10)))==HomeKind.None) continue;
                    bool floored=HomeShape.Beside(p.Key,0,out var c) && site.Parts.ContainsKey(c) || HomeShape.Beside(p.Key,1,out var d) && site.Parts.ContainsKey(d);
                    if(!floored) Rim(p.Key,slot==HomeShape.West?90:0,p);
                    continue;
                }
                for(int side=0;side<4;side++)
                    if(!HomeShape.Next(p.Key,side,out var next) || !site.Parts.ContainsKey(next))
                    {
                        var edge=HomeShape.Edge(p.Key,side,s);
                        float yaw=side switch { 0=>180, 1=>270, 2=>0, _=>90 };
                        Rim(edge,yaw,p);
                        // Two gutters meet, and at every other corner the water comes down.
                        if(p.Kind!=HomeKind.Roof || p.Framed || HomeShape.Next(p.Key,(side+1)%4,out var beside) && site.Parts.ContainsKey(beside)) continue;
                        var turn=Quaternion.Euler(0,yaw,0);
                        var tip=HomeShape.Centre(edge)+turn*new Vector3(-1.5f,0,0);
                        add(Part.EaveCorner,tip,turn,Vector3.one,Coat(p.Colour),p.Key);
                        if((x+z+side)%2==0) Pipe(p.Key,side,tip,turn);
                    }
                if(p.Kind==HomeKind.Roof && !p.Framed) Top(p,x,z,s);
            }
            // Down one storey after another, as long as there is a wall to hold it.
            void Pipe(ushort roof,int side,Vector3 tip,Quaternion turn)
            {
                for(int s=HomeShape.Storey(roof)-1;s>=0;s--)
                {
                    var wall=HomeShape.Edge(roof,side,s);
                    if(!Skinned(wall)) return;
                    add(Part.Downpipe,tip+Vector3.up*((s+1-HomeShape.Storey(roof))*HomeShape.Pitch),turn,Vector3.one,Outdoors,roof);
                }
            }
            // What a room needs shows on its roof, if nothing else stands there.
            void Top(in HomePart roof,int x,int z,int s)
            {
                if(used.Contains(roof.Key)) return;
                for(int side=0;side<4;side++) if(Of(HomeShape.Edge(roof.Key,side,s))!=HomeKind.None) return;
                for(int above=s+1;above<HomeShape.Storeys;above++) if(site.Parts.ContainsKey(HomeShape.Key(x,z,above,HomeShape.Floor))) return;
                var at=HomeShape.Centre(roof.Key);
                if(breaths.TryGetValue(roof.Key,out var breath))
                    add(Part.Cowl,new Vector3(Clamp(breath.x,at.x-1.1f,at.x+1.1f),at.y,Clamp(breath.z,at.z-1.1f,at.z+1.1f)),Quaternion.identity,Vector3.one,Coat(roof.Colour),roof.Key);
                else if((x*7+z*3)%5==0) add(Part.Hatch,at-new Vector3(.5f,0,.3f),Quaternion.identity,Vector3.one,Coat(roof.Colour),roof.Key);
            }
            static Vector4 Coat(int colour) => new(0,0,0,1+10*colour);
            // It belongs to the floor, so it unfolds with that and not with a wall beside it.
            void Rim(ushort edge,float yaw,in HomePart owner)
            {
                bool fabric=HomeShape.Fabric(owner.Kind);
                add(fabric?Part.FieldRim:owner.Framed?Part.FrameRim:owner.Kind==HomeKind.Roof?Part.Eave:Part.Rim,HomeShape.Centre(edge),Quaternion.Euler(0,yaw,0),Vector3.one,
                    Coat(owner.Framed?0:owner.Colour),owner.Key);
                if(closing.Contains(owner.Key)) bare(Part.FrameRim,HomeShape.Centre(edge),Quaternion.Euler(0,yaw,0),Vector3.one,Outdoors,owner.Key);
                bool west=HomeShape.Slot(edge)==HomeShape.West;
                for(int end=0;end<2;end++)
                {
                    int corner=Corner(HomeShape.X(edge)+(west?0:end),HomeShape.Z(edge)+(west?end:0),HomeShape.Storey(edge));
                    nodes[corner]=nodes.TryGetValue(corner,out var had)?had && fabric:fabric;
                }
            }
            foreach(var pair in posts)
                add(pair.Value.fabric?Part.FieldPost:Part.Post,At(pair.Key),Quaternion.identity,Vector3.one,
                    pair.Value.closed?new Vector4(.45f,.45f,0,1):Outdoors,0,0,false,pair.Value.warm*.4f,pair.Value.warm*.4f);
            foreach(var pair in nodes) if(!pair.Value) add(Part.Node,At(pair.Key),Quaternion.identity,Vector3.one,Outdoors);
        }

        readonly List<ushort> risen=new();
        // One collider for a whole home. It bakes on another thread, and a new
        // part turns solid when it has unfolded and nobody stands in it.
        void Harden(View v)
        {
            if(v.Bake!=null)
            {
                if(!v.Bake.IsCompleted) return;
                v.Bake=null;
                var old=v.Shell.sharedMesh;
                v.Shell.sharedMesh=v.Hull;
                Known(v);
                v.Hull=null;
                if(old) Object.Destroy(old);
            }
            if(v.Rising.Count>0)
            {
                // All of them in one go, or a run of walls would turn solid one
                // bake after another, long after the last has stood up.
                risen.Clear();
                foreach(var pair in v.Rising)
                    if(Time.time>=pair.Value.start+pair.Value.length && !Inside(v,pair.Key)) risen.Add(pair.Key);
                if(risen.Count>0)
                {
                    foreach(ushort key in risen) { v.Rising.Remove(key); v.Closing.Remove(key); }
                    foreach(var door in v.Doors)
                        if(door.Fitting==0 && risen.Contains(door.Key))
                            foreach(var leaf in door.Leaves) leaf.enabled=true;
                    v.Hardening=true;
                    edition++;
                    if(v.Rising.Count==0 && v==covered) covered=null;
                }
            }
            // While a house is closing, panel after panel, twice a second is enough.
            if(!v.Hardening || v.Shell.sharedMesh && Time.time<v.Baked+.5f) return;
            v.Hardening=false;
            v.Baked=Time.time;
            v.Coming.Clear();
            foreach(var b in v.Blocks) if(b.Key==0 && b.Fitting!=0 || b.Kept || !v.Rising.ContainsKey(b.Key)) v.Coming.Add(b);
            if(v.Coming.Count==0) { v.Shell.sharedMesh=null; Known(v); return; }
            var vertices=new Vector3[v.Coming.Count*8];
            var triangles=new int[v.Coming.Count*36];
            for(int i=0;i<v.Coming.Count;i++) Box(v.Coming[i],vertices,triangles,i);
            var mesh=new Mesh { name="Home shell", indexFormat=vertices.Length>65000?IndexFormat.UInt32:IndexFormat.UInt16 };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles,0);
            v.Hull=mesh;
            var id=mesh.GetEntityId();
            var options=v.Shell.cookingOptions;
            // The first shell of a home has to hold before anyone can fall through it.
            if(!v.Shell.sharedMesh) { Physics.BakeMesh(id,false,options); v.Shell.sharedMesh=mesh; Known(v); v.Hull=null; }
            else v.Bake=Task.Run(()=>Physics.BakeMesh(id,false,options));
        }

        // Which part each triangle belongs to, for the shell that is there now.
        static void Known(View v) { v.Standing.Clear(); v.Standing.AddRange(v.Coming); }

        static readonly int[] Faces={0,2,1,1,2,3, 4,5,6,5,7,6, 0,1,4,1,5,4, 2,6,3,3,6,7, 0,4,2,2,4,6, 1,3,5,3,7,5};
        static void Box(in Block b,Vector3[] vertices,int[] triangles,int i)
        {
            for(int k=0;k<8;k++)
                vertices[i*8+k]=b.Centre+b.Turn*Vector3.Scale(b.Half,new((k&1)==0?-1:1,(k&2)==0?-1:1,(k&4)==0?-1:1));
            for(int k=0;k<36;k++) triangles[i*36+k]=i*8+Faces[k];
        }

        bool Inside(View v,ushort key)
        {
            if(!game.Outside) return false;
            var p=Quaternion.Inverse(v.Root.rotation)*(game.transform.position-v.Root.position);
            static bool Overlaps(Vector3 gap,Vector3 half) =>
                Abs(gap.x)<half.x+.31f && Abs(gap.y)<half.y+.86f && Abs(gap.z)<half.z+.31f;
            // The shell blocks cover only the jambs. Let a pilot in the opening
            // step clear before the sliding leaves turn solid too.
            foreach(var door in v.Doors)
            {
                if(door.Fitting!=0 || door.Key!=key) continue;
                var local=door.Pose.inverse.MultiplyPoint3x4(p+Vector3.up*.9f);
                foreach(var leaf in door.Leaves)
                    if(Overlaps(local-leaf.center,leaf.size*.5f)) return true;
            }
            foreach(var b in v.Blocks)
            {
                if(b.Key!=key) continue;
                var q=Quaternion.Inverse(b.Turn)*(p+Vector3.up*.9f-b.Centre);
                if(Overlaps(q,b.Half)) return true;
            }
            return false;
        }

        // The part that a ray on the shell has met.
        internal bool Struck(in RaycastHit hit,out View view,out ushort key,out ushort fitting)
        {
            view=null;
            key=fitting=0;
            foreach(var v in order)
            {
                if(!v.Root || !hit.collider || hit.collider.transform.parent!=v.Root) continue;
                view=v;
                if(hit.collider!=v.Shell)
                {
                    foreach(var m in v.Movers) if(hit.collider==m.Solid) fitting=m.Id;
                    if(v.Yard?.Of(hit.collider) is ushort plate) fitting=plate;
                    foreach(var d in v.Doors) if(hit.collider==d.Leaves[0] || hit.collider==d.Leaves[1]) (key,fitting)=(d.Key,d.Fitting);
                    return true;
                }
                int i=hit.triangleIndex/12;
                if((uint)i>=v.Standing.Count) return false;
                key=v.Standing[i].Key;
                fitting=v.Standing[i].Fitting;
                return true;
            }
            return false;
        }
        internal IReadOnlyList<View> Near => order;

        // Eased in decibels, so a step from room to room never clicks.
        void Hark(float dt)
        {
            float walls=0, air=0;
            if(Gas!=null && Of(Here) is View v)
            {
                if(v.Unheard)
                {
                    v.Unheard=false;
                    v.Hearing.Follow(v.Site);
                    foreach(var d in v.Doors) if(d.Fitting==0) v.Hearing.Swing(d.Key,d.Aperture);
                }
                v.Hearing.At(Gas.Room.Id,Into(v.Site,game.eyes.transform.position),out walls,out air);
            }
            float ease=1-Exp(-10*dt);
            walled=Lerp(walled,walls,ease);
            aired=Lerp(aired,air,ease);
            Passage=new Hearing.Passage(Gas!=null,walled,aired);
        }
        // For a sound at this place. In the same home it has no wall to cross.
        internal Hearing.Passage Reach(Vector3 at) => Gas!=null && Here.RoomAt(Into(Here,at))!=null?Hearing.Passage.Open:Passage;
        internal bool Bare(in RaycastHit hit) => Struck(hit,out var v,out var key,out _) && v.Site.Parts.TryGetValue(key,out var p) && p.Framed;
        internal bool Fabric(in RaycastHit hit) => Struck(hit,out var v,out var key,out _) && v.Site.Parts.TryGetValue(key,out var p) && HomeShape.Fabric(p.Kind);

        // Roofs and floors of the nearest home, for the rain and the grass.
        void Cover()
        {
            var v=order.Count>0 && order[0].Awake && order[0].Distance<120?order[0]:null;
            if(v==null)
            {
                if(covered!=null) Shader.SetGlobalFloat("_HomeNear",0);
                covered=null;
                return;
            }
            Shader.SetGlobalMatrix("_HomeFrame",Matrix4x4.TRS(v.Root.position,v.Root.rotation,Vector3.one).inverse);
            int doors=0;
            foreach(var d in v.Doors) if(d.Aperture>.35f) doors=doors*31+d.Key+1;
            if(covered==v && ajar==doors) return;
            (covered,ajar)=(v,doors);
            for(int i=0;i<columns.Length;i++) columns[i]=new Color(-1000,1000,0,0);
            // Blue has three bits for each storey: a tight floor, west and south face of
            // the cell. Alpha has two, for an open door in the west or south face.
            foreach(var p in v.Site.Parts.Values)
            {
                if(!HomeShape.Tight(p) || v.Rising.ContainsKey(p.Key)) continue;
                int slot=HomeShape.Slot(p.Key), storey=HomeShape.Storey(p.Key);
                ref var c=ref columns[HomeShape.Z(p.Key)*32+HomeShape.X(p.Key)];
                c.b+=1<<storey*3+slot;
                if(HomeShape.Doorway(p.Kind) && v.Doors.Exists(d => d.Key==p.Key && d.Aperture>.35f)) c.a+=1<<storey*2+slot-1;
            }
            foreach(var p in v.Site.Parts.Values)
            {
                if(HomeShape.Slot(p.Key)!=HomeShape.Floor || v.Rising.ContainsKey(p.Key) && !v.Closing.Contains(p.Key)) continue;
                // Rain falls through the steel of a roof until its skin is on.
                if((p.Framed || v.Rising.ContainsKey(p.Key)) && (p.Kind==HomeKind.Roof || HomeShape.Storey(p.Key)>HomeShape.Ground)) continue;
                ref var c=ref columns[HomeShape.Z(p.Key)*32+HomeShape.X(p.Key)];
                float y=HomeShape.Centre(p.Key).y;
                c.r=Max(c.r,y);
                c.g=Min(c.g,y);
            }
            cover??=new Texture2D(32,32,TextureFormat.RGBAFloat,false,true) { name="Home cover", filterMode=FilterMode.Point, wrapMode=TextureWrapMode.Clamp };
            cover.SetPixels(columns);
            cover.Apply(false);
            Shader.SetGlobalTexture("_HomeCover",cover);
            Shader.SetGlobalFloat("_HomeNear",1);
        }

        // Instances last one frame, so this runs even while the game is paused.
        // Which parts show, and how finely, only changes when somebody moves.
        internal void Draw()
        {
            // A server draws nothing.
            if(!SystemInfo.supportsInstancing) return;
            if(order.Count==0 || game.InOrbit)
            {
                shown=default;
                foreach(var b in solid) b?.Clear();
                foreach(var b in shade) b?.Clear();
                Dry(0);
                Shine();
                // A portable drill or pump can be the ship's first ground connection.
                if(game.Cutter?.Tripod?.Connected==true || game.Drill.Portable.Plugged || lid>0)
                {
                    ports.Begin(game.eyes,false);
                    Ports();
                    ports.Flush();
                }
                return;
            }
            Evening();
            // Refresh the cached panels at dawn and dusk even with a still camera.
            float sky=SmoothStep(0,1,InverseLerp(0,.15f,game.Sun.Direction.y));
            if(Abs(sky-paneSky)>.01f || sky!=paneSky && (sky==0 || sky==1))
            {
                paneSky=sky;
                edition++;
            }
            var eye=game.eyes.transform;
            var near=order[0];
            bool still=near.Root!=null;
            foreach(var v in order) still&=v.Root && !v.Stale && !v.Lively && v.Rising.Count==0;
            var now=(eye.position,eye.forward,game.eyes.fieldOfView,near.Root?near.Root.position:default,near.Root?near.Root.rotation:default,edition,order.Count,heron:game.CraneDriving && game.Cargo.Controller is HeronCrane);
            if(!still || now.heron!=shown.heron || now.Item6!=shown.Item6 || now.Item7!=shown.Item7 || now.Item4!=shown.Item4 || now.Item5!=shown.Item5 || Abs(now.Item3-shown.Item3)>.5f ||
                (now.Item1-shown.Item1).sqrMagnitude>.25f*.25f || Vector3.Dot(now.Item2,shown.Item2)<.992f)
            {
                shown=now;
                Sort();
            }
            if(game.FounderCases.Count!=0) game.Fauna?.Colonies.DrawHomeCases();
            DrawScars(eye.position);
            DrawCompost();
            foreach(var v in order)
            {
                if(!v.Root) continue;
                foreach(var (pose,beacon) in v.Outlines) HomeOutline.Draw(v.Root.localToWorldMatrix*pose,false,beacon);
            }
            for(int i=0;i<solid.Length;i++) Emit(solid[i],i,false);
            for(int i=0;i<shade.Length;i++) Emit(shade[i],i,true);
            Shine();
            ports.Begin(game.eyes,now.heron);
            Moving();
            ports.Flush();
        }

        (Vector3,Vector3,float,Vector3,Quaternion,int,int,bool heron) shown;
        int edition;

        // One sky sample per panel. The sign selects the face looking into
        // the lit cell, so a shared wall or deck keeps the next room dark.
        readonly Dictionary<ushort,Vector4> daylight=new();

        float paneSky;

        void ShelterLight(View v,Matrix4x4 frame)
        {
            daylight.Clear();
            var site=v.Site;
            if(site.Cells.Count==0) return;
            foreach(var d in v.Doors)
            {
                if(d.Fitting!=0 || !site.Parts.ContainsKey(d.Key)) continue;
                float slide=SmoothStep(0,1,d.Aperture);
                // Treat the two small panes as one sky sample between them.
                // As the leaves slide apart the doorway takes over.
                // Steel and fabric doors use the same pierced leaves and glass.
                float panes=.45f*paneSky*(1-slide);
                float strength=slide+panes;
                if(strength>0) Admit(d.Key,Lerp(1.56f,1.03f,slide/strength),strength);
            }
            foreach(ushort key in v.Windows) Admit(key,HomeShape.Clear/2,1);

            void Admit(ushort key,float height,float strength)
            {
                bool first=HomeShape.Beside(key,0,out var a) && site.Cells.ContainsKey(a);
                bool second=HomeShape.Beside(key,1,out var b) && site.Cells.ContainsKey(b);
                if(first==second) return;
                ushort cell=first?a:b;
                var centre=frame.MultiplyPoint3x4(HomeShape.Centre(key)+Vector3.up*height);
                Light(cell,true);
                Light((ushort)(cell+(1<<10)),false);
                for(int side=0;side<4;side++)
                {
                    ushort edge=HomeShape.Edge(cell,side,HomeShape.Storey(cell));
                    if(site.Parts.TryGetValue(edge,out var wall))
                        Light(edge,(side>=2)!=wall.Is(HomePart.Flipped));
                }

                void Light(ushort panel,bool front)
                {
                    if(daylight.TryGetValue(panel,out var other) && Abs(other.w)>=strength) return;
                    daylight[panel]=new Vector4(centre.x,centre.y,centre.z,front?strength:-strength);
                }
            }
        }

        void Sort()
        {
            foreach(var b in solid) if(b!=null) b.Count=0;
            foreach(var b in shade) if(b!=null) b.Count=0;
            var eyes=game.eyes;
            var eye=eyes.transform.position;
            GeometryUtility.CalculateFrustumPlanes(eyes,frustum);
            float zoom=Max(1,Tan(30*Deg2Rad)/Tan(eyes.fieldOfView*.5f*Deg2Rad));
            nearest.Clear();
            indoor.Clear();
            embers.Clear();
            foreach(var v in order)
            {
                // A robot can finish after the usual rebuild in Tick. The
                // room must take its panel on that very draw.
                if(!v.Root || v.Stale && v.Closing.Count>0) Rebuild(v);
                Pose(v);
                var frame=Matrix4x4.TRS(v.Root.position,v.Root.rotation,Vector3.one);
                ShelterLight(v,frame);
                int room=RoomAt(v.Site,Quaternion.Inverse(v.Root.rotation)*(eye-v.Root.position));
                int count=v.Pieces.Count+(v.Yard?.Skins.Count??0);
                for(int j=0;j<count;j++)
                {
                    var piece=j<v.Pieces.Count?v.Pieces[j]:v.Yard.Skins[j-v.Pieces.Count];
                    if(piece.Bare && !v.Closing.Contains(piece.Key)) continue;
                    var centre=frame.MultiplyPoint3x4(piece.Centre);
                    float distance=(centre-eye).magnitude;
                    float seen=(distance-piece.Radius)/zoom;
                    if(HomeParts.Running(piece.Part))
                    {
                        if(piece.Dark) continue;
                        Ember(v,piece,frame,distance);
                    }
                    if(HomeParts.Lit(piece.Part) && !piece.Dark && (piece.Key==0 || !v.Rising.ContainsKey(piece.Key))) Hang(v,piece,frame,distance,room);
                    bool stencil=HomeParts.IsDigit(piece.Part);
                    if(stencil && seen>20) continue;
                    if(seen>60 && piece.Part==Part.Light || seen>150 && piece.Part is Part.Leg or Part.Pad or Part.Step or Part.Handrail or Part.Stanchion or Part.Stringer or Part.Lamp) continue;
                    var pose=frame*(v.Rising.Count>0 && piece.Key!=0 && !piece.Still && v.Rising.TryGetValue(piece.Key,out var rise)?Fold(v.Site,piece,rise,v.Closing.Contains(piece.Key)):piece.Pose);
                    bool glass=HomeParts.Clear(piece.Part);
                    if(!stencil && !glass && !HomeParts.Lit(piece.Part) && !HomeParts.Running(piece.Part) && piece.Part!=Part.Light && distance<95) Push(shade,(int)piece.Part,pose,piece);
                    // Wide enough for the turn of the head that is allowed before the next sorting.
                    bool visible=true;
                    for(int i=0;i<4 && visible;i++) visible=frustum[i].GetDistanceToPoint(centre)>-piece.Radius-.5f-.14f*distance;
                    // The pilot faces the bow while the crane looks down behind
                    // the cabin. Keep the parts under its lens in the draw list.
                    if(!visible && !(shown.heron && distance<24)) continue;
                    int level=seen<13?0:seen<46?1:2;
                    var item=piece;
                    if(glass) item.Room.z=piece.NearLamp?Lerp(.11f*amber,.34f,InverseLerp(60,90,distance)):0;
                    if(piece.Part==Part.Pane && seen<20 && Frosted(v.Site,piece.Key))
                    {
                        HomeParts.PrepareFrost();
                        item.Room.w=-1;
                    }
                    // A post has equal light on both sides. Mark the ones seen
                    // from indoors so HullSurface can sample inside the joint.
                    if(room>=0 && (piece.Part is Part.Post or Part.FieldPost) && piece.Room.x>0) item.Room.z=1;
                    if(piece.Dark) item.Room.w=2;
                    Vector4 opening=default;
                    if(piece.Fitting==0 && piece.Part is Part.Deck or Part.Wall or Part.Window or Part.Door or Part.Leaf or Part.Roof
                        or Part.FieldWall or Part.FieldFloor or Part.FieldDoor or Part.FieldRoof or Part.FieldLeaf)
                        daylight.TryGetValue(piece.Key,out opening);
                    Push(solid,(int)piece.Part*HomeParts.Levels+level,pose,item,opening);
                }
            }
        }

        // An eye in low sun sees a lit room far brighter than the numbers say. By
        // day the lamps hardly show, at night they need no help, and inside the
        // light is what it is.
        float warmth, amber;
        void Evening()
        {
            // The panes themselves glow a little from the first shadows until morning.
            float up=game.Sun.Direction.y, late=Gas!=null?0:1-SmoothStep(0,1,InverseLerp(.22f,.6f,up)), low=late*SmoothStep(0,1,InverseLerp(-.14f,-.02f,up));
            if(Abs(low-warmth)<.002f && Abs(late-amber)<.002f) return;
            warmth=MoveTowards(warmth,low,Time.deltaTime*1.5f);
            amber=MoveTowards(amber,late,Time.deltaTime*1.5f);
            Shader.SetGlobalFloat("_HomeEvening",warmth);
            edition++;
        }

        static bool Frosted(HomeSite site,ushort key)
        {
            for(int side=0;side<2;side++)
            {
                if(!HomeShape.Beside(key,side,out var cell) || !site.Cells.TryGetValue(cell,out var room)) continue;
                var gas=site.Air.At(room);
                if(gas is not { Cooling:true, Blocked:false, Target:>0 and <=10, Celsius:<=10 }) continue;
                var centre=HomeShape.Centre(key)+Vector3.up*1.5f;
                if((site.Fittings[gas.Heater].Position-centre).sqrMagnitude<2.6f*2.6f) return true;
            }
            return false;
        }

        // Real lamps go out beyond ninety metres. The windows keep their light.
        static bool NearLamp(HomeSite site,Vector3 pane)
        {
            foreach(var f in site.Fittings.Values)
                if(f.Kind==HomeKind.Lamp && (f.State&HomeFitting.On)!=0 && (f.Position-pane).sqrMagnitude<64) return true;
            return false;
        }

        // Walls swing up from the deck, roofs swing over and floors roll out.
        // The skin of a frame comes from outside, so it goes through nobody in the room.
        static Matrix4x4 Fold(HomeSite site,in Piece piece,(float start,float length) rise,bool skin)
        {
            float t=Clamp01((Time.time-rise.start)/rise.length);
            if(t<=0 && (Time.time<rise.start || !skin || HomeShape.Slot(piece.Key)==HomeShape.Floor)) return Matrix4x4.TRS(piece.Centre,Quaternion.identity,Vector3.zero);
            // Quick, then a short settle, like something heavy dropping home.
            float s=1-Pow(1-t,3);
            s+=.02f*Sin(t*PI)*Sin(t*9);
            var at=HomeShape.Centre(piece.Key);
            site.Parts.TryGetValue(piece.Key,out var part);
            if(HomeShape.Slot(piece.Key)==HomeShape.Floor)
            {
                if(piece.Part is Part.Leg or Part.Pad or Part.Downpipe or Part.Cowl or Part.Hatch) return s<.7f?Matrix4x4.TRS(at,Quaternion.identity,Vector3.zero):piece.Pose;
                bool roof=part.Kind is HomeKind.Roof or HomeKind.FieldRoof;
                var hinge=at+new Vector3(0,0,-1.5f);
                var fold=roof?Matrix4x4.TRS(hinge,Quaternion.Euler(-80*(1-s),0,0),Vector3.one)*Matrix4x4.Translate(-hinge)
                    :Matrix4x4.TRS(hinge,Quaternion.identity,new Vector3(1,1,Max(.02f,s)))*Matrix4x4.Translate(-hinge);
                return fold*piece.Pose;
            }
            return Hinge(part,skin,s)*piece.Pose;
        }

        static Matrix4x4 Hinge(in HomePart part,bool skin,float raised)
        {
            var at=HomeShape.Centre(part.Key);
            float yaw=HomeShape.Slot(part.Key)==HomeShape.West?90:0;
            float side=part.Is(HomePart.Flipped)!=skin?-1:1;
            var up=Quaternion.Euler(0,yaw,0);
            return Matrix4x4.TRS(at,up*Quaternion.Euler(side*88*(1-raised),0,0)*Quaternion.Inverse(up),Vector3.one)*Matrix4x4.Translate(-at);
        }

        static void Push(Batch[] set,int index,in Matrix4x4 pose,in Piece piece,Vector4 opening=default)
        {
            var b=set[index]??=new Batch();
            if(b.Count==b.Pose.Length) b.Grow();
            b.Pose[b.Count]=pose;
            b.Shift[b.Count]=piece.Shift;
            b.Room[b.Count]=piece.Room;
            if(opening.w!=0) b.Daylight??=new Vector4[b.Pose.Length];
            if(b.Daylight!=null) b.Daylight[b.Count]=opening;
            b.Fresh=true;
            b.Count++;
        }

        // Exercise the actual instanced passes on separate covered frames. The
        // placement preview uses a different shader and cannot warm these.
        internal static void RehearseShelter(Camera eyes,bool glass)
        {
            var part=glass?Part.LeafGlass:Part.FieldWall;
            var batch=new Batch { Count=1 };
            var eye=eyes.transform;
            batch.Pose[0]=Matrix4x4.TRS(eye.position+eye.forward*2-eye.up,eye.rotation,Vector3.one);
            batch.Room[0]=new Vector4(0,0,0,1);
            Emit(batch,(int)part*HomeParts.Levels,false);
            if(!glass) Emit(batch,(int)part,true);
        }

        static void Emit(Batch b,int index,bool shadow)
        {
            if(b==null || b.Count==0) return;
            if(shadow)
            {
                var shadows=new RenderParams(HomeParts.Caster) { shadowCastingMode=ShadowCastingMode.ShadowsOnly, receiveShadows=false, layer=Sightlines.Landscape };
                for(int from=0;from<b.Count;from+=Batched)
                    Graphics.RenderMeshInstanced(shadows,HomeParts.Shade((Part)index),0,b.Pose,Min(Batched,b.Count-from),from);
                return;
            }
            var part=(Part)(index/HomeParts.Levels);
            var look=new RenderParams(HomeParts.Clear(part)?HomeParts.Pane:HomeParts.Solid) { shadowCastingMode=ShadowCastingMode.Off, receiveShadows=true, renderingLayerMask=1|OwnLayer, layer=Sightlines.Landscape };
            for(int from=0;from<b.Count;from+=Batched)
            {
                look.matProps=b.Block(from/Batched);
                Graphics.RenderMeshInstanced(look,HomeParts.Of(part,index%HomeParts.Levels),0,b.Pose,Min(Batched,b.Count-from),from);
                if(part!=Part.FrameDeck) continue;
                var plate=new RenderParams(HomeParts.Grating) { shadowCastingMode=ShadowCastingMode.Off, receiveShadows=true, renderingLayerMask=1|OwnLayer, layer=Sightlines.Landscape };
                Graphics.RenderMeshInstanced(plate,HomeParts.Plate,0,b.Pose,Min(Batched,b.Count-from),from);
            }
            b.Fresh=false;
        }

        internal void Preview(Part part,in Matrix4x4 pose,bool refused)
        {
            if(!SystemInfo.supportsInstancing) return;
            HomeParts.Load();
            ghost[0]=pose;
            // An outline round every bar of a grating would be a net and not a floor.
            var mesh=HomeParts.Of(part,part==Part.FrameDeck?2:1);
            float gone=0;
            if(refused)
            {
                // What cannot be set here never stands between the eye and the way out.
                // A place that fits is always shown whole.
                var eye=game.eyes.transform.position;
                var nearest=pose.MultiplyPoint3x4(mesh.bounds.ClosestPoint(pose.inverse.MultiplyPoint3x4(eye)));
                gone=1.01f*InverseLerp(1,.4f,Vector3.Distance(eye,nearest));
            }
            verdict[0]=new Vector4(refused?1:0,gone,0,0);
            preview??=new MaterialPropertyBlock();
            preview.SetVectorArray("_HomeRoom",verdict);
            var look=new RenderParams(HomeParts.Ghost) { matProps=preview, shadowCastingMode=ShadowCastingMode.Off, receiveShadows=false };
            Graphics.RenderMeshInstanced(look,mesh,0,ghost,1);
        }

        struct Bulb
        {
            internal int Id;
            internal float Distance, Power, Range, Rank, Spill;
            internal Vector3 At, Way;
            internal bool Caged;
            internal bool Inside; // In the room the player is in
            internal Color? Tint; // Defaults to the warm lamp colour
        }

        // One light of the pool and the bulb it stands for at the moment.
        sealed class Glim
        {
            internal Light Light;
            internal int Id=-1;
            internal float On;
            internal Bulb Bulb;
        }

        void Hang(View v,in Piece piece,in Matrix4x4 frame,float distance,int room)
        {
            if(distance>90) return;
            // A bulb outside the picture can still light something in it.
            var centre=frame.MultiplyPoint3x4(piece.Centre);
            for(int i=0;i<4;i++)
                if(frustum[i].GetDistanceToPoint(centre)<-11-piece.Radius-.5f-.14f*distance) return;
            var pose=frame*piece.Pose;
            bool lens=piece.Part==Part.Lens;
            var b=new Bulb
            {
                Caged=lens, Tint=lens?null:new Color(1,.96f,.89f),
                Id=v.Site.Id<<18|(lens?piece.Fitting:1<<16|piece.Key)<<1, Distance=distance, Power=lens?24:6, Range=lens?11:8,
                At=pose.MultiplyPoint3x4(lens?new Vector3(0,0,.11f):new Vector3(0,2.22f,.2f)),
                Way=pose.MultiplyVector(lens?new Vector3(0,-.28f,1):new Vector3(0,-.55f,1)).normalized,
                Inside=room>=0 && RoomAt(v.Site,piece.Pose.MultiplyPoint3x4(lens?new Vector3(0,0,.3f):new Vector3(0,1.2f,.6f)))==room
            };
            if(lens && v.Site.Fittings.TryGetValue(piece.Fitting,out var lamp) && lamp.PathLamp)
            {
                b.Power=3;
                b.Range=3.6f;
                b.Tint=new Color(1,.92f,.81f);
                b.Way=pose.MultiplyVector(new Vector3(-.45f,0,1)).normalized;
                // Keep the other pairs lighting the deck through the existing fill pool.
                b.Inside=true;
            }
            Consider(b);
            if(lens) return;
            b.Id|=1; b.Tint=null; b.Distance+=4; b.Power=12; b.Range=7; b.Inside=false;
            // HullSurface samples light 10 cm beyond the outer skin. At the lens
            // that leaves only the steep sides of the quilt facing the light.
            // Stand the porch beam clear of the folds and aim down at the step.
            b.At=pose.MultiplyPoint3x4(new Vector3(0,2.2f,-.72f));
            b.Way=pose.MultiplyVector(new Vector3(0,-1,-.08f)).normalized;
            Consider(b);
        }

        // The wall around a heater glows, and a cooler sheds a pale light on its rime.
        // It throws no shadow, so it takes no lamp's place and reaches only this room.
        void Ember(View v,in Piece piece,in Matrix4x4 frame,float distance)
        {
            if(distance>45) return;
            bool hot=piece.Part==Part.Rods;
            Keep(embers,Embers,new Bulb
            {
                Id=v.Site.Id<<18|piece.Fitting<<1, Distance=distance, Rank=distance, Power=hot?2.2f:1.5f, Range=hot?3.4f:3,
                At=(frame*piece.Pose).MultiplyPoint3x4(new Vector3(0,-.02f,.56f)), Way=Vector3.down,
                Tint=hot?new Color(1,.45f,.17f):new Color(.62f,.82f,1)
            });
        }

        static int RoomAt(HomeSite site,Vector3 local) =>
            HomeShape.CellAt(local,out var cell) && site.Cells.TryGetValue(cell,out var room) ? room.Id : -1;

        // The two nearest lamps light everything and throw shadows. Without them
        // a light shines through walls, so the other lamps of the player's own
        // room light only the parts of the home. Which lamp has which light may
        // change with every step. Each comes and goes in time, never by how
        // near the others are, or a lamp in every corner would leave the
        // middle of the room dark.
        const int Casts=2, Fills=8, Embers=4;
        const float Hold=1.5f, Fade=3;

        // Keep only the lights the pools can use, once per view change.
        void Consider(Bulb b)
        {
            b.Rank=b.Distance-(Find(casting,b.Id)?.On>0?Hold:0);
            b.Spill=b.Inside ? (b.Caged ? .06f : .16f) : 0;
            Keep(nearest,Casts,b);
            if(b.Inside)
            {
                // Stand the room light clear of the cage so it can wash the mounting wall.
                // The shelter door beam grazes the quilt on both sides. Return some
                // light from farther inside the room so it reaches into the seams.
                b.At+=b.Way*(b.Caged ? .36f : 1.1f);
                Keep(indoor,Fills,b);
            }
        }

        static void Keep(List<Bulb> list,int limit,in Bulb bulb)
        {
            int i=list.Count;
            while(i>0 && list[i-1].Rank>bulb.Rank) i--;
            if(i==limit) return;
            if(list.Count==limit) list.RemoveAt(limit-1);
            list.Insert(i,bulb);
        }

        void Shine()
        {
            if(order.Count==0 || game.InOrbit) { nearest.Clear(); indoor.Clear(); embers.Clear(); }
            float dt=Min(.05f,Time.unscaledDeltaTime)*Fade;
            Tend(casting,nearest,dt,true);
            Tend(filling,indoor,dt,false);
            Tend(heating,embers,dt,false);
        }

        static Glim Find(Glim[] pool,int id)
        {
            foreach(var g in pool) if(g!=null && g.Id==id) return g;
            return null;
        }

        void Tend(Glim[] pool,List<Bulb> bulbs,float dt,bool shadows)
        {
            foreach(var g in pool) if(g!=null) g.Bulb.Inside=false; // Wanted again below
            foreach(var b in bulbs)
            {
                var g=Find(pool,b.Id);
                for(int k=0;g==null && k<pool.Length;k++)
                    if((pool[k]??=new Glim()).On<=0) { g=pool[k]; g.Id=b.Id; }
                if(g==null) continue; // The next to go out makes room
                g.Bulb=b;
                g.Bulb.Inside=true;
            }
            foreach(var g in pool)
            {
                if(g==null) continue;
                g.On=MoveTowards(g.On,g.Bulb.Inside?1:0,dt);
                // Both lights of one lamp together always give the light of one.
                float beam=1-g.Bulb.Spill;
                float share=shadows?beam:1-beam*(Find(casting,g.Id)?.On??0);
                float power=g.On*g.Bulb.Power*InverseLerp(90,60,g.Bulb.Distance)*share;
                if(g.On<=0) g.Id=-1;
                if(!g.Light)
                {
                    if(power<=0) continue;
                    g.Light=Lamp(shadows);
                }
                if(g.Light.enabled!=power>0) g.Light.enabled=power>0;
                g.Light.intensity=power;
                g.Light.range=g.Bulb.Range;
                g.Light.type=shadows?LightType.Spot:LightType.Point;
                g.Light.spotAngle=g.Bulb.Caged?166:146;
                g.Light.color=g.Bulb.Tint??HomeParts.Warm;
                g.Light.transform.SetPositionAndRotation(g.Bulb.At,Quaternion.LookRotation(g.Bulb.Way));
            }
        }

        Light Lamp(bool shadows)
        {
            var lamp=new GameObject("Home light").AddComponent<Light>();
            lamp.transform.SetParent(Root,false);
            lamp.spotAngle=146;
            lamp.innerSpotAngle=70;
            var data=lamp.GetUniversalAdditionalLightData();
            if(!shadows) { data.renderingLayers=OwnLayer; return lamp; }
            lamp.shadows=LightShadows.Soft;
            lamp.shadowNearPlane=.12f;
            lamp.shadowBias=.5f;
            lamp.shadowNormalBias=.4f;
            data.usePipelineSettings=false;
            data.customShadowLayers=true;
            data.shadowRenderingLayers=HullFinish.Default|HullFinish.Sunlit;
            data.additionalLightsShadowResolutionTier=UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierHigh;
            return lamp;
        }
    }
}
