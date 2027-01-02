using UnityEngine;

namespace Heliopause
{
    public sealed partial class Instruments
    {
        const string PilotInput="Crew.Pilot", HostInput="Crew.Host", FindInput="Crew.Find";
        static readonly string BoardingHint=$"Land within {CrewParty.BoardingRange:0} m to board";
        GUIStyle crewField,crewNote;
        bool joinFlight,showNameHint,nameHintSeen;
        int lastCrewDraw=-2,pressedPeer=-1;
        string hostAddress,joinAddress;
        float copiedUntil,confirmEndUntil;
        const int CrewRows=4,LinkRows=12;
        string crewQuery="";
        char[] crewKeys;
        int crewKeyPage;
        int crewFirst,crewListed=-1;
        readonly System.Collections.Generic.List<(int place,float metres,CrewPilot pilot)> crewRows=new();
        readonly System.Collections.Generic.Dictionary<int,float> crewNear=new();
        static readonly System.Comparison<(int place,float metres,CrewPilot pilot)> crewOrder=(a,b)=>
            a.place!=b.place?a.place.CompareTo(b.place):a.metres!=b.metres?a.metres.CompareTo(b.metres):a.pilot.Peer.CompareTo(b.pilot.Peer);

        // Yourself, whoever asked you, your party, then the nearest. Distances
        // are those of the moment the menu opened, and a newcomer goes to the
        // end, so no row moves away under the pointer while people fly.
        void ListCrew(CrewSession crew,CrewPilot me)
        {
            if(crewListed==Time.frameCount) return;
            crewListed=Time.frameCount;
            crewRows.Clear();
            if(me==null) return;
            if(crewNear.Count==0) foreach(var p in crew.Pilots) crewNear[p.Peer]=crew.Metres(p);
            foreach(var p in crew.Pilots)
            {
                if(crewQuery.Length>0 && p.Name.IndexOf(crewQuery,System.StringComparison.OrdinalIgnoreCase)<0) continue;
                int place=p.Peer==me.Peer?0:me.InvitedBy==p.Peer?1:p.Leader==me.Leader || p.InvitedBy==me.Peer?2:3;
                crewRows.Add((place,crewNear.TryGetValue(p.Peer,out float metres)?metres:float.PositiveInfinity,p));
            }
            crewRows.Sort(crewOrder);
        }

        void DrawCrewMenu(float w,float h)
        {
            var crew=game.Crew;
            CrewStyles();
            if(Time.frameCount-lastCrewDraw>1)
            {
                copiedUntil=confirmEndUntil=0;
                pressedPeer=-1;
                crewQuery="";
                crewKeys=null;
                crewFirst=0;
                crewNear.Clear();
                showNameHint=false;
                GUI.FocusControl(null);
            }
            lastCrewDraw=Time.frameCount;
            if(!game.Hands.OnPad) crewKeys=null;
            game.Hands.Page(game.AtTitle?5:crewKeys!=null?16:6);
            // Network names and messages are always plain text.
            bool rich=face.richText;
            face.richText=false;
            Fill(0,0,w,h,CabinLight.Alpha(CabinLight.Recess,game.AtTitle?.32f:.61f));
            if(game.AtTitle)
            {
                float height=crew.MegaOpen?314:668;
                GUI.BeginGroup(new Rect(w*.063f,(h-height)*.5f,510,height));
                CrewSetup(crew,height);
            }
            else
            {
                GUI.BeginGroup(new Rect((w-976)*.5f,(h-650)*.5f,976,650));
                CrewRoster(crew);
            }
            GUI.EndGroup();
            face.richText=rich;
        }

