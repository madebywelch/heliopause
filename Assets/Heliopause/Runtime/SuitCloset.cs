using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;
using Kind=Heliopause.HullFinish.Kind;

namespace Heliopause
{
    // A steel closet with a curtain of slats that rolls up into its head. Three suits
    // hang in it on a rail, a lamp comes on over them, and loose things lie on the
    // shelf behind. The same one stands in every ship and in homes.
    internal sealed class SuitCloset
    {
        internal const float Wide=1.42f, Deep=.70f, Tall=2.04f, Head=1.80f, Pitch=.0855f, Rail=1.735f, RailZ=.355f;
        const int Slats=20, Hangers=3;
        const float Reach=2.45f, Patience=2.2f, Seconds=.8f;
        readonly Expedition game;
        readonly Transform root, curtain;
        readonly Transform[] slats=new Transform[Slats];
        readonly Transform[] pegs=new Transform[Hangers];
        readonly Transform[] figures=new Transform[Hangers];
        readonly Outfit[] drawn=new Outfit[Hangers];
        readonly SuitSkin[] skins=new SuitSkin[Hangers];
        readonly Light lamp;
        readonly Bounds front;
        readonly float span;
        internal bool OpenRail => span>0;
        float open, seen=float.NegativeInfinity;
        int hung=-1;
        internal ItemStore Store { get; private set; }
        internal Transform Root => root;
        // In a home it is one of its fittings.
        internal HomeSite Site;
        internal ushort Fitting;

        // The pilot whose ship it stands in, or -1.
        internal int Ship=-1;

        internal SuitCloset(Expedition game,Transform parent,Vector3 at,float yaw,ItemStore store,bool solid=true,float span=0)
        {
            this.game=game;
            Store=store;
            this.span=span;
            root=new GameObject(OpenRail?"Suit rail":"Suit closet").transform;
            root.SetParent(parent,false);
            root.SetLocalPositionAndRotation(at,Quaternion.Euler(0,yaw,0));
            // The Swift has a rail running out from the wall at the foot of the bunk.
            // The end hooks carry the spares and the middle one takes the pilot's suit.
            front=OpenRail ? new Bounds(Vector3.down*.84f,new Vector3(span+.45f,1.76f,.61f)) :
                new Bounds(new Vector3(0,Tall*.5f,Deep*.5f),new Vector3(Wide,Tall,Deep));
            for(int i=0;i<Hangers;i++)
            {
                pegs[i]=new GameObject("Peg").transform;
                pegs[i].SetParent(root,false);
                pegs[i].SetLocalPositionAndRotation(OpenRail ? new Vector3((i-1)*span*.5f,0,0) : new Vector3((i-1)*.44f,Rail,RailZ),
                    Quaternion.Euler(0,OpenRail?90:-Quarter,0));
                var hook=Part("Hanger",pegs[i]);
                if(OpenRail) hook.localScale=new Vector3(1,1+HookDrop/HookNeck,1);
                pegs[i].gameObject.SetActive(OpenRail);
            }
            if(OpenRail) return;
            // In a home the shell of the home has a block for it.
            if(solid)
            {
                var body=root.gameObject.AddComponent<BoxCollider>();
                body.center=new Vector3(0,Tall*.5f,Deep*.5f);
                body.size=new Vector3(Wide,Tall,Deep);
            }
            Part("Frame",root);
            curtain=new GameObject("Curtain").transform;
            curtain.SetParent(root,false);
            curtain.localPosition=new Vector3(0,.09f,Deep-.036f);
            for(int i=0;i<Slats;i++)
            {
                slats[i]=Part("Slat",curtain);
                slats[i].localPosition=new Vector3(0,i*Pitch,0);
            }
            lamp=new GameObject("Closet lamp").AddComponent<Light>();
            lamp.transform.SetParent(root,false);
            lamp.transform.localPosition=new Vector3(0,Head-.03f,Deep-.13f);
            lamp.transform.localRotation=Quaternion.LookRotation(new Vector3(0,-1,-.28f));
            lamp.type=LightType.Spot;
            (lamp.range,lamp.spotAngle,lamp.innerSpotAngle)=(2.6f,150,60);
            lamp.color=new Color(1,.86f,.68f);
            lamp.shadows=LightShadows.None;
            lamp.enabled=false;
        }

