using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using static UnityEngine.Mathf;
using Part=Heliopause.HomeParts.Part;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // The builder and the shelter kit in the hand. Finds the place that the
    // eye rests on, shows the real part there and asks the ledger for it.
    internal sealed class HomeBuild
    {
        internal const float Reach=12;
        const float Join=10, Keep=.15f, Every=.15f, Lifting=.5f, Beam=1.9f;
        // Two rows of ten. A digit picks from the row in use, and pressed again
        // the part above or below it.
        internal const int Row=10;
        internal static readonly HomeKind[] Strip={ HomeKind.Deck, HomeKind.Wall, HomeKind.Window, HomeKind.Door, HomeKind.Roof,
            HomeKind.Steps, HomeKind.Lamp, HomeKind.Locker, HomeKind.AirUnit, HomeKind.Panel,
            HomeKind.Solar, HomeKind.Turbine, HomeKind.Battery, HomeKind.PowerPost, HomeKind.Dock,
            HomeKind.Press, HomeKind.Bunk, HomeKind.Table, HomeKind.Chair, HomeKind.Shelf };
        readonly Expedition game;
        HomeField Field => game.Home;
        HomeLedger Ledger => Field.Ledger;

        internal HomeKind Kind { get; private set; }=HomeKind.Deck;
        internal bool Active { get; private set; }
        internal bool Choosing { get; private set; }
        internal HomeRefusal Why { get; private set; }
        internal bool Aimed { get; private set; }
        internal string Card { get; private set; }="";
        internal string Note { get; private set; }="";
        // The keys are always on show, whatever the note says.
        internal string Keys { get; private set; }="";
        internal int Colour { get; private set; }
        internal int Stock { get; private set; }
        internal int Cost { get; private set; }
        internal float Undoing { get; private set; }
        // The last edit that this player asked for, for the checks.
        internal HomeRefusal Last { get; private set; }

        float heading, turn, lift, since, asked, spun;
        bool flipped, drawn, removing, set, told;
        HomeSite site, draft;
        ushort key;
        HomeFitting spot;
        HomeSite moveSite;
        ushort moveKey, moveFitting;
        HomeKind before; // In hand when the lift began.
        double folded;   // kWh missing from the shelter that is coming down.
        bool joining, onDeck;
        // Counted a cell at a time while the player holds still.
        int around, counted;
        HomeAnchor surveyed;
        readonly List<ushort> open=new();
        readonly HashSet<ushort> listed=new();
        HomeSite openSite;
        int openRevision;
        HomeKind openKind;
        (HomeSite site,ushort key,HomeKind kind,int revision,bool flipped,HomeAnchor anchor,HomeFitting spot,int door) tested;
        HomeSite placedSite;
        int door, wind;

        internal HomeBuild(Expedition game) => this.game=game;

        bool Kit => game.Pack.Held==Tool.Kit;
        internal bool Moving => moveSite!=null;
        internal HomeFitting Spot => spot;
        internal bool Ready => Aimed && Why==HomeRefusal.None;

        internal static bool InHand(Expedition game) => game.Pack.Held is Tool.Builder or Tool.Kit && game.Outside && Inventory.OnFoot(game) &&
            !game.Pack.Open && !game.InOrbit;

        internal void Drop()
        {
            Active=Choosing=Aimed=removing=set=false;
            Card=Note="";
            Undoing=0;
            SetDown();
            site=null;
            drawn=false;
        }

        // Digits belong to the part strip while Q is held.
        internal bool Digits(Keyboard k) => InHand(game) && !Kit && k.qKey.isPressed;

        internal void Handle(Keyboard k,Mouse mouse,float dt,bool free)
        {
            if(k==null || !free || !InHand(game) || Field==null) { if(Active) Drop(); return; }
            Active=true;
            if(!drawn)
            {
                drawn=true;
                if(game.Crew?.Active==true && !told) { told=true; game.CrewNotice(game.Crew.Get<CrewHomes>().Keeping); }
                var way=game.Rotation*game.eyes.transform.forward;
                heading=Repeat(Round(Atan2(way.x,way.z)*Rad2Deg/5)*5,360);
                turn=lift=0;
            }
            float wheel=mouse?.scroll.ReadValue().y??0;
            int notch=0;
            // Trackpads send many small steps. One part of a notch is no turn.
            spun=Abs(wheel)<.01f?MoveTowards(spun,0,dt*2):spun+Clamp(wheel,-1,1);
            if(Abs(spun)>=.9f) { notch=spun>0?1:-1; spun=0; }
            bool option=k.leftAltKey.isPressed || k.rightAltKey.isPressed;
            Choosing=!Kit && k.qKey.isPressed;
            if(Choosing)
            {
                int at=Array.IndexOf(Strip,Kind);
                if(notch!=0) Pick(Strip[(at-notch+Strip.Length)%Strip.Length]);
                for(int i=0;i<Row;i++)
                    if(k[i==9?Key.Digit0:Key.Digit1+i].wasPressedThisFrame || k[i==9?Key.Numpad0:Key.Numpad1+i].wasPressedThisFrame)
                        Pick(Strip[(at%Row==i?Row-at/Row*Row:at/Row*Row)+i]);
                notch=0;
            }
            if(!Kit && HomeShape.Painted(Kind) && moveSite==null && k.rKey.wasPressedThisFrame)
            {
                Colour=(Colour+1)%HomePart.Paints;
                game.SwitchSound(true);
            }
            var ray=new Ray(game.eyes.transform.position,game.eyes.transform.forward);
            bool hit=Physics.Raycast(ray,out var solid,Reach+2,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            HomeField.View view=null;
            ushort struck=0, fixture=0;
            if(hit && solid.distance<=Reach) Field.Struck(solid,out view,out struck,out fixture);
            Small(ray,hit?solid.distance:Reach,ref view,ref fixture);
            Take(k,dt,view,struck,fixture);
            if(notch!=0) Spin(notch,option);
            Aim(ray,hit,solid,view,struck,option);
            Judge();
            Press(mouse);
            Describe();
        }

        void Pick(HomeKind kind)
        {
            SetDown();
            if(kind==Kind) return;
            Kind=kind;
            site=null;
            flipped=false;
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
            if(site==draft && draft!=null)
            {
                if(option) lift=Clamp(lift+notch*.25f,0,2.75f);
                else heading=Repeat(heading+notch*5,360);
                return;
            }
            if(HomeShape.Fitted(Kind)) turn=Repeat(turn+notch*(option?15:90),360);
            else flipped=!flipped;
        }

        // Lamps and the panel have no collider. Meet them by their size.
        internal bool Small(Ray ray,float reach,ref HomeField.View view,ref ushort fixture)
        {
            bool found=false;
            float best=reach+.12f;
            foreach(var v in Field.Near)
            {
                if(!v.Awake || !v.Root || v.Distance>60) break;
                var local=new Ray(v.Root.InverseTransformPoint(ray.origin),v.Root.InverseTransformDirection(ray.direction));
                foreach(var f in v.Site.Fittings.Values)
                {
                    if(f.Kind is not (HomeKind.Lamp or HomeKind.Panel or HomeKind.Shelf or HomeKind.Solar or HomeKind.Turbine)) continue;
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
                    var back=Quaternion.Inverse(HomeField.Turn(f));
                    var own=new Ray(back*(local.origin-f.Position),back*local.direction);
                    var size=f.Kind==HomeKind.Lamp?new Vector3(.36f,.22f,.14f):new Vector3(.44f,.34f,.1f);
                    var middle=new Vector3(0,0,size.z/2);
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
        void Take(Keyboard k,float dt,HomeField.View view,ushort struck,ushort fixture)
        {
            HomePart part=default;
            HomeFitting fitting=default;
            bool some=view!=null && (fixture!=0 ? view.Site.Fittings.TryGetValue(fixture,out fitting) : view.Site.Parts.TryGetValue(struck,out part));
            if(moveSite!=null && (Ledger.Find(moveSite.Id)!=moveSite || (moveFitting!=0?!moveSite.Fittings.ContainsKey(moveFitting):!moveSite.Parts.ContainsKey(moveKey)))) SetDown();
            if(!Kit && some && k.cKey.wasPressedThisFrame)
            {
                var copied=fixture!=0?fitting.Kind:Hard(part.Kind);
                Pick(copied);
                if(fixture==0 && HomeShape.Painted(copied)) Colour=part.Colour;
                if(fixture!=0) turn=fitting.Yaw*HomeFitting.Turn;
                game.SwitchSound(true);
            }
            if(!Kit && k.fKey.wasPressedThisFrame)
            {
                if(moveSite!=null) SetDown();
                else if(some)
                {
                    before=Kind;
                    moveSite=view.Site;
                    (moveKey,moveFitting)=(fixture!=0?(ushort)0:struck,fixture);
                    Kind=fixture!=0?fitting.Kind:part.Kind;
                    flipped=part.Is(HomePart.Flipped);
                    turn=fitting.Yaw*HomeFitting.Turn;
                    site=null;
                    game.SwitchSound(true);
                }
            }
            bool held=k.xKey.isPressed && some;
            if(!held) { Undoing=0; if(!k.xKey.isPressed) removing=false; return; }
            if(removing) return;
            Undoing+=dt/Lifting;
            if(Undoing<1) return;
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
            Send(edit);
        }

        static HomeKind Hard(HomeKind kind) => kind switch
        {
            HomeKind.FieldFloor=>HomeKind.Deck, HomeKind.FieldWall=>HomeKind.Wall, HomeKind.FieldRoof=>HomeKind.Roof, HomeKind.FieldDoor=>HomeKind.Door, _=>kind
        };

        void Refuse(HomeRefusal no)
        {
            Last=no;
            if(no!=HomeRefusal.None) game.CrewNotice(HomeLedger.Explain(no));
        }

        HomeRefusal Send(HomeEdit edit)
        {
            var no=Field.Submit(edit);
            // The kit leaves and returns with the panels it is made of. In a
            // crew the host's answer moves it instead.
            if(no==HomeRefusal.None && (game.Crew?.Active!=true || game.Crew.IsHost)) Settle(edit.Action);
            Refuse(no);
            return no;
        }

        internal void Settle(HomeAction action)
        {
            if(action==HomeAction.Bundle)
            {
                game.Pack.Store.Take(Tool.Kit);
                if(game.Pack.Store.Holds(Tool.Kit)==0) game.Pack.Stow();
            }
            else if(action==HomeAction.Fold)
            {
                var kit=ItemStack.Of(Tool.Kit);
                kit.Charge=folded;
                game.Pack.Store.Add(kit,Inventory.BeltSize);
            }
        }

        // Faces that a part of this kind could take, from what stands there.
        List<ushort> Faces(HomeSite home,HomeKind kind)
        {
            if(openSite==home && openRevision==home.Revision && openKind==kind) return open;
            (openSite,openRevision,openKind)=(home,home.Revision,kind);
            open.Clear();
            listed.Clear();
            void Offer(ushort face) { if(HomeShape.Legal(face) && !home.Parts.ContainsKey(face) && listed.Add(face)) open.Add(face); }
            bool level=HomeShape.Level(kind);
            foreach(var p in home.Parts.Values)
            {
                int s=HomeShape.Storey(p.Key);
                if(HomeShape.Slot(p.Key)==HomeShape.Floor)
                {
                    // Nobody means a roof when they look past the edge of a ground deck.
                    if(level && !HomeShape.Legged(kind) && HomeShape.Legged(p.Kind) && s<=HomeShape.Ground) continue;
                    for(int side=0;side<4;side++)
                    {
                        if(!level) { Offer(HomeShape.Edge(p.Key,side,s)); continue; }
                        if(!HomeShape.Next(p.Key,side,out var next)) continue;
                        Offer(next);
                        // A deck may step down a slope or up a bank by one storey.
                        if(!HomeShape.Legged(kind)) continue;
                        if(s>0) Offer((ushort)(next-(1<<10)));
                        if(s+1<HomeShape.Storeys) Offer((ushort)(next+(1<<10)));
                    }
                    continue;
                }
                if(s+1>=HomeShape.Storeys || p.Kind==HomeKind.Steps) continue;
                if(!level) { Offer((ushort)(p.Key+(1<<10))); continue; }
                for(int side=0;side<2;side++) if(HomeShape.Beside(p.Key,side,out var floor)) Offer((ushort)(floor+(1<<10)));
            }
            return open;
        }

        void Aim(Ray ray,bool hit,RaycastHit solid,HomeField.View view,ushort struck,bool option)
        {
            var before=(site,key);
            bool was=set;
            set=joining=false;
            var kind=Kit?HomeKind.FieldFloor:Kind;
            if(HomeShape.Fitted(kind)) { Fit(ray,hit,solid,option); return; }
            float limit=hit?solid.distance+.7f:Reach;
            HomeSite best=null;
            ushort face=0;
            float nearest=Beam;
            bool through=false;
            foreach(var v in Field.Near)
            {
                if(!v.Awake || !v.Root || v.Distance>70) break;
                if(moveSite!=null && v.Site!=moveSite || !Field.MayBuild(game.FreightPeer,v.Site.Owner)) continue;
                var origin=v.Root.InverseTransformPoint(ray.origin);
                var way=v.Root.InverseTransformDirection(ray.direction);
                foreach(var candidate in Faces(v.Site,kind))
                {
                    if(Kit && !Fresh(v.Site,candidate)) continue;
                    var at=HomeShape.Centre(candidate);
                    if(HomeShape.Slot(candidate)!=HomeShape.Floor) at.y+=1;
                    var to=at-origin;
                    float along=Vector3.Dot(to,way);
                    if(along<.4f || along>Reach || along-1.2f>limit) continue;
                    // The sight line has to pass near the face, and of two in a row the nearer wins.
                    float off=(to-way*along).magnitude+.05f*along;
                    if(was && v.Site==before.site && candidate==before.key) off-=Keep;
                    if(off>=nearest) continue;
                    nearest=off;
                    through=Crosses(candidate,origin,way,hit?solid.distance:Reach);
                    best=v.Site;
                    face=candidate;
                }
            }
            // A panel already there can be changed for another of its shape. An
            // open face in front of it that the eye looks through comes first.
            if(!through && !Kit && view!=null && moveSite==null && view.Site.Parts.TryGetValue(struck,out var there) && (there.Kind!=kind || HomeShape.Painted(kind) && there.Colour!=Colour) && HomeShape.Fits(kind,struck) &&
                there.Kind!=HomeKind.Steps && (HomeShape.Upright(kind)?kind!=HomeKind.Steps:HomeShape.Fabric(there.Kind) || kind==HomeKind.Deck))
            {
                site=view.Site;
                key=struck;
                flipped=there.Is(HomePart.Flipped);
                set=true;
                return;
            }
            if(best!=null)
            {
                if(best!=before.site || face!=before.key) flipped=Inward(best,face);
                site=best;
                key=face;
                set=true;
                return;
            }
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
                        if(Kit && !Fresh(v.Site,candidate)) continue;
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

        static bool Crosses(ushort face,Vector3 origin,Vector3 way,float limit)
        {
            var at=HomeShape.Centre(face);
            int axis=HomeShape.Slot(face)==HomeShape.Floor?1:HomeShape.Slot(face)==HomeShape.West?0:2;
            if(Abs(way[axis])<.001f) return false;
            float along=(at[axis]-origin[axis])/way[axis];
            var p=origin+way*along-at;
            if(along<=0 || along>=limit) return false;
            return axis==1?Abs(p.x)<1.5f && Abs(p.z)<1.5f:Abs(axis==0?p.z:p.x)<1.5f && p.y is >0 and <HomeShape.Clear;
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

        void Fit(Ray ray,bool hit,RaycastHit solid,bool option)
        {
            if(!hit || solid.distance>Reach) return;
            HomeSite home=null;
            Vector3 p=default, n=default;
            var facing=Quaternion.identity;
            bool ground=GroundBed.Terrain(solid.collider);
            if(!ground && Field.Struck(solid,out var struckView,out _,out var on)) { if(on!=0) return; home=struckView.Site; }
            else if(ground)
            {
                // The home that the shortest cable would reach.
                float shortest=95;
                foreach(var v in Field.Near)
                {
                    if(!v.Awake || !v.Root || !Field.MayBuild(game.FreightPeer,v.Site.Owner)) continue;
                    float d=v.Site.Lead(v.Root.InverseTransformPoint(solid.point),out _);
                    if(d<shortest) (shortest,home)=(d,v.Site);
                }
            }
            if(home==null || moveSite!=null && home!=moveSite) return;
            Field.Locate(home,out var at,out facing);
            p=Quaternion.Inverse(facing)*(solid.point-at);
            n=Quaternion.Inverse(facing)*solid.normal;
            var eye=Quaternion.Inverse(facing)*(ray.origin-at);
            var mount=ground?HomeMount.Ground:n.y>.7f?HomeMount.Floor:n.y<-.7f?HomeMount.Ceiling:HomeMount.Wall;
            bool heavy=Kind is HomeKind.Locker or HomeKind.AirUnit or HomeKind.Battery or HomeKind.Dock or HomeKind.Bunk or HomeKind.Table;
            if(HomeShape.Yard(Kind) && mount is HomeMount.Wall or HomeMount.Ceiling) return;
            if(heavy && mount is HomeMount.Wall or HomeMount.Ceiling || Kind is HomeKind.Panel or HomeKind.Shelf && mount!=HomeMount.Wall || Kind==HomeKind.Chair && mount is HomeMount.Wall or HomeMount.Ceiling)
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
            if(mount==HomeMount.Wall)
            {
                yaw=Atan2(n.x,n.z)*Rad2Deg;
                p-=n*Vector3.Dot(n,p);
                p=new Vector3(Snap(p.x),Snap(p.y),Snap(p.z));
                p+=n*Round(Vector3.Dot(n,Quaternion.Inverse(facing)*(solid.point-at))/HomeFitting.Step)*HomeFitting.Step;
                if(Kind==HomeKind.Shelf) p=Within(home,Kind,p,yaw,p+n*.3f,true);
            }
            else
            {
                yaw=option?yaw+turn:Round(yaw/90)*90+turn;
                if(mount==HomeMount.Floor)
                {
                    // Steps of a quarter metre never lead through a wall.
                    var middle=HomeShape.CellAt(p+Vector3.up*.2f,out var under)?HomeShape.Centre(under):p;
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
            var edit=new HomeEdit { Peer=game.FreightPeer, Kind=Kit?HomeKind.FieldFloor:Kind, Key=key, Revision=site.Revision, Site=site==draft?(byte)0:site.Id,
                State=State(Kit?HomeKind.FieldFloor:Kind) };
            if(site==draft) edit.Anchor=draft.Anchor;
            if(site.Parts.TryGetValue(key,out var there)) (edit.Found,edit.FoundState)=(there.Kind,there.State);
            if(HomeShape.Fitted(edit.Kind)) edit.Spot=spot;
            if(moveSite!=null)
            {
                edit.Action=HomeAction.Move;
                edit.From=moveKey;
                edit.Fitting=moveFitting;
            }
            else if(Kit)
            {
                edit.Action=HomeAction.Bundle;
                edit.Amount=door|wind<<2|(int)Math.Ceiling(game.Pack.Store.Spent(Tool.Kit)*100)<<4;
            }
            return edit;
        }

        byte State(HomeKind kind) => (byte)((flipped && HomeShape.Slot(key)!=HomeShape.Floor?HomePart.Flipped:0)|
            (HomeShape.Painted(kind) && moveSite==null?HomePart.Coat(Colour):0));

        void Judge()
        {
            Aimed=set && site!=null;
            if(!Aimed) { Why=HomeRefusal.None; Cost=0; return; }
            if(Kit) Sides();
            var state=(site,key,Kit?HomeKind.FieldFloor:Kind,site.Revision,flipped,site.Anchor,spot,door|wind<<2|Colour<<4);
            Cost=Kit || moveSite!=null?0:HomeShape.Kg(Kind)-(HomeShape.Fitted(Kind) || !site.Parts.TryGetValue(key,out var old)?0:HomeShape.Kg(old.Kind));
            Stock=Ledger.Within(game.FreightPeer,site,Field);
            if(!state.Equals(tested) || Time.time>asked)
            {
                tested=state;
                asked=Time.time+.3f;
                var edit=Edit();
                Why=HomeShape.Fitted(edit.Kind)?Ledger.TestFit(site,spot,edit.Peer,Field):
                    Kit?Ledger.TestBundle(site,edit,Field):Ledger.Test(site,edit,Field);
                if(Why==HomeRefusal.None && edit.Kind==HomeKind.Steps && !Walkable()) Why=HomeRefusal.Steep;
                if(Why==HomeRefusal.None && edit.Kind is HomeKind.Panel or HomeKind.PowerPost && moveSite==null && site.Has(edit.Kind)) Why=HomeRefusal.Single;
                if(Why==HomeRefusal.None && edit.Kind==HomeKind.Dock && moveSite==null && site.FreeSocket(2)<0) Why=HomeRefusal.Sockets;
                if(Why==HomeRefusal.None && Cost>Stock) Why=HomeRefusal.Stock;
            }
            if(site==draft) Survey();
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
            nowKW=Kind==HomeKind.Solar?HomeSources.Sun(sky,false,out _):HomeSources.Wind(sky,false,ref stopped,out _);
            meanKW=HomeSources.Forecast(Kind,at,BinarySystem.Time,seconds);
            // Others nearby take part of the wind.
            float room=Kind==HomeKind.Turbine?HomeSources.Room(site,spot.Position,moveFitting):1;
            nowKW*=room;
            meanKW*=room;
            Promise=(room<.75f?"Too close to another turbine.  ":"")+$"{nowKW:0.00} kW now.  {meanKW:0.00} kW average, next 12 h";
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

        void Press(Mouse mouse)
        {
            if(mouse==null || !mouse.leftButton.isPressed) return;
            bool fresh=mouse.leftButton.wasPressedThisFrame;
            if(!Aimed || Choosing) return;
            // Hold and walk for a run of the same part. Kits and moves are one at a time.
            if(!fresh && (Kit || moveSite!=null || HomeShape.Fitted(Kind) || Why!=HomeRefusal.None || Time.time<since+Every ||
                placedSite!=null && site!=placedSite && site==draft || site.Parts.ContainsKey(key))) return;
            if(Why!=HomeRefusal.None) { Refuse(Why); return; }
            var edit=Edit();
            since=Time.time;
            if(Send(edit)!=HomeRefusal.None) return;
            placedSite=site==draft?null:site;
            if(site==draft) { draft=null; site=null; set=false; Aimed=false; }
            SetDown();
            asked=0;
        }

        void Describe()
        {
            bool painted=!Kit && HomeShape.Painted(Kind);
            Card=Kit?$"Shelter kit    {game.Pack.Store.Holds(Tool.Kit)}":
                moveSite!=null?$"Move {HomeShape.Name(Kind).ToLowerInvariant()}":$"{HomeShape.Name(Kind)}    {HomeShape.Kg(Kind)} kg{(painted?"    "+HomeShape.Colour(Colour):"")}";
            string room=counted<25?"":around==0?"Room for no more decks":$"Room for {around} more deck{(around==1?"":"s")}";
            Note=!Aimed?Kit || HomeShape.Legged(Kind)?onDeck?"Aim past the edge of your deck":"Aim at open ground":HomeShape.Yard(Kind)?"Aim at the ground near your home":Kind==HomeKind.Shelf?"Aim at a wall of your home":
                    HomeShape.Fitted(Kind)?"Aim at a floor or a wall of your home":Kind==HomeKind.Roof?"Aim over the top of a wall":"Aim at the edge of a deck":
                Why==HomeRefusal.Far?$"Too far from the home. {site.Lead(spot.Position,out _):0} m, cable is {HomeShape.Reach:0} m":
                Why!=HomeRefusal.None?HomeLedger.Explain(Why):
                Promise.Length>0?Promise:
                Kind==HomeKind.Press && !Kit?$"Up to {HomePower.PressKW*HomePower.Pressing:0} kg of stock an hour from spare sun and wind":
                site==draft && draft!=null?(Ledger.Sites.Count>0?"Starts a new home.  ":"")+(Kit?"":room):
                joining?$"Joins {(site.Name.Length>0?site.Name:"your home")}.  Hold {(Application.platform==RuntimePlatform.OSXPlayer || Application.platform==RuntimePlatform.OSXEditor?"Option":"Alt")} to start a new one":
                site.Parts.TryGetValue(key,out var there) && there.Kind==Kind && painted?"Changes the colour":"";
            Keys=Kit?"Click unfold     Wheel turn     X fold up":moveSite!=null?"Click set down     Wheel turn     F leave it":
                $"Click place     Wheel turn     Q parts{(painted?"     R colour":"")}     C copy     F move     X take down";
            if(!Aimed) Stock=Ledger.Stock(game.FreightPeer);
        }

        // The cable it would lay to the home by itself.
        HomeCord lead;
        readonly List<Vector3> path=new();
        Vector3 laid;
        HomeSite laidSite;
        void Lay(bool shown)
        {
            if(!shown) { if(lead!=null) lead.Visible=false; return; }
            var v=Field.Of(site);
            if(v?.Root==null) return;
            if(lead!=null && (laidSite!=site || lead.Lost)) { lead.Dispose(); lead=null; }
            if(lead==null) { lead=new HomeCord("Yard cable preview",v.Root); laid=Vector3.down*999; laidSite=site; }
            lead.Visible=true;
            if((laid-spot.Position).sqrMagnitude<.01f) return;
            laid=spot.Position;
            Field.Lead(site,spot.Position,Kind,path);
            lead.Clear();
            lead.Add(path,.014f);
            lead.Present();
        }

        // Shown over the finished frame, at the place that the ledger will use.
        internal void Draw()
        {
            if(!Active || !Aimed || site==null || !InHand(game) || !HomeShape.Yard(Kind) || Kit) Lay(false);
            if(!Active || !Aimed || site==null || !InHand(game)) return;
            Field.Locate(site,out var at,out var facing);
            var frame=Matrix4x4.TRS(at,facing,Vector3.one);
            bool no=Why!=HomeRefusal.None;
            if(Kit)
            {
                foreach(var part in HomeLedger.Kit(key,door,wind)) Show(frame,part,no);
                return;
            }
            if(HomeShape.Fitted(Kind))
            {
                var pose=frame*Matrix4x4.TRS(spot.Position,HomeField.Turn(spot),Vector3.one*1.002f);
                Field.Preview(HomeParts.Of(Kind),pose,no);
                if(Kind==HomeKind.Solar) Field.Preview(Part.SolarFace,frame*HomeField.Face(spot.Position+Vector3.up*HomeField.Pivot,spot.Yaw*HomeFitting.Turn,35),no);
                if(Kind==HomeKind.Press) Field.Preview(Part.Ram,frame*Matrix4x4.TRS(spot.Position+spot.Rotation*new Vector3(.17f,.84f,0),spot.Rotation,Vector3.one),no);
                if(Kind==HomeKind.Turbine) Field.Preview(Part.Rotor,frame*Matrix4x4.TRS(spot.Position+Vector3.up*(HomeSources.Hub-1.25f),spot.Rotation,Vector3.one),no);
                Lay(spot.Mount==HomeMount.Ground && HomeShape.Yard(Kind) && !no);
                return;
            }
            Show(frame,new HomePart(key,Kind,flipped?HomePart.Flipped:(byte)0),no);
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
            Field.Preview(HomeParts.Of(part.Kind),pose,no);
            if(HomeShape.Doorway(part.Kind))
                foreach(int s in new[]{1,-1}) Field.Preview(part.Kind==HomeKind.Door?Part.Leaf:Part.FieldLeaf,pose*Matrix4x4.Scale(new Vector3(s,1,1)),no);
        }
    }
}