        void CrewStyles()
        {
            if(crewField!=null) return;
            crewField=new GUIStyle(GUIStyle.none)
            {
                alignment=TextAnchor.MiddleLeft,fontSize=19,clipping=TextClipping.Clip,
                padding=new RectOffset(13,13,0,0),richText=false
            };
            crewField.normal.textColor=crewField.focused.textColor=
                crewField.hover.textColor=crewField.active.textColor=frost;
            crewNote=new GUIStyle(GUIStyle.none)
            {
                alignment=TextAnchor.MiddleLeft,fontSize=15,wordWrap=true,
                clipping=TextClipping.Clip,richText=false
            };
        }

        // One line for each link, for whoever wonders about the connection.
        void DrawLinks(float w)
        {
            var crew=game.Crew;
            if(!game.Settings.network || crew?.Active!=true) return;
            float y=70;
            bool rich=face.richText;
            face.richText=false;
            int rows=0,more=0;
            foreach(var pilot in crew.Pilots)
            {
                // The host has one for every guest. The screen has room for a few.
                if(rows==LinkRows) { if(pilot!=null && crew.Trip(pilot.Peer)>0) more++; continue; }
                string link=pilot==null?"":crew.LinkLabel(pilot.Peer);
                if(link.Length==0) continue;
                Fill(w-326,y,308,22,panel);
                Plain(w-318,y-3,$"{pilot.Name}   {link}",13,frost,292,TextAnchor.MiddleRight);
                y+=24;
                rows++;
            }
            if(more>0)
            {
                Fill(w-326,y,308,22,panel);
                Plain(w-318,y-3,$"and {more} more",13,muted,292,TextAnchor.MiddleRight);
            }
            face.richText=rich;
        }

        void CrewNote(Rect area,string text,Color tint)
        {
            crewNote.normal.textColor=crewNote.hover.textColor=tint;
            GUI.Label(area,text,crewNote);
        }

        string CrewField(Rect r,string id,string value,int limit)
        {
            bool active=GUI.GetNameOfFocusedControl()==id;
            Fill(r.x,r.y,r.width,r.height,dim);
            Fill(r.x,r.yMax-2,r.width,2,active?water:r.Contains(Event.current.mousePosition)?muted:line);
            GUI.SetNextControlName(id);
            return GUI.TextField(r,value??"",limit,crewField);
        }

        const string ReservedName="Reserved name, signed in";

        void PilotField(CrewSession crew,Rect r)
        {
            if(crew.Account.PilotName!=null)
            {
                if(GUI.GetNameOfFocusedControl()==PilotInput) GUI.FocusControl(null);
                Fill(r.x,r.y,r.width,r.height,dim);
                Plain(r.x+10,r.center.y-15,crew.Name,16,water,r.width-20,TextAnchor.MiddleLeft);
                return;
            }
            string name=CrewField(r,PilotInput,crew.Name,20);
            if(name!=crew.Name) crew.Name=name;
        }

        void CrewTab(CrewSession crew,float x,string label,bool join)
        {
            var r=new Rect(x,100,221,46);
            game.Hands.Offer(r);
            bool selected=joinFlight==join,hover=game.Hands.On(r);
            Fill(x,r.y,r.width,r.height,selected?CabinLight.Selected:hover?CabinLight.Focus:ink);
            Fill(x,r.yMax-2,r.width,2,selected?water:hover?amber:line);
            Text(x,r.y+7,label,17,selected?water:hover?frost:muted,r.width,true);
            if(game.Hands.Push(r) && !selected)
            {
                if(join)
                {
                    hostAddress=crew.Address;
                    crew.Address=joinAddress??(hostAddress=="127.0.0.1"?hostAddress:"");
                }
                else
                {
                    joinAddress=crew.Address;
                    crew.Address=hostAddress;
                }
                joinFlight=join;
                crew.ClearSetupStatus();
                GUI.FocusControl(null);
            }
        }

