using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    public sealed partial class Expedition
    {
        public Inventory Pack { get; }=new();

        internal double FillSuit(double available)
        {
            if(!Inventory.OnFoot(this) || Paused!=Pack.Open || AtTitle) return 0;
            double accepted=Math.Min(SuitCapacity-suitSeconds,available);
            if(accepted>0)
            {
                suitSeconds+=accepted;
                if(suitSeconds>=SuitCapacity) RefillingSuit=false;
            }
            if(!Pack.Open && accepted<=0)
                Notify(available>0?"Suit tank full":"Oxygen cartridge empty",1.75f);
            return accepted;
        }
    }

    public sealed class Inventory
    {
        const int Cartridge=180;
        public const int Magnification=6;
        public const int BeltSize=6, SlotCount=BeltSize*2;
        public enum Tool { None, Cartridge, Monocular, Detector }
        readonly Tool[] slots=new Tool[SlotCount];
        Tool equipped;
        float transferEnd;
        int displayedSeconds=-1;
        string transferReceipt;
        public bool Open { get; private set; }
        public int Selected { get; private set; }
        public int Dragging { get; private set; }=-1;
        public Tool this[int slot] => (uint)slot<SlotCount?slots[slot]:Tool.None;
        public Tool Held => Time.time<transferEnd?Tool.Cartridge:equipped;
        public bool Equipped => Held==Tool.Monocular;
        public bool ScannerEquipped => Held==Tool.Detector;
        public HandheldScanner Scanner { get; }=new();
        public bool Scoped { get; private set; }
        public double Reserve { get; private set; }=Cartridge;
        internal string Supply { get; private set; }
        internal string Charge { get; private set; }
        internal string Delivery => transferReceipt!=null && Time.time<transferEnd?transferReceipt:
            Reserve<=0?"Reserve depleted.":Ready?"Draw only what the suit needs.":"Suit full. Reserve held for later.";
        internal bool Ready { get; private set; }
        internal Vector2 Pointer { get; private set; }
        internal int Hover { get; private set; }=-1;
        internal bool Moving { get; private set; }
        Vector2 pressed;

        public Inventory() => LoadBelt();

        void LoadBelt()
        {
            Array.Clear(slots,0,SlotCount);
            slots[0]=Tool.Cartridge;
            slots[1]=Tool.Monocular;
            slots[2]=Tool.Detector;
            Selected=0;
        }

        internal void Hide()
        {
            CancelDrag();
            Hover=-1;
            Open=Scoped=false;
            Scanner.Reset();
        }

        internal void Tick(Expedition game,float dt)
        {
            if(Open) RefreshSuit(game);
            if(ScannerEquipped && !Open && OnFoot(game)) Scanner.Tick(game,dt);
            else if(Scanner.Operating) Scanner.Reset();
        }

        internal void Reset()
        {
            Hide();
            LoadBelt();
            transferEnd=0;
            equipped=Tool.None;
            Reserve=Cartridge;
        }

        internal static bool OnFoot(Expedition game) => game.Seat==Expedition.Station.Walking &&
            !game.ChangingSeat && !game.Exterior && !game.Lost && !game.AtTitle;

        internal float View(Expedition game,float normal,bool held)
        {
            Scoped=Equipped && held && OnFoot(game) && !game.Paused;
            if(!Scoped) return held?28:normal;
            // Magnification scales the focal length, not the field angle.
            return 2*Mathf.Rad2Deg*Mathf.Atan(Mathf.Tan(normal*Mathf.Deg2Rad*.5f)/Magnification);
        }

        void RefreshSuit(Expedition game)
        {
            // In multiplayer a breath can make a top-up possible before
            // the rounded countdown changes.
            Ready=Reserve>0 && game.Air<100;
            int seconds=Mathf.CeilToInt(game.SuitSeconds);
            if(displayedSeconds==seconds) return;
            displayedSeconds=seconds;
            Supply=Avionics.TimeLeft(seconds);
        }

        void Inspect(Expedition game,double transferred)
        {
            RefreshSuit(game);
            Charge=Reserve>0?Avionics.TimeLeft((float)Reserve)+" remaining":"Cartridge empty";
            transferReceipt=transferred>0?Avionics.TimeLeft((float)transferred)+" transferred to suit.":null;
        }

        internal void Close(Expedition game)
        {
            if(!Open) return;
            game.SetPaused(false);
            Hide();
        }

        public bool BeginDrag(int slot)
        {
            if(!Open || Dragging>=0 || this[slot]==Tool.None) return false;
            Selected=Dragging=slot;
            pressed=Pointer;
            return true;
        }

        public void CancelDrag()
        {
            Dragging=-1;
            Moving=false;
        }

        // The source stays intact until a valid release. An item is either
        // bound or stored, never a second copy with a separate charge.
        public bool Drop(int slot)
        {
            int from=Dragging;
            CancelDrag();
            if(!Open || from<0 || (uint)slot>=SlotCount || slot==from) return false;
            (slots[slot],slots[from])=(slots[from],slots[slot]);
            Selected=slot;
            if(from>=BeltSize || slot>=BeltSize)
            {
                var stored=slots[from>=BeltSize?from:slot];
                if(stored==equipped) equipped=Tool.None;
                if(stored==Tool.Cartridge) transferEnd=0;
            }
            return true;
        }

        internal void Use(Expedition game,int slot)
        {
            if(!OnFoot(game) || Open!=game.Paused || Dragging>=0 || this[slot]==Tool.None) return;
            Selected=slot;
            if(slot>=BeltSize)
            {
                // There are three tools and six belt positions.
                int free=Array.IndexOf(slots,Tool.None,0,BeltSize);
                if(free>=0 && BeginDrag(slot)) Drop(free);
                return;
            }

            var item=slots[slot];
            if(item==Tool.Cartridge)
            {
                double accepted=game.FillSuit(Reserve);
                if(accepted>0)
                {
                    Reserve-=accepted;
                    transferEnd=Time.time+1.25f;
                    Scoped=false;
                    Scanner.Reset();
                    if(!Open) game.SwitchSound(true);
                }
                if(Open) Inspect(game,accepted);
                return;
            }
            equipped=Held==item?Tool.None:item;
            transferEnd=0;
            Scoped=false;
            Scanner.Reset();
            Close(game);
            game.SwitchSound(equipped!=Tool.None);
        }

        internal const int Width=970,Height=568;
        public static Rect SlotRect(int slot,float w,float h)
        {
            if((uint)slot>=SlotCount) return default;
            return new Rect((w-Width)*.5f+36+98*(slot%BeltSize),
                (h-Height)*.5f+(slot<BeltSize?146:320),90,104);
        }

        void ReadPointer(Mouse mouse)
        {
            float scale=Mathf.Min(Screen.width/1280f,Screen.height/800f);
            if(mouse==null || scale<=0 || !Application.isFocused && !Application.isBatchMode)
            {
                Hover=-1;
                CancelDrag();
                return;
            }
            var pos=mouse.position.ReadValue();
            Pointer=new Vector2(pos.x,Screen.height-pos.y)/scale;
            Hover=-1;
            for(int i=0;i<SlotCount;i++)
                if(SlotRect(i,Screen.width/scale,Screen.height/scale).Contains(Pointer)) { Hover=i; break; }
            if(mouse.rightButton.wasPressedThisFrame) { CancelDrag(); return; }
            if(mouse.leftButton.wasPressedThisFrame) BeginDrag(Hover);
            if(Dragging<0) return;
            Moving|=(Pointer-pressed).sqrMagnitude>16;
            if(mouse.leftButton.wasReleasedThisFrame) Drop(Hover);
        }

        static int Shortcut(Keyboard keyboard)
        {
            for(int i=0;i<BeltSize;i++)
                if(keyboard[Key.Digit1+i].wasPressedThisFrame || keyboard[Key.Numpad1+i].wasPressedThisFrame) return i;
            return -1;
        }

        internal bool Handle(Expedition game,Keyboard k)
        {
            if(!OnFoot(game))
            {
                Scoped=false;
                if(!Open) return false;
                Close(game);
                return true;
            }
            if(Open)
            {
                if(k.escapeKey.wasPressedThisFrame && Dragging>=0) CancelDrag();
                else if(k.escapeKey.wasPressedThisFrame || k.tabKey.wasPressedThisFrame) Close(game);
                else
                {
                    ReadPointer(Mouse.current);
                    int slot=Shortcut(k);
                    if(slot>=0) Use(game,slot);
                }
                return true;
            }
            if(game.Paused || Mouse.current==null) Scoped=false;
            if(game.Paused || k.escapeKey.wasPressedThisFrame) return false;
            if(k.tabKey.wasPressedThisFrame)
            {
                game.SetPaused(true);
                Scoped=false;
                Scanner.Reset();
                Open=true;
                Inspect(game,0);
                return true;
            }
            int shortcut=Shortcut(k);
            if(shortcut>=0) Use(game,shortcut);
            // A live shortcut must not skip a frame of movement or life support.
            return false;
        }
    }

    public sealed partial class Instruments
    {
        Texture2D aperture;
        static readonly string[] BeltKeys={"1","2","3","4","5","6"};

        static string ToolName(Inventory.Tool item,bool full=false) => item switch
        {
            Inventory.Tool.Cartridge => full?"Oxygen cartridge":"Oxygen",
            Inventory.Tool.Monocular => full?"Field monocular":"Monocular",
            Inventory.Tool.Detector => full?"Handheld life detector":"Detector",
            _ => ""
        };

        void DrawHotbar(float w,float h)
        {
            var kit=game.Pack;
            float start=(w-408)*.5f,y=h-72;
            for(int i=0;i<Inventory.BeltSize;i++)
            {
                var item=kit[i];
                bool empty=item==Inventory.Tool.None,held=!empty && item==kit.Held;
                float x=start+69*i;
                Fill(x,y,63,50,held?new Color(.018f,.16f,.17f,.96f):
                    empty?new Color(.013f,.03f,.037f,.49f):panel);
                Text(x+2,y-3,BeltKeys[i],13,held?water:empty?muted:frost,15,true);
                if(!empty) GUI.DrawTexture(new Rect(x+7,y+15,50,27),game.Tools.Portrait(item),ScaleMode.ScaleToFit);
                if(item==Inventory.Tool.Cartridge)
                    Fill(x+10,y+43,43*(float)(kit.Reserve/180),2,kit.Reserve<45?amber:water);
                Fill(x,held?y-2:y+49,63,held?3:1,held?water:new Color(.61f,.82f,.83f,.32f));
            }
        }

        void InventorySlot(Inventory kit,int i)
        {
            Rect r=Inventory.SlotRect(i,Inventory.Width,Inventory.Height);
            var item=kit[i];
            float x=r.x,y=r.y;
            bool empty=item==Inventory.Tool.None;
            bool ghost=kit.Moving && kit.Dragging==i;
            bool over=kit.Hover==i && !ghost && (kit.Moving || !empty);
            bool selected=kit.Selected==i && !ghost;
            bool held=!empty && kit.Held==item;
            var tint=over || selected?water:held?amber:line;
            Fill(x,y,r.width,r.height,tint);
            Fill(x+1,y+1,r.width-2,r.height-2,over?new Color(.033f,.122f,.134f):
                selected?new Color(.021f,.087f,.099f):empty?ink:dim);
            if(i<Inventory.BeltSize) Text(x+4,y-1,BeltKeys[i],14,selected?water:muted,18,true);
            if(held) Fill(x+33,y,24,3,amber);
            if(empty || ghost)
            {
                Fill(x+39,y+51,12,1,over?water:line);
                Fill(x+44.5f,y+45.5f,1,12,over?water:line);
                return;
            }
            GUI.DrawTexture(new Rect(x+5,y+27,80,41),game.Tools.Portrait(item),ScaleMode.ScaleToFit);
            Text(x,y+70,ToolName(item),14,selected?water:frost,r.width,true);
        }

        void DrawInventory(float w,float h)
        {
            var kit=game.Pack;
            Fill(0,0,w,h,new Color(.002f,.005f,.009f,.65f));
            GUI.BeginGroup(new Rect((w-Inventory.Width)*.5f,(h-Inventory.Height)*.5f,Inventory.Width,Inventory.Height));
            Fill(0,0,Inventory.Width,Inventory.Height,ink);
            Fill(0,0,Inventory.Width,2,line);
            Fill(0,0,112,2,water);
            Text(36,23,"Inventory",29,frost,285);
            var air=game.Air<25?amber:water;
            Text(676,22,"Suit oxygen",15,muted,140);
            Text(868,19,kit.Supply,19,frost,68,true);
            Fill(676,58,258,4,line);
            Fill(676,58,2.58f*game.Air,4,air);
            Fill(36,90,898,1,line);
            Fill(645,118,1,315,line);
            Text(36,101,"Quick access",19,frost,185);
            Text(205,105,"Press a number key to use an item on foot.",15,muted,409);
            Text(36,275,"Storage",19,frost,185);
            Text(205,279,"Drag an item here to remove its shortcut.",15,muted,409);
            for(int i=0;i<Inventory.SlotCount;i++) InventorySlot(kit,i);

            var item=kit[kit.Selected];
            bool oxygen=item==Inventory.Tool.Cartridge;
            bool detector=item==Inventory.Tool.Detector;
            bool held=kit.Held==item;
            bool stored=kit.Selected>=Inventory.BeltSize;
            Fill(676,115,258,119,dim);
            GUI.DrawTexture(new Rect(696,122,218,105),game.Tools.Portrait(item),ScaleMode.ScaleToFit);
            Text(676,245,ToolName(item,true),21,frost,265);
            string spec=oxygen?kit.Charge:detector?"64 m    Automatic sweep":"6×    Optical magnification";
            Text(676,278,spec,16,oxygen && kit.Reserve<=0?amber:water,262);
            Text(676,320,oxygen?kit.Delivery:detector?"Hold right click to identify":"Hold right click to zoom in.",15,muted,266);
            if(detector) Text(676,343,"plants and animals.",15,muted,266);
            bool disabled=kit.Dragging>=0 || !stored && oxygen && !kit.Ready;
            string action=stored?"Add to quick access":oxygen?kit.Ready?"Refill suit":kit.Reserve>0?"Suit full":"Spent":held?"Stow":"Equip";
            if(disabled) Text(676,393,action,16,muted,258,true);
            else if(Button(new Rect(676,385,258,46),action,true)) kit.Use(game,kit.Selected);

            Fill(36,468,898,1,line);
            string hint=kit.Moving?kit.Hover<0 || kit.Hover==kit.Dragging?"Release to cancel":
                kit[kit.Hover]==Inventory.Tool.None?"Release to move":"Release to swap":
                "Click to inspect. Drag between slots to move or swap.";
            Text(36,486,hint,16,kit.Moving?water:frost,570);
            bool live=game.Crew?.Active==true;
            Text(36,516,kit.Moving?"Right click or Esc to cancel":
                live?"Flight continues in multiplayer     /     Tab or Esc to return":"Flight paused     /     Tab or Esc to return",
                14,live && !kit.Moving?amber:muted,550);
            if(Button(new Rect(759,494,175,44),"Close")) kit.Close(game);
            GUI.EndGroup();
            if(kit.Moving)
            {
                var pos=kit.Pointer;
                Fill(pos.x-51,pos.y-31,102,62,water);
                Fill(pos.x-50,pos.y-30,100,60,dim);
                GUI.DrawTexture(new Rect(pos.x-45,pos.y-23,90,46),game.Tools.Portrait(item),ScaleMode.ScaleToFit);
            }
        }

        void DrawMonocular(float w,float h)
        {
            if(!aperture)
            {
                const int size=512;
                var pixels=new Color32[size*size];
                for(int i=0;i<pixels.Length;i++)
                {
                    float x=(2f*(i%size)+1)/size-1,y=(2f*(i/size)+1)/size-1;
                    float r=Mathf.Sqrt(x*x+y*y);
                    float cut=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.943f,.951f,r));
                    float shade=.38f*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.72f,.95f,r));
                    pixels[i]=new Color(.003f,.008f,.012f,Mathf.Max(shade,cut));
                }
                aperture=KitTexture(size,size,pixels,"Monocular aperture");
            }
            float cx=w*.5f,cy=h*.5f;
            var surround=new Color(.003f,.008f,.012f);
            Fill(0,0,cx-cy+1,h,surround);
            Fill(cx+cy-1,0,cx-cy+1,h,surround);
            GUI.DrawTexture(new Rect(cx-cy,0,h,h),aperture);

            // Angle marks are spaced by ten milliradians, calibrated against
            // the actual projection throughout the camera's zoom transition.
            float focal=cy/Mathf.Tan(game.eyes.fieldOfView*Mathf.Deg2Rad*.5f);
            void Mark(float x,float y,float width,float height)
            {
                Fill(x-1,y-1,width+2,height+2,new Color(0,0,0,.55f));
                Fill(x,y,width,height,new Color(.8f,1,.94f,.82f));
            }
            for(int i=-5;i<=5;i++)
            {
                float x=focal*Mathf.Tan(i*.01f);
                float length=i==0?12:Mathf.Abs(i)==5?9:5;
                Mark(cx+x-.65f,cy-length*.5f,1.3f,length);
            }
            float span=focal*Mathf.Tan(.05f);
            Mark(cx-span,cy-.6f,2*span,1.2f);
            Fill(cx-84,h*.85f,168,31,panel);
            Text(cx-84,h*.85f,"6×     /     10 mrad",15,frost,168,true);
        }

        static Texture2D KitTexture(int width,int height,Color32[] pixels,string name)
        {
            var texture=new Texture2D(width,height,TextureFormat.RGBA32,true)
            {name=name,wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Trilinear};
            texture.SetPixels32(pixels);
            texture.Apply(true,true);
            return texture;
        }
    }
}