        // The high open rail takes a longer hook, leaving the helmet clear underneath.
        const float Quarter=77, HookDrop=.235f, HookNeck=.325f;
        // How far each reaches ahead and behind on the rail. A back full of air needs the most.
        static (float ahead,float behind) Room(Outfit outfit) => outfit switch
        {
            Outfit.Cabin=>(.16f,.20f), Outfit.Field=>(.19f,.29f), Outfit.Cold=>(.23f,.40f), _=>(.08f,.08f)
        };

        // Shared out along the rail, so that nothing stands through a wall.
        void Arrange()
        {
            const float inside=Wide-.10f;
            float free=inside;
            for(int i=0;i<Hangers;i++) { var (a,b)=Room(Outfits.Worn(Store.Slots[i].Item)); free-=a+b; }
            float x=-inside/2;
            for(int i=0;i<Hangers;i++)
            {
                var (ahead,behind)=Room(Outfits.Worn(Store.Slots[i].Item));
                x+=(free>0?free/(Hangers+1):i>0?free/(Hangers-1):0)+ahead;
                pegs[i].localPosition=new Vector3(x,Rail,RailZ);
                x+=behind;
            }
        }

        Transform Part(string name,Transform parent)
        {
            var (mesh,coat)=game.Suits.Furniture(name);
            var part=new GameObject(name).transform;
            part.SetParent(parent,false);
            part.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            part.gameObject.AddComponent<MeshRenderer>().sharedMaterials=coat;
            return part;
        }

        // A fitting stands on the middle of its floor.
        internal void Stand(in HomeFitting f) => root.SetLocalPositionAndRotation(f.Position-f.Rotation*new Vector3(0,0,Deep*.5f),f.Rotation);

        internal void Follow(ItemStore store) { if(Store!=store) { Store=store; hung=-1; } }