        void CrewSetup(CrewSession crew,float height)
        {
            Fill(0,0,510,height,ink);
            Fill(0,0,510,2,line);
            Fill(0,0,96,2,water);
            if(!emblem) emblem=Insignia();
            GUI.DrawTexture(new Rect(27,18,56,56),emblem);
            Text(99,24,"Multiplayer",29,frost,231);
            Text(335,32,BuildLabel,15,muted,140,true);
            if(crew.MegaOpen)
            {
                MegaSetup(crew);
                return;
            }
            if(crew.RetryAddress!=null)
            {
                hostAddress=crew.Address;
                crew.Address=crew.RetryAddress;
                crew.RetryAddress=null;
                joinFlight=true;
            }
            bool pending=crew.Connecting;
            bool enabled=GUI.enabled;
            GUI.enabled=!pending && enabled;
            CrewTab(crew,34,"Host a session",false);
            CrewTab(crew,255,"Join a session",true);
            Text(34,172,"Pilot name",16,frost,220);
            bool reserved=crew.Account.PilotName!=null;
            Text(152,172,reserved?ReservedName:"Saved locally",14,muted,324,true);
            PilotField(crew,new Rect(34,207,442,48));
            Text(34,274,joinFlight?"Host address":"Your address",16,frost,250);
            Text(354,274,"Port "+crew.Port,15,muted,122,true);
            string address=CrewField(new Rect(34,309,442,48),HostInput,crew.Address,64);
            if(address!=crew.Address)
            {
                crew.Address=address;
                crew.ClearSetupStatus();
            }
            var evt=Event.current;
            bool submit=false;
            if(!pending && evt.type==EventType.KeyDown)
            {
                if(evt.keyCode==KeyCode.Tab)
                {
                    GUI.FocusControl(reserved || GUI.GetNameOfFocusedControl()==PilotInput?HostInput:PilotInput);
                    evt.Use();
                }
                else if(evt.keyCode==KeyCode.Return || evt.keyCode==KeyCode.KeypadEnter)
                {
                    submit=true;
                    evt.Use();
                }
            }
            GUI.enabled=enabled;
            string home=joinFlight?"Same home network? Type the host’s number.":
                crew.Address=="127.0.0.1"?"This number only works on this computer.":
                "Same home network? Read this number to your friend.";
            CrewNote(new Rect(34,360,442,42),home+"\nTwo homes? You both need a private network tool.",frost);
            CrewNote(new Rect(34,402,442,24),"For setup, search the Almanac for “Join friends”.",water);
            Fill(34,432,442,1,line);
            if(pending)
            {
                float travel=.5f-.5f*Mathf.Cos(Time.unscaledTime*4);
                Fill(34+362*travel,431,80,3,water);
            }
            string note=crew.Status;
            if(!nameHintSeen && !pending && string.IsNullOrWhiteSpace(note) && crew.Account.SuggestName)
            {
                nameHintSeen=showNameHint=true;
            }
            CrewNote(new Rect(34,439,442,54),!string.IsNullOrWhiteSpace(note)?note:
                pending?"Waiting for a response.":showNameHint && crew.Account.SignedIn && !reserved?
                "Choose a pilot name at account.playheliopause.com.":(game.Hands.OnPad?"Open More and choose Crew in flight.":$"Use {KeyMap.Now(KeyMap.Place.Everywhere,"F2")} for invitations and boarding in flight.")+" Only play with people you trust.",
                pending?water:string.IsNullOrWhiteSpace(note)?muted:amber);
            Fill(34,580,442,1,line);
            if(!pending && Button(new Rect(34,598,442,46),"Join mega server"))
            {
                GUI.FocusControl(null);
                crew.OpenMega();
                return;
            }
            if(Button(new Rect(34,514,128,46),pending?"Cancel":"Back"))
            {
                GUI.FocusControl(null);
                crew.CloseMenu();
            }
            if(pending) return;
            if(!joinFlight && crew.CanContinue)
            {
                string saved=crew.SavedCreative?"Creative":"Journey";
                Text(182,489,Journey.Creative==true?"Creative":"Journey",14,muted,100);
                Text(290,489,crew.HasPlacedShips?saved+"  /  Placed ships":saved,14,crew.HasPlacedShips?amber:muted,186,true);
                if(Button(new Rect(182,514,142,46),"New session"))
                {
                    GUI.FocusControl(null);
                    crew.Host();
                }
                else if(Button(new Rect(334,514,142,46),"Continue",true) || submit)
                {
                    GUI.FocusControl(null);
                    crew.Continue();
                }
            }
            else
            {
                if(!joinFlight) Text(182,489,Journey.Creative==true?"Creative":"Journey",14,muted,294);
                if(Button(new Rect(182,514,294,46),joinFlight?"Join flight":"Start hosting",true) || submit)
                {
                    GUI.FocusControl(null);
                    if(joinFlight) crew.Join();
                    else crew.Host();
                }
            }
        }

