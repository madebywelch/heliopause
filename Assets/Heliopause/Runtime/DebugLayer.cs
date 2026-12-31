using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class FaunaField
    {
        internal float Floor(int index) => animals[index].ground;

        // Of a possible hundred, how sure it is that something is wrong.
        internal int Wary(int index) => Mathf.RoundToInt(100*animals[index].mind.suspicion);

        // What anyone can read off an animal: 0 has noticed nothing, .5 is uneasy,
        // warned by a call or looks where a neighbour looks, 1 has it in its eyes. A
        // hunter lurks at .5 and rushes at 1. From the pose and what there is to notice,
        // which guests know too, so they see the same colours as the host.
        internal float Mood(int index)
        {
            ref readonly var p=ref animals[index].pose;
            if(p.Dead) return 0;
            if(p.Predator) return p.Hunt switch { HuntPhase.Stalking or HuntPhase.Waiting=>.5f, HuntPhase.Pursuing or HuntPhase.Pouncing=>1, _=>0 };
            if(p.Focus==Vector2.zero || !p.Running && p.Act!=FaunaAct.Watch) return p.Running?.5f:0;
            foreach(ref readonly var cry in Cries)
                if(cry.id!=0 && cry.id!=p.Id && cry.age<5 && (To(in p,cry.east,cry.north)-p.Focus).sqrMagnitude<6*6) return .5f;
            return p.Running || MakesOut(in p,p.Focus)?1:.5f;
        }

        // Could it see who is there from where it stands? A little past the edge it still
        // holds on to one it knows. It may also stare at a place where nobody is any more.
        bool MakesOut(in FaunaContact p,Vector2 at)
        {
            float d=at.magnitude;
            for(int c=0;c<cueCount;c++)
            {
                if(cues[c].Kind is not (FaunaCueKind.Person or FaunaCueKind.Trike)) continue;
                if((To(in p,cues[c].East,cues[c].North)-at).sqrMagnitude>3*3) continue;
                float look=FaunaTemper.Of(p.Species).Look*(cues[c].Kind==FaunaCueKind.Trike?2:1);
                return d<1.15f*look*Share(in p,c,Downwind(at,d))*FaunaSight.See(in p,at,bearers[c].stir);
            }
            for(int i=0;i<Count;i++)
                if(animals[i].pose.Predator && (Offset(in p,in animals[i].pose)-at).sqrMagnitude<5*5) return FaunaSight.See(in p,at,1)>0;
            return false;
        }

        // Metres at which it would make you out as you carry yourself now, and would
        // run from you. Both hold for whatever lies ahead of its nose. A hunter picks
        // her prey at one distance all over her field, and runs from nobody by eye.
        internal float Eyeshot(int index,out float flight,out bool low)
        {
            ref readonly var p=ref animals[index].pose;
            (flight,low)=(0,false);
            if(p.Predator) return Ken;
            var temper=FaunaTemper.Of(p.Species);
            float clear=FaunaSight.Clear(in p),share=clear*Fear(p.Trust)*(Night?.75f:1),pursuit=1;
            if(cueCount>0 && cues[0].Id==1)
            {
                var to=To(in p,cues[0].East,cues[0].North);
                share=clear*Share(in p,0,Downwind(to,to.magnitude));
                low=bearers[0].low;
                if(!p.Running) pursuit=Pursuit(in p,0,to);
            }
            flight=temper.Leave*share*(low?clear:1)*pursuit;
            return temper.Look*share;
        }

        // The standing body as drawn, before its scale.
        internal Bounds Body(int index) => models.RestBounds(animals[index].pose.Species);

        // Remaining waypoints of the plan this animal is walking, next first.
        internal int Route(int index,(double east,double north)[] into)
        {
            ref readonly var a=ref animals[index];
            if(a.trail==null) return 0;
            int n=Mathf.Min(a.trail.count,into.Length);
            for(int i=0;i<n;i++)
            {
                var p=a.trail.points[a.trail.count-1-i];
                into[i]=(a.trail.east+p.x,a.trail.north+p.y);
            }
            return n;
        }
    }

    public sealed partial class MarineField
    {
        // Height of a swimmer in the same datum as the ground.
        internal float Level(int index) => animals[index].y;
    }

    // What the game is thinking, drawn over what it shows. P turns it on for
    // a playtester who needs to say which sound or which animal they mean.
    public sealed partial class Instruments
    {
        const float Watch=140, Foresight=2, TrackStep=.5f;
        const int Watched=12, TrackLength=40;
        public bool Overlay { get; private set; }
        public int SoundMarks { get; private set; }
        public int AnimalMarks { get; private set; }

        sealed class Track
        {
            internal readonly (double east,double north,float level)[] steps=new (double,double,float)[TrackLength];
            internal int count;
            internal float seen, read, mood;
            internal string label;
        }

        // One animal of the land or the sea, as the layer draws it.
        struct Creature
        {
            internal bool sea, hunter;
            internal int index;
            internal uint quarry;
            internal string name, activity;
            internal Vector3 at, forward, up, centre, half;
            internal float speed, metres;
        }

        struct Caption
        {
            internal Rect box;
            internal string label;
            internal Color color;
            internal Vector2 pin;
        }

        readonly Dictionary<(uint id,bool sea),Track> tracks=new();
        readonly List<(uint,bool)> lost=new();
        readonly List<Caption> captions=new();
        readonly List<(Vector2 at,Color color)> dots=new();
        readonly List<(Vector2 from,Vector2 to,Color color,float width)> lines=new();
        readonly List<(float metres,int index)> nearest=new();
        readonly HashSet<uint> named=new(); // Herds that have their one name plate
        readonly List<(Vector3 at,string label,Color color)> plates=new();
        readonly (double east,double north)[] route=new (double,double)[24];
        readonly Vector3[] cage=new Vector3[8];
        readonly GUIContent measured=new();
        Material stylus;
        Matrix4x4 lens;
        Quaternion deck;
        string place="";
        float nextStep;
        // The field of view of the one that is looked at follows the ground.
        const int Spokes=48, Rings=4;
        static readonly Vector2[] Compass=Round();
        static Vector2[] Round()
        {
            var all=new Vector2[Spokes];
            for(int i=0;i<Spokes;i++) all[i]=new(Mathf.Sin(i*(2*Mathf.PI/Spokes)),Mathf.Cos(i*(2*Mathf.PI/Spokes)));
            return all;
        }
        readonly float[] relief=new float[Spokes*Rings];
        readonly (Vector3 at,Color color)[] spoke=new (Vector3,Color)[2*(Rings+1)];
        readonly List<(Vector3 at,Color color)> fans=new();
        uint studied;
        int surveyed;
        static readonly Color calm=new(.50f,.95f,.76f), uneasy=new(1,.82f,.22f), alarmed=new(1,.28f,.42f), faint=CabinLight.Alpha(CabinLight.Porcelain,.30f);
        readonly Color past=CabinLight.Alpha(CabinLight.Cabin,.55f), plan=CabinLight.Alpha(CabinLight.Sounding,.90f), ghost=CabinLight.Alpha(CabinLight.Sounding,.38f),
            threat=CabinLight.Flare;

        // Names and frame rate, then the full layer, then a clear view.
        void ToggleLayer()
        {
            (ShowFps,Overlay)=Overlay ? (false,false) : ShowFps ? (true,true) : (true,false);
            report=Overlay;
            nextListen=0;
            if(!Overlay) tracks.Clear();
        }

        // Read off the screen or the log, it takes someone back to this spot.
        void Survey()
        {
            var offset=game.Rotation*game.transform.position;
            var air=game.weather.LocalAir;
            string spot=game.Outside ? "outside" : game.AirRoom switch
            {
                ShipAir.Room.WetRoom when game.ObservedHull.UtilityRoom => "utility room",
                var room => room.ToString().ToLowerInvariant()
            };
            double east=game.Latitude*OceanWorld.Radius+offset.x, north=game.SurfaceAngle*OceanWorld.Radius+offset.z;
            place=FormattableString.Invariant($"{OceanWorld.Name(OceanWorld.World)}   east {east:F0}   north {north:F0}   ")+
                FormattableString.Invariant($"height {game.Altitude+offset.y:F0} m   {spot}   wind {air.Wind.magnitude:F0} m/s   rain {100*air.Rain:F0} %");
        }

        // One line in the log for each time the layer opens, so a report such
        // as "it sounds like fire here" can be matched to a place and a clip.
        void Report()
        {
            var line=new StringBuilder("LAYER ").Append(place);
            foreach(var h in heard)
                if(h.level>0) line.AppendFormat(CultureInfo.InvariantCulture,", {0} {1:F3}",h.name,h.level);
            Debug.Log(line.ToString());
        }

        void Follow(uint id,bool sea,double east,double north,float height)
        {
            if(!tracks.TryGetValue((id,sea),out var t)) tracks[(id,sea)]=t=new Track();
            t.steps[t.count++%TrackLength]=(east,north,height);
            t.seen=Time.time;
        }

        void FollowTracks()
        {
            if(!Overlay || Time.time<nextStep) return;
            nextStep=Time.time+TrackStep;
            for(int i=0;i<(game.Fauna?.Count??0);i++) Follow(game.Fauna[i].Id,false,game.Fauna[i].East,game.Fauna[i].North,game.Fauna.Floor(i));
            for(int i=0;i<(game.Marine?.Count??0);i++) Follow(game.Marine[i].Id,true,game.Marine[i].East,game.Marine[i].North,game.Marine.Level(i));
            lost.Clear();
            foreach(var pair in tracks) if(Time.time-pair.Value.seen>2) lost.Add(pair.Key);
            foreach(var id in lost) tracks.Remove(id);
        }

        Rect WeatherReading(float w)
        {
            if(!Overlay || game.damage.Surveying) return default;
            float width=Width(place);
            return new Rect(w-216-width,6,width,26);
        }

        void DrawLayer(float w,float h)
        {
            SoundMarks=AnimalMarks=0;
            var weather=WeatherReading(w);
            if(weather.width==0) return;
            captions.Clear();
            dots.Clear();
            lines.Clear();
            fans.Clear();
            var cam=game.eyes;
            lens=cam.projectionMatrix*cam.worldToCameraMatrix;
            deck=Quaternion.Inverse(game.Rotation);
            if(!game.InOrbit)
            {
                DrawAnimals(false,game.Fauna?.Count??0,w,h);
                DrawAnimals(true,game.Marine?.Count??0,w,h);
                Calls();
            }
            foreach(var sound in sounding)
                if(Mark(sound.at,sound.label,water,w,h,true)) SoundMarks++;
            Paint(cam);
            Plot(w,h);
            foreach(var c in captions) Fill(c.pin.x-3,c.pin.y-3,6,6,c.color);
            foreach(var (at,color) in dots)
            {
                Fill(at.x-7,at.y-7,14,14,panel);
                Fill(at.x-5,at.y-5,10,10,color);
            }
            foreach(var c in captions)
            {
                if(c.label==null) continue;
                Fill(c.box.x,c.box.y,c.box.width,c.box.height,panel);
                Text(c.box.x+6,c.box.y-4,c.label,12,c.color,c.box.width);
            }
            Fill(weather.x,weather.y,weather.width,weather.height,panel);
            Text(weather.x+6,weather.y,place,12,frost,weather.width);
        }

        Creature Read(int i,bool sea)
        {
            if(sea)
            {
                var s=game.Marine[i];
                return new Creature { sea=true,index=i,name=s.Name,activity=s.Activity,at=s.Position,forward=s.Forward,
                    up=s.Up,centre=s.Position,half=s.Body,speed=s.Speed };
            }
            var a=game.Fauna[i];
            var body=game.Fauna.Body(i);
            var size=body.extents*a.Scale;
            var up=a.Normal;
            var ahead=Vector3.ProjectOnPlane(a.Forward,up).normalized;
            var centre=a.Position+a.Scale*(ahead*body.center.z+up*body.center.y);
            // A carcass lies on its flank.
            if(a.Dead) { size=new(size.y,size.x,size.z); centre=a.Position+ahead*(a.Scale*body.center.z)+up*size.y; }
            return new Creature { hunter=a.Predator,index=i,quarry=a.Quarry,name=a.Name,
                activity=a.Dead ? "DEAD" : $"{game.Fauna.Detector.Observe(a)}   "+(a.Predator ? "picks prey to " : $"wary {game.Fauna.Wary(i)}   sees you to ")+$"{game.Fauna.Eyeshot(i,out _,out _):0} m",at=a.Position,forward=ahead,up=up,
                centre=centre,half=size,speed=a.Dead ? 0 : a.Speed };
        }

        // Any planet position in the frame of the deck, which never moves.
        Vector3 Locate(double east,double north,float height) => deck*new Vector3((float)(east-game.Latitude*OceanWorld.Radius),
            height-game.Local.Position.y,(float)(north-game.SurfaceAngle*OceanWorld.Radius));

        void DrawAnimals(bool sea,int count,float w,float h)
        {
            var eye=game.eyes.transform.position;
            if(!sea && game.Fauna!=null)
                foreach(ref readonly var small in game.Fauna.Foragers)
                {
                    if(small.Gaze.Facing==Vector2.zero) continue;
                    var p=small;
                    p.Position=game.Fauna.BankPosition(in small);
                    p.Up=deck*Vector3.up;
                    p.Normal=deck*p.Normal;
                    View(p,-1,p.Running?1:p.Vigilance*.5f,false,w,h);
                }
            if(!sea && game.Fauna!=null)
                foreach(var bird in game.Fauna.PocketbillEyes)
                    View(bird,-1,bird.Alarm,false,w,h);
            if(!sea && game.Fauna!=null)
                foreach(var small in game.Fauna.TuftlingEyes)
                    if(small.Rest<.5f) View(small,-1,small.Alarm,false,w,h);
            if(!sea && game.Fauna!=null)
                foreach(var wing in game.Fauna.WickEyes)
                {
                    Vector3 Edge(float angle) => wing.at+wing.turn*Quaternion.Euler(0,angle,0)*Vector3.forward*WickFlight.Sight;
                    var last=wing.at;
                    for(int i=-5;i<=5;i++)
                    {
                        var next=Edge(i*WickFlight.HalfAngle/5);
                        Stroke(last,next,calm,1,w,h);
                        last=next;
                    }
                    Stroke(last,wing.at,calm,1,w,h);
                }
            nearest.Clear();
            for(int i=0;i<count;i++)
            {
                float metres=Vector3.Distance(sea ? game.Marine[i].Position : game.Fauna[i].Position,eye);
                if(metres<Watch) nearest.Add((metres,i));
            }
            nearest.Sort((a,b)=>a.metres.CompareTo(b.metres));
            // One at a time shows the whole of what it sees: the one in the middle of the view.
            named.Clear();
            plates.Clear();
            int whole=-1;
            float best=.9f;
            for(int n=0;!sea && n<Mathf.Min(nearest.Count,Watched);n++)
            {
                float ahead=Vector3.Dot((game.Fauna[nearest[n].index].Position-eye).normalized,game.eyes.transform.forward);
                if(ahead>best) (best,whole)=(ahead,nearest[n].index);
            }
            if(whole>=0) named.Add(game.Fauna[whole].Herd);
            for(int n=0;n<Mathf.Min(nearest.Count,Watched);n++)
            {
                var c=Read(nearest[n].index,sea);
                var lift=sea ? Vector3.zero : c.up*.12f;
                var start=c.at+lift;
                uint id=sea ? game.Marine[c.index].Id : game.Fauna[c.index].Id;
                if(!tracks.TryGetValue((id,sea),out var t)) continue;
                var to=start;
                for(int k=1;k<=Mathf.Min(t.count,TrackLength);k++)
                {
                    var s=t.steps[(t.count-k)%TrackLength];
                    var from=Locate(s.east,s.north,s.level)+lift;
                    Stroke(from,to,past,2,w,h);
                    to=from;
                }
                int points=sea ? 0 : game.Fauna.Route(c.index,route);
                var last=start;
                for(int k=0;k<points;k++)
                {
                    var next=Locate(route[k].east,route[k].north,game.Fauna.Floor(c.index))+lift;
                    Stroke(last,next,plan,2,w,h);
                    last=next;
                }
                if(!sea)
                {
                    t.mood=Mathf.MoveTowards(t.mood,game.Fauna.Mood(c.index),Time.unscaledDeltaTime*3);
                    View(game.Fauna[c.index],c.index,t.mood,c.index==whole,w,h);
                }
                var tone=c.hunter ? threat : frost;
                // A herd full of plates hides itself. One bears the name, the others a dot
                // in the colour of what they know.
                bool plate=sea || c.index==whole || !named.Contains(game.Fauna[c.index].Herd);
                Cage(c,Vector3.zero,plate ? tone : faint,w,h);
                if(plate && c.speed>.2f)
                {
                    var ahead=c.forward*(c.speed*Foresight);
                    Cage(c,ahead,ghost,w,h);
                    if(sea) Stroke(c.centre,c.centre+ahead,plan,2,w,h);
                }
                for(int k=0;c.quarry!=0 && k<count;k++)
                    if(game.Fauna[k].Id==c.quarry) Stroke(c.centre,game.Fauna[k].Position+game.Fauna[k].Normal,threat,2,w,h);
                var crown=c.centre+c.up*(c.half.y+.3f);
                bool shown=!sea && Dot(crown,Tint(t.mood),w,h);
                if(!plate)
                {
                    if(shown) AnimalMarks++;
                    continue;
                }
                // Numbers nobody can read at sixty a second need no new string.
                if(Time.unscaledTime>=t.read)
                {
                    t.read=Time.unscaledTime+.2f;
                    t.label=$"{c.name}   {c.activity}   {c.speed:0.0} m/s   {nearest[n].metres:0} m";
                }
                plates.Add((crown,t.label,tone));
                if(shown) named.Add(game.Fauna[c.index].Herd);
            }
            // Last, for they make room for the dots.
            foreach(var (at,label,color) in plates) if(Mark(at,label,color,w,h,false)) AnimalMarks++;
        }

        // What the animal has in its eyes, laid on the ground from under its head:
        // bright where it sees sharply, faint at the rim, nothing where it is blind.
        // The herd wears small ones. The one that is looked at shows the true range,
        // with an inner line as far as it would run from you.
        void View(FaunaContact p,int index,float mood,bool whole,float w,float h)
        {
            if(p.Dead) return;
            var build=FaunaModels.Build(p.Species);
            var head=(p.Direction*build.Nape.z+p.Gaze.Facing*(build.Head.z-build.Nape.z))*p.Scale;
            var tint=Tint(mood);
            bool low=false;
            float clear=Mathf.Max(.01f,FaunaSight.Clear(in p)), flight=0;
            float reach=p.Species is FaunaKinds.Pocketbill or FaunaKinds.Tuftling?FaunaTemper.Of(p.Species).Look:ThimbleNest.Reach;
            float range=index<0?reach*clear:4.5f;
            float strong=(whole ? .17f : .5f)*Mathf.Lerp(.4f,1,Daylight);
            int rings=whole ? Rings : 1, skip=whole ? 1 : 2, width=rings+1;
            if(whole)
            {
                range=game.Fauna.Eyeshot(index,out flight,out low);
                Study(in p,range);
            }
            // East and north on the ground under it. A small one lies on its slope.
            Vector3 up=p.Up, east=deck*Vector3.right, north=deck*Vector3.forward, foot=p.Position+up*.1f;
            if(!whole)
            {
                float lift=1/Mathf.Max(.3f,Vector3.Dot(up,p.Normal));
                east-=up*(Vector3.Dot(east,p.Normal)*lift);
                north-=up*(Vector3.Dot(north,p.Normal)*lift);
            }
            foot+=east*head.x+north*head.y;
            float Sees(int spoke)
            {
                float sight=FaunaSight.See(in p,Compass[spoke%Spokes],1)/clear;
                return p.Predator && sight>0 ? 1 : sight;
            }
            // How far along a spoke it would run from you. From a low shape only once it is plain to see.
            float Flees(float sight) => flight/range*(low ? sight : 1);
            float first=Sees(0), last=first, before=0;
            for(int i=0;i<=Spokes;i+=skip)
            {
                float sight=i==Spokes ? first : last, next=i==Spokes ? Sees(skip) : Sees(i+skip);
                if(i<Spokes) last=next;
                // A spoke at the brink of the blind part has its neighbour's length and no paint.
                float length=range*(sight>0 ? sight : Mathf.Max(before,next));
                var way=east*Compass[i%Spokes].x+north*Compass[i%Spokes].y;
                for(int k=0;k<=rings;k++)
                {
                    float share=k/(float)rings, metres=share*length;
                    var at=foot+way*metres;
                    if(whole && k>0) at+=up*Relief(i%Spokes,metres/range*Rings);
                    var color=tint;
                    color.a=strong*sight*sight*(1-share)*(whole && share>Flees(sight) ? .6f : 1);
                    spoke[i/skip%2*width+k]=(at,color);
                }
                if(i>0 && sight+before>0)
                {
                    int here=i/skip%2*width, there=(i/skip+1)%2*width;
                    for(int k=0;k<rings;k++)
                    {
                        fans.Add(spoke[there+k]); fans.Add(spoke[there+k+1]); fans.Add(spoke[here+k+1]);
                        fans.Add(spoke[there+k]); fans.Add(spoke[here+k+1]); fans.Add(spoke[here+k]);
                    }
                    if(whole && sight>0 && before>0)
                    {
                        var edge=tint;
                        edge.a=.5f*Mathf.Min(sight,before);
                        Stroke(spoke[there+rings].at,spoke[here+rings].at,edge,1,w,h);
                        edge.a=.85f*Mathf.Min(sight,before);
                        Vector3 Line(int row,float share)
                        {
                            int k=Mathf.Min(rings-1,(int)(share*rings));
                            return Vector3.Lerp(spoke[row+k].at,spoke[row+k+1].at,share*rings-k);
                        }
                        if(flight>0) Stroke(Line(there,Flees(before)),Line(here,Flees(sight)),edge,1.5f,w,h);
                    }
                }
                before=sight;
            }
            if(p.Predator || mood<=.9f || p.Focus==Vector2.zero) return;
            // To what it has seen, a little above the grass.
            var line=alarmed;
            line.a=.6f;
            var nose=p.Position+deck*new Vector3(head.x,0,head.y)+up*FaunaSight.Eye(in p);
            var mark=p.Position+deck*new Vector3(p.Focus.x,0,p.Focus.y);
            if(OceanWorld.TryFloor(p.East+p.Focus.x,p.North+p.Focus.y,out float floor)) mark=Locate(p.East+p.Focus.x,p.North+p.Focus.y,floor);
            Stroke(nose,mark+up*1.1f,line,1,w,h);
        }

        static Color Tint(float mood) => mood<.5f ? Color.Lerp(calm,uneasy,2*mood) : Color.Lerp(uneasy,alarmed,2*mood-1);

        // Paint that is soft by day would drown the ground at night.
        float Daylight => Mathf.InverseLerp(-8,12,game.Fauna.SunHeight);

        // Height of the ground over the sole of the one that is studied, between its rings.
        float Relief(int spoke,float ring)
        {
            int k=Mathf.Min(Rings-1,(int)ring);
            return Mathf.Lerp(k==0 ? 0 : relief[spoke*Rings+k-1],relief[spoke*Rings+k],ring-k);
        }

        // Four heights along each spoke. All at once for a new animal, then a few in
        // each frame, for it walks and turns.
        void Study(in FaunaContact p,float range)
        {
            int count=studied==p.Id ? 6 : Spokes;
            studied=p.Id;
            float own=OceanWorld.TryFloor(p.East,p.North,out float y) ? y : 0;
            for(;count>0;count--)
            {
                surveyed=(surveyed+1)%Spokes;
                for(int k=0;k<Rings;k++)
                {
                    var at=Compass[surveyed]*(range*(k+1)/Rings);
                    relief[surveyed*Rings+k]=OceanWorld.TryFloor(p.East+at.x,p.North+at.y,out y) ? y-own : 0;
                }
            }
        }

        // A call runs out from the one that gave it, at the pace at which heads come up.
        void Calls()
        {
            const int sides=56;
            if(game.Fauna==null) return;
            foreach(ref readonly var cry in game.Fauna.Cries)
            {
                float radius=cry.age*FaunaField.Carry, fade=1-radius/FaunaField.Earshot;
                if(cry.id==0 || fade<=0) continue;
                var (east,north,ground)=(cry.east,cry.north,cry.ground);
                Vector3 On(int i)
                {
                    double x=east+radius*Mathf.Sin(i*(2*Mathf.PI/sides)), z=north+radius*Mathf.Cos(i*(2*Mathf.PI/sides));
                    return Locate(x,z,(OceanWorld.TryFloor(x,z,out float y) ? y : ground)+.15f);
                }
                Vector3 centre=Locate(east,north,ground+.15f), first=On(0), last=first;
                float inner=Mathf.Max(0,1-1.6f/Mathf.Max(.1f,radius));
                var bright=uneasy;
                bright.a=(.2f+.6f*fade)*Mathf.Lerp(.6f,1,Daylight);
                var clear=uneasy;
                clear.a=0;
                for(int i=1;i<=sides;i++)
                {
                    var next=i==sides ? first : On(i);
                    Vector3 a=Vector3.Lerp(centre,last,inner), b=Vector3.Lerp(centre,next,inner);
                    fans.Add((a,clear)); fans.Add((last,bright)); fans.Add((next,bright));
                    fans.Add((a,clear)); fans.Add((next,bright)); fans.Add((b,clear));
                    last=next;
                }
            }
        }

        // Laid out in the world, so that the graphics chip cuts them at the screen.
        void Paint(Camera cam)
        {
            if(fans.Count==0) return;
            Ink();
            GL.PushMatrix();
            GL.LoadProjectionMatrix(cam.projectionMatrix);
            GL.modelview=cam.worldToCameraMatrix;
            GL.Begin(GL.TRIANGLES);
            foreach(var (at,color) in fans) { GL.Color(color); GL.Vertex(at); }
            GL.End();
            GL.PopMatrix();
        }

        void Ink()
        {
            if(!stylus) stylus=new Material(Resources.Load<Shader>("DebugLines")) {hideFlags=HideFlags.HideAndDontSave};
            stylus.SetPass(0);
        }

        // The box fits the body. The short line ahead of it is the nose.
        void Cage(in Creature c,Vector3 shift,Color color,float w,float h)
        {
            var at=c.centre+shift;
            Vector3 ahead=c.forward*c.half.z, side=Vector3.Cross(c.up,c.forward).normalized*c.half.x, up=c.up*c.half.y;
            for(int i=0;i<8;i++)
                cage[i]=at+((i&1)==0 ? -ahead : ahead)+((i&2)==0 ? -side : side)+((i&4)==0 ? -up : up);
            for(int i=0;i<8;i++)
                for(int bit=1;bit<8;bit<<=1)
                    if((i&bit)==0) Stroke(cage[i],cage[i|bit],color,1.5f,w,h);
            Stroke(at+ahead,at+1.35f*ahead,color,2.5f,w,h);
        }

        // The part of a line that lies on the screen, in logical pixels. It is
        // cut in clip space, so one end may be behind the eye.
        internal static bool Cut(Vector4 a,Vector4 b,float w,float h,out Vector2 p,out Vector2 q)
        {
            p=q=default;
            static float Side(Vector4 v,int plane) => plane switch
                { 0=>v.w-.05f, 1=>v.w-v.x, 2=>v.w+v.x, 3=>v.w-v.y, _=>v.w+v.y };
            for(int i=0;i<5;i++)
            {
                float s=Side(a,i), t=Side(b,i);
                if(!(s>=0 || t>=0)) return false;
                if(s<0) a=Vector4.LerpUnclamped(a,b,s/(s-t));
                else if(t<0) b=Vector4.LerpUnclamped(b,a,t/(t-s));
            }
            p=new(w*(.5f+.5f*a.x/a.w),h*(.5f-.5f*a.y/a.w));
            q=new(w*(.5f+.5f*b.x/b.w),h*(.5f-.5f*b.y/b.w));
            return float.IsFinite(p.x+p.y+q.x+q.y) && (q-p).sqrMagnitude>.25f;
        }

        Vector4 Project(Vector3 point) => lens*new Vector4(point.x,point.y,point.z,1);

        void Stroke(Vector3 from,Vector3 to,Color color,float width,float w,float h)
        {
            if(Cut(Project(from),Project(to),w,h,out var p,out var q)) lines.Add((p,q,color,width));
        }

        // A herd is a thousand lines. IMGUI would draw every one by itself.
        void Plot(float w,float h,Material pen=null)
        {
            if(lines.Count==0) return;
            if(!pen) Ink();
            else if(!pen.SetPass(0)) return;
            GL.PushMatrix();
            GL.LoadPixelMatrix(0,w,h,0);
            GL.Begin(GL.QUADS);
            foreach(var line in lines)
            {
                var d=(line.to-line.from).normalized*(.5f*line.width);
                var across=new Vector2(-d.y,d.x);
                GL.Color(line.color);
                GL.Vertex(line.from-across);
                GL.Vertex(line.from+across);
                GL.Vertex(line.to+across);
                GL.Vertex(line.to-across);
            }
            GL.End();
            GL.PopMatrix();
        }

        float Width(string label)
        {
            face.fontSize=12;
            measured.text=label;
            return face.CalcSize(measured).x+12;
        }

        bool Dot(Vector3 point,Color color,float w,float h)
        {
            var clip=Project(point);
            var at=new Vector2(w*(.5f+.5f*clip.x/clip.w),h*(.5f-.5f*clip.y/clip.w));
            if(!(clip.w>.05f && at.x>20 && at.x<w-20 && at.y>70 && at.y<h-110)) return false;
            dots.Add((at,color));
            return true;
        }

        // Out of view, a sound keeps its mark at the edge it would come from.
        bool Mark(Vector3 point,string label,Color color,float w,float h,bool keep)
        {
            var clip=Project(point);
            if(!float.IsFinite(clip.x+clip.y+clip.w)) return false;
            Vector2 center=new(w*.5f,h*.5f), pin=center+new Vector2(clip.x*center.x,-clip.y*center.y)/Mathf.Max(.001f,clip.w);
            var list=SoundList(w);
            if(clip.w<=.05f || pin.x<20 || pin.x>w-20 || pin.y<70 || pin.y>h-110)
            {
                if(!keep) return false;
                var ray=game.eyes.transform.InverseTransformPoint(point);
                Vector2 way=new(ray.x,-ray.y);
                if(way.sqrMagnitude<1e-6f) way=Vector2.down;
                pin=center+way/Mathf.Max(Mathf.Abs(way.x)/(center.x-20),Mathf.Abs(way.y)/(way.y<0 ? center.y-70 : center.y-110));
                if(pin.x>list.x-12 && pin.y<list.yMax+12) pin.x=list.x-12;
            }
            // The list of sounds names it already. Over a herd its pin is enough.
            if(keep)
                foreach(var dot in dots)
                    if(Mathf.Abs(dot.at.x-pin.x)<110 && Mathf.Abs(dot.at.y-pin.y)<60)
                    {
                        captions.Add(new Caption { color=color,pin=pin });
                        return true;
                    }
            float width=Width(label);
            var box=new Rect(0,pin.y-28,width,19);
            // Several cues share one machine or one tree. Stack their names, those of
            // animals upwards and clear of the dots.
            for(int tries=0;tries<12;tries++,box.y+=keep ? 20 : -20)
            {
                // The list of sounds covers what is under it.
                float edge=box.y<list.yMax ? list.x : w;
                box.x=Mathf.Clamp(pin.x-width*.5f,8,edge-width-8);
                bool taken=false;
                foreach(var c in captions) if(c.box.Overlaps(box)) { taken=true; break; }
                foreach(var dot in dots) if(dot.at!=pin && box.Overlaps(new Rect(dot.at.x-7,dot.at.y-7,14,14))) { taken=true; break; }
                if(!taken) break;
            }
            // A name that had to move stays tied to its pin.
            if(Mathf.Abs(box.y-pin.y+28)>1 || pin.x<box.x || pin.x>box.xMax)
                lines.Add((pin,new(Mathf.Clamp(pin.x,box.x,box.xMax),box.y>pin.y ? box.y : box.yMax),color,1));
            captions.Add(new Caption { box=box,label=label,color=color,pin=pin });
            return true;
        }
    }
}
