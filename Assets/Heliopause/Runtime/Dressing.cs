using UnityEngine;
using static UnityEngine.Mathf;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // What the player wears, how he gets in and out of it, and what the place does
    // to him through it. Nothing here forbids anything. It says so once, and then
    // the place does what it does.
    public sealed partial class Expedition
    {
        const float Airless=12, Held=60;

        Outfit outfit=Outfit.Field;
        public Outfit Outfit => outfit;
        internal SuitModel Suits { get; private set; }
        // Hangs in the player's own ship.
        internal ItemStore Closet { get; }=ItemStore.Closet();

        // 1 is a full chest and 0 the end of it.
        internal float Breath { get; private set; }=1;
        internal float Warmth => Elements.Warmth;
        float heeded=float.NegativeInfinity, furnished;
        // He needs a suit here and has none on.
        internal bool Choking { get; private set; }
        internal float Distress => Max(1-Breath,.85f*Abs(Warmth));
        // The regulator and every endurance display share the extra cost
        // of the weather and the water over the helmet.
        internal float SuitLoad => Exposure.SuitDrain+(Waters.Head>0 && Outside ?
            Wading.Breath(Waters.Head,Waters.Gravity,AmbientPressure)-1 : 0);

        // RefreshAir has just said whether this breath has to come from a suit.
        void Breathe()
        {
            bool was=Choking;
            Choking=outfit==Outfit.None && OnSuit;
            if(!Choking) return;
            OnSuit=false;
            if(!was) Notify("No air",2.5f);
        }

        void TickBody(float dt)
        {
            if((furnished-=dt)<=0) { furnished=.5f; FillClosets(.5f); }
            if(Choking)
            {
                float pressure=Outside?AmbientPressure:HomeRoom is HomeAir.Gas gas?(float)gas.Pressure:Atmosphere.Pressure(AirRoom);
                bool sea=Outside && Drowning;
                float share=sea?0:Clamp01((Outside?headAir.Oxygen*100/OutsideAir.SeaLevel:CabinOxygen)/OutsideAir.Least);
                Breath-=dt/(pressure<6 && !sea?Airless:Held/Max(.12f,1-share));
            }
            else Breath=MoveTowards(Breath,1,dt/5);
            if(Breath<=0) Faint(Outside && Drowning ? "You could not breathe under water." : "There was nothing to breathe.");
        }

        // It comes in fits, a tenth of a degree, and as little as the slider for motion asks.
        void Shiver()
        {
            float cold=InverseLerp(.25f,.8f,-Warmth)*Settings.Motion*SmoothStep(0,1,InverseLerp(.42f,.62f,PerlinNoise(Time.time*.5f,3.7f)));
            if(cold<=0 || Exterior || Seat==Station.Riding) return;
            eyes.transform.localRotation*=Quaternion.Euler(.11f*cold*Sin(Time.time*71),.08f*cold*Sin(Time.time*83+1),0);
        }

        // What is wrong with what he wears for the place behind this door. Null when it will do.
        string Unfit()
        {
            string there=InOrbit ? "Open space" : Settings.Heat(Elements.Open*1.8f+32)+" out there";
            if(outfit!=Outfit.None) return Elements.Loses(outfit,Elements.Outdoors) ? there+". More than this suit can take for long" : null;
            return InOrbit || !hullAir.Good ? "You wear no suit, and there is nothing to breathe out there" :
                Abs(Outfits.Beyond(Outfit.None,Elements.Outdoors))>12 ? "You wear no suit, and it is "+there : null;
        }

        // True for the one press that only brings the warning.
        bool Heed()
        {
            if(Outside || Time.time<heeded || Unfit() is not string why) return false;
            heeded=Time.time+25;
            Notify(why+".   E again to open",6);
            return true;
        }

        internal bool Forewarned => Time.time<heeded;

        // Whoever succumbs to cold, heat or bad air goes dark and wakes up in safety, with
        // or without a suit. It costs the way back and never the flight.
        const float Sinking=1.2f;
        float swoon;
        string blamed;
        internal bool Fainting => swoon>0;
        // Part of the usual pace that the legs still give.
        internal float Vigour => Elements.Vigour*(1-Clamp01(swoon));
        internal void Faint(string why)
        {
            if(swoon>0 || Lost || Boarding) return;
            swoon=.001f;
            blamed=why;
        }

        void Swoon(float dt)
        {
            if(swoon<=0) return;
            swoon+=dt/Sinking;
            Recovery=Max(Recovery,SmoothStep(0,1,swoon));
            if(swoon<1) return;
            swoon=0;
            bool inside=!Outside;
            Mounted?.ReleaseRider();
            Breath=1;
            Elements.Revive();
            if(!inside && !InOrbit && Home.Refuge(transform.position.magnitude,out var feet,out float heading))
            {
                Walk.Release();
                if(Seat!=Station.Walking) SetStation(Station.Walking);
                Alight(feet,heading,8);
                boarding=false;
                Recovery=1.5f;
                Notify(blamed+" You woke up at home.",6);
            }
            else
            {
                Rescue(blamed,inside);
                if(Crew?.Visiting!=true)
                {
                    if(open && !HatchBlocked) RequestHatch(false);
                    if(RampRequested && !RampBlocked) RampRequested=false;
                }
                if(Choking) Rouse();
            }
            // Enough to shut a door or a hole before it could happen again.
            if(outfit!=Outfit.None) suitSeconds=System.Math.Max(suitSeconds,.5*SuitCapacity);
        }

        // The ship has no air either. The first suit from the closet is on him when he
        // wakes up, and a cabin suit when none hangs there.
        void Rouse()
        {
            int at=Crew?.Visiting==true ? -1 : System.Array.FindIndex(Closet.Slots,s=>Outfits.Is(s.Item));
            var worn=Outfit.Cabin;
            if(at>=0)
            {
                worn=Outfits.Worn(Closet.Slots[at].Item);
                suitSeconds=Closet.Slots[at].Charge;
                Closet.Slots[at]=default;
                Closet.Revision++;
                closets.Hung();
            }
            Wear(worn);
            RefreshAir();
        }

        internal void Wear(Outfit next)
        {
            if(!Outfits.Known(next)) next=Outfit.Field;
            outfit=next;
            suitSeconds=next==Outfit.None?SuitCapacity:System.Math.Min(suitSeconds,SuitCapacity);
            if(next==Outfit.None) OnSuit=RefillingSuit=false;
            Pack.Fit(next);
            if(Suits==null) return;
            Suits.Dress(suit,next);
            Suits.Dress(pilot,next);
            if(DeskPilot) Suits.Dress(DeskPilot,next);
            Suits.Hands(eyes.transform,next);
        }

        // Only the owner of a remote rail can confirm the exchange. Until that
        // answer, the current suit is still worn and continues to protect the player.
        internal bool Dressing => Crew?.Active==true && Crew.Get<CrewClosets>()?.Waiting==true;

        internal bool ChangeInto(ItemStore from,int place,bool bagged=false,SuitCloset closet=null)
        {
            if(!Inventory.OnFoot(this) || Pack.Open || from==null || (uint)place>=(uint)from.Slots.Length || !Feet.Grounded) return false;
            var next=from.Slots[place];
            if(!next.Valid || (next.Empty ? bagged || outfit==Outfit.None : !Outfits.Is(next.Item))) return false;
            if(Freight?.CarriedBy(FreightPeer)!=null || Cells?.Held!=null || Home?.Carried!=null || Craning) { Notify("Set that down first",2); return false; }
            ItemStack worn=outfit==Outfit.None?default:new ItemStack { Item=Outfits.Item(outfit), Count=1, Charge=System.Math.Clamp(suitSeconds,0,SuitCapacity) };
            if(closet!=null && (closet.Ship>=0 || closet.Site!=null && Crew?.Active==true && !Crew.IsHost))
                return Crew?.Active==true && Crew.Get<CrewClosets>()?.Ask(closet,place,next,worn)==true;

            from.Slots[place]=worn;
            from.Revision++;
            PutOn(next,bagged?null:from);
            return true;
        }

        internal void Granted(bool given,in ItemStack stack)
        {
            if(given) PutOn(stack,null);
            else Notify("Somebody has just taken it",2.5f);
        }

        internal void Unpack(int slot) => ChangeInto(Pack.Store,slot,true);

        void PutOn(in ItemStack next,ItemStore shelf)
        {
            Pack.Stow();
            suitSeconds=next.Charge;
            Wear(Outfits.Worn(next.Item));
            TurnOut(shelf);
            closets.Hung();
            RefreshAir();
            sounds?.Suit.Latch(!next.Empty);
            Journey.Save(this,true);
        }

        // What the new suit has no pocket for goes on the shelf of the closet. What was put
        // there the last time comes back, as far as there is room.
        readonly System.Collections.Generic.List<(ItemStore shelf,int at,Tool item,int slot)> aside=new();
        void TurnOut(ItemStore shelf)
        {
            var pack=Pack.Store;
            // A rail has no shelf. Extra gear stays visible in closed pack slots,
            // as when changing away from the ship.
            bool rail=shelf==Closet && closets.OpenRail;
            bool Move(ItemStore a,int i,ItemStore b,int j) => Items.Move(a,i,a.Revision,b,j,b.Revision);
            for(int i=0;i<Inventory.SlotCount;i++)
            {
                if(pack.Slots[i].Empty || pack.Takes(i,pack.Slots[i].Item)) continue;
                var item=pack.Slots[i].Item;
                int at=-1;
                for(int k=i<Inventory.BeltSize?0:Inventory.BeltSize;k<Inventory.SlotCount && at<0;k++)
                    if(pack.Slots[k].Empty && pack.Takes(k,item)) at=k;
                if(at>=0) { Move(pack,i,pack,at); continue; }
                if(shelf==null || rail) continue;
                at=shelf.Room(item,shelf.Hangers);
                if(at>=0 && Move(pack,i,shelf,at)) aside.Add((shelf,at,item,i));
            }
            if(shelf==null) return;
            if(rail) { RecoverGear(); return; }
            for(int n=aside.Count-1;n>=0;n--)
            {
                var (from,at,item,slot)=aside[n];
                if(from!=shelf) continue;
                if(from.Slots[at].Item!=item) { aside.RemoveAt(n); continue; }
                if(pack.Slots[slot].Empty && pack.Takes(slot,item) && Move(from,at,pack,slot)) aside.RemoveAt(n);
            }
            Pack.Fit(outfit);
        }

        // Older journeys put loose gear beyond the rail's three hooks. Only take
        // whole stacks into free pockets, preserving the rest for a later visit.
        bool RailGear => System.Array.FindIndex(Closet.Slots,Closet.Hangers,s=>!s.Empty)>=0;

        void RecoverGear()
        {
            var pack=Pack.Store;
            for(int i=Closet.Hangers;i<Closet.Slots.Length;i++)
            {
                var item=Closet.Slots[i].Item;
                if(item==Tool.None || Outfits.Is(item) && pack.Fits(item)<2) continue;
                int at=pack.Free(item,Inventory.BeltSize);
                if(at<0 || !Items.Move(Closet,i,Closet.Revision,pack,at,pack.Revision)) continue;
                if(Outfits.Is(item)) Pack.Fit(outfit); // A packed suit takes two places.
            }
            Pack.Fit(outfit);
        }

        // ------------------------------------------------------------ closets

        readonly SuitClosets closets=new();
        internal void ClosetHeard() => closets.Hung();
        SuitCloset aimed;
        int hanger;

        void StartCloset()
        {
            Suits=new SuitModel(suit,suitFinish);
            Suits.Tailor();
            if(Model) closets.Install(this);
            FurnishCloset();
        }

        // The field suit of the ship is the one he wears, so its hanger is free.
        void FurnishCloset()
        {
            Closet.Clear();
            Closet.Slots[0]=ItemStack.Of(Tool.CabinSuit);
            if(Hull!=ShipType.Surveyor && Hull!=ShipType.Sounder) Closet.Slots[2]=ItemStack.Of(Tool.ColdSuit);
            Closet.Revision++;
        }

        // Tanks fill where they hang, as long as the pumps run.
        void FillClosets(float dt)
        {
            if(Crew?.Visiting==true || !Atmosphere.Pumping(Hull.Air.Entry)) return;
            for(int i=0;i<Closet.Slots.Length;i++)
                if(Outfits.Is(Closet.Slots[i].Item))
                {
                    double tank=Items.Tank(Closet.Slots[i].Item);
                    Closet.Slots[i].Charge=System.Math.Min(tank,Closet.Slots[i].Charge+dt*tank/120);
                }
        }

        bool AimCloset(Ray ray)
        {
            // The builder takes hold of a closet as of any other part.
            aimed=Build?.Active==true ? null : closets.Aim(this,ray,out hanger);
            if(aimed==null) return false;
            focus=Use.Closet;
            if(Dressing) { Prompt=""; return true; }
            var there=Outfits.Worn(aimed.Store.Slots[hanger].Item);
            Prompt=there!=Outfit.None ? $"E   Put on the {Outfits.Of(there).Name}" : outfit!=Outfit.None ? $"E   Hang up the {Outfits.Of(outfit).Name}" : "";
            // What lies on the shelf of a friend is his.
            if(aimed.Ship<0 && (!aimed.OpenRail || RailGear))
                Prompt+=(Prompt.Length>0?"      ":"")+(aimed.OpenRail?"F   Recover gear":"F   Shelf");
            return true;
        }

        void UseCloset()
        {
            if(aimed!=null) ChangeInto(aimed.Store,hanger,false,aimed);
        }

        void OpenShelf()
        {
            if(aimed==null || Dressing || aimed.Ship>=0) return;
            if(!aimed.OpenRail) { aimed.Open(this); return; }
            if(!RailGear) return;
            int before=Closet.Revision;
            RecoverGear();
            if(Closet.Revision!=before) Journey.Save(this,true);
            if(RailGear) Notify("Free more space in your pack");
        }
    }

    public sealed partial class Instruments
    {
        Texture2D narrowing;

        // The eyes say it themselves, with a suit and without one.
        void DrawBody(float w,float h)
        {
            float lack=1-game.Breath, cold=Mathf.Max(0,-game.Warmth), hot=Mathf.Max(0,game.Warmth);
            float dark=Mathf.Max(Mathf.SmoothStep(0,1,Mathf.InverseLerp(.15f,1,lack)),.8f*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.35f,1,Mathf.Max(cold,hot))));
            if(dark<=0) return;
            if(!narrowing)
            {
                const int size=256;
                var pixels=new Color32[size*size];
                for(int i=0;i<pixels.Length;i++)
                {
                    float x=(2f*(i%size)+1)/size-1, y=(2f*(i/size)+1)/size-1, r=Mathf.Sqrt(x*x+y*y);
                    pixels[i]=new Color(1,1,1,Mathf.SmoothStep(0,1,Mathf.InverseLerp(.18f,1.02f,r)));
                }
                narrowing=KitTexture(size,size,pixels,"Narrowing view");
            }
            var tint=Color.Lerp(new Color(.01f,.01f,.015f),cold>lack?new Color(.02f,.035f,.05f):hot>lack?new Color(.07f,.022f,.01f):Color.black,.6f);
            // It closes in from the edge, and only the very end takes the middle.
            float grow=Mathf.Lerp(1.35f,.52f,dark);
            tint.a=Mathf.Clamp01(1.35f*dark);
            GUI.color=tint;
            GUI.DrawTexture(new Rect(w*.5f-w*grow*.72f,h*.5f-h*grow*.72f,w*grow*1.44f,h*grow*1.44f),narrowing);
            GUI.color=Color.white;
            var edge=tint;
            float left=w*.5f-w*grow*.72f, top=h*.5f-h*grow*.72f;
            if(left>0) { Fill(0,0,left,h,edge); Fill(w-left,0,left,h,edge); Fill(left,0,w-2*left,top,edge); Fill(left,h-top,w-2*left,top,edge); }
            float end=Mathf.InverseLerp(.82f,1,dark);
            if(end>0) Fill(0,0,w,h,new Color(tint.r,tint.g,tint.b,end));
        }
    }
}
