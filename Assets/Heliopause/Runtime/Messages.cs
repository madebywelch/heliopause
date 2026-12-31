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
        int lastPaint=-1;
        Tool pickup;
        string destination;
        int lumps;

        internal string Answer => remaining>0 && (!cabinOnly || InCabinView)?notice:"";
        public string Message => Answer.Length>0?Answer:AirWarning?AirText:
            advice?.Seen==true && advice.Live()?advice.Text:"";

        // Older callers give wall-clock durations. Every action now gets three visible seconds.
        void Notify(string text,float duration=3)
        {
            cabinOnly=false;
            notice=text??"";
            remaining=3;
            pickup=Tool.None;
            AnswerAt=ScreenNow;
            if(AnswerAt!=Surface.World) AnswerPoint=Hands.Point;
        }

        internal void Collected(Tool item,string box,bool full)
        {
            if(Stuff.IsOre(item)) Map.Mined(this,Stuff.Ore(item));
            int count=remaining>0 && pickup==item && destination==box?lumps+1:1;
            string where=box==null?"Pack":"box";
            Notify($"{Items.Of(item).Name} +{count*Stuff.LumpKg:0} kg in {where}"+(full?". Box full.":""));
            // A lump can land after the pilot has opened a window.
            AnswerAt=Surface.World;
            pickup=item;
            destination=box;
            lumps=count;
        }

        // One contextual offer, never a backlog. A covered clue is still
        // available on a later encounter until a repaint acknowledges it.
        sealed class Advice
        {
            internal string Text;
            internal Func<bool> Live;
            internal Action Display;
            internal int Priority;
            internal bool Seen;
            internal float Left=6;
        }
        Advice advice;

        internal void Suggest(string text,Func<bool> live,Action display=null,int priority=0)
        {
            if(!Settings.hints || !Settings.hud || ScreenNow!=Surface.World || AtTitle) return;
            if(advice!=null && advice.Live() && (advice.Priority>priority || advice.Text==text)) return;
            advice=new Advice { Text=text,Live=live,Display=display,Priority=priority };
        }

        internal void ClearMessages()
        {
            remaining=0;
            advice=null;
        }

        internal string ReadRow(bool allowAdvice)
        {
            var here=ScreenNow;
            if(cabinOnly && !InCabinView) remaining=0;
            if(AnswerAt!=Surface.World && AnswerAt!=here) remaining=0;
            if(advice!=null && (!Settings.hints || !Settings.hud || here!=Surface.World || !advice.Live())) advice=null;
            float elapsed=lastPaint==Time.frameCount?0:Time.unscaledDeltaTime;
            lastPaint=Time.frameCount;
            if(remaining>0 && AnswerAt==here)
            {
                remaining-=elapsed;
                return notice;
            }
            if(!allowAdvice || advice==null) return null;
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

        string AirText
        {
            get
            {
                string left=Avionics.TimeLeft(Walk.AirLeft)+" of suit air left";
                if(Walk.Floating) return left+"     Hold F to haul in";
                if(Walk.State==Spacewalk.Phase.Clipped) return left+"     Step back inside";
                return !Outside && Thin && Atmosphere.Exposed(AirRoom)?"Suit air low. Close the door.    "+left:left;
            }
        }

        // Read the live cause, in urgency order. No repeating notification
        // timer. Terrain and gear retain their own onset sounds.
        internal string Danger
        {
            get
            {
                if(Choking) return Outside && Drowning?"No air under water":"No breathable air";
                if(Walk.Returning) return Route.Active?"Warp. The reel is bringing you in.":
                    Walk.AirLeft<Spacewalk.Recall(Outfit)?"Suit air low. The reel is bringing you in.":
                    !InOrbit?"Ground below. The reel is bringing you in.":"Air ahead. The reel is bringing you in.";
                if(AirWarning) return AirText;
                if(Elements.Warning!=null) return Elements.Warning;
                if(Walk.Floating && !Walk.Left && Walk.WindPull) return "Air drag on the suit";
                return null;
            }
        }
    }
}