        void MegaSetup(CrewSession crew)
        {
            var account=crew.Account;
            Fill(34,100,442,1,line);
            Text(34,119,"Mega server",21,frost,442);
            CrewNote(new Rect(34,155,442,54),account.SignedIn?"Signed in":account.Note,
                account.SignedIn || account.Waiting?water:muted);
            if(Button(new Rect(34,236,204,46),account.Waiting && !account.Starting?"Cancel sign-in":"Back"))
                crew.CloseMega();
            else if(account.SignedIn)
            {
                if(Button(new Rect(254,236,222,46),"Sign out")) account.SignOut();
            }
            else if(!account.Waiting && Button(new Rect(254,236,222,46),"Sign in",true))
                account.Start();
        }

        void FilterCrew(string query)
        {
            if(query==crewQuery) return;
            crewQuery=query;
            crewFirst=0;
            crewListed=-1;
            pressedPeer=-1;
        }

        void OpenCrewKeys(CrewPilot[] pilots)
        {
            // Keep the keys still while people come and go. Include every
            // script used by the pilots on this flight.
            var keys=new System.Collections.Generic.SortedSet<char>();
            foreach(var pilot in pilots)
                foreach(char c in pilot.Name) keys.Add(char.ToUpperInvariant(c));
            crewKeys=new char[keys.Count];
            keys.CopyTo(crewKeys);
            crewKeyPage=0;
        }

        void FindCrew(CrewSession crew)
        {
            bool clear=crewQuery.Length>0 && crewKeys==null;
            var field=new Rect(298,62,clear?160:238,38);
            if(game.Hands.OnPad)
            {
                if(crewKeys==null && Button(field,"")) OpenCrewKeys(crew.Pilots);
                if(crewKeys!=null) Fill(field.x,field.y,field.width,field.height,dim);
                Plain(field.x+12,field.y+4,crewQuery.Length==0?"Find pilot":crewQuery,
                    16,frost,field.width-24,TextAnchor.MiddleLeft);
            }
            else
            {
                FilterCrew(CrewField(field,FindInput,crewQuery,20));
                if(crewQuery.Length==0 && GUI.GetNameOfFocusedControl()!=FindInput)
                    Text(field.x+13,field.y+4,"Find pilot",16,muted,field.width-26);
            }
            if(clear && Button(new Rect(464,62,72,38),"Clear")) FilterCrew("");
        }

        void CrewLetters()
        {
            const int perPage=36;
            for(int i=0;i<perPage && crewKeyPage+i<crewKeys.Length;i++)
            {
                char key=crewKeys[crewKeyPage+i];
                var box=new Rect(34+60*(i%12),484+48*(i/12),54,42);
                if(Button(box,"",i==0) && crewQuery.Length<20)
                    FilterCrew(crewQuery+key);
                // "Space" is a character here. Button labels translate it to a pad sign.
                Plain(box.x,box.y+6,key==' '?"Space":key.ToString(),16,i==0?amber:frost,box.width,TextAnchor.MiddleCenter);
            }
            if(Button(new Rect(768,484,174,42),"Backspace") && crewQuery.Length>0)
                FilterCrew(crewQuery.Substring(0,crewQuery.Length-1));
            if(crewKeys.Length>perPage && Button(new Rect(768,532,174,42),"More letters"))
                crewKeyPage=crewKeyPage+perPage<crewKeys.Length?crewKeyPage+perPage:0;
            if(Button(new Rect(768,580,174,42),"Done")) crewKeys=null;
        }

