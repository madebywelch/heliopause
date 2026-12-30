#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using Kind=Heliopause.HullFinish.Kind;

namespace Heliopause
{
    // Drafts for a question, not the game: habitats in a real home on Vesper and a cold
    // sleep crate in the hold of the Dray. Home, light and animals are the game's own. Bed,
    // heater, cooler, nest and crate exist only here (hp-q8ozr).
    // home-habitat-beds, -warm and -chill are the game: everything in them is placed by hand.
    // Each name runs by itself: home-habitat-hot, -in, -cold, -nest, -wake, -crate (HELIOPAUSE_SHIP=Dray).
    public static partial class HomeViews
    {
        // Loose bodies by finish, one mesh each.
        sealed class Draft
        {
            readonly Dictionary<Material,(List<Vector3> at,List<Vector3> way,List<Vector2> uv,List<int> faces)> bodies=new();
            readonly System.Random random=new(77);
            internal float Draw(float a,float b) => Mathf.Lerp(a,b,(float)random.NextDouble());

            internal static Material Coat(string name,Kind kind,uint colour,float rough,uint second=0)
            {
                var m=HullFinish.Create(name,kind,HullFinish.Place.Cabin,HullFinish.Rgb(colour),HullFinish.Rgb(second==0?colour:second),0,rough,0);
                m.SetFloat("_Soil",.05f);
                return m;
            }
            internal static Material Glow(string name,Color colour,float power)
            {
                var m=new Material(Shader.Find("Universal Render Pipeline/Lit")){name=name};
                m.SetColor("_BaseColor",colour*.3f);
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor",colour*power);
                return m;
            }
            internal static Material Clear(string name,Color colour,Texture2D picture=null,float smooth=.2f)
            {
                var m=new Material(Shader.Find("Universal Render Pipeline/Lit")){name=name};
                m.SetColor("_BaseColor",colour);
                if(picture) m.SetTexture("_BaseMap",picture);
                m.SetFloat("_Smoothness",smooth);
                m.SetFloat("_Cull",0);
                m.SetOverrideTag("RenderType","Transparent");
                m.SetFloat("_Surface",1);
                m.SetInt("_SrcBlend",(int)BlendMode.SrcAlpha);
                m.SetInt("_DstBlend",(int)BlendMode.OneMinusSrcAlpha);
                m.SetInt("_ZWrite",0);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.renderQueue=(int)RenderQueue.Transparent;
                return m;
            }

            void Face(Material m,Vector3 a,Vector3 b,Vector3 c,Vector3 d,Vector3 na,Vector3 nb,Vector3 nc,Vector3 nd)
            {
                if(!bodies.TryGetValue(m,out var g)) bodies[m]=g=(new(),new(),new(),new());
                int i=g.at.Count;
                g.at.AddRange(new[]{a,b,c,d});
                g.way.AddRange(new[]{na.normalized,nb.normalized,nc.normalized,nd.normalized});
                g.uv.AddRange(new[]{Vector2.zero,Vector2.up,Vector2.one,Vector2.right});
                bool turned=Vector3.Dot(Vector3.Cross(b-a,c-a)+Vector3.Cross(c-a,d-a),na+nb+nc+nd)<0;
                g.faces.AddRange(turned?new[]{i,i+2,i+1,i,i+3,i+2}:new[]{i,i+1,i+2,i,i+2,i+3});
            }
            internal void Sheet(Material m,Vector3 middle,Vector3 right,Vector3 up)
            {
                var n=Vector3.Cross(up,right);
                Face(m,middle-right-up,middle-right+up,middle+right+up,middle+right-up,n,n,n,n);
            }
            // A closed skin over the unit sphere. A high power makes it a block with round edges.
            internal void Lump(Material m,Vector3 at,Vector3 half,Quaternion turn,float round=0,int n=12,Func<Vector3,float> bump=null)
            {
                Vector3 Point(int f,int i,int j)
                {
                    float u=Mathf.Tan((2f*i/n-1)*Mathf.PI/4),v=Mathf.Tan((2f*j/n-1)*Mathf.PI/4);
                    var q=f switch {0=>new Vector3(1,u,v),1=>new(-1,u,v),2=>new(u,1,v),3=>new(u,-1,v),4=>new(u,v,1),_=>new(u,v,-1)};
                    if(round<=0) { q.Normalize(); return Vector3.Scale(q,half)*(1+(bump?.Invoke(q)??0)); }
                    var p=Vector3.Scale(q,half);
                    var core=Vector3.Max(-half+Vector3.one*round,Vector3.Min(half-Vector3.one*round,p));
                    var rim=p-core;
                    return core+(rim.sqrMagnitude>1e-10f?rim.normalized*round:Vector3.zero);
                }
                Vector3 Way(Vector3 p,Vector3 fallback)
                {
                    if(round<=0) return new(p.x/(half.x*half.x),p.y/(half.y*half.y),p.z/(half.z*half.z));
                    var core=Vector3.Max(-half+Vector3.one*round,Vector3.Min(half-Vector3.one*round,p));
                    return (p-core).sqrMagnitude>1e-10f?p-core:fallback;
                }
                for(int f=0;f<6;f++) for(int i=0;i<n;i++) for(int j=0;j<n;j++)
                {
                    var side=f switch {0=>Vector3.right,1=>Vector3.left,2=>Vector3.up,3=>Vector3.down,4=>Vector3.forward,_=>Vector3.back};
                    Vector3 a=Point(f,i,j),b=Point(f,i,j+1),c=Point(f,i+1,j+1),d=Point(f,i+1,j);
                    Face(m,at+turn*a,at+turn*b,at+turn*c,at+turn*d,turn*Way(a,side),turn*Way(b,side),turn*Way(c,side),turn*Way(d,side));
                }
            }
            internal void Box(Material m,Vector3 at,Vector3 size,Quaternion turn,float round=.006f)
            {
                // The grid has to meet the round edge, so it is spaced by hand.
                var h=size/2;
                float r=Mathf.Min(round,Mathf.Min(h.x,Mathf.Min(h.y,h.z))*.9f);
                float[] Cut(float e) => new[]{-e,-e+r*.3f,-e+r,e-r,e-r*.3f,e};
                Vector3 Fit(Vector3 p,out Vector3 way,Vector3 side)
                {
                    var core=Vector3.Max(-h+Vector3.one*r,Vector3.Min(h-Vector3.one*r,p));
                    way=(p-core).sqrMagnitude>1e-12f?(p-core).normalized:side;
                    return core+way*r;
                }
                for(int axis=0;axis<3;axis++) for(int s=-1;s<=1;s+=2)
                {
                    int u=(axis+1)%3,v=(axis+2)%3;
                    float[] cu=Cut(h[u]),cv=Cut(h[v]);
                    var side=Vector3.zero;
                    side[axis]=s;
                    Vector3 P(int i,int j,out Vector3 way) { var p=Vector3.zero; p[axis]=s*h[axis]; p[u]=cu[i]; p[v]=cv[j]; return Fit(p,out way,side); }
                    for(int i=0;i<5;i++) for(int j=0;j<5;j++)
                    {
                        Vector3 a=P(i,j,out var na),b=P(i,j+1,out var nb),c=P(i+1,j+1,out var nc),d=P(i+1,j,out var nd);
                        Face(m,at+turn*a,at+turn*b,at+turn*c,at+turn*d,turn*na,turn*nb,turn*nc,turn*nd);
                    }
                }
            }
            internal void Rod(Material m,Vector3 a,Vector3 b,float radius,int n=8,float end=1)
            {
                var axis=(b-a).normalized;
                var u=Vector3.Cross(axis,Mathf.Abs(axis.y)>.9f?Vector3.right:Vector3.up).normalized;
                var v=Vector3.Cross(axis,u);
                for(int i=0;i<n;i++)
                {
                    Vector3 W(int k) => u*Mathf.Cos(k*2*Mathf.PI/n)+v*Mathf.Sin(k*2*Mathf.PI/n);
                    Vector3 p=W(i),q=W(i+1);
                    Face(m,a+p*radius,b+p*radius*end,b+q*radius*end,a+q*radius,p,p,q,q);
                    Face(m,a,a+p*radius,a+q*radius,a,-axis,-axis,-axis,-axis);
                    Face(m,b,b+p*radius*end,b+q*radius*end,b,axis,axis,axis,axis);
                }
            }
            internal void Field(Material m,Rect at,int nx,int nz,Func<float,float,float> high)
            {
                Vector3 P(int i,int j) { float x=at.x+at.width*i/nx,z=at.y+at.height*j/nz; return new(x,high(x,z),z); }
                Vector3 N(Vector3 p) { const float e=.004f; return new(high(p.x-e,p.z)-high(p.x+e,p.z),2*e,high(p.x,p.z-e)-high(p.x,p.z+e)); }
                var points=new Vector3[nx+1,nz+1];
                var ways=new Vector3[nx+1,nz+1];
                for(int i=0;i<=nx;i++) for(int j=0;j<=nz;j++) { points[i,j]=P(i,j); ways[i,j]=N(points[i,j]); }
                for(int i=0;i<nx;i++) for(int j=0;j<nz;j++)
                    Face(m,points[i,j],points[i,j+1],points[i+1,j+1],points[i+1,j],ways[i,j],ways[i,j+1],ways[i+1,j+1],ways[i+1,j]);
            }
            // Seven bars a digit, so that a reading can be read in the picture.
            internal void Digits(Material m,string text,Vector3 at,Vector3 right,Vector3 up,float tall)
            {
                var masks=new Dictionary<char,int>{['0']=0x3f,['1']=0x06,['2']=0x5b,['3']=0x4f,['4']=0x66,['5']=0x6d,['6']=0x7d,['7']=0x07,['8']=0x7f,['9']=0x6f,['-']=0x40,['*']=0x63,['C']=0x39,[' ']=0};
                float w=tall*.5f,step=tall*.72f;
                var start=at-right*(step*(text.Length-1)/2);
                var turn=Quaternion.LookRotation(Vector3.Cross(right,up),up);
                foreach(char c in text)
                {
                    int bits=masks[c];
                    void Bar(int bit,float x,float y,bool level) { if((bits>>bit&1)!=0) Box(m,start+right*(x*w/2)+up*(y*tall/2),new Vector3(level?w*.8f:tall*.09f,level?tall*.09f:tall*.40f,.002f),turn,.0008f); }
                    Bar(0,0,1,true); Bar(1,1,.5f,false); Bar(2,1,-.5f,false); Bar(3,0,-1,true); Bar(4,-1,-.5f,false); Bar(5,-1,.5f,false); Bar(6,0,0,true);
                    start+=right*step;
                }
            }
            internal Transform Stand(Vector3 at,Quaternion turn)
            {
                var root=new GameObject("Habitat draft").transform;
                root.SetPositionAndRotation(at,turn);
                foreach(var (m,g) in bodies)
                {
                    var mesh=new Mesh{indexFormat=IndexFormat.UInt32};
                    mesh.SetVertices(g.at); mesh.SetNormals(g.way); mesh.SetUVs(0,g.uv); mesh.SetTriangles(g.faces,0);
                    mesh.RecalculateBounds();
                    var body=new GameObject(m.name);
                    body.transform.SetParent(root,false);
                    body.AddComponent<MeshFilter>().sharedMesh=mesh;
                    var skin=body.AddComponent<MeshRenderer>();
                    skin.sharedMaterial=m;
                    bool clear=m.renderQueue>=(int)RenderQueue.Transparent;
                    skin.shadowCastingMode=clear?ShadowCastingMode.Off:ShadowCastingMode.TwoSided;
                }
                return root;
            }
        }

