using System;
using System.Collections;
using System.Diagnostics;
using UnityEditor;
using UnityEngine;
using Debug=UnityEngine.Debug;

namespace Heliopause
{
    // The line where water meets land, from the eye of a walker and of a driver.
    // HELIOPAUSE_LOOK_VIEWS=shore/0.1.3/beach.rocks.pond/walk.feet/day.low picks
    // worlds, places, views and skies. An empty part takes all of them.
    public static partial class LookViews
    {
        struct Strand { public double East, North; public Vector2 Out; }
        static double ShoreEast, ShoreNorth;

        static float SeaFloor(double x,double z) => OceanWorld.Height(x,z)+OpenOcean.Draft-OceanWorld.Waterline(x,z);

        // Uphill to downhill over a stride of the coast, not over one triangle.
        static Vector2 Fall(double x,double z,float reach) => new Vector2(SeaFloor(x-reach,z)-SeaFloor(x+reach,z),SeaFloor(x,z-reach)-SeaFloor(x,z+reach))/(2*reach);

        // The nearest waterline to the landing site that suits, walking out in rings.
        static bool Seek(double east,double north,Func<double,double,bool> suits,float reach,out Strand found)
        {
            found=default;
            for(float r=12;r<reach;r+=8)
            {
                int n=Mathf.CeilToInt(2*Mathf.PI*r/10);
                for(int i=0;i<n;i++)
                {
                    float a=2*Mathf.PI*i/n;
                    double x=east+r*Mathf.Cos(a), z=north+r*Mathf.Sin(a);
                    if(SeaFloor(x,z)>-.35f || !suits(x,z)) continue;
                    // Climb back to dry ground, then close in on the waterline.
                    var fall=Fall(x,z,6);
                    if(fall.sqrMagnitude<1e-5f) continue;
                    fall.Normalize();
                    float dry=0;
                    while(dry<60 && SeaFloor(x-fall.x*dry,z-fall.y*dry)<.02f) dry+=.5f;
                    if(dry>=60) continue;
                    float lo=dry-.5f, hi=dry;
                    for(int k=0;k<12;k++) { float m=(lo+hi)*.5f; if(SeaFloor(x-fall.x*m,z-fall.y*m)<0) lo=m; else hi=m; }
                    found.East=x-fall.x*lo;
                    found.North=z-fall.y*lo;
                    found.Out=Fall(found.East,found.North,5).normalized;
                    return true;
                }
            }
            return false;
        }

        static bool Enclosed(double x,double z)
        {
            for(int i=0;i<24;i++)
            {
                float a=i*Mathf.PI/12;
                bool land=false;
                for(float r=8;r<70 && !land;r+=6) land=SeaFloor(x+r*Mathf.Cos(a),z+r*Mathf.Sin(a))>.25f;
                if(!land) return false;
            }
            return true;
        }

        static Vector3 ShorePoint(double x,double z,float up)
        {
            float y=OceanWorld.TryFloor(x,z,out float floor) ? floor : OceanWorld.Height(x,z);
            return new Vector3((float)(x-ShoreEast),y+up-game.Local.Position.y,(float)(z-ShoreNorth));
        }

        // An hour with the sun at this height, as far over the water as it gets.
        static double Hour(Strand s,float low,float high,float over)
        {
            double best=0;
            float score=float.NegativeInfinity;
            for(double t=0;t<SolarSystem.Period;t+=SolarSystem.Period/3000)
            {
                var star=SolarSystem.Surface(OceanWorld.World,s.East/OceanWorld.Radius,s.North/OceanWorld.Radius,0,t);
                if(star.Visibility<.99f) continue;
                var flat=new Vector2(star.Direction.x,star.Direction.z).normalized;
                float miss=Mathf.Max(0,Mathf.Max(low-star.Direction.y,star.Direction.y-high));
                float value=-20*miss-Mathf.Abs(Vector2.Dot(flat,s.Out)-over);
                if(value>score) { score=value; best=t; }
            }
            return best;
        }

