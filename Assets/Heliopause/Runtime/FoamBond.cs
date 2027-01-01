using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // The part of a ship, a home or a vehicle that a lump of foam sticks to.
    internal readonly struct FoamHold
    {
        internal readonly Transform Body;
        internal readonly bool Cargo;
        // Some doors move their box and not the object that it is on.
        readonly BoxCollider box;
        internal FoamHold(Transform body,BoxCollider box=null,bool cargo=false) { Body=body; this.box=box; Cargo=cargo; }
        internal bool Here => Body && Body.gameObject.activeInHierarchy;
        internal void Pose(out Vector3 at,out Quaternion turn)
        {
            Body.GetPositionAndRotation(out at,out turn);
            if(box) at=Body.TransformPoint(box.center);
        }
    }

    internal sealed partial class FoamClump
    {
        // Numbers of a blob that nobody has looked for yet, and of one on ground or plate that never moves.
        internal const byte Unheld=255, Fixed=254;
        // How it lies in the axes of its ship, or of the level ground.
        internal Quaternion Lean=Quaternion.identity;
        readonly List<byte> on=new();
        internal readonly List<FoamHold> Holds=new();
        internal readonly List<(bool known,Vector3 at,Quaternion turn)> Seen=new();
        // It goes with one moving part, and this is where it is in the axes of that.
        internal bool Riding, Loose;
        internal int Dug;
        internal Collider Shell => shell;
        internal FoamHold Carrier;
        internal Vector3 InAt, Velocity;
        internal Quaternion InTurn;
        internal float Moved=-9, Falling;
        internal bool Wet => Age<60 && !(Cold && Age>5);

        void Take(int i) { Blobs.RemoveAt(i); born.RemoveAt(i); stands.RemoveAt(i); on.RemoveAt(i); reachOf=-1; }

        internal void Attach(in FoamHold hold,Vector3 at,Quaternion turn)
        {
            Riding=true;
            Loose=false;
            Carrier=hold;
            InTurn=Quaternion.Inverse(turn);
            InAt=InTurn*-at;
            for(int i=0;i<on.Count;i++) on[i]=0;
            Holds.Clear();
            Seen.Clear();
            Holds.Add(hold);
            Seen.Add(default);
        }

        internal void Follow(Vector3 at,Quaternion turn) { if(body && body.activeSelf) body.transform.SetPositionAndRotation(at,turn); }

        internal void Release()
        {
            Riding=false;
            Holds.Clear();
            Seen.Clear();
            for(int i=0;i<on.Count;i++) on[i]=Unheld;
        }

        // For every blob from this one on.
        internal void Stick(int from,in FoamHold hold)
        {
            byte k=Fixed;
            if(hold.Body)
            {
                int at=-1;
                for(int i=0;i<Holds.Count;i++) if(Holds[i].Body==hold.Body) at=i;
                if(at<0 && Holds.Count<200) { at=Holds.Count; Holds.Add(hold); Seen.Add(default); }
                if(at>=0) k=(byte)at;
            }
            for(int i=from;i<on.Count;i++) on[i]=k;
        }
        internal void Stick(int blob,byte k) => on[blob]=k;
        internal byte On(int blob) => on[blob];
        internal void Lost(int hold) { for(int i=0;i<on.Count;i++) if(on[i]==hold) on[i]=Unheld; Seen[hold]=default; }
        internal int Count(int hold) { int n=0; foreach(byte k in on) if(k==hold) n++; return n; }

        // A single spray can straddle a case and its bed. Only the case goes away.
        internal void Lift(Transform body)
        {
            if(!Foamy) return;
            for(int i=on.Count-1;i>=0;i--)
            {
                int k=on[i];
                if(k>=Holds.Count || Holds[k].Body!=body) continue;
                Take(i);
                stale=rush=uncooked=true;
            }
            if(Blobs.Count==0) Shed();
        }

        // Where a blob touches the surface, in the axes of the clump.
        internal Vector3 Foot(int i) { var b=Blobs[i]; return new Vector3(b.x,b.y,b.z)-Up*stands[i]; }

        // The blobs of one part as a clump of their own.
        internal FoamClump Tear(int hold)
        {
            var n=new FoamClump { Ship=Ship, Tint=Tint, At=At, Spot=Spot, Turn=Turn, Lean=Lean, Age=Age, Cold=Cold, Outer=Outer, Up=Up, Scanned=Scanned, Stirred=Age, until=until };
            for(int i=Blobs.Count-1;i>=0;i--)
            {
                if(on[i]!=hold) continue;
                n.Blobs.Add(Blobs[i]);
                n.born.Add(born[i]);
                n.stands.Add(stands[i]);
                n.on.Add(Unheld);
                Take(i);
            }
            n.Dents.AddRange(Dents);
            // Both show the whole lump for the frame or two until their own skins are cast.
            if(skin)
            {
                n.skin=Object.Instantiate(skin);
                n.skinned=skinned;
                n.Body();
                n.coat.GetComponent<MeshFilter>().sharedMesh=n.skin;
            }
            n.stale=n.rush=true;
            foreach(var (id,pose) in Around) n.Around[id]=pose;
            foreach(var id in Kin) n.Kin.Add(id);
            foreach(int id in Walls) n.Walls.Add(id);
            stale=rush=uncooked=true;
            Stirred=Age;
            return n;
        }

        // What a moving edge catches goes over the side.
        internal void Scrape(in FoamDent d,List<(Vector3 at,float r)> off)
        {
            for(int i=Blobs.Count-1;i>=0;i--)
            {
                var b=Blobs[i];
                var p=new Vector3(b.x,b.y,b.z);
                if(d.Distance(p)>(Riding?Rub:-.15f)*b.w) continue;
                off.Add((p,b.w));
                Take(i);
                stale=rush=true;
            }
        }

        // When it was last pressed against a frame.
        internal float Pressed=-9;
        // A point in a blob, so many radii over its middle.
        internal Vector3 Rib(int i,float over) { var b=Blobs[i]; return new Vector3(b.x,b.y,b.z)+Up*(over*b.w); }
        internal void Lose(int i,List<(Vector3 at,float r)> off)
        {
            var b=Blobs[i];
            off.Add((new Vector3(b.x,b.y,b.z),b.w));
            Take(i);
            stale=rush=uncooked=true;
        }
        internal bool Flatten(int i,List<(Vector3 at,float r)> off)
        {
            var b=Blobs[i];
            if(b.w<.012f) { Lose(i,off); return true; }
            float low=Min(stands[i]*.2f,.15f*b.w);
            var p=new Vector3(b.x,b.y,b.z)-Up*low;
            Blobs[i]=new(p.x,p.y,p.z,b.w*.85f);
            stands[i]-=low;
            reachOf=-1;
            stale=rush=uncooked=true;
            return true;
        }

        // A lump on a door is caught when it only half fits past an edge.
        const float Rub=.35f;
        // Most of it touched this from the start, so that is what it lies against and no edge.
        internal bool Beside(in FoamDent d)
        {
            int n=0;
            foreach(var b in Blobs) if(d.Distance(new Vector3(b.x,b.y,b.z))<Rub*b.w) n++;
            return n>.4f*Blobs.Count;
        }

        // Down on a plane, in its own axes.
        internal void Splat(Vector3 at,Vector3 normal,float squash)
        {
            Up=normal;
            Dents.Clear();
            Around.Clear();
            Kin.Clear();
            Walls.Clear();
            Scanned=false;
            float low=float.MaxValue;
            for(int i=0;i<Blobs.Count;i++) { var b=Blobs[i]; low=Min(low,Vector3.Dot(new Vector3(b.x,b.y,b.z)-at,normal)); }
            for(int i=0;i<Blobs.Count;i++)
            {
                var b=Blobs[i];
                var p=new Vector3(b.x,b.y,b.z);
                float h=Vector3.Dot(p-at,normal), stand=.28f*b.w+squash*(h-low);
                p+=normal*(stand-h);
                Blobs[i]=new(p.x,p.y,p.z,b.w);
                stands[i]=stand;
            }
            reachOf=-1;
            stale=rush=uncooked=true;
        }
    }

    internal sealed partial class FoamYard
    {
        struct Strand { internal FoamClump A, B; internal Vector3 InA, InB; internal float Wide, Rest, Limit, Seed; }
        readonly List<Strand> strands=new();
        // Everything that has been seen to move. New foam on it goes its own way at once.
        readonly HashSet<Transform> movers=new();
        readonly List<(Vector3 at,float r)> scraped=new();
        HashSet<Transform> bodies;
        ShipRig rigged;
        GameObject web;
        Mesh strings;
        int waitFrames;
        CrewFrame berthWas;

        static bool Alike(Vector3 a,Vector3 b,Quaternion c,Quaternion d,float far,float angle) => (a-b).sqrMagnitude<far*far && Quaternion.Angle(c,d)<angle;

        // The part that a point on this collider belongs to. Nothing is ground, or plate that stays.
        FoamHold Under(Collider what,Vector3 at,int ship)
        {
            if(Drawn.Of(what,out var own)) return own;
            if(!what || GroundBed.Terrain(what)) return default;
            if(ship==Deck)
            {
                if(game.joinery && game.joinery.Under(at) is Transform front) return new(front);
                if(game.hatch && (what==game.seal || what.transform.parent==game.hatch)) return new(game.hatch);
                var rig=game.joinery ? game.joinery.Rig : null;
                if(rig!=rigged)
                {
                    rigged=rig;
                    bodies=null;
                    if(rig!=null)
                    {
                        bodies=new();
                        foreach(var body in rig.Plan.bodies) bodies.Add(rig.Body(body.name));
                    }
                }
                if(bodies!=null) for(var t=what.transform;t;t=t.parent) if(bodies.Contains(t)) return new(t);
            }
            return new(what.transform,what as BoxCollider);
        }

        bool MovingOutside(Transform body) => body && (game.steps && body==game.steps.OuterLeaf ||
            game.ObservedHull==ShipType.Turnstone && TurnstonePlan.MastBody(body.name));

        // For foam from a save or a friend, which only knows where it is.
        bool Find(Vector3 at,Vector3 up,int ship,bool outer,out FoamHold hold,Collider self=null)
        {
            hold=default;
            if(ship==FoamClump.Planet && Drawn.HomeCell(at,up,out hold)) return true;
            if(outer && ship==Deck && (game.ObservedHull==ShipType.Turnstone || game.steps && game.steps.OuterLeaf) &&
                Drawn.Cast(at+up*.06f,-up,.14f,out var leaf) && Drawn.Of(leaf.collider,out var face) && MovingOutside(face.Body))
            {
                hold=face;
                return true;
            }
            bool aboard=!outer && ship==Deck && Drawn.Ready;
            if(aboard && (Drawn.Cast(at+up*.06f,-up,.14f,out var drawn) ? Drawn.Of(drawn.collider,out hold) : Drawn.Touches(at,.03f,out hold))) return true;
            int n=Physics.OverlapSphereNonAlloc(at,.03f,touching,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            Collider best=null;
            float near=float.MaxValue;
            for(int i=0;i<n;i++)
            {
                var c=touching[i];
                // A saved cabin clump can wake while the pilot is outside.
                if(c==player || c==self || aboard && (Drawn.WalkingOnly(c) || Drawn.Covers(c))) continue;
                float far=c is MeshCollider { convex:false } ? .0004f : (c.ClosestPoint(at)-at).sqrMagnitude+1e-7f*c.bounds.size.magnitude;
                if(far>=near) continue;
                near=far;
                best=c;
            }
            // The reach through simplified hull plating must not bridge a pit.
            if(!best && Cast(at+up*.06f,-up,outer && ship!=FoamClump.Planet?1.4f:.14f,out var hit,self)) best=hit.collider;
            if(!best) return outer && ship!=FoamClump.Planet; // What stops a boot there is simpler than the plates.
            // The cabinet behind a withdrawn cell can be within reach of either search.
            // Near the socket require a face at the saved point, as for the cell itself.
            if(ship==FoamClump.Planet && best is MeshCollider && game.Cells!=null)
                foreach(var socket in game.Cells.Sockets)
                {
                    if(socket.Place!=CellPlace.Home || socket.Shield!=best.transform || (socket.Mount.position-at).sqrMagnitude>.25f*.25f) continue;
                    const float margin=.002f;
                    if(!best.Raycast(new Ray(at+up*margin,-up),out _,2*margin)) return false;
                    break;
                }
            hold=Under(best,at,ship);
            return true;
        }

        bool World(FoamClump c,out Vector3 at,out Quaternion turn)
        {
            if(c.Riding && c.Carrier.Here)
            {
                c.Carrier.Pose(out var p,out var q);
                at=p+q*c.InAt;
                turn=q*c.InTurn;
                return true;
            }
            if(c.Ship==FoamClump.Planet)
            {
                at=c.At;
                turn=c.Turn;
                return !game.InOrbit;
            }
            if(!Frame(c.Ship,out at,out turn)) return false;
            at+=turn*c.At;
            turn*=c.Lean;
            return true;
        }

        void Put(FoamClump c,Vector3 at,Quaternion turn)
        {
            if(c.Ship==FoamClump.Planet)
            {
                var berth=Berth;
                c.Spot=Place.Of(berth).Tread(berth.Rotation*at);
                c.At=at;
                c.Turn=turn;
                if(CrewCoordinates.Relative(berth,c.Spot,out _,out var level)) c.Lean=(Quaternion.Inverse(level)*turn).normalized;
            }
            else if(Frame(c.Ship,out var from,out var frame))
            {
                var back=Quaternion.Inverse(frame);
                c.At=back*(at-from);
                c.Lean=(back*turn).normalized;
            }
        }

        // True while the ground does not run away under the ship.
        bool still;
        void Steady()
        {
            var berth=Berth;
            still=berth.World==berthWas.World && berth.Latitude==berthWas.Latitude && berth.Longitude==berthWas.Longitude &&
                berth.Altitude==berthWas.Altitude && berth.Rotation==berthWas.Rotation;
            berthWas=berth;
            if(waitFrames>1 || waitFrames==1 && Drawn.Settled) waitFrames--;
        }

        // Goes with what it sticks to, tears where that comes apart, and falls when it is gone.
        void Bond(FoamClump c,ref Vector3 at,ref Quaternion turn,float dt)
        {
            // Over a hole in the plate nothing moves but the hatch itself.
            if(!c.Foamy || waitFrames>0 || c.Seal.Any && !c.Seal.Hole.Hatch) return;
            if(c.Loose) { Tumble(c,ref at,ref turn,dt); return; }
            if(c.Riding)
            {
                if(c.Carrier.Here)
                {
                    c.Carrier.Pose(out var p,out var q);
                    var now=p+q*c.InAt;
                    var lies=q*c.InTurn;
                    bool moved=!Alike(now,c.LastAt,lies,c.LastTurn,.0006f,.05f);
                    bool first=c.LastTurn.w==0 && c.LastTurn.x==0;
                    var (from,lay)=(c.LastAt,c.LastTurn);
                    (c.LastAt,c.LastTurn)=(now,lies);
                    (at,turn)=(now,lies);
                    if(!moved) return;
                    Put(c,now,lies);
                    if(first) return;
                    if(Inside(c) || MovingOutside(c.Carrier.Body)) Squeeze(c,from,lay,now,lies);
                    if(c.Age-c.Moved>.4f) Pull(c);
                    c.Moved=c.Stirred=c.Age;
                    return;
                }
                c.Release();
            }
            if(c.Ship==FoamClump.Planet)
            {
                if(!still) return;
                // Check only fixed contacts near a new cut, including a bank still sliding.
                if(GroundLedger.Stirred(ref c.Dug,c.Spot.East,c.Spot.North,1))
                    for(int i=0;i<c.Blobs.Count;i++)
                        if(c.On(i)==FoamClump.Fixed) c.Stick(i,FoamClump.Unheld);
            }
            var back=Quaternion.Inverse(turn);
            int lost=0;
            for(int i=0;i<c.Blobs.Count;i++)
            {
                if(c.On(i)!=FoamClump.Unheld) continue;
                if(!Find(at+turn*c.Foot(i),turn*c.Up,c.Ship,c.Outer,out var hold,c.Shell)) { lost++; continue; }
                int was=c.Holds.Count;
                byte k=FoamClump.Fixed;
                if(hold.Body)
                {
                    int found=c.Holds.FindIndex(h=>h.Body==hold.Body);
                    if(found<0 && was<200) { found=was; c.Holds.Add(hold); c.Seen.Add(default); }
                    if(found>=0) k=(byte)found;
                }
                c.Stick(i,k);
            }
            if(lost>0)
            {
                // A crumb may hang on its neighbours. What has nothing to hold on to comes down.
                if(lost<c.Blobs.Count) { if(lost*3<c.Blobs.Count) for(int i=0;i<c.Blobs.Count;i++) { if(c.On(i)==FoamClump.Unheld) c.Stick(i,FoamClump.Fixed); }
                    else { var part=c.Tear(FoamClump.Unheld); part.Loose=true; clumps.Add(part); Pull(part); } }
                else { c.Loose=true; return; }
            }
            for(int k=0;k<c.Holds.Count;k++)
            {
                var hold=c.Holds[k];
                if(!hold.Here) { if(c.Count(k)>0) c.Lost(k); continue; }
                hold.Pose(out var p,out var q);
                var place=back*(p-at);
                var lies=back*q;
                var was=c.Seen[k];
                c.Seen[k]=(true,place,lies);
                if(!was.known || Alike(place,was.at,lies,was.turn,.0025f,.25f)) continue;
                int count=c.Count(k);
                if(count==0) continue;
                Part(c,hold,was.at,was.turn,k,count);
                World(c,out at,out turn);
                return;
            }
        }

        // The seal of a door is only good as long as the door stays shut.
        void Break(FoamClump c)
        {
            var seal=c.Seal;
            foreach(var o in clumps)
            {
                if(o.Ship!=c.Ship || !Same(o.Seal,seal)) continue;
                o.Seal=default;
                if(o!=c && o.Foamy) Pull(o);
            }
            if(c.Ship==FoamClump.Mine)
            {
                // Both faces are loose now, so Reopen's Forget can't see this seal.
                Wire?.Gone(seal.Hole.Point);
                game.damage.Reopen(seal);
            }
            if(c.Foamy) { Pull(c); if(!c.Wet) Crunch(c,c.Middle); }
            else { Chips(seal.Inner,6,c.Tint); Sound(crack,seal.Inner,.34f,.8f); }
        }

        // One part has begun to move. Its share of the lump goes with it.
        void Part(FoamClump c,in FoamHold hold,Vector3 at,Quaternion turn,int k,int count)
        {
            movers.Add(hold.Body);
            if(c.Seal.Any) Break(c);
            var part=c;
            if(count<c.Blobs.Count)
            {
                part=c.Tear(k);
                clumps.Add(part);
            }
            Kindred(part);
            part.Attach(hold,at,turn);
            // A fitting can move in a single frame. Save its new position even if it stops there.
            if(World(part,out var p,out var q)) Put(part,p,q);
            part.Moved=part.Stirred=part.Age;
            Pull(part);
        }

        // Boxes that stand off their drawn faces reach into foam that was sprayed there. They cut
        // nothing off it, or a drawer would come back clean.
        void Kindred(FoamClump c)
        {
            if(!World(c,out var at,out var turn)) return;
            var reach=c.Reach;
            var back=Quaternion.Inverse(turn);
            int n=Physics.OverlapBoxNonAlloc(at+turn*reach.center,reach.extents,touching,turn,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<n;i++)
            {
                var what=touching[i];
                var id=what.GetEntityId();
                if(what==player || what is MeshCollider { convex:false } || Inside(c) && Drawn.Covers(what) || !Meeting(c,what,back,at,out var d)) continue;
                if(c.Beside(d)) c.Kin.Add(id);
            }
            foreach(var view in game.Home.Near)
                if(view.Root && c.Ship==FoamClump.Planet && (view.Root.position-at).sqrMagnitude<40*40) Homes(c,view.Shell,at,turn,true);
        }
        bool Meeting(FoamClump c,Collider what,Quaternion back,Vector3 at,out FoamDent d)
        {
            new FoamHold(what.transform,what as BoxCollider).Pose(out var place,out var lies);
            return Shape(what,back*(place-at),back*lies,Vector3.zero,out d);
        }

        // Where it hung together with its neighbours it pulls strings, or cracks.
        void Pull(FoamClump c)
        {
            if(!World(c,out var at,out var turn)) return;
            int made=0;
            bool broke=false;
            foreach(var o in clumps)
            {
                if(o==c || !o.Foamy || o.Ship!=c.Ship || o.Riding && c.Riding && o.Carrier.Body==c.Carrier.Body || !World(o,out var there,out var lies)) continue;
                if((there-at).sqrMagnitude>1) continue;
                for(int i=0;i<c.Blobs.Count;i++)
                {
                    var a=c.Blobs[i];
                    var p=at+turn*new Vector3(a.x,a.y,a.z);
                    int best=-1;
                    float near=.55f;
                    for(int j=0;j<o.Blobs.Count;j++)
                    {
                        var b=o.Blobs[j];
                        float gap=(there+lies*new Vector3(b.x,b.y,b.z)-p).magnitude/(a.w+b.w);
                        if(gap<near*2) { near=.5f*gap; best=j; }
                    }
                    if(best<0) continue;
                    if(!c.Wet || !o.Wet) { broke=true; continue; }
                    if(made>=9 || strands.Count>=28 || random.NextDouble()<.35) continue;
                    var e=o.Blobs[best];
                    made++;
                    strands.Add(new Strand { A=c, B=o, InA=new Vector3(a.x,a.y,a.z)+.4f*a.w*Ball(), InB=new Vector3(e.x,e.y,e.z)+.4f*e.w*Ball(), Wide=.0075f+.0055f*(float)random.NextDouble(),
                        Rest=.03f+.5f*(a.w+e.w), Limit=.16f+.30f*(float)random.NextDouble(), Seed=9*(float)random.NextDouble() });
                }
            }
            if(broke) { Crunch(c,at); Crunch(c,at); }
            else if(made>0) Squeeze(at);
        }

        // Down to the next thing that stops it. Without weight it drifts off.
        void Tumble(FoamClump c,ref Vector3 at,ref Quaternion turn,float dt)
        {
            c.Falling+=dt;
            var g=Pull(at);
            if(c.Falling>25) { c.Shed(); return; }
            if(g==Vector3.zero && c.Velocity==Vector3.zero) c.Velocity=turn*c.Up*.12f+.05f*Ball();
            c.Velocity+=g*dt;
            var step=c.Velocity*dt;
            var middle=at+turn*c.Reach.center;
            float far=step.magnitude;
            if(far>1e-6f && Cast(middle,step/far,far+.045f,out var hit,c.Shell))
            {
                var back=Quaternion.Inverse(turn);
                at+=hit.point-middle;
                c.Loose=false;
                c.Velocity=Vector3.zero;
                c.Falling=0;
                bool wet=c.Wet;
                c.Splat(back*(hit.point-at),(back*hit.normal).normalized,wet?.35f:.7f);
                c.Release();
                var hold=Under(hit.collider,hit.point,c.Ship);
                c.Stick(0,hold);
                Put(c,at,turn);
                if(hold.Body && movers.Contains(hold.Body)) Hang(c,hold,at,turn);
                Kindred(c);
                if(wet) Sound(step_,at,.3f,.8f); else { Crunch(c,at); Crunch(c,at); }
                return;
            }
            at+=step;
            turn=Quaternion.AngleAxis(34*dt,new Vector3(.4f,.2f,.9f))*turn;
            Put(c,at,turn);
        }
        AudioClip step_ => step;

        // On something that is known to move, from now on.
        void Hang(FoamClump c,in FoamHold hold,Vector3 at,Quaternion turn)
        {
            hold.Pose(out var p,out var q);
            var back=Quaternion.Inverse(turn);
            c.Attach(hold,back*(p-at),back*q);
        }

        // Aboard, foam only meets what is drawn, and not the boxes round it.
        bool Inside(FoamClump c) => Drawn.Ready && !c.Outer && c.Ship==Deck;

        // A drawer takes along what fits under the frame. What stands a little too high is
        // pressed flat, and the rest is scraped off and falls in front of the frame.
        void Squeeze(FoamClump c,Vector3 from,Quaternion lay,Vector3 at,Quaternion turn)
        {
            scraped.Clear();
            bool flat=false;
            for(int i=c.Blobs.Count-1;i>=0;i--)
            {
                if(Drawn.Meets(from+lay*c.Rib(i,.1f),at+turn*c.Rib(i,.1f),.3f*c.Blobs[i].w,c.Carrier.Body)) c.Lose(i,scraped);
                else if(Drawn.Meets(from+lay*c.Rib(i,.7f),at+turn*c.Rib(i,.7f),.2f*c.Blobs[i].w,c.Carrier.Body)) flat|=c.Flatten(i,scraped);
            }
            if(!flat && scraped.Count==0) return;
            c.Pressed=Time.time;
            Spill(c,from,lay,.04f);
            Squeeze(from);
        }

        // Something that is drawn goes past foam that stays.
        void Brush(FoamClump c,Vector3 at,Quaternion turn)
        {
            var reach=c.Reach;
            var box=new Bounds(at+turn*reach.center,Vector3.one*(2*reach.extents.magnitude));
            foreach(var node in Drawn.Moved)
            {
                if(c.Outer && !MovingOutside(node.Hold.Body)) continue;
                if(c.Riding && c.Carrier.Body==node.Hold.Body || !DrawnFaces.Near(node,box)) continue;
                scraped.Clear();
                var back=node.Turn*Quaternion.Inverse(node.WasTurn);
                for(int i=c.Blobs.Count-1;i>=0;i--)
                {
                    int k=c.On(i);
                    if(k<c.Holds.Count && c.Holds[k].Body==node.Hold.Body) continue;
                    var p=at+turn*c.Rib(i,.1f);
                    if(Drawn.Meets(node.At+back*(p-node.Was),p,.3f*c.Blobs[i].w,null,node)) c.Lose(i,scraped);
                }
                Spill(c,at,turn);
            }
        }

        // How much of its pace a drawer keeps while it presses foam under the frame. It never stops.
        internal float Drag(Transform body)
        {
            foreach(var c in clumps) if(c.Riding && c.Carrier.Body==body && Time.time-c.Pressed<.15f) return c.Wet ? .4f : .25f;
            return 1;
        }

        // Lumps that an edge has pushed off fall and lie where they land.
        void Spill(FoamClump c,Vector3 at,Quaternion turn,float toss=.25f)
        {
            if(scraped.Count==0) return;
            if(!c.Wet) { Crunch(c,at); foreach(var (p,_) in scraped) Chips(at+turn*p,2,c.Tint); }
            else
            {
                Squeeze(at);
                int every=Max(1,scraped.Count/7);
                for(int i=0;i<scraped.Count;i+=every)
                {
                    if(blobs.Count>60) blobs.RemoveAt(0);
                    blobs.Add(new Blob { tint=c.Tint, p=at+turn*(scraped[i].at+c.Up*.02f), v=turn*c.Up*toss+.8f*toss*Ball(), r=Clamp(.55f*scraped[i].r,.012f,.036f), seed=9*(float)random.NextDouble(), age=2, falls=true });
                }
            }
            scraped.Clear();
        }

        // Doors, blinds and vehicles take their places after the pilot has. What sticks to them is
        // set last of all, or it would trail behind the leaf it sits on.
        void Late()
        {
            foreach(var c in clumps) if(c.Riding && World(c,out var at,out var turn)) c.Follow(at,turn);
            Web();
        }

        void Web()
        {
            if(strands.Count==0) { if(web && web.activeSelf) web.SetActive(false); return; }
            if(!web)
            {
                web=new GameObject("Foam strings") { hideFlags=HideFlags.DontSave };
                strings=new Mesh { name="Foam strings" };
                strings.MarkDynamic();
                web.AddComponent<MeshFilter>().sharedMesh=strings;
                var r=web.AddComponent<MeshRenderer>();
                r.sharedMaterial=Material;
                r.lightProbeUsage=LightProbeUsage.Off;
            }
            if(!web.activeSelf) web.SetActive(true);
            points.Clear(); normals.Clear(); dyes.Clear(); faces.Clear();
            const int rings=12, sides=7;
            for(int s=strands.Count-1;s>=0;s--)
            {
                var t=strands[s];
                if(!t.A.Foamy || !t.B.Foamy || !World(t.A,out var at,out var turn) || !World(t.B,out var there,out var lies)) { strands.RemoveAt(s); continue; }
                Vector3 a=at+turn*t.InA, b=there+lies*t.InB, way=b-a;
                float length=way.magnitude, pull=length/t.Rest;
                var g=Pull(a);
                if(length>t.Limit+t.Rest || !t.A.Wet)
                {
                    // It gives in the middle. A drop falls from it.
                    strands.RemoveAt(s);
                    if(blobs.Count>60) blobs.RemoveAt(0);
                    blobs.Add(new Blob { tint=t.A.Tint, p=.5f*(a+b)+.05f*g.normalized*length, v=.1f*Ball(), r=.009f, seed=t.Seed, age=2, falls=true });
                    continue;
                }
                if(length<1e-4f) continue;
                way/=length;
                var x=Vector3.Cross(way,Abs(way.y)>.9f?Vector3.right:Vector3.up).normalized;
                var y=Vector3.Cross(way,x);
                float thin=t.Wide*Pow(Max(1,pull),-.75f), sag=.16f*Max(0,length-.6f*t.Rest);
                for(int i=0;i<=rings;i++)
                {
                    float u=i/(float)rings, end=Abs(2*u-1);
                    var p=Vector3.Lerp(a,b,u)+g.normalized*(sag*4*u*(1-u));
                    float w=thin*(.55f+1.9f*end*end*end)*(1+.22f*Sin(u*23+t.Seed));
                    var dye=Vector4.Lerp(Dye(t.A.Tint),Dye(t.B.Tint),u);
                    int first=points.Count;
                    for(int k=0;k<sides;k++)
                    {
                        float q=2*PI*k/sides;
                        var d=x*Cos(q)+y*Sin(q);
                        points.Add(p+d*w);
                        normals.Add(d);
                        dyes.Add(dye);
                    }
                    if(i==0) continue;
                    for(int k=0;k<sides;k++)
                    {
                        int c=first-sides+k, e=first-sides+(k+1)%sides, f=first+k, h=first+(k+1)%sides;
                        faces.Add(c); faces.Add(f); faces.Add(h);
                        faces.Add(c); faces.Add(h); faces.Add(e);
                    }
                }
            }
            strings.Clear();
            strings.SetVertices(points);
            strings.SetNormals(normals);
            strings.SetUVs(1,dyes);
            strings.SetTriangles(faces,0);
            strings.RecalculateBounds();
        }
    }
}