        // Draws the animals wherever the camera stands, also while a still stops the game.
        sealed class Keeper : MonoBehaviour
        {
            internal readonly List<FaunaContact> Animals=new();
            FaunaModels models;
            void Awake() => models=new FaunaModels();
            void LateUpdate()
            {
                models.Look(game.eyes);
                foreach(var a in Animals) models.Draw(in a,true,a.ActAge);
                models.Flush();
            }
            void OnDestroy() => models.Dispose();
        }

        static float Rough(float x,float z,float size) => Mathf.PerlinNoise(x/size+31.7f,z/size+17.3f)-.5f;

        static FaunaContact Animal(int species,Transform root,Vector3 at,float yaw,Vector3 normal,FaunaAct act=FaunaAct.Guard,float scale=1)
        {
            var way=root.rotation*Quaternion.Euler(0,yaw,0)*Vector3.forward;
            normal=(root.rotation*normal).normalized;
            return new FaunaContact {Species=species,Id=(uint)(at.x*1000+at.z*77+9),Scale=scale,Maturity=1,Vitality=1,Position=root.TransformPoint(at),
                Forward=Vector3.ProjectOnPlane(way,normal).normalized,Normal=normal,Up=normal,Travel=Vector2.up,Act=act,ActAge=.18f,Phase=1.3f};
        }

        static Light Shed(Transform root,Vector3 at,Color colour,float power,float range)
        {
            var lamp=new GameObject("Draft light").AddComponent<Light>();
            lamp.transform.SetParent(root,false);
            lamp.transform.localPosition=at;
            lamp.type=LightType.Point;
            lamp.color=colour;
            lamp.intensity=power;
            lamp.range=range;
            return lamp;
        }

        static Texture2D MistPicture()
        {
            const int n=128;
            var pixels=new Color32[n*n];
            for(int y=0;y<n;y++) for(int x=0;x<n;x++)
            {
                float r=new Vector2(x-63.5f,y-63.5f).magnitude/63.5f;
                float a=Mathf.Clamp01(1-r)*Mathf.Clamp01(1-r)*(.55f+.9f*Mathf.PerlinNoise(x*.06f,y*.06f));
                pixels[y*n+x]=new Color32(235,242,248,(byte)(Mathf.Clamp01(a)*255));
            }
            var picture=new Texture2D(n,n,TextureFormat.RGBA32,true){wrapMode=TextureWrapMode.Clamp};
            picture.SetPixels32(pixels);
            picture.Apply();
            return picture;
        }

        // The running heater with its light and the thermometer, against the same room without them,
        // at Robert's Low. Turns alternate in one run, so another job on the machine meets both alike.
        static IEnumerator ClimateCost(HomeSite site)
        {
            var low=FlightSettings.Parse(game.Settings.Write());
            low.Choose("Low");
            low.size=1;
            low.Revision++;
            game.Settings=low;
            PictureOptions.Forced=true;
            yield return frames(3);
            PictureOptions.Forced=false;
            QualitySettings.vSyncCount=0;
            Application.targetFrameRate=-1;
            game.enabled=false;
            var from=World(site,new Vector3(3.55f,1.62f,2.3f));
            game.eyes.transform.SetPositionAndRotation(from,Quaternion.LookRotation(World(site,new Vector3(5.75f,1.5f,3.65f))-from));
            game.eyes.fieldOfView=56;
            var view=game.Home.Of(site);
            var all=view.Pieces.ToArray();
            var bare=all.Where(p=>p.Part is not (HomeParts.Part.Heater or HomeParts.Part.Rods or HomeParts.Part.Thermometer)).ToArray();
            Require(all.Length==bare.Length+3 && all.Any(p=>p.Part==HomeParts.Part.Rods && !p.Dark),"a running heater to time");
            foreach(var part in new[]{HomeParts.Part.Heater,HomeParts.Part.Rods,HomeParts.Part.Cooler,HomeParts.Part.Rime,HomeParts.Part.Outlet,HomeParts.Part.Thermometer})
                Debug.Log($"LOOK {part} triangles {string.Join(" ",Enumerable.Range(0,3).Select(l=>HomeParts.Of(part,l).GetIndexCount(0)/3))}");
            var timing=new FrameTiming[1];
            var pairs=new List<double>();
            var plain=new List<double>();
            for(int pair=0;pair<40;pair++)
            {
                var middle=new double[2];
                for(int turn=0;turn<2;turn++)
                {
                    int side=(turn+pair)%2;
                    view.Pieces.Clear();
                    view.Pieces.AddRange(side==1?all:bare);
                    view.Lively=true; // Sorts on every frame in both turns.
                    // The light takes a third of a second to come and go.
                    float start=Time.unscaledTime;
                    while(Time.unscaledTime-start<.6f) { FrameTimingManager.CaptureFrameTimings(); yield return frames(1); }
                    var chip=new List<double>();
                    for(int i=0;i<40;i++)
                    {
                        FrameTimingManager.CaptureFrameTimings();
                        yield return frames(1);
                        if(FrameTimingManager.GetLatestTimings(1,timing)>0 && timing[0].gpuFrameTime>0) chip.Add(timing[0].gpuFrameTime);
                    }
                    Require(chip.Count>10,"GPU times arrive");
                    chip.Sort();
                    middle[side]=chip[chip.Count/5]; // What another job adds only ever makes a frame longer.
                }
                pairs.Add(middle[1]-middle[0]);
                plain.Add(middle[0]);
            }
            pairs.Sort();
            plain.Sort();
            Debug.Log(FormattableString.Invariant($"LOOK home-habitat-cost GPU {pairs[20]:F3} ms median of 40 pairs (middle half {pairs[10]:F3} to {pairs[30]:F3}) on {plain[20]:F3} ms, {Screen.width}x{Screen.height}, Low"));
            view.Pieces.Clear();
            view.Pieces.AddRange(all);
            game.enabled=true;
            yield return View(only,site,new Vector3(3.55f,1.62f,2.3f),new Vector3(5.75f,1.5f,3.65f),56,false);
        }

