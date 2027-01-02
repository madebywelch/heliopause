using System;
using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;
using Part=Heliopause.HomeParts.Part;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // The builder and the shelter kit in the hand. Finds the place that the
    // eye rests on, shows the real part there and asks the ledger for it. Panels go
    // up as steel frames and are closed by holding E.
    internal sealed partial class HomeBuild
    {
        internal const float Reach=HomeAim.Reach;
        const float Join=10, Every=.15f, Lifting=.5f;
        readonly Expedition game;
        HomeField Field => game.Home;
        HomeLedger Ledger => Field.Ledger;

        internal HomeKind Kind { get; private set; }=HomeWheel.Room;
        internal readonly HomeWheel Wheel=new();
        internal bool Active { get; private set; }
        internal bool Choosing => Wheel.Open;
        internal HomeRefusal Why { get; private set; }
        internal bool Aimed { get; private set; }
        internal string Card { get; private set; }="";
        internal string Note { get; private set; }="";
        // The keys are always on show, whatever the note says.
        internal string Keys { get; private set; }="";
        internal int Colour { get; private set; }
        // Aboard there is no aim to sample, and a nearby home no longer supplies the tool.
        int available;
        internal int Stock { get => Active?available:Ledger.Stock(game.FreightPeer); private set => available=value; }
        internal int Cost => Price.Blocks;
        // What the part in hand takes here, and the bars there are for it.
        internal HomeCost Price { get; private set; }
        internal HomeCost Bars => Field.Bars(Active?purse:null);
        internal bool Scarce => !game.Creative && (Ready && Drawing?Whole:Price).Beyond(new HomeCost(Stock)+Bars).Kg>0;
        HomeSite fittingSite;
        // Fittings need a standing floor. A pad cannot draw blocks from the pack.
        internal HomeSite WheelSite(HomeKind part)
        {
            return HomeShape.Fitted(part) && part is not (HomeKind.Pad or HomeKind.DrayOutline or HomeKind.Greenhouse or HomeKind.Charger)
                ?fittingSite??(purse?.Standing==true?purse:null):purse;
        }
        internal HomeCost WheelStock(HomeSite site,bool carry) =>
            site==null?default:new HomeCost(Field.BuildStock(site,carry))+Field.Bars(site);
        HomeSite purse; // The home that the stock in the wheel is counted for.
        internal float Undoing { get; private set; }
        internal float RemovalProgress => Hands.HoldProgress(Undoing,Lifting);
        (HomeSite site,int revision,ushort part,ushort fitting) removal;
        float lastRemoval;
        // Worked past a tap, slips included, L2 belongs to removal and its release undoes nothing.
        internal bool RemovalHold { get; private set; }
        // How many places the look could mean. The first is shown.
        internal int Offered => choices.Count;
        // The last edit that this player asked for, for the checks.
        internal HomeRefusal Last { get; private set; }

        float heading, turn, lift, since, asked, spun;
        bool flipped, drawn, removing, set, told, spent;
        HomeSite site, draft;
        ushort key;
        HomeFitting spot;
        ushort blocker;
        HomeSite moveSite;
        ushort moveKey, moveFitting;
        HomeKind before; // In hand when the lift began.
        HomeKind former=HomeKind.Deck; // In hand before the part that is there now.
        double folded;   // kWh missing from the shelter that is coming down.
        bool joining, onDeck, hinders;
        // Counted a cell at a time while the player holds still.
        int around, counted;
        HomeAnchor surveyed;
        // Open faces, places in the order they are meant, and the one that was picked with T.
        readonly List<ushort> open=new();
        readonly HashSet<ushort> listed=new();
        readonly List<HomeAim.Choice> choices=new();
        HomeSite openSite, pickedSite, firstSite;
        ushort picked, first;
        int openRevision;
        HomeKind openKind;
        (HomeSite site,ushort key,HomeKind kind,int revision,bool flipped,HomeAnchor anchor,HomeFitting spot,int door,ushort edge) tested;
        int door, wind;

        internal HomeBuild(Expedition game) => this.game=game;

        bool fromRamp;
        bool ArrayChoice => Kind==HomeKind.SolarArray && !Kit && moveSite==null;
        bool FromRamp => ArrayChoice && fromRamp;
        HomeKind carried, previousPart;
        bool CarryingCase => carried!=HomeKind.None;
        bool Kit => game.Pack.Held==Tool.Kit;
        bool Drawing => Kind==HomeWheel.Room && !Kit && moveSite==null;
        // What is held against the lattice. A room begins with its floor.
        HomeKind Panel => Kit?HomeKind.FieldFloor:Drawing?HomeKind.Deck:Kind;
        internal bool Moving => moveSite!=null;
        internal HomeFitting Spot => spot;
        internal bool Ready => Aimed && Why==HomeRefusal.None;
        // A guest has one question open at a time and hears the answer later.
        bool Guest => game.Crew?.Active==true && !game.Crew.IsHost;
        bool Busy => Guest && game.Crew.Get<CrewHomes>().Busy;

        internal static bool InHand(Expedition game) => (game.Pack.Function is Tool.Builder or Tool.Kit || game.Pack.HeldFitting!=HomeKind.None) && game.Outside && Inventory.OnFoot(game) &&
            !game.Pack.Open && !game.InOrbit;

        internal void Drop()
        {
            if(CarryingCase)
            {
                Kind=previousPart;
                carried=HomeKind.None;
                asked=0;
            }
            Active=Aimed=removing=set=RemovalHold=false;
            Card=Note="";
            Undoing=0;
            Wheel.Close();
            fittingSite=purse=null;
            dragging=false;
            survey=Grade;
            CancelPull();
            SetDown();
            StopClosing();
            site=null;
            drawn=false;
            // Looking into the pack is no reason to forget. Putting the tool away is.
            if(game.Pack.Function!=Tool.Builder) Forget();
        }

        // Digits belong to the wheel while it is open.
        internal bool Digits(Hands k) => InHand(game) && !Kit && game.Pack.HeldFitting==HomeKind.None && k.Held(Act.Parts);

        internal void Handle(Hands k,float dt,bool free)
        {
            if(k==null || !free || !InHand(game) || Field==null) { if(Active) Drop(); return; }
            if(carried!=game.Pack.HeldFitting)
            {
                Drop();
                previousPart=Kind;
                carried=game.Pack.HeldFitting;
                if(CarryingCase) Kind=carried;
                asked=0;
            }
            Active=true;
            // A window took the frames in between, and the button may have come up in it.
            // Only a release that the builder sees itself sets what was drawn.
            if(Time.frameCount>handled+1) CancelPull();
            handled=Time.frameCount;
            if(!drawn)
            {
                drawn=true;
                if(game.Crew?.Active==true && !told) { told=true; game.CrewNotice(game.Crew.Get<CrewHomes>().Keeping); }
                var way=game.Rotation*game.eyes.transform.forward;
                heading=Repeat(Round(Atan2(way.x,way.z)*Rad2Deg/5)*5,360);
                turn=lift=0;
            }
            float wheel=k.ToolScroll;
            int notch=0;
            // Trackpads send many small steps. One part of a notch is no turn.
            spun=Abs(wheel)<.01f?MoveTowards(spun,0,dt*2):spun+Clamp(wheel,-1,1);
            if(Abs(spun)>=.9f) { notch=spun>0?1:-1; spun=0; }
            bool option=k.Held(Act.Free);
            if(!Kit && !CarryingCase)
            {
                if(Wheel.Tick(k,dt,Kind,notch,out var taken,out bool tapped))
                {
                    if(tapped) taken=former;
                    if(taken!=HomeKind.None) Pick(taken);
                }
                if(Wheel.Open)
                {
                    // The click that turned the page sets nothing, nor does a room behind the wheel.
                    spent=true;
                    CancelPull();
                    notch=0;
                }
            }
            if(!Wheel.Open && k.TurnStep!=0) notch=k.TurnStep;
            if(!k.Held(Act.Place)) spent=false;
            if(!Kit && (HomeShape.Painted(Kind) || Drawing) && moveSite==null && k.Down(Act.Colour))
            {
                Colour=(Colour+1)%HomePart.Paints;
                just=0;
                game.SwitchSound(true);
            }
            var ray=new Ray(game.eyes.transform.position,game.eyes.transform.forward);
            bool hit=Physics.Raycast(ray,out var solid,Reach+2,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            HomeField.View view=null;
            ushort struck=0, fixture=0;
            if(hit && solid.distance<=Reach) Field.Struck(solid,out view,out struck,out fixture);
            float stop=hit?solid.distance:float.PositiveInfinity;
            var (floor,cell,far)=(view,struck,stop);
            // Frames of walls are open to a boot and still something to look at.
            Framed(ray,false,ref stop,ref view,ref struck,ref fixture);
            Small(ray,Min(Reach,stop),ref view,ref fixture);
            if(Wheel.Open) fittingSite=hit && solid.distance<=Reach?FittingSite(solid,GroundBed.Terrain(solid.collider)):null;
            Answer();
            if(Paving && !stretching && (survey!=null || k.Down(Act.NextPlace)))
            {
                if(notch!=0 && Grade==null) Spin(notch,option);
                if(SurveyPad(k,ray)) return;
                notch=0;
            }
            if(!CarryingCase) Take(k,dt,view,struck,fixture);
            if(!Kit && !CarryingCase && k.Down(Act.TakeBack)) { if(rectangle) { StopDrawing(); spent=true; } else TakeBack(); }
            if(notch!=0) Spin(notch,option);
            // What the hand lets go of is the room that the last card has shown.
            bool letting=rectangle && !k.Held(Act.Place);
            if(Paving) AimPad(k,ray);
            else if(Roboting || Kind is HomeKind.DrayOutline or HomeKind.Greenhouse && !Kit) AimGroundFitting(hit,solid);
            else if(rectangle) { if(!letting) Stretch(ray,hit && GroundBed.Terrain(solid.collider)?solid.point:null); }
            else if(Drawing)
            {
                ushort none=0;
                Framed(ray,true,ref far,ref floor,ref cell,ref none);
                Aim(k,ray,hit,solid,floor,cell,far,option);
            }
            else Aim(k,ray,hit,solid,view,struck,stop,option);
            if(ArrayChoice && !Wheel.Open && k.Down(Act.NextPlace))
            {
                fromRamp=!fromRamp;
                asked=0;
                game.SwitchSound(true);
            }
            if(!letting) Judge();
            blocked=HomeRefusal.None;
            if(Paving) PressPad(k); else Press(k);
            if(!CarryingCase) Closing(k,view,struck,fixture);
            Describe(view,struck,fixture);
        }

        // Forgets a room or a pad that is still being pulled. Nothing is paid before the release.
        void CancelPull()
        {
            StopDrawing();
            stretching=spread=false;
        }
        int handled; // The last frame that reached the builder.

        internal void Pick(HomeKind kind)
        {
            SetDown();
            if(kind==Kind) return;
            CancelPull();
            if(Kind==HomeKind.Pad) { survey=Grade=null; dragging=false; }
            fromRamp=false;
            former=Kind;
            Kind=kind;
            site=null;
            flipped=false;
            pickedSite=null;
            just=0;
            game.SwitchSound(true);
        }

        // Setting down what was lifted, here or where it came from, puts the
        // part from before back into the hand. A shelter's door is no part to
        // keep on placing.
        void SetDown()
        {
            if(moveSite!=null) Kind=before;
            moveSite=null;
        }

        void Spin(int notch,bool option)
        {
            if(rectangle || stretching) return;
            if(site==draft && draft!=null && !HomeShape.Fitted(Kind))
            {
                if(option) lift=Clamp(lift+notch*.25f,0,2.75f);
                else heading=Repeat(heading+notch*5,360);
                return;
            }
            if(HomeShape.Fitted(Kind)) turn=Repeat(turn+notch*(option?15:90),360);
            else flipped=!flipped;
        }

        readonly HashSet<ushort> ajar=new();
        // The first panel on the sight line, if it is nearer than anything solid.
        void Framed(Ray ray,bool through,ref float stop,ref HomeField.View view,ref ushort struck,ref ushort fixture)
        {
            foreach(var v in Field.Near)
            {
                if(!v.Awake || !v.Root || v.Distance>70) break;
                float near=Min(stop,Reach)-.03f;
                ajar.Clear();
                foreach(var d in v.Doors) if(d.Aperture>.5f) ajar.Add(d.Key);
                if(!HomeAim.Strike(v.Site.Parts,Asked(v.Site),ajar,v.Root.InverseTransformPoint(ray.origin),v.Root.InverseTransformDirection(ray.direction),ref near,out ushort key,through)) continue;
                stop=near;
                (view,struck,fixture)=(v,key,0);
            }
        }

        // Lamps and the panel have no collider. Meet them by their size.
        internal bool Small(Ray ray,float reach,ref HomeField.View view,ref ushort fixture,float limit=float.PositiveInfinity)
        {
            bool found=false;
            float best=Min(limit,reach+.12f);
            foreach(var v in Field.Near)
            {
                if(!v.Awake || !v.Root || v.Distance>60) break;
                var local=new Ray(v.Root.InverseTransformPoint(ray.origin),v.Root.InverseTransformDirection(ray.direction));
                foreach(var f in v.Site.Fittings.Values)
                {
                    if(f.Kind is not (HomeKind.Lamp or HomeKind.Panel or HomeKind.Heater or HomeKind.Cooler or HomeKind.Thermometer or HomeKind.Shelf or HomeKind.Solar or HomeKind.Turbine or HomeKind.DrayOutline)) continue;
                    if(HomeShape.Skyward(f.Kind))
                    {
                        // The face and the rotor move, so they are met as a whole.
                        bool panel=f.Kind==HomeKind.Solar;
                        var body=new Bounds(f.Position+Vector3.up*(panel?HomeField.Pivot:HomeSources.Hub),panel?new Vector3(1.9f,1.3f,1.9f):new Vector3(1.6f,2.4f,1.6f));
                        if(!body.IntersectRay(local,out float far) || far<=0 || far>=best) continue;
                        best=far;
                        view=v;
                        fixture=f.Id;
                        found=true;
                        continue;
                    }
                    var origin=f.Position;
                    var turn=HomeField.Turn(f);
                    if(f.Kind==HomeKind.DrayOutline) v.Site.DrayDeck(f,out origin,out turn);
                    var back=Quaternion.Inverse(turn);
                    var own=new Ray(back*(local.origin-origin),back*local.direction);
                    var size=f.Kind switch { HomeKind.Lamp=>new Vector3(.36f,.22f,.14f), HomeKind.Heater or HomeKind.Cooler=>new(.84f,.62f,.22f), _=>new(.44f,.34f,.1f) };
                    var middle=new Vector3(0,0,size.z/2);
                    if(f.PathLamp) (size,middle)=(new Vector3(.22f,HomeFitting.PostHeight,.28f),new Vector3(0,HomeFitting.PostHeight/2,.04f));
                    if(f.Kind==HomeKind.DrayOutline) (size,middle)=(new Vector3(.7f,.65f,.7f),Vector3.up*.325f);
                    if(f.Kind==HomeKind.Shelf) (size,middle)=(new Vector3(1.1f,.66f,.26f),new Vector3(0,.27f,.13f));
                    if(!new Bounds(middle,size).IntersectRay(own,out float d) || d<=0 || d>=best) continue;
                    best=d;
                    view=v;
                    fixture=f.Id;
                    found=true;
                }
            }
            return found;
        }

        // C copies, F lifts and X held takes down what the eye rests on.
        void Take(Hands k,float dt,HomeField.View view,ushort struck,ushort fixture)
        {
            HomePart part=default;
            HomeFitting fitting=default;
            bool some=view!=null && (fixture!=0 ? view.Site.Fittings.TryGetValue(fixture,out fitting) : view.Site.Parts.TryGetValue(struck,out part));
            if(moveSite!=null && (Ledger.Find(moveSite.Id)!=moveSite || (moveFitting!=0?!moveSite.Fittings.ContainsKey(moveFitting):!moveSite.Parts.ContainsKey(moveKey)))) SetDown();
            if(!Kit && some && k.Down(Act.Copy) && (fixture==0 || HomeWheel.Find(fitting.Kind,out _,out _)))
            {
                var copied=fixture!=0?fitting.Kind:Hard(part.Kind);
                Pick(copied);
                if(fixture==0 && HomeShape.Painted(copied)) Colour=part.Colour;
                if(fixture!=0) turn=fitting.Yaw*HomeFitting.Turn;
                game.SwitchSound(true);
            }
            if(!Kit && k.Down(Act.Mount))
            {
                if(moveSite!=null) SetDown();
                else if(some && !(fixture!=0 && fitting.Kind is HomeKind.Pad or HomeKind.Greenhouse))
                {
                    before=Kind;
                    StopDrawing();
                    moveSite=view.Site;
                    (moveKey,moveFitting)=(fixture!=0?(ushort)0:struck,fixture);
                    Kind=fixture!=0?fitting.Kind:part.Kind;
                    flipped=part.Is(HomePart.Flipped);
                    turn=fitting.Yaw*HomeFitting.Turn;
                    site=null;
                    game.SwitchSound(true);
                }
            }
            bool held=k.Held(Act.TakeDown);
            if(!held) removing=RemovalHold=false;
            if(!some || rectangle || stretching || Wheel.Open) { Undoing=0; return; }
            var target=(view.Site,view.Site.Revision,fixture==0?struck:(ushort)0,fixture);
            if(removal!=target) Undoing=0;
            if(!held)
            {
                if(!Hands.CanResume(Undoing*Lifting,lastRemoval)) Undoing=0;
                return;
            }
            if(removing) return;
            removal=target;
            lastRemoval=Time.time;
            Undoing=Min(1,Undoing+dt/Lifting);
            RemovalHold|=Undoing*Lifting>=Hands.Quick;
            if(Undoing<1 || Busy) return;
            Undoing=0;
            // One press takes one part, however long it is held.
            removing=true;
            var edit=new HomeEdit { Action=HomeAction.Remove, Site=view.Site.Id, Revision=view.Site.Revision, Key=struck, Fitting=fixture,
                Found=fixture!=0?fitting.Kind:part.Kind, FoundState=part.State };
            if(fixture==0 && HomeLedger.Whole(view.Site,struck,out var cell))
            {
                foreach(var panel in HomeLedger.Kit(cell,0,2))
                    if(view.Site.Parts.TryGetValue(panel.Key,out var p) && p.Kind==HomeKind.FieldDoor) folded=Math.Clamp(HomePower.Reserve-view.Site.Power.Small(p.Key),0,HomePower.Reserve);
                if(game.Pack.Store.Room(Tool.Kit)<0) { Refuse(HomeRefusal.Pack); return; }
                edit.Action=HomeAction.Fold;
            }
            else if(fitting.Packed)
            {
                int slot=game.Pack.Store.Room(Tool.Fitting,Inventory.BeltSize);
                if(slot<0) { Refuse(HomeRefusal.Pack); return; }
                edit.Action=HomeAction.Repack;
                edit.State=(byte)slot;
                Forget();
            }
            else if(fixture!=0) RememberGone(view.Site,fitting);
            else Remember(view.Site,part,new HomePart(struck,HomeKind.None),false);
            Send(edit);
        }

        static HomeKind Hard(HomeKind kind) => kind switch
        {
            HomeKind.FieldFloor=>HomeKind.Deck, HomeKind.FieldWall=>HomeKind.Wall, HomeKind.FieldRoof=>HomeKind.Roof, HomeKind.FieldDoor=>HomeKind.Door, _=>kind
        };

        string MaterialShort(HomeRefusal no)
        {
            var lacks=Price.Beyond(new HomeCost(Stock)+Bars);
            // A delayed host refusal can arrive after the preview has changed.
            if((no==HomeRefusal.Stock?lacks.Blocks==0:Price.Short(Bars)!=no) || game.Creative)
                return HomeLedger.Explain(no);
            string hint=ShipHint(purse,lacks,$"Ship beyond {HomeLedger.Hose} m");
            return $"{lacks.Words} missing"+(hint!=null?". "+hint:"");
        }

        // Describe decides whether the final card already explains this click.
        // Failures from Submit and the host still go straight through Heard.
        HomeRefusal blocked;
        void Blocked() => Last=blocked=Why;

        string RefusalText(HomeRefusal no) => no switch
        {
            HomeRefusal.Stock or HomeRefusal.Steel or HomeRefusal.Glass or HomeRefusal.Aluminium or HomeRefusal.Wire or HomeRefusal.Cells=>MaterialShort(no),
            HomeRefusal.PartsFull when !game.Creative=>"No room for more building parts",
            HomeRefusal.FittingsFull when !game.Creative=>"No room for more fittings",
            _=>HomeLedger.Explain(no)
        };

        void Refuse(HomeRefusal no)
        {
            Last=no;
            if(no!=HomeRefusal.None) game.CrewNotice(RefusalText(no));
        }

        internal static string SteelShortage(int missingSteel) => $"{missingSteel} steel missing";

        // The host has turned something down. While frames close, a friend may have been
        // faster and the card tells about the stock, so neither is worth a word.
        internal void Heard(HomeRefusal no,int missingSteel=0)
        {
            Last=no;
            if(Time.time<hushed && no is HomeRefusal.Changed or HomeRefusal.Stock) return;
            if(no==HomeRefusal.Steel && missingSteel>0) game.CrewNotice(SteelShortage(missingSteel));
            else Refuse(no);
        }

        HomeRefusal Send(HomeEdit edit)
        {
            // A room can spend steel on just the floor. Compare the full drawing
            // with the pack before that payment, while both still include the floor.
            if(Drawing && Aimed && !Shutting && edit.Action==HomeAction.Set)
                edit.MissingSteel=Price.Steel-Bars.Steel;
            var no=Field.Submit(edit);
            // The kit leaves and returns with the panels it is made of. In a
            // crew the host's answer moves it instead.
            if(no==HomeRefusal.None && !Guest) Settle(edit.Action);
            if(no==HomeRefusal.None && edit.Action==HomeAction.Set && !Guest) Heard(Ledger.Left,edit.MissingSteel);
            else Heard(no);
            return no;
        }

        internal void Settle(HomeAction action)
        {
            if(action is HomeAction.Unpack or HomeAction.Repack) game.Pack.Recount();
            if(action==HomeAction.Bundle && !game.Creative)
            {
                var slots=game.Pack.Store.Slots;
                int slot=Array.FindLastIndex(slots,s=>s.Item==Tool.Kit);
                shelterSlot=game.Pack.Store.Take(Tool.Kit) && (uint)slot<Inventory.BeltSize && slots[slot].Empty?slot:-1;
                if(game.Pack.Store.Holds(Tool.Kit)==0) game.Pack.Stow();
            }
            else if(action==HomeAction.Fold)
            {
                var kit=ItemStack.Of(Tool.Kit);
                kit.Charge=folded;
                game.Pack.Store.Add(kit,Inventory.BeltSize);
            }
        }

        // Where the look goes. The list is made anew every frame, and T steps on in it.
        void Aim(Hands k,Ray ray,bool hit,RaycastHit solid,HomeField.View view,ushort struck,float stop,bool option)
        {
            var before=(site,key);
            bool was=set;
            set=joining=already=false;
            choices.Clear();
            var kind=Panel;
            hinders=false;
            if(HomeShape.Fitted(kind))
            {
                // Nothing hangs on an open frame. What stands is set through it.
                hinders=kind is HomeKind.Lamp or HomeKind.Panel or HomeKind.Heater or HomeKind.Cooler or HomeKind.Thermometer or HomeKind.Shelf && view!=null && view.Site.Parts.TryGetValue(struck,out var bare) && bare.Framed;
                if(!hinders) Fit(ray,hit,solid,option);
                return;
            }
            foreach(var v in Field.Near)
            {
                if(!v.Awake || !v.Root || v.Distance>70) break;
                if(moveSite!=null && v.Site!=moveSite || !Field.MayBuild(game.FreightPeer,v.Site.Owner)) continue;
                var from=v.Root.InverseTransformPoint(ray.origin);
                var way=v.Root.InverseTransformDirection(ray.direction);
                // A room may begin on any floor that is seen from above.
                if(Drawing && view==v && HomeShape.Slot(struck)==HomeShape.Floor && way.y<0 && v.Site.Parts.ContainsKey(struck))
                {
                    choices.Clear();
                    choices.Add(new HomeAim.Choice { Site=v.Site, Face=struck, Rank=HomeAim.Through });
                    break;
                }
                int count=choices.Count;
                HomeAim.Rank(v.Site,kind,Colour,Faces(v.Site,kind),Asked(v.Site),from,way,stop,hit?solid.distance:float.PositiveInfinity,view==v && !Kit && !Drawing && moveSite==null?struck:null,
                    running,was && v.Site==before.site?before.key:null,choices);
                if(Kit) choices.RemoveAll(c=>c.Site==v.Site && !Fresh(v.Site,c.Face));
            }
            // A row of walls stays on the storey of its first one.
            if(running && HomeShape.Upright(kind)) choices.RemoveAll(c=>HomeShape.Storey(c.Face)!=level);
            choices.Sort(HomeAim.Compare);
            if(Resting(ray,view,struck))
            {
                HomeSite home=null;
                foreach(var s in Ledger.Sites) if(Same(s.Anchor,justAt)) home=s;
                // The first deck of a guest is still on its way.
                if(home==null && Busy) return;
                // Taken down again, so the place is free.
                if(home==null || !home.Parts.ContainsKey(just) && Asked(home)?.Contains(just)!=true) just=0;
                else
                {
                    choices.RemoveAll(c=>c.Site==home && c.Face==just);
                    choices.Insert(0,new HomeAim.Choice { Site=home, Face=just, Rank=HomeAim.Here });
                }
            }
            if(choices.Count>0)
            {
                // The step to the next place lasts as long as the look means the same first one.
                int at=0;
                if(running || choices[0].Site!=firstSite || choices[0].Face!=first) pickedSite=null;
                (firstSite,first)=(choices[0].Site,choices[0].Face);
                if(pickedSite!=null) at=Max(0,choices.FindIndex(c=>c.Site==pickedSite && c.Face==picked));
                if(!Kit && !Drawing && !Wheel.Open && !running && k.Down(Act.NextPlace) && choices.Count>1)
                {
                    at=(at+1)%choices.Count;
                    game.SwitchSound(true);
                }
                (pickedSite,picked)=(choices[at].Site,choices[at].Face);
                // What stands there is what the hand holds. Only E has something left to do.
                if(choices[at].Rank==HomeAim.Here && !(solidly && Standing(pickedSite,picked).Framed)) { already=true; return; }
                (site,key)=(pickedSite,picked);
                if(site.Parts.TryGetValue(key,out var there)) flipped=there.Is(HomePart.Flipped);
                else if(site!=before.site || key!=before.key) flipped=Inward(site,key);
                set=true;
                return;
            }
            pickedSite=firstSite=null;
            onDeck=view!=null;
            if(!HomeShape.Legged(kind) || moveSite!=null || onDeck) return;
            // Somebody who looks ahead instead of down means the ground a few
            // steps away.
            if(!hit || solid.distance>Reach)
            {
                var up=game.transform.up;
                var ahead=Vector3.ProjectOnPlane(ray.direction,up);
                if(Vector3.Dot(ray.direction,up)>.4f || !Physics.Raycast(game.transform.position+ahead.normalized*5.5f+up*4,-up,out solid,9,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                    !GroundBed.Terrain(solid.collider)) return;
            }
            // Near a home the next deck belongs to it, so nobody starts a second
            // one two steps too far away by mistake. Option does it on purpose.
            if(!option)
            {
                float closest=Join+HomeShape.Cell/2;
                foreach(var v in Field.Near)
                {
                    if(!v.Awake || !v.Root || v.Distance>70) break;
                    if(v.Site.Owner!=game.FreightPeer && !Field.MayBuild(game.FreightPeer,v.Site.Owner)) continue;
                    var p=v.Root.InverseTransformPoint(solid.point);
                    foreach(var candidate in Faces(v.Site,kind))
                    {
                        if(Kit && !Fresh(v.Site,candidate) || Asked(v.Site)?.Contains(candidate)==true) continue;
                        var at=HomeShape.Centre(candidate);
                        // Of the storeys at one place, the one that the ground is nearest to.
                        float gap=new Vector2(at.x-p.x,at.z-p.z).magnitude+.2f*Abs(at.y-.5f-p.y);
                        if(gap>=closest) continue;
                        closest=gap;
                        site=v.Site;
                        key=candidate;
                        set=joining=true;
                    }
                }
                if(set) return;
            }
            // Open ground starts a new home.
            ground=solid.point;
            var offset=game.Rotation*solid.point;
            draft??=new HomeSite();
            draft.Id=0;
            draft.Owner=game.FreightPeer;
            draft.Anchor.World=OceanWorld.World;
            draft.Anchor.East=game.Latitude*OceanWorld.Radius+offset.x;
            draft.Anchor.North=Math.IEEERemainder(game.SurfaceAngle*OceanWorld.Radius+offset.z,2*Math.PI*OceanWorld.Radius);
            draft.Anchor.Heading=Repeat(heading,360);
            key=HomeShape.Origin;
            // Just clear of the highest hump, then as high as the player asks.
            draft.Anchor.Level=0;
            if(HomeLedger.Relief(draft,key,Field,out _,out float high)) draft.Anchor.Level=high+HomeShape.LowLeg+.01f+lift;
            else draft.Anchor.Level=game.Local.Position.y+offset.y+.2f;
            site=draft;
            set=true;
        }

        // After a click the same look means the part that the click has set. The next place needs
        // another look, or T.
        ushort just;
        HomeAnchor justAt;
        Vector3 justFrom, justWay, ground;
        bool already;
        int level=-1; // Storey of a held row.
        bool Resting(Ray ray,HomeField.View view,ushort struck)
        {
            if(just==0 || running || Drawing || Kit || moveSite!=null) return false;
            bool still=Vector3.Angle(justWay,ray.direction)<2 && (justFrom-ray.origin).sqrMagnitude<.09f;
            if(!still && !(view!=null && struck==just && Same(view.Site.Anchor,justAt))) just=0;
            return just!=0;
        }

        List<ushort> Faces(HomeSite home,HomeKind kind)
        {
            if(openSite==home && openRevision==home.Revision && openKind==kind) return open;
            (openSite,openRevision,openKind)=(home,home.Revision,kind);
            HomeAim.Open(home.Parts,kind,open,listed);
            return open;
        }

        // All six faces of a shelter have to be free.
        static bool Fresh(HomeSite home,ushort cell)
        {
            if(HomeShape.Storey(cell)!=HomeShape.Ground) return false;
            foreach(var part in HomeLedger.Kit(cell,0,2)) if(home.Parts.ContainsKey(part.Key)) return false;
            return true;
        }

        // The lining looks to the side with a floor, or towards the player.
        bool Inward(HomeSite home,ushort face)
        {
            if(HomeShape.Slot(face)==HomeShape.Floor) return false;
            bool near=HomeShape.Beside(face,0,out var a) && home.Parts.ContainsKey(a), far=HomeShape.Beside(face,1,out var b) && home.Parts.ContainsKey(b);
            if(near!=far) return far;
            var p=Field.Into(home,game.transform.position)-HomeShape.Centre(face);
            return (HomeShape.Slot(face)==HomeShape.West?p.x:p.z)<0;
        }

        // A fitting on open ground belongs to the home with the shortest cable.
        HomeSite FittingSite(RaycastHit solid,bool ground)
        {
            if(!ground) return Field.Struck(solid,out var view,out _,out var on) && on==0?view.Site:null;
            HomeSite home=null;
            float shortest=95;
            foreach(var v in Field.Near)
            {
                if(!v.Awake || !v.Root || !Field.MayBuild(game.FreightPeer,v.Site.Owner)) continue;
                float d=v.Site.Lead(v.Root.InverseTransformPoint(solid.point),out _);
                if(d<shortest) (shortest,home)=(d,v.Site);
            }
            return home;
        }

        void Fit(Ray ray,bool hit,RaycastHit solid,bool option)
        {
            if(!hit || solid.distance>Reach) return;
            bool ground=GroundBed.Terrain(solid.collider);
            // Aiming anywhere on a locker seats the next one squarely on its lid.
            if(Kind==HomeKind.Locker && Field.Struck(solid,out var view,out _,out var id) &&
                view.Site.Fittings.TryGetValue(id,out var lower) && lower.Kind==HomeKind.Locker)
            {
                if(moveSite!=null && (view.Site!=moveSite || id==moveFitting)) return;
                site=view.Site;
                spot=new HomeFitting { Kind=Kind, Mount=HomeMount.Floor, Id=moveSite!=null?moveFitting:(ushort)0 };
                spot.Set(lower.Position+Vector3.up*HomeShape.LockerHeight,lower.Yaw*HomeFitting.Turn);
                key=0;
                set=true;
                return;
            }
            var home=FittingSite(solid,ground);
            Vector3 p=default, n=default;
            var facing=Quaternion.identity;
            if(home==null || moveSite!=null && home!=moveSite) return;
            Field.Locate(home,out var at,out facing);
            p=Quaternion.Inverse(facing)*(solid.point-at);
            n=Quaternion.Inverse(facing)*solid.normal;
            var eye=Quaternion.Inverse(facing)*(ray.origin-at);
            var mount=ground?HomeMount.Ground:n.y>.7f?HomeMount.Floor:n.y<-.7f?HomeMount.Ceiling:HomeMount.Wall;
            bool heavy=Kind is HomeKind.Compost or HomeKind.Locker or HomeKind.AirUnit or HomeKind.Battery or HomeKind.Dock or HomeKind.Bunk or HomeKind.Table or HomeKind.Closet or HomeKind.SuitStand or HomeKind.Furnace or HomeKind.Printer or HomeKind.OilTank;
            if(HomeShape.Yard(Kind) && mount is HomeMount.Wall or HomeMount.Ceiling) return;
            if(heavy && mount is HomeMount.Wall or HomeMount.Ceiling || Kind is HomeKind.Panel or HomeKind.Heater or HomeKind.Cooler or HomeKind.Thermometer or HomeKind.Shelf && mount!=HomeMount.Wall || Kind==HomeKind.Chair && mount is HomeMount.Wall or HomeMount.Ceiling)
            {
                // Aiming at the wall behind the spot means the floor in front of it.
                if(!heavy || mount!=HomeMount.Wall || !HomeShape.CellAt(p+n*.4f+Vector3.up*.2f,out var cell)) return;
                p+=n*.3f;
                p.y=HomeShape.Centre(cell).y;
                mount=HomeMount.Floor;
            }
            float step=option?HomeFitting.Step:.25f;
            float Snap(float value) => Round(value/step)*step;
            var toward=eye-p;
            float yaw=Atan2(toward.x,toward.z)*Rad2Deg;
            if(HomeShape.Bed(Kind))
            {
                if(mount!=HomeMount.Floor || !HomeShape.CellAt(p+Vector3.up*.2f,out var cell)) return;
                p=HomeShape.Centre(cell);
                yaw=0;
            }
            else if(mount==HomeMount.Wall)
            {
                yaw=Atan2(n.x,n.z)*Rad2Deg;
                p-=n*Vector3.Dot(n,p);
                p=new Vector3(Snap(p.x),Snap(p.y),Snap(p.z));
                p+=n*Round(Vector3.Dot(n,Quaternion.Inverse(facing)*(solid.point-at))/HomeFitting.Step)*HomeFitting.Step;
                if(Kind is HomeKind.Shelf or HomeKind.Heater or HomeKind.Cooler) p=Within(home,Kind,p,yaw,p+n*.3f,true);
            }
            else
            {
                yaw=option?yaw+turn:Round(yaw/90)*90+turn;
                if(mount==HomeMount.Floor)
                {
                    // Steps of a quarter metre never lead through a wall.
                    var middle=HomeShape.CellAt(p+Vector3.up*.2f,out var under)?HomeShape.Centre(under):p;
                    if(option || Kind!=HomeKind.Lamp || !SnapPathLamp(home,under,ref p,ref yaw))
                        p=new Vector3(Clamp(Snap(p.x),middle.x-1.45f,middle.x+1.45f),p.y,Clamp(Snap(p.z),middle.z-1.45f,middle.z+1.45f));
                }
                if(heavy && mount==HomeMount.Floor) p=Against(p,yaw);
                if(HomeShape.Stands(Kind) && mount==HomeMount.Floor) p=Within(home,Kind,p,yaw,p+Vector3.up*.2f);
            }
            spot=new HomeFitting { Kind=Kind, Mount=mount, Id=moveSite!=null?moveFitting:(ushort)0 };
            spot.Set(p,yaw);
            site=home;
            key=0;
            set=true;
        }

        internal static bool SnapPathLamp(HomeSite home,ushort cell,ref Vector3 p,ref float yaw)
        {
            if(!home.Parts.TryGetValue(cell,out var floor) || floor.Kind!=HomeKind.Deck) return false;
            var centre=HomeShape.Centre(cell);
            var d=p-centre;
            if(Max(Abs(d.x),Abs(d.z))<1) return false;
            int side=Abs(d.x)>Abs(d.z)?(d.x>0?1:3):(d.z>0?0:2);
            if(home.Parts.ContainsKey(HomeShape.Edge(cell,side,HomeShape.Storey(cell))) ||
                HomeShape.Next(cell,side,out var next) && home.Parts.ContainsKey(next)) return false;
            yaw=(side+2)%4*90;
            p=centre-Quaternion.Euler(0,yaw,0)*Vector3.forward*HomeFitting.PathOffset;
            return true;
        }

        // A cabinet slides back until it meets the wall behind it.
        Vector3 Against(Vector3 p,float yaw)
        {
            var back=Quaternion.Euler(0,yaw,0)*Vector3.back;
            float depth=HomeShape.Bulk(Kind).z+.02f;
            foreach(int axis in new[]{0,2})
            {
                if(Abs(back[axis])<.9f) continue;
                // Panels stand on the lattice, half a cell off its centres.
                float wall=(Floor(p[axis]/HomeShape.Cell+.5f)+(back[axis]>0?.5f:-.5f))*HomeShape.Cell;
                if(Abs(wall-p[axis])<.95f) p[axis]=wall-back[axis]*depth;
            }
            return p;
        }

        // And to the side, until it is clear of the walls that stand there.
        // What hangs stays on its own wall and ends beside the post in the corner.
        internal static Vector3 Within(HomeSite home,HomeKind kind,Vector3 p,float yaw,Vector3 room,bool hangs=false)
        {
            if(Abs(DeltaAngle(yaw,Round(yaw/90)*90))>1 || !HomeShape.CellAt(room,out var cell)) return p;
            var bulk=HomeShape.Bulk(kind);
            bool turned=RoundToInt(yaw/90)%2!=0;
            var centre=HomeShape.Centre(cell);
            for(int side=0;side<4;side++)
            {
                if(!home.Parts.TryGetValue(HomeShape.Edge(cell,side,HomeShape.Storey(cell)),out var wall) || wall.Kind==HomeKind.Steps) continue;
                int axis=side is 0 or 2?2:0;
                if(hangs && axis==0==turned) continue;
                float sign=side is 0 or 1?1:-1, half=axis==0==turned?bulk.z:bulk.x;
                float most=Floor((HomeShape.Cell/2-half-(hangs?.07f:.006f))/HomeFitting.Step)*HomeFitting.Step;
                if((p[axis]-centre[axis])*sign>most) p[axis]=centre[axis]+sign*most;
            }
            return p;
        }

        HomeEdit Edit()
        {
            var kind=Panel;
            var edit=new HomeEdit { Peer=game.FreightPeer, Kind=kind, Key=key, Revision=site.Revision, Site=site==draft?(byte)0:site.Id, State=State(kind) };
            if(site==draft) edit.Anchor=draft.Anchor;
            if(site.Parts.TryGetValue(key,out var there)) (edit.Found,edit.FoundState)=(there.Kind,there.State);
            if(HomeShape.Fitted(edit.Kind)) edit.Spot=spot;
            if(Paving) edit.Fitting=edge;
            if(CarryingCase)
            {
                edit.Action=HomeAction.Unpack;
                edit.State=(byte)game.Pack.FittingSlot;
            }
            if(FromRamp) edit.Action=HomeAction.DeployArray;
            if(moveSite!=null)
            {
                edit.Action=HomeAction.Move;
                edit.From=moveKey;
                edit.Fitting=moveFitting;
            }
            else if(Kit)
            {
                edit.Action=HomeAction.Bundle;
                edit.Amount=door|wind<<2|HomePower.PackedCharge(game.Pack.Store.Spent(Tool.Kit))<<4;
            }
            return edit;
        }

        byte State(HomeKind kind) => (byte)((flipped && HomeShape.Slot(key)!=HomeShape.Floor?HomePart.Flipped:0)|
            (HomeShape.Painted(kind) && moveSite==null?HomePart.Coat(Colour):0)|(Light(kind)?HomePart.Frame:0));

        // A new panel starts as a frame. What stands finished is changed for something
        // finished, and with E held it is finished at once as far as the stock goes.
        bool Light(HomeKind kind)
        {
            if(Kit || !HomeShape.Framable(kind) || site==null) return false;
            if(moveSite!=null) return moveSite.Parts.TryGetValue(moveKey,out var lifted) && lifted.Framed;
            bool there=site.Parts.TryGetValue(key,out var old);
            // With E held a click on a frame of the same kind closes that one.
            if(there && (!old.Framed || solidly && old.Kind==kind)) return false;
            var cost=HomeCost.Of(kind)-HomeCost.Frames(there?1:0);
            return !solidly || !game.Creative && (cost.Blocks>Stock || cost.Short(Field.Bars(site))!=HomeRefusal.None);
        }

        void Judge()
        {
            Aimed=set && site!=null;
            // Losing aim or pricing another tool overwrites the cached room verdict.
            if(!Aimed || !Drawing) drawnAs=default;
            if(!Aimed) { Why=HomeRefusal.None; Price=default; return; }
            Stock=Field.BuildStock(site,Kind!=HomeKind.Pad);
            purse=site;
            if(Drawing) { Measure(Ledger,Field,game.FreightPeer,game.Creative,Bars.Steel); return; }
            if(Kit) Sides();
            var now=new HomePart(key,Panel,State(Panel));
            var state=(site,key,Panel,site.Revision,flipped,site.Anchor,spot,door|wind<<2|now.State<<4,edge);
            Price=game.Creative || CarryingCase || Kit || FromRamp || moveSite!=null?default:Kind==HomeKind.Pad?new(PadWork.Plates*Items.KitKg):HomeShape.Fitted(Kind)?HomeCost.Of(Kind):
                HomeCost.Of(now)-(site.Parts.TryGetValue(key,out var old)?HomeCost.Of(old):default);
            if(!state.Equals(tested) || Time.time>asked)
            {
                tested=state;
                asked=Time.time+.3f;
                var edit=Edit();
                blocker=0;
                Why=HomeShape.Fitted(edit.Kind)?Ledger.TestFit(site,spot,edit.Peer,Field,out blocker,edit.Fitting):
                    Kit?Ledger.TestBundle(site,edit,Field):Ledger.Test(site,edit,Field);
                if(Why==HomeRefusal.None && edit.Kind==HomeKind.Steps && !Walkable()) Why=HomeRefusal.Steep;
                if(Why==HomeRefusal.None && edit.Kind is HomeKind.Panel or HomeKind.PowerPost && moveSite==null && site.Has(edit.Kind)) Why=HomeRefusal.Single;
                if(Why==HomeRefusal.None && edit.Kind==HomeKind.Dock && moveSite==null && site.FreeSocket(2)<0) Why=HomeRefusal.Sockets;
                if(Why==HomeRefusal.None && Cost>Stock && Kind!=HomeKind.Pad) Why=HomeRefusal.Stock;
                if(Why==HomeRefusal.None) Why=Price.Short(Bars);
            }
            if(site==draft && !HomeShape.Fitted(Kind)) Survey(); else counted=0;
            Forecast();
        }

        // What the spot would give now and in the next half day. Worked out again
        // only when it has moved by a metre, or a minute has passed.
        HomeSpot asking;
        HomeKind foreseen;
        float nowKW, meanKW, askedAt;
        internal string Promise { get; private set; }="";
        void Forecast()
        {
            if(!HomeShape.Skyward(Kind) || Kit) { Promise=""; foreseen=HomeKind.None; return; }
            site.Plan(spot.Position,out double e,out double n);
            var at=new HomeSpot(site.Anchor.World,e,n,Max(0,site.Anchor.Level+spot.Position.y));
            double moved=(Math.Abs(at.Latitude-asking.Latitude)+Math.Abs(at.Longitude-asking.Longitude))*OceanWorld.Radius;
            if(foreseen==Kind && moved<1 && at.World==asking.World && Time.time-askedAt<60) return;
            (asking,foreseen,askedAt)=(at,Kind,Time.time);
            float seconds=game.weather.Airflow.Seconds;
            var sky=new HomeSky(at,BinarySystem.Time,seconds);
            bool stopped=sky.Speed>HomeSources.Shy;
            nowKW=Kind!=HomeKind.Turbine?HomeSources.Leaves(Kind)*HomeSources.Sun(sky,0,out _):HomeSources.Wind(sky,false,ref stopped,out _);
            meanKW=HomeSources.Forecast(Kind,at,BinarySystem.Time,seconds);
            // Others nearby take part of the wind.
            float room=Kind==HomeKind.Turbine?HomeSources.Room(site,spot.Position,moveFitting):1;
            nowKW*=room;
            meanKW*=room;
            Promise=(room<.75f?"Too close to another turbine.  ":"")+$"{nowKW:0.00} kW now.  {meanKW:0.00} kW average over one local day";
        }

        bool Walkable()
        {
            var yaw=(HomeShape.Slot(key)==HomeShape.West?90:0)+(flipped?180:0);
            return Field.Flight(site,HomeShape.Centre(key),Quaternion.Euler(0,yaw,0)*Vector3.back,out int treads,out _,out _) && treads>0;
        }

        // The door looks at the player, and the wall to windward comes first.
        void Sides()
        {
            var p=Field.Into(site,game.transform.position)-HomeShape.Centre(key);
            Field.Locate(site,out _,out var facing);
            var gale=Quaternion.Inverse(facing)*(Quaternion.Inverse(game.Rotation)*-game.weather.LocalAir.Wind);
            static int Side(Vector3 way) => Abs(way.x)>Abs(way.z) ? way.x>0?1:3 : way.z>0?0:2;
            door=Side(p);
            wind=gale.sqrMagnitude>1?Side(gale):(door+2)%4;
        }

        // How many decks would still find ground around the first one, so that
        // nobody settles on a dead end by mistake.
        void Survey()
        {
            if(Math.Abs(surveyed.East-draft.Anchor.East)+Math.Abs(surveyed.North-draft.Anchor.North)>.1 || surveyed.Heading!=draft.Anchor.Heading ||
                Abs(surveyed.Level-draft.Anchor.Level)>.05f)
            {
                surveyed=draft.Anchor;
                counted=around=0;
            }
            for(int n=0;n<3 && counted<25;n++,counted++)
            {
                if(counted==12) continue;
                var cell=HomeShape.Key(HomeShape.First+counted%5-2,HomeShape.First+counted/5-2,HomeShape.Ground,HomeShape.Floor);
                if(HomeLedger.Grounded(draft,cell,Field) && HomeLedger.Relief(draft,cell,Field,out float low,out float high) && low>.25f &&
                    high<draft.Anchor.Level-.1f && Field.Blocked(draft,cell,HomeKind.Deck) is HomeRefusal.None) around++;
            }
        }

        void Press(Hands k)
        {
            if(!k.Held(Act.Place)) { running=false; if(rectangle) Finish(); return; }
            bool fresh=k.Down(Act.Place);
            if(rectangle || spent || Wheel.Open) return;
            if(fresh)
            {
                since=Time.time+Settling;
                running=false;
                level=-1;
                // From now on E finishes what the clicks set and closes nothing else.
                if(solidly && !sole) { sole=true; shut=0; }
            }
            if(!Aimed) return;
            if(Drawing) { if(fresh) StartDrawing(); return; }
            // Hold and look or walk for a run of the same part. Kits and moves are one at a
            // time. A click that lasts a little long sets one part and no second.
            if(!fresh)
            {
                if(Kit || moveSite!=null || HomeShape.Fitted(Kind) || Time.time<since) return;
                if(level<0) level=HomeShape.Storey(key);
                if(!running) { running=true; return; } // The look is ranked anew first.
                if(Why!=HomeRefusal.None || site==draft || site.Parts.ContainsKey(key)) return;
                since=Time.time+Every;
            }
            if(Why!=HomeRefusal.None) { Blocked(); return; }
            var edit=Edit();
            // Everything from one hold of E is one thing to take back.
            bool more=!fresh || solidly && past?.Press==pressed;
            if(Kit || moveSite!=null || HomeShape.Fitted(Kind) || site==draft)
            {
                if(Busy) return;
                if(CarryingCase) Forget();
                else if(moveSite!=null) RememberMove(edit);
                else if(!Kit && HomeShape.Fitted(Kind)) RememberSet(site,spot);
                else if(!Kit) Remember(site,new HomePart(key,HomeKind.None),new HomePart(key,edit.Kind,edit.State),more);
                if(Send(edit)!=HomeRefusal.None) return;
            }
            else Want(new HomePart(key,edit.Kind,edit.State),more);
            if(!Kit && moveSite==null && !HomeShape.Fitted(Kind))
            {
                if(level<0) level=HomeShape.Storey(key);
                (just,justAt,justFrom,justWay)=(key,site.Anchor,game.eyes.transform.position,game.eyes.transform.forward);
            }
            if(site==draft) { draft=null; site=null; set=false; Aimed=false; }
            SetDown();
            asked=0;
            pickedSite=null;
        }
        const float Settling=.25f;
        bool running;

        // The cable it would lay to the home by itself.
        readonly List<(Part part,Matrix4x4 pose)> arrayPreview=new();
        HomeCord lead;
        readonly List<Vector3> path=new();
        HomeFitting laid;
        HomeSite laidSite;
        void Lay(bool shown)
        {
            if(!shown) { if(lead!=null) lead.Visible=false; return; }
            var v=Field.Of(site);
            if(v?.Root==null) return;
            if(lead!=null && (laidSite!=site || lead.Lost)) { lead.Dispose(); lead=null; }
            if(lead==null) { lead=new HomeCord("Yard cable preview",v.Root); laid=default; laidSite=site; }
            lead.Visible=true;
            if(laid.Kind==spot.Kind && laid.Yaw==spot.Yaw && (laid.Position-spot.Position).sqrMagnitude<.01f) return;
            laid=spot;
            Field.Lead(site,spot,path);
            lead.Clear();
            lead.Add(path,.014f);
            lead.Present();
        }

        // Shown over the finished frame, at the place that the ledger will use.
        internal void Draw()
        {
            // Nothing stands in front of the panels while they close.
            bool shown=Active && Aimed && site!=null && !Wheel.Open && shut==0 && InHand(game);
            if(!shown || !HomeShape.Yard(Kind) || Kit) Lay(false);
            ShowSurvey();
            if(!shown) return;
            if(Paving) { DrawPad(); return; }
            Field.Locate(site,out var at,out var facing);
            var frame=Matrix4x4.TRS(at,facing,Vector3.one);
            bool no=Why!=HomeRefusal.None;
            if(Drawing)
            {
                var feet=Field.Into(site,game.transform.position);
                if(rectangle) { foreach(var part in shape) if(!InTheWay(part.Key,feet)) Show(frame,part,no); return; }
                // Until the button is down there is only the outline of one cell, and none round the
                // player's own feet.
                var middle=HomeShape.Centre(key);
                if(Abs(feet.x-middle.x)<1.6f && Abs(feet.z-middle.z)<1.6f && Abs(feet.y-middle.y)<2) return;
                for(int side=0;side<4;side++)
                {
                    ushort edge=HomeShape.Edge(key,side,HomeShape.Storey(key));
                    Field.Preview(Part.FrameRim,frame*Matrix4x4.TRS(HomeShape.Centre(edge)+Vector3.up*.05f,Quaternion.Euler(0,side*90+180,0),new Vector3(1,.25f,1)),no);
                }
                return;
            }
            if(Kit)
            {
                foreach(var part in HomeLedger.Kit(key,door,wind)) Show(frame,part,no);
                return;
            }
            if(HomeShape.Fitted(Kind))
            {
                if(Why==HomeRefusal.Room && blocker!=0 && site.Fittings.TryGetValue(blocker,out var other) &&
                    other.Kind is not (HomeKind.Pad or HomeKind.DrayOutline))
                    DrawFitting(frame,other,other.Kind,true,true);
                DrawFitting(frame,spot,Kind,no,false);
                Lay(spot.Mount==HomeMount.Ground && HomeShape.Yard(Kind) && !no);
                return;
            }
            Show(frame,new HomePart(key,Kind,State(Kind)),no);
        }

        void DrawFitting(Matrix4x4 frame,HomeFitting spot,HomeKind kind,bool no,bool outline)
        {
            void DrawPart(Part part,Matrix4x4 at)
            {
                if(outline) HomeOutline.Blocking(part,at);
                else Field.Preview(part,at,no);
            }
            var pose=frame*Matrix4x4.TRS(spot.Position,HomeField.Turn(spot),HomeShape.FittingScale(kind)*(outline?1:1.002f));
            if(spot.PathLamp)
            {
                DrawPart(Part.Post,pose*Matrix4x4.Scale(HomeField.PathPost));
                pose*=Matrix4x4.TRS(HomeField.PathHead,HomeField.PathTurn,Vector3.one);
            }
            if(kind==HomeKind.Greenhouse)
            {
                var deck=frame*site.DrayPose(spot);
                foreach(var face in Greenhouse.Faces)
                    DrawPart(HomeParts.Of(face.kind),deck*Matrix4x4.TRS(face.at,face.turn,Vector3.one));
                return;
            }
            if(kind==HomeKind.DrayOutline) { HomeOutline.Draw(frame*site.DrayPose(spot),no); return; }
            if(kind==HomeKind.SolarArray)
            {
                HomeArray.Pose(1,0,35,default,arrayPreview);
                foreach(var piece in arrayPreview) DrawPart(piece.part,pose*piece.pose);
                if(outline) return;
                for(int i=0;i<4;i++)
                {
                    var turn=Quaternion.Euler(0,i*90,0);
                    var edge=turn*new Vector3(0,.18f,HomeArray.Clearance);
                    DrawPart(Part.FrameRim,pose*Matrix4x4.TRS(edge,turn,new Vector3(2*HomeArray.Clearance/HomeShape.Cell,.3f,1)));
                }
            }
            else DrawPart(kind==HomeKind.Charger?HomeParts.Of(spot):HomeParts.Of(kind),pose);
            if(!outline && kind==HomeKind.Charger) DrawCharger(frame,no);
            if(kind==HomeKind.Solar) DrawPart(Part.SolarFace,frame*HomeField.Face(spot.Position+Vector3.up*HomeField.Pivot,spot.Yaw*HomeFitting.Turn,35));
            if(kind==HomeKind.Press) DrawPart(Part.Ram,frame*Matrix4x4.TRS(spot.Position+spot.Rotation*new Vector3(.17f,.84f,0),spot.Rotation,Vector3.one));
            if(kind==HomeKind.Turbine) DrawPart(Part.Rotor,frame*Matrix4x4.TRS(spot.Position+Vector3.up*(HomeSources.Hub-1.25f),spot.Rotation,Vector3.one));
        }

        // Nothing of a drawn room is shown through the player.
        static bool InTheWay(ushort face,Vector3 feet)
        {
            int slot=HomeShape.Slot(face);
            var gap=feet-HomeShape.Centre(face);
            if(gap.y is <-2 or >2.75f) return false;
            return new Vector2(Max(0,Abs(gap.x)-(slot==HomeShape.West?0:1.5f)),Max(0,Abs(gap.z)-(slot==HomeShape.South?0:1.5f))).magnitude<(slot==HomeShape.Floor?.3f:1.2f);
        }

        void Show(in Matrix4x4 frame,in HomePart part,bool no)
        {
            var turn=Quaternion.Euler(0,HomeShape.Slot(part.Key)==HomeShape.Floor?0:HomeShape.Yaw(part),0);
            // A little larger where it covers a part that it will replace.
            var pose=frame*Matrix4x4.TRS(HomeShape.Centre(part.Key),turn,Vector3.one*(site.Parts.ContainsKey(part.Key)?1.006f:1));
            if(part.Kind==HomeKind.Steps)
            {
                var way=turn*Vector3.back;
                if(!Field.Flight(site,HomeShape.Centre(part.Key),way,out int treads,out float rise,out float going)) treads=3;
                if(rise<=0) (rise,going)=(HomeField.Riser,HomeField.Going);
                for(int i=1;i<=treads;i++)
                    Field.Preview(Part.Step,frame*Matrix4x4.TRS(HomeShape.Centre(part.Key)+way*(.09f+i*going)-Vector3.up*(i*rise),turn*Quaternion.Euler(0,180,0),Vector3.one),no);
                return;
            }
            Field.Preview(HomeParts.Of(part),pose,no);
            if(site.Rimmed(part)) Field.Preview(Part.DoorRim,pose,no);
            if(HomeShape.Doorway(part.Kind) && !part.Framed)
                foreach(int s in new[]{1,-1}) Field.Preview(part.Kind==HomeKind.Door?Part.Leaf:Part.FieldLeaf,pose*Matrix4x4.Scale(new Vector3(s,1,1)),no);
        }
    }
}
