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

    public sealed partial class Inventory
    {
        internal const int Cartridge=180;
        public const int Magnification=6;
        public const int BeltSize=8, SlotCount=BeltSize*4;
        public enum Tool { None, Cartridge, Monocular, Detector }
        internal string StoredCount { get; private set; }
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
            Reserve<=0?"Reserve depleted.":Ready?"Draw only what the suit needs.":"Restores oxygen to your suit.";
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
            CountStored();
        }

        void CountStored()
        {
            int n=0;
            for(int i=BeltSize;i<SlotCount;i++) if(slots[i]!=Tool.None) n++;
            StoredCount=$"{n} / {SlotCount-BeltSize}";
        }

        internal void Hide()
        {
            CancelDrag();
            Hover=-1;
            Open=Scoped=false;
            Scanner.Reset();
        }

        static bool Carrying(Expedition game) =>
            game.Freight?.CarriedBy(game.FreightPeer)!=null || game.Cells?.Held!=null;

        internal void Tick(Expedition game,float dt)
        {
            if(Carrying(game))
            {
                equipped=Tool.None;
                transferEnd=0;
                Scoped=false;
                if(Scanner.Operating) Scanner.Reset();
                return;
            }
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
            if(Carrying(game)) held=false;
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
                CountStored();
                var stored=slots[from>=BeltSize?from:slot];
                if(stored==equipped) equipped=Tool.None;
                if(stored==Tool.Cartridge) transferEnd=0;
            }
            return true;
        }

        internal void Use(Expedition game,int slot)
        {
            if(!OnFoot(game) || Carrying(game) || Open!=game.Paused || Dragging>=0 || this[slot]==Tool.None) return;
            Selected=slot;
            if(slot>=BeltSize)
            {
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

        internal const int Width=1160,Height=684;
        public static Rect SlotRect(int slot,float w,float h)
        {
            if((uint)slot>=SlotCount) return default;
            return new Rect((w-Width)*.5f+36+91*(slot%BeltSize),
                (h-Height)*.5f+(slot<BeltSize?481:145+91*(slot/BeltSize-1)),84,84);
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
            if(!OnFoot(game) || Carrying(game))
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
        static readonly string[] BeltKeys={"1","2","3","4","5","6","7","8"};
        static readonly Color Graphite=new(.012f,.014f,.015f),Inset=new(.007f,.008f,.009f),
            Lip=new(.046f,.049f,.048f),SteelText=new(.54f,.53f,.47f),Ivory=new(.97f,.91f,.78f),
            Brass=new(1,.42f,.087f),Burnished=new(.14f,.073f,.027f);

        static string ToolName(Inventory.Tool item) => item switch
        {
            Inventory.Tool.Cartridge => "Oxygen cartridge",
            Inventory.Tool.Monocular => "Field monocular",
            Inventory.Tool.Detector => "Handheld life detector",
            _ => ""
        };

        static void Plate(Rect r,Color color,float radius=5,float border=0) =>
            GUI.DrawTexture(r,Texture2D.whiteTexture,ScaleMode.StretchToFill,true,0,color,border,radius);

        bool KitButton(Rect r,string label,bool primary=false)
        {
            bool hover=r.Contains(Event.current.mousePosition);
            var accent=hover?Ivory:Brass;
            Plate(r,primary?accent:hover?Lip:Graphite);
            if(!primary) Plate(r,hover?Ivory:SteelText,5,1);
            Text(r.x,r.y+(r.height-31)*.5f,label,17,primary?Inset:Ivory,r.width,true);
            return GUI.Button(r,GUIContent.none,GUIStyle.none);
        }

        void KitImage(Inventory.Tool item,Rect r)
        {
            var image=game.Tools.Portrait(item);
            var shadow=r;
            shadow.y+=r.height*.034f;
            GUI.color=new Color(0,0,0,.52f);
            GUI.DrawTexture(shadow,image,ScaleMode.ScaleToFit);
            GUI.color=Color.white;
            GUI.DrawTexture(r,image,ScaleMode.ScaleToFit);
        }

        void DrawHotbar(float w,float h)
        {
            var kit=game.Pack;
            float start=(w-508)*.5f,y=h-73;
            for(int i=0;i<Inventory.BeltSize;i++)
            {
                var item=kit[i];
                bool empty=item==Inventory.Tool.None,held=!empty && item==kit.Held;
                float x=start+64*i;
                var r=new Rect(x,y,60,51);
                Plate(r,held?Burnished:new Color(.008f,.009f,.01f,empty?.45f:.86f));
                Plate(r,held?Brass:new Color(.51f,.47f,.4f,empty?.18f:.34f),5,held?2:1);
                Text(x+1,y-3,BeltKeys[i],13,held?Brass:empty?SteelText:Ivory,17,true);
                if(empty) continue;
                GUI.DrawTexture(new Rect(x+10,y+4,46,41),game.Tools.Portrait(item),ScaleMode.ScaleToFit);
                if(item==Inventory.Tool.Cartridge) Fill(x+8,y+45,44*(float)(kit.Reserve/180),2,Brass);
            }
        }

        void InventorySlot(Inventory kit,int i)
        {
            var r=Inventory.SlotRect(i,Inventory.Width,Inventory.Height);
            var item=kit[i];
            bool empty=item==Inventory.Tool.None;
            bool ghost=kit.Moving && kit.Dragging==i;
            bool over=kit.Hover==i && !ghost && (kit.Moving || !empty);
            bool selected=kit.Selected==i && !ghost;
            bool held=!empty && kit.Held==item;
            bool belt=i<Inventory.BeltSize;
            float x=r.x,y=r.y;
            Plate(r,over?Burnished:selected?new Color(.082f,.053f,.031f):empty||ghost?Inset:new Color(.026f,.03f,.031f));
            Plate(r,over?Ivory:selected?Brass:held?SteelText:Lip,5,over||selected?2:1);
            if(belt) Text(x+3,y-2,BeltKeys[i],15,selected||held?Brass:SteelText,23,true);
            if(empty || ghost)
            {
                if(over || ghost)
                {
                    Fill(x+34,y+41,16,2,over?Brass:SteelText);
                    Fill(x+41,y+34,2,16,over?Brass:SteelText);
                }
                return;
            }
            KitImage(item,belt?new Rect(x+8,y+12,70,64):new Rect(x+5,y+6,74,71));
            if(held) Fill(x+31,y+2,22,3,Brass);
            if(item==Inventory.Tool.Cartridge)
            {
                Fill(x+14,y+76,56,2,Lip);
                Fill(x+14,y+76,56*(float)(kit.Reserve/180),2,Brass);
            }
        }

        void DrawInventory(float w,float h)
        {
            var kit=game.Pack;
            Fill(0,0,w,h,new Color(.002f,.003f,.004f,.68f));
            GUI.BeginGroup(new Rect((w-Inventory.Width)*.5f,(h-Inventory.Height)*.5f,Inventory.Width,Inventory.Height));
            var pane=new Rect(0,0,Inventory.Width,Inventory.Height);
            Plate(pane,Graphite,12);
            Plate(pane,Lip,12,1);
            if(!emblem) MakeEmblem();
            GUI.DrawTexture(new Rect(31,17,52,52),emblem);
            Text(97,20,"Inventory",30,Ivory,265);
            Text(824,15,"Suit oxygen",16,SteelText,175);
            Text(1044,11,kit.Supply,21,Ivory,80,true);
            Fill(824,55,300,4,Lip);
            Fill(824,55,3*game.Air,4,game.Air<25?Brass:Ivory);
            Fill(36,86,1088,1,Lip);
            Fill(790,109,1,457,Lip);
            Text(36,99,"Storage",20,Ivory,230);
            Text(664,102,kit.StoredCount,15,SteelText,93,true);
            Text(36,434,"Quick access",20,Ivory,230);
            Text(533,437,"Use keys 1 to 8 on foot",15,SteelText,224,true);
            for(int i=0;i<Inventory.SlotCount;i++) InventorySlot(kit,i);

            var item=kit[kit.Selected];
            bool oxygen=item==Inventory.Tool.Cartridge;
            bool detector=item==Inventory.Tool.Detector;
            bool held=kit.Held==item;
            bool stored=kit.Selected>=Inventory.BeltSize;
            var illustration=new Rect(824,110,300,232);
            Plate(illustration,new Color(.021f,.024f,.025f),7);
            KitImage(item,new Rect(827,120,294,207));
            Text(824,357,ToolName(item),23,Ivory,304);
            string spec=oxygen?kit.Charge:detector?"64 m   /   Automatic sweep":"6×   /   Optical magnification";
            Text(824,393,spec,16,Brass,301);
            Text(824,434,oxygen?kit.Delivery:detector?"Hold right click to identify plants":"Hold right click to zoom in.",15,SteelText,302);
            if(detector) Text(824,456,"and animals.",15,SteelText,302);
            string action=stored?"Add to quick access":oxygen?kit.Ready?"Refill suit":kit.Reserve>0?"Suit full":"Cartridge empty":held?"Stow":"Equip";
            if(kit.Dragging>=0 || !stored && oxygen && !kit.Ready)
                Text(824,524,action,17,SteelText,300,true);
            else if(KitButton(new Rect(824,515,300,50),action,true)) kit.Use(game,kit.Selected);

            Fill(36,593,1088,1,Lip);
            string hint=kit.Moving?kit.Hover<0 || kit.Hover==kit.Dragging?"Release to cancel":
                kit[kit.Hover]==Inventory.Tool.None?"Release to move":"Release to swap":
                "Click to inspect. Drag between slots to move or swap.";
            Text(36,605,hint,16,kit.Moving?Brass:Ivory,700);
            bool live=game.Crew?.Active==true;
            Text(36,633,kit.Moving?"Right click or Esc to cancel":
                live?"Flight continues in multiplayer     /     Tab or Esc to return":"Flight paused     /     Tab or Esc to return",
                14,live && !kit.Moving?Brass:SteelText,700);
            if(KitButton(new Rect(950,615,174,46),"Close")) kit.Close(game);
            GUI.EndGroup();
            if(kit.Moving)
            {
                var pos=kit.Pointer;
                var tile=new Rect(pos.x-46,pos.y-46,92,92);
                Plate(tile,Graphite);
                Plate(tile,Brass,5,2);
                KitImage(item,new Rect(pos.x-39,pos.y-39,78,78));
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