        static IEnumerator Habitats()
        {
            if(only=="home-habitat-crate") { yield return SleepInTheHold(); yield break; }
            // One after the other, each in a home of its own.
            foreach(string name in only.Split(','))
            {
                only=name;
                yield return Habitat();
                foreach(var o in new[]{GameObject.Find("Habitat draft"),GameObject.Find("Keeper")}) if(o) UnityEngine.Object.Destroy(o);
                yield return frames(2);
            }
        }

        // HELIOPAUSE_SHIP=Dray, home-habitat-trip. Start just after pickup.
        static IEnumerator FounderTrip(FounderBed pair)
        {
            var rover=game.Drover;
            var ledger=game.Manifest;
            var field=game.weather.GetComponent<FloraField>();
            Stand(new Vector3(.85f,.05f,-2.5f));
            yield return Settle(30);
            Require(game.Hull==ShipType.Dray && rover.Docked && ledger.AttachBed(game,pair.id,FounderCargo.Grams),
                "sealed pair and starter on Drover");
            game.FounderCases.Add(pair.id,new FounderCargo {town=97,bed=pair,first="Flint",second="Saffron"});
            FounderCargo Bed() => game.FounderCases[pair.id];
            double bus=game.Power.ServiceBudget;
            field.TickCases(3600);
            Require(Math.Abs(Bed().Reserve-280)<.001 && bus==game.Power.ServiceBudget,"unplugged hour costs 40 Wh from reserve alone");
            float kg=FounderCargo.Grams/1000f;
            var parked=game.Cargo.Crane.Pose;
            var ring=rover.Root.TransformPoint(rover.Ring);
            game.Cargo.Crane.Settle(new CranePose {At=new Vector2(ring.x,ring.z),Drop=.10f});
            Require(game.Cargo.Hook(rover) && game.Cargo.Crane is DrayCrane crane &&
                Mathf.Abs(crane.Load-rover.Kilograms-kg)<.001f && !ledger.DetachBed(game,pair.id),
                "crane lifts the Drover and 12.846 kg once");
            yield return frames(30);
            var at=rover.Root.position;
            yield return shot("cellarer-lift",at+new Vector3(2.45f,1.65f,-1.85f),at+Vector3.up*.95f,55);
            rover.Return();
            game.Cargo.Crane.Settle(parked);
            yield return frames(30);
            rover.ToggleService();
            Require(rover.Servicing,"service reel connected");
            bus=game.Power.ServiceBudget;
            field.TickCases(600);
            Require(Math.Abs((bus-game.Power.ServiceBudget)*1000-100d/6)<.001 && Math.Abs(Bed().Reserve-290)<.1,
                "100 W cable holds at 40 W and restores 10 Wh in ten minutes");
            var saved=JsonUtility.ToJson(new JourneyRecord {FounderCases=game.SaveCases(),Cargo=ledger.Snapshot().Where(x=>x!=null).ToArray()});
            var record=JsonUtility.FromJson<JourneyRecord>(saved);
            game.RestoreCases(record.FounderCases);
            Require(ledger.Restore(record.Cargo,0) && ledger.StrappedTo(2)==ledger.StrappedTo(3) &&
                ledger.StrappedTo(2)?.Id==pair.id && Math.Abs(Bed().Reserve-290)<.1,"one saved charge across both straps");
            field.TickCases(3600);
            bus=game.Power.ServiceBudget;
            field.TickCases(3600);
            Require(Math.Abs((bus-game.Power.ServiceBudget)*1000-40)<.001 && Bed().Reserve==320 &&
                Bed().suppliedW==40,"charged bed draws exactly 40 Wh in an hour");
            yield return frames(20);
            var mount=rover.Frame.Mounts;
            var centre=(mount[0].position+mount[1].position)*.5f;
            yield return shot("cellarer-cable",centre+new Vector3(1.25f,.78f,-.84f),centre+new Vector3(0,.13f,.4f),55);
            var twin=rover.Frame.Root.GetComponentInChildren<KeeperBed>();
            Require(twin && twin.GetComponentsInChildren<MeshRenderer>().Count(x=>x.name=="Sleeping Cellarer" && x.enabled)==2,
                "both founders behind the window");
            yield return shot("cellarer-window",centre+new Vector3(.62f,.86f,-.80f),centre+new Vector3(0,.02f,0),50);
            var kept=Bed();
            var low=kept;
            low.spentWh=FounderCargo.CapacityWh-8;
            game.FounderCases[pair.id]=low;
            yield return frames(3);
            yield return shot("cellarer-low",centre+new Vector3(.30f,.42f,-1.15f),centre,45);
            game.FounderCases[pair.id]=kept;
            rover.DisconnectService();
            field.TickCases(900);
        }

        static void CheckFounders(HomeSite site)
        {
            var sand=site.Fittings.Values.Where(f=>f.Kind==HomeKind.SandBed).OrderBy(f=>f.Position.x).First();
            var pair=new FounderBed {id=Guid.NewGuid().ToString("N"),visits=2,departing=true,sealedBed=true};
            var cargo=new FounderCargo {town=97,bed=pair,site=site.Id,fitting=sand.Id,first="Flint",second="Saffron",spentWh=10};
            game.FounderCases.Add(pair.id,cargo);
            var gas=site.Beds[sand.Id].Room;
            gas.Pressure=94;
            gas.Oxygen=90;
            gas.Celsius=26;
            foreach(var pan in site.Beds.Values) pan.Restore(26,26,.18,.58);
            foreach(var lamp in site.Fittings.Values.Where(f=>f.Kind==HomeKind.Lamp).ToArray())
            {
                var dark=lamp;
                dark.State=0;
                site.Fittings[lamp.Id]=dark;
            }
            double epoch=site.Epoch;
            for(int i=0;i<24;i++)
            {
                site.Clock(i*SolarSystem.DayOf(site.Anchor.World)/24,0);
                if(new HomeSky(HomePower.Spot(site),site.Epoch,0).Star.Direction.y<-.15f) break;
            }
            string issue=game.InspectFounders(site,cargo,out _).Issue;
            Require(issue!=null && game.ChangeSleep(site,ref cargo)==issue && !cargo.Awake,"same refusal without supplies");
            sand.State=(byte)(64+2*KeeperSupply.Ration);
            site.Fittings[sand.Id]=sand;
            double night=site.Epoch;
            var stale=cargo;
            string refusal=game.ChangeSleep(site,ref cargo);
            Require(refusal==null && cargo.Awake && game.FoundersAt(site.Id,cargo.tray)==pair.id &&
                game.ChangeSleep(site,ref stale)!=null,"one release over two pans: "+refusal);
            cargo.Attend(true,330,CellarerRoom.Condition.Suffers);
            Require(cargo.exposure==30,"five minutes to repair");
            var cable=site.Cable;
            foreach(int seconds in new[]{60,30*86400})
            foreach(bool guest in new[]{false,true})
            {
                site.Cable.Ship=guest?0:-1;
                site.Clock(epoch+seconds,seconds);
                game.FounderCases[pair.id]=cargo;
                // A guest running the yard still leaves the host's Here empty.
                game.AttendFounders(null,seconds);
                var saved=JsonUtility.ToJson(new JourneyRecord {FounderCases=game.SaveCases()});
                game.RestoreCases(JsonUtility.FromJson<JourneyRecord>(saved).FounderCases);
                var back=game.FounderCases[pair.id];
                Require(back.first=="Flint" && back.second=="Saffron" && back.Reserve==310 &&
                    !back.attended && back.exposure==30 && back.tray==cargo.tray && back.fitting==cargo.fitting &&
                    back.bed.Animal(back.town,0)==pair.Animal(97,0) && back.bed.Animal(back.town,1)==pair.Animal(97,1),
                    $"pair unchanged after {seconds}s, guest and cable {guest}");
                back.Attend(true,300,CellarerRoom.Condition.Suffers);
                Require(back.exposure==30,"return grace");
                back.Attend(true,1,CellarerRoom.Condition.Suffers);
                Require(back.exposure==31,"live exposure only");
                back.Attend(true,31,CellarerRoom.Condition.Fine);
                Require(back.exposure==0,"minute for minute recovery");
            }
            site.Cable=cable;
            site.Clock(night,0);
            Require(game.ChangeSleep(site,ref cargo)==null && !cargo.Awake && cargo.exposure==30,"sleep keeps exposure");
            Require(game.ChangeSleep(site,ref cargo)==null,"wake the same pair again");
            if(only is not ("home-habitat-knocks" or "home-habitat-bread")) site.Clock(epoch,0);
            else
            {
                // Film an established pair after the case exit and digging sequence.
                cargo.released=null;
                game.FounderCases[pair.id]=cargo;
            }
        }