        // Walk along the existing waterline to a view back at a promontory.
        // The survey uses the same bed in the old and new flight.
        static void Bay(ref Strand shore, bool pocket)
        {
            const int side=IslandStream.Side;
            int x0=(int)Math.Floor(shore.East/side), z0=(int)Math.Floor(shore.North/side);
            float best=float.NegativeInfinity;
            int candidates=0;
            for(int j=-6;j<=6;j++)
            for(int i=-6;i<=6;i++)
            {
                var at=IslandStream.SurveyHeadland(x0+i,z0+j,pocket);
                if(at==default) continue;
                candidates++;
                double x=(x0+i)*side+at.x, z=(z0+j)*side+at.y;
                var sea=Fall(x,z,8).normalized;
                if(pocket)
                {
                    if(Enclosed(x,z) || SeaFloor(x+22*sea.x,z+22*sea.y)>-.5f) continue;
                    float rank=-Mathf.Abs(SeaFloor(x,z))*4-Mathf.Abs(Fall(x,z,8).magnitude-.075f)*8;
                    if(rank<=best) continue;
                    best=rank;
                    shore=new Strand { East=x,North=z,Out=sea };
                    continue;
                }
                var along=new Vector2(sea.y,-sea.x);
                for(int d=32;d<=60;d+=7)
                {
                    double a=x-d*along.x,b=z-d*along.y;
                    float offset=-16;
                    while(offset<16 && SeaFloor(a+offset*sea.x,b+offset*sea.y)>0) offset+=.5f;
                    if(offset>=16 || offset<=-16) continue;
                    a+=offset*sea.x;
                    b+=offset*sea.y;
                    var fall=Fall(a,b,6);
                    float slope=fall.magnitude;
                    if(slope<.015f || slope>.17f || Vector2.Dot(sea,fall.normalized)<.83f) continue;
                    var n=fall.normalized;
                    if(SeaFloor(a+20*n.x,b+20*n.y)>-.32f || SeaFloor(a-7*n.x,b-7*n.y)<.14f) continue;
                    float score=-Mathf.Abs(slope-.081f)*8-Mathf.Abs(offset+4)*.022f-d*.008f;
                    for(int k=5;k<d-9;k+=5)
                        score-=Mathf.Max(0,SeaFloor(a+(x-a)*k/d,b+(z-b)*k/d)-.42f);
                    if(score<=best) continue;
                    best=score;
                    shore=new Strand { East=a,North=b,Out=n };
                }
            }
            if(pocket && float.IsNegativeInfinity(best)) throw new InvalidOperationException("No open pocket beach found");
            Debug.Log($"LOOK bay score {best} among {candidates} sites");
        }

        static IEnumerator Shores()
        {
            string shore=Only switch
            {
                "shore-cove" or "shore-sand" or "shore-wrack" => "shore/0/cove/bay.wrack/day",
                "shore-slabs" => "shore/0/boulders/slabs/day",
                "shore-shelves" => "shore/0/pocket/inlet/day",
                "shore-before" => "shore/0/oldbay/bay.wrack/day",
                _ => Only
            };
            var parts=(shore+"////").Split('/');
            string[] Pick(string asked,params string[] all) => asked.Length==0 ? all : asked.Split('.');
            if(parts[2] is "cove" or "oldbay")
            {
                var low=FlightSettings.Parse(game.Settings.Write());
                low.Choose("Low");
                low.Revision++;
                game.Settings=low;
                PictureOptions.Forced=true;
                yield return Frames(3);
                PictureOptions.Forced=false;
                var pipeline=(UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset)UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
                Debug.Log($"LOOK beach {low.preset} shadows {pipeline.shadowDistance} m plants {FloraField.Distance} scale {pipeline.renderScale} preview {IslandStream.PreviewBeach}");
            }
            game.enabled=false;
            game.GetComponent<CharacterController>().enabled=false;
            Helmet(false);
            {
                var watch=Stopwatch.StartNew();
                float sum=0;
                for(int i=0;i<20000;i++) sum+=OceanWorld.Height(i*8.0,i*3.0);
                Debug.Log(FormattableString.Invariant($"LOOK height {watch.Elapsed.TotalMilliseconds/20:F3} us each {sum:F0}"));
            }
            foreach(var number in Pick(parts[1],"0","1","2","3"))
            {
                OceanWorld.World=int.Parse(number);
                var home=LandingSite.Find(1);
                foreach(var place in Pick(parts[2],"beach","rocks","pond"))
                {
                    var clock=Stopwatch.StartNew();
                    bool found=Seek(home.East,home.North,place switch
                    {
                        "boulders" => (x,z)=>OceanWorld.Height(x,z)<0 && Fall(x,z,8).magnitude<.16f && !Enclosed(x,z),
                        "rocks" => (x,z)=>Fall(x,z,4).magnitude>.34f && SeaFloor(x,z)>-3,
                        "pond" => (x,z)=>Enclosed(x,z),
                        "reeds" => (x,z)=>Fall(x,z,6).magnitude<.09f && Habitat.Sample(x,z,-.2f,Vector3.up).Grass>.4f,
                        _ => (x,z)=>Fall(x,z,8).magnitude<.16f && !Enclosed(x,z)
                    },place is "pond" or "reeds" ? 9000 : 6000,out var strand);
                    if(found && (place is "cove" or "oldbay" or "pocket")) Bay(ref strand,place=="pocket");
                    double away=Math.Sqrt(Math.Pow(strand.East-home.East,2)+Math.Pow(strand.North-home.North,2));
                    Debug.Log(FormattableString.Invariant($"LOOK shore {OceanWorld.Name(OceanWorld.World)} {place} found {found} {away:F0} m from the landing at {strand.East:F1},{strand.North:F1} facing {strand.Out} fall {Fall(strand.East,strand.North,5).magnitude:F3} in {clock.ElapsedMilliseconds} ms"));
                    if(!found) continue;
                    foreach(var sky in Pick(parts[4],"day","low","rain","wind"))
                        yield return Strandline(strand,number+"-"+place,sky,Pick(parts[3],"walk","feet","along","trike","back","high"));
                }
            }
            Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
            EditorApplication.Exit(failed?1:0);
        }

