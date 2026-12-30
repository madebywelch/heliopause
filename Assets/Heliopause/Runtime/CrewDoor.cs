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
        internal const int Layout=5;
        internal int Number,Dock,Terrain;
        // The seat was kept. Go on as before.
        internal bool Resumed;
        internal uint Seed;
        // The host's world time and the weather's fixed distance ahead of it.
        internal double Epoch,Weather;
        // Lattice coordinates the host has already surveyed.
        internal Vector2Int[] Berths;
        internal float[] Ground;

        internal static void Walk(CrewWire w,ref CrewWelcome m)
        {
            w.Int(ref m.Number,1,65535);
            w.Int(ref m.Dock,1,65535);
            w.Flag(ref m.Resumed);
            w.Int(ref m.Terrain,0,ReliefMap.Current);
            w.Number(ref m.Seed);
            const double grain=1d/(1<<20);
            w.Step(ref m.Epoch,0,1e10,grain);
            w.Step(ref m.Weather,0,1e10,grain);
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
                text.Append($"request {CrewRequest.Layout} welcome {CrewWelcome.Layout} ");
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

        sealed class Admission
        {
            internal float Deadline;
            // Null until the greeting has been accepted.
            internal CrewPilot Pilot;
            internal bool Laden;
        }

        // A pilot's place in the session outlives any socket. The host gives
        // the number to one secret and never to another.
        readonly Dictionary<string,int> known=new();
        readonly Dictionary<int,Admission> waiting=new();
        int issued;

        void Knock()
        {
            var hello=new CrewHello { Build=Instruments.BuildNumber,Protocol=Protocol,Name=Name,Secret=Secret(),
                Ship=game.Hull.Id,Call=Active?Math.Min(calls,65535):0 };
            var w=wire.Write();
            w.Bits((byte)Kind.Hello,8);
            CrewHello.Head(w,ref hello);
            CrewHello.Rest(w,ref hello);
            link.Send(0,w.Written);
        }

        void Refuse(int socket,CrewRefusal reason)
        {
            var w=wire.Write();
            w.Bits((byte)Kind.Refusal,8);
            int code=(int)reason;
            w.Int(ref code,0,255);
            string build=Instruments.BuildNumber;
            w.Text(ref build,16);
            link.Send(socket,w.Written);
            link.Dismiss(socket);
            waiting.Remove(socket);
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
                CrewRefusal.Build => $"The host runs build {build}. This is build {Instruments.BuildNumber}.",
                CrewRefusal.Protocol => $"Both games are build {build}, but their networking differs. Use the same download.",
                CrewRefusal.Full => "That session is full.",
                CrewRefusal.Name => "The host did not accept that pilot name.",
                CrewRefusal.Timeout => "The host stopped waiting for this game to finish joining.",
                CrewRefusal.Replaced => "This pilot joined again from another window.",
                _ => $"The host refused this connection. It runs build {build}."
            });
        }

        // Host. Anything malformed before admission costs only that socket.
        void Greet(int socket,Admission pending,byte[] packet)
        {
            var hello=new CrewHello();
            var w=reader.Read(packet,1);
            CrewHello.Head(w,ref hello);
            if(!w.Ok || pending.Pilot!=null) { waiting.Remove(socket); link.Disconnect(socket,"Malformed greeting."); return; }
            if(hello.Build!=Instruments.BuildNumber) { Refuse(socket,CrewRefusal.Build); return; }
            if(hello.Protocol!=Protocol) { Refuse(socket,CrewRefusal.Protocol); return; }
            CrewHello.Rest(w,ref hello);
            if(!w.Finished || hello.Secret==Guid.Empty || ShipType.Find(hello.Ship)==null) { waiting.Remove(socket); link.Disconnect(socket,"Malformed greeting."); return; }
            if(!ValidName(hello.Name)) { Refuse(socket,CrewRefusal.Name); return; }
            double now=Time.unscaledTimeAsDouble;
            using var hash=SHA256.Create();
            string identity=Convert.ToBase64String(hash.ComputeHash(hello.Secret.ToByteArray()));
            bool resumes=known.TryGetValue(identity,out int number) && hello.Call>0 && Find(number)!=null;
            if(resumes && members.TryGetValue(number,out var seated) && seated.Call>=hello.Call) { waiting.Remove(socket); link.Disconnect(socket,"A later call is here."); return; }
            if(number!=0) Evict(number,resumes);

            // The machine and the ground decide how many fit, not a number here.
            int dock=resumes ? Find(number).Dock : CrewLimits.Admits(members.Count+1,work) ? FreeBerth() : -1;
            if(dock<0) { Refuse(socket,CrewRefusal.Full); return; }

            if(number==0) known.Add(identity,number=++issued);
            link.Admit(socket);
            pending.Pilot=resumes ? Find(number) : NewPilot(number,dock,hello.Name);
            pending.Pilot.Ship=hello.Ship;
            var member=new Member(socket) { Call=hello.Call };
            members.Add(number,member);
            pilots.Add(socket,number);
            var sites=LandingSite.Berths;
            member.Roster.Berths=sites.Length;
            var welcome=new CrewWelcome { Number=number,Dock=dock,Resumed=resumes,Seed=seed,Epoch=BinarySystem.Time,Weather=weatherLead,
                Terrain=ReliefMap.Revision,Berths=sites,Ground=CrewGround.Survey() };
            w=large.Write();
            w.Bits((byte)Kind.Welcome,8);
            CrewWelcome.Walk(w,ref welcome);
            Transmit(number,w.Written);
            if(resumes) Reseat(socket,number,now);
        }

        // A landing nobody has and nobody's ship stands on by now.
        int FreeBerth()
        {
            var taken=new HashSet<int>();
            foreach(var pilot in Pilots) taken.Add(pilot.Dock);
            foreach(var other in waiting.Values) if(other.Pilot!=null) taken.Add(other.Pilot.Dock);
            for(int dock=1;;dock++)
            {
                if(dock==LandingSite.Berths.Length && !LandingSite.Extend()) return -1;
                if(!taken.Contains(dock) && !Array.Exists(Pilots,p=>LandingSite.Blocks(dock,p.Frame))) return dock;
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
            if(!Returning) game.SelectTerrain(welcome.Terrain);
            int world=CrewGround.Compare(welcome.Ground,CrewGround.Survey(),out int differing,out float worst);
            if(world>=0)
            {
                if(!Returning) game.SelectTerrain(previous);
                Fail($"{OceanWorld.Name(world)} has different ground on the host. Use the same download.");
                return true;
            }
            if(differing!=0) Debug.Log($"Crew ground matches. {differing} samples differ, at most {worst*1000:F3} mm.");
            if(Returning)
            {
                if(!Resumed(welcome)) Fail("The host did not keep this seat. Join again.");
                return true;
            }
            seed=welcome.Seed;
            Begin(welcome.Number,welcome.Dock,welcome.Epoch,welcome.Weather,welcome.Berths);
            return true;
        }
    }

    public readonly partial struct LandingSite
    {
        internal static Vector2Int[] Berths { get; private set; }=Array.Empty<Vector2Int>();

        internal static bool Blocks(int berth,in CrewFrame ship) => CrewCoordinates.Valid(ship) && !ship.Orbit && ship.World==crew[berth].World &&
            Place.Distance(Place.Of(ship),new Place(ship.World,crew[berth].East,crew[berth].North,crew[berth].Deck))<35;

        // The host has chosen. Fit the same four clearings to the same ground
        // instead of searching for them again.
        internal static LandingSite ForCrew(Vector2Int[] berths,int slot)
        {
            var sites=new LandingSite[berths.Length];
            for(int i=0;i<sites.Length;i++)
                if(!Survey(berths[i].x,berths[i].y,OceanWorld.Height(berths[i].x,berths[i].y),out sites[i],out _))
                    throw new InvalidOperationException($"The host's landing {i} is not clear here.");
            Reserve(sites);
            return Current=sites[slot];
        }
    }
}