        static IEnumerator Habitat()
        {
            bool cold=only=="home-habitat-cold",nest=only=="home-habitat-nest";
            Clear();
            BinarySystem.Reset(0);
            Ledger.Provision(0,50000);
            place(new Vector3(18,0,4),0);
            HomeSite site=null;
            bool founders=only is "home-habitat-founders" or "home-habitat-knocks" or "home-habitat-bread";
            bool trip=only=="home-habitat-trip";
            bool beds=trip || only=="home-habitat-beds", cost=only=="home-habitat-cost", warm=founders || cost || only=="home-habitat-warm", chill=only=="home-habitat-chill";
            var anchor=Find(4,2,2.2f,to:trip?43:58);
            if(beds || warm) anchor.Level+=1;
            // Living room, then a wall with a pane and a door, then the room with a climate of its own.
            Room(ref site,anchor,0,3,0,1,new Dictionary<ushort,HomeKind>
            {
                [K(0,0,0,2)]=HomeKind.Door, [K(1,0,0,2)]=HomeKind.Window, [K(0,1,0,1)]=HomeKind.Window, [K(1,2,0,2)]=HomeKind.Window,
                [K(4,1,0,1)]=HomeKind.Window, [K(3,2,0,2)]=HomeKind.Window
            });
            Must(ref site,anchor,HomeKind.Door,K(2,0,0,1));
            if(beds)
            {
                // Fill by hand before the last partition splits the home in two.
                Fit(site,HomeKind.SandBed,new Vector3(6,0,3),0,HomeMount.Floor);
                Fit(site,HomeKind.PeatBed,new Vector3(9,0,3),0,HomeMount.Floor);
                var occupied=new HomeFitting { Kind=HomeKind.PeatBed, Mount=HomeMount.Floor };
                occupied.Set(new Vector3(6,0,3),0);
                Require(Ledger.TestFit(site,occupied,0,Free)==HomeRefusal.Room,"no second fill over sand");
            }
            if(warm || chill)
                foreach(float x in new[]{6f,9f}) Fit(site,warm?HomeKind.SandBed:HomeKind.PeatBed,new Vector3(x,0,3),0,HomeMount.Floor);
            Must(ref site,anchor,HomeKind.Window,K(2,1,0,1));
            foreach(var at in new[]{new Vector3(1.5f,2.75f,1.5f),new Vector3(6.6f,2.75f,2.4f),new Vector3(9,2.75f,1.5f)}) Fit(site,HomeKind.Lamp,at,0,HomeMount.Ceiling);
            Fit(site,HomeKind.AirUnit,new Vector3(9.8f,0,-1.1f),0,HomeMount.Floor);
            Fit(site,HomeKind.Battery,new Vector3(8.5f,0,-1.1f),0,HomeMount.Floor);
            Fit(site,HomeKind.Bunk,new Vector3(0,0,4),180,HomeMount.Floor);
            if(beds)
            {
                var pan=site.Beds.Single();
                var bed=pan.Value;
                bed.Room.Celsius=26;
                FloraStarterTray.Step(site,7200);
                Require(bed.SandC is >=22 and <=28 && bed.TrayC is >=25 and <=30 &&
                    bed.SandWater is >=.10 and <=.25 && bed.TrayWater is >=.50 and <=.65,"dry plug and damp covered starter");
                Require(Ledger.Commit(new HomeEdit { Action=HomeAction.SetState, Site=site.Id, Revision=site.Revision,
                    Fitting=pan.Key, State=HomeFitting.On },Free,out _)==HomeRefusal.None,"stop wick");
                FloraStarterTray.Step(site,900);
                Require(bed.TrayWater<.25 && bed.SandWater is >=.10 and <=.25,"only tray dries out");
                var saved=JsonUtility.ToJson(HomeRecord.Capture(Ledger,0));
                Clear();
                HomeRecord.Restore(JsonUtility.FromJson<HomeRecord>(saved),Ledger,0,game.Home);
                site=Ledger.Sites.Single();
                Require(site.Rooms.Count==2 && site.Find(HomeKind.SandBed,out var sand) && HomeShape.Host(sand,out var a) && a==K(2,1) &&
                    site.Find(HomeKind.PeatBed,out var peat) && HomeShape.Host(peat,out var b) && b==K(3,1) &&
                    site.Cells[a]==site.Cells[b] && site.Cells[a]!=site.Cells[K(1,1)],"Continue keeps both beds behind the glass");
                var restored=site.Beds[pan.Key];
                Require(restored.Room==site.Air.At(site.Cells[K(2,1)]) && Math.Abs(restored.TrayWater-bed.TrayWater)<.0001 &&
                    Math.Abs(restored.SandWater-bed.SandWater)<.0001 && Math.Abs(restored.SandC-bed.SandC)<.01 &&
                    Math.Abs(restored.TrayC-bed.TrayC)<.01,"Continue keeps the bed readings");
                FloraStarterTray.Step(site,900);
                Require(restored.TrayWater<.10,"wick stays stopped after Continue");
                Require(Ledger.Commit(new HomeEdit { Action=HomeAction.SetState, Site=site.Id, Revision=site.Revision,
                    Fitting=pan.Key, State=0 },Free,out _)==HomeRefusal.None,"restart wick");
                FloraStarterTray.Step(site,600);
                Require(restored.TrayWater is >=.50 and <=.65 && restored.SandWater is >=.10 and <=.25,"wick rewets only tray");
                var pair=new FounderBed {id=Guid.NewGuid().ToString("N"),visits=2,departing=true,sealedBed=true};
                if(trip)
                {
                    yield return FounderTrip(pair);
                    Stand(World(site,new Vector3(5,.05f,2)));
                    Require(game.MoveFounders(site,site.Fittings[pan.Key]) && game.Manifest.StrappedTo(2)==null &&
                        game.Manifest.StrappedTo(3)==null,"sealed unload releases both receivers");
                }
                else
                {
                    var cargo=new FounderCargo {town=97,bed=pair,site=site.Id,fitting=pan.Key};
                    game.RestoreCases(new[]{cargo});
                    Require(game.FounderCases[pair.id].first=="" && game.FounderCases[pair.id].second=="","older cases keep both unnamed adults");
                    Require(FounderCargo.Tag("  Flint\u202e  ")=="Flint" && FounderCargo.Tag("<b>")=="<b>","chat rules leave literal text");
                    cargo.first="Flint";
                    cargo.second="Saffron";
                    game.FounderCases[pair.id]=cargo;
                }
                var cases=JsonUtility.ToJson(new JourneyRecord {FounderCases=game.SaveCases()});
                game.RestoreCases(JsonUtility.FromJson<JourneyRecord>(cases).FounderCases);
                Require(game.FoundersAt(site.Id,pan.Key)==pair.id && game.FounderCases.TryGetValue(pair.id,out var kept) &&
                    kept.bed.sealedBed && (!trip || Math.Abs(kept.Reserve-310)<.1) &&
                    kept.first=="Flint" && kept.second=="Saffron" && kept.bed.Animal(kept.town,0)==pair.Animal(97,0) && kept.bed.Animal(kept.town,1)==pair.Animal(97,1),
                    "both sealed channels at the same sand bed after Continue");
                Stand(World(site,new Vector3(5.25f,.05f,1.14f)));
            }
            if(warm || chill)
            {
                Fit(site,warm?HomeKind.Heater:HomeKind.Cooler,new Vector3(6.5f,warm?1.95f:1.85f,4.45f),180,HomeMount.Wall);
                Fit(site,HomeKind.Thermometer,new Vector3(5.6f,1.95f,4.45f),180,HomeMount.Wall);
                var unit=site.Fittings.Values.Single(f=>f.Kind is HomeKind.Heater or HomeKind.Cooler);
                Require(site.Facing(unit)?.Blocked==false,"the unit works on this wall");
                Stand(World(site,new Vector3(1.6f,.05f,1.2f)));
            }
            bool playBeds=only=="home-habitat-bread" && Environment.GetEnvironmentVariable("KEEPER_CHECK")=="1";
            if(playBeds)
            {
                Fit(site,HomeKind.Locker,new Vector3(3,0,3),0,HomeMount.Floor);
                Fit(site,HomeKind.Battery,new Vector3(7,0,-1.1f),0,HomeMount.Floor);
            }
            Fill(site,9);
            for(int i=0;i<600;i++) site.Air.Step(.25,94,Array.Empty<HomeAir.Door>(),1);
            yield return Settle(120);
            if(beds)
            {
                yield return Aim(World(site,new Vector3(6.1f,.88f,3)));
                var hud=game.GetComponent<Instruments>();
                bool visible=hud.enabled;
                hud.enabled=true;
                Debug.Log("LOOK Cellarer tags "+game.FounderLabel());
                yield return trip ? View(only,site,new Vector3(5.62f,1.70f,1.52f),new Vector3(6,1.18f,3),40,false) :
                    View(only,site,new Vector3(5.25f,1.63f,1.14f),new Vector3(6.1f,1.12f,3),44,false);
                hud.enabled=visible;
                game.FounderCases.Clear();
                yield break;
            }

            if(warm || chill)
            {
                site.Facing(site.Fittings.Values.Single(f=>f.Kind==HomeKind.Thermometer)).Celsius=warm?26:8;
                yield return Settle(90);
                if(founders)
                {
                    if(playBeds) { yield return PlayBeds(site); yield break; }
                    CheckFounders(site);
                    if(only=="home-habitat-bread")
                    {
                        game.enabled=false;
                        CheckBread(site);
                        var breadEye=new Vector3(5.58f,1.48f,1.21f);
                        var breadTarget=new Vector3(5.85f,1.02f,2.49f);
                        yield return View(only,site,breadEye,breadTarget,35,false);
                        yield return BedKnocks(site,World(site,breadEye),World(site,breadTarget));
                        game.FounderCases.Clear();
                        yield break;
                    }
                    yield return View(only,site,new Vector3(5.74f,1.54f,1.29f),new Vector3(6,.99f,2.62f),36,false);
                    if(only=="home-habitat-knocks")
                    {
                        var from=World(site,new Vector3(6,1.78f,1.12f));
                        yield return BedKnocks(site,from,World(site,new Vector3(6,1.06f,3)));
                    }
                    game.FounderCases.Clear();
                    yield break;
                }
                if(cost) { yield return ClimateCost(site); yield break; }
                yield return View(only,site,new Vector3(3.55f,1.62f,2.3f),new Vector3(5.75f,1.5f,3.65f),56,false);
                if(!chill) yield break;
                only+=",home-habitat-outlet";
                yield return View("home-habitat-outlet",site,new Vector3(7.5f,1.9f,6.6f),new Vector3(6.5f,1.8f,4.5f),44,false);
                yield break;
            }

            Material board=Draft.Coat("Board",Kind.Paint,0xb9b09d,.6f),dark=Draft.Coat("Dark",Kind.Rubber,0x1c2123,.7f),
                metal=Draft.Coat("Rail",Kind.Metal,0x9a9d9b,.5f),orange=Draft.Coat("Latch",Kind.Paint,0xc9642a,.5f),
                hot=Draft.Glow("Glowing rods",new Color(1,.25f,.05f),9),amber=Draft.Glow("Warm digits",new Color(1,.5f,.14f),3.2f),
                blue=Draft.Glow("Cold digits",new Color(.35f,.75f,1),3f);
            var draft=new Draft();
            var random=new System.Random(5);
            Vector3 Normal(Func<float,float,float> f,float x,float z) => new Vector3(f(x-.05f,z)-f(x+.05f,z),.1f,f(x,z-.05f)-f(x,z+.05f)).normalized;

            // A plate with a reading, on a wall that looks along `way`.
            void Meter(Vector3 at,Vector3 way,string text,Material ink)
            {
                var right=Vector3.Cross(Vector3.up,-way);
                var turn=Quaternion.LookRotation(-way,Vector3.up);
                draft.Box(board,at+way*.014f,new Vector3(.27f,.15f,.028f),turn,.01f);
                draft.Box(dark,at+way*.029f,new Vector3(.235f,.115f,.006f),turn,.002f);
                draft.Digits(ink,text,at+way*.034f,right,Vector3.up,.062f);
            }
            // The same housing warms and cools: rods that glow, or fins with rime on them.
            void Unit(Vector3 at,Vector3 way,bool warm)
            {
                var right=Vector3.Cross(Vector3.up,-way);
                var turn=Quaternion.LookRotation(-way,Vector3.up);
                Vector3 P(float x,float y,float z) => at+right*x+Vector3.up*y+way*z;
                draft.Box(board,P(0,.27f,.11f),new Vector3(.84f,.05f,.22f),turn,.015f);
                draft.Box(board,P(0,-.27f,.11f),new Vector3(.84f,.05f,.22f),turn,.015f);
                for(int s=-1;s<=1;s+=2) draft.Box(board,P(s*.395f,0,.11f),new Vector3(.05f,.5f,.22f),turn,.015f);
                draft.Box(dark,P(0,0,.02f),new Vector3(.76f,.5f,.03f),turn,.004f);
                draft.Box(warm?orange:metal,P(.33f,-.27f,.223f),new Vector3(.09f,.022f,.012f),turn,.004f);
                if(warm)
                {
                    for(int i=0;i<5;i++) draft.Rod(hot,P(-.35f,-.18f+i*.09f,.09f),P(.35f,-.18f+i*.09f,.09f),.011f,10);
                    for(int i=0;i<13;i++) draft.Rod(metal,P(-.348f+i*.058f,-.245f,.185f),P(-.348f+i*.058f,.245f,.185f),.0045f,6);
                }
                else
                {
                    var rime=Draft.Coat("Rime",Kind.Grit,0xe6eef2,.8f);
                    for(int i=0;i<27;i++) draft.Box(i%2==0?rime:metal,P(-.35f+i*.027f,0,.105f),new Vector3(.006f+(i%2==0?.008f:0),.47f,.12f),turn,.002f);
                    for(int i=0;i<150;i++)
                    {
                        float x=(float)random.NextDouble()*.72f-.36f;
                        draft.Lump(rime,P(x,-.243f+.05f*(float)random.NextDouble(),.12f+.07f*(float)random.NextDouble()),Vector3.one*(.006f+.012f*(float)random.NextDouble()),Quaternion.identity,0,4);
                    }
                    for(int k=0;k<2;k++) draft.Rod(metal,P(.3f+k*.05f,.29f,.08f),P(.3f+k*.05f,.75f,.08f),.013f,10);
                }
            }

            Transform root;
            game.Home.Locate(site,out var origin,out var facing);
            var keeper=new GameObject("Keeper").AddComponent<Keeper>();
            if(nest)
            {
                // A corner of the living room: straw, three eggs, and a heater that stands beside them.
                var straw=new[]{Draft.Coat("Straw",Kind.Cloth,0xb79a5c,.85f),Draft.Coat("Old straw",Kind.Cloth,0x8d7444,.85f),Draft.Coat("Green straw",Kind.Cloth,0x7b7a48,.85f)};
                var shell=Draft.Coat("Shell",Kind.Glaze,0xd9c7a6,.35f);
                shell.SetFloat("_ClearCoatMask",.12f);
                shell.SetFloat("_Smoothness",.5f);
                var speck=Draft.Coat("Speckle",Kind.Rubber,0x6b4b36,.8f);
                var middle=new Vector3(2.75f,0,3.45f);
                for(int s=-1;s<=1;s+=2)
                {
                    draft.Box(board,middle+new Vector3(s*.46f,.10f,0),new Vector3(.03f,.20f,.80f),Quaternion.identity,.01f);
                    draft.Box(board,middle+new Vector3(0,.10f,s*.40f),new Vector3(.95f,.20f,.03f),Quaternion.identity,.01f);
                }
                draft.Box(dark,middle+Vector3.up*.02f,new Vector3(.9f,.03f,.78f),Quaternion.identity);
                for(int i=0;i<2600;i++)
                {
                    float a=draft.Draw(0,2*Mathf.PI),r=.08f+.32f*Mathf.Sqrt(draft.Draw(0,1));
                    float y=.07f+.17f*Mathf.SmoothStep(0,1,(r-.12f)/.22f)+draft.Draw(-.03f,.03f);
                    var p=middle+new Vector3(Mathf.Cos(a)*r*1.08f,y,Mathf.Sin(a)*r*.93f);
                    float yaw=a+Mathf.PI/2+draft.Draw(-.7f,.7f),half=draft.Draw(.05f,.13f);
                    var way=new Vector3(Mathf.Cos(yaw),draft.Draw(-.25f,.25f),Mathf.Sin(yaw))*half;
                    draft.Rod(straw[i%7==0?2:i%3==0?1:0],p-way,p+way,.0022f,4,.6f);
                }
                foreach(var (x,z,yaw,tilt) in new[]{(-.085f,.02f,20f,74f),(.075f,.07f,130f,68f),(.03f,-.10f,250f,78f)})
                {
                    var turn=Quaternion.Euler(tilt,yaw,0);
                    var at=middle+new Vector3(x,.165f,z);
                    draft.Lump(shell,at,new Vector3(.056f,.078f,.056f),turn,0,22,q=>-.07f*q.y);
                    for(int i=0;i<70;i++)
                    {
                        var q=new Vector3(draft.Draw(-1,1),draft.Draw(-1,1),draft.Draw(-1,1)).normalized;
                        var skin=Vector3.Scale(q,new Vector3(.056f,.078f,.056f))*(1-.07f*q.y);
                        float wide=draft.Draw(.0012f,.0036f);
                        draft.Lump(speck,at+turn*skin,new Vector3(wide,wide,.0007f),turn*Quaternion.LookRotation(q),0,4);
                    }
                }
                // The heater on two feet, turned to the nest.
                var way_=new Vector3(-1,0,-.55f).normalized;
                var stand=new Vector3(3.62f,.44f,3.85f);
                Unit(stand,way_,true);
                for(int s=-1;s<=1;s+=2) draft.Box(dark,stand+Vector3.Cross(Vector3.up,way_)*(s*.3f)+way_*.10f+Vector3.down*.365f,new Vector3(.05f,.15f,.30f),Quaternion.LookRotation(way_),.01f);
                Meter(new Vector3(2.2f,1.0f,4.44f),Vector3.back,"30*C",amber);
                root=draft.Stand(origin,facing);
                Shed(root,stand+way_*.45f,new Color(1,.42f,.14f),1.6f,2.8f);
                Stand(World(site,new Vector3(.6f,.05f,.2f)));
                yield return Settle(40);
                yield return View(only,site,new Vector3(1.55f,1.28f,1.75f),new Vector3(2.92f,.30f,3.62f),50,false);
                yield break;
            }

            // A bed as high as the sill, wall to wall behind the pane, with a walk in front of it.
            const float level=.93f;
            var holes=cold?Array.Empty<Vector3>():new[]{new Vector3(5.95f,.115f,3.35f),new Vector3(7.5f,.13f,2.75f),new Vector3(6.95f,.10f,3.95f)};
            float High(float x,float z)
            {
                float y=level+.13f*Rough(x,z,1.1f)+.035f*Rough(x,z,.23f)+(cold?.03f*Rough(x,z,.05f):.012f*Mathf.Sin(23*(x+.5f*z)+5*Rough(x,z,.7f)));
                y-=.05f*Mathf.SmoothStep(0,1,(1.95f-z)/.4f);
                foreach(var h in holes)
                {
                    float d=new Vector2(x-h.x,z-h.z).magnitude/h.y;
                    y+=.095f*Mathf.Exp(-(d-1.55f)*(d-1.55f)*2.6f)-.42f*Mathf.SmoothStep(1.12f,.55f,d);
                }
                return y;
            }
            var soil=cold?Draft.Coat("Peat",Kind.Grit,0x2b211a,.9f):Draft.Coat("Sand",Kind.Grit,0xb87f4c,.9f);
            soil.SetFloat("_Relief",cold?.7f:.32f);
            draft.Field(soil,new Rect(4.58f,1.62f,5.84f,2.82f),cold?300:360,cold?150:180,High);
            for(int i=0;i<2;i++) draft.Box(board,new Vector3(6.05f+i*2.93f,.46f,1.59f),new Vector3(2.9f,.93f,.06f),Quaternion.identity,.012f);
            draft.Box(metal,new Vector3(7.5f,.945f,1.59f),new Vector3(5.86f,.03f,.09f),Quaternion.identity,.01f);
            for(int i=0;i<5;i++) draft.Box(metal,new Vector3(4.75f+i*1.38f,.46f,1.54f),new Vector3(.06f,.92f,.05f),Quaternion.identity,.01f);
            Unit(new Vector3(cold?6.35f:6.5f,1.95f,4.42f),Vector3.back,!cold);
            Meter(new Vector3(4.42f,1.55f,1.66f),Vector3.left,cold?" 8*C":"26*C",cold?blue:amber);

            if(!cold)
            {
                var spoil=Draft.Coat("Fresh sand",Kind.Grit,0x9b6236,.9f);
                foreach(var h in holes) for(int i=0;i<240;i++)
                {
                    float a=draft.Draw(0,2*Mathf.PI),r=h.y*draft.Draw(1.1f,2.7f);
                    float x=h.x+Mathf.Cos(a)*r,z=h.z+Mathf.Sin(a)*r;
                    if(x<4.65f || x>10.35f || z<1.7f || z>4.38f) continue;
                    var s=draft.Draw(.003f,.010f);
                    draft.Lump(i%3==0?soil:spoil,new Vector3(x,High(x,z)+s*.4f,z),new Vector3(s,s*.75f,s),Quaternion.Euler(0,i*37,0),0,3);
                }
                // Dry skins of Panewort, their food, in a flat tray.
                var skin=new[]{Draft.Coat("Dry skin",Kind.Cloth,0xc9b48a,.7f),Draft.Coat("Dry skin dark",Kind.Cloth,0x8f7350,.7f)};
                var tray=new Vector3(8.75f,0,3.3f);
                tray.y=High(tray.x,tray.z)+.02f;
                draft.Box(metal,tray,new Vector3(.62f,.02f,.42f),Quaternion.Euler(0,12,0),.008f);
                for(int i=0;i<70;i++)
                {
                    var p=tray+new Vector3(draft.Draw(-.26f,.26f),draft.Draw(.015f,.06f),draft.Draw(-.17f,.17f));
                    draft.Lump(skin[i%2],p,new Vector3(draft.Draw(.02f,.05f),.003f,draft.Draw(.015f,.03f)),Quaternion.Euler(draft.Draw(-30,30),draft.Draw(0,360),draft.Draw(-30,30)),0,6,q=>.18f*Mathf.Sin(5*q.x+i));
                }
            }
            else
            {
                // Old thatch in loose mats on wet peat.
                var thatch=new[]{Draft.Coat("Thatch",Kind.Cloth,0x7d6a46,.85f),Draft.Coat("Wet thatch",Kind.Cloth,0x4f4029,.8f),Draft.Coat("Grey thatch",Kind.Cloth,0x8a8066,.85f)};
                foreach(var (cx,cz,wide,count) in new[]{(5.55f,3.62f,.42f,1500),(6.9f,2.7f,.6f,1500),(8.3f,3.6f,.8f,1600),(5.2f,2.2f,.25f,350)})
                    for(int i=0;i<count;i++)
                    {
                        float a=draft.Draw(0,2*Mathf.PI),r=wide*Mathf.Sqrt(draft.Draw(0,1));
                        float x=Mathf.Clamp(cx+Mathf.Cos(a)*r,4.7f,10.3f),z=Mathf.Clamp(cz+Mathf.Sin(a)*r*.7f,1.75f,4.3f);
                        var p=new Vector3(x,High(x,z)+draft.Draw(.002f,.05f)*(1-.6f*r/wide),z);
                        float yaw=draft.Draw(-.9f,.9f);
                        var way=new Vector3(Mathf.Cos(yaw),draft.Draw(-.12f,.12f),Mathf.Sin(yaw))*draft.Draw(.04f,.13f);
                        draft.Rod(thatch[i%5==0?2:i%2],p-way,p+way,.0021f,4,.5f);
                    }
                // The pane is coldest under the cooler, and the ice grows in from its frame.
                draft.Sheet(Draft.Clear("Frost",Color.white,HomeParts.FrostPicture(1,11),.35f),new Vector3(4.56f,1.5f,3),Vector3.back*1.0f,Vector3.up*.55f);
            }

            if(only=="home-habitat-wake")
            {
                var at=new Vector3(5.75f,0,2.35f);
                at.y=High(at.x,at.z)+.19f;
                Crate(draft,at,Quaternion.Euler(0,62,0),true,amber);
                var mist=Draft.Clear("Mist",new Color(1,1,1,.34f),MistPicture(),0);
                for(int i=0;i<16;i++)
                {
                    float a=i*2.4f,r=.10f+.028f*i;
                    var p=at+new Vector3(Mathf.Cos(a)*r,-.03f-.004f*i,Mathf.Sin(a)*r);
                    draft.Sheet(mist,p,Quaternion.Euler(0,i*50,0)*Vector3.right*.24f,(Vector3.up*.35f+Quaternion.Euler(0,i*50,0)*Vector3.forward).normalized*.17f);
                }
            }
            root=draft.Stand(origin,facing);
            if(!cold) Shed(root,new Vector3(6.5f,1.9f,3.85f),new Color(1,.45f,.17f),2.2f,3.6f);
            else Shed(root,new Vector3(6.35f,1.8f,3.9f),new Color(.62f,.82f,1),1.8f,3.4f);
            void Put(int species,float x,float z,float yaw,FaunaAct act=FaunaAct.Guard,float scale=1,float rest=0,float graze=0)
            {
                var a=Animal(species,root,new Vector3(x,High(x,z),z),yaw,Normal(High,x,z),act,scale);
                a.Rest=rest; a.Graze=graze;
                keeper.Animals.Add(a);
            }
            Vector3 eye,target;
            float fov;
            if(cold)
            {
                Put(FaunaKinds.Thatchcurl,4.90f,2.90f,-60);
                Put(FaunaKinds.Thatchcurl,4.98f,3.10f,-130,graze:1);
                Put(FaunaKinds.Thatchcurl,5.06f,2.76f,50);
                (eye,target,fov)=(new Vector3(3.92f,1.44f,2.62f),new Vector3(5.05f,1.08f,3.0f),52);
            }
            else if(only=="home-habitat-wake")
            {
                Put(FaunaKinds.Cellarer,6.02f,1.96f,40,FaunaAct.Walk);
                var a=Animal(FaunaKinds.Cellarer,root,new Vector3(5.75f,High(5.75f,2.35f)+.15f,2.35f)+Quaternion.Euler(0,62,0)*new Vector3(-.09f,0,0),62,Vector3.up);
                keeper.Animals.Add(a);
                (eye,target,fov)=(new Vector3(5.05f,1.78f,1.60f),new Vector3(5.92f,1.0f,2.30f),54);
            }
            else
            {
                Put(FaunaKinds.Cellarer,5.10f,2.80f,-62);
                Put(FaunaKinds.Cellarer,5.42f,3.22f,-150,FaunaAct.Walk);
                Put(FaunaKinds.Cellarer,6.55f,3.05f,-60,FaunaAct.Lick);
                Put(FaunaKinds.Cellarer,5.30f,2.42f,-35,FaunaAct.Walk,.62f);
                (eye,target,fov)=only=="home-habitat-in"?(new Vector3(7.35f,1.62f,1.35f),new Vector3(5.45f,.98f,3.0f),58):(new Vector3(3.15f,1.58f,2.15f),new Vector3(5.4f,1.14f,2.68f),50);
            }
            Stand(World(site,new Vector3(1.6f,.05f,only=="home-habitat-hot"?1.2f:2.2f)));
            yield return Settle(40);
            yield return View(only,site,eye,target,fov,false);
        }

