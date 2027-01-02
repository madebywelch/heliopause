using System;
using UnityEngine;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    public sealed partial class Expedition
    {
        // A result belongs to the surface where the action happened. Opening a
        // window suspends a world result. Leaving a window retires its answer.
        internal enum Surface { World, Pack, Printer, Map, Book, Quests }
        internal Surface ScreenNow => Reading?Surface.Book:QuestsOpen?Surface.Quests:Map.Open?Surface.Map:
            !Pack.Open?Surface.World:Pack.Printer!=null?Surface.Printer:Surface.Pack;
        internal Surface AnswerAt { get; private set; }
        internal Vector2 AnswerPoint { get; private set; }
        string notice="";
        bool cabinOnly;
        bool InCabinView => !Outside && !Exterior;

        // Until the ship has a dedicated indicator, keep the only warning
        // aboard. Discard it on leaving, even partway through a message.
        internal void CabinNotice(string text,float duration=3)
        {
            if(!InCabinView) return;
            Notify(text,duration);
            cabinOnly=true;
        }

        float remaining;
        string[] noticeLines;
        int lastPaint=-1;
        internal Tool Pickup { get; private set; }
        internal (string weight,string target) PickupParts { get; private set; }
        string destination;
        int lumps;

        internal string Answer => remaining>0 && (!cabinOnly || InCabinView)?notice:"";
        public string Message => Answer.Length>0?Answer:
            advice?.Seen==true && advice.Live()?advice.Text:"";

        // Legacy wall-clock durations still map to three visible seconds.
        void Notify(string text,float duration=3) => NotifyVisible(text,3);

        internal void NotifyVisible(string text,float seconds,string[] lines=null)
        {
            cabinOnly=false;
            notice=text??"";
            if(advice?.Text==notice) advice=null;
            remaining=seconds;
            noticeLines=lines;
            Pickup=Tool.None;
            AnswerAt=ScreenNow;
            if(AnswerAt!=Surface.World) AnswerPoint=Hands.Point;
        }

        internal void Collected(Tool item,string box,bool full)
        {
            if(Stuff.IsOre(item))
            {
                Map.Mined(this,Stuff.Ore(item));
                Reward(FreightPeer,Experience.Ore,(int)Stuff.Ore(item));
            }
            int count=remaining>0 && Pickup==item && destination==box?lumps+1:1;
            string where=box==null?"Pack":"ore box";
            Notify(PickupNotice(item,count,where,full,out var parts));
            PickupParts=parts;
            // A lump can land after the pilot has opened a window.
            AnswerAt=Surface.World;
            Pickup=item;
            destination=box;
            lumps=count;
        }

        // Only a painted completion replaces the matching printer receipt.
        internal void DismissPickup(Quest quest)
        {
            if(AnswerAt!=ScreenNow || remaining<=0) return;
            var item=quest==Quest.Lamp?Tool.Lamp:quest==Quest.Canister?Tool.Canister:Tool.None;
            if(item!=Tool.None && notice==Items.Of(item).Name+" taken") remaining=0;
        }

        internal static string PickupNotice(Tool item,int count,string where,bool full) =>
            PickupNotice(item,count,where,full,out _);

        static string PickupNotice(Tool item,int count,string where,bool full,out (string weight,string target) parts)
        {
            parts=($"+{count*Stuff.LumpKg:0} kg",full?"Box full":"→ "+where);
            return $"{Items.Of(item).Name} {parts.weight}{(full?". ":" ")}{parts.target}";
        }

        // One contextual offer, never a backlog. A covered clue is still
        // available on a later encounter until a repaint acknowledges it.
        sealed class Advice
        {
            internal string Text;
            internal Func<bool> Live;
            internal Action Display;
            internal int Priority;
            internal bool Seen,Furnace;
            internal float Left=6;
        }
        Advice advice;

        internal void Suggest(string text,Func<bool> live,Action display=null,int priority=0,bool furnace=false)
        {
            if(!Settings.hints || !Settings.hud || ScreenNow!=Surface.World || AtTitle) return;
            if(advice!=null && advice.Live() && (advice.Priority>priority || advice.Text==text)) return;
            advice=new Advice { Text=text,Live=live,Display=display,Priority=priority,Furnace=furnace };
        }

        internal void ClearMessages()
        {
            remaining=0;
            advice=null;
        }

        internal string ReadRow(bool allowAdvice,bool powerQuest=false)
        {
            var here=ScreenNow;
            if(cabinOnly && !InCabinView) remaining=0;
            if(AnswerAt!=Surface.World && AnswerAt!=here) remaining=0;
            if(advice!=null && (!Settings.hints || !Settings.hud || here!=Surface.World || !advice.Live())) advice=null;
            float elapsed=lastPaint==Time.frameCount?0:Time.unscaledDeltaTime;
            lastPaint=Time.frameCount;
            if(remaining>0 && AnswerAt==here)
            {
                // Only the painted row advances. Answer keeps the whole result for the Builder.
                string line=noticeLines==null?notice:noticeLines[remaining>6?0:remaining>3?1:2];
                remaining-=elapsed;
                return line;
            }
            if(!allowAdvice || advice==null || powerQuest && advice.Furnace) return null;
            var offer=advice;
            if(!offer.Seen)
            {
                offer.Seen=true;
                offer.Display?.Invoke();
            }
            offer.Left-=elapsed;
            if(offer.Left<=0) advice=null;
            return offer.Text;
        }

        // Read the live cause, in urgency order. No repeating notification
        // timer. Terrain and gear retain their own onset sounds.
        internal string Danger
        {
            get
            {
                if(Walk.Returning) return Route.Active?"Warp. The reel is bringing you in.":
                    Walk.AirLeft<Spacewalk.Recall(Outfit)?"The reel is bringing you in.":
                    !InOrbit?"Ground below. Reel pulling you in.":"Air ahead. The reel is bringing you in.";
                if(Walk.Floating && !Walk.Left && Walk.WindPull) return "Air drag on the suit";
                return null;
            }
        }
    }
}