        // The hanger that this look falls on.
        internal bool Aimed(Ray ray,out float distance,out int hanger)
        {
            hanger=0;
            distance=0;
            if(!root || !root.gameObject.activeInHierarchy) return false;
            var local=new Ray(root.InverseTransformPoint(ray.origin),root.InverseTransformDirection(ray.direction));
            if(!front.IntersectRay(local,out distance) || distance>Reach) return false;
            // Only from the front, and only when nothing stands before it.
            var at=local.GetPoint(distance);
            if(!OpenRail && at.z<Deep-.02f || Physics.Raycast(ray,distance-.03f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) return false;
            // Where the look meets the row of suits behind the opening.
            var way=local.direction;
            if(OpenRail)
            {
                // Either side of the clothes is reachable, unlike the back of a closet.
                if(Abs(way.z)>.2f) at-=way*(at.z/way.z);
            }
            else if(way.z<-.2f) at+=way*((RailZ-at.z)/way.z);
            float near=float.PositiveInfinity;
            for(int i=0;i<Hangers;i++) if(Abs(pegs[i].localPosition.x-at.x) is var off && off<near) (near,hanger)=(off,i);
            seen=Time.time;
            return true;
        }


        internal void Open(Expedition game)
        {
            if(Site!=null) game.OpenLocker(Site,Fitting);
            else game.Pack.Unhang(game,Store);
        }

        internal void Tick(float dt)
        {
            if(OpenRail)
            {
                if(hung!=Store.Revision) Hang();
                return;
            }
            bool near=root.gameObject.activeInHierarchy && (game.transform.position-root.TransformPoint(0,0,Deep)).sqrMagnitude<9;
            bool wants=near && (Time.time-seen<Patience || game.Dressing);
            float was=open;
            open=MoveTowards(open,wants?1:0,dt/Seconds);
            if(open!=was)
            {
                if(was==0 || was==1) game.Home.Lockers(was==0,root.TransformPoint(0,1,Deep));
                Roll();
            }
            bool inside=open>0;
            if(lamp.enabled!=inside) lamp.enabled=inside;
            lamp.intensity=4.6f*SmoothStep(0,1,open);
            if(inside && (hung!=Store.Revision || was==0)) Hang();
            for(int i=0;i<Hangers;i++) if(pegs[i].gameObject.activeSelf!=inside) pegs[i].gameObject.SetActive(inside);
        }

        // The lowest slat goes all the way, and each one that reaches the drum is wound up.
        void Roll()
        {
            float up=SmoothStep(0,1,open)*(Head-.09f);
            for(int i=0;i<Slats;i++)
            {
                float y=i*Pitch+up;
                bool shown=y<Head-.06f;
                if(slats[i].gameObject.activeSelf!=shown) slats[i].gameObject.SetActive(shown);
                if(shown) slats[i].localPosition=new Vector3(0,y,0);
            }
        }

        internal void Hang()
        {
            hung=Store.Revision;
            if(!OpenRail) Arrange();
            for(int i=0;i<Hangers;i++)
            {
                var outfit=Outfits.Worn(Store.Slots[i].Item);
                if(outfit==Outfit.None) { if(figures[i]) figures[i].gameObject.SetActive(false); drawn[i]=outfit; continue; }
                if(!figures[i])
                {
                    var f=figures[i]=Object.Instantiate(game.suit,pegs[i],false);
                    f.name="Hanging suit";
                    // It hangs by the shoulders, with the boots a hand above the tray.
                    f.localPosition=new Vector3(0,.115f-Rail-(OpenRail?HookDrop:0),0);
                    f.localRotation=Quaternion.Euler(0,180,0);
                    // Whatever pose it was copied in, the helmet sits on the neck.
                    var spine=f.Find("Spine");
                    var dome=f.Find("SuitHelmet");
                    if(dome.TryGetComponent<BubbleHelmet>(out var glass)) glass.OnOpenRail=OpenRail;
                    var seat=(spine.InverseTransformPoint(dome.position),Quaternion.Inverse(spine.rotation)*dome.rotation);
                    spine.localPosition=new Vector3(0,.875f,0);
                    spine.rotation=pegs[i].rotation;
                    dome.SetPositionAndRotation(spine.TransformPoint(seat.Item1),spine.rotation*seat.Item2);
                    // Nobody fills out the shoulders. With them the thick one stood through the curtain.
                    f.localScale=Vector3.Scale(game.suit.localScale,new(.88f,1,OpenRail?.88f:1));
                    foreach(var hand in new[]{"Left","Right"}) Drop(f,hand,hand=="Left"?-1:1);
                    foreach(var part in f.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        part.enabled=true;
                        part.forceRenderingOff=false;
                        part.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.On;
                    }
                    f.gameObject.SetActive(true);
                    skins[i]=new SuitSkin(f);
                }
                figures[i].gameObject.SetActive(true);
                if(drawn[i]==outfit) continue;
                drawn[i]=outfit;
                game.Suits.Dress(figures[i],outfit);
                game.Suits.Empty(figures[i]);
                // A helmet stays on its ring with the glass shut, a hood rolled up.
                skins[i].Show(default,0,false,outfit==Outfit.Cabin?0:1);
                game.Suits.Empty(figures[i]);
            }
        }

        // Nobody is in it. The arms fall straight down, close to the body.
        void Drop(Transform figure,string hand,int side)
        {
            var chest=figure.parent.rotation;
            var arm=figure.Find("Spine/"+hand+"Arm pivot");
            var elbow=arm.Find(hand+"Forearm pivot");
            arm.rotation=chest*Quaternion.Euler(3,0,-side*11);
            elbow.localRotation=Quaternion.Euler(33,0,side*4);
            elbow.localScale=Vector3.one;
            var wrist=elbow.Find(hand+"Glove pivot");
            wrist.localRotation=Quaternion.identity;
            var sleeve=elbow.Find(hand+" sleeve axis");
            if(sleeve) sleeve.localScale=Vector3.one;
            Glove.Hand.Clear(wrist);
            var leg=figure.Find(hand+"Leg pivot");
            leg.rotation=chest;
            var knee=leg.Find(hand+"Shin pivot");
            knee.rotation=chest*Quaternion.Euler(2,0,0);
            knee.Find(hand+"Boot pivot").rotation=chest*Quaternion.Euler(12,side*4,0);
        }

        internal void Dispose()
        {
            if(root) Object.Destroy(root.gameObject);
        }
    }