        // Half a metre long, for two Cellarers side by side. `at` is the middle of its body.
        static void Crate(Draft d,Vector3 at,Quaternion turn,bool open,Material ink,bool small=false)
        {
            float w=small?.26f:.46f,h=.36f,l=small?.46f:.56f;
            Material skin=Draft.Coat("Crate",Kind.Paint,0xd8d5ca,.5f),edge=Draft.Coat("Crate edge",Kind.Rubber,0x23292c,.7f),pad=Draft.Coat("Crate padding",Kind.Cloth,0x5d7480,.85f,0x6f8894),
                rail=Draft.Coat("Crate rail",Kind.Metal,0x9a9d9b,.5f),mark=Draft.Coat("Crate mark",Kind.Paint,0xc9642a,.5f);
            void Box(Material m,Vector3 p,Vector3 size,float round=.006f) => d.Box(m,at+turn*p,size,turn,round);
            const float t=.032f;
            float low=-h/2,rim=h/2-.055f;
            Box(skin,new Vector3(0,low+.05f,0),new Vector3(w-.01f,.1f,l-.01f),.02f);
            for(int s=-1;s<=1;s+=2)
            {
                Box(skin,new Vector3(s*(w-t)/2,(low+rim)/2,0),new Vector3(t,rim-low,l),.012f);
                Box(skin,new Vector3(0,(low+rim)/2,s*(l-t)/2),new Vector3(w,rim-low,t),.012f);
                for(int k=-1;k<=1;k+=2) Box(edge,new Vector3(s*(w/2-.012f),low+.03f,k*(l/2-.012f)),new Vector3(.052f,.066f,.052f),.014f);
                // A handle at each end.
                for(int k=-1;k<=1;k+=2) d.Rod(rail,at+turn*new Vector3(k*.075f,.04f,s*(l/2)),at+turn*new Vector3(k*.075f,.04f,s*(l/2+.034f)),.007f);
                d.Rod(edge,at+turn*new Vector3(-.085f,.04f,s*(l/2+.034f)),at+turn*new Vector3(.085f,.04f,s*(l/2+.034f)),.011f,12);
            }
            // The bed inside: a soft floor, a ridge between the two, padded walls.
            Box(pad,new Vector3(0,low+.125f,0),new Vector3(w-2*t,.05f,l-2*t),.02f);
            if(!small) Box(pad,new Vector3(0,low+.17f,0),new Vector3(.026f,.07f,l-2*t),.012f);
            for(int s=-1;s<=1;s+=2)
            {
                Box(pad,new Vector3(s*(w/2-t-.007f),(low+rim)/2+.05f,0),new Vector3(.014f,rim-low-.12f,l-2*t),.006f);
                Box(pad,new Vector3(0,(low+rim)/2+.05f,s*(l/2-t-.007f)),new Vector3(w-2*t,rim-low-.12f,.014f),.006f);
            }
            // The lid is a frame round a window. Open, it stands up on its far long side.
            var hinge=new Vector3(-w/2,rim,0);
            var swing=open?Quaternion.Euler(0,0,104):Quaternion.identity;
            void Lid(Material m,Vector3 p,Vector3 size,float round=.008f) => d.Box(m,at+turn*(hinge+swing*(p+Vector3.right*(w/2))),size,turn*swing,round);
            const float brim=.058f;
            for(int s=-1;s<=1;s+=2)
            {
                Lid(skin,new Vector3(s*(w-brim)/2,.027f,0),new Vector3(brim,.054f,l),.014f);
                Lid(skin,new Vector3(0,.027f,s*(l-brim)/2),new Vector3(w,.054f,brim),.014f);
                Lid(edge,new Vector3(s*(w/2-brim-.004f),.036f,0),new Vector3(.012f,.040f,l-2*brim+.02f),.004f);
                Lid(edge,new Vector3(0,.036f,s*(l/2-brim-.004f)),new Vector3(w-2*brim+.02f,.040f,.012f),.004f);
                Lid(mark,new Vector3(w/2-.004f,.012f,s*l*.28f),new Vector3(.02f,.05f,.05f),.005f);
            }
            var up=turn*swing*Vector3.up;
            var pane=at+turn*(hinge+swing*new Vector3(w/2,.044f,0));
            Vector3 right=turn*swing*Vector3.right*(w/2-brim),ahead=turn*Vector3.forward*(l/2-brim);
            d.Sheet(Draft.Clear("Crate pane",new Color(.75f,.88f,.92f,.07f),null,.94f),pane,right,ahead);
            d.Sheet(Draft.Clear("Crate frost",Color.white,HomeParts.FrostPicture(open?.75f:.62f,small?5:23),.3f),pane-up*.004f,right,ahead);
            // Its reading on the long side that one looks at.
            var face=turn*Vector3.right;
            var middle=at+turn*new Vector3(w/2,.045f,0);
            d.Box(edge,middle+face*.003f,new Vector3(.008f,.085f,.20f),turn,.003f);
            d.Digits(ink,open?"26*C":" 3*C",middle+face*.0085f,turn*Vector3.forward,Vector3.up,.044f);
        }

