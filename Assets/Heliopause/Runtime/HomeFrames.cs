using System;
using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // Drawing a room, closing frames and taking back. All three are runs of
    // faces that go to the ledger in one piece each.
    internal sealed partial class HomeBuild
    {
        // Faces that a guest has asked for and not heard of. They count as standing, or
        // a held button would ask for them again.
        readonly Dictionary<ushort,(HomePart now,float until)> sent=new();
        readonly HashSet<ushort> expected=new();
        readonly List<HomeWish> pending=new();
        HomeSite sentSite;
        HashSet<ushort> Asked(HomeSite home) => home==sentSite && expected.Count>0?expected:null;

        void Answer()
        {
            if(sentSite!=null && Ledger.Find(sentSite.Id)!=sentSite) { sentSite=null; sent.Clear(); expected.Clear(); pending.Clear(); }
            if(sent.Count>0)
            {
                over.Clear();
                foreach(var pair in sent)
                {
                    var there=Standing(sentSite,pair.Key);
                    if(there.Alike(pair.Value.now)) over.Add(pair.Key);
                    else if(Time.time>pair.Value.until) { over.Add(pair.Key); stuck.Add(pair.Key); }
                }
                foreach(ushort key in over) { sent.Remove(key); expected.Remove(key); }
            }
            if(Busy) return;
            if(pending.Count>0)
            {
                var run=pending.GetRange(0,Min(pending.Count,HomeWish.Most)).ToArray();
                pending.RemoveRange(0,run.Length);
                Ask(sentSite,run);
            }
            else if(undo && sent.Count==0) { undo=false; TakeBack(); }
        }
        readonly List<ushort> over=new();

        static HomePart Standing(HomeSite home,ushort key) => home.Parts.TryGetValue(key,out var part)?part:new HomePart(key,HomeKind.None);

        HomeRefusal Ask(HomeSite home,HomeWish[] run)
        {
            if(Guest)
                foreach(var wish in run)
                {
                    if(sentSite!=home) { sentSite=home; sent.Clear(); expected.Clear(); }
                    sent[wish.Key]=(wish.Want,Time.time+2);
                    expected.Add(wish.Key);
                }
            return Send(new HomeEdit { Action=HomeAction.Set, Site=home.Id, Revision=home.Revision, Run=run });
        }

        // One panel of a run. A guest who sweeps faster than the answers come sends
        // them together.
        void Want(in HomePart now,bool more)
        {
            var seen=Standing(site,now.Key);
            Remember(site,seen,now,more);
            var wish=new HomeWish(now,seen);
            if(!Guest) { Ask(site,new[]{wish}); return; }
            if(sentSite!=site) { sentSite=site; sent.Clear(); expected.Clear(); pending.Clear(); }
            pending.Add(wish);
            expected.Add(now.Key);
        }

        // What the last press has done. It is one deep and goes with the tool.
        sealed class Past
        {
            internal enum Deed : byte { Panels, Set, Gone, Moved, Shifted }
            internal Deed Did;
            internal ushort Id;
            internal HomeAnchor Anchor;
            internal float Press=-1; // When E went down, if it was held.
            internal readonly List<ushort> Order=new();
            internal readonly Dictionary<ushort,(HomePart was,HomePart now)> Faces=new();
            internal HomeFitting Spot;
            internal ushort From, To;
            internal byte State;
            internal HomeKind Kind;
        }
        Past past;
        bool undo;
        void Forget() { past=null; undo=false; }

        Past Begin(HomeSite home,Past.Deed did) => past=new Past { Did=did, Id=home==draft?(byte)0:home.Id, Anchor=home.Anchor, Press=solidly?pressed:-1 };

        void Remember(HomeSite home,in HomePart was,in HomePart now,bool more)
        {
            // A home that was only a drawing has a number by now.
            if(past is { Id:0 } && home!=draft && Same(past.Anchor,home.Anchor)) past.Id=home.Id;
            if(!more || past==null || past.Did!=Past.Deed.Panels || home!=draft && past.Id!=home.Id) Begin(home,Past.Deed.Panels);
            if(past.Faces.TryGetValue(now.Key,out var had)) past.Faces[now.Key]=(had.was,now);
            else { past.Order.Add(now.Key); past.Faces[now.Key]=(was,now); }
        }
        static bool Same(in HomeAnchor a,in HomeAnchor b) => a.World==b.World && a.East==b.East && a.North==b.North;
        void RememberSet(HomeSite home,in HomeFitting fitting) => Begin(home,Past.Deed.Set).Spot=fitting;
        void RememberGone(HomeSite home,in HomeFitting fitting) => Begin(home,Past.Deed.Gone).Spot=fitting;
        void RememberMove(in HomeEdit edit)
        {
            if(edit.Fitting!=0) { Begin(moveSite,Past.Deed.Moved).Spot=moveSite.Fittings[edit.Fitting]; return; }
            var p=Begin(moveSite,Past.Deed.Shifted);
            (p.From,p.To,p.Kind,p.State)=(edit.From,edit.Key,edit.Kind,moveSite.Parts[edit.From].State);
        }

        HomeSite Whose(Past p)
        {
            if(p.Id!=0) return Ledger.Find(p.Id);
            foreach(var s in Ledger.Sites) if(Same(s.Anchor,p.Anchor)) return s;
            return null;
        }

        // Puts everything back that the last press has set, and gives all of its
        // weight back. A face that somebody has changed since is left alone.
        void TakeBack()
        {
            if(past==null) { if(!undo) game.CrewNotice("Nothing to take back"); return; }
            if(Busy || sent.Count>0 || pending.Count>0) { undo=true; return; }
            var p=past;
            var home=Whose(p);
            past=null;
            just=0;
            StopClosing();
            if(home==null) { game.CrewNotice("Nothing to take back"); return; }
            var edit=new HomeEdit { Site=home.Id, Revision=home.Revision };
            switch(p.Did)
            {
                case Past.Deed.Set:
                    foreach(var f in home.Fittings.Values)
                        if((f.Kind,f.X,f.Y,f.Z,f.Yaw)==(p.Spot.Kind,p.Spot.X,p.Spot.Y,p.Spot.Z,p.Spot.Yaw)) (edit.Action,edit.Fitting,edit.Found)=(HomeAction.Remove,f.Id,f.Kind);
                    if(edit.Fitting!=0) Send(edit);
                    return;
                case Past.Deed.Gone:
                    (edit.Kind,edit.Spot)=(p.Spot.Kind,p.Spot);
                    Send(edit);
                    return;
                case Past.Deed.Moved:
                    (edit.Action,edit.Kind,edit.Fitting,edit.Spot)=(HomeAction.Move,p.Spot.Kind,p.Spot.Id,p.Spot);
                    Send(edit);
                    return;
                case Past.Deed.Shifted:
                    (edit.Action,edit.Kind,edit.Key,edit.From,edit.State)=(HomeAction.Move,p.Kind,p.From,p.To,p.State);
                    Send(edit);
                    return;
            }
            bool cloth=false, changed=false;
            var run=new List<HomeWish>();
            for(int i=p.Order.Count-1;i>=0;i--)
            {
                var (was,now)=p.Faces[p.Order[i]];
                var there=Standing(home,now.Key);
                if(!there.Alike(now)) { changed|=!there.Alike(was); continue; }
                if(HomeShape.Fabric(was.Kind)) { cloth=true; continue; }
                run.Add(new HomeWish(was,there));
            }
            if(cloth) game.CrewNotice("Shelter cloth cannot be recovered");
            else if(run.Count==0 && changed) Refuse(HomeRefusal.Changed);
            if(run.Count==0) return;
            if(Guest) { if(sentSite!=home) { sentSite=home; sent.Clear(); expected.Clear(); } pending.AddRange(run); return; }
            for(int i=0;i<run.Count;i+=HomeWish.Most) Ask(home,run.GetRange(i,Min(HomeWish.Most,run.Count-i)).ToArray());
        }

        // Closing. One frame after another, always the next one to the last, for as
        // long as E is held. It needs no aim: on a controller the thumb that looks is on the button.
        // Once something was set by a click, only that closes.
        bool solidly, dry, barless, sole, said;
        float pressed, next, hushed;
        HomeSite shortHome;
        string closeNotice;
        internal bool ShowingShortage(HomeSite site) => site==shortHome && game.Answer==closeNotice;
        int shut, enclosed;
        HomeSite closing;
        Vector3 reached;
        readonly HashSet<ushort> stuck=new();
        const int Lot=4; // Faces that a guest asks for at once.
        internal bool Shutting => shut>0;
        internal int FramesLeft { get; private set; }

        void StopClosing()
        {
            solidly=dry=barless=sole=said=false;
            shut=0;
            closing=null;
            stuck.Clear();
        }

        static Vector3 Middle(ushort key) => HomeShape.Centre(key)+Vector3.up*(HomeShape.Slot(key)==HomeShape.Floor?0:HomeShape.Clear/2);

        bool Orderable(HomeField.View view,ushort struck,ushort fixture,out HomePart frame)
        {
            frame=default;
            return !Kit && !Wheel.Open && !rectangle && !stretching && moveSite==null && fixture==0 && view!=null &&
                view.Site.Crews.Count!=0 && view.Site.Parts.TryGetValue(struck,out frame) && frame.Framed &&
                Field.MayBuild(game.FreightPeer,view.Site.Owner);
        }

        void Closing(Hands k,HomeField.View view,ushort struck,ushort fixture)
        {
            if(k.Down(Act.Use))
            {
                StopClosing();
                // A missed order must never turn into a run of hand closures.
                if(!Kit && k.Held(Act.Free) && !k.Held(Act.Place))
                {
                    if(!Busy && !game.Using && Orderable(view,struck,fixture,out var frame))
                    {
                        var home=view.Site;
                        Send(new HomeEdit { Action=HomeAction.Frame, Site=home.Id, Revision=home.Revision, Key=struck,
                            Found=frame.Kind, FoundState=frame.State, State=(byte)(home.Reserved(struck)?1:0) });
                    }
                    return;
                }
                // On a door, a lamp or a locker E does what it always does.
                solidly=!Kit && !game.Using;
                pressed=Time.time;
            }
            Outcome();
            if(!k.Held(Act.Use)) { if(solidly) StopClosing(); return; }
            if(!solidly || Wheel.Open || rectangle || moveSite!=null || dry) return;
            if(shut==0)
            {
                bool on=view!=null && view.Site.Parts.TryGetValue(struck,out var seen) && seen.Framed && Field.MayBuild(game.FreightPeer,view.Site.Owner);
                // Whoever holds E to set one part has a moment to click before the rest begins to close.
                if(!sole && Time.time<pressed+((Aimed || already) && !Drawing?Deciding:on?0:Settling)) return;
                closing=sole?past?.Press==pressed?Whose(past):null:on?view.Site:Unfinished();
                if(closing==null) return;
                on&=closing==view?.Site;
                reached=on?Middle(struck):Field.Into(closing,game.eyes.transform.position);
                enclosed=closing.Rooms.Count;
            }
            if(Ledger.Find(closing.Id)!=closing) { StopClosing(); return; }
            if(Time.time<next || Busy) return;
            int lot=Guest?Lot:1;
            var have=new HomeCost(Field.BuildStock(closing))+Field.Bars(closing);
            lots.Clear();
            while(lots.Count<lot && Following(out var frame))
            {
                var due=game.Creative?default:HomeCost.Due(frame);
                if(due.Blocks>have.Blocks) { dry=true; break; }
                // A door that waits for steel keeps no wall from closing.
                if(due.Short(have)!=HomeRefusal.None) { stuck.Add(frame.Key); barless=true; continue; }
                have-=due;
                reached=Middle(frame.Key);
                var whole=new HomePart(frame.Key,frame.Kind,(byte)(frame.State&~HomePart.Frame));
                lots.Add(new HomeWish(whole,frame));
                Remember(closing,frame,whole,past!=null && past.Press==pressed);
                past.Press=pressed;
            }
            if(lots.Count>0)
            {
                // The beat is kept over frames of any length.
                next=Max(next,Time.time-Every)+Every*lots.Count;
                hushed=Time.time+2.5f;
                shut+=lots.Count;
                if(Ask(closing,lots.ToArray())!=HomeRefusal.None) foreach(var wish in lots) stuck.Add(wish.Key);
            }
            // Said once. Whoever walks on with E held closes what comes into reach.
            if(!dry && !(barless && lots.Count==0)) return;
            barless=false;
            int n=closing.Waiting(out _);
            var lacks=Missing(closing);
            string hint=ShipHint(closing,lacks);
            shortHome=closing;
            string shortage=$"{lacks.Words} missing. {n} frame{(n==1?" waits":"s wait")}";
            if(hint==null && lacks.Blocks>0)
            {
                closeNotice=game.StockOffer(shortage,lacks.Blocks,out var lines);
                game.NotifyVisible(closeNotice,9,lines);
            }
            else
            {
                closeNotice=hint!=null?shortage+". "+hint:shortage;
                game.CrewNotice(closeNotice);
            }
        }
        const float Deciding=.6f;

        // What the frames of this home still lack.
        HomeCost Missing(HomeSite home) => home.Owed.Beyond(new HomeCost(Field.BuildStock(home))+Field.Bars(home));

        static string VisitorStock(HomeSite home) => home==null?"Return to your ship to use its blocks":
            $"Park your ship within {HomeLedger.Hose} m of home for blocks";

        // HOLD can keep the jets carrying part of the load with the shoes on the ground.
        internal string StopJets(HomeSite home)
        {
            if(game.Crew?.Visiting==true) return VisitorStock(home);
            if(!game.Hovering || !game.EngineOn || game.InOrbit || game.WaterSite) return null;
            if(home!=null ? !InRange(home) : !Field.WithinHose()) return null;
            // Stock needs a landed ship even between moments of ground contact.
            // Only name the cutoff key when it is safe to use it.
            if(!game.Holding || game.Local.Lifting || game.Local.Clearance>.1f || game.PilotSpeed>=1)
                return game.Seat==Expedition.Station.Helm ? null : "At the helm, land and stop the engines";
            string action=game.Hands.OnPad?"hold "+Hands.Sign(game.Settings.Physical(Ctx.Flight,Btn.Left)):
                "press "+KeyMap.Cap(KeyMap.Place.Helm,"I");
            return $"At the helm, {action} to stop the engines";
        }

        bool InRange(HomeSite home) => home.Anchor.World==OceanWorld.World &&
            FreightRoute.Offset(game,home.Anchor.East,home.Anchor.North).magnitude<=HomeLedger.Hose;

        internal string ShipHint(HomeSite home,in HomeCost lacks,string far="Your ship is too far away")
        {
            if(home==null)
                return game.Crew?.Visiting==true && lacks.Blocks>0 && Ledger.Stock(game.FreightPeer)>0 &&
                    !Field.ShipAtFeet(game.FreightPeer)?VisitorStock(null):null;
            home.Plan(Vector3.zero,out double e,out double n);
            if(Field.ShipNear(game.FreightPeer,home.Anchor.World,e,n)) return null;
            bool blocks=lacks.Blocks>0 && Ledger.Stock(game.FreightPeer)>0;
            if(!blocks && (Guest || lacks.Beyond(HomeLedger.Bars(null,game.Stores)).Kg>=lacks.Kg)) return null;
            if(!game.InOrbit && game.Crew?.Visiting!=true && !InRange(home)) return far;
            return StopJets(home)??"Land on dry ground beside home";
        }

        // What the panels have come to, said once: a room, or walls with a side still open.
        void Outcome()
        {
            if(shut==0 || closing==null || Ledger.Find(closing.Id)!=closing) return;
            if(closing.Rooms.Count>enclosed) { said=true; game.CrewNotice("The room is closed and holds its air"); }
            enclosed=closing.Rooms.Count;
            if(said || past==null || closing.Waiting(out _)>0) return;
            said=true;
            int open=int.MaxValue;
            regions.Clear();
            foreach(ushort key in past.Faces.Keys)
                for(int side=0;side<2;side++)
                {
                    ushort floor=key;
                    if(HomeShape.Slot(key)!=HomeShape.Floor?!HomeShape.Beside(key,side,out floor):side==1) continue;
                    if(closing.Parts.ContainsKey(floor) && !closing.Cells.ContainsKey(floor) && !regions.Contains(floor)) open=Min(open,HomeShape.Gaps(closing.Parts,floor,regions,out _,out _));
                }
            // More than that is a terrace and not a mistake.
            if(open is >0 and <4) game.CrewNotice(open==1?"One side is still open":$"{open} sides are still open");
        }
        readonly HashSet<ushort> regions=new();

        // Steel that waits round a floor that nobody could walk out of.
        bool Doorless(HomeSite home)
        {
            if(home==doorSite && home.Revision==doorRevision) return doorless;
            (doorSite,doorRevision,doorless)=(home,home.Revision,false);
            regions.Clear();
            foreach(var p in home.Parts.Values)
                if(HomeShape.Slot(p.Key)==HomeShape.Floor && !regions.Contains(p.Key)) doorless|=HomeShape.Gaps(home.Parts,p.Key,regions,out bool door,out bool steel)==0 && steel && !door;
            return doorless;
        }
        HomeSite doorSite;
        int doorRevision;
        bool doorless;
        readonly List<HomeWish> lots=new();

        // The nearest home with a frame in reach.
        HomeSite Unfinished()
        {
            foreach(var v in Field.Near)
            {
                if(!v.Awake || !v.Root || v.Distance>70) break;
                if(!Field.MayBuild(game.FreightPeer,v.Site.Owner)) continue;
                foreach(var p in v.Site.Parts.Values) if(p.Framed && Field.Reaches(game.FreightPeer,v.Site,HomeShape.Centre(p.Key))) return v.Site;
            }
            return null;
        }

        // Of two at one distance the deck comes before the wall and the wall before the roof.
        bool Following(out HomePart best)
        {
            best=default;
            float near=float.PositiveInfinity;
            foreach(var p in closing.Parts.Values)
            {
                if(!p.Framed || closing.Reserved(p.Key) || sole && past?.Faces.ContainsKey(p.Key)!=true || stuck.Contains(p.Key) || Asked(closing)?.Contains(p.Key)==true || lots.Exists(w=>w.Key==p.Key)) continue;
                float gap=(Middle(p.Key)-reached).magnitude+(p.Kind==HomeKind.Deck?0:p.Kind==HomeKind.Roof?.2f:.1f);
                if(gap>=near || !Field.Reaches(game.FreightPeer,closing,HomeShape.Centre(p.Key))) continue;
                near=gap;
                best=p;
            }
            return best.Kind!=HomeKind.None;
        }

        // A room, drawn from one corner to the other. It grows as far as the ground,
        // the ship and the reach allow and stops there.
        internal const int Side=4;
        bool rectangle, beyond;
        int wide, deep; // Cells from the first one, with their sign.
        float grip; // Height of what the eye rested on at the first corner. The other one is found on it.
        int lacking, gone; // Parts that something is in the way of, and steel walls that end up inside.
        internal (int w,int d) Size { get; private set; }
        internal int Frames { get; private set; }
        internal HomeCost Whole { get; private set; } // What finishes it, all of it.
        readonly List<HomePart> shape=new();
        readonly List<HomeWish> room=new();
        readonly Dictionary<ushort,(float low,float high,HomeRefusal no)> soil=new();
        (HomeSite site,ushort key,int wide,int deep,int revision,int colour,float lift,double east,double north,float heading,bool canPay) drawnAs;
        HomeRefusal grown, lack;
        float measured;

        void StopDrawing()
        {
            rectangle=beyond=false;
            wide=deep=0;
        }

        void StartDrawing()
        {
            if(!Ready) { Blocked(); return; }
            rectangle=true;
            wide=deep=0;
            grip=site.Anchor.Level+(site==draft?Field.Into(site,ground):HomeShape.Centre(key)).y;
        }

        // The other corner of a new home lies where the eye meets the ground, and otherwise as high
        // as the first. On the floor itself it would move with the level, which rises with every hump
        // that the room takes in.
        void Stretch(Ray ray,Vector3? met)
        {
            if(site!=draft && Ledger.Find(site.Id)!=site) { StopDrawing(); set=false; return; }
            Field.Locate(site,out var foot,out var facing);
            var back=Quaternion.Inverse(facing);
            Vector3 from=back*(ray.origin-foot), way=back*ray.direction, middle=HomeShape.Centre(key);
            float along=Abs(way.y)>.001f?(grip-site.Anchor.Level-from.y)/way.y:-1;
            var p=along is >0 and <24?from+way*along:from+new Vector3(way.x,0,way.z).normalized*24;
            if(site==draft && met is Vector3 seen) p=back*(seen-foot);
            // A cell holds on a little beyond its edge.
            int Cells(float gap,int now,int first)
            {
                int n=Abs(gap-now*HomeShape.Cell)<HomeShape.Cell/2+.2f?now:RoundToInt(gap/HomeShape.Cell);
                beyond|=Abs(n)>=Side;
                return Clamp(Clamp(n,1-Side,Side-1),-first,HomeShape.Decks-1-first);
            }
            beyond=false;
            wide=Cells(p.x-middle.x,wide,HomeShape.X(key));
            deep=Cells(p.z-middle.z,deep,HomeShape.Z(key));
        }

        // The largest room towards that corner that can stand, and what it takes.
        void Measure(HomeLedger ledger,IHomeWorld world,int peer,bool creative,int steel)
        {
            var a=site.Anchor;
            bool canPay=steel>=HomeShape.FrameKg;
            var now=(site,key,wide,deep,site.Revision,Colour,site==draft?lift:0,a.East,a.North,a.Heading,canPay);
            if(now==drawnAs && Time.time<measured) return;
            if(now.site!=drawnAs.site || now.Revision!=drawnAs.revision || a.East!=drawnAs.east || a.North!=drawnAs.north || a.Heading!=drawnAs.heading || Time.time>=measured) soil.Clear();
            drawnAs=now;
            measured=Time.time+.5f;
            grown=HomeRefusal.None;
            int w=Abs(wide)+1, d=Abs(deep)+1;
            for(int area=w*d;area>0;area--)
                for(int x=w;x>0;x--)
                {
                    int z=area/x;
                    if(area%x!=0 || z>d) continue;
                    var no=Raise(x,z,ledger,world,peer,creative);
                    if(no==HomeRefusal.None)
                    {
                        Why=!canPay && Price.Kg>0?HomeRefusal.Steel:HomeRefusal.None;
                        return;
                    }
                    if(grown==HomeRefusal.None) grown=no;
                }
            // Not even one cell. It is shown as it was meant.
            Why=grown;
        }

        // Stretch limits each side to Side. Refill in the same order for soil and faces.
        readonly HashSet<ushort> floorCells=new(Side*Side);

        HomeRefusal Raise(int w,int d,HomeLedger ledger,IHomeWorld world,int peer,bool creative)
        {
            Size=(w,d);
            floorCells.Clear();
            for(int x=0;x<w;x++) for(int z=0;z<d;z++)
                floorCells.Add(HomeShape.Key(HomeShape.X(key)+(wide<0?-x:x),HomeShape.Z(key)+(deep<0?-z:z),HomeShape.Storey(key),HomeShape.Floor));
            shape.Clear();
            room.Clear();
            Frames=lacking=gone=0;
            Whole=Price=default;
            // A new home stands clear of the highest hump under all of it.
            if(site==draft)
            {
                float top=float.NegativeInfinity, low=float.PositiveInfinity;
                foreach(ushort cell in floorCells)
                {
                    var under=Soil(cell);
                    if(under.no!=HomeRefusal.None) { Outline(); return under.no; }
                    top=Max(top,under.high);
                    low=Min(low,under.low);
                }
                draft.Anchor.Level=top+HomeShape.LowLeg+.01f+lift;
                if(draft.Anchor.Level-low>HomeShape.HighLeg) { Outline(); return HomeRefusal.Steep; }
            }
            int floors=Outline();
            if(room.Count==0) return HomeRefusal.None;
            foreach(var wish in room) if(!world.Reaches(peer,site,HomeShape.Centre(wish.Key))) return HomeRefusal.Reach;
            var plan=ledger.Weigh(site,new HomeEdit { Action=HomeAction.Set, Peer=peer, Site=site==draft?(byte)0:site.Id, Revision=site.Revision, Anchor=site.Anchor, Run=room.ToArray() },world);
            int laid=0;
            foreach(var (_,now) in plan)
                if(now.Kind==HomeKind.None) gone++;
                else if(HomeShape.Slot(now.Key)==HomeShape.Floor && HomeShape.Storey(now.Key)==HomeShape.Storey(key)) laid++;
            if(laid<floors) return ledger.Left==HomeRefusal.None?HomeRefusal.Loose:ledger.Left;
            // A wall that a tree is in the way of is left out and the rest stands.
            if(plan.Count-gone<shape.Count)
            {
                (lacking,lack)=(shape.Count-plan.Count+gone,ledger.Left);
                foreach(var part in shape) Whole-=HomeCost.Of(part.Kind);
                shape.Clear();
                foreach(var (_,now) in plan) if(now.Kind!=HomeKind.None) { shape.Add(now); Whole+=HomeCost.Of(now.Kind); }
            }
            Frames=shape.Count;
            if(creative) { Price=Whole=default; return HomeRefusal.None; }
            Price=HomeCost.Frames(Frames-gone);
            Whole=Whole-HomeCost.Frames(gone);
            return HomeRefusal.None;
        }

        (float low,float high,HomeRefusal no) Soil(ushort cell)
        {
            if(soil.TryGetValue(cell,out var known)) return known;
            var no=HomeRefusal.None;
            if(!HomeLedger.Relief(site,cell,Field,out float low,out float high) || low<.25f) no=HomeRefusal.Water;
            else
            {
                float level=draft.Anchor.Level;
                draft.Anchor.Level=high+HomeShape.LowLeg+.01f;
                no=Field.Blocked(site,cell,HomeKind.Deck);
                draft.Anchor.Level=level;
            }
            return soil[cell]=(low,high,no);
        }

        // Every empty floor, every empty edge round the outside and every empty
        // roof. What stands stays, also the wall to the room next door. Only steel walls in the
        // middle go, or a room that was drawn too small would leave its old side standing there.
        int Outline()
        {
            int floors=0;
            void Face(ushort face,HomeKind kind,bool turned)
            {
                if(!HomeShape.Legal(face)) return;
                if(site.Parts.TryGetValue(face,out var there)) { if(!site.Reserved(face)) Whole+=HomeCost.Due(there); return; }
                var part=new HomePart(face,kind,(byte)(HomePart.Frame|(turned?HomePart.Flipped:0)|(HomeShape.Painted(kind)?HomePart.Coat(Colour):0)));
                Whole+=HomeCost.Of(kind);
                if(HomeShape.Slot(face)==HomeShape.Floor && kind==HomeKind.Deck) floors++;
                shape.Add(part);
                room.Add(new HomeWish(part,new HomePart(face,HomeKind.None)));
            }
            int storey=HomeShape.Storey(key);
            foreach(ushort cell in floorCells) Face(cell,HomeKind.Deck,false);
            foreach(ushort cell in floorCells)
                for(int side=0;side<4;side++)
                    if(!HomeShape.Next(cell,side,out var next) || !floorCells.Contains(next)) Face(HomeShape.Edge(cell,side,storey),HomeKind.Wall,side is 0 or 1);
            foreach(ushort cell in floorCells)
                for(int side=0;side<2;side++)
                    if(HomeShape.Next(cell,side,out var next) && floorCells.Contains(next) && site.Parts.TryGetValue(HomeShape.Edge(cell,side,storey),out var old) && old.Framed)
                        room.Add(new HomeWish(new HomePart(old.Key,HomeKind.None),old));
            if(storey+1<HomeShape.Storeys) foreach(ushort cell in floorCells) Face((ushort)(cell+(1<<10)),HomeKind.Roof,false);
            return floors;
        }

        // The hand lets go of the second corner.
        void Finish()
        {
            if(Busy) return;
            rectangle=false;
            if(!Aimed || Why!=HomeRefusal.None || site!=draft && Ledger.Find(site.Id)!=site) { Blocked(); StopDrawing(); return; }
            if(room.Count>0)
            {
                var run=room.ToArray();
                if(site==draft || !solidly || past?.Press!=pressed) Begin(site,Past.Deed.Panels);
                foreach(var wish in run) Remember(site,new HomePart(wish.Key,wish.Seen,wish.SeenState),wish.Want,true);
                if(site==draft)
                {
                    Send(new HomeEdit { Action=HomeAction.Set, Anchor=draft.Anchor, Run=run });
                    draft=null;
                }
                else Ask(site,run);
            }
            StopDrawing();
            site=null;
            set=Aimed=false;
            drawnAs=default;
        }

        // Compare the displayed inputs after judging the aim. A frame swap can be
        // free even when the selected part and the target have not changed.
        static bool Same(in HomeCost a,in HomeCost b) =>
            a.Blocks==b.Blocks && a.Steel==b.Steel && a.Glass==b.Glass && a.Aluminium==b.Aluminium &&
            a.Wire==b.Wire && a.Cells==b.Cells && a.Carbon==b.Carbon && a.Alloy==b.Alloy;

        (HomeKind kind,int colour,bool kit,int kits,bool carrying,bool ramp,bool moving,bool creative,
            bool light,bool solid,bool sized,(int w,int d) size) previewState;
        HomeCost previewPrice,previewWhole;
        string preview;

        string PreviewCard(bool painted)
        {
            bool light=Aimed && !Drawing && Light(Kind), solid=!light && Aimed && moveSite==null && HomeShape.Framable(Kind);
            int kits=Kit?game.Pack.Store.Holds(Tool.Kit):0;
            bool sized=Aimed && (game.Creative || Why is HomeRefusal.None or HomeRefusal.Stock or HomeRefusal.Steel);
            var state=(Kind,Colour,Kit,kits,CarryingCase,FromRamp,Moving,game.Creative,light,solid,sized,Size);
            if(preview!=null && state==previewState && Same(Price,previewPrice) && Same(Whole,previewWhole)) return preview;
            (previewState,previewPrice,previewWhole)=(state,Price,Whole);
            HomeCost whole=HomeCost.Of(Kind), first=HomeCost.Frames(1);
            string coat=painted?"    "+HomeShape.Colour(Colour):"";
            return preview=Kit?$"Building crate    {kits}":
                CarryingCase?HomeShape.Name(Kind):
                FromRamp?"Solar array    From Dray ramp":
                moveSite!=null?$"Move {HomeShape.Name(Kind).ToLowerInvariant()}":
                game.Creative && Drawing?(sized?$"{Size.w} x {Size.d} cells    Free":"Room")+coat:
                game.Creative?HomeShape.Name(Kind)+(light?" frame":"")+coat:
                Drawing?!sized?"Room"+coat:$"{Size.w} x {Size.d} cells    {first.Words} per frame    {Whole.Words} total":
                HomeShape.Framable(Kind) && !solid?$"{HomeShape.Name(Kind)} frame    {(light?Price.Kg==0?"Free":Price.Words:first.Words)} now    {(whole-first).Words} to close{coat}":
                $"{HomeShape.Name(Kind)}    {whole.Words}{coat}";
        }

        void Describe(HomeField.View view,ushort struck,ushort fixture)
        {
            bool painted=!Kit && (HomeShape.Painted(Kind) || Drawing);
            var near=Aimed && site!=draft?site:view?.Site;
            int wait=(Shutting?closing:near)?.Waiting(out _) ?? 0;
            FramesLeft=wait;
            // Releasing E can put the next room under the aim while the shortage is still on screen.
            bool showWaiting=shut==0 && Drawing && !rectangle && wait>0 && Why==HomeRefusal.Steel &&
                ShowingShortage(near);
            Card=showWaiting?Waiting(near,wait):shut>0?wait>0?"Closing":"Closed":PreviewCard(painted);
            string detail=null;
            Note=showWaiting || shut>0 && wait>0?"":
                hinders?HomeLedger.Explain(HomeRefusal.Framed):
                already && just==0?"This one stands already. For one inside look at its line on the floor":
                already && wait==0?"This one stands already":
                (already || Drawing && !Aimed) && wait>0?Waiting(near,wait):
                !Aimed?Drawing?"Aim at open ground or at a floor":Kit || HomeShape.Legged(Kind)?onDeck?"Aim past the edge of your deck":"Aim at open ground":HomeShape.Yard(Kind)?"Aim at the ground near your home":Kind==HomeKind.Shelf?"Aim at a wall of your home":
                    Kind==HomeKind.Locker?"Aim at a floor or another locker":
                    Kind==HomeKind.Furnace && !game.Creative?"Aim at a finished floor":
                    HomeShape.Fitted(Kind)?"Aim at a floor or a wall of your home":Kind==HomeKind.Roof?"Aim over the top of a wall":"Aim at the edge of a deck":
                Drawing && Why==HomeRefusal.Steel?(detail=Sketch()):
                Drawing && Why==HomeRefusal.Stock?Sketch():
                Why==HomeRefusal.Far && Kind==HomeKind.PowerPost?(detail=PostShortfall()):
                Why==HomeRefusal.Far?(detail=$"Too far from the home. {site.Lead(spot.Position,out _):0} m, range is {HomeShape.Reach:0} m"):
                Why==HomeRefusal.Hung && Hanging(site,key) is string thing?(detail=$"Take the {thing} down first"):
                Why==HomeRefusal.Room && Kind==HomeKind.Furnace && FurnaceObstacle(site,spot) is string obstacle?(detail=obstacle):
                Why!=HomeRefusal.None?RefusalText(Why):
                Drawing && !rectangle && wait>0?Waiting(near,wait):
                Drawing?Sketch():
                Promise.Length>0?Promise:
                Kind==HomeKind.Press && !Kit?$"Up to {HomePower.PressKW*HomePower.Pressing:0} blocks an hour from spare sun and wind":
                Kind==HomeKind.Compost?"Mix equal weights of dung and dry cuttings on Vesper":
                Kind==HomeKind.Printer?game.Creative?"Prints suits and equipment instantly":"Prints suits and equipment with power and local materials":
                Kind==HomeKind.Furnace && !Kit?$"Melts ore. Needs power (up to {Furnace.KW:0} kW)"+(game.Creative?". Run a power cable to your ship":""):
                CarryingCase && Kind==HomeKind.PowerPost && Field.CableReach(site,game.FreightPeer,spot,out _)==HomeRefusal.ShortCable?
                    $"Too far to plug in. Place within {HomeCable.Length:0} m of the ship socket":
                Kind==HomeKind.PowerPost && !Kit?game.Creative?"Plug its cable into your ship to power your home":$"Power cable {HomeCable.Length:0} m. Home range {HomeShape.Reach:0} m":
                site==draft && draft!=null?(Ledger.Sites.Count>0?"Starts a new home.  ":"")+(Kit?game.CableShort(draft,key,door):DeckSpace()):
                joining?Joined:
                site.Parts.TryGetValue(key,out var there) && there.Kind==Kind && painted?"Changes the colour":
                wait>0?Waiting(near,wait):"";
            if(Kind==HomeKind.Greenhouse && !Kit && shut==0)
            {
                Card="Greenhouse    3 x 6 m    "+(game.Creative?"Free":HomeCost.Of(Kind).Words);
                if(!Aimed) Note="Aim at a finished pad";
                else if(Why==HomeRefusal.None) Note=site.Crews.Count==0?"Place a robot to finish the frame":"Send a robot to glaze the frame";
            }
            if(Kind==HomeKind.DrayOutline && !Kit && shut==0)
            {
                Card="Dray outline    34 m    Free";
                if(!Aimed) Note="Aim at open ground or a finished pad";
                else if(Why==HomeRefusal.None) Note=site.DrayBerth(spot)?"Berth ready    Order at the green beacon":"Plan only    "+HomeLedger.Explain(HomeRefusal.ShipBerth);
            }
            if((Paving || Roboting) && moveSite==null && shut==0)
            {
                Card=CardOf(spot);
                Note=NoteOf();
                if(Roboting && Aimed && Why is HomeRefusal.Far or HomeRefusal.Steep) detail=Note;
            }
            Keys=Hints(view,struck,fixture,wait>0);
            if(!CarryingCase && shut==0 && Orderable(view,struck,fixture,out var target))
            {
                var worker=view.Site.WorkingOn(struck);
                string order=FlightSettings.Windows?"Alt + E":"Option + E";
                string panel=HomeShape.Name(target.Kind), due=game.Creative?"Free":HomeCost.Due(target).Words;
                if(view.Site.OrderIndex(struck)>=0)
                {
                    Card=$"{panel}    {due} reserved";
                    if(!view.Site.Barred.TryGetValue(struck,out var held) && view.Site.Queued?.Key==struck) held=view.Site.Delay;
                    Note=held==HomeRefusal.None?"Queued":"Queued    "+HomeLedger.Explain(held);
                    Keys=$"{order} recall     Hold E close other frames     Hold Q parts";
                }
                else if(worker==null) Note=$"{order} send robot    {panel}    {due}"+(Doorless(view.Site)?"    No door yet":"");
                else
                {
                    Card=$"{panel}    {due} reserved";
                    Note="Robot    "+worker.FrameWork;
                    Keys=$"{order} recall     Hold E close other frames     Hold Q parts";
                }
            }
            if(blocked!=HomeRefusal.None && Note!=detail)
            {
                string reason=RefusalText(blocked);
                if(Note!=reason) game.CrewNotice(reason);
            }
            if(!Aimed) (Stock,purse)=(Field.BuildStock(near,Kind!=HomeKind.Pad),near);
        }

        internal static string FurnaceObstacle(HomeSite home,in HomeFitting candidate)
        {
            // Match TestFit after the preview has slid against a wall.
            foreach(var other in home.Fittings.Values)
                if(other.Id!=candidate.Id && HomeShape.Meets(candidate,other))
                    return $"{HomeShape.Name(other.Kind)} in the way";
            return null;
        }

        string PostShortfall()
        {
            float distance=site.Lead(spot.Position,out _);
            if(float.IsInfinity(distance)) return "Needs a home deck";
            // Round up so even a spot just beyond reach gives a usable correction.
            float closer=Ceil((distance-HomeShape.Reach)*10)/10;
            return $"Home range {HomeShape.Reach:0} m. Aim {closer:0.#} m closer to home";
        }

        string Waiting(HomeSite home,int n) => game.Creative?$"{n} frame{(n==1?"":"s")}    Hold E to close": $"{n} frame{(n==1?" waits":"s wait")}    {home.Owed.Words} to close {(n==1?"it":"them")}{(Doorless(home)?"    No door yet":"")}";
        string Joined => $"Joins {(site.Name.Length>0?site.Name:"your home")}.  Hold {(FlightSettings.Windows?"Alt":"Option")} to start a new one";

        string DeckSpace() => counted<25?"":around==0?"Room for no more decks":$"Room for {around} more deck{(around==1?"":"s")}";

        (int steel,int gone,int frames,int due,string hint) shortage;
        string shortText;
        string ShortFrames(int steel)
        {
            string hint=ShipHint(site,Price);
            var state=(steel,gone,Frames,Price.Steel,hint);
            if(shortText!=null && state==shortage) return shortText;
            shortage=state;
            string count=$"Steel for {steel/HomeShape.FrameKg+gone} of {Frames} frames";
            return shortText=hint!=null?$"{count}. {hint}":
                $"{count}. Make {Price.Steel-steel} more steel in the furnace, then draw the room again";
        }

        HomeCost sketchCost;
        string sketchHint,sketchText;
        string SketchCost(in HomeCost cost,string hint)
        {
            if(sketchText!=null && hint==sketchHint && Same(cost,sketchCost)) return sketchText;
            (sketchCost,sketchHint)=(cost,hint);
            return sketchText=hint==null?$"Stands as a frame for {cost.Words}":$"{cost.Words} missing. {hint}";
        }

        // What a room says before anybody has let go.
        string Sketch()
        {
            if(room.Count==0) return "This one stands already. Pull past its edge";
            var bars=Bars;
            if(Price.Steel>bars.Steel) return ShortFrames(bars.Steel);
            return lacking>0?$"{RefusalText(lack)}. {(lacking==1?"One piece is":$"{lacking} pieces are")} left out":
                rectangle && grown!=HomeRefusal.None?"It ends here. "+RefusalText(grown):
                rectangle && beyond?$"{Side} by {Side} cells in one go. Add the next one beside it":
                rectangle && gone>0?$"{gone} steel wall{(gone==1?"":"s")} inside {(gone==1?"goes":"go")} away":
                Whole.Beyond(new HomeCost(Stock)+bars) is { Kg:>0 } lacks?SketchCost(lacks,ShipHint(site,lacks)??"The frame stands and waits for you"):
                joining && !rectangle?Joined:
                game.Creative?"Stands as a frame. Hold E to close":SketchCost(Price,null);
        }

        // What hangs or stands on a panel, by its name.
        static string Hanging(HomeSite home,ushort key)
        {
            foreach(var f in home.Fittings.Values) if(HomeShape.Host(f,out var host) && host==key) return HomeShape.Name(f.Kind).ToLowerInvariant();
            return null;
        }

        // Only what makes sense at this moment. The rest is on the page with the controls.
        bool OfferRoom => Ready && !spent && !Wheel.Open;

        string Hints(HomeField.View view,ushort struck,ushort fixture,bool waiting)
        {
            // Take folds only an intact shelter panel. The crate can also remove
            // a fitting or ordinary part, and X does nothing over bare ground.
            bool target=view!=null && (fixture!=0?view.Site.Fittings.ContainsKey(fixture):view.Site.Parts.ContainsKey(struck));
            bool fold=target && fixture==0 && HomeLedger.Whole(view.Site,struck,out _);
            bool pad=target && Pads(view,fixture);
            string take=!target?null:fold?FoldHint:pad?PadHint:RemoveHint;
            if(Kit)
            {
                string place=Ready?"Click unfold     Wheel turn":"Wheel turn";
                if(!target) return place;
                if(crateState!=(place,take))
                {
                    crateState=(place,take);
                    crateHint=place+"     "+take+$"   {Lifting:0.0}s";
                }
                return crateHint;
            }
            if(CarryingCase) return Ready?"Click set     Wheel turn":"Wheel turn";
            if(Moving) return Ready?"Click set down     Wheel turn     F leave it":"Wheel turn     F leave it";
            if(rectangle) return Ready?"Let go to set it     Z cancel":"Z cancel";
            if(stretching) return spread?"Let go to set it":"Pull on";

            bool copy=target && (fixture==0 || view.Site.Fittings.TryGetValue(fixture,out var fitting) && HomeWheel.Find(fitting.Kind,out _,out _));
            bool draw=Paving && Aimed || Drawing && OfferRoom;
            string start=draw?"Hold click to draw":Ready && !Drawing?"Click set":"";
            string option=ArrayChoice?FromRamp?"T use parts":"T use Dray pallet":Paving?"T survey":null;
            bool rotate=!target && (HomeShape.Upright(Kind) || HomeShape.Fitted(Kind) || site==draft && draft!=null);
            bool paint=HomeShape.Painted(Kind) || Drawing;
            char colour=paint && game.Hands.OnPad?Hands.Sign(game.Settings.Physical(Ctx.Build,Btn.Down)):'\0';
            var state=(start,option,waiting,Drawing,paint,colour,past!=null,choices.Count>1 && !Drawing,copy,target && !pad,take,rotate);
            if(hintText!=null && state==hintState) return hintText;
            hintState=state;
            return hintText=FormatHints();
        }

        const string FoldHint="Hold X fold up";
        const string PadHint="Hold X take up";
        const string RemoveHint="Hold X take down";
        (string place,string take) crateState;
        string crateHint;
        (string start,string option,bool waiting,bool drawing,bool paint,char colour,bool undo,bool next,
            bool copy,bool move,string take,bool rotate) hintState;
        string hintText;

        // Keep the local function and its builder off the unchanged path.
        string FormatHints()
        {
            var h=hintState;
            var line=new System.Text.StringBuilder(h.start);
            bool compact=h.drawing && h.take!=null;
            string gap=compact?"   ":"     ";
            void Add(string hint) => line.Append(line.Length>0?gap:"").Append(hint);
            if(h.option!=null) Add(h.option);
            if(h.waiting) Add("Hold E close");
            Add(h.drawing && !compact?"Hold Q parts and robots":"Hold Q parts");
            if(h.paint) Add(h.colour!='\0'?$"Tap {h.colour} More / Colour":"R colour");
            if(h.undo) Add("Z take back");
            if(h.next) Add("T next place");
            if(h.copy) Add("C copy");
            if(h.move) Add("F move");
            if(h.take!=null) Add(h.take);
            if(h.rotate) Add("Wheel turn");
            return line.ToString();
        }
    }
}