        void CrewRoster(CrewSession crew)
        {
            Fill(0,0,976,650,ink);
            Fill(0,0,976,2,line);
            Fill(0,0,112,2,water);
            Text(34,23,"Flight crew",29,frost,320);
            Text(35,65,crew.IsHost?"Private host":"Private session",15,muted,448);
            Text(565,23,"Host address",14,muted,205);
            Text(565,50,crew.Address,18,frost,205);
            if(Button(new Rect(786,29,156,45),copiedUntil>Time.unscaledTime?"Copied":"Copy address"))
            {
                GUIUtility.systemCopyBuffer=crew.Address;
                copiedUntil=Time.unscaledTime+2;
            }
            Fill(34,112,908,1,line);
            Text(52,121,"Pilot",14,muted,230);
            Text(330,121,"Party",14,muted,172);
            Text(513,121,"Distance",14,muted,135);
            Text(675,121,BoardingHint,14,muted,251,true);

            var me=crew.Me;
            bool enabled=GUI.enabled;
            GUI.enabled=enabled && Time.unscaledTime>=confirmEndUntil;
            if(me!=null) FindCrew(crew);
            ListCrew(crew,me);
            int count=crewRows.Count;
            if(crewKeys!=null) GUI.enabled=false;
            crewFirst=Mathf.Clamp(crewFirst,0,Mathf.Max(0,count-CrewRows));
            for(int i=0;i<CrewRows && crewFirst+i<count;i++) CrewRow(crew,me,crewRows[crewFirst+i].pilot,162+79*i);
            if(count>CrewRows)
            {
                var wheel=Event.current;
                if(wheel.type==EventType.ScrollWheel)
                {
                    // Row by row among friends, a page at a time in a crowd.
                    int step=count>5*CrewRows?CrewRows:1;
                    crewFirst=Mathf.Clamp(crewFirst+(wheel.delta.y>0?step:-step),0,count-CrewRows);
                    wheel.Use();
                }
                Text(193,30,$"{crewFirst+1} to {Mathf.Min(count,crewFirst+CrewRows)} of {count} pilots",15,muted,188);
                if(crewFirst>0 && Button(new Rect(384,23,72,32),"Up")) crewFirst-=CrewRows;
                if(crewFirst+CrewRows<count && Button(new Rect(464,23,72,32),"Down")) crewFirst+=CrewRows;
            }
            GUI.enabled=enabled;
            if(count==0 && crewQuery.Length>0)
                CrewNote(new Rect(53,236,590,55),"No matching pilots.",muted);
            else if(count==1 && crewQuery.Length==0)
                CrewNote(new Rect(53,236,590,55),"Share the host address with another pilot to fly together.",muted);
            Fill(34,467,908,1,line);
            if(crewKeys!=null)
            {
                CrewLetters();
                return;
            }
            int self=crew.LocalPeer;
            bool ending=confirmEndUntil>Time.unscaledTime;
            var note=crew.Status;
            if(ending) note=crew.IsHost?"End the session for everyone and return to the title screen?":
                "Disconnect from this session and return to the title screen?";
            if(string.IsNullOrWhiteSpace(note))
                note=me==null?"Waiting for the host…":"The session stays live while this menu is open.";
            CrewNote(new Rect(34,500,908,52),note,ending?amber:water);
            if(ending)
            {
                if(Button(new Rect(542,568,206,46),crew.IsHost?"Confirm end":"Disconnect now",false,true))
                {
                    confirmEndUntil=0;
                    crew.Disconnect();
                }
                if(Button(new Rect(768,568,174,46),"Cancel")) confirmEndUntil=0;
                return;
            }
            if(Button(new Rect(34,568,166,46),crew.IsHost?"End session":"Disconnect",false,true))
                confirmEndUntil=Time.unscaledTime+6;
            if(crew.Can(CrewAction.Leave,self) && Button(new Rect(220,568,152,46),"Leave party"))
                crew.Act(CrewAction.Leave,self);
            if(crew.Can(CrewAction.Return,self) && Button(new Rect(507,568,241,46),"Return to my ship",true))
                crew.Act(CrewAction.Return,self);
            if(Button(new Rect(768,568,174,46),"Resume")) crew.CloseMenu();
        }