        static IEnumerator SleepInTheHold()
        {
            Require(game.Hull==ShipType.Dray,"HELIOPAUSE_SHIP=Dray");
            // Two ordinary cases stand beside it under straps.
            Shipment Case(int slot,float x,float z,float turn)
            {
                var job=Shipment.EmptyBox();
                (job.Id,job.Slot,job.Stage,job.LoadedOnce,job.Lashed)=((slot+1).ToString("x32"),slot,FreightStage.Secured,true,true);
                (job.Rest,job.Turn)=(new Vector3(x,.183f,z),Quaternion.Euler(0,turn,0));
                return job;
            }
            Require(game.Manifest.Restore(new[]{Case(0,1.42f,-1.15f,90),Case(1,1.42f,-3.55f,90)},5000),"cases in the hold");
            Stand(new Vector3(-.9f,.05f,1.5f));
            yield return Settle(60);
            var draft=new Draft();
            var blue=Draft.Glow("Cold digits",new Color(.35f,.75f,1),3);
            var turn=Quaternion.Euler(0,196,0);
            var at=new Vector3(1.28f,.185f,-2.35f);
            Crate(draft,at,turn,false,blue);
            Crate(draft,new Vector3(1.62f,.185f,-1.72f),Quaternion.Euler(0,184,0),false,blue,true);
            var strap=Draft.Coat("Strap",Kind.Cloth,0xb8622a,.8f);
            var ring=Draft.Coat("Ring",Kind.Metal,0x9a9d9b,.5f);
            // One strap over each end of the lid, clear of the window, down to a ring in the floor.
            foreach(float z in new[]{-.251f,.251f})
            {
                Vector3 P(float x,float y) => at+turn*new Vector3(x,y,z);
                void Band(Vector3 a,Vector3 b) => draft.Box(strap,(a+b)/2,new Vector3((b-a).magnitude+.003f,.003f,.036f),turn*Quaternion.FromToRotation(Vector3.right,Quaternion.Inverse(turn)*(b-a).normalized),.001f);
                Band(P(-.234f,.182f),P(.234f,.182f));
                for(int s=-1;s<=1;s+=2) { Band(P(s*.234f,.182f),P(s*.36f,-.165f)); draft.Rod(ring,P(s*.36f,-.183f),P(s*.36f,-.160f),.024f,16); }
            }
            // The lead that feeds it.
            var lead=Draft.Coat("Lead",Kind.Rubber,0x1a1d1f,.7f);
            Vector3 last=default;
            for(int i=0;i<=28;i++)
            {
                float t=i/28f;
                var p=Vector3.Lerp(at+turn*new Vector3(-.19f,-.05f,-.30f),new Vector3(2.0f,.02f,-1.35f),t);
                p.y=Mathf.Lerp(.13f,.014f,Mathf.Clamp01(t*4));
                p.x+=.10f*Mathf.Sin(t*Mathf.PI*2);
                if(i>0) draft.Rod(lead,last,p,.009f,8);
                last=p;
            }
            var root=draft.Stand(Vector3.zero,Quaternion.identity);
            Shed(root,at+Vector3.up*.10f,new Color(.7f,.88f,1),.13f,.42f);
            var keeper=new GameObject("Keeper").AddComponent<Keeper>();
            for(int s=-1;s<=1;s+=2)
                keeper.Animals.Add(Animal(FaunaKinds.Cellarer,root,at+turn*new Vector3(s*.090f,-.045f,-.012f),turn.eulerAngles.y+(s>0?0:180),Vector3.up,FaunaAct.Guard,.86f));
            yield return shot(only,new Vector3(.62f,1.32f,-3.02f),new Vector3(1.34f,.26f,-2.24f),50);
            // The same from the walkway, to see the ship round it.
            only+=",home-habitat-hold";
            yield return shot("home-habitat-hold",new Vector3(-.55f,1.62f,-4.6f),new Vector3(1.0f,.55f,-1.6f),62);
        }

