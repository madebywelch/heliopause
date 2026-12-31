using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace Heliopause
{
    // The numbers that Tools/Blender/dray/table.py writes beside a hull: what
    // moves and how, what is solid, where it touches the ground and where it
    // breathes. Field names are those of the file. Metres and degrees in ship
    // axes, with every body in its parked pose.
    [Serializable]
    public sealed class ShipPlan
    {
        [Serializable] public sealed class Body
        {
            public string name,kind,parent,role,toward,mate,room;
            public Vector3 pivot,axis,point;
            public float min,max,rest;
        }

        // A box, or a capsule whose size is its radius, height and radius.
        [Serializable] public sealed class Solid
        {
            public string name,shape,body,use,room;
            public Vector3 center,size;
            public Quaternion rotation;
            internal Bounds Box => new(center,size);
        }

        [Serializable] public sealed class Leg
        {
            public string name,tube,piston,foot,linkUpper,linkLower;
            public Vector3 sole,socket,ankle;
            public float footRadius,unloadedTravel,bumpTravel,retract,tilt,loadEmpty,linkLength;
            // Degrees that it swings in from where it stands, on a hull whose legs turn.
            public float stowed;
        }

        [Serializable] public sealed class Outlet
        {
            public string name,body;
            public float ratedKN,radius;
            public Vector3 point,axis,arm;
        }

        // Where a control sits on its wall, and the way it faces.
        [Serializable] public sealed class Panel
        {
            public Vector3 position,normal;
            public string name,body;
            public string[] moves;
        }

        [Serializable] public sealed class Opening
        {
            // Channel is what moves the leaf on a hull that is driven by channels.
            public string name,body,channel;
            public Vector3 center,size;
            public Panel[] panels;
        }

        // Boxes that together fill a room with air. ShipAir knows which of its rooms each one lies in.
        [Serializable] public sealed class Space { public string name; public Solid[] boxes; }

        [Serializable] public sealed class Fold { public float t,inner,outer,bridge; }
        [Serializable] public sealed class Gate { public Vector3 hinge,toe; public float slope,width; public Fold[] schedule; }
        [Serializable] public sealed class Flight
        {
            public string body;
            public Vector3 top,foot;
        }
        [Serializable] public sealed class Weight { public Vector3 centreEmpty; }
        [Serializable] public sealed class Screen
        {
            public string name,page,body;
            public Vector3 center,right,up,normal;
            public float width,height;
        }

        [Serializable] public sealed class Lamp
        {
            public string kind,label,body,circuit,finish;
            public Vector3 position,direction;
            public float cone,kilolumen;
        }

        // Rungs from the ground to a deck on top.
        [Serializable] public sealed class Ladder { public string name,body; public Vector3 foot,top; }

        // A place for a hand, and the body that it moves.
        [Serializable] public sealed class Touch
        {
            public string name,label,room,kind,body;
            public Vector3 grip;
        }

        // Touch plates that work the ship from her rooms, see TouchBoard. The ones of
        // doors and ramps stand at their openings. up is the top of the symbols.
        [Serializable] public sealed class Plate
        {
            public string name,body;
            public Vector3 center,normal,up;
            public string[] fields;
        }

        // An open bay in the belly with slings under it. The eyes are in pairs, starboard first:
        // one for each sling across from aft to fore, and the last two for those along her.
        [Serializable] public sealed class Tray { public Vector3 center,size; }
        [Serializable] public sealed class Slings
        {
            public Vector3[] eyes;
            public Tray tray;
            // Cases come in on the side without the door. Half the width of the hull beside
            // the bay, and level ground under her empty legs.
            internal int Side {get;private set;}
            internal float Flank {get;private set;}
            internal float Ground {get;private set;}
            internal Slings Fit(ShipPlan plan,int door)
            {
                (Side,Ground)=(-door,plan.legs[0].sole.y);
                foreach(var box in plan.Hull)
                    if(box.max.z>tray.center.z-tray.size.z*.5f && box.min.z<tray.center.z+tray.size.z*.5f && box.min.y<Ground+2)
                        Flank=Mathf.Max(Flank,Mathf.Max(box.max.x,-box.min.x));
                return this;
            }
            // Cases beside each other in one sling, the first at the far side. Pitch leaves a finger between them.
            internal const int Abreast=4, Most=CourierManifest.Limit;
            const float Pitch=.30f;
            internal int Rows => eyes.Length/2-2;
            internal int Count => Mathf.Min(Most,Rows*Abreast);
            internal float Roof => tray.center.y+tray.size.y*.5f;
            internal float Rim => tray.center.y-tray.size.y*.5f;
            internal float Row(int i) => eyes[2*i].z;
            // The middle of a case that hangs there.
            internal Vector3 Place(int i) => new(Side*Pitch*(i%Abreast-(Abreast-1)*.5f),Roof-.02f-.195f,Row(i/Abreast));
        }
        // The ends of an open clothes rail. Enclosed closets use their own frame.
        [Serializable] public sealed class Rack { public Vector3[] pegs; }
        public Rack suits;
        public Slings slings;
        // Toilet, basin and shower, see Washroom. seat is the middle of the rim and yaw
        // the way one sits on it, 0 ahead. The water of the basin falls from its spout to
        // the drain. Without a head there is no shower, and no sheets that its spray wets.
        [Serializable] public sealed class Sheet { public Vector3 low,across,up; public bool floor; }
        [Serializable] public sealed class Wash
        {
            public string body;
            public Vector3 seat,drain,head;
            public float yaw,fall,floor;
            public Sheet[] sheets;
            internal bool Shower => head!=Vector3.zero;
        }

        public Body[] bodies;
        [SerializeField] Wash washroom;
        // The reader makes an empty one where the file has none.
        internal Wash Washroom => washroom is { fall:>0 } ? washroom : null;
        public Panel[] panels;
        public Plate[] touchPlates;
        public Touch[] touch;
        public Solid[] colliders,sweep,underside;
        public Leg[] legs;
        public Outlet[] main,lift,jets;
        public Opening[] openings;
        public Space[] rooms;
        public Gate ramp;
        public Flight stair;
        internal bool FoldingSteps => stair?.body=="Steps";
        public Weight balance;
        public Screen[] screens;
        public Lamp[] lamps;
        // Only the hauler's screens stand elsewhere than her model has them.
        internal DrayBinnacle Binnacle { get; private set; }
        public Ladder[] ladders;

        internal const string Stair="Stair";

        // Read once. The tables never change while the game runs.
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        static readonly Dictionary<string,Task<ShipPlan>> known=new();
        internal static bool Known(string name) => known.ContainsKey(name);

        // A name without a table is a broken build, not a ship without parts.
        internal static ShipPlan Load(string name)
        {
            if(!known.TryGetValue(name,out var ready)) known[name]=ready=Task.FromResult(Parse(name,Text(name,Resources.Load<TextAsset>(name))));
            return ready.GetAwaiter().GetResult();
        }

        // The same on a worker, for a file that is in memory already.
        internal static void Read(string name,TextAsset text)
        {
            if(known.ContainsKey(name)) return;
            string json=Text(name,text);
            known[name]=Task.Run(()=>Parse(name,json));
        }

        // For a worker to wait on.
        internal static Task<ShipPlan> Reading(string name)
        {
            if(!known.ContainsKey(name)) Load(name);
            return known[name];
        }

        static string Text(string name,TextAsset text)
        {
            if(!text) throw new System.IO.FileNotFoundException($"Missing Resources/{name}.json");
            string json=text.text;
            Resources.UnloadAsset(text);
            return json;
        }

        static ShipPlan Parse(string name,string json)
        {
            var plan=JsonUtility.FromJson<ShipPlan>(json);
            if(plan.bodies is not {Length:>0} || plan.colliders is not {Length:>0} || plan.sweep is not {Length:>0} || plan.legs is not {Length:4})
                throw new System.IO.InvalidDataException($"{name}.json has no bodies, solids or legs. Run Tools/Blender/dray/export.py");
            // Dray and Turnstone now use a ladder. Keep the folding treads on Swift.
            plan.colliders=Array.FindAll(plan.colliders,s=>s.body!=Stair);
            if(name==ShipType.Heron.Plan) plan.ConnectPanels();
            if(name==ShipType.Dray.Plan) plan.Binnacle=new(plan,ShipType.Dray.Deck.Helm+ShipType.Dray.Deck.Eye);
            return plan;
        }

        // Heron draws one table of fittings for the lock and its two faces, the store and the lamps.
        void ConnectPanels()
        {
            foreach(var opening in openings)
            {
                opening.panels=Array.FindAll(panels,p=>Array.IndexOf(p.moves,opening.channel)>=0);
                if(opening.panels.Length!=2) throw new System.IO.InvalidDataException($"Expected controls on both sides of {opening.name}");
                // The store is now the wardrobe. The controls stay on its aisle jamb.
                if(opening.channel=="store door") opening.panels=Array.FindAll(opening.panels,p=>p.normal.x<0);
            }
            var lights=new List<Plate>();
            foreach(var p in panels)
            {
                if(!p.moves[0].StartsWith("lamp ",StringComparison.Ordinal) || p.moves[0]=="lamp bunk") continue;
                var (center,normal,moves)=(p.position,p.normal,p.moves);
                // The wardrobe and reading lamps share a plate beside the ladder.
                if(p.moves[0]=="lamp store")
                {
                    var jamb=Door("Store door").panels[0];
                    center=new(jamb.position.x,p.position.y,jamb.position.z);
                    normal=jamb.normal;
                    moves=new[]{"lamp store","lamp bunk"};
                }
                lights.Add(new Plate { name=p.name,body=p.body,center=center,normal=normal,up=Vector3.up,
                    fields=Array.ConvertAll(moves,lamp=>lamp switch
                    {
                        "lamp cab"=>"lamps","lamp bench"=>"lamps table","lamp lock"=>"lamps lock",
                        "lamp store"=>"lamps store","lamp bunk"=>"reading",
                        _=>throw new System.IO.InvalidDataException($"Unknown lamp control {lamp}")
                    }) });
            }
            touchPlates=lights.ToArray();
        }

        internal T Find<T>(T[] table,Predicate<T> match,string what) where T:class =>
            Array.Find(table,match) ?? throw new System.IO.InvalidDataException($"Ship plan has no {what}");
        internal Opening Door(string name) => Find(openings,o=>o.name==name,name);

        // Nobody may change them.
        Bounds[] hull;
        internal Bounds[] Hull => hull??=Boxes(sweep);

        static Bounds[] Boxes(Solid[] solids) => Array.ConvertAll(solids,s=>s.Box);

        // What ground, sea and other hulls meet. A corner inside another box
        // can never be the first to touch, so only the others bear.
        internal KestrelHull.Form Form(float keel)
        {
            var hull=Hull;
            var low=Boxes(underside);
            // The first bearing answers for the middle of the ship.
            var bearings=new List<Vector3>{ new(0,-keel,0) };
            void Corners(Bounds box,bool all)
            {
                for(int i=0;i<(all?8:4);i++)
                {
                    var p=new Vector3((i&1)==0?box.min.x:box.max.x,(i&4)==0?box.min.y:box.max.y,(i&2)==0?box.min.z:box.max.z);
                    if(bearings.Exists(q=>(q-p).sqrMagnitude<.12f*.12f)) continue;
                    if(!Array.Exists(hull,b=>Inside(b,p))) bearings.Add(p);
                }
            }
            foreach(var strip in low) Corners(strip,false);
            foreach(var box in hull) Corners(box,true);
            return new(hull,Array.Empty<Bounds>(),low,bearings.ToArray(),keel);
        }

        static bool Inside(Bounds box,Vector3 p)
        {
            box.Expand(-.02f);
            return box.Contains(p);
        }
    }
}
