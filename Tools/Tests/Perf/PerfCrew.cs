using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using UnityEngine;
using Debug=UnityEngine.Debug;
using Kind=Heliopause.CrewHost.Kind;

namespace Heliopause
{
    sealed partial class PerfRoute
    {
        // Only the copied performance player calls this from CrewSession.FreshSeed.
        internal static uint? CrewSeed => Wants("four") ? 1u : null;

        // HELIOPAUSE_PERF_JOIN=1 at build and play. Accumulate without logging
        // during admission. Present includes Exchange and Display. Display
        // includes Ship and Suit construction. Guest excludes background I/O.
        internal enum Part { Guest, Tick, Present, Exchange, Display, Ship, Suit }
        static long[,] join;
        static int firstFrame,firstRow;

        internal readonly struct JoinTimer : IDisposable
        {
            readonly Part part;
            readonly long start;
            internal JoinTimer(Part part)
            {
                this.part=part;
                start=Stopwatch.GetTimestamp();
            }
            public void Dispose()
            {
                if(join==null) return;
                int frame=Time.frameCount-firstFrame;
                if((uint)frame<join.GetLength(0))
                    join[frame,(int)part]+=Stopwatch.GetTimestamp()-start;
            }
        }

        void WriteJoin()
        {
            if(join==null) return;
            using var file=new StreamWriter(Path.Combine(Folder,"join.tsv"));
            file.WriteLine("row\t"+string.Join("\t",Enum.GetNames(typeof(Part))));
            // Update already appended its row before the coroutine started.
            // The next row reports this frame's Initialization to PostLateUpdate.
            for(int i=0;i<join.GetLength(0) && firstRow+i<count;i++)
            {
                file.Write(firstRow+i);
                for(int j=0;j<join.GetLength(1);j++)
                    file.Write(FormattableString.Invariant($"\t{join[i,j]*1000d/Stopwatch.Frequency:F4}"));
                file.WriteLine();
            }
            join=null;
        }

        // Use the real host and three loopback links without running three more
        // renderers. Guests fly Swift, exchange snapshots and drain other messages.
        // No guest world simulation, replica requests or guest saves.
        sealed class Guest : IDisposable
        {
            readonly CrewTransport link=new();
            readonly CrewSnapshots frames=new();
            readonly CrewSnapshots.Link channel=new(ordered:true);
            readonly List<CrewSnapshots.Update> news=new();
            readonly CrewPilot[] view=new CrewPilot[4];
            readonly int number;
            readonly CrewFrame origin;
            readonly Vector3 offset;
            readonly double altitude;
            bool ready;
            double due;

            internal Guest(CrewSession crew,int id,bool separate)
            {
                using var timer=new JoinTimer(Part.Guest);
                number=id;
                origin=crew.Me.Frame;
                // Fly above the terrain at each destination, even on a ridge.
                offset=new Vector3(24*(number-2),0,45+(separate?6000*number:0));
                var centre=Place.Of(origin).Tread(origin.Rotation*offset);
                altitude=Math.Max(origin.Altitude,OceanWorld.Height(centre.East,centre.North))+14;
                for(int i=0;i<view.Length;i++) view[i]=new CrewPilot { Peer=i };
                link.Join(crew.Address,crew.Port);
            }

            public void Dispose() => link.Dispose();

            void Greet(int ship)
            {
                var hello=new CrewHello { Build=Instruments.BuildNumber,Protocol=CrewSession.Protocol,
                    Name="Pilot "+number,Ship=ship,Secret=new Guid(number,0,0,new byte[8]) };
                var writer=CrewWire.Writer(256).Write();
                writer.Bits((byte)Kind.Hello,8);
                CrewHello.Head(writer,ref hello);
                CrewHello.Rest(writer,ref hello);
                link.Send(0,writer.Written);
            }

            void Receive(byte[] packet)
            {
                switch((Kind)packet[0])
                {
                    case Kind.Refusal: throw new InvalidOperationException("Crew join refused");
                    case Kind.Welcome:
                        var welcome=new CrewWelcome();
                        var reader=new CrewWire().Read(packet,1);
                        CrewWelcome.Walk(reader,ref welcome);
                        if(!reader.Finished || welcome.Number!=number || welcome.Seed!=CrewSeed)
                            throw new InvalidOperationException($"Expected pilot {number}, got {welcome.Number} seed {welcome.Seed}");
                        var writer=CrewWire.Writer(64).Write();
                        writer.Bits((byte)Kind.Cargo,8);
                        bool landed=false;
                        var cargo=Array.Empty<Shipment>();
                        CrewSession.CrewSeat.Cargo(writer,ref landed,ref cargo);
                        link.Send(0,writer.Written);
                        ready=true;
                        break;
                    case Kind.Snapshot:
                        if(frames.Read(channel,packet,id=>view[id],news)!=CrewSnapshots.Result.Applied)
                            throw new InvalidOperationException("Guest could not read host snapshot");
                        foreach(var update in news)
                        {
                            update.Pilot.Frame=update.Frame;
                            update.Pilot.Heard=true;
                        }
                        break;
                }
            }

