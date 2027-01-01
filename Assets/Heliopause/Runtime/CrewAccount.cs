using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Heliopause
{
    internal interface ICrewRefreshStore
    {
        string Load(string issuer);
        void Replace(string issuer,string token);
        void Clear(string issuer);
    }

    internal sealed class CrewMemoryRefreshStore : ICrewRefreshStore
    {
        readonly Dictionary<string,string> tokens=new();
        public string Load(string issuer) => tokens.TryGetValue(issuer,out var token)?token:null;
        public void Replace(string issuer,string token) => tokens[issuer]=token;
        public void Clear(string issuer) => tokens.Remove(issuer);
    }

#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
    // Ad hoc player signatures change on update. Let the same Apple-signed tool
    // own the login Keychain item across builds. This protects per user, not per app.
    internal sealed class CrewMacRefreshStore : ICrewRefreshStore
    {
        readonly CrewMemoryRefreshStore memory=new();

        static string Item(string issuer) =>
            "-s com.madebywelch.heliopause.refresh -a "+Convert.ToBase64String(Encoding.UTF8.GetBytes(issuer));

        // security -i accepts one command on stdin (4096 byte line buffer).
        // Only fixed words and base64 enter the pipe. No shell, secrets in argv or files.
        static (int? status,string output) Run(string command)
        {
            if(command.Length>4094) return default;
            try
            {
                using var tool=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("/usr/bin/security","-i -q")
                {
                    UseShellExecute=false,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true
                });
                tool.StandardInput.WriteLine(command);
                tool.StandardInput.Close();
                if(!tool.WaitForExit(1000))
                {
                    tool.Kill();
                    return default;
                }
                return (tool.ExitCode,tool.ExitCode==0?tool.StandardOutput.ReadLine():null);
            }
            catch(Exception) { return default; } // A locked or unavailable Keychain leaves this session usable.
        }

        public string Load(string issuer)
        {
            string cached=memory.Load(issuer);
            if(cached!=null) return cached;
            string encoded=Run("find-generic-password -w "+Item(issuer)).output;
            if(string.IsNullOrEmpty(encoded)) return null;
            try { return Encoding.UTF8.GetString(Convert.FromBase64String(encoded)); }
            catch(FormatException) { return null; }
        }

        public void Replace(string issuer,string token)
        {
            memory.Replace(issuer,token);
            Run("add-generic-password -U "+Item(issuer)+" -w "+Convert.ToBase64String(Encoding.UTF8.GetBytes(token)));
        }

        public void Clear(string issuer)
        {
            memory.Clear(issuer);
            // security returns the low byte of errSecItemNotFound (-25300).
            const int NotFound=44;
            int? status=Run("delete-generic-password "+Item(issuer)).status;
            if(status!=0 && status!=NotFound) throw new IOException();
        }
    }
