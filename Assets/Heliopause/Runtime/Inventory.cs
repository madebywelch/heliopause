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
            if(!Pack.Open || Lost || !Paused || !(available>0)) return 0;
            double accepted=Math.Min(SuitCapacity-suitSeconds,available);
            if(!(accepted>0)) return 0;
            suitSeconds+=accepted;
            if(suitSeconds>=SuitCapacity) RefillingSuit=false;
            return accepted;
        }
    }

    public sealed class Inventory
    {
        const int Cartridge=180;
        public const int Magnification=6;
        public bool Open { get; private set; }
        enum Tool { None, Monocular, Detector }
        Tool heldTool;
        public bool Equipped => heldTool==Tool.Monocular;
        public bool ScannerEquipped => heldTool==Tool.Detector;
        public HandheldScanner Scanner { get; }=new();
        public bool Scoped { get; private set; }
        public double Reserve { get; private set; }=Cartridge;
        internal string Supply { get; private set; }
        internal string Charge { get; private set; }
        internal string Delivery { get; private set; }
        internal bool Ready { get; private set; }

        internal void Hide()
        {
            Open=Scoped=false;
            Scanner.Reset();
        }

        internal void Tick(Expedition game,float dt)
        {
            if(ScannerEquipped && !Open && OnFoot(game)) Scanner.Tick(game,dt);
            else if(Scanner.Operating) Scanner.Reset();
        }

        internal void Reset()
        {
            Hide();
            heldTool=Tool.None;
            Reserve=Cartridge;
        }

        internal static bool OnFoot(Expedition game) => game.Seat==Expedition.Station.Walking &&
            !game.ChangingSeat && !game.Exterior && !game.Lost;

        internal float View(Expedition game,float normal,bool held)
        {
            Scoped=Equipped && held && OnFoot(game) && !game.Paused;
            if(!Scoped) return held?28:normal;
            // Magnification scales the focal length, not the field angle.
            return 2*Mathf.Rad2Deg*Mathf.Atan(Mathf.Tan(normal*Mathf.Deg2Rad*.5f)/Magnification);
        }

        void Inspect(Expedition game,double transferred)
        {
            Supply=Avionics.TimeLeft(game.SuitSeconds);
            Charge=Reserve>0?Avionics.TimeLeft((float)Reserve)+" remaining":"Cartridge empty";
            Ready=Reserve>0 && game.Air<100;
            Delivery=transferred>0?Avionics.TimeLeft((float)transferred)+" transferred to suit.":
                Reserve<=0?"No reserve oxygen left.":Ready?"Only the oxygen you need is drawn.":"Suit full. Reserve held for later.";
        }

        internal void Refill(Expedition game)
        {
            if(!Open || !Ready || game.AtTitle) return;
            double accepted=game.FillSuit(Reserve);
            Reserve-=accepted;
            Inspect(game,accepted);
        }

        internal void Close(Expedition game)
        {
            if(!Open) return;
            game.SetPaused(false);
            Hide();
        }

        internal void Equip(Expedition game,bool detector=false)
        {
            var tool=detector?Tool.Detector:Tool.Monocular;
            if(!Open || !game.Paused || game.AtTitle || game.Lost || heldTool!=tool && !OnFoot(game)) return;
            heldTool=heldTool==tool?Tool.None:tool;
            Close(game);
            game.SwitchSound(heldTool!=Tool.None);
        }

        // Keyboard actions and the pointer share the same guarded commands.
        // Consume the closing frame so no held flight or suit key leaks through.
        internal bool Handle(Expedition game,Keyboard k)
        {
            if(game.Lost || game.AtTitle)
            {
                Hide();
                return false;
            }
            if(Open)
            {
                if(k.escapeKey.wasPressedThisFrame || k.tabKey.wasPressedThisFrame) Close(game);
                else if(k.digit1Key.wasPressedThisFrame || k.numpad1Key.wasPressedThisFrame) Refill(game);
                else if(k.digit2Key.wasPressedThisFrame || k.numpad2Key.wasPressedThisFrame) Equip(game);
                else if(k.digit3Key.wasPressedThisFrame || k.numpad3Key.wasPressedThisFrame) Equip(game,true);
                return true;
            }
            if(game.Paused || !OnFoot(game) || Mouse.current==null) Scoped=false;
            if(game.Paused || !k.tabKey.wasPressedThisFrame) return false;
            game.SetPaused(true);
            Scoped=false;
            Scanner.Reset();
            Open=true;
            Inspect(game,0);
            return true;
        }
    }

    public sealed partial class Instruments
    {
        Texture2D bottle,optic,aperture,scannerArt;

        void DrawInventory(float w,float h)
        {
            var kit=game.Pack;
            if(!bottle) bottle=KitPortrait(false);
            if(!optic) optic=KitPortrait(true);
            if(!scannerArt) scannerArt=ScannerPortrait();
            Fill(0,0,w,h,new Color(.002f,.005f,.009f,.67f));
            GUI.BeginGroup(new Rect((w-784)/2,(h-598)/2,784,598));
            Fill(0,0,784,598,ink);
            Fill(0,0,784,2,line);
            Fill(0,0,112,2,water);
            Text(35,22,"Inventory",29,frost,285);
            var air=game.Air<25?amber:water;
            Text(506,22,"Suit oxygen",15,muted,140);
            Text(684,19,kit.Supply,19,frost,68,true);
            Fill(507,59,240,4,line);
            Fill(507,59,2.4f*game.Air,4,air);
            Fill(36,90,712,1,line);

            void Item(float y,Texture2D image,string title,string detail,string info,Color color)
            {
                Fill(36,y+13,160,112,dim);
                GUI.DrawTexture(new Rect(39,y+30,154,77),image,ScaleMode.ScaleToFit);
                Text(223,y+14,title,21,frost,333);
                Text(223,y+48,detail,16,color,333);
                Text(223,y+80,info,15,muted,346);
                Fill(36,y+138,712,1,line);
            }

            bool onFoot=Inventory.OnFoot(game);
            Item(96,bottle,"Oxygen cartridge",kit.Charge,kit.Delivery,kit.Reserve>0?water:amber);
            if(kit.Ready)
            {
                if(Button(new Rect(585,143,163,44),"1     Refill suit",true)) kit.Refill(game);
            }
            else Text(585,151,kit.Reserve>0?"Suit full":"Spent",16,muted,163,true);

            Item(240,optic,"Field monocular",kit.Equipped?"6×    Equipped":"6×    Optical magnification",
                onFoot?"Hold right click to look through it.":"Available on foot in first person.",water);
            if(kit.Equipped || onFoot)
            {
                if(Button(new Rect(585,287,163,44),kit.Equipped?"2     Stow":"2     Equip",true)) kit.Equip(game);
            }
            else Text(585,295,"Stowed",16,muted,163,true);
            Item(384,scannerArt,"Handheld life detector",kit.ScannerEquipped?"64 m    Equipped":"64 m    Automatic sweep",
                onFoot?"Hold right click to identify plants and animals.":"Available on foot in first person.",water);
            if(kit.ScannerEquipped || onFoot)
            {
                if(Button(new Rect(585,431,163,44),kit.ScannerEquipped?"3     Stow":"3     Equip",true)) kit.Equip(game,true);
            }
            else Text(585,439,"Stowed",16,muted,163,true);
            Text(36,543,"Flight paused",15,muted,210);
            Text(223,543,"Tab or Esc to return",15,muted,300);
            if(Button(new Rect(585,538,163,42),"Close")) kit.Close(game);
            GUI.EndGroup();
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
        // Orthographic cut of a turned pressure bottle or optical barrel.
        // Sweep the profiles once at double resolution, retaining the glass
        // and metal highlights even in the small inventory thumbnails.
        static Texture2D KitPortrait(bool lens)
        {
            const int width=384,height=192;
            const float tilt=.44f;
            var pixels=new Color32[width*height];
            var alloy=new Color(.71f,.76f,.77f);
            var carbon=new Color(.19f,.24f,.27f);
            var rubber=new Color(.095f,.128f,.15f);
            var enamel=new Color(.21f,.72f,.69f);
            var brass=new Color(.89f,.61f,.29f);
            void Turn(int a,int b,int radius,Color finish,bool ribs=false,bool glass=false)
            {
                for(int row=height/2-2*radius;row<height/2+2*radius;row++)
                {
                    float y=(row+.5f-height/2)*.5f;
                    float reach=Mathf.Sqrt(radius*radius-y*y);
                    float shine=Mathf.Clamp01(1-Mathf.Abs(y/radius-.53f)*4);
                    var color=finish*(.58f+.38f*y/radius+.32f*reach/radius)+
                        Color.white*(.28f*shine*shine+.16f*Mathf.Pow(Mathf.Abs(y/radius),9));
                    int left=Mathf.Max(0,Mathf.RoundToInt((a-tilt*reach)*2));
                    int end=Mathf.Min(width,Mathf.RoundToInt((b+tilt*reach)*2));
                    for(int col=left;col<end;col++)
                    {
                        float x=(col+.5f)*.5f-b;
                        Color shade=color;
                        if(x>-tilt*reach)
                        {
                            float side=x/(tilt*radius),up=y/radius;
                            float r=side*side+up*up;
                            shade=finish*(.57f+.25f*up+.48f*Mathf.Clamp01((r-.86f)*8));
                            if(glass)
                            {
                                float arc=Mathf.Clamp01(1-2*Mathf.Abs(.6f*side+.9f*up-.67f));
                                shade=Color.Lerp(new Color(.021f,.047f,.10f),new Color(.12f,.66f,.72f),
                                    arc*arc+.21f*r)+new Color(.39f,.17f,.15f)*Mathf.Pow(r,5);
                            }
                        }
                        else if(ribs && col%7<2) shade*=.45f;
                        shade.a=1;
                        pixels[row*width+col]=shade;
                    }
                }
            }

            if(lens)
            {
                Turn(17,40,19,rubber);
                Turn(21,28,20,carbon,true);
                Turn(38,47,17,alloy);
                Turn(43,61,21,carbon,true);
                Turn(60,118,25,carbon);
                Turn(66,75,26,rubber);
                Turn(77,108,26,carbon,true);
                Turn(116,120,25,brass);
                Turn(121,129,27,carbon);
                Turn(129,137,29,carbon);
                Turn(137,158,32,rubber,true);
                Turn(158,162,32,carbon);
                Turn(162,166,29,rubber);
                Turn(166,167,24,carbon,false,true);
            }
            else
            {
                Turn(19,26,22,carbon);
                Turn(23,33,26,carbon,true);
                Turn(33,120,26,alloy);
                Turn(41,45,26,enamel);
                Turn(48,71,26,enamel);
                Turn(112,121,26,enamel);
                Turn(121,128,25,alloy);
                Turn(128,134,23,alloy);
                Turn(134,139,19,alloy);
                Turn(139,145,14,carbon);
                Turn(145,151,14,brass);
                Turn(151,161,16,carbon,true);
                Turn(161,172,10,alloy);
                Turn(172,174,7,rubber);
            }
            return KitTexture(width,height,pixels,lens?"Field monocular":"Oxygen cartridge");
        }
    }
}
