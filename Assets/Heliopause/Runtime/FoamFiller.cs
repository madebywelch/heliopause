using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;
using static Heliopause.FreightCase;
using Object=UnityEngine.Object;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // Where the socket of a ship sits: on the drawn face of a wall, looking into the room.
    internal static class FoamPlaces
    {
        internal static bool Of(ShipType ship,out Pose pose)
        {
            pose=ship?.Foam??default;
            return ship?.Foam!=null;
        }
    }

    // Foam for the can. A clear tube on the wall shows how much there is, a pipe
    // leads from it to the port, and the can hangs in the port while it fills.
    internal sealed class FoamFiller : IDisposable
    {
        // Counted in cans.
        internal const float Full=10;
        // Seconds for one whole can, and for the store of a ship that stands at a home or port.
        const float Pour=7, Restock=60, Reach=1.75f, Hold=2.1f;
        // Without the gun in hand one is mostly just passing by.
        const float Near=1.3f;

        internal float Reserve=Full;
        // Seconds spent, just like the inventory. -1 means an empty bracket.
        internal double Gun;
        internal readonly HashSet<int> Guns=new();
        internal bool HasGun => game.ObservedHull?.Foam!=null &&
            (Guest ? Guns.Contains(game.Crew.Me.Aboard) : Gun>=0);
        internal bool AtHolder { get; private set; }
        internal bool Waiting => pending>=0;
        int pending=-1, reserved=-1;
        bool returning;
        // What the ships of friends have, by their pilots, and what was taken there.
        internal readonly Dictionary<int,float> Others=new();
        float drawn;
        internal float Drawn() { float cans=drawn; drawn=0; return cans; }
        bool Guest => game.Crew?.Visiting==true;
        // In the ship around the pilot, his own or that of a friend.
        float Stock => !Guest ? Reserve : Others.TryGetValue(game.Crew.Me.Aboard,out float cans) ? cans : Full;
        // From 0, in the hand, to 1, seated in the port.
        internal float Held { get; private set; }
        internal string Prompt { get; private set; }

        readonly Expedition game;
        Socket ship, home;
        Socket aimed, used;
        bool clicked, fillingCan;
        // A refill on its way into the glass, from 0 to 1.
        float push=1;
        const float Press=1.5f;
        bool Refills => game.Pack.Held!=Tool.Foam && aimed==ship && game.Crew?.Visiting!=true && push>=1 && game.Pack.Store.Holds(Tool.FoamCharge)>0;
        float dip;
        AudioSource voice;

        internal FoamFiller(Expedition game) => this.game=game;

        // Another charge from the printer, in cans. Returns what found room.
        internal float Add(float cans)
        {
            float took=Clamp(cans,0,Full-Reserve);
            Reserve+=took;
            return took;
        }
        internal float Room => Full-Reserve;

        // -------------------------------------------------------------- places

        void Place()
        {
            var type=game.ObservedHull;
            bool shown=game.Model && FoamPlaces.Of(type,out _);
            if(ship!=null && (!shown || ship.Of!=type || !ship.Root)) { ship.Dispose(); ship=null; }
            if(shown && ship==null)
            {
                FoamPlaces.Of(type,out var pose);
                ship=new Socket(game.Model.transform,pose) { Of=type };
            }
            HomeField.View near=null;
            HomeFitting unit=default;
            float best=14*14;
            foreach(var view in game.Home.Near)
            {
                if(!view.Awake || !view.Root || view.Distance>70) break;
                foreach(var f in view.Site.Fittings.Values)
                {
                    if(f.Kind!=HomeKind.AirUnit) continue;
                    float far=(view.Root.TransformPoint(f.Position)-game.eyes.transform.position).sqrMagnitude;
                    if(far>=best) continue;
                    best=far;
                    near=view;
                    unit=f;
                }
            }
            if(home!=null && (near==null || home.Unit!=unit.Id || home.Root==null || home.Root.parent!=near.Root)) { home.Dispose(); home=null; }
            if(near!=null && home==null) home=new Socket(near.Root,Beside(near,unit)) { Unit=unit.Id, Grid=near.Site.Power };
        }

        // Power follows the observed ship while visiting another pilot.
        bool Powered(Socket socket) => socket==ship ? game.Power.Live :
            socket.Grid is { Dark:false } grid && grid.Now.Air>0;

        // On a side of the air unit that nothing stands against.
        static Pose Beside(HomeField.View view,in HomeFitting unit)
        {
            Pose On(float side,in HomeFitting f) => new(f.Position+f.Rotation*new Vector3(side*.345f,.72f,-.02f),f.Rotation*Quaternion.LookRotation(new Vector3(side,0,0)));
            var right=On(1,unit);
            var at=view.Root.TransformPoint(right.position+right.rotation*new Vector3(0,.1f,.45f));
            return Physics.CheckSphere(at,.3f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ? On(-1,unit) : right;
        }

        // ---------------------------------------------------------------- hands

        int FreeBelt()
        {
            var store=game.Pack.Store;
            for(int i=0;i<Inventory.BeltSize;i++)
                if(store.Slots[i].Empty && store.Takes(i,Tool.Foam)) return i;
            return -1;
        }

        // A nonnegative slot is the belt slot we can exchange right now.
        string HolderPrompt(out int slot)
        {
            slot=-1;
            var pack=game.Pack;
            if(Waiting || pack.Store.Reserved>=0) return "Waiting for item transfer";
            if(Held>0) return "Release the foam socket first";
            bool hang=pack.Held==Tool.Foam;
            if(hang==HasGun) return hang ? "Foam gun in holder" : "Holder empty";
            if(!pack.CanDraw(game)) return "Free your hands first";
            if(hang)
            {
                slot=game.Foam.Slot();
                return slot<0 ? "Equip the foam gun first" : "E   Hang foam gun";
            }
            slot=FreeBelt();
            return slot<0 ? "Free a belt slot" : TakeGunPrompt;
        }

        internal void UseHolder()
        {
            if(!AtHolder) return;
            HolderPrompt(out int slot);
            if(slot<0) return;
            var pack=game.Pack;
            bool hang=pack.Held==Tool.Foam;
            double offer=hang ? pack.Store.Slots[slot].Charge : -1;
            if(Guest)
            {
                pending=game.Crew.Me.Aboard;
                returning=hang;
                reserved=pack.Store.Reserved=slot;
                game.Foam.Wire.RequestGun(pending,offer);
                return;
            }
            if(Exchange(offer,out double received)) Finish(slot,received);
        }

        // Only the owner moves a gun across this boundary, even for a visiting pilot.
        internal bool Exchange(double offer,out double received)
        {
            received=Gun;
            if((Gun>=0)==(offer>=0)) return false;
            Gun=offer;
            game.Foam.Wire?.PublishGun();
            return true;
        }

        internal void LeaveCrew()
        {
            Guns.Clear();
            if(Waiting) Reply(pending,false,0);
        }

        internal void Reply(int owner,bool accepted,double received)
        {
            if(owner!=pending || accepted && returning!=(received<0)) return;
            pending=-1;
            game.Pack.Store.Reserved=-1;
            if(accepted) Finish(reserved,received);
            reserved=-1;
        }

        void Finish(int slot,double received)
        {
            var pack=game.Pack;
            if(received<0)
            {
                pack.Store.Slots[slot]=default;
                pack.Stow();
                game.SwitchSound(true);
            }
            else
            {
                var item=ItemStack.Of(Tool.Foam);
                item.Charge=received;
                pack.Store.Slots[slot]=item;
                if(pack.CanDraw(game)) pack.Use(game,slot);
            }
            pack.Store.Revision++;
        }

        internal string CanHint()
        {
            var pack=game.Pack;
            if(pack.Held==Tool.Foam) return game.Foam.Level>0 ? "Hold left click over the hole" : "Hold E at the foam socket to refill";
            int slot=-1;
            for(int i=0;i<Inventory.SlotCount;i++)
            {
                if(pack[i]!=Tool.Foam) continue;
                if(slot<0) slot=i;
                if(pack.Store.Slots[i].Charge<Items.Can) { slot=i; break; }
            }
            if(slot>=Inventory.BeltSize) return "Tab   Move foam to your belt";
            if(slot>=0) return pack.Store.Slots[slot].Charge>=Items.Can ? $"Equip empty can in slot {slot+1}" : $"Equip Sealing foam in slot {slot+1}";
            if(HasGun) return "Take the foam gun from its holder aboard";
            if(game.Stores.Holds(Tool.Foam)>0) return "Get Sealing foam from your ship stores";
            if(game.Hull!=ShipType.Swift && game.Closet.Holds(Tool.Foam)>0) return "F at your suit closet for foam";
            if(!MakerPlaces.Of(game.ObservedHull,out _)) return "Use a ship printer for Sealing foam";
            var printer=game.Goods.State;
            int row=Print.Row(Tool.Foam);
            if(printer.Recipe==row)
            {
                if(!printer.Finished) return "Sealing foam is in the printer";
                return pack.Store.Room(Tool.Foam)<0 ? "Free a slot for foam in the printer" : "E   Take Sealing foam at the printer";
            }
            return game.Goods.Knows(Print.Table[row-1]) ? "Print Sealing foam on board" : "Find iron or graphite to make foam";
        }

        string TakeGunPrompt => Guest ? "E   Take foam gun to check level" : "E   Take foam gun";

        internal bool Aim(Ray ray)
        {
            aimed=null;
            bool can=game.Pack.Held==Tool.Foam;
            float reach=can ? Reach : Near;
            AtHolder=(can || HasGun) && ship!=null && ship.Root && ship.HolderHit(ray,reach,HasGun);
            if(AtHolder)
            {
                Prompt=HolderPrompt(out _);
                return true;
            }
            Prompt=null;
            foreach(var socket in new Pair(ship,home))
            {
                if(socket==null || !socket.Root || !socket.Meets(ray,reach,can)) continue;
                aimed=socket;
                // The gun hangs beside the socket, so E takes it from here too.
                if(socket==ship && !can && HasGun && !(Refills && Room>=.95f))
                {
                    AtHolder=true;
                    Prompt=HolderPrompt(out _);
                    return true;
                }
                float left=socket==home ? Full : Stock;
                if(Refills) Prompt=Room>=.95f ? "E   Press a refill into the ship's foam" : $"The ship is full of foam     {CanHint()}";
                else if(!Powered(socket)) Prompt="Foam socket   No power";
                else if(!can) Prompt=left>=.05f ? $"Foam for {Max(1,RoundToInt(left))} cans     {CanHint()}" : "No foam left. It fills at a home or a port";
                else Prompt=game.Foam.Level>.995f ? "Can is full" : left<.01f ? "No foam left. It fills at a home or a port" :
                    Held>0 ? "Let go when it is enough" : "Hold E   Fill the can";
                return true;
            }
            return false;
        }

        internal void Tick(Hands k,int slot,float dt)
        {
            Place();
            bool filling=!Guest && game.Power.Live && Gun>0 && Reserve>0;
            if(filling)
            {
                double part=Math.Min(Gun,Math.Min(dt/Pour,Reserve)*Items.Can);
                Gun-=part;
                Reserve=Max(0,Reserve-(float)(part/Items.Can));
            }
            // For now a ship finds foam wherever it finds supplies.
            if(!Guest && game.Power.Live && Reserve<Full && AtBase) Reserve=Min(Full,Reserve+dt*Full/Restock);
            dip=MoveTowards(dip,0,dt*.004f);
            if(game.AtFoamSocket && aimed!=null && Refills && Room>=.95f && k?.Down(Act.Use)==true && !game.Pack.Open && !game.Paused && game.Pack.Store.Take(Tool.FoamCharge))
            {
                push=0;
                game.SwitchSound(true);
            }
            if(push<1)
            {
                float was=push;
                push=Min(1,push+dt/Press);
                // The puck melts into the store as it goes down.
                Add(Max(0,push-.3f)/.7f-Max(0,was-.3f)/.7f);
                if(push>=1) game.SwitchSound(false);
            }
            bool held=!Waiting && slot>=0 && k?.Held(Act.Use)==true && !game.Pack.Open && !game.Paused && !game.Walk.Floating && game.Seat==Expedition.Station.Walking && !game.Exterior;
            if(used!=null && (!used.Root || (used.Port-game.eyes.transform.position).sqrMagnitude>Hold*Hold)) held=false;
            // A tap puts it in and takes it out again. Once it hangs there it may look elsewhere.
            if(!held) fillingCan=false;
            else if(k.Down(Act.Use))
            {
                fillingCan=game.AtFoamSocket && aimed!=null && Powered(aimed) &&
                    (used==null || used==aimed) && game.Foam.Level<.995f;
                if(fillingCan) used=aimed;
            }
            if(used!=null && !used.Root) { used=null; Held=0; fillingCan=false; }
            Held=used==null ? 0 : MoveTowards(Held,fillingCan?1:0,dt*(fillingCan?3.2f:4));
            if(Held>=1 && !clicked) { clicked=true; game.SwitchSound(true); }
            else if(Held<1 && clicked) { clicked=false; game.SwitchSound(false); }
            bool pouring=false;
            if(Held>=1 && Powered(used))
            {
                ref var can=ref game.Pack.Store.Slots[slot];
                bool own=used==ship;
                float pour=Min(dt/Pour,(float)(can.Charge/Items.Can));
                if(own) pour=Min(pour,Stock);
                if(pour>0)
                {
                    can.Charge=Math.Max(0,can.Charge-pour*Items.Can);
                    if(!own) dip=Min(.4f,dip+pour/Full);
                    else if(!Guest) Reserve=Max(0,Reserve-pour);
                    else { Others[game.Crew.Me.Aboard]=Max(0,Stock-pour); drawn+=pour; }
                    pouring=true;
                }
            }
            if(Held<=0) used=null;
            var eye=game.eyes.transform.position;
            // CrewFoam sends guests only whether the holder is occupied.
            ship?.Hang(HasGun,Guest ? null : Clamp01((float)(1-Gun/Items.Can)),game.Tools);
            ship?.Show(eye,Stock/Full,Powered(ship),filling || pouring && used==ship,Stock<.01f,dt);
            ship?.Puck(push,game.Tools);
            home?.Show(eye,1-dip,Powered(home),pouring && used==home,false,dt);
            Hear(home?.Rate>0 ? home : ship);
        }

        bool AtBase
        {
            get
            {
                if(!game.FreightLanded) return false;
                if(FreightDepot.Attending(game)) return true;
                foreach(var view in game.Home.Near)
                {
                    if(!view.Root || view.Root.position.sqrMagnitude>=80*80) continue;
                    var grid=view.Site.Power;
                    if(!grid.Dark && (grid.Now.Air>0 || grid.Now.Lights>0 || grid.Stored>0 || grid.Now.Sun+grid.Now.Wind+grid.Now.Ship>0)) return true;
                }
                return false;
            }
        }

        // Where the can hangs, and how far it is on its way there.
        internal bool Dock(out Pose pose,out float held)
        {
            pose=default;
            held=SmoothStep(0,1,Min(1,Held*1.02f));
            if(used==null || !used.Root || Held<=0) return false;
            pose=used.Can;
            // It trembles as the foam runs in.
            float rise=used.Rate;
            if(rise>0) pose.position+=used.Root.right*(.0007f*rise*Sin(Time.time*71))+used.Root.up*(.0005f*rise*Sin(Time.time*57));
            // It comes from in front and is pushed home over the last bit.
            pose.position-=pose.rotation*Vector3.forward*(.09f*(1-SmoothStep(.55f,1,Held)));
            return true;
        }

        void Hear(Socket source)
        {
            float rise=source?.Rate??0;
            if(!voice)
            {
                if(rise<=0) return;
                voice=new GameObject("Foam filler").AddComponent<AudioSource>();
                voice.playOnAwake=false;
                voice.loop=true;
                voice.spatialBlend=1;
                voice.minDistance=.5f;
                voice.maxDistance=12;
                voice.dopplerLevel=0;
                float low=0, slow=0;
                voice.clip=CrashPlume.Synthesize("Foam filler",3,(white,t)=>
                {
                    // Thick foam in a pipe: a soft rush and bubbles that go by.
                    low+=.10f*(white-low);
                    slow+=.0011f*(white-slow);
                    return 1.3f*low*(.6f+.4f*Sin(2*PI*7*t+7*Sin(2*PI*1.3f*t)))*Clamp01(.6f+14*slow);
                });
            }
            voice.volume=.13f*rise*game.Settings.cues;
            // The note climbs as the can fills up.
            voice.pitch=.8f+.45f*game.Foam.Level;
            if(source!=null) voice.transform.position=source.Port;
            if(rise>0 && !voice.isPlaying) voice.Play();
            else if(rise<=0 && voice.isPlaying) voice.Stop();
        }

        public void Dispose()
        {
            ship?.Dispose();
            home?.Dispose();
            ship=home=null;
            if(voice) { Object.Destroy(voice.clip); Object.Destroy(voice.gameObject); }
            Socket.End();
        }

        // Two things without a list for each frame.
        readonly struct Pair
        {
            readonly Socket a, b;
            internal Pair(Socket a,Socket b) { this.a=a; this.b=b; }
            public Walker GetEnumerator() => new(a,b);
            internal struct Walker
            {
                readonly Socket a, b;
                int at;
                internal Walker(Socket a,Socket b) { this.a=a; this.b=b; at=-1; }
                public bool MoveNext() => ++at<2;
                public readonly Socket Current => at==0?a:b;
            }
        }

        // ---------------------------------------------------------------- model

        sealed class Socket : IDisposable
        {
            const float Low=-.150f, High=.150f, Wide=.0200f;
            // Millimetres, seen from the room, with the front along -Z.
            static readonly Vector3 PortAt=new(-58,52,-26), Tube=new(100,4,-50);
            static readonly Vector3[] Way={ new(100,-168,-50), new(100,-190,-50), new(28,-190,-50), new(28,52,-50), new(-34,52,-50) };
            static Stamp bracket=default, plate=default, ring=default, bar=default, charge=default;
            static Mesh glass, pipe;
            static Material clear,busy;
            static MaterialPropertyBlock look;

            internal readonly Transform Root;
            internal ShipType Of;
            internal ushort Unit;
            internal HomePower Grid;
            internal float Rate { get; private set; }
            readonly Mesh column, flow;
            readonly MeshRenderer mouth, sign, foam, stream;
            readonly BoxCollider pad;
            readonly List<Vector3> v=new(), n=new();
            readonly List<int> t=new();
            Material lamp,tone;
            float drawn=-1, run;

            internal Socket(Transform parent,Pose pose)
            {
                if(!plate.Mesh) Cast();
                Root=plate.Instance(parent);
                Root.name="Foam socket";
                Root.SetLocalPositionAndRotation(pose.position,pose.rotation*Quaternion.Euler(0,180,0));
                mouth=ring.Instance(Root).GetComponent<MeshRenderer>();
                sign=bar.Instance(Root).GetComponent<MeshRenderer>();
                MeshRenderer Part(string name,Mesh mesh,Material paint)
                {
                    var part=new GameObject(name);
                    part.transform.SetParent(Root,false);
                    part.AddComponent<MeshFilter>().sharedMesh=mesh;
                    var r=part.AddComponent<MeshRenderer>();
                    r.sharedMaterial=paint;
                    r.lightProbeUsage=LightProbeUsage.Off;
                    r.shadowCastingMode=ShadowCastingMode.Off;
                    return r;
                }
                column=new Mesh { name="Foam in store" };
                flow=new Mesh { name="Foam in the pipe" };
                column.MarkDynamic();
                flow.MarkDynamic();
                foam=Part("Foam in store",column,FoamYard.Material);
                stream=Part("Foam in the pipe",flow,FoamYard.Material);
                Part("Sight glass",glass,clear);
                Part("Clear pipe",pipe,clear);
                pad=Root.gameObject.AddComponent<BoxCollider>();
                (pad.center,pad.size)=(new Vector3(.018f,0,-.005f),new Vector3(.32f,.44f,.05f));
                Stream(0);
            }

            // A second coupling leaves the original port free for a carried can.
            static readonly Vector3 Grip=new(-.212f,-.132f,-.192f);
            // Dray has only 38 cm between the suit closet and the door rail.
            Vector3 Offset => Of==ShipType.Dray ? new Vector3(.212f,.434f,0) : Vector3.zero;
            Transform gun;
            Action<float?> sight;
            internal void Hang(bool present,float? level,HeldTools tools)
            {
                if(!gun)
                {
                    bracket.Instance(Root).localPosition=Offset;
                    gun=tools.Remote(Tool.Foam,Root);
                    gun.localPosition=Grip+Offset;
                    sight=tools.FoamWindow(gun);
                }
                if(gun.gameObject.activeSelf!=present) gun.gameObject.SetActive(present);
                if(present) sight(level);
            }

            internal bool HolderHit(Ray ray,float reach,bool full)
            {
                var local=new Ray(Root.InverseTransformPoint(ray.origin)-Offset,Root.InverseTransformDirection(ray.direction));
                if(local.origin.z>-.05f || local.direction.z<=.05f) return false;
                var box=new Bounds(new(-.212f,0,-.106f),new(.144f,.42f,.212f));
                if(full) box.Encapsulate(new Bounds(Grip+Vector3.up*.055f,new(.12f,.30f,.13f)));
                return box.IntersectRay(local,out float distance) && distance<=reach &&
                    (!Physics.Raycast(ray,out var hit,distance,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) || hit.collider==pad);
            }

            internal Vector3 Port => Root.TransformPoint(PortAt*.001f);
            // The nozzle of the can sits 184 mm over its grip and reaches 175 mm ahead.
            internal Pose Can => new(Root.TransformPoint(PortAt*.001f+new Vector3(0,-.184f,-.166f)),Root.rotation);

            // With the can anywhere on the plate, or on the can that hangs before it.
            // Without it only the port and the glass count, not the frame around them.
            internal bool Meets(Ray ray,float reach,bool can)
            {
                var from=Root.InverseTransformPoint(ray.origin);
                var way=Root.InverseTransformDirection(ray.direction);
                if(from.z>-.05f || way.z<=.05f) return false;
                float far=(-.03f-from.z)/way.z;
                var at=from+way*far;
                if(far>reach || Abs(at.x-.018f)>(can?.19f:.115f) || Abs(at.y)>(can?.25f:.17f)) return false;
                return !Physics.Raycast(ray,out var hit,far-.09f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) || hit.collider==pad;
            }

            // Down from above into the open head of the glass.
            Transform puck;
            internal void Puck(float push,HeldTools tools)
            {
                if(push>=1) { if(puck && puck.gameObject.activeSelf) puck.gameObject.SetActive(false); return; }
                // The very thing that was in the hand, so it wears the finishes of the tools.
                if(!charge.Mesh) charge=new Stamp("Foam refill",HeldTools.DrawCharge(),tools.Finishes);
                if(!puck) puck=charge.Instance(Root);
                if(!puck.gameObject.activeSelf) puck.gameObject.SetActive(true);
                float t=SmoothStep(0,1,push);
                puck.SetLocalPositionAndRotation(new Vector3(Tube.x*.001f,Lerp(.252f,.120f,t),Tube.z*.001f),Quaternion.Euler(90,0,0));
            }

            internal void Show(Vector3 eye,float level,bool powered,bool flowing,bool empty,float dt)
            {
                bool wet=Rate>0;
                float rate=Rate=powered ? MoveTowards(Rate,flowing?1:0,dt*(flowing?4:2.5f)) : 0;
                if(wet && rate==0) Stream(0);
                bool near=(Root.position-eye).sqrMagnitude<12*12;
                if(Root.gameObject.activeSelf!=near) Root.gameObject.SetActive(near);
                if(!near) return;
                var now=!powered ? Palette[Ink] : rate>0 ? busy : Palette[empty ? SealFault : IndicatorReady];
                var bright=!powered ? Palette[Ink] : Palette[level<.2f ? SealFault : IndicatorReady];
                if(now!=lamp) mouth.sharedMaterial=lamp=now;
                if(bright!=tone) sign.sharedMaterial=tone=bright;
                if(Abs(level-drawn)>.0015f || drawn<0 || rate>0) Fill(drawn=level,rate);
                if(rate>0) { run+=dt*rate; Stream(rate); }
                look??=new MaterialPropertyBlock();
                look.SetFloat("_Room",.45f);
                FoamYard.Colour(look,FoamYard.Usual);
                look.SetFloat("_Wet",1);
                look.SetFloat("_Seed",3);
                foam.SetPropertyBlock(look);
                look.SetFloat("_Seed",5-run*.05f);
                stream.SetPropertyBlock(look);
            }

            // Rings along a line, each as wide as it says.
            void Rings(IReadOnlyList<Vector3> line,Func<int,int,float> wide,int sides,Mesh mesh)
            {
                v.Clear(); n.Clear(); t.Clear();
                var side=Vector3.right;
                for(int i=0;i<line.Count;i++)
                {
                    var way=(line[Min(i+1,line.Count-1)]-line[Max(i-1,0)]).normalized;
                    side=Vector3.ProjectOnPlane(side,way);
                    if(side.sqrMagnitude<.01f) side=Vector3.ProjectOnPlane(Vector3.forward,way);
                    side.Normalize();
                    var up=Vector3.Cross(way,side);
                    for(int k=0;k<sides;k++)
                    {
                        float a=2*PI*k/sides;
                        var d=side*Cos(a)+up*Sin(a);
                        v.Add(line[i]+d*wide(i,k));
                        n.Add(d);
                    }
                    if(i==0) continue;
                    for(int k=0;k<sides;k++)
                    {
                        int c=v.Count-2*sides+k, e=v.Count-2*sides+(k+1)%sides, f=c+sides, g=e+sides;
                        t.Add(c); t.Add(e); t.Add(f);
                        t.Add(e); t.Add(g); t.Add(f);
                    }
                }
                mesh.Clear();
                mesh.SetVertices(v);
                mesh.SetNormals(n);
                mesh.SetTriangles(t,0);
                mesh.RecalculateBounds();
            }

            readonly List<Vector3> line=new();
            void Fill(float level,float rate)
            {
                float top=Lerp(Low+.004f,High-.004f,level);
                line.Clear();
                var foot=new Vector3(Tube.x*.001f,0,Tube.z*.001f);
                const int slices=18;
                for(int i=0;i<=slices;i++) line.Add(foot+Vector3.up*Lerp(Low,top,i/(float)slices));
                // A lumpy head that closes over.
                for(int i=1;i<=4;i++) line.Add(foot+Vector3.up*(top+.007f*Sin(i*PI/8)));
                float churn=run*2.2f;
                Rings(line,(i,k)=>
                {
                    float bump=PerlinNoise(k*.9f+3,line[i].y*90+churn)-.5f;
                    float r=Wide-.0012f+.0022f*bump*(1+rate);
                    return i<=slices ? Min(r,Wide-.0006f) : r*Max(0,Cos((i-slices)*PI/8));
                },20,column);
            }

            static readonly List<Vector3> course=Course();
            static List<Vector3> Course()
            {
                // Corners are bent and not broken.
                var path=new List<Vector3>();
                const float bend=18;
                path.Add(Way[0]);
                for(int i=1;i<Way.Length-1;i++)
                {
                    var a=Way[i]+(Way[i-1]-Way[i]).normalized*bend;
                    var b=Way[i]+(Way[i+1]-Way[i]).normalized*bend;
                    if((a-path[^1]).sqrMagnitude<1) a=path[^1];
                    for(int k=0;k<=6;k++) path.Add(Vector3.Lerp(Vector3.Lerp(a,Way[i],k/6f),Vector3.Lerp(Way[i],b,k/6f),k/6f));
                }
                path.Add(Way[^1]);
                var even=new List<Vector3>();
                float left=0;
                for(int i=1;i<path.Count;i++)
                {
                    float length=(path[i]-path[i-1]).magnitude;
                    while(left<length) { even.Add(Vector3.Lerp(path[i-1],path[i],left/length)*.001f); left+=5; }
                    left-=length;
                }
                even.Add(path[^1]*.001f);
                return even;
            }

            // Thick slugs with gaps between them, that travel to the can.
            void Stream(float rate) => Rings(course,(i,k)=>
            {
                float s=i*.005f-run*.42f;
                float slug=SmoothStep(.18f,.46f,PerlinNoise(s*16,4.5f));
                float wall=.0062f+.0016f*(PerlinNoise(s*150,k*1.3f)-.5f);
                return Lerp(.0022f,wall,Lerp(.12f,.35f+.65f*slug,rate));
            },10,flow);

            static void Cast()
            {
                var up=Quaternion.Euler(-90,0,0);
                var c=HeldTools.DrawFoamHead(new(Tube.x,0,Tube.z));
                Housing(c,18,320,444,50,69);
                // Dark glass only where something lights up: round the port and behind the store.
                c.Body(Ink,new(PortAt.x,PortAt.y,-18.8f),90,90,3.6f,45,1);
                c.Body(Ink,new(Tube.x,Tube.y,-18.8f),80,316,3.6f,10,1);
                // The port: collar, seal and the hole itself.
                var p=PortAt;
                c.Body(Steel,new(p.x,p.y,-24),66,66,14,33,3);
                c.Body(Boot,new(p.x,p.y,-30),44,44,8,22,2.4f);
                c.Body(Ink,new(p.x,p.y,-33.5f),25,25,3,12.5f,.6f);
                // The saddle that the can leans on.
                c.Body(Alloy,new(p.x,-22,-52),46,26,70,8,4);
                for(int s=-1;s<=1;s+=2) c.Body(Boot,new(p.x+s*29,-22,-96),17,34,40,6,4,Quaternion.Euler(0,s*24,0));
                // Fittings of the glass and the pipe.
                var g=Tube;
                c.Body(Alloy,new(g.x,-160,g.z),52,52,20,26,3,up);
                c.Body(Steel,new(g.x,-149,g.z),47,47,4,23.5f,1,up);
                c.Body(Alloy,new(g.x,-160,-30),30,20,30,5,2);
                // Behind the open head, clear of its bore.
                c.Body(Alloy,new(g.x,160,-23),30,20,12,5,2);
                c.Body(Steel,new(-28,p.y,-50),20,20,16,10,1.6f,Quaternion.Euler(0,90,0));
                c.Body(Alloy,new(-40,p.y,-42),22,24,30,5,2);
                c.Body(Alloy,new(28,-60,-34),26,12,34,4,1.6f);
                c.Body(Alloy,new(64,-190,-34),12,26,34,4,1.6f);
                plate=new Stamp("Foam socket",c);
                // Self-sealing inlet and a sprung fork round the can.
                c=new FreightCasting();
                Housing(c,-215,134,404,0,62);
                c.Body(Steel,new(-212,52,-24),60,60,14,30,3);
                c.Body(Boot,new(-212,52,-30),34,34,9,17,2);
                c.Body(Ink,new(-212,52,-35),22,22,3,11,1);
                c.Body(Alloy,new(-212,-22,-82),66,28,128,8,3);
                for(int side=-1;side<=1;side+=2)
                {
                    c.Body(Alloy,new(-212+side*45,-22,-156),16,28,62,6,3);
                    c.Body(Boot,new(-212+side*47,-22,-196),12,30,42,5,2);
                }
                bracket=new Stamp("Foam gun holder",c);
                // A lit rim round the port, and a line behind the glass that shows the level from afar.
                c=new FreightCasting();
                for(int i=0;i<36;i++)
                {
                    float a=i*10*Deg2Rad;
                    c.Body(IndicatorReady,new(p.x+37.5f*Cos(a),p.y+37.5f*Sin(a),-20.5f),7.4f,2.4f,2,1,.5f,Quaternion.Euler(0,0,i*10+90));
                }
                ring=new Stamp("Foam port light",c);
                c=new FreightCasting();
                for(int s=-1;s<=1;s+=2) c.Body(IndicatorReady,new(g.x+s*32,4,-20.5f),2.6f,290,2,1.2f,.5f);
                bar=new Stamp("Foam level light",c);
                busy=Lens("Foam flow",0xffcd76,.4f,1.42f);
                clear=new Material(Resources.Load<Shader>("MoverGlass")) { name="Foam glass" };
                glass=Tubing("Sight glass",new[]{ new Vector3(g.x,-152,g.z)*.001f,new Vector3(g.x,152,g.z)*.001f },Wide,24);
                pipe=Tubing("Clear pipe",course,.0084f,14);
            }

            // How a unit is held on a wall: a rubber seal that bears on the lining, a flange
            // screwed down through it, and a pressed cover that carries the fittings.
            static void Housing(FreightCasting c,float x,float width,float height,float across,float along)
            {
                const float rim=16;
                c.Body(Boot,new(x,0,4.5f),width+4,height+4,11,30,1);
                c.Body(Alloy,new(x,0,-4.5f),width,height,7,28,1.5f);
                c.Body(Shell,new(x,0,-13),width-2*rim,height-2*rim,12,rim,4);
                void Screw(float u,float v) => c.Body(Steel,new(x+u,v,-9),10,10,5,5,1.4f);
                float side=width*.5f, top=height*.5f;
                for(int i=-1;i<=1;i+=2)
                {
                    for(int k=-1;k<=1;k+=2)
                    {
                        Screw(i*(side-14),k*(top-14));
                        Screw(i*(side-rim*.5f),k*along);
                        if(across>0) Screw(i*across,k*(top-rim*.5f));
                    }
                    if(across==0) Screw(0,i*(top-rim*.5f));
                }
            }

            static Mesh Tubing(string name,IReadOnlyList<Vector3> line,float r,int sides)
            {
                List<Vector3> v=new(), n=new();
                List<int> t=new();
                var side=Vector3.right;
                for(int i=0;i<line.Count;i++)
                {
                    var way=(line[Min(i+1,line.Count-1)]-line[Max(i-1,0)]).normalized;
                    side=Vector3.ProjectOnPlane(side,way);
                    if(side.sqrMagnitude<.01f) side=Vector3.ProjectOnPlane(Vector3.forward,way);
                    side.Normalize();
                    var up=Vector3.Cross(way,side);
                    for(int k=0;k<=sides;k++)
                    {
                        float a=2*PI*k/sides;
                        var d=side*Cos(a)+up*Sin(a);
                        v.Add(line[i]+d*r);
                        n.Add(d);
                        if(i==0 || k==0) continue;
                        int e=v.Count-1;
                        t.Add(e-sides-2); t.Add(e-sides-1); t.Add(e-1);
                        t.Add(e-sides-1); t.Add(e); t.Add(e-1);
                    }
                }
                var mesh=new Mesh { name=name };
                mesh.SetVertices(v);
                mesh.SetNormals(n);
                mesh.SetTriangles(t,0);
                mesh.RecalculateBounds();
                return mesh;
            }

            public void Dispose()
            {
                Object.Destroy(column);
                Object.Destroy(flow);
                if(Root) Object.Destroy(Root.gameObject);
            }

            internal static void End()
            {
                bracket.Dispose();
                plate.Dispose();
                ring.Dispose();
                bar.Dispose();
                charge.Dispose();
                bracket=plate=ring=bar=charge=default;
                foreach(var o in new Object[]{ glass,pipe,clear,busy }) if(o) Object.Destroy(o);
                glass=pipe=null;
                clear=busy=null;
            }
        }
    }
}