        static void CheckBread(HomeSite site)
        {
            var cargo=game.FounderCases.Values.Single();
            var id=cargo.bed.id;
            var pack=new ItemStore(ItemStore.Pack);
            cargo.broodSeconds=FounderCargo.RationSeconds;
            cargo.exposure=0;
            cargo.growing=true;
            cargo.Attend(true,1,CellarerRoom.Condition.Fine);
            cargo.feedSeconds=FounderCargo.RationSeconds;
            cargo.Tend(1);
            Require(cargo.Hatched && !cargo.Grown && cargo.breadSeconds==0 && !cargo.TakeBread(pack),"no third ration");
            cargo.broodSeconds=FounderCargo.GrownAt-FounderCargo.RationSeconds;
            cargo.feedSeconds=FounderCargo.RationSeconds;
            cargo.youngFeedSeconds=FounderCargo.RationSeconds;
            cargo.Tend(3599);
            Require(cargo.BreadMinutes==1 && !cargo.Bread && !cargo.Grown,"last productive minute");
            game.FounderCases[id]=cargo;
            game.AttendFounders(null,86400);
            var saved=JsonUtility.ToJson(new JourneyRecord {FounderCases=game.SaveCases()});
            game.RestoreCases(JsonUtility.FromJson<JourneyRecord>(saved).FounderCases);
            cargo=game.FounderCases[id];
            cargo.Tend(86400);
            Require(!cargo.Grown && !cargo.Bread,"absence before maturity and harvest");
            cargo.growing=true;
            cargo.Attend(true,1,CellarerRoom.Condition.Fine);
            cargo.Tend(1);
            pack.Open=0;
            Require(cargo.Grown && cargo.Bread && !cargo.TakeBread(pack) && cargo.Bread,"full pack keeps surplus");
            pack.Open=uint.MaxValue;
            Require(cargo.TakeBread(pack) && !cargo.TakeBread(pack),"one take");
            cargo.feedSeconds=cargo.youngFeedSeconds=FounderCargo.RationSeconds;
            cargo.Tend(3600);
            Require(cargo.Bread && pack.Holds(Inventory.Tool.Cellarbread)==1,"second crop");
            using var session=new CrewSession(game);
            game.FounderCases[id]=cargo;
            using var guest=new CrewTrays(session,game);
            using var packet=new BinaryReader(new MemoryStream(CrewTrays.CasePacket(cargo)));
            Require(guest.Receive(0,packet)==Verdict.Applied && game.FounderCases[id] is {Bread:true,Grown:true},"late guest");
            Debug.Log("LOOK Cellarbread rations, absence, save, maturity, full pack, regrowth and guest passed");
        }