#elif UNITY_STANDALONE_WIN && !UNITY_EDITOR
    internal sealed class CrewWindowsRefreshStore : ICrewRefreshStore
    {
        // WinCred CREDENTIALW. LocalMachine persists across logons for this user only.
        const uint Generic=1,LocalMachine=2,MaxBlobBytes=5*512;
        const int NotFound=1168;
        static string Target(string issuer) => "Heliopause/refresh/"+issuer;

        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        struct Credential
        {
            public uint flags,type;
            public string target;
            public IntPtr comment;
            public uint writtenLow,writtenHigh,size;
            public IntPtr blob;
            public uint persist,count;
            public IntPtr attributes,alias,user;
        }

        [DllImport("advapi32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern bool CredReadW(string target,uint type,uint flags,out IntPtr credential);
        [DllImport("advapi32.dll",ExactSpelling=true)]
        static extern void CredFree(IntPtr credential);
        [DllImport("advapi32.dll",ExactSpelling=true)]
        static extern bool CredWriteW(ref Credential credential,uint flags);
        [DllImport("advapi32.dll",CharSet=CharSet.Unicode,ExactSpelling=true,SetLastError=true)]
        static extern bool CredDeleteW(string target,uint type,uint flags);

        public string Load(string issuer)
        {
            if(!CredReadW(Target(issuer),Generic,0,out var ptr)) return null;
            try
            {
                var c=Marshal.PtrToStructure<Credential>(ptr);
                if(c.blob==IntPtr.Zero || c.size==0 || c.size>MaxBlobBytes || c.size%2!=0) return null;
                return Marshal.PtrToStringUni(c.blob,(int)c.size/2);
            }
            finally { CredFree(ptr); }
        }

        public void Replace(string issuer,string token)
        {
            if(token.Length>MaxBlobBytes/2) return;
            var pinned=GCHandle.Alloc(token,GCHandleType.Pinned);
            try
            {
                var c=new Credential { type=Generic,target=Target(issuer),persist=LocalMachine,
                    size=(uint)token.Length*2,blob=pinned.AddrOfPinnedObject() };
                // A disabled vault must still allow this session to play.
                CredWriteW(ref c,0);
            }
            finally { pinned.Free(); }
        }

        public void Clear(string issuer)
        {
            if(!CredDeleteW(Target(issuer),Generic,0) && Marshal.GetLastWin32Error()!=NotFound)
                throw new IOException();
        }
    }
#endif

    // RFC 8252 sections 7.3 and 8.1. Only the title menu owns this grant.
    internal sealed class CrewAccount
    {
        const string Hint="Sign in through your browser.";
#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
        static readonly ICrewRefreshStore DefaultStore=new CrewMacRefreshStore();
#elif UNITY_STANDALONE_WIN && !UNITY_EDITOR
        static readonly ICrewRefreshStore DefaultStore=new CrewWindowsRefreshStore();
#else
        static readonly ICrewRefreshStore DefaultStore=new CrewMemoryRefreshStore();
#endif
        readonly ICrewRefreshStore store;

        internal CrewAccount(ICrewRefreshStore store=null) => this.store=store??DefaultStore;

        CancellationTokenSource attempt;
        string access,refresh,issuer;
        internal bool SignedIn => access!=null || refresh!=null;
        internal string PilotName { get; private set; }
        internal bool Starting { get; private set; }
        internal bool SuggestName { get; private set; }

        // Keep both values in one issuer-specific vault item. Older items contain
        // just the opaque refresh token. No account data goes into PlayerPrefs.
        void Restore(string saved)
        {
            if(string.IsNullOrEmpty(saved)) return;
            int split=saved.IndexOf('\n');
            if(split==0) return;
            refresh=split<0?saved:saved.Substring(0,split);
            string name=split<0?null:saved.Substring(split+1);
            SuggestName=name=="";
            PilotName=CrewHost.ValidName(name)?name:null;
        }
        internal bool Waiting => attempt!=null;
        internal string Note { get; private set; }=Hint;

        internal void Cancel()
        {
            var old=attempt;
            attempt=null;
            Note=Hint;
            old?.Cancel();
        }

        static HttpClient Client(string endpoint) => new HttpClient(new HttpClientHandler
            {
                AllowAutoRedirect=false,UseCookies=false,UseProxy=!new Uri(endpoint).IsLoopback
            })
            { MaxResponseContentBufferSize=16384,Timeout=TimeSpan.FromSeconds(15) };

        internal void SignOut()
        {
            access=null;
            Cancel();
            if(issuer==null) return;
            // Revoke the current grant even when the vault refused the last write.
            string token=refresh;
            PilotName=null;
            SuggestName=false;
            refresh=null;
            Forget();
            if(token!=null) _=Revoke(issuer+"/api/auth/oauth2/",token);
        }

        void Forget()
        {
            try { store.Clear(issuer); }
            catch(IOException)
            {
#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
                Note="Could not clear saved sign-in. Check Keychain.";
#else
                Note="Could not clear saved sign-in. Check Windows Credential Manager.";
#endif
            }
        }

        // RFC 7009. A late response must never change the next sign-in.
        static async Task Revoke(string endpoint,string token)
        {
            try
            {
                using var http=Client(endpoint);
                using var form=new FormUrlEncodedContent(new Dictionary<string,string>
                {
                    ["client_id"]="heliopause",["token"]=token,["token_type_hint"]="refresh_token"
                });
                using var response=await http.PostAsync(endpoint+"revoke",form);
            }
            catch(Exception) { } // Offline sign-out still forgets the grant. Never log request data.
        }

        static string Issuer()
        {
            string local=Environment.GetEnvironmentVariable("HELIOPAUSE_ACCOUNT_ISSUER");
            if(string.IsNullOrEmpty(local))
                return "https://"+JObject.Parse(Resources.Load<TextAsset>("CrewIssuer").text)["host"];
            var uri=new Uri(local);
            if(uri.Scheme!="http" || uri.Host!="127.0.0.1" || uri.Port==0 || local!=uri.GetLeftPart(UriPartial.Authority))
                throw new InvalidOperationException();
            return local;
        }

        static string Encode(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+','-').Replace('/','_');
        static string RandomValue()
        {
            using var random=RandomNumberGenerator.Create();
            var bytes=new byte[32];
            random.GetBytes(bytes);
            return Encode(bytes);
        }

        // Launcher 6 closes a private stdin pipe after one base64url code.
        // The environment carries only a marker. Direct starts never touch stdin.
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        [DllImport("kernel32.dll",ExactSpelling=true)]
        static extern IntPtr GetStdHandle(int kind);
        [DllImport("kernel32.dll",ExactSpelling=true)]
        static extern uint GetFileType(IntPtr handle);
        [DllImport("kernel32.dll",ExactSpelling=true)]
        static extern bool PeekNamedPipe(IntPtr pipe,IntPtr buffer,uint size,IntPtr read,out uint available,IntPtr left);
        [DllImport("kernel32.dll",ExactSpelling=true)]
        static extern bool ReadFile(IntPtr file,[Out] byte[] buffer,uint size,out uint read,IntPtr overlapped);
#endif

        static string ReadCode()
        {
            var bytes=new byte[43];
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            // A GUI player has no console. Borrow the redirected process handle directly.
            const int StdInput=-10;
            const uint Pipe=3;
            var input=GetStdHandle(StdInput);
            if(GetFileType(input)!=Pipe) return null;
            // The launcher writes all 43 bytes at once. Never leave a blocked reader
            // behind if the writer stays open after the handoff deadline.
            var timer=System.Diagnostics.Stopwatch.StartNew();
            while(true)
            {
                if(!PeekNamedPipe(input,IntPtr.Zero,0,IntPtr.Zero,out uint available,IntPtr.Zero)) return null;
                if(available>=bytes.Length) break;
                if(timer.ElapsedMilliseconds>=5000) return null;
                Thread.Sleep(20);
            }
            if(!ReadFile(input,bytes,(uint)bytes.Length,out uint count,IntPtr.Zero) || count!=bytes.Length) return null;
#else
            using var input=Console.OpenStandardInput();
            for(int i=0;i<bytes.Length;i++)
            {
                int value=input.ReadByte();
                if(value<0) return null;
                bytes[i]=(byte)value;
            }
#endif
            foreach(byte b in bytes)
                if(!(b>='a' && b<='z' || b>='A' && b<='Z' || b>='0' && b<='9' || b=='-' || b=='_'))
                    return null;
            return Encoding.ASCII.GetString(bytes);
        }

        internal async void Resume()
        {
            const string marker="HELIOPAUSE_GAME_CODE_STDIN";
            bool launcher=Environment.GetEnvironmentVariable(marker)=="1";
            if(launcher) Environment.SetEnvironmentVariable(marker,null);
            Starting=true;
            using var current=new CancellationTokenSource(TimeSpan.FromSeconds(20));
            attempt=current;
            Note="Checking sign-in…";
            try
            {
                issuer=Issuer();
                var read=launcher?Task.Run(ReadCode):null;
                string saved=await Task.Run(()=>store.Load(issuer));
                current.Token.ThrowIfCancellationRequested();
                Restore(saved);
                if(!launcher)
                {
                    if(refresh!=null && !await Exchange(issuer+"/api/auth/oauth2/",new Dictionary<string,string>
                    {
                        ["grant_type"]="refresh_token",["refresh_token"]=refresh
                    },current.Token))
                    {
                        current.Token.ThrowIfCancellationRequested();
                        refresh=PilotName=null;
                        SuggestName=false;
                        Forget();
                    }
                    return;
                }
                bool local=issuer.StartsWith("http://127.0.0.1:",StringComparison.Ordinal);
                if(local) Debug.Log("Launcher sign-in: waiting for pipe.");
                if(await Task.WhenAny(read,Task.Delay(5000,current.Token))!=read) return;
                string code=await read;
                current.Token.ThrowIfCancellationRequested();
                if(code==null) return;
                if(local) Debug.Log("Launcher sign-in: starting exchange.");
                await Exchange(issuer+"/api/auth/oauth2/",new Dictionary<string,string>
                {
                    ["code"]=code
                },current.Token,"game-login");
                if(local) Debug.Log("Launcher sign-in: exchange complete.");
            }
            catch(Exception) { } // Optional. Never open a browser or print the code on failure.
            finally
            {
                Starting=false;
                if(attempt==current)
                {
                    attempt=null;
                    if(Note=="Checking sign-in…") Note=Hint;
                }
            }
        }

        internal async void Start()
        {
            if(Waiting || SignedIn) return;
            using var current=new CancellationTokenSource(TimeSpan.FromMinutes(5));
            attempt=current;
            try
            {
                issuer=Issuer();
                string endpoint=issuer+"/api/auth/oauth2/";
                Note="Finish signing in through your browser.";
                string state=RandomValue(),verifier=RandomValue();
                using var hash=SHA256.Create();
                string challenge=Encode(hash.ComputeHash(Encoding.ASCII.GetBytes(verifier)));
                var listener=new TcpListener(IPAddress.Loopback,0);
                string redirect,code;
                try
                {
                    listener.Start();
                    redirect=$"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/callback";
                    using var stop=current.Token.Register(listener.Stop);
                    Application.OpenURL(endpoint+"authorize?client_id=heliopause&response_type=code&scope=offline_access"+
                        "&redirect_uri="+Uri.EscapeDataString(redirect)+"&state="+state+
                        "&code_challenge_method=S256&code_challenge="+challenge);
                    code=await Task.Run(()=>Receive(listener,state,current.Token));
                }
                finally { listener.Stop(); }
                current.Token.ThrowIfCancellationRequested();
                if(code==null) { Note="Sign-in cancelled. Try again."; return; }
                Note="Checking sign-in…";
                await Exchange(endpoint,new Dictionary<string,string>
                {
                    ["grant_type"]="authorization_code",["code"]=code,
                    ["redirect_uri"]=redirect,["code_verifier"]=verifier
                },current.Token);
                ReturnToGame();
            }
            catch(Exception)
            {
                // Neither HTTP exceptions nor callback data belong in game logs.
                if(attempt==current && !SignedIn) Note=current.IsCancellationRequested?"Sign-in timed out. Try again.":
                    "Sign-in failed. Check your connection and try again.";
            }
            finally { if(attempt==current) attempt=null; }
        }

        // RFC 9700 section 4.14.2. Only a rejected grant warrants a new browser flow.
        async Task<bool> Exchange(string endpoint,Dictionary<string,string> fields,CancellationToken token,string path="token")
        {
            fields["client_id"]="heliopause";
            using var http=Client(endpoint);
            using var form=new FormUrlEncodedContent(fields);
            using var response=await http.PostAsync(endpoint+path,form,token);
            var result=JObject.Parse(await response.Content.ReadAsStringAsync());
            if(response.StatusCode==HttpStatusCode.BadRequest && fields.ContainsKey("refresh_token") &&
                (string)result["error"]=="invalid_grant") return false;
            response.EnsureSuccessStatusCode();
            string a=(string)result["access_token"],r=(string)result["refresh_token"];
            if(string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(r)) throw new InvalidDataException();
            token.ThrowIfCancellationRequested();
            var field=result["pilot_name"];
            string name=field?.Type==JTokenType.String?(string)field:null;
            PilotName=CrewHost.ValidName(name)?name:null;
            SuggestName=name=="";
            store.Replace(issuer,r+"\n"+PilotName);
            refresh=r;
            access=a;
            return true;
        }

        // The OS can decline activation. The browser also tells the pilot where to return.
#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
        const string ObjC="/usr/lib/libobjc.A.dylib";
        [DllImport(ObjC)] static extern IntPtr objc_getClass(string name);
        [DllImport(ObjC)] static extern IntPtr sel_registerName(string name);
        [DllImport(ObjC,EntryPoint="objc_msgSend")] static extern IntPtr SharedApplication(IntPtr type,IntPtr selector);
        [DllImport(ObjC,EntryPoint="objc_msgSend")] static extern void Activate(IntPtr app,IntPtr selector,byte flag);
#elif UNITY_STANDALONE_WIN && !UNITY_EDITOR
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
#endif
        static void ReturnToGame()
        {
#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
            var app=SharedApplication(objc_getClass("NSApplication"),sel_registerName("sharedApplication"));
            Activate(app,sel_registerName("activateIgnoringOtherApps:"),1);
#elif UNITY_STANDALONE_WIN && !UNITY_EDITOR
            using var process=System.Diagnostics.Process.GetCurrentProcess();
            SetForegroundWindow(process.MainWindowHandle);
#endif
        }

        static string Receive(TcpListener listener,string state,CancellationToken token)
        {
            var buffer=new byte[8192];
            while(true)
            {
                token.ThrowIfCancellationRequested();
                using var client=listener.AcceptTcpClient();
                using var close=token.Register(client.Close);
                try
                {
                    client.ReceiveTimeout=client.SendTimeout=2000;
                    using var stream=client.GetStream();
                    int used=0;
                    string request="";
                    while(used<buffer.Length && !request.Contains("\r\n\r\n"))
                    {
                        int n=stream.Read(buffer,used,buffer.Length-used);
                        if(n==0) break;
                        used+=n;
                        request=Encoding.ASCII.GetString(buffer,0,used);
                    }
                    if(!request.Contains("\r\n\r\n")) continue;
                    bool valid=Callback(request.Split('\r')[0],state,out string code);
                    string status=valid?"200 OK":"400 Bad Request";
                    string message=!valid?"Invalid request.":code==null?"Sign-in cancelled.":"Return to Heliopause to finish signing in.";
                    var reply=Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Type: text/plain\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n{message}");
                    try { stream.Write(reply,0,reply.Length); }
                    catch(IOException) { } // The tab can close as soon as it redirects.
                    if(valid) return code;
                }
                catch(IOException) { } // A browser can open a spare connection and leave it idle.
            }
        }

        static bool Callback(string line,string state,out string code)
        {
            code=null;
            var parts=line.Split(' ');
            if(parts.Length!=3 || parts[0]!="GET" || !parts[1].StartsWith("/callback?",StringComparison.Ordinal)) return false;
            var query=new Dictionary<string,string>();
            foreach(string field in parts[1].Substring(10).Split('&'))
            {
                int split=field.IndexOf('=');
                if(split<1) return false;
                string key=WebUtility.UrlDecode(field.Substring(0,split));
                if(query.ContainsKey(key)) return false;
                query.Add(key,WebUtility.UrlDecode(field.Substring(split+1)));
            }
            if(!query.TryGetValue("state",out string returned) || returned!=state) return false;
            if(query.ContainsKey("error")) return !query.ContainsKey("code");
            return query.TryGetValue("code",out code) && !string.IsNullOrWhiteSpace(code);
        }
    }
}