    // Every closet that stands near the player: one in his ship, and those of homes.
    internal sealed class SuitClosets
    {
        readonly List<SuitCloset> all=new();
        SuitCloset own, friend;
        internal bool OpenRail => own?.OpenRail==true;
        float look;

        // Metres in the frame of the ship, at the back of the closet on its floor.
        internal static (Vector3 at,float yaw)? Berth(ShipType ship) =>
            ship==ShipType.Dray ? (new Vector3(-1.46f,.003f,4.722f),0) :
            // In the driller's lock, where one comes in and goes out.
            ship==ShipType.Turnstone ? (new Vector3(1.125f,.003f,6.655f),180) :
            // Heron's lock is only as wide as the passage. Reach the rail through the store door.
            ship==ShipType.Heron ? (new Vector3(1.41f,2.456f,8.18f),-90) :
            ship==ShipType.Kestrel || ship==ShipType.Sounder ? (new Vector3(3.318f,.021f,-2.172f),-90) : null;

        static SuitCloset Install(Expedition game,ShipType ship,ItemStore store)
        {
            if(Berth(ship) is var (at,yaw)) return new SuitCloset(game,game.weather.transform,at,yaw,store);
            if(ship?.Plan==null || ShipPlan.Load(ship.Plan).suits?.pegs is not { Length:2 } tips) return null;
            var along=tips[1]-tips[0];
            return new SuitCloset(game,game.weather.transform,(tips[0]+tips[1])*.5f,
                Vector3.SignedAngle(Vector3.right,along,Vector3.up),store,span:along.magnitude);
        }

        internal void Install(Expedition game)
        {
            if(game.suit && (own=Install(game,game.Hull,game.Closet))!=null) all.Add(own);
        }

        // Three dead lockers over a bench stood where the closet of the cutters stands now,
        // and in the driller a bench.
        internal static void MakeRoom(KestrelModel model)
        {
            var nook=new Bounds();
            if(model.Type==ShipType.Kestrel || model.Type==ShipType.Sounder) nook.SetMinMax(new(2.578f,.021f,-2.888f),new(3.592f,2.078f,-1.458f));
            else if(model.Type==ShipType.Turnstone) nook.SetMinMax(new(.62f,-.005f,6.12f),new(2.28f,.50f,6.64f));
            else if(model.Type==ShipType.Heron)
            {
                // Both cupboards and their top are separate meshes. Only the plinth shares
                // its finish with the door frame and the lamp.
                foreach(var old in model.Withdraw(p=>p.Path=="Heron/Store" && p.Material is "Heron cabin cupboards / Enamel" or "Heron cabin wood / Ash"))
                    old.Transform.gameObject.SetActive(false);
                nook.SetMinMax(new(.55f,2.449f,8.64f),new(1.60f,2.52f,8.97f));
            }
            else return;
            foreach(var part in model.Parts)
            {
                if(model.Type==ShipType.Heron && (part.Path!="Heron/Store" || part.Material!="Heron cabin frames / Enamel")) continue;
                if(!part.Bounds.Intersects(nook) || !part.Mesh.isReadable) continue;
                var points=part.Mesh.vertices;
                var inside=System.Array.ConvertAll(points,nook.Contains);
                for(int s=0;s<part.Mesh.subMeshCount;s++)
                {
                    var faces=part.Mesh.GetTriangles(s);
                    int n=0;
                    for(int i=0;i<faces.Length;i+=3)
                    {
                        if(inside[faces[i]] && inside[faces[i+1]] && inside[faces[i+2]]) continue;
                        (faces[n],faces[n+1],faces[n+2])=(faces[i],faces[i+1],faces[i+2]);
                        n+=3;
                    }
                    if(n<faces.Length) part.Mesh.SetTriangles(faces,0,n,s,false);
                }
            }
            // Nothing may be asked to stop the rain with a skin that has no face left. The
            // joinery of the cutters still looks for its doors by name.
            if(model.Type.Plan!=null) foreach(var gone in model.Withdraw(part=>part.Bounds.Intersects(nook) && Faces(part.Mesh)==0)) gone.Transform.gameObject.SetActive(false);

            static long Faces(Mesh mesh)
            {
                long n=0;
                for(int s=0;s<mesh.subMeshCount;s++) n+=mesh.GetIndexCount(s);
                return n;
            }
        }

