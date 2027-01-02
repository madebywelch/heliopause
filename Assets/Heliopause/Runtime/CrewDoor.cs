using static Heliopause.CrewHost;
using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace Heliopause
{
    // Two games may share a world only if they would work out the same one.
    // Everything that proves it, or says why not, is here.
    internal enum CrewRefusal : byte { Build, Protocol, Full, Name, Timeout, Replaced }

    // The build and protocol come first and keep this shape for good, so any
    // later version can still tell an older one what is wrong.
    internal struct CrewHello
    {
        internal string Build;
        internal uint Protocol;
        internal string Name;
        // Proves a returning pilot is the same one. Sent here and nowhere
        // else. Never put it in a roster, a log or a save.
        internal Guid Secret;
        internal int Ship;
        // Zero for a new visit. A game that still has the world and only lost
        // its line counts its calls. A call that was given up can be the last to
        // arrive, and must not take the seat from a later one.
        internal int Call;

        internal static void Head(CrewWire w,ref CrewHello h)
        {
            w.Text(ref h.Build,16);
            w.Number(ref h.Protocol);
        }

        internal static void Rest(CrewWire w,ref CrewHello h)
        {
            w.Text(ref h.Name,80);
            w.Id(ref h.Secret);
            w.Int(ref h.Ship,0,255);
            w.Int(ref h.Call,0,65535);
        }
    }

    internal struct CrewWelcome
    {
        internal const int Layout=14;
        // Six bytes per berth, up to 4095, plus the ground survey and header.
        internal const int Capacity=32*1024;
        internal static Quest StartingQuest(Quest pin) => pin switch
        {
            Quest.Room or Quest.Furnace or Quest.Graphite or Quest.Power or Quest.Steel or Quest.Lamp or
                Quest.Copper or Quest.Canister or Quest.Oil => pin,
            _ when pin>Quest.Ridge && pin!=Quest.Nose && QuestBits.Available(pin) => pin,
            _ => Quest.Iron
        };

        internal int Number,Dock,Terrain,QuestPin,GravityRevision;
        // The seat was kept. Go on as before.
        internal bool Resumed, Creative;
        // The graphite beside the first landing. Both must dig in the same rock.
        internal bool BaySchist, StandingSchist;
        internal uint Seed;
        // The host's world time and the weather's fixed offset from it.
        internal double Epoch,Weather;
        // Lattice coordinates the host has already surveyed.
        internal Vector2Int[] Berths;
        internal float[] Ground;

        internal static void Walk(CrewWire w,ref CrewWelcome m)
        {
            w.Int(ref m.Number,1,65535);
            w.Int(ref m.Dock,1,65535);
            w.Flag(ref m.Resumed);
            w.Flag(ref m.Creative);
            w.Flag(ref m.BaySchist);
            // Keep three bits on the wire even as more terrain revisions ship.
            w.Int(ref m.Terrain,0,7);
            if(m.Terrain>ReliefMap.Current) { w.Refuse(); return; }
            if(m.Terrain is 2 or 3) w.Flag(ref m.StandingSchist);
            w.Number(ref m.Seed);
            const double grain=1d/(1<<20);
            w.Step(ref m.Epoch,0,1e10,grain);
            // A restored sky can lag the world clock. Keep the magnitude
            // separate so the full range still fits the precision of a double.
            double offset=Math.Abs(m.Weather);
            bool behind=m.Weather<0;
            w.Step(ref offset,0,1e10,grain);
            w.Flag(ref behind);
            if(w.Reading) m.Weather=behind ? -offset : offset;
            int berths=w.Reading?0:m.Berths.Length;
            w.Int(ref berths,2,4095);
            if(!w.Ok) return;
            if(m.Dock>=berths) { w.Refuse(); return; }
            if(w.Reading)
            {
                m.Berths=new Vector2Int[berths];
                m.Ground=new float[CrewGround.Samples*OceanWorld.WorldCount];
            }
            for(int i=0;i<m.Berths.Length;i++) CrewSession.CrewSeat.Berth(w,ref m.Berths[i]);
            for(int i=0;i<m.Ground.Length;i++) w.Raw(ref m.Ground[i]);
            w.Int(ref m.QuestPin,0,(int)Quest.Breath);
            w.Int(ref m.GravityRevision,0,BinarySystem.CurrentGravity);
        }
    }

    // Untouched ground is never sent, so both machines must compute the same
    // hills. Compare heights rather than a hash of them. A difference in the
    // last bit is harmless, and only a height can say how far apart they are.
    internal static class CrewGround
    {
        internal const int Samples=64;
        internal const float Tolerance=.01f;

        internal static float[] Survey()
        {
            var heights=new float[Samples*OceanWorld.WorldCount];
            for(int i=0;i<heights.Length;i++)
            {
                uint h=unchecked((uint)(i+1)*2654435761u);
                h^=h>>15;
                uint k=unchecked(h*2246822519u);
                heights[i]=OceanWorld.IntactHeight(i/Samples,OceanWorld.Spacing*((int)(h&0xfffff)-0x80000),
                    OceanWorld.Spacing*((int)(k>>11)-0x100000),0);
            }
            return heights;
        }

        // The first world whose ground differs, or -1. Differing counts the
        // samples that are not identical but close enough to stand on.
        internal static int Compare(float[] theirs,float[] ours,out int differing,out float worst)
        {
            differing=0;
            worst=0;
            for(int i=0;i<ours.Length;i++)
            {
                float gap=Math.Abs(theirs[i]-ours[i]);
                if(!(gap<=Tolerance)) { worst=gap; return i/Samples; }
                if(gap>0) differing++;
                worst=Math.Max(worst,gap);
            }
            return -1;
        }
    }

    internal sealed partial class CrewHost
    {
        internal bool Creative;
        readonly CrewWire reader=new(),large=CrewWire.Writer(CrewWelcome.Capacity);

        sealed class Admission
        {
            internal double Deadline;
            // Null until the greeting has been accepted.
            internal CrewPilot Pilot;
            internal bool Laden;
        }

        // A pilot's place in the session outlives any socket. The host gives
        // the number to one secret and never to another.
        readonly Dictionary<string,int> known=new();
        readonly Dictionary<int,Admission> waiting=new();
        int issued;
        internal CrewGroundBook GroundAccounts;

        internal interface Landings
        {
            Vector2Int[] Sites { get; }
            bool Extend();
            bool BuiltOver(int dock);
            bool Blocks(int dock,in CrewFrame frame);
            int Terrain { get; }
            float[] Survey();
        }

        internal void Connected(int socket,double now) => waiting[socket]=new Admission { Deadline=now+JoinTimeout };
        internal bool AwaitingHello(int socket) => waiting.TryGetValue(socket,out var pending) && pending.Pilot==null;

        internal bool ReadyForFrames(int socket,out CrewPilot joining)
        {
            joining=null;
            if(!waiting.TryGetValue(socket,out var pending)) return true;
            joining=pending.Pilot;
            return pending.Laden;
        }

        void Refuse(int socket,CrewRefusal reason,string guestBuild=null)
        {
            waiting.Remove(socket);
            output.Refuse(socket,reason,guestBuild);
        }

        // Host. Anything malformed before admission costs only that socket.
        internal void Greet(int socket,byte[] packet,string build,uint protocol,double work,double upload,
            uint seed,double epoch,double weatherLead,Landings land,Quest pin,double now)
        {
            var pending=waiting[socket];
            if(packet[0]!=(byte)Kind.Hello) { waiting.Remove(socket); output.Reject(socket,"Malformed greeting."); return; }
            var hello=new CrewHello();
            var w=reader.Read(packet,1);
            CrewHello.Head(w,ref hello);
            if(!w.Ok || pending.Pilot!=null) { waiting.Remove(socket); output.Reject(socket,"Malformed greeting."); return; }
            if(hello.Build!=build) { Refuse(socket,CrewRefusal.Build,hello.Build); return; }
            if(hello.Protocol!=protocol) { Refuse(socket,CrewRefusal.Protocol); return; }
            CrewHello.Rest(w,ref hello);
            if(!w.Finished || hello.Secret==Guid.Empty || ShipType.Find(hello.Ship)==null) { waiting.Remove(socket); output.Reject(socket,"Malformed greeting."); return; }
            if(!ValidName(hello.Name)) { Refuse(socket,CrewRefusal.Name); return; }
            using var hash=SHA256.Create();
            string identity=Convert.ToBase64String(hash.ComputeHash(hello.Secret.ToByteArray()));
            bool resumes=known.TryGetValue(identity,out int number) && hello.Call>0 && Find(number)!=null;
            if(resumes && members.TryGetValue(number,out var seated) && seated.Call>=hello.Call) { waiting.Remove(socket); output.Reject(socket,"A later call is here."); return; }
            if(number!=0) Evict(number,resumes);

            // The machine and the ground decide how many fit, not a number here.
            int dock=resumes ? Find(number).Dock : CrewLimits.Admits(members.Count+1,work,upload,server:Find(0)==null) ? FreeBerth(land) : -1;
            if(dock<0) { Refuse(socket,CrewRefusal.Full); return; }

            if(number==0)
            {
                known.Add(identity,number=++issued);
                GroundAccounts?.Admit(identity,number);
            }
            var sites=land.Sites;
            var welcome=new CrewWelcome { Number=number,Dock=dock,Resumed=resumes,Creative=Creative,BaySchist=Strata.BaySchist,StandingSchist=Strata.StandingSchist,Seed=seed,Epoch=epoch,Weather=weatherLead,
                QuestPin=(int)pin,GravityRevision=BinarySystem.GravityRevision,Terrain=land.Terrain,Berths=sites,Ground=land.Survey() };
            w=large.Write();
            w.Bits((byte)Kind.Welcome,8);
            CrewWelcome.Walk(w,ref welcome);
            if(!w.Ok)
            {
                waiting.Remove(socket);
                output.Reject(socket,"Could not encode the crew welcome.");
                return;
            }
            output.Admit(socket);
            // A cold guest builds the world before sending cargo and its first pose.
            pending.Deadline=now+LoadTimeout;
            pending.Pilot=resumes ? Find(number) : NewPilot(number,dock,hello.Name);
            if(!resumes) pending.Pilot.GuestKey=hello.Name;
            pending.Pilot.Ship=hello.Ship;
            var member=new Member(socket) { Call=hello.Call };
            members.Add(number,member);
            pilots.Add(socket,number);
            member.Roster.Berths=sites.Length;
            Transmit(member,w.Written);
            if(resumes) Reseat(socket,number);
        }

        // A landing nobody has and nobody's ship stands on by now.
        int FreeBerth(Landings land)
        {
            var taken=new HashSet<int>();
            foreach(var pilot in Pilots) taken.Add(pilot.Dock);
            foreach(var other in waiting.Values) if(other.Pilot!=null) taken.Add(other.Pilot.Dock);
            for(int dock=1;;dock++)
            {
                if(dock==land.Sites.Length && !land.Extend()) return -1;
                if(!taken.Contains(dock) && !land.BuiltOver(dock) && !Array.Exists(Pilots,p=>land.Blocks(dock,p.Frame))) return dock;
            }
        }

        // The same pilot is back on a new socket, perhaps before the old one
        // has noticed it is dead. The new connection wins at once.
        void Evict(int number,bool stays)
        {
            if(members.TryGetValue(number,out var old))
            {
                int socket=old.Socket;
                Release(socket,number);
                Refuse(socket,CrewRefusal.Replaced);
            }
            if(!stays && Find(number)!=null) Dropped(number);
        }
    }

    public sealed partial class CrewSession
    {
        static uint protocol;

        // Everything two builds must agree on to understand each other. Trees
        // that share a build number but not their channels refuse by name.
        internal static uint Protocol
        {
            get
            {
                if(protocol!=0) return protocol;
                var text=new StringBuilder();
                text.Append($"worlds {OceanWorld.WorldCount} roster {CrewSeat.Layout} frame {CrewFrame.Layout} ");
                text.Append($"request {CrewRequest.Layout} welcome {CrewWelcome.Layout} gravity {BinarySystem.DefaultGravity} ");
                text.Append($"cargo {CargoLayout} ");
                foreach(var ship in ShipType.All) text.Append($"ship {ship.Id} {ship.Name} ");
                text.Append($"snapshot {CrewSnapshots.Layout} {CrewChange.Layout} ");
                // The last row of the ephemeris follows from every mass, the start
                // and the integrator. Both ends must stand under the same sky.
                for(int i=0;i<OceanWorld.WorldCount;i++)
                    text.Append($"body {BitConverter.DoubleToInt64Bits(OceanWorld.RadiusOf(i))} {BitConverter.DoubleToInt64Bits(OceanWorld.Mu(i))} ");
                foreach(double value in Ephemeris.Last) text.Append($"sky {BitConverter.DoubleToInt64Bits(value)} ");
                foreach(var row in Contract) text.Append(FormattableString.Invariant($"{row.Name} {row.Flow} {row.Writer} {row.Version} {row.Reach} "));
                uint hash=2166136261;
                foreach(char c in text.ToString()) hash=unchecked((hash^c)*16777619);
                return protocol=Math.Max(1,hash);
            }
        }

        // Test players on one Mac share stored preferences. The fixture gives
        // each its own shelf. Everyone else uses the empty one.
        internal string Shelf="";

        // One secret per host. No host can use it to pose as this pilot
        // anywhere else.
        Guid Secret()
        {
            string key=Prefs+Shelf+"Secret."+Address;
            if(Guid.TryParseExact(PlayerPrefs.GetString(key,""),"N",out var known) && known!=Guid.Empty) return known;
            Span<byte> bytes=stackalloc byte[16];
            RandomNumberGenerator.Fill(bytes);
            var made=new Guid(bytes);
            PlayerPrefs.SetString(key,made.ToString("N"));
            PlayerPrefs.Save();
            return made;
        }

        void Knock()
        {
            // Keep the old guest key between visits. The first cargo carries
            // any different display name before the host admits this seat.
            string key=typedName?.Trim();
            if(!ValidName(key))
            {
                key=PlayerPrefs.GetString(Prefs+"GuestKey","");
                if(!ValidName(key))
                {
                    key="Pilot "+Guid.NewGuid().ToString("N").Substring(0,8);
                    PlayerPrefs.SetString(Prefs+"GuestKey",key);
                }
            }
            var hello=new CrewHello { Build=Instruments.BuildNumber,Protocol=Protocol,Name=key,Secret=Secret(),
                Ship=game.Hull.Id,Call=Active?Math.Min(calls,65535):0 };
            var w=wire.Write();
            w.Bits((byte)Kind.Hello,8);
            CrewHello.Head(w,ref hello);
            CrewHello.Rest(w,ref hello);
            sentName=Active?null:hello.Name;
            link.Send(0,w.Written);
        }

        internal static string UpdateAdvice(string host,string guest,bool hosting)
        {
            if(!uint.TryParse(host,out uint h) || !uint.TryParse(guest,out uint g) || h==g)
                return "Both players need the same download.";
            if(hosting) return h<g ? "Update your game to let your friend join." : "Your friend needs to update the game to join.";
            return h<g ? "The host needs to update the game." : "Update your game to join.";
        }

        void CrewHost.Output.Refuse(int socket,CrewRefusal reason,string guestBuild)
        {
            var w=wire.Write();
            w.Bits((byte)Kind.Refusal,8);
            int code=(int)reason;
            w.Int(ref code,0,255);
            string build=Instruments.BuildNumber;
            w.Text(ref build,16);
            link.Send(socket,w.Written);
            link.Dismiss(socket);
            if(Me!=null && reason is CrewRefusal.Build or CrewRefusal.Protocol)
            {
                Status=UpdateAdvice(build,guestBuild,true);
                game.CrewNotice(Status);
            }
            Debug.Log($"Crew join refused. {reason}.");
        }

        void Refused(byte[] packet)
        {
            var w=reader.Read(packet,1);
            int code=0;
            string build="";
            w.Int(ref code,0,255);
            w.Text(ref build,16);
            Fail(!w.Ok ? "The host refused this connection." : (CrewRefusal)code switch
            {
                CrewRefusal.Build => $"Different builds. Host {build}, yours {Instruments.BuildNumber}.\n{UpdateAdvice(build,Instruments.BuildNumber,false)}",
                CrewRefusal.Protocol => $"Build {build} matches but the networking differs.\nInstall the same download on both computers.",
                CrewRefusal.Full => "That session is full.\nTry again later or host a session.",
                CrewRefusal.Name => "The host did not accept that pilot name.",
                CrewRefusal.Timeout => "The host stopped waiting for this game to finish joining.",
                CrewRefusal.Replaced => "This pilot joined again from another window.",
                _ => $"The host refused this connection. It runs build {build}."
            });
        }

        Vector2Int[] CrewHost.Landings.Sites => LandingSite.Berths;
        bool CrewHost.Landings.Extend() => LandingSite.Extend();
        bool CrewHost.Landings.BuiltOver(int dock)
        {
            var site=LandingSite.Berths[dock];
            return Homes.Occupied(LandingSite.Host.World,site.x,site.y,28);
        }
        bool CrewHost.Landings.Blocks(int dock,in CrewFrame frame) => LandingSite.Blocks(dock,frame);
        int CrewHost.Landings.Terrain => ReliefMap.Revision;
        float[] CrewHost.Landings.Survey() => CrewGround.Survey();

        void CrewHost.Output.Admit(int socket) => link.Admit(socket);
        void CrewHost.Output.Reject(int socket,string reason) => link.Disconnect(socket,reason);

        // Guest. Nothing starts until the ground is known to match.
        bool Welcomed(byte[] packet)
        {
            var welcome=new CrewWelcome();
            var w=reader.Read(packet,1);
            CrewWelcome.Walk(w,ref welcome);
            if(!w.Finished) return false;
            if(expectedSeed.HasValue && welcome.Seed!=expectedSeed)
            {
                Fail("The host started a different crew flight.");
                return true;
            }
            int previous=ReliefMap.Revision;
            // A reconnect keeps the running world. A first visit can change
            // the title's terrain, but never reinterpret a saved flight.
            if(Returning ? welcome.Terrain!=previous : !GuestFlight(welcome,Saved(false),out coming))
            {
                Fail("This crew flight belongs to a different version of Vesper.");
                return true;
            }
            // A different host address may have issued a new seat in the
            // same flight. Only the original seat can check its receipts.
            if(!Returning && coming!=null && coming.Stay.PrinterPilot!=0 && coming.Stay.PrinterPilot!=welcome.Number)
            {
                Fail("Use the original host address to rejoin as the same pilot.");
                return true;
            }
            if(!Returning) game.SelectTerrain(welcome.Terrain);
            int world=CrewGround.Compare(welcome.Ground,CrewGround.Survey(),out int differing,out float worst);
            if(world>=0)
            {
                if(!Returning) game.SelectTerrain(previous);
                Fail($"{OceanWorld.Name(world)} has different ground on the host. Use the same download.");
                return true;
            }
            if(differing!=0) Debug.Log($"Crew ground matches. {differing} samples differ, at most {worst*1000:F3} mm.");
            if(!UseGravity(welcome.GravityRevision))
            {
                Fail("This crew flight belongs to a different version of Vesper.");
                return true;
            }
            if(Returning)
            {
                if(!Resumed(welcome)) Fail("The host did not keep this seat. Join again.");
                return true;
            }
            core.Creative=welcome.Creative;
            seed=welcome.Seed;
            Strata.StandingSchist=welcome.StandingSchist;
            Begin(welcome.Number,welcome.Dock,welcome.Epoch,welcome.Weather,welcome.Berths,welcome.BaySchist);
            // Start together without granting personal ore, equipment or points.
            // A returning pilot keeps the quest chosen on their own flight.
            if(coming==null && !core.Creative && game.Hull==ShipType.Swift)
                game.QuestPin=CrewWelcome.StartingQuest((Quest)welcome.QuestPin);
            return true;
        }
    }

    public readonly partial struct LandingSite
    {
        internal static Vector2Int[] Berths { get; private set; }=Array.Empty<Vector2Int>();

        // Ride moves the local frame to the captain but Current stays with the parked ship.
        internal static LandingSite ForDeck(CrewSession session)
        {
            if(!session.Visiting) return Current;
            int dock=session.Pilot(session.Me.Aboard)?.Dock??-1;
            return (uint)dock<Berths.Length?crew[dock]:default;
        }

        internal static bool Blocks(int berth,in CrewFrame ship) => CrewCoordinates.Valid(ship) && !ship.Orbit && ship.World==crew[berth].World &&
            Place.Distance(Place.Of(ship),new Place(ship.World,crew[berth].East,crew[berth].North,crew[berth].Deck))<35;

        // A guest needs poses only for Host and Current. Keep every other
        // footprint in host order for Clear, scenery claims and later Add.
        // Occupied uses the same default heading as Survey. A zero normal
        // keeps an unfitted reservation from passing as a valid landing.
        internal static LandingSite ForCrew(Vector2Int[] berths,int slot)
        {
            var sites=new LandingSite[berths.Length];
            for(int i=0;i<sites.Length;i++)
            {
                var at=berths[i];
                if(i!=0 && i!=slot)
                    sites[i]=new LandingSite(OceanWorld.World,at.x,at.y,0,Vector3.zero);
                else if(!Survey(at.x,at.y,OceanWorld.Height(at.x,at.y),out sites[i],out _))
                    throw new InvalidOperationException($"The host's landing {i} is not clear here.");
            }
            Reserve(sites);
            return Current=sites[slot];
        }
    }
}