        // The shader draws the water that the hull floats on and the boots wade
        // in. Compare the two at every depth around this place.
        static void Agree(Strand s,string place)
        {
            const int Side=128;
            double east=game.Latitude*OceanWorld.Radius, north=game.SurfaceAngle*OceanWorld.Radius;
            var air=game.weather.Airflow;
            var sea=new SeaState();
            sea.Sample(east,north,air,(double)Get(air,"SeaTime"));
            sea.Upload();
            var points=new Color[Side*Side];
            for(int i=0;i<points.Length;i++)
                points[i]=new((float)(s.East-east)+(i%Side-Side/2)*.77f,(float)(s.North-north)+(i/Side-Side/2)*.77f,0,0);
            var input=new Texture2D(Side,Side,TextureFormat.RGBAFloat,false,true) { filterMode=FilterMode.Point };
            input.SetPixels(points);
            input.Apply();
            var target=RenderTexture.GetTemporary(Side,Side,0,RenderTextureFormat.ARGBFloat,RenderTextureReadWrite.Linear);
            var material=new Material(AssetDatabase.LoadAssetAtPath<Shader>("Assets/Heliopause/Editor/SeaProbe.shader"));
            Graphics.Blit(input,target,material);
            var read=UnityEngine.Rendering.AsyncGPUReadback.Request(target,0);
            read.WaitForCompletion();
            var drawn=read.GetData<Color>();
            float level=0, column=0, high=float.MinValue, low=float.MaxValue;
            int wet=0;
            string worst="";
            for(int i=0;i<points.Length;i++)
            {
                float height=sea.Surface(new Vector3(points[i].r,0,points[i].g),out float depth);
                if(!float.IsFinite(height) || !float.IsFinite(drawn[i].r))
                    Debug.LogError(FormattableString.Invariant($"LOOK {place} no level at {points[i].r:F2},{points[i].g:F2}: felt {height}, drawn {drawn[i].r}, {depth:F3} m deep , {string.Join(" ",Shader.GetGlobalVector("_Surf"),Shader.GetGlobalVector("_WaveOffset"))}"));
                level+=(height-drawn[i].r)*(height-drawn[i].r)/points.Length;
                if(Mathf.Abs(depth-drawn[i].g)>column) { column=Mathf.Abs(depth-drawn[i].g); worst=FormattableString.Invariant($"{points[i].r:F1},{points[i].g:F1} is {depth:F2} deep, drawn {drawn[i].g:F2} at {drawn[i].b:F1},{drawn[i].a:F1}"); }
                if(depth<=0) continue;
                wet++;
                high=Mathf.Max(high,height);
                low=Mathf.Min(low,height);
            }
            // The front of a breaker is a step. A hair of difference in where it
            // stands is a hand in height there, so weigh all places alike.
            level=Mathf.Sqrt(level);
            RenderTexture.ReleaseTemporary(target);
            UnityEngine.Object.Destroy(input);
            UnityEngine.Object.Destroy(material);
            Debug.Log(FormattableString.Invariant($"LOOK {place} drawn and felt water differ by {level*1000:F1} mm rms in level and {column*1000:F1} mm in depth, worst at {worst}, {wet} wet places between {low:F2} and {high:F2} m"));
            if(wet==0 || !(level<=.01f && column<=.005f)) Debug.LogError("LOOK The drawn sea is not the one that carries weight.");
        }

