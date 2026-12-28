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
        // What a suit pays in air for the weather, the cold and the heat, on top of the breath.
        internal float SuitLoad => Exposure.SuitDrain;
        // What keeps the weather off him at this moment.
        internal Outfit Clad => Bare?Outfit.None:outfit;

        // RefreshAir has just said whether this breath has to come from a suit.
        void Breathe()
        {
            bool was=Choking;
            Choking=Bare && OnSuit;
            if(!Choking) return;
            OnSuit=false;
            if(!was && !Dressing) Notify("No air",2.5f);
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
            // Nobody wakes up between two suits.
            if(change!=null)
            {
                if(change.Done<2 && (!change.Away || change.Given.HasValue)) Trade(change);
                StopChange();
            }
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

        // Puts it on at once, without the motion.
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
            Suits.Hands(eyes.transform,next);
        }

        // The suit on the hanger, or from the bag, against the one he wears. Both stay whole.
        sealed class Change
        {
            internal ItemStore From;
            internal int Place;
            internal Outfit Old, New;
            internal float Time, Seconds, Turn, Pitch, Waited;
            internal int Done;
            internal bool Bagged;
            // Asked of whoever keeps that closet, and what he said.
            internal bool Away;
            internal ItemStack? Given;
        }
        Change change;
        internal bool Dressing => change!=null;
        // Between two suits there is a moment without either.
        bool Bare => outfit==Outfit.None || change!=null && change.Time>.22f && change.Time<Lerp(change.Turn,1,.8f);

        internal bool ChangeInto(ItemStore from,int place,bool bagged=false,SuitCloset closet=null)
        {
            if(Dressing || !Inventory.OnFoot(this) || Pack.Open || (uint)place>=(uint)from.Slots.Length || !Feet.Grounded) return false;
            var next=Outfits.Worn(from.Slots[place].Item);
            if(next==Outfit.None && (outfit==Outfit.None || !from.Slots[place].Empty)) return false;
            if(Freight?.CarriedBy(FreightPeer)!=null || Cells?.Held!=null || Home?.Carried!=null || Craning) { Notify("Set that down first",2); return false; }
            Pack.Stow();
            change=new Change { From=from, Place=place, Old=outfit, New=next, Bagged=bagged, Pitch=pitch,
                Seconds=next==Outfit.None?2.5f:Outfits.Of(next).Seconds,
                // The share of the time that goes into getting out of the old one.
                Turn=outfit==Outfit.None?0:next==Outfit.None?1:.40f };
            // In a friend's ship, or as a guest in a home, somebody else keeps the closet.
            change.Away=closet!=null && (closet.Ship>=0 || closet.Site!=null && Crew?.Active==true && !Crew.IsHost);
            if(change.Away) Crew.Get<CrewClosets>().Ask(closet,place,from.Slots[place],Hand());
            return true;
        }

        // The suit he wears, as a thing.
        ItemStack Hand() => outfit==Outfit.None?default:new ItemStack { Item=Outfits.Item(outfit), Count=1, Charge=System.Math.Clamp(suitSeconds,0,SuitCapacity) };

        // The keeper of the closet has answered. Somebody else may have been faster.
        internal void Granted(bool given,in ItemStack stack)
        {
            if(change?.Away!=true || change.Done>=2) return;
            if(given) { change.Given=stack; return; }
            StopChange();
            Notify("Somebody has just taken it",2.5f);
        }

        void StopChange()
        {
            pitch=change.Pitch;
            change=null;
            Feet.Handle(default,default,0);
            Suits?.Slide(suit,true,0);
            Suits?.Slide(suit,false,0);
            Wear(outfit);
        }

        internal void Unpack(int slot) => ChangeInto(Pack.Store,slot,true);

        void TickChange(float dt)
        {
            var c=change;
            if(c==null) return;
            if(Lost || Seat!=Station.Walking || ChangingSeat || Walk.Floating || Fall.Loose) { if(c.Done<2 && (!c.Away || c.Given.HasValue)) Trade(c); StopChange(); return; }
            float next=c.Time+dt/c.Seconds;
            // Halfway he waits for the answer from the other machine, but not for ever.
            if(c.Away && !c.Given.HasValue && next>=c.Turn)
            {
                next=c.Turn-.0001f;
                c.Waited+=dt;
                if(c.Waited>4) { StopChange(); return; }
            }
            c.Time=Clamp01(next);
            float off=c.Turn>0?Clamp01(c.Time/c.Turn):1, on=c.Turn<1?Clamp01((c.Time-c.Turn)/(1-c.Turn)):0;
            if(c.Done==0 && c.Turn>0 && off>.06f) { c.Done=1; sounds.Suit.Latch(false); sounds.Suit.Rustle(1); }
            if(c.Done<2 && off>=1) { Trade(c); sounds.Suit.Rustle(.9f); }
            if(c.Done==2 && on>.36f) { c.Done=3; sounds.Suit.Rustle(.95f); }
            if(c.Done==3 && on>.62f) { c.Done=4; sounds.Suit.Rustle(1.1f); }
            if(c.Done==4 && on>.90f) { c.Done=5; sounds.Suit.Latch(true); }
            // The eyes go down to the arms and come up again.
            float look=SmoothStep(0,1,InverseLerp(0,.12f,c.Time))*(1-SmoothStep(0,1,InverseLerp(.88f,1,c.Time)));
            pitch=Lerp(c.Pitch,34,look);
            Arms(c,off,on,look);
            if(c.Time<1) return;
            change=null;
            Feet.Handle(default,default,0);
            Suits?.Slide(suit,true,0);
            Suits?.Slide(suit,false,0);
            Suits?.Dress(suit,outfit);
            if(!Crew.Visiting) Journey.Save(this,true);
        }

        void Arms(Change c,float off,float on,float weight)
        {
            // One arm stretches out and the other hand draws the sleeve along it.
            float left, right;
            if(off<1) (left,right)=(InverseLerp(.14f,.52f,off),InverseLerp(.50f,.88f,off));
            else (left,right)=(InverseLerp(.10f,.44f,on),InverseLerp(.42f,.76f,on));
            bool first=off<1?off<.51f:on<.43f;
            float sleeve=first?left:right, side=first?-1:1;
            float along=off<1?sleeve:1-sleeve; // 0 at the elbow, 1 at the hand
            var reach=new Vector3(side*.10f,1.20f,.46f);
            var elbow=new Vector3(side*.23f,1.10f,.20f);
            var grip=Vector3.Lerp(elbow,reach,Lerp(.25f,.9f,along))+new Vector3(-side*.045f,.055f,.02f);
            // Last, both hands close the ring at the neck.
            float ring=on>0?SmoothStep(0,1,InverseLerp(.74f,.84f,on)):1-SmoothStep(0,1,InverseLerp(.04f,.14f,off));
            var a=Vector3.Lerp(reach,new Vector3(side*.13f,1.38f,.20f),ring);
            var b=Vector3.Lerp(grip,new Vector3(-side*.13f,1.38f,.20f),ring);
            Feet.Handle(first?a:b,first?b:a,weight);
            if(Suits==null) return;
            // The old sleeves leave over the hand, and the new ones come from there.
            Suits.Slide(suit,true,off<1?left:1-left);
            Suits.Slide(suit,false,off<1?right:1-right);
        }

        // The one moment in which both suits change places. Before and after it a save is whole.
        void Trade(Change c)
        {
            c.Done=2;
            var given=c.Given??c.From.Slots[c.Place];
            if(!c.Away)
            {
                c.From.Slots[c.Place]=Hand();
                c.From.Revision++;
            }
            outfit=c.New;
            suitSeconds=c.New==Outfit.None?SuitCapacity:given.Charge;
            Pack.Fit(c.New);
            TurnOut(c.Bagged || c.Away?null:c.From);
            Wear(c.New);
            closets.Hung();
        }

        // What the new suit has no pocket for goes on the shelf of the closet. What was put
        // there the last time comes back, as far as there is room.
        readonly System.Collections.Generic.List<(ItemStore shelf,int at,Tool item,int slot)> aside=new();
        void TurnOut(ItemStore shelf)
        {
            var pack=Pack.Store;
            bool Move(ItemStore a,int i,ItemStore b,int j) => Items.Move(a,i,a.Revision,b,j,b.Revision);
            for(int i=0;i<Inventory.SlotCount;i++)
            {
                if(pack.Slots[i].Empty || pack.Takes(i,pack.Slots[i].Item)) continue;
                var item=pack.Slots[i].Item;
                int at=-1;
                for(int k=i<Inventory.BeltSize?0:Inventory.BeltSize;k<Inventory.SlotCount && at<0;k++)
                    if(pack.Slots[k].Empty && pack.Takes(k,item)) at=k;
                if(at>=0) { Move(pack,i,pack,at); continue; }
                if(shelf==null) continue;
                at=shelf.Room(item,shelf.Hangers);
                if(at>=0 && Move(pack,i,shelf,at)) aside.Add((shelf,at,item,i));
            }
            if(shelf==null) return;
            for(int n=aside.Count-1;n>=0;n--)
            {
                var (from,at,item,slot)=aside[n];
                if(from!=shelf) continue;
                if(from.Slots[at].Item!=item) { aside.RemoveAt(n); continue; }
                if(pack.Slots[slot].Empty && pack.Takes(slot,item) && Move(from,at,pack,slot)) aside.RemoveAt(n);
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
            if(aimed.Ship<0 && !aimed.OpenRail) Prompt+=(Prompt.Length>0?"      ":"")+"F   Shelf";
            return true;
        }

        void UseCloset()
        {
            if(aimed!=null) ChangeInto(aimed.Store,hanger,false,aimed);
        }

        void OpenShelf()
        {
            if(aimed==null || Dressing || aimed.Ship>=0 || aimed.OpenRail) return;
            aimed.Open(this);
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