            internal void Tick(CrewSession crew)
            {
                using var timer=new JoinTimer(Part.Guest);
                while(link.TryRead(out var e))
                {
                    if(e.Kind==CrewEventKind.Connected) Greet(crew.Me.Ship);
                    else if(e.Kind==CrewEventKind.Data) Receive(e.Payload);
                    else throw new InvalidOperationException($"Pilot {number} {e.Kind} {e.Error}");
                }
                double now=BinarySystem.Time;
                if(!ready || now<due) return;
                due=due+1d/15>now ? due+1d/15 : now+1d/15;
                var f=origin;
                float angle=(float)(now*.5+number);
                var place=Place.Of(origin).Tread(origin.Rotation*(offset+Vector3.right*(3*Mathf.Sin(angle))));
                f.Latitude=place.Latitude;
                f.Longitude=place.Longitude;
                f.Altitude=altitude;
                f.Outside=f.Grounded=f.Floating=false;
                f.Seated=true;
                f.Feet=f.Walking=Vector3.zero;
                f.Facing=Quaternion.identity;
                f.Velocity=origin.Rotation*new Vector3(1.5f*Mathf.Cos(angle),0,0);
                f.Landed=false;
                f.Engine=true;
                f.Drive=f.Output=.35f;
                f.Deck=number;
                f.Epoch=now;
                frames.Observe(number,f);
                if(frames.Unfit!=0) throw new InvalidOperationException("Invalid guest flight");
                var bytes=frames.Write(channel,now,(byte)Kind.Snapshot,0);
                if(bytes.Length>0) link.Send(0,bytes);
                link.Push();
            }
        }

        IEnumerator FourPlayers()
        {
            string state=Setting("CREW","together");
            bool apart=state=="apart",resume=Setting("RESUME_CREW","")!="";
            var crew=game.Crew;
            Leg(resume?"continue host":"new host");
            var clock=Stopwatch.StartNew();
            crew.OpenMenu();
            crew.Name="Pilot 0";
            crew.Address="127.0.0.1";
            if(resume)
            {
                if(!crew.CanContinue) throw new IOException("Host save unavailable");
                crew.Continue();
            }
            else crew.Host();
            while(crew.Me==null || game.AtTitle || game.Boarding || TitleView.Covers)
            {
                if(clock.Elapsed.TotalSeconds>300) throw new TimeoutException("Hosting "+crew.Status);
                yield return null;
            }
            Debug.Log(FormattableString.Invariant($"PERF four {state} resume {resume} boarding_ms {clock.Elapsed.TotalMilliseconds:F1} sync {QualitySettings.vSyncCount} cap {cap}"));
            bool trace=Setting("JOIN","")=="1";
            var buffer=trace?new long[512,Enum.GetNames(typeof(Part)).Length]:null;
            if(trace && Setting("SYNC","")=="1")
                QualitySettings.vSyncCount=Math.Max(1,PictureOptions.Beats(60,Screen.currentResolution.refreshRateRatio.value));
            Leg("prepare host");
            yield return For(4);
            Sit(Expedition.Station.Walking);
            Stand(Ground(new Vector3(10,0,6))+Vector3.up*.05f,-12);
            void Look(float t) => Face(-12+25*Mathf.Sin(t*Mathf.PI/5),-13);
            yield return For(10,Look);
            Leg("host alone");
            yield return For(20,Look);
            if(trace)
                Debug.Log($"PERF join refresh {Screen.currentResolution.refreshRateRatio.value} sync {QualitySettings.vSyncCount} cap {Application.targetFrameRate}");
            Leg("join");
            firstFrame=Time.frameCount;
            firstRow=count;
            join=buffer;
            var guests=new List<Guest>();
            void Fly(float t)
            {
                foreach(var guest in guests) guest.Tick(crew);
                Look(t);
            }
            void Check()
            {
                if(crew.Pilots.Length!=4) throw new InvalidOperationException("Incomplete crew");
                for(int i=1;i<=3;i++)
                {
                    var pilot=crew.Pilot(i);
                    float distance=CrewCoordinates.Distance(crew.Me.Frame,pilot.Frame);
                    double age=BinarySystem.Time-pilot.Frame.Epoch;
                    Debug.Log($"PERF four {state} peer {i} metres {distance:F1} age {age:F3} {crew.TrafficReport(i)}");
                    if(!pilot.Heard || pilot.Away || age>2 || !(apart ? distance>5000 : distance<100))
                        throw new InvalidOperationException("Wrong guest state");
                    for(int j=1;j<i;j++)
                        if(CrewCoordinates.Distance(crew.Pilot(j).Frame,pilot.Frame)<(apart?5000:15))
                            throw new InvalidOperationException("Guests overlap");
                }
            }
            try
            {
                // Reverse admission on Continue. A lost roster would renumber the pilots.
                for(int n=1;n<=3;n++)
                {
                    int id=resume?4-n:n;
                    guests.Add(new Guest(crew,id,apart));
                    clock.Restart();
                    while(crew.Pilot(id)==null)
                    {
                        if(clock.Elapsed.TotalSeconds>30) throw new TimeoutException("Joining pilot "+id);
                        Fly(0);
                        yield return null;
                    }
                }
                yield return For(10,Fly);
                Check();
                Leg("four "+state);
                yield return For(30,Fly);
                Leg("checkpoint");
                WriteJoin();
                Check();
                if(count==Limit) throw new InvalidOperationException("Frame buffer full");
                if(resume) yield break;
                clock.Restart();
                if(!crew.Keep(true)) throw new IOException("Host save failed");
                clock.Stop();
                var file=new FileInfo(Path.Combine(Folder,"save","Crew","Host","Journey.sav"));
                Debug.Log(FormattableString.Invariant($"PERF four {state} save_ms {clock.Elapsed.TotalMilliseconds:F2} bytes {file.Length}"));
                file.CopyTo(Path.Combine(Folder,"host.sav"));
            }
            finally
            {
                foreach(var guest in guests) guest.Dispose();
            }
        }
    }
}