        // The one on the deck of a friend, and those of the homes around.
        internal void Follow(Expedition game,float dt)
        {
            if(game.Suits==null) return;
            int host=game.Crew?.Visiting==true?game.Crew.Me.Aboard:-1;
            if(own!=null && own.Root.gameObject.activeSelf!=(host<0)) own.Root.gameObject.SetActive(host<0);
            if((friend?.Ship??-1)!=host)
            {
                if(friend!=null) { Remove(friend); friend=null; }
                var store=host<0?null:game.Crew.Get<CrewClosets>()?.Of(host);
                if(store!=null && (friend=Install(game,game.ObservedHull,store))!=null)
                {
                    friend.Ship=host;
                    all.Add(friend);
                }
            }
            look-=dt;
            if(look>0) return;
            look=.4f;
            for(int i=all.Count-1;i>=0;i--)
            {
                var closet=all[i];
                if(closet.Site==null) continue;
                if(!closet.Root || !closet.Site.Fittings.TryGetValue(closet.Fitting,out var f) || f.Kind!=HomeKind.Closet || !closet.Site.Lockers.TryGetValue(closet.Fitting,out var store)) { Remove(closet); continue; }
                closet.Stand(f);
                closet.Follow(store);
            }
            foreach(var view in game.Home.Near)
            {
                if(!view.Awake || !view.Root) continue;
                foreach(var f in view.Site.Fittings.Values)
                    if(f.Kind==HomeKind.Closet && view.Site.Lockers.TryGetValue(f.Id,out var store) && !all.Exists(c=>c.Site==view.Site && c.Fitting==f.Id))
                    {
                        var closet=new SuitCloset(game,view.Root,default,0,store,false){Site=view.Site,Fitting=f.Id};
                        closet.Stand(f);
                        all.Add(closet);
                    }
            }
        }

        internal SuitCloset Aim(Expedition game,Ray ray,out int hanger)
        {
            SuitCloset best=null;
            hanger=0;
            float near=float.PositiveInfinity;
            foreach(var closet in all)
            {
                if(!closet.Aimed(ray,out float d,out int at) || d>=near) continue;
                (best,near,hanger)=(closet,d,at);
            }
            return best;
        }

        // A home can go with its closets in it. Follow clears those away at its next look.
        internal void Tick(float dt) { foreach(var closet in all) if(closet.Root) closet.Tick(dt); }
        internal void Hung() { foreach(var closet in all) if(closet.Root) closet.Hang(); }
        internal void Add(SuitCloset closet) => all.Add(closet);
        internal void Remove(SuitCloset closet) { if(all.Remove(closet)) closet.Dispose(); }
    }
}
