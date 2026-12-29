using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class TwoPilots
    {
        static void TrikePackets()
        {
            static bool Accept(byte[] packet,out CrewTrikes.Pose decoded)
            {
                using var bytes=new MemoryStream(packet);
                using var reader=new BinaryReader(bytes);
                return CrewTrikes.Pose.Read(reader,out decoded) && bytes.Position==bytes.Length;
            }
            var pose=new CrewTrikes.Pose {
                Position=new(TrikeModel.ParkX,TrikeModel.Deck,TrikeModel.Berth),
                Rotation=new(0,1,0,0), Air=TrikeTether.Capacity, Docked=true
            };
            Verify(Accept(pose.Write(),out var stowed) && !pose.Changed(stowed),"parked trike uses its bay");
            var tied=pose;
            tied.Lashed=true;
            Verify(tied.Changed(stowed) && Accept(tied.Write(),out var strapped) && strapped.Lashed && strapped.Kind==pose.Kind && !strapped.Changed(tied),"straps replicate");
            tied.Docked=false;
            Verify(!Accept(tied.Write(),out _),"only a parked trike is lashed");
            var service=pose;
            service.Servicing=true;
            Verify(Accept(service.Write(),out var pumping) && service.Changed(stowed) && pumping.Servicing &&
                !pumping.Changed(service),"a dock connection replicates even when fully charged");
            service.Air=38.5f;
            service.Charge=3.625f;
            Verify(service.Changed(pumping) && Accept(service.Write(),out pumping) &&
                !pumping.Changed(service),"service gauges follow the owner's reserves");
            service.Connected=true;
            service.Coupling=Vector3.right;
            Verify(!Accept(service.Write(),out _),"parked service cannot feed a suit hose");
            service.Connected=false;
            service.Coupling=default;
            service.Docked=false;
            Verify(!Accept(service.Write(),out _),"an undocked trike cannot draw from the hold");
            service.Docked=true;
            service.Position=new(1.45f,TrikeModel.Deck,-10.9f);
            Verify(Accept(service.Write(),out pumping) && pumping.Servicing && !pumping.Changed(service),
                "a trike parked across the hold can charge from a reachable reel");
            service.Position.z=-8;
            Verify(!Accept(service.Write(),out _),"a trike outside the hold cannot charge");
            service=pose;
            service.Scope.Active=true;
            Verify(!Accept(service.Write(),out _),"dismount clears the LIFE page");
            pose.Position.x=.15f;
            pose.Rotation=new(0,.70710678f,0,.70710678f);
            Verify(Accept(pose.Write(),out stowed) && !pose.Changed(stowed),"free parking across the deck");
            pose.Rotation=new(1,0,0,0);
            Verify(!Accept(pose.Write(),out _),"upturned trike cannot be docked");
            pose.Rotation=Quaternion.identity;
            pose.Position=Vector3.zero;
            Verify(!Accept(pose.Write(),out _),"cannot claim a deployed trike is docked");
            var stray=new CrewTrikes.Pose { Kind=VehicleKind.Drover,Serial=1,Left=true,Rotation=new(0,1,0,0),Air=300,Charge=2,
                Spot=new Perch { World=3,East=-1234.5678901,North=98765.4321012,Level=12.375f,Pose=new(0,1,0,0) } };
            var far=stray.Write();
            Verify(far.Length==56 && Accept(far,out stowed) && stowed.Left && !stray.Changed(stowed),"one that was left behind travels as a place on its planet, in 56 bytes");
            stray.Spot.East+=.02;
            Verify(stray.Changed(stowed),"and again only when it moves");
            stray.Spot.World=OceanWorld.WorldCount;
            Verify(!Accept(stray.Write(),out _),"not on a world that does not exist");
            stray.Spot.World=3;
            stray.Spot.East=1e9;
            Verify(!Accept(stray.Write(),out _),"nor beyond its poles");
            stray.Spot.East=0;
            stray.Docked=true;
            Verify(!Accept(stray.Write(),out _),"nor in a hold at the same time");
            pose.Docked=false;
            pose.Loaded=true;
            Verify(!Accept(pose.Write(),out _),"unattended trike cannot retain a carried case");
            pose.Riding=true;
            pose.Connected=true;
            pose.Coupling=new(.1f,.26f,.075f);
            pose.Steer=-36;
            pose.Air=483.25f;
            pose.Powered=pose.Headlamp=true;
            pose.Speed=-2.8f;
            pose.Throttle=-.7f;
            pose.Slack=.85f;
            pose.Charge=CargoTrike.BatteryKWh+.01f;
            Verify(!Accept(pose.Write(),out _),"reject excess trike charge");
            pose.Charge=3.8f;
            var packet=pose.Write();
            Verify(Accept(packet,out var riding) && !pose.Changed(riding),"powered trike, lamp, charge, rider, case and air line");
            var route=pose;
            route.NavTarget=new Vector3(0,-3,-21);
            Verify(Accept(route.Write(),out var home) && home.Changed(riding) && !home.Changed(route),
                "navigation follows the owner's moving ramp");
            route.FreightSelected=true;
            route.NavTarget=new Vector3(15000,-6000,14400);
            var nav=route.Write();
            Verify(Accept(nav,out var job) && !job.Changed(route) && job.Changed(home),
                "navigation follows the owner's freight pin");
            nav[^13]=2;
            Verify(!Accept(nav,out _),"reject invalid navigation mode");
            route.NavTarget.z=float.NaN;
            Verify(!Accept(route.Write(),out _),"reject non-finite destination");
            route.NavTarget.z=(float)(5*OceanWorld.Radius);
            Verify(!Accept(route.Write(),out _),"reject remote star as a local marker");
            for(int n=0;n<packet.Length;n++)
                Verify(!Accept(packet[..n],out _),"reject partial trike packet");
            Array.Resize(ref packet,packet.Length+1);
            Verify(!Accept(packet,out _),"reject trike trailing data");
            packet=pose.Write();
            packet[0]|=128;
            Verify(!Accept(packet,out _),"reject NAV data sent as a LIFE sweep");
            var scanning=pose;
            scanning.Scope=new TrikeDash.Scan { Active=true, Count=7, Kind=3, Sweep=359, Range=640, Bearing=66 };
            Verify(scanning.Changed(riding) && Accept(scanning.Write(),out var echo) &&
                !echo.Changed(scanning),"LIFE beam and nearest contact coexist with the rider hose");
            scanning.Connected=false;
            scanning.Slack=0;
            scanning.Coupling=default;
            scanning.Scope.Sweep=0;
            Verify(Accept(scanning.Write(),out echo) && !echo.Changed(scanning),"untethered LIFE page");
            scanning.Scope.Sweep=360;
            Verify(!Accept(scanning.Write(),out _),"reject unwrapped beam angle");
            scanning.Scope.Sweep=0;
            scanning.Scope.Bearing=360;
            Verify(!Accept(scanning.Write(),out _),"reject unwrapped bearing");
            scanning.Scope.Bearing=0;
            scanning.Scope.Range=641;
            Verify(!Accept(scanning.Write(),out _),"reject impossible contact range");
            scanning.Scope.Range=0;
            scanning.Scope.Kind=4;
            Verify(!Accept(scanning.Write(),out _),"reject unknown contact types");
            scanning.Scope.Kind=0;
            Verify(!Accept(scanning.Write(),out _),"no fix cannot have contacts");
            scanning.Scope.Count=0;
            Verify(Accept(scanning.Write(),out echo) && !echo.Changed(scanning),"empty sweep remains active");
            var wet=pose;
            wet.Flood=TrikeFlood.Stage.Leaking;
            Verify(wet.Changed(riding) && Accept(wet.Write(),out var leaking) && !leaking.Changed(wet) && wet.Write().Length==packet.Length,
                "water in the motors costs no extra bytes");
            wet.Flood=TrikeFlood.Stage.Tripped;
            Verify(!Accept(wet.Write(),out _),"flooded motors cannot be under power");
            wet.Powered=false;
            wet.Speed=wet.Throttle=0;
            Verify(Accept(wet.Write(),out leaking) && leaking.Flood==TrikeFlood.Stage.Tripped && leaking.Headlamp,"a rider can wait in a flooded trike");
            pose.Coupling=Vector3.right*(TrikeTether.Reach+1);
            Verify(!Accept(pose.Write(),out _),"line beyond physical reach");
            pose.Coupling=Vector3.right*TrikeTether.Reach;
            pose.Riding=pose.Loaded=false;
            pose.Powered=false;
            pose.Speed=pose.Throttle=0;
            pose.Slack=float.NaN;
            Verify(!Accept(pose.Write(),out _),"reject invalid slack");
            pose.Slack=0;
            Verify(Accept(pose.Write(),out var walking) && !pose.Changed(walking),"taut walking line");
            pose.Air=0;
            Verify(!Accept(pose.Write(),out _),"spent bottle disconnects");
            pose.Air=float.NaN;
            Verify(!Accept(pose.Write(),out _),"invalid oxygen level");
            pose.Air=1;
            pose.Position.x=float.PositiveInfinity;
            Verify(!Accept(pose.Write(),out _),"invalid trike translation");
            pose.Position=default;
            pose.Rotation=default;
            Verify(!Accept(pose.Write(),out _),"invalid trike attitude");
            CheckHose();
            CheckServiceRoute();
        }

        static void CheckHose()
        {
            var hose=new TrikeHose();
            var up=Vector3.up;
            var start=up;
            var belt=start+Vector3.forward*8;
            const float dt=1f/60;
            static bool ClearDeck(Vector3[] points)
            {
                foreach(var p in points) if(p.y<.035f) return false;
                return true;
            }
            Verify(!hose.Curve(start,up,start,up,false,1,dt),"zero-length line rejected");
            Verify(hose.Curve(start,up,belt,up,false,1,dt) && !ClearDeck(hose.Path),
                "long free span would sag through a deck");
            float allowed=hose.Fit(1,0,ClearDeck);
            int mid=hose.Path.Length/2;
            Verify(allowed is >0 and <1 && ClearDeck(hose.Path) && hose.Path[mid].y<.1f,
                "reel clears the deck while retaining slack");
            Verify(hose.Path[0]==start && hose.Path[^1]==belt && hose.Path[1].y>1,
                "couplings stay pinned and leave swivel vertically");
            hose.Curve(start,up,belt,up,false,1,dt);
            Verify(hose.Fit(1,allowed,ClearDeck)==allowed,"still line does not bounce against deck");
            Verify(hose.Fit(1,0,_=>false)<0,"release when even the taut path is blocked");
            static bool ClearRamp(Vector3[] points)
            {
                foreach(var p in points) if(p.y<.05f+.082f*p.z) return false;
                return true;
            }
            hose.Curve(start,up,belt,up,false,1,dt);
            float ramp=hose.Fit(1,0,ClearRamp);
            Verify(ramp>0 && ramp<allowed && ClearRamp(hose.Path),"reel clears the sloping ramp");
            hose.Curve(start,up,belt,up,false,ramp,dt);
            Verify(ClearRamp(hose.Path),"replicated slack also clears the ramp");
            float peak=0;
            for(int i=0;i<60;i++)
            {
                hose.Curve(start,up,belt+Vector3.forward*(i*.02f),up,false,1,dt);
                peak=Mathf.Max(peak,Mathf.Abs(hose.Path[mid].x));
            }
            Verify(peak>.005f && peak<.04f,"motion excites a bounded traveling wave");
            for(int i=0;i<240;i++) hose.Curve(start,up,belt,up,false,1,dt);
            Verify(Mathf.Abs(hose.Path[mid].x)<.0001f,"motion decays after stopping");
        }

        void VerifyGuestTrikeProxy()
        {
            int captain=crew.Me.Aboard;
            var replica=crew.Get<CrewTrikes>();
            var deck=GameObject.Find("Crew trike frame "+captain);
            Verify(deck && !replica.Riding(captain) && replica.TryPose(captain,out var still) && still.Docked,
                "visiting crew sees captain's parked trike");
            var bike=deck.transform.Find("Cargo trike");
            var berth=new Vector3(TrikeModel.ParkX,TrikeModel.Deck,TrikeModel.Berth);
            Verify(bike && (bike.position-berth).sqrMagnitude<.0001f &&
                bike.GetComponent<BoxCollider>().enabled && !deck.transform.Find("Trike traverse") &&
                !bike.Find("Chassis/Steering head/Driving beam").GetComponent<Light>().enabled,
                "crew trike rests on deck with physical contact and unpowered lights");
            VerifyCrewRuts(captain);
        }

        // The captain's trike is only a pose here. Roll it over the ground
        // beside the ship and look for the track that this side must draw.
        void VerifyCrewRuts(int captain)
        {
            var probe=new GameObject("Rolling probe").transform;
            int slot=1+captain, laid=0, ground=0, down=0;
            float deepest=0;
            var up=Quaternion.Inverse(game.Rotation)*Vector3.up;
            // A frame shows each crewmate's trike once and ignores any more. Start
            // a new one for every step of this drive.
            var tracks=crew.Get<CrewTracks>();
            var frame=typeof(CrewTracks).GetField("frame",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
            for(int i=0;i<90;i++)
            {
                if(!Physics.Raycast(new Vector3(10+.1f*i,8,3)+up*6,-up,out var hit,40,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                    !GroundBed.Terrain(hit.collider)) continue;
                ground++;
                var ahead=Vector3.Cross(Vector3.back,hit.normal);
                probe.SetPositionAndRotation(hit.point,Quaternion.LookRotation(ahead,hit.normal));
                frame.SetValue(tracks,-1);
                tracks.Trike(captain,probe,true);
                var land=game.GetComponent<Footprints>();
                if(!land) continue;
                laid=land.Tracks.Count;
                float depth=land.Vehicle(slot)?.Depth(0) ?? 0;
                deepest=Mathf.Max(deepest,depth);
                if(depth>.004f) down++;
            }
            Destroy(probe.gameObject);
            Verify(laid>20 && deepest>.004f,$"a crewmate's wheels press {1000*deepest:F0} mm tracks into this side's ground, {laid} joints, front wheel down on {down} of {ground} steps");
        }

        static bool RemoteService(int peer,bool active)
        {
            var deck=GameObject.Find("Crew trike frame "+peer);
            if(!deck) return false;
            var bike=deck.transform.Find("Cargo trike");
            var plug=bike.Find("Chassis/Trike inlet/Service plug");
            var hose=deck.transform.Find("Service reel/Air hose");
            var screen=bike.Find("Chassis/Steering head/Trike instruments");
            return plug && hose && screen && plug.gameObject.activeInHierarchy==active &&
                hose.GetComponent<MeshRenderer>().enabled==active && screen.gameObject.activeInHierarchy==active;
        }

        IEnumerator ConnectTrikes()
        {
            if(game.Trike is CargoTrike bike)
            {
                bike.ToggleService();
                Verify(bike.Servicing && !bike.Tether.Connected && !bike.Mount(),
                    "docked trike uses the service reel and locks out riding");
            }
            if(!IsHost || Matched)
                yield return Wait("remote service plug, hose and charge gauges visible",()=>RemoteService(Other,true));
            yield return Sync("trikes-connected");
        }

        IEnumerator DisconnectTrikes()
        {
            if(!IsHost) Verify(RemoteService(host,true),"captain's service stays live while a visitor boards");
            yield return Sync("trikes-boarded");
            if(IsHost)
            {
                if(Matched) yield return Wait("boarding releases the visitor's own hose",()=>RemoteService(guest,false));
                game.Trike.ToggleService();
                Verify(!game.Trike.Servicing,"captain releases the hose");
            }
            else yield return Wait("service plug, hose and gauges turn off together",()=>RemoteService(host,false));
            yield return Sync("trikes-disconnected");
        }
    }
}