        void CrewRow(CrewSession crew,CrewPilot me,CrewPilot p,int y)
        {
            int peer=p.Peer;
            bool self=peer==me.Peer,party=p.Leader==me.Leader;
            bool invitation=me.InvitedBy==peer,invited=p.InvitedBy==me.Peer;
            Fill(34,y,908,60,self?CabinLight.Selected:dim);
            if(party || invitation) Fill(34,y,3,60,invitation?amber:water);
            Text(52,y+5,p.Name,18,self?water:frost,268);
            string role=self?peer==0?"You  /  Host":"You":peer==0?"Host":p.Aboard!=peer?"Passenger":"Pilot";
            Text(52,y+31,$"{role}   /   {p.Hull.Name}   {p.Freight.Length} {(p.Freight.Length==1?"case":"cases")}",13,muted,260);
            bool leader=false;
            if(p.Leader==peer)
                foreach(var other in crew.Pilots)
                    if(other!=null && other.Peer!=peer && other.Leader==peer) { leader=true; break; }
            string state=invitation?"Invited you":invited?"Invite sent":p.Aboard==me.Peer && !self?"On your ship":
                me.Aboard==peer && !self?"You are aboard":leader?"Party leader":p.Leader==peer?"Solo":
                party?"Member":"Other party";
            Text(330,y+14,state,16,invitation?amber:party?water:muted,175);
            if(self || me.Aboard==p.Aboard) Text(513,y+14,self?"Local":"Aboard",16,muted,145);
            else Text(513,y+14,crew.DistanceLabel(p),16,frost,145);
            // The host sees every link. A guest only has the one to the host.
            string line=p.Away?"No connection":crew.LinkLabel(peer);
            if(line.Length!=0) Text(513,y+36,line,12,muted,160);
            if(self) return;
            // If the roster changes under the pointer, releasing a click must
            // not act on someone who just moved into the same row.
            var evt=Event.current;
            if(evt.type==EventType.MouseDown && new Rect(34,y,908,60).Contains(evt.mousePosition))
                pressedPeer=peer;
            bool same=evt.type!=EventType.MouseUp || pressedPeer==peer;
            if(invitation)
            {
                if(crew.Can(CrewAction.Decline,peer) && Button(new Rect(675,y+10,119,40),"Decline") && same)
                    crew.Act(CrewAction.Decline,peer);
                if(crew.Can(CrewAction.Accept,peer) && Button(new Rect(806,y+10,120,40),"Accept",true) && same)
                    crew.Act(CrewAction.Accept,peer);
            }
            else if(crew.Can(CrewAction.Invite,peer))
            {
                if(Button(new Rect(778,y+10,148,40),"Invite",true) && same) crew.Act(CrewAction.Invite,peer);
            }
            else
            {
                if(crew.Can(CrewAction.Remove,peer) && Button(new Rect(675,y+10,119,40),
                    invited?"Withdraw":"Remove",false,!invited) && same)
                    crew.Act(CrewAction.Remove,peer);
                if(crew.Can(CrewAction.Board,peer) && Button(new Rect(806,y+10,120,40),"Board",true) && same)
                    crew.Act(CrewAction.Board,peer);
            }
        }
    }
}
