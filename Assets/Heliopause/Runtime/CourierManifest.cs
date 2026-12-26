using UnityEngine;

namespace Heliopause
{
    // One sealed dispatch per flight. Only a successful handoff posts credits.
    // An abandoned session loses the packet, never the pilot's earnings.
    public sealed class CourierManifest
    {
        const string Wallet="Heliopause.Courier.Credits";
        public int Destination {get; private set;}=-1;
        public int Fee {get; private set;}
        public int Credits {get; private set;}
        public bool Loaded => Destination>=0;
        int receipt;
        GUIStyle font;
        readonly Color gold=new(1,.75f,.42f), bright=new(.88f,.94f,.96f),
            soft=new(.60f,.72f,.77f), accent=new(.46f,.92f,.90f);

        public void ReadBalance()
        {
            if(!Application.isBatchMode) Credits=Mathf.Max(0,PlayerPrefs.GetInt(Wallet,0));
        }

        public static int Quote(int origin,int destination)
        {
            if((uint)origin>=OceanWorld.WorldCount || (uint)destination>=OceanWorld.WorldCount ||
                origin==destination) return 0;
            int crossing=Mathf.RoundToInt((float)BinarySystem.Distance(origin,destination)/1_000_000)*10;
            return 500+crossing+(destination==1?450:destination==3?250:0);
        }

        public bool Load(int origin,int destination,bool landed)
        {
            if(!landed || Loaded || Quote(origin,destination)==0) return false;
            Fee=Quote(origin,destination);
            Destination=destination;
            receipt=0;
            return true;
        }

        public bool Deliver(int world,bool landed)
        {
            if(!landed || !Loaded || world!=Destination || Credits>int.MaxValue-Fee) return false;
            receipt=Fee;
            Credits+=Fee;
            Destination=-1;
            Fee=0;
            return true;
        }

        static string Packet(int world) => world switch
        {
            0=>"Tide survey",
            1=>"Storm recorder",
            2=>"Seed archive",
            _=>"Ice core"
        };

        public void Draw(Expedition game,int selected,Rect area) => Dispatch(game,selected,area,false);
        public void Activate(Expedition game,int selected) => Dispatch(game,selected,default,true);

        void Dispatch(Expedition game,int selected,Rect area,bool activate)
        {
            if((uint)selected>=OceanWorld.WorldCount || !game.Map.Open) return;
            int here=OceanWorld.World;
            bool permitted=!game.Route.Active && !game.Route.Assisting && !game.Route.Waiting &&
                !game.Crew.Visiting && !game.Lost;
            bool landed=permitted && !game.InOrbit && !game.Hovering && !game.WaterSite &&
                !game.Local.Tumbling && !game.steps.Overturned && game.PilotSpeed<1;
            int goal=Loaded?Destination:selected;
            bool local=goal==here;
            bool offer=!Loaded && !local;
            int value=Loaded?Fee:Quote(here,goal);
            bool redirect=Loaded && !local && (selected!=goal || game.Route.TargetWorld!=goal);
            bool enabled=redirect ? permitted : landed && (offer || Loaded && local);
            var button=game.Map.Dispatch;
            bool hot=!activate && enabled && button.Contains(Event.current.mousePosition);
            if(!activate && Event.current.type==EventType.Repaint)
            {
                font??=new GUIStyle(GUIStyle.none){richText=false,clipping=TextClipping.Clip};
                void Line(float y,string text,int size,Color color,TextAnchor anchor=TextAnchor.MiddleLeft)
                {
                    font.normal.textColor=font.hover.textColor=color;
                    font.fontSize=size;
                    font.alignment=anchor;
                    GUI.Label(new Rect(area.x,area.y+y,area.width,26),text,font);
                }
                Line(0,Loaded?"IN TRANSIT":"COURIER",14,accent);
                Line(0,$"{Credits:N0} cr",16,bright,TextAnchor.MiddleRight);
                if(Loaded || offer)
                {
                    Line(30,Packet(goal),19,bright);
                    Line(30,$"+{value:N0} cr",16,gold,TextAnchor.MiddleRight);
                    Line(63,$"Sealed dispatch to {OceanWorld.Name(goal)}",15,soft);
                }
                else
                {
                    Line(30,receipt>0?$"Delivered   +{receipt:N0} cr":"One dispatch per flight",18,bright);
                    Line(63,"Select another world for a quote.",15,soft);
                }
                string caption=redirect?"Show delivery waypoint":Loaded && !local?"En route to "+OceanWorld.Name(goal):
                    !Loaded && local?"Choose destination":!landed?"Land on dry ground":Loaded?"Deliver and collect":"Accept and set course";
                GUI.color=hot?new(.08f,.31f,.3f):enabled?new(.05f,.2f,.21f):new(.018f,.04f,.06f);
                GUI.DrawTexture(button,Texture2D.whiteTexture);
                GUI.color=Color.white;
                Line(116,caption,16,enabled?bright:soft,TextAnchor.MiddleCenter);
            }
            if(!activate || !enabled) return;
            if(redirect || offer && Load(here,goal,landed)) game.Map.SetCourse(game,goal);
            else if(Deliver(here,landed))
            {
                if(!Application.isBatchMode)
                {
                    PlayerPrefs.SetInt(Wallet,Credits);
                    PlayerPrefs.Save();
                }
                game.SwitchSound(true);
            }
        }
    }
}
