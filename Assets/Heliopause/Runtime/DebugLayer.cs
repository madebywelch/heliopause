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
            internal float seen, read;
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
        readonly List<(Vector2 from,Vector2 to,Color color,float width)> lines=new();
        readonly List<(float metres,int index)> nearest=new();
        readonly (double east,double north)[] route=new (double,double)[24];
        readonly Vector3[] cage=new Vector3[8];
        readonly GUIContent measured=new();
        Material stylus;
        Matrix4x4 lens;
        Quaternion deck;
        string place="";
        float nextStep;
        readonly Color past=new(1,.72f,.41f,.55f), plan=new(.46f,.86f,.88f,.9f), ghost=new(.46f,.86f,.88f,.38f),
            threat=new(1,.33f,.27f,1);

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
            string spot=game.Outside ? "outside" : game.AirRoom.ToString().ToLowerInvariant();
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

        void DrawLayer(float w,float h)
        {
            SoundMarks=AnimalMarks=0;
            if(!Overlay || game.damage.Surveying) return;
            captions.Clear();
            lines.Clear();
            var cam=game.eyes;
            lens=cam.projectionMatrix*cam.worldToCameraMatrix;
            deck=Quaternion.Inverse(game.Rotation);
            if(!game.InOrbit)
            {
                DrawAnimals(false,game.Fauna?.Count??0,w,h);
                DrawAnimals(true,game.Marine?.Count??0,w,h);
            }
            foreach(var sound in sounding)
                if(Mark(sound.at,sound.label,water,w,h,true)) SoundMarks++;
            Plot(w,h);
            foreach(var c in captions) Fill(c.pin.x-3,c.pin.y-3,6,6,c.color);
            foreach(var c in captions)
            {
                Fill(c.box.x,c.box.y,c.box.width,c.box.height,panel);
                Text(c.box.x+6,c.box.y-4,c.label,12,c.color,c.box.width);
            }
            float width=Width(place);
            Fill(w-216-width,6,width,26,panel);
            Text(w-210-width,6,place,12,frost,width);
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
                activity=a.Dead ? "DEAD" : $"{game.Fauna.Detector.Observe(a)}   wary {game.Fauna.Wary(i)}",at=a.Position,forward=ahead,up=up,
                centre=centre,half=size,speed=a.Dead ? 0 : a.Speed };
        }

        // Any planet position in the frame of the deck, which never moves.
        Vector3 Locate(double east,double north,float height) => deck*new Vector3((float)(east-game.Latitude*OceanWorld.Radius),
            height-game.Local.Position.y,(float)(north-game.SurfaceAngle*OceanWorld.Radius));

        void DrawAnimals(bool sea,int count,float w,float h)
        {
            var eye=game.eyes.transform.position;
            nearest.Clear();
            for(int i=0;i<count;i++)
            {
                float metres=Vector3.Distance(sea ? game.Marine[i].Position : game.Fauna[i].Position,eye);
                if(metres<Watch) nearest.Add((metres,i));
            }
            nearest.Sort((a,b)=>a.metres.CompareTo(b.metres));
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
                var tone=c.hunter ? threat : frost;
                Cage(c,Vector3.zero,tone,w,h);
                if(c.speed>.2f)
                {
                    var ahead=c.forward*(c.speed*Foresight);
                    Cage(c,ahead,ghost,w,h);
                    if(sea) Stroke(c.centre,c.centre+ahead,plan,2,w,h);
                }
                for(int k=0;c.quarry!=0 && k<count;k++)
                    if(game.Fauna[k].Id==c.quarry) Stroke(c.centre,game.Fauna[k].Position+game.Fauna[k].Normal,threat,2,w,h);
                // Numbers nobody can read at sixty a second need no new string.
                if(Time.unscaledTime>=t.read)
                {
                    t.read=Time.unscaledTime+.2f;
                    t.label=$"{c.name}   {c.activity}   {c.speed:0.0} m/s   {nearest[n].metres:0} m";
                }
                if(Mark(c.centre+c.up*(c.half.y+.3f),t.label,tone,w,h,false)) AnimalMarks++;
            }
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
        void Plot(float w,float h)
        {
            if(lines.Count==0) return;
            if(!stylus) stylus=new Material(Resources.Load<Shader>("DebugLines")) {hideFlags=HideFlags.HideAndDontSave};
            stylus.SetPass(0);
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
            float width=Width(label);
            var box=new Rect(0,pin.y-28,width,19);
            // Several cues share one machine or one tree. Stack their names.
            for(int tries=0;tries<12;tries++,box.y+=20)
            {
                // The list of sounds covers what is under it.
                float edge=box.y<list.yMax ? list.x : w;
                box.x=Mathf.Clamp(pin.x-width*.5f,8,edge-width-8);
                bool taken=false;
                foreach(var c in captions) if(c.box.Overlaps(box)) { taken=true; break; }
                if(!taken) break;
            }
            // A name that had to move stays tied to its pin.
            if(box.y>pin.y-27 || pin.x<box.x || pin.x>box.xMax)
                lines.Add((pin,new(Mathf.Clamp(pin.x,box.x,box.xMax),box.y>pin.y ? box.y : box.yMax),color,1));
            captions.Add(new Caption { box=box,label=label,color=color,pin=pin });
            return true;
        }
    }
}
