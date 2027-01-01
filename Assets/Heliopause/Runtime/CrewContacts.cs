using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Heliopause
{
    // One sweep per pair on the host. Each pilot applies only their own
    // impulse and publishes damage through the normal hull revision stream.
    internal sealed class CrewContacts : CrewReplica
    {
        internal CrewContacts(CrewSession crew, Expedition game) : base(crew,game) {}
        // Only ships that could meet before the next look have an entry.
        const double Reach=2000;
        readonly Dictionary<(int,int),Pair> pairs=new();
        float elapsed;

        internal override void Tick(float dt,bool publish)
        {
            if(!crew.IsHost) return;
            elapsed+=dt;
            if(!publish) return;
            var pilots=crew.Pilots;
            for(int i=0;i<pilots.Length;i++)
                for(int j=i+1;j<pilots.Length;j++)
                {
                    var a=pilots[i];
                    var b=pilots[j];
                    if(!Close(a.Frame,b.Frame)) { if(pairs.Count!=0) pairs.Remove((a.Peer,b.Peer)); continue; }
                    pairs.TryGetValue((a.Peer,b.Peer),out var pair);
                    bool struck=pair.Step(a,b,elapsed,BinarySystem.Time,out var hit,crew);
                    pairs[(a.Peer,b.Peer)]=pair;
                    if(!struck) continue;
                    Deliver(a,b,hit.A,-hit.Normal,hit.Speed);
                    Deliver(b,a,hit.B,Inverse(hit.Rotation)*hit.Normal,hit.Speed);
                }
            elapsed=0;
        }

        internal override void Left(int peer)
        {
            foreach(var other in crew.Pilots)
            {
                pairs.Remove((peer,other.Peer));
                pairs.Remove((other.Peer,peer));
            }
        }

        // Cheap, because most ships in a crowd are parked or far away.
        static bool Close(in CrewFrame a,in CrewFrame b) => !(a.Landed && b.Landed) && a.World==b.World &&
            Math.Abs(a.Altitude-b.Altitude)<Reach && Math.Abs(a.Latitude-b.Latitude)*(OceanWorld.Radius+a.Altitude)<Reach;

        static Quaternion Inverse(Quaternion q) => new(-q.x,-q.y,-q.z,q.w);
        static bool Eligible(CrewPilot p) => p!=null && p.Peer==p.Aboard && !p.Frame.Lost &&
            !p.Frame.InTransfer && p.Frame.Warp==1;

        // Express both ships at the newer of their two snapshot times.
        // In orbit, even one sample of shared forward motion spans hundreds
        // of metres. Never chase extrapolated positions after a network stall.
        static bool Relative(in CrewFrame x,in CrewFrame y,double now,out Vector3 end,out Quaternion rotation,out Vector3 v)
        {
            v=default;
            if(!CrewCoordinates.Relative(x,y,out end,out rotation)) return false;
            float lag=(float)(x.At(now)-y.At(now));
            if(Mathf.Abs(lag)>.2f) return false;
            var a=Inverse(x.Rotation.normalized)*x.Velocity;
            var b=rotation*(Inverse(y.Rotation.normalized)*y.Velocity);
            v=b-a;
            end+=lag*(lag>0 ? b : a);
            return true;
        }

        internal struct Contact
        {
            internal Vector3 A,B,Normal;
            internal Quaternion Rotation;
            internal float Speed;
            internal bool Overlap;
        }

        internal struct Pair
        {
            int first,second,world;
            bool ready,engaged;
            Vector3 delta,axis;
            float gap,quiet;

            internal bool Step(CrewPilot a,CrewPilot b,float dt,double now,out Contact hit,CrewSession crew=null)
            {
                hit=default;
                ref var x=ref a.Frame;
                ref var y=ref b.Frame;
                if(!Eligible(a) || !Eligible(b) || x.Landed && y.Landed ||
                    Math.Abs(now-x.At(now))>.25 || Math.Abs(now-y.At(now))>.25 ||
                    !Relative(x,y,now,out var end,out var rotation,out var v))
                {
                    this=default;
                    return false;
                }

                var attitude=x.Rotation.normalized;
                var start=Inverse(attitude)*delta;
                var travel=end-start;
                // Roster members publish asynchronously. Never treat a new
                // dock, warp, stalled snapshot or a pose correction as travel.
                bool same=ready && first==a.Peer && second==b.Peer && world==x.World;
                bool fresh=same &&
                    dt>0 && dt<=.25f && travel.sqrMagnitude<150*150 &&
                    travel.magnitude<=2+v.magnitude*dt*2.5f &&
                    (travel.sqrMagnitude<4 || Vector3.Dot(travel,v)>.25f*travel.magnitude*v.magnitude);
                delta=attitude*end;
                first=a.Peer;
                second=b.Peer;
                world=x.World;
                ready=true;
                quiet=same ? Mathf.Max(0,quiet-dt) : 0;

                bool entered=fresh && Sweep(a.Hull,b.Hull,start,end,rotation,out hit,
                    TurnstonePlan.Raised(crew,a),TurnstonePlan.Raised(crew,b));
                float share=x.Landed || y.Landed ? 1 : .5f;
                if(!entered)
                {
                    // Continuing thrust should encounter resistance, without
                    // repeatedly denting a panel or moving a ship on its pads.
                    var normal=Inverse(attitude)*axis;
                    float separation=Vector3.Dot(end,normal);
                    engaged&=hit.Overlap && separation>0 && separation<gap;
                    if(!engaged || quiet>.23f) return false;
                    float correction=Mathf.Min(1.5f,(gap-separation)*2)-Vector3.Dot(v,normal);
                    hit.Normal=normal;
                    hit.Rotation=rotation;
                    hit.Speed=Mathf.Min(2,share*correction);
                    return hit.Speed>.05f;
                }
                axis=attitude*hit.Normal;
                gap=Vector3.Dot(hit.A-rotation*hit.B,hit.Normal);
                engaged=true;
                float closing=-Vector3.Dot(v,hit.Normal);
                if(quiet>0 || closing<.1f || Vector3.Dot(travel,hit.Normal)>=0) return false;
                // Equal effective masses in flight. A grounded vessel carries
                // the impulse into its supports and stays parked.
                hit.Speed=Mathf.Min(3800,closing*share);
                quiet=.35f;
                return true;
            }
        }

        static Vector3 Abs(Vector3 v) => new(Mathf.Abs(v.x),Mathf.Abs(v.y),Mathf.Abs(v.z));
        static Vector3 Clamp(Bounds box,Vector3 v) => Vector3.Min(box.max,Vector3.Max(box.min,v));

        // Swift's 79 sweep boxes fit inside her declared reach. Keep the
        // fleet bound for other hulls, including ships with a raised mast.
        static float SweepRadius(ShipType ship) => ship==ShipType.Swift ? ship.Reach : KestrelHull.FreightRadius;

        // Both ships use the same surveyed sections as the terrain solver.
        // All section pairs share 15 possible separating axes for this pose.
        internal static bool Sweep(ShipType shipA,ShipType shipB,Vector3 start,Vector3 end,
            Quaternion rotation,out Contact hit,float raisedA=0,float raisedB=0)
        {
            hit=default;
            var travel=end-start;
            float closest=Mathf.Clamp01(-Vector3.Dot(start,travel)/Mathf.Max(1e-8f,travel.sqrMagnitude));
            float reachSum=SweepRadius(shipA)+SweepRadius(shipB);
            if((start+travel*closest).sqrMagnitude>reachSum*reachSum) return false;
            var inv=Inverse(rotation);
            Span<Vector3> axes=stackalloc Vector3[15];
            axes[0]=Vector3.right;
            axes[1]=Vector3.up;
            axes[2]=Vector3.forward;
            for(int i=0;i<3;i++) axes[3+i]=rotation*axes[i];
            int count=6;
            for(int i=0;i<3;i++)
                for(int j=3;j<6;j++)
                {
                    var axis=Vector3.Cross(axes[i],axes[j]);
                    if(axis.sqrMagnitude>1e-9f) axes[count++]=axis.normalized;
                }
            Span<Vector3> extentA=stackalloc Vector3[count];
            Span<Vector3> extentB=stackalloc Vector3[count];
            Span<float> rates=stackalloc float[count];
            for(int i=0;i<count;i++)
            {
                extentA[i]=Abs(axes[i]);
                extentB[i]=Abs(inv*axes[i]);
                rates[i]=Vector3.Dot(travel,axes[i]);
            }

            float earliest=1.001f;
            var half=Abs(travel)*.5f;
            Span<Bounds> hullA=raisedA>0 ? stackalloc Bounds[shipA.Form.Hull.Length+TurnstonePlan.Mast.Sections-1] : shipA.Form.Hull;
            Span<Bounds> hullB=raisedB>0 ? stackalloc Bounds[shipB.Form.Hull.Length+TurnstonePlan.Mast.Sections-1] : shipB.Form.Hull;
            if(raisedA>0) new TurnstonePlan.Mast(raisedA).Place(shipA.Form.Hull,hullA);
            if(raisedB>0) new TurnstonePlan.Mast(raisedB).Place(shipB.Form.Hull,hullB);
            var wingsA=shipA.Form.Fairings;
            var wingsB=shipB.Form.Fairings;
            for(int j=0;j<hullB.Length+wingsB.Length;j++)
            {
                var b=j<hullB.Length ? hullB[j] : wingsB[j-hullB.Length];
                var origin=start+rotation*b.center;
                var mid=origin+travel*.5f;
                var reach=half+Abs(axes[3])*b.extents.x+Abs(axes[4])*b.extents.y+Abs(axes[5])*b.extents.z;
                for(int i=0;i<hullA.Length+wingsA.Length;i++)
                {
                    var a=i<hullA.Length ? hullA[i] : wingsA[i-hullA.Length];
                    var gap=Abs(mid-a.center)-reach-a.extents;
                    if(gap.x>0 || gap.y>0 || gap.z>0) continue;
                    var offset=origin-a.center;
                    float entry=float.NegativeInfinity,exit=1;
                    Vector3 normal=default;
                    for(int k=0;k<count;k++)
                    {
                        float s=Vector3.Dot(offset,axes[k]),d=rates[k];
                        float r=Vector3.Dot(extentA[k],a.extents)+Vector3.Dot(extentB[k],b.extents);
                        if(Mathf.Abs(d)<1e-6f)
                        {
                            if(Mathf.Abs(s)>r) { exit=-1; break; }
                            continue;
                        }
                        float t=-s/d,span=r/Mathf.Abs(d);
                        if(t-span>entry)
                        {
                            entry=t-span;
                            normal=d>0 ? -axes[k] : axes[k];
                        }
                        exit=Mathf.Min(exit,t+span);
                        if(entry>exit || entry>=earliest) break;
                    }
                    // Reject initial overlap as a whole, including on join.
                    if(exit<0 || entry>exit || entry>=earliest) continue;
                    if(entry<-.0001f) { hit.Overlap=true; return false; }
                    earliest=entry;
                    var center=start+travel*entry;
                    // Project the face midpoint back onto both struck panels.
                    var point=Clamp(a,(a.center+center+rotation*b.center)*.5f);
                    for(int k=0;k<4;k++) point=Clamp(a,center+rotation*Clamp(b,inv*(point-center)));
                    hit=new Contact{A=point,B=Clamp(b,inv*(point-center)),Normal=normal,Rotation=rotation};
                }
            }
            return earliest<=1;
        }

        void Deliver(CrewPilot pilot,CrewPilot other,Vector3 point,Vector3 normal,float speed)
        {
            if(pilot.Peer==crew.LocalPeer) Apply(pilot.Frame,point,normal,speed);
            else
            {
                using var stream=new MemoryStream();
                using var w=new BinaryWriter(stream);
                w.Write(other.Peer);
                w.Write(pilot.Frame.World);
                w.Write(point.x); w.Write(point.y); w.Write(point.z);
                w.Write(normal.x); w.Write(normal.y); w.Write(normal.z);
                w.Write(speed);
                Send(stream.ToArray(),pilot.Peer);
            }
        }

        const int SatellitePeer=-1, SuitPeer=-2;

        internal void SuitHit(CrewPilot pilot,Vector3 reaction)
        {
            using var stream=new MemoryStream();
            using var w=new BinaryWriter(stream);
            w.Write(SuitPeer);
            w.Write(pilot.Frame.World);
            w.Write(pilot.Frame.Epoch);
            w.Write(reaction.x); w.Write(reaction.y); w.Write(reaction.z);
            Send(stream.ToArray(),pilot.Peer);
        }

        Verdict SuitHit(int world,BinaryReader r)
        {
            double epoch=r.ReadDouble();
            var reaction=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
            if((uint)world>=OceanWorld.WorldCount || !(epoch is >=0 and <=1e10 &&
                reaction.sqrMagnitude is >0 and <=1e8f) || r.BaseStream.Position!=r.BaseStream.Length)
                return Verdict.Malformed;
            if(crew.Visiting || game.Lost || !game.InOrbit || game.Path.World!=world ||
                game.Walk.State!=Spacewalk.Phase.Adrift || Math.Abs(BinarySystem.Time-epoch)>1) return Verdict.Ignored;
            game.Walk.Shove(game.Walk.Velocity+Quaternion.Inverse(game.Rotation)*game.Path.Local(reaction));
            return Verdict.Applied;
        }

        internal void SatelliteHit(CrewPilot pilot,Vector3 point,Vector3 recoil,Vector3 inertial)
        {
            using var stream=new MemoryStream();
            using var w=new BinaryWriter(stream);
            w.Write(SatellitePeer);
            w.Write(pilot.Frame.World);
            w.Write(pilot.Frame.Epoch);
            w.Write(point.x); w.Write(point.y); w.Write(point.z);
            w.Write(recoil.x); w.Write(recoil.y); w.Write(recoil.z);
            w.Write(inertial.x); w.Write(inertial.y); w.Write(inertial.z);
            Send(stream.ToArray(),pilot.Peer);
        }

        Verdict SatelliteHit(int world,BinaryReader r)
        {
            double epoch=r.ReadDouble();
            var point=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
            var recoil=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
            var inertial=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
            if((uint)world>=OceanWorld.WorldCount || !(epoch is >=0 and <=1e10 &&
                point.sqrMagnitude<=10000 && recoil.sqrMagnitude is >0 and <=1e8f &&
                Mathf.Abs(recoil.magnitude-inertial.magnitude)<.01f) ||
                r.BaseStream.Position!=r.BaseStream.Length) return Verdict.Malformed;
            if(crew.Visiting || game.Lost || game.Warp!=1 || game.Route.Active || !game.InOrbit ||
                game.Path.World!=world || Math.Abs(BinarySystem.Time-epoch)>1) return Verdict.Ignored;
            // The pilot may have turned and flown kilometres since contact.
            // Keep the scrape in hull axes and add only the inertial velocity.
            game.Path.Impulse(game.Path.Local(inertial),Vector3.zero);
            game.damage.Scrape(point,recoil,recoil.magnitude);
            return Verdict.Applied;
        }

        internal override Verdict Receive(int source,BinaryReader r)
        {
            if(crew.IsHost || source!=0) return Verdict.Malformed;
            int peer=r.ReadInt32(),world=r.ReadInt32();
            if(peer==SuitPeer) return SuitHit(world,r);
            if(peer==SatellitePeer) return SatelliteHit(world,r);
            var point=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
            var normal=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
            float speed=r.ReadSingle();
            if(peer<0 || peer==crew.LocalPeer || (uint)world>=OceanWorld.WorldCount ||
                !(point.sqrMagnitude<=400 && normal.sqrMagnitude is >.99f and <1.01f &&
                  speed is >0 and <=3800) || r.BaseStream.Position!=r.BaseStream.Length) return Verdict.Malformed;
            var other=Pilot(peer);
            if(Eligible(crew.Me) && Eligible(other) && crew.Me.Frame.World==world &&
                Relative(crew.Me.Frame,other.Frame,BinarySystem.Time,out var delta,out _,out _) && delta.sqrMagnitude<190*190)
            {
                Apply(crew.Me.Frame,point,normal,speed);
                return Verdict.Applied;
            }
            return Verdict.Ignored;
        }

        void Apply(in CrewFrame frame,Vector3 point,Vector3 normal,float speed)
        {
            if(crew.Visiting || game.Lost || game.Warp!=1 || game.Route.Active || OceanWorld.World!=frame.World ||
                game.InOrbit!=frame.Orbit) return;
            if(speed>2)
            {
                game.Manifest.Shock(speed,Time.time);
                game.damage.Contact(point,normal,speed,0);
            }
            game.Local.Contacts.Add(game,"Another ship",game.Rotation*point,speed);
            if(game.InOrbit) game.Path.Impulse(game.Rotation*(normal*speed),Vector3.zero);
            else if(!frame.Landed && (game.Hovering || game.Afloat))
                game.Local.ShipImpact(game.Rotation,point,normal,speed);
        }
    }

    public sealed partial class ProximityFlight
    {
        internal void ShipImpact(Quaternion rotation,Vector3 point,Vector3 normal,float speed)
        {
            var impulse=rotation*(normal*speed);
            Velocity+=impulse;
            coast?.Impulse(impulse,Vector3.zero);
            if(speed<=2) return;
            ContactSpeed=speed;
            ImpactCount++;
            Impact=Mathf.Max(Impact,Mathf.Clamp01(speed/12));
            if(speed>HullDamage.GearLimit)
            {
                Tumbling=true;
                var arm=rotation*(point-Vector3.up);
                AngularVelocity=Vector3.ClampMagnitude(AngularVelocity+Spin(rotation,arm,impulse),3.5f);
            }
        }
    }
}