        static IEnumerator BedKnocks(HomeSite site,Vector3 here,Vector3 target)
        {
            game.enabled=false;
            var cargo=game.FounderCases.Values.Single();
            var room=site.Beds[cargo.fitting].Room;
            var eye=game.eyes.transform;
            var priorEye=(eye.position,eye.rotation,game.eyes.fieldOfView);
            eye.SetPositionAndRotation(here,Quaternion.LookRotation(target-here));
            bool bread=only=="home-habitat-bread";
            game.eyes.fieldOfView=bread?35:40;
            T Part<T>(object owner,string field) => (T)owner.GetType().GetField(field,Deep).GetValue(owner);
            var colonies=game.Fauna.Colonies;
            float prior=Time.captureDeltaTime,volume=AudioListener.volume;
            Time.captureDeltaTime=1f/30;
            using var film=File.Create(Path.Combine(folder,"bed-film.txt"));
            using var sound=new BinaryWriter(File.Create(Path.Combine(folder,"bed-audio.txt")));
            using var notes=new StreamWriter(Path.Combine(folder,"bed.txt")) {AutoFlush=true};
            notes.WriteLine($"{AudioSettings.outputSampleRate} Hz stereo {cargo.first} and {cargo.second} bed {cargo.fitting}/{cargo.tray}");
            var image=new Texture2D(1280,720,TextureFormat.RGB24,false);
            bool recording=AudioRenderer.Start();
            AudioListener.volume=game.Settings.volume;
            try
            {
                int taps=0;
                int lastBeat=0;
                for(int i=0;i<300;i++)
                {
                    if(bread && i==85)
                    {
                        Require(cargo.TakeBread(game.Pack.Store),"take second crop");
                        game.FounderCases[cargo.bed.id]=cargo;
                        game.SwitchSound(true);
                        notes.WriteLine("Second crop taken");
                    }
                    if(bread) BinarySystem.Advance(1f/30);
                    room.Celsius=i<(bread?120:30)?28:i<220?28.1:i<255?26:34;
                    if(i==255) eye.position=here+eye.right*25;
                    if(i==265) eye.position=here;
                    if(i>=289) room.Celsius=26;
                    if(i is 0 or 30 or 220 or 255 or 265 or 289)
                    {
                        var reading=game.InspectFounders(site,cargo,out _);
                        notes.WriteLine($"{i} {room.Celsius} C {reading.Pair} {reading.Issue}");
                    }
                    yield return frames(1);
                    var audio=Part<CellarerAudio>(colonies,"indoor");
                    int beat=audio==null?0:Part<int>(audio,"beat");
                    if(beat!=lastBeat && beat>0)
                    {
                        notes.WriteLine($"{i} seat {audio.HeatMouth} {Part<AudioSource>(audio,"voice").clip.name}");
                        taps++;
                    }
                    lastBeat=beat;
                    if(i is 219 or 254 or 264 or 288 or 299) notes.WriteLine($"{i} taps {taps} warnings {Part<IList>(colonies,"warnings").Count}");
                    if(recording)
                    {
                        int count=AudioRenderer.GetSampleCountForCaptureFrame();
                        using var buffer=new NativeArray<float>(2*count,Allocator.Temp);
                        if(count>0 && AudioRenderer.Render(buffer))
                            foreach(float sample in buffer) sound.Write((short)Mathf.Clamp(sample*32767,-32768,32767));
                    }
                    if(i>=255) continue;
                    var source=screen();
                    var small=RenderTexture.GetTemporary(image.width,image.height,0,RenderTextureFormat.ARGB32);
                    var active=RenderTexture.active;
                    if(SystemInfo.graphicsUVStartsAtTop) Graphics.Blit(source,small,new Vector2(1,-1),Vector2.up);
                    else Graphics.Blit(source,small);
                    RenderTexture.active=small;
                    image.ReadPixels(new Rect(0,0,image.width,image.height),0,0);
                    RenderTexture.active=active;
                    RenderTexture.ReleaseTemporary(small);
                    var jpg=image.EncodeToJPG(92);
                    film.Write(jpg,0,jpg.Length);
                }
            }
            finally
            {
                if(recording) AudioRenderer.Stop();
                UnityEngine.Object.Destroy(image);
                (eye.position,eye.rotation,game.eyes.fieldOfView)=priorEye;
                Time.captureDeltaTime=prior;
                AudioListener.volume=volume;
                game.enabled=true;
            }
        }
    }
}
#endif
