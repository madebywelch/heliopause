using System;
using Tool=Heliopause.Inventory.Tool;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    internal enum ToolMode { Dig, Scan, Look }

    public sealed partial class Expedition
    {
        internal int BeltTool(Tool tool)
        {
            int first=-1;
            for(int i=0;i<Inventory.BeltSize;i++)
            {
                if(Pack[i]!=tool) continue;
                if(tool==Tool.Grip)
                {
                    if(Pack.Holding(i)) return i;
                }
                else if(tool!=Tool.Foam || Pack.Store.Slots[i].Charge<Items.Can) return i;
                if(first<0) first=i;
            }
            return first;
        }

        // The button that takes this belt slot in hand with one press, or else the one
        // that opens the inventory. With the Builder out the bumpers do other work.
        internal string BeltButton(int slot)
        {
            // No belt in a seat, and there Up moves the landing gear.
            if(Seat!=Station.Walking) return "";
            // The quest window shows the controls that resume when it closes.
            Ctx play=Hands.Under(this);
            string Sign(Btn button) => Heliopause.Hands.Sign(Settings.Physical(play,button)).ToString();
            if(slot>=0 && (play&(Ctx.Foot|Ctx.Kit|Ctx.Earth))!=0)
            {
                if(Pack.Neighbour(1)==slot) return Sign(Btn.R1);
                if(Pack.Neighbour(-1)==slot) return Sign(Btn.L1);
            }
            return Sign(Btn.Up);
        }

        internal void DrawChoice(Tool tool)
        {
            if(tool==Tool.None || Pack.Held==tool) return;
            int mode=Hands.ModeIndex(tool);
            int grip=mode<0 ? -1 : BeltTool(Tool.Grip);
            if(grip>=0)
            {
                // Use toggles a held item off. Turn the nose in place instead.
                bool drawn=Pack.Holding(grip);
                if(!drawn) Pack.Use(this,grip);
                if(!Pack.Holding(grip)) return;
                ref var stack=ref Pack.Store.Slots[grip];
                if(stack.Mode!=Hands.ModeAt(mode))
                {
                    stack.Mode=Hands.ModeAt(mode);
                    Pack.Store.Revision++;
                }
                else if(drawn) return;
                sounds?.ToolLatch((ToolMode)mode);
                return;
            }
            int slot=BeltTool(tool);
            if(slot<0)
            {
                Notify(tool==Tool.Foam ? Foam.Filler.CanHint() : $"Put {Items.Of(tool).Name} in Quick access");
                return;
            }
            Pack.Use(this,slot);
        }
    }

    public sealed partial class Hands
    {
        static readonly Tool[] modes={ Tool.Mover,Tool.Detector,Tool.Monocular };
        internal static GripMode ModeAt(int i) => i==2?GripMode.Look:(GripMode)i;
        internal static Tool Function(GripMode mode) => mode switch
        {
            GripMode.Scan=>Tool.Detector, GripMode.Look=>Tool.Monocular, _=>Tool.Mover
        };
        internal static int ModeIndex(Tool tool) => Array.IndexOf(modes,tool);
        internal bool ToolRing { get; private set; }
        internal bool ToolInput { get; private set; }
        internal Tool Selection { get; private set; }
        internal int Candidate { get; private set; }
        Vector2 push;
        bool centreStick;
        readonly bool[] waiting=new bool[Acts];
        static readonly Act[] strokes={ Act.Click,Act.Grab,Act.Place,Act.Dig,Act.Pour,Act.Inspect,
            Act.TakeDown,Act.TakeBack,Act.Parts,Act.Use,Act.Even,Act.Free };

        // Drop a drawing before the builder can interpret loss of Place as confirmation.
        internal void StopWork()
        {
            if(game.Build?.Active==true) game.Build.Drop();
            foreach(var act in strokes)
            {
                int i=(int)act;
                waiting[i]=Pressed(act) || Down(act) || Up(act);
                fired[i]=kept[i]=freed[i]=false;
            }
            // A short L2 press would otherwise become Take Back on release.
            foreach(ref var finger in fingers.AsSpan())
                if(WorkRow(finger.A) || WorkRow(finger.B)) finger.Spent=true;

            static bool WorkRow(int row) => row>0 && Array.IndexOf(strokes,Rows[row-1].Act)>=0;
        }

        internal bool CanChooseTool => (Context&Ctx.Feet)!=0 && !Covering && !game.Writing && game.Pack.CanDraw(game) &&
            !game.Build.Choosing && !game.Stowing && !game.Feet.OnRungs;

        int wheelUses;
        internal bool TeachWheel => wheelUses<3 && game.Settings.hints;
        internal bool ActionPending { get; private set; }
        internal bool ActionWheel { get; private set; }
        internal bool ActionReleased { get; private set; }
        internal bool ActionWasOpen { get; private set; }
        internal bool ActionCancelled { get; private set; }
        internal int ActionChoice { get; private set; }
        float actionStart;
        bool defaultOpen;
        internal float ActionProgress => ActionPending && !ActionWheel ?
            Clamp01((Time.unscaledTime-actionStart)/game.Settings.useHold) : 0;

        internal void BeginAction(bool defaultOpen=false)
        {
            this.defaultOpen=defaultOpen;
            ActionPending=true;
            actionStart=Time.unscaledTime;
            push=Vector2.zero;
            centreStick=right!=Vector2.zero;
        }

        internal void CancelAction()
        {
            waiting[(int)Act.Use]=Pressed(Act.Use);
            ActionPending=ActionWheel=ActionReleased=false;
        }

        void ReadAction(bool awake)
        {
            ActionReleased=ActionCancelled=false;
            if(!ActionPending) return;
            if(!awake || (Context&Ctx.Feet)==0 || !game.ActionChoices || Down(Act.Tools))
            {
                CancelAction();
                return;
            }
            if(Down(Act.Menu) || pad!=null && Control(pad,game.Settings.Physical(Context,Btn.Circle)).wasPressedThisFrame)
            {
                CancelAction();
                ActionCancelled=true;
                return;
            }
            bool held=Held(Act.Use);
            if(held && Time.unscaledTime-actionStart>=game.Settings.useHold) ActionWheel=true;
            ActionChoice=0;
            if(ActionWheel)
            {
                var thumb=Borrow();
                if(thumb==Vector2.zero) centreStick=false;
                if(OnPad) push=centreStick?Vector2.zero:thumb;
                else
                {
                    push=Vector2.ClampMagnitude(push+Swing/90,1);
                    float arrows=Pair(UnityEngine.InputSystem.Key.UpArrow,UnityEngine.InputSystem.Key.DownArrow);
                    float across=game.ActionCount==3?Pair(UnityEngine.InputSystem.Key.RightArrow,UnityEngine.InputSystem.Key.LeftArrow):0;
                    if(across!=0) push=new Vector2(across,-.5f);
                    else if(arrows!=0) push=Vector2.up*arrows;
                }
                // Once steered, returning to the centre cancels as usual.
                if(push.magnitude>=.5f) defaultOpen=false;
                if(defaultOpen) ActionChoice=0;
                else if(game.ActionCount==3)
                {
                    float angle=Atan2(push.x,push.y)*Rad2Deg;
                    ActionChoice=push.magnitude<.5f || Abs(angle)>176 || Abs(Abs(angle)-60)<4 ? -1 :
                        Abs(angle)<60?0:angle>0?1:2;
                }
                else ActionChoice=push.magnitude<.5f || Abs(push.y)<.1f ? -1 : push.y>0?0:1;
            }
            if(held) return;
            if(wheelUses<3) wheelUses++;
            ActionWasOpen=ActionWheel;
            ActionReleased=true;
            ActionPending=ActionWheel=false;
        }

        void ChooseTool(bool awake)
        {
            ToolInput=false;
            Selection=Tool.None;
            ReadAction(awake);
            if(!awake)
            {
                ToolRing=false;
                StopWork();
                return;
            }
            foreach(var act in strokes)
                if(waiting[(int)act] && !Pressed(act) && MouseButton(act)?.wasReleasedThisFrame!=true)
                    waiting[(int)act]=false;

            if(!ToolRing && !Down(Act.Tools)) return;
            if(!CanChooseTool)
            {
                if(ToolRing) StopWork();
                ToolRing=false;
                return;
            }
            if(!ToolRing)
            {
                if(Held(Act.Parts) && Context==Ctx.Build) return;
                ToolRing=true;
                push=Vector2.zero;
                centreStick=right!=Vector2.zero;
            }
            bool cancel=Down(Act.Menu) || pad!=null && Control(pad,game.Settings.Physical(Context,Btn.Circle)).wasPressedThisFrame;
            bool held=Held(Act.Tools);
            StopWork();
            ToolInput=true;
            var selector=game.Settings.Physical(Context,Btn.Down);
            for(var b=Btn.Cross;b<=Btn.Touch;b++)
                if(b!=selector && fingers[(int)b].Down) fingers[(int)b].Spent=true;
            Array.Clear(fired,0,Acts);

            var thumb=Borrow();
            if(thumb==Vector2.zero) centreStick=false;
            if(OnPad) push=centreStick?Vector2.zero:thumb;
            else push=Vector2.ClampMagnitude(push+Swing/90,1);
            float angle=Atan2(push.x,push.y)*Rad2Deg;
            Candidate=push.magnitude<.5f || Abs(angle)>176 || Abs(Abs(angle)-60)<4 ? -1 :
                Abs(angle)<60?0:angle>0?1:2;
            if(held && !cancel) return;
            ToolRing=false;
            if(!cancel && Candidate>=0) Selection=modes[Candidate];
        }
    }

    public sealed partial class Instruments
    {
        Texture2D toolSector,toolEdge;

        Texture2D[] modeSigns;
        static readonly string[] ModeNames=Enum.GetNames(typeof(ToolMode));

        static Texture2D Printed(Color32[] pixels,int n)
        {
            var texture=new Texture2D(n,n,TextureFormat.RGBA32,true) { filterMode=FilterMode.Trilinear, wrapMode=TextureWrapMode.Clamp };
            texture.SetPixels32(pixels);
            texture.Apply(true,true);
            return texture;
        }

        // Lines of one width on a field from -1 to 1, Y up.
        static Texture2D ModeSign(int which)
        {
            const int n=96;
            var lines=new System.Collections.Generic.List<Vector2[]>();
            Vector2[] Arc(Vector2 c,float r,float from,float to)
            {
                var p=new Vector2[33];
                for(int i=0;i<33;i++) { float a=Lerp(from,to,i/32f)*Deg2Rad; p[i]=c+new Vector2(Sin(a),Cos(a))*r; }
                return p;
            }
            Vector2 V(float x,float y) => new(x,y);
            float dot=0;
            var at=Vector2.zero;
            if(which==3)
            {
                lines.Add(new[]{V(-.55f,-.8f),V(-.55f,.8f),V(.55f,.8f),V(.55f,-.8f),V(-.55f,-.8f)});
                at=V(.26f,0); dot=.1f;
            }
            else if(which==4)
            {
                lines.Add(Arc(Vector2.zero,.77f,0,360));
                lines.Add(new[]{V(0,.48f),V(0,0),V(.32f,-.22f)});
            }
            else if(which==5)
            {
                // A case with a handle.
                lines.Add(new[]{V(-.8f,-.56f),V(.8f,-.56f),V(.8f,.38f),V(-.8f,.38f),V(-.8f,-.56f)});
                lines.Add(new[]{V(-.32f,.38f),V(-.32f,.72f),V(.32f,.72f),V(.32f,.38f)});
                lines.Add(new[]{V(-.8f,0),V(.8f,0)});
            }
            else if(which==6)
            {
                lines.Add(new[]{V(-.7f,0),V(.7f,0)});
                lines.Add(new[]{V(0,-.7f),V(0,.7f)});
            }
            else if(which==7 || which==8)
            {
                float up=which==7?1:-1;
                lines.Add(new[]{V(-.62f,-.3f*up),V(0,.32f*up),V(.62f,-.3f*up)});
            }
            else if(which==0)
            {
                // A spade.
                lines.Add(new[]{ V(-.24f,.82f),V(.24f,.82f) });
                lines.Add(new[]{ V(0,.82f),V(0,.02f) });
                lines.Add(new[]{ V(-.38f,.02f),V(.38f,.02f),V(.38f,-.42f),V(.22f,-.7f),V(0,-.86f),V(-.22f,-.7f),V(-.38f,-.42f),V(-.38f,.02f) });
            }
            else if(which==1)
            {
                // Waves that go out from a point.
                at=V(0,-.62f); dot=.13f;
                for(int i=1;i<=3;i++) lines.Add(Arc(at,.14f+.42f*i,-44,44));
            }
            else
            {
                // An eye.
                dot=.24f;
                lines.Add(Arc(V(0,-.62f),1.06f,-54,54));
                lines.Add(Arc(V(0,.62f),1.06f,126,234));
            }
            var pixels=new Color32[n*n];
            Array.Fill(pixels,new Color32(255,255,255,0));
            if(dot>0) Stroke(at,at,dot);
            foreach(var line in lines)
                for(int k=1;k<line.Length;k++) Stroke(line[k-1],line[k],.065f);

            // Only visit pixels within the stroke and its half-pixel fringe.
            void Stroke(Vector2 a,Vector2 end,float radius)
            {
                var b=end-a;
                float length2=b.sqrMagnitude;
                int First(float v) => Max(0,FloorToInt((v+1-radius)*n*.5f)-1);
                int Last(float v) => Min(n-1,CeilToInt((v+1+radius)*n*.5f));
                int left=First(Min(a.x,end.x)), right=Last(Max(a.x,end.x));
                int bottom=First(Min(a.y,end.y)), top=Last(Max(a.y,end.y));
                for(int y=bottom;y<=top;y++)
                for(int x=left;x<=right;x++)
                {
                    var p=new Vector2((x+.5f)/n*2-1,(y+.5f)/n*2-1)-a;
                    if(length2>0) p-=b*Clamp01(Vector2.Dot(p,b)/length2);
                    float d=p.magnitude-radius;
                    Color32 ink=new Color(1,1,1,Clamp01(.5f-d*n*.5f));
                    if(ink.a>pixels[y*n+x].a) pixels[y*n+x]=ink;
                }
            }
            return Printed(pixels,n);
        }

        Texture2D SignFor(int mode)
        {
            modeSigns??=new Texture2D[ModeNames.Length+6];
            return modeSigns[mode]??=ModeSign(mode);
        }

        void DrawMode(int mode,float x,float y,bool level)
        {
            GUI.color=level?Brass:Ivory;
            GUI.DrawTexture(new Rect(x,y,38,38),SignFor(mode));
            GUI.color=Color.white;
            if(level) Fill(x+3,y+38,32,3,Brass);
        }

        void AimMode(float w,float h)
        {
            int mode=Hands.ModeIndex(game.Pack.Function);
            if(mode<0) return;
            bool level=mode==(int)ToolMode.Dig && game.Cutter.Levels;
            float x=w*.5f+40,y=h*.5f-76;
            Plate(new Rect(x,y,50,level?69:50),Inset,8);
            DrawMode(mode,x+6,y+5,level);
            if(level) Text(x,y+46,"Level",13,Brass,50,true);
        }

        internal void PrepareToolRing()
        {
            if(!toolSector) toolSector=Sector(false,3);
            if(!toolEdge) toolEdge=Sector(true,3);
            for(int i=0;i<ModeNames.Length;i++) SignFor(i);
        }

        readonly Texture2D[] actionSector=new Texture2D[2],actionEdge=new Texture2D[2];
        void DrawActionWheel(float w,float h)
        {
            int count=game.ActionCount,slot=count-2;
            float rim=count==2?157:208;
            actionSector[slot]??=Sector(false,count,rim,51);
            actionEdge[slot]??=Sector(true,count,rim,51);
            var middle=new Vector2(w*.5f,h*.5f);
            var plain=GUI.matrix;
            var box=new Rect(-rim-3,-rim-3,2*rim+6,2*rim+6);
            int choice=game.Hands.ActionChoice;
            Fill(0,0,w,h,new Color(0,0,0,.26f));
            for(int i=0;i<count;i++)
            {
                bool selected=choice==i;
                GUI.matrix=plain*Matrix4x4.TRS(middle,Quaternion.Euler(0,0,i*360f/count),Vector3.one);
                GUI.color=selected?Burnished:WheelPlate;
                GUI.DrawTexture(box,actionSector[slot]);
                GUI.color=selected?Brass:CabinLight.Alpha(SteelText,.55f);
                GUI.DrawTexture(box,actionEdge[slot]);
                GUI.matrix=plain*Matrix4x4.Translate(middle);
                float angle=i*360f/count*Deg2Rad;
                float x=count==2?0:119*Sin(angle), y=count==2?(i==0?-104:104):-138*Cos(angle);
                GUI.color=selected?Brass:Ivory;
                var icon=new Rect(x-21,y-37,42,42);
                if(!game.PlantChoices) GUI.DrawTexture(icon,SignFor(game.ActionSign(i)));
                else if(i==0 && game.PlantYield!=Tool.None) KitImage(game.PlantYield,icon);
                else GUI.DrawTexture(icon,SignFor(i==1 && game.PlantYield==Tool.None?4:0));
                GUI.color=Color.white;
                Text(x-100,y+6,game.ActionLabel(i),17,selected?Color.white:Ivory,200,true);
            }
            Plate(new Rect(-45,-45,90,90),WheelPlate,45);
            Text(-45,-15,choice<0?"Cancel":"Release",15,Ivory,90,true);
            GUI.matrix=plain;
        }

        void DrawToolRing(float w,float h)
        {
            PrepareToolRing();
            var hands=game.Hands;
            int chosen=hands.Candidate;
            var middle=new Vector2(w*.5f,h*.5f-24);
            var plain=GUI.matrix;
            var box=new Rect(middle.x-WheelRim-3,middle.y-WheelRim-3,2*WheelRim+6,2*WheelRim+6);
            Fill(0,0,w,h,new Color(0,0,0,.26f));
            for(int i=0;i<ModeNames.Length;i++)
            {
                GUI.matrix=plain*Matrix4x4.TRS(middle,Quaternion.Euler(0,0,i*120),Vector3.one)*Matrix4x4.Translate(-middle);
                GUI.color=i==chosen?Burnished:WheelPlate;
                GUI.DrawTexture(box,toolSector);
                GUI.color=i==chosen?Brass:CabinLight.Alpha(SteelText,.55f);
                GUI.DrawTexture(box,toolEdge);
            }
            GUI.color=Color.white;
            GUI.matrix=plain;
            Plate(new Rect(middle.x-WheelHub+9,middle.y-WheelHub+9,2*WheelHub-18,2*WheelHub-18),WheelPlate,WheelHub-9);
            for(int i=0;i<ModeNames.Length;i++)
            {
                float angle=i*120*Deg2Rad;
                var way=new Vector2(Sin(angle),-Cos(angle));
                var at=middle+way*180;
                GUI.color=i==chosen?Brass:Ivory;
                GUI.DrawTexture(new Rect(at.x-34,at.y-50,68,68),SignFor(i));
                GUI.color=Color.white;
                Text(at.x-80,at.y+24,ModeNames[i],18,i==chosen?Color.white:Ivory,160,true);
                if(i!=chosen) continue;
                var tip=middle+way*(WheelHub-20);
                Plate(new Rect(tip.x-5,tip.y-5,10,10),Brass,5);
            }
            Text(middle.x-80,middle.y-17,chosen<0?"Cancel":ModeNames[chosen],20,Ivory,160,true);
            string hint=hands.OnPad ?
                $"{Hands.Sign(Btn.RS)}   Point       Release {Hands.Sign(game.Settings.Physical(hands.Context,Btn.Down))} to select       {Hands.Sign(game.Settings.Physical(hands.Context,Btn.Circle))}   Cancel" :
                $"Move mouse       Release {Hands.ToolsKey} to select       Esc   Cancel";
            Plate(new Rect(middle.x-250,middle.y+WheelRim+8,500,32),WheelPlate);
            Text(middle.x-250,middle.y+WheelRim+8,hint,15,Ivory,500,true);
        }
    }
}
