using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    // Menus with a controller. Whatever can be pressed offers its place while
    // it is drawn. In a menu the directions step from one place to the next, on
    // the map and at the helm the stick moves a pointer that leans towards them.
    public sealed partial class Hands
    {
        struct Spot
        {
            internal Rect Box; // In pixels, from the lower left like the mouse.
            internal bool First;
            internal string Name;
        }
        readonly List<Spot> spots=new();
        int painted=-9,page;
        bool arriving=true,press;
        float wait;
        Vector2Int heading;
        Vector2 cursor;
        // One step of the directions in this frame.
        internal Vector2Int Nav { get; private set; }

        public Vector2 Point => OnPad ? cursor : Mouse.current?.position.ReadValue() ?? Vector2.zero;
        // On something that can be pressed, and staying there.
        internal bool Resting => left==Vector2.zero && Under(cursor)>=0;
        internal void Put(Vector2 pixel) { if(OnPad) { cursor=pixel; arriving=false; } }

        // A menu can close in Update or in an IMGUI mouse-up pass. Spend
        // its pad claim and keep shared keyboard and mouse actions quiet.
        static readonly Act[] closing={Act.Menu,Act.Enter,Act.Chat,Act.Restart,Act.Click,Act.Grab,Act.Place,Act.Dig};

        internal void LeaveMenu()
        {
            press=false;
            foreach(var act in closing)
            {
                int i=(int)act;
                waiting[i]=Pressed(act) || Down(act) || Up(act);
                fired[i]=kept[i]=freed[i]=false;
            }
            foreach(var b in new[]{Btn.Cross,Btn.Circle,Btn.Options})
                if(fingers[(int)b].Down) fingers[(int)b].Spent=true;
        }

        // KeyMap leaves the keyboard untouched while reading. Printable bindings
        // belong to the query here, so F1 remains available as a way out.
        static Key AlmanacCloseKey
        {
            get
            {
                var key=KeyMap.Bound(System.Array.FindIndex(KeyMap.Deeds,d=>d.Normal==Key.F1));
                return key is >=Key.F1 and <=Key.F12?key:Key.F1;
            }
        }

        static Key AskKey => AlmanacCloseKey==Key.F3?Key.F6:Key.F3;
        internal static string AlmanacCloseCap => Sign(AlmanacCloseKey).ToString();
        internal static string AskCap => Sign(AskKey).ToString();
        internal bool AskPressed => OnPad
            ? pad!=null && Control(pad,game.Settings.Physical(Ctx.Menu,Btn.Triangle))?.wasPressedThisFrame==true
            : Board?[AskKey].wasPressedThisFrame==true;
        internal int PageScroll => (Board?.pageUpKey.wasPressedThisFrame==true?1:0)
            -(Board?.pageDownKey.wasPressedThisFrame==true?1:0);

        internal int PrintRowStep => (Board?.downArrowKey.wasPressedThisFrame==true?1:0)
            -(Board?.upArrowKey.wasPressedThisFrame==true?1:0);

        // The settings are walked by their lines and pages, with keys or buttons.
        internal bool ByLine { get; set; }
        float again;

        internal Instruments.MenuStep Step()
        {
            if(Down(Act.Menu)) return Instruments.MenuStep.Back;
            if(OnPad)
            {
                if(fired[(int)Act.PrevPage]) return Instruments.MenuStep.LastPage;
                if(fired[(int)Act.NextPage]) return Instruments.MenuStep.NextPage;
                if(fired[(int)Act.Click]) return Instruments.MenuStep.Use;
                if(Nav.y!=0) return Nav.y>0?Instruments.MenuStep.Up:Instruments.MenuStep.Down;
                if(Nav.x!=0) return Nav.x>0?Instruments.MenuStep.More:Instruments.MenuStep.Less;
            }
            if(Board is not Keyboard keys) return Instruments.MenuStep.None;
            bool Again(Key key)
            {
                if(keys[key].wasPressedThisFrame) { again=Time.unscaledTime+.38f; return true; }
                if(!keys[key].isPressed || Time.unscaledTime<again) return false;
                again=Time.unscaledTime+.07f;
                return true;
            }
            return keys.tabKey.wasPressedThisFrame ? keys.shiftKey.isPressed?Instruments.MenuStep.LastPage:Instruments.MenuStep.NextPage :
                Again(Key.DownArrow) ? Instruments.MenuStep.Down : Again(Key.UpArrow) ? Instruments.MenuStep.Up :
                Again(Key.RightArrow) ? Instruments.MenuStep.More : Again(Key.LeftArrow) ? Instruments.MenuStep.Less :
                Down(Act.Enter) ? Instruments.MenuStep.Use : Instruments.MenuStep.None;
        }

        // The key that somebody presses to give it to an action.
        internal static Key Fresh
        {
            get
            {
                if(Board is Keyboard keys)
                    foreach(var key in keys.allKeys)
                        if(key!=null && key.wasPressedThisFrame && KeyMap.Allowed(key.keyCode)) return key.keyCode;
                return Key.None;
            }
        }

        void Steps()
        {
            press=false;
            foreach(var act in closing)
                if(waiting[(int)act] && !Pressed(act) && MouseButton(act)?.wasReleasedThisFrame!=true)
                    waiting[(int)act]=false;
            // While the list or the weather panel is open the stick still flies.
            var way=Vector2Int.zero;
            if(OnPad && pad!=null && !blurred)
            {
                way=new((pad.dpad.right.isPressed?1:0)-(pad.dpad.left.isPressed?1:0),(pad.dpad.up.isPressed?1:0)-(pad.dpad.down.isPressed?1:0));
                if(way==Vector2Int.zero && (Context & Ctx.Focus)!=0 && left.magnitude>.5f)
                    way=Mathf.Abs(left.x)>Mathf.Abs(left.y)?new(left.x>0?1:-1,0):new(0,left.y>0?1:-1);
                if(way.x!=0) way.y=0;
            }
            Nav=default;
            if(way!=heading) { heading=way; wait=Rest; Nav=way; }
            else if(way!=Vector2Int.zero && (wait-=step)<=0) { wait=Each; Nav=way; }
            // The press that opens the list does not walk down it.
            if(fired[(int)Act.More]) { Nav=default; return; }
            // The Almanac walks its own rows. Leave the cursor on the covered window.
            if(Reading) return;
            if(list>=0) { Browse(); return; }
            if(!OnPad || pad==null) return;
            if((Context & (Ctx.Map|Ctx.Card))!=0) { Roam(); return; }
            if(Reading || ByLine || (Context & Ctx.Focus)==0 && !panel) return;
            press=fired[(int)Act.Click] || fired[(int)Act.Equip];
            if(spots.Count==0 || Time.frameCount-painted>4) return;
            int at=Under(cursor);
            if(arriving || at<0)
            {
                at=arriving?spots.FindIndex(s=>s.First):Nearest(cursor);
                at=Mathf.Max(0,at);
                arriving=false;
            }
            else if(Nav!=Vector2Int.zero) at=Beyond(spots[at].Box,Nav,at);
            cursor=spots[at].Box.center;
        }

        // Title choices use the same rectangles on keyboard and pad, including
        // the save prompt. Moving the real mouse takes the pointer back.
        bool titleKeys;
        bool TitlePage => (page is 1 or 2) && game.AtTitle && !game.TitleSettings && game.Crew?.MenuOpen!=true;
        internal bool Directional => OnPad || titleKeys && TitlePage;

        internal void TitleKeys()
        {
            if(OnPad) { titleKeys=false; return; }
            if(Mouse.current is Mouse m && (m.delta.ReadValue()!=Vector2.zero || m.leftButton.wasPressedThisFrame))
                titleKeys=false;
            if(!TitlePage || spots.Count==0) return;
            var step=Step();
            var way=step switch
            {
                Instruments.MenuStep.Up=>Vector2Int.up, Instruments.MenuStep.Down=>Vector2Int.down,
                Instruments.MenuStep.Less=>Vector2Int.left, Instruments.MenuStep.More=>Vector2Int.right,
                _=>Vector2Int.zero
            };
            if(way==Vector2Int.zero && step!=Instruments.MenuStep.Use) return;
            int at=Under(cursor);
            if(at<0) at=Mathf.Max(0,spots.FindIndex(s=>s.First));
            if(way!=Vector2Int.zero) at=Beyond(spots[at].Box,way,at);
            cursor=spots[at].Box.center;
            titleKeys=true;
            press=step==Instruments.MenuStep.Use;
        }

        // Pilot and controller checks use the same targets as the player.
        internal Rect TitleTarget(string name) => spots.Find(s=>s.Name==name).Box;

        int Under(Vector2 p) => spots.FindIndex(s=>s.Box.Contains(p));

        int Nearest(Vector2 p)
        {
            int best=-1;
            float near=float.PositiveInfinity;
            for(int i=0;i<spots.Count;i++)
            {
                float d=(spots[i].Box.center-p).sqrMagnitude;
                if(d<near) { near=d; best=i; }
            }
            return best;
        }

        // The next place that way. Something in the same row or column wins
        // over something nearer but off to the side, and a column wraps round.
        int Beyond(Rect from,Vector2Int way,int stay)
        {
            int best=-1, round=stay;
            float near=float.PositiveInfinity, far=0;
            for(int i=0;i<spots.Count;i++)
            {
                if(i==stay) continue;
                var to=spots[i].Box;
                var gap=to.center-from.center;
                float along=way.x!=0?gap.x*way.x:gap.y*way.y;
                float aside=way.x!=0?Mathf.Max(0,Mathf.Max(to.yMin-from.yMax,from.yMin-to.yMax)):Mathf.Max(0,Mathf.Max(to.xMin-from.xMax,from.xMin-to.xMax));
                // Sideways stays in its row. Up and down may lead anywhere.
                if(way.x!=0 && aside>.5f*from.height) continue;
                float off=Mathf.Abs(way.x!=0?gap.y:gap.x);
                if(along>2)
                {
                    float cost=along+3*aside+.35f*off;
                    if(cost<near) { near=cost; best=i; }
                }
                else if(way.y!=0 && aside==0 && -along-.35f*off>far) { far=-along-.35f*off; round=i; }
            }
            return best>=0?best:round;
        }

        // The map: a free pointer. The directions jump between the marks.
        void Roam()
        {
            var screen=new Rect(0,0,Screen.width,Screen.height);
            if(Nav!=Vector2Int.zero && spots.Count>0)
            {
                int at=Under(cursor);
                at=Beyond(at>=0?spots[at].Box:new Rect(cursor,Vector2.zero),Nav,at);
                if(at>=0) cursor=spots[at].Box.center;
                return;
            }
            // Nearby place labels can pull a resting pointer off the player's marker.
            if(Context==Ctx.Map && left==Vector2.zero) return;
            Vector2? pull=null;
            float reach=.05f*Screen.height;
            for(int i=0;i<spots.Count;i++)
            {
                var box=spots[i].Box;
                if(box.width>.25f*Screen.height && box.height>.1f*Screen.height) continue;
                var close=new Vector2(Mathf.Clamp(cursor.x,box.xMin,box.xMax),Mathf.Clamp(cursor.y,box.yMin,box.yMax));
                float d=(close-cursor).magnitude;
                // Along a wide button only the height matters.
                if(d<reach) { reach=d; pull=new Vector2(close.x,box.center.y); }
            }
            cursor=Glide(cursor,left,pull,screen,step);
        }

        // Slower over something that can be pressed, and gently on to it.
        internal static Vector2 Glide(Vector2 at,Vector2 stick,Vector2? pull,Rect bounds,float dt)
        {
            float tilt=stick.magnitude;
            at+=Curve(stick,.6f)*(bounds.height*(pull.HasValue?.62f:1.25f)*dt);
            if(pull is Vector2 to) at=Vector2.MoveTowards(at,to,bounds.height*(tilt>0?.16f*tilt:.10f)*dt);
            return new Vector2(Mathf.Clamp(at.x,bounds.xMin,bounds.xMax-1),Mathf.Clamp(at.y,bounds.yMin,bounds.yMax-1));
        }
        internal Vector2 PointerStick => (Context & (Ctx.Aim|Ctx.Dash))!=0 ? right : Vector2.zero;

        // The nearest of some points that lies that way, or where it was.
        internal static Vector2 Next(Vector2 from,Vector2Int way,List<Vector2> points)
        {
            var best=from;
            float near=float.PositiveInfinity;
            foreach(var p in points)
            {
                var gap=p-from;
                float along=way.x!=0?gap.x*way.x:gap.y*way.y, off=Mathf.Abs(way.x!=0?gap.y:gap.x);
                if(along<4 || along+2*off>=near) continue;
                near=along+2*off;
                best=p;
            }
            return best;
        }

        // IMGUI draws in its own space, inside groups and scales. GUIToScreenPoint
        // leaves the scale out of a group's corner. The mouse is always right, so
        // everything is measured from where it was before the first scale.
        static Vector2 mouse;
        internal static void Begin() => mouse=Event.current.mousePosition;
        static Rect Pixels(Rect r)
        {
            var here=Event.current.mousePosition;
            float scale=GUI.matrix.m00;
            Vector2 a=mouse+(r.min-here)*scale, b=mouse+(r.max-here)*scale;
            return Rect.MinMaxRect(a.x,Screen.height-b.y,b.x,Screen.height-a.y);
        }

        // Another menu page starts at its own first choice.
        internal void Page(int id)
        {
            if(page==id) return;
            page=id;
            press=false;
            arriving=true;
            spots.Clear();
        }

        internal void Offer(Rect r,bool first=false,string name=null)
        {
            if((!OnPad && !TitlePage) || ByLine || Event.current.type!=EventType.Repaint || !GUI.enabled) return;
            if(painted!=Time.frameCount) { painted=Time.frameCount; spots.Clear(); }
            var box=Pixels(r);
            spots.Add(new Spot { Box=box, First=first, Name=name });
            if(arriving && first) { cursor=box.center; arriving=false; }
        }

        // The mouse or the controller rests on it.
        internal bool On(Rect r) => Directional ? !ByLine && Pixels(r).Contains(cursor) : r.Contains(Event.current.mousePosition);

        // A button in a menu. A controller presses in the layout pass, so the
        // frame that follows is already drawn with what the press has changed.
        internal bool Push(Rect r)
        {
            if(GUI.Button(r,GUIContent.none,GUIStyle.none)) return true;
            if(!press || !GUI.enabled || Event.current.type!=EventType.Layout || !On(r)) return false;
            press=false;
            return true;
        }

        // The list of everything without a button of its own.
        int list=-1;
        readonly List<int> lines=new();
        internal int Line => list;
        internal bool Staying => stay!=null;
        internal IReadOnlyList<int> Lines => lines;

        void Open(Expedition game)
        {
            lines.Clear();
            for(int i=0;i<Rows.Length;i++)
                if((Rows[i].On & Context)!=0 && game.Settings.Physical(Context,Rows[i].Btn)==Btn.List && Rows[i].When?.Invoke(game)!=false) lines.Add(i);
            list=lines.Count>0?0:-1;
        }

        void Browse() => list=lines.Count==0?-1:(list-Nav.y+lines.Count)%lines.Count;

        // Cross and Circle while the list covers them.
        void Overlay(Btn b)
        {
            if(stay!=null) { if(b==Btn.Circle) stay=null; return; }
            if(list<0) return;
            if(b==Btn.Circle) list=-1;
            if(b!=Btn.Cross) return;
            var act=Rows[lines[list]].Act;
            if(act==Act.Survey) stay=act;
            fired[(int)act]=true;
            // The limit is wound a few steps at a time.
            if(act is not (Act.LimitUp or Act.LimitDown)) list=-1;
        }

        // What a check says when an action was added without a button.
        public static List<string> Faults()
        {
            var found=new List<string>();
            for(int i=0;i<Acts;i++)
            {
                var act=(Act)i;
                bool own=System.Array.Exists(Rows,r=>r.Act==act);
                bool other=System.Array.Exists(Covered,c=>c.act==act && System.Array.Exists(Rows,r=>r.Act==c.by && (r.On & c.on)!=0));
                if(!own && !other) found.Add($"{act} has no button. Add a row to Hands.Rows");
            }
            foreach(var a in Rows)
            {
                if(a.On==Ctx.None || string.IsNullOrEmpty(a.Label)) found.Add($"{a.Act} on {a.Btn} has no place or no name");
                if(a.Btn==Btn.List && (a.On&~Ctx.Listed)!=0) found.Add($"{a.Act} is listed where no list opens");
                foreach(var b in Rows)
                    if(a.Act!=b.Act && a.Btn==b.Btn && a.Btn!=Btn.List && (a.On & b.On)!=0 && a.When==null && b.When==null && (a.Hold<0)==(b.Hold<0) &&
                        !(a.Act is Act.Look or Act.Steer && b.Act is Act.Look or Act.Steer)) found.Add($"{a.Act} and {b.Act} share {a.Btn} on {a.On & b.On}");
            }
            return found;
        }
    }
}
