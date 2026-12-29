using System;
using System.IO;
using System.IO.Pipes;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Heliopause
{
    internal static class CrewDiscord
    {
        const string ApplicationId="";
        const int MaxFrame=64*1024;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Start()
        {
            if(string.IsNullOrEmpty(ApplicationId) || !FlightSettings.Desktop || FlightSettings.Muted ||
                Environment.GetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT")!=null) return;

            var stop=new CancellationTokenSource();
            Application.quitting+=stop.Cancel;
            bool windows=FlightSettings.Windows;
            new Thread(()=>Run(windows,stop.Token)) { IsBackground=true, Name="Discord presence" }.Start();
        }

        static void Run(bool windows,CancellationToken stop)
        {
            try
            {
                if(Directory.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"heliosphere-farm"))) return;
                using var process=System.Diagnostics.Process.GetCurrentProcess();
                while(!stop.IsCancellationRequested)
                {
                    for(int i=0;i<10 && !stop.IsCancellationRequested;i++)
                    {
                        Stream pipe;
                        try { pipe=Connect(windows,"discord-ipc-"+i); }
                        catch(IOException) { continue; }
                        catch(SocketException) { continue; }
                        catch(TimeoutException) { continue; }
                        catch(UnauthorizedAccessException) { continue; }

                        // A restart can interrupt either half of a frame.
                        try { using(pipe) Play(pipe,process.Id,stop); }
                        catch(Exception) { }
                        break;
                    }
                    if(stop.WaitHandle.WaitOne(60000)) return;
                }
            }
            catch(Exception) { } // Optional desktop integration must never terminate the player.
        }

        static Stream Connect(bool windows,string name)
        {
            if(windows)
            {
                var pipe=new NamedPipeClientStream(".",name,PipeDirection.InOut,PipeOptions.Asynchronous);
                try { pipe.Connect(100); return pipe; }
                catch { pipe.Dispose(); throw; }
            }
            var socket=new Socket(AddressFamily.Unix,SocketType.Stream,ProtocolType.Unspecified);
            try
            {
                socket.Connect(new UnixDomainSocketEndPoint(Path.Combine(Path.GetTempPath(),name)));
                socket.SendTimeout=2000;
                return new NetworkStream(socket,true);
            }
            catch { socket.Dispose(); throw; }
        }

        // https://docs.discord.com/developers/topics/rpc.md
        static void Play(Stream pipe,int pid,CancellationToken stop)
        {
            var writer=new BinaryWriter(pipe,Encoding.UTF8,true);
            void Send(int opcode,byte[] body)
            {
                writer.Write(opcode);
                writer.Write(body.Length);
                writer.Write(body);
            }

            var header=new byte[8];
            bool playing=false;
            void Read(byte[] buffer,bool idle=false)
            {
                for(int offset=0;offset<buffer.Length;)
                {
                    var read=pipe.ReadAsync(buffer,offset,buffer.Length-offset);
                    if(!read.Wait(idle && offset==0 ? Timeout.Infinite : 10000,stop))
                        throw new TimeoutException();
                    if(read.Result==0) throw new EndOfStreamException();
                    offset+=read.Result;
                }
            }

            void Activity(JObject activity,string nonce)
            {
                var request=new JObject {
                    ["cmd"]="SET_ACTIVITY", ["nonce"]=nonce,
                    ["args"]=new JObject { ["pid"]=pid, ["activity"]=activity }
                };
                Send(1,Encoding.UTF8.GetBytes(request.ToString(Formatting.None)));
            }

            Send(0,Encoding.UTF8.GetBytes("{\"v\":1,\"client_id\":\""+ApplicationId+"\"}"));
            try
            {
                while(!stop.IsCancellationRequested)
                {
                    Read(header,playing);
                    int opcode=BitConverter.ToInt32(header,0), length=BitConverter.ToInt32(header,4);
                    if(length<0 || length>MaxFrame) return;
                    var body=new byte[length];
                    Read(body);
                    if(opcode==3) { Send(4,body); continue; }
                    if(opcode!=1) return;
                    string evt=(string)JObject.Parse(Encoding.UTF8.GetString(body))["evt"];
                    if(evt=="ERROR") return;
                    if(playing) continue;
                    if(evt!="READY") return;
                    Activity(new JObject {
                        ["type"]=0, ["assets"]=new JObject { ["large_image"]="bow-shock" }
                    },"1");
                    playing=true;
                }
            }
            finally
            {
                if(playing && stop.IsCancellationRequested)
                    Activity(null,"2");
            }
        }
    }
}