        static IEnumerator Strandline(Strand s,string place,string sky,string[] views)
        {
            var preset=sky switch { "rain"=>WeatherPreset.Rain, "wind"=>WeatherPreset.Gusts, "squall"=>WeatherPreset.Squall, "hurricane"=>WeatherPreset.Hurricane, _=>WeatherPreset.Clear };
            Vector2 n=s.Out, t=new(n.y,-n.x);
            BinarySystem.Reset(sky=="low" ? Hour(s,.09f,.13f,.75f) : Hour(s,.45f,.7f,.2f));
            foreach(var view in views)
            {
                deadline=EditorApplication.timeSinceStartup+600;
                // Inland and along the shore of the eye, its height, what it
                // faces across and along the shore, its pitch and lens.
                var (back,aside,up,across,along,pitch,fov)=view switch
                {
                    "inlet" => (8f,0f,1.68f,1f,0f,-10f,60f),
                    "bay" => (5.6f,0f,1.68f,.13f,1f,-8f,54f),
                    "wrack" => (4.2f,0f,1.38f,.66f,1f,-34f,57f),
                    "feet" => (1.1f,0f,1.68f,1f,.25f,-52f,60f),
                    "near" => (.9f,0f,.62f,1f,.7f,-22f,50f),
                    // Nearly in it, out in it looking back, and from a ledge above.
                    "low" => (.8f,0f,.30f,.35f,1f,-3f,60f),
                    "neck" => (-6f,0f,1.6f,-1f,.8f,-4f,64f),
                    "ledge" => (2f,0f,6f,1f,.35f,-48f,62f),
                    "along" => (2.6f,0f,1.68f,.16f,1f,-10f,60f),
                    "trike" => (15f,0f,1.42f,1f,.35f,-6f,62f),
                    "back" => (-7f,0f,1.55f,-1f,.35f,-11f,60f),
                    "wide" => (24f,0f,11f,1f,.5f,-15f,58f),
                    "high" => (150f,0f,200f,1f,.2f,-40f,60f),
                    _ => (3.2f,0f,1.68f,1f,.75f,-17f,62f)
                };
                game.Local.ManualEntry(s.East/OceanWorld.Radius,s.North/OceanWorld.Radius,3,Vector3.zero);
                for(int i=0;i<12;i++) { game.weather.Simulate(game,1f/30); yield return Frames(1); }
                // Walk along the shore until no rock stands in the way.
                double x=0, z=0;
                for(int i=0;i<24;i++)
                {
                    float walk=aside+(i%2==0 ? 1 : -1)*3*((i+1)/2);
                    double ex=s.East+t.x*walk, ez=s.North+t.y*walk;
                    float edge=-14;
                    while(edge<14 && SeaFloor(ex+n.x*edge,ez+n.y*edge)>0) edge+=.1f;
                    (x,z)=(ex+n.x*(edge-back),ez+n.y*(edge-back));
                    if(edge<14 && !OceanWorld.OverlapsRock(x,z,1.4f)) break;
                }
                if(view=="slabs")
                {
                    // Stand inland of a broad rock with clear ground behind it.
                    for(int i=0;i<90;i++) { game.weather.Simulate(game,1f/30); yield return Frames(1); }
                    var rocks=new Vector3[2048];
                    int count=OceanWorld.RockSurvey(s.East,s.North,48,rocks);
                    float best=0;
                    for(int j=0;j<count;j++)
                    {
                        var r=rocks[j];
                        double ex=s.East+r.x, ez=s.North+r.y;
                        float floor=SeaFloor(ex,ez);
                        if(floor<-.2f || floor>1.2f || r.z<.9f) continue;
                        float range=2.2f*r.z+1.15f;
                        double px=ex-n.x*range, pz=ez-n.y*range;
                        float score=r.z-.012f*r.magnitude;
                        if(score<=best || OceanWorld.OverlapsRock(px,pz,.55f) || SeaFloor(px,pz)<0) continue;
                        best=score;
                        (x,z)=(px,pz);
                        across=1;
                        along=.18f;
                        pitch=Mathf.Atan2(floor+.48f*r.z-SeaFloor(px,pz)-up,range)*Mathf.Rad2Deg;
                        fov=48;
                    }
                    if(best==0) throw new InvalidOperationException("No exposed shore boulder in sight");
                }
                // The ship is the origin of the water grid. Keep it aside, out of sight.
                ShoreEast=s.East-n.x*(back+46)-t.x*38;
                ShoreNorth=s.North-n.y*(back+46)-t.y*38;
                float deck=Mathf.Max(0,OceanWorld.Height(ShoreEast,ShoreNorth))+(up>100 ? up : 3);
                game.Local.ManualEntry(ShoreEast/OceanWorld.Radius,ShoreNorth/OceanWorld.Radius,deck,Vector3.zero);
                game.StopTurn(Quaternion.identity);
                game.weather.Simulate(game,1f/30);
                // The wearer stands behind the eye and out of the picture.
                game.transform.position=ShorePoint(x-n.x*2-(n.x*across+t.x*along)*3,z-n.y*2-(n.y*across+t.y*along)*3,0);
                var eye=up>100 ? new Vector3((float)(x-ShoreEast),0,(float)(z-ShoreNorth)) : ShorePoint(x,z,up);
                eye.y=Mathf.Max(eye.y,up*.6f-game.Local.Position.y);
                var way=new Vector3(n.x*across+t.x*along,0,n.y*across+t.y*along).normalized;
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(way*Mathf.Cos(pitch*Mathf.Deg2Rad)+Vector3.up*Mathf.Sin(pitch*Mathf.Deg2Rad)));
                game.eyes.fieldOfView=fov;
                game.weather.DebugPanel.Set(game,preset);
                for(int i=0;i<150;i++) { game.weather.Simulate(game,1f/30); yield return Frames(1); }
                while(ShaderUtil.anythingCompiling) yield return Frames(1);
                string label=$"{place}-{view}-{sky}";
                // The same surf a moment apart: up the beach and back again.
                int shots=sky=="run" ? 8 : 1;
                for(int k=0;k<shots;k++)
                {
                    if(k>0) for(int i=0;i<45;i++) { game.weather.Simulate(game,1f/30); yield return Frames(1); }
                    if((place!="0-cove" && place!="0-oldbay") || Environment.GetEnvironmentVariable("HELIOPAUSE_SHARED")!="0")
                        Save(shots>1 ? label+k : label);
                }
                Agree(s,label);
                // The least of many frames is the cost with the fewest neighbours.
                var timing=new FrameTiming[1];
                double gpu=double.MaxValue;
                var samples=new System.Collections.Generic.List<double>(160);
                for(int i=0;i<160;i++)
                {
                    game.weather.Simulate(game,1f/30);
                    FrameTimingManager.CaptureFrameTimings();
                    yield return Frames(1);
                    if(FrameTimingManager.GetLatestTimings(1,timing)>0 && timing[0].gpuFrameTime>0)
                    {
                        gpu=Math.Min(gpu,timing[0].gpuFrameTime);
                        if(i>=20) samples.Add(timing[0].gpuFrameTime);
                    }
                }
                samples.Sort();
                if(samples.Count>0 && (place is "0-cove" or "0-oldbay"))
                    Debug.Log(FormattableString.Invariant($"LOOK {Only} {view} GPU median {samples[samples.Count/2]:F3} ms over {samples.Count} frames at {game.eyes.pixelWidth}x{game.eyes.pixelHeight}"));
                var air=game.weather.Airflow;
                Debug.Log(FormattableString.Invariant($"LOOK {label} gpu={gpu:F3} outside {game.Outside} eye {eye.y+game.Local.Position.y:F2} m wind {air.Wind.magnitude:F1} storm {air.Storm:F2} rain {air.Rain:F2} sun {SolarSystem.Observe(game).Direction}"));
            }
        }
    }
}
