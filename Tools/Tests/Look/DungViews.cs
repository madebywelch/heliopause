using System;
using System.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("pasture-rest")]
        static IEnumerator PastureRest(Vector3 spot,Vector3 light)
        {
            deadline+=900;
            Helmet(false);
            game.Pack.Stow();
            RunChecks.Planting t=null;
            DungPat pat=default;
            Vector2 view=default;
            foreach(int seed in new[]{741,722,701,703,742,740,720,700})
            {
                game.Dung.Clear();
                foreach(var step in RunChecks.Plant(game,seed,26,true,x=>t=x)) yield return step;
                if(t.fault!=null) continue;
                int seen=0;
                for(int tick=0;tick<9000 && pat.id==0;tick++)
                {
                    t.Live(true,tick);
                    if(tick%80==0) yield return Frames(1);
                    while(seen<game.Dung.Count)
                    {
                        var candidate=game.Dung[seen++];
                        if(candidate.units<3 || candidate.Distance(t.feetEast,t.feetNorth)>110*110) continue;
                        for(int i=0;i<game.Fauna.Count;i++)
                        {
                            var p=game.Fauna[i];
                            if(p.Herd!=t.home.key || p.Rest<.9f || candidate.Distance(p.East,p.North)>2) continue;
                            if(!BedView(candidate,p,out view)) continue;
                            pat=candidate;
                            break;
                        }
                    }
                }
                if(pat.id!=0) break;
            }
            if(pat.id==0) throw new InvalidOperationException("No wild Reedhart settled after eating");
            var suit=Array.FindAll(game.GetComponentsInChildren<Renderer>(),r=>r.enabled);
            foreach(var part in suit) part.enabled=false;
            var up=Quaternion.Inverse(game.Rotation)*Vector3.up;
            IEnumerator Take(string label,Vector2 from,float aim,float fov)
            {
                (t.feetEast,t.feetNorth)=(pat.east+from.x,pat.north+from.y);
                for(int i=0;i<55 || ShaderUtil.anythingCompiling;i++)
                {
                    t.Stand(true);
                    var eye=game.eyes.transform.position;
                    var target=t.At(pat.east,pat.north,aim);
                    game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye,up));
                    game.eyes.fieldOfView=fov;
                    game.weather.Simulate(game,1f/4000);
                    t.plants.Refresh(false);
                    game.Fauna.Tick(0);
                    yield return Frames(1);
                }
                Save(label);
            }
            yield return Take("pasture-rest-1",view,.55f,46);
            for(int tick=0;tick<240;tick++)
            {
                t.Live(false,tick);
                if(tick%60==0) yield return Frames(1);
            }
            yield return Take("pasture-rest-2",view.normalized*.72f,.04f,26);
            CheckPat(pat);
            foreach(var part in suit) if(part) part.enabled=true;
            game.enabled=true;
        }

        static bool BedView(DungPat pat,FaunaContact subject,out Vector2 view)
        {
            var side=new Vector2(-subject.Direction.y,subject.Direction.x);
            var sun=game.Sun.Direction;
            var light=new Vector2(sun.x,sun.z).normalized;
            float best=float.NegativeInfinity;
            view=default;
            for(int step=0;step<36;step++)
            {
                float angle=step*10*Mathf.Deg2Rad;
                var axis=side*Mathf.Cos(angle)+subject.Direction*Mathf.Sin(angle);
                var eye=axis*4+subject.Direction*(.55f*subject.Scale);
                float clearance=2;
                for(int i=0;i<game.Fauna.Count;i++)
                {
                    var p=game.Fauna[i];
                    if(p.Herd!=subject.Herd || p.Id==subject.Id) continue;
                    var centre=new Vector2((float)(p.East-pat.east),(float)(LifeLand.Nearest(p.North,pat.north)-pat.north));
                    // Leave room for the whole resting body in the frame, narrowing to the eye.
                    for(int part=-1;part<=2;part++)
                    {
                        var point=centre+p.Direction*(part*.65f*p.Scale);
                        float along=Mathf.Clamp01(Vector2.Dot(point,eye)/eye.sqrMagnitude);
                        float gap=(point-eye*along).magnitude-.72f*p.Scale-(1-along)*subject.Scale;
                        clearance=Mathf.Min(clearance,gap);
                    }
                }
                if(clearance<0) continue;
                float score=clearance+Mathf.Abs(Mathf.Cos(angle))+.4f*Vector2.Dot(axis,light);
                if(score<=best) continue;
                best=score;
                view=eye;
            }
            return view!=default;
        }

        // A town left to itself until a burrow has dug enough to leave a heap.
        [LookView("stonepip-pellets")]
        static IEnumerator StonepipPellets(Vector3 spot,Vector3 light)
        {
            deadline+=600;
            Helmet(false);
            game.enabled=false;
            var random=new System.Random(4);
            var sites=new LifeSite[16];
            var plants=game.weather.GetComponent<FloraField>();
            // Where the survey puts them, not on ground of our own choosing.
            for(int trial=0,towns=0;trial<4000 && towns<5;trial++)
            {
                uint deme=LifeAtlas.DemeAt((random.NextDouble()-.5)*OceanWorld.Radius,(random.NextDouble()-.5)*2*Math.PI*OceanWorld.Radius);
                LifeAtlas.Survey(deme);
                if(LifeAtlas.Colonies(deme,sites)==0) continue;
                var site=sites[0];
                game.Local.ManualEntry((site.East+50)/OceanWorld.Radius,site.North/OceanWorld.Radius,site.Height+4,Vector3.zero);
                if(SolarSystem.Observe(game).Direction.y is <.42f or >.86f) continue;
                towns++;
                game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                for(int i=0;i<150;i++) { game.weather.Simulate(game,1f/60); yield return Frames(1); }
                var field=Empty();
                field.Colonies.Settle(site);
                for(int i=0;i<60;i++) { Quiet(field); Step(field,1f/30,false); yield return Frames(1); }
                if(field.Colonies.Count==0) { Debug.Log("LOOK a town without ground"); field.Dispose(); continue; }
                game.Dung.Clear();
                var t=field.Colonies[0];
                int tufts=0,places=0;
                for(int k=0;k<1500;k++)
                {
                    var hole=t.hole[k%t.holes];
                    double e=t.east+hole.x+(random.NextDouble()-.5)*16,n=t.north+hole.y+(random.NextDouble()-.5)*16;
                    int gx=(int)Math.Floor(e/FloraField.GrassSide),gz=(int)Math.Floor(n/FloraField.GrassSide);
                    places++;
                    if(plants.WildTuft((gx,gz,random.Next(FloraField.GrassRows*FloraField.GrassRows)),out _)) tufts++;
                }
                DungPat pat=default;
                int first=0;
                for(int i=0;i<3900;i++)
                {
                    Quiet(field);
                    Step(field,1f/15,false);
                    if(i%200==0) yield return Frames(1);
                    if(pat.id==0) foreach(var one in game.Dung) if(one.pellets) (pat,first)=(one,i/15);
                }
                float held=0,left=0;
                for(int b=0;b<t.burrows;b++) held+=t.gut[b];
                foreach(var one in game.Dung) left+=one.units*DungPat.Grams;
                Debug.Log(FormattableString.Invariant($"LOOK town {site.East:F0},{site.North:F0}: {t.pips} pips, {t.burrows} burrows, sedge in {100f*tufts/places:F0}% of places, first heap after {first} s, {game.Dung.Count} heaps of {left:F0} g after 260 s, {held:F0} g of roots not yet through"));
                if(pat.id==0) { field.Dispose(); continue; }
                CheckRoots(field.Colonies,t);
                // Wait for somebody to sit up beside it, then look from the sunny side.
                var home=new Vector2((float)(pat.east-t.east),(float)(pat.north-t.north));
                light=SolarSystem.Observe(game).Direction;
                Vector3 from=default,side=default;
                for(int i=0;i<40;i++) { Quiet(field); Step(field,0,true); yield return Frames(1); }
                int fewest=int.MaxValue;
                foreach(var one in game.Dung)
                for(int k=0;k<12;k++)
                {
                    // The side of the sun first, then whichever has no leaf before the heap.
                    float turn=(k+1)/2*(k%2==0?30:-30);
                    var way=Quaternion.Euler(0,turn,0)*new Vector3(light.x,0,light.z).normalized;
                    OceanWorld.TryFloor(one.east,one.north,out float ground);
                    var heap=Place(one.east,one.north,ground);
                    var eye=heap+way*.95f+Vector3.up*.80f;
                    int leaves=k/4;
                    for(int a=-3;a<=3;a++)
                    for(int b=-2;b<=3;b++)
                    {
                        var aim=heap+Vector3.Cross(Vector3.up,way)*(.16f*a)-way*(.16f*b)+Vector3.up*.03f-eye;
                        if(plants.Identify(new Ray(eye,aim),aim.magnitude,out _,out _,out _)) leaves+=a*a+b*b<3?20:3;
                    }
                    if(leaves<fewest) (fewest,pat,side)=(leaves,one,way);
                }
                Debug.Log($"LOOK leaves before the heap {fewest}, dry {pat.dry:F2}");
                // Dung is drawn for whoever stands near it, not for the camera alone.
                game.weather.GetType().GetProperty("GroundObserver").SetValue(game.weather,new Vector2(
                    (float)(pat.east-game.Latitude*OceanWorld.Radius),(float)(pat.north-game.SurfaceAngle*OceanWorld.Radius)));
                home=new Vector2((float)(pat.east-t.east),(float)(pat.north-t.north));
                for(int i=0,held_=0;i<9000 && held_<25;i++)
                {
                    Quiet(field);
                    Step(field,1f/30,true);
                    int who=-1;
                    for(int k=0;k<t.pips;k++) if(t.pip[k].sink<.45f && !t.pip[k].moves && (t.pip[k].at-home).sqrMagnitude<1.3f*1.3f) who=k;
                    held_=who<0?0:held_+1;
                    OceanWorld.TryFloor(pat.east,pat.north,out float y);
                    var at=Place(pat.east,pat.north,y);
                    game.eyes.transform.SetPositionAndRotation(from=at+side*.95f+Vector3.up*.80f,Quaternion.LookRotation(at-side*.22f+Vector3.up*.05f-from));
                    game.eyes.fieldOfView=48;
                    if(i<60 || i%20==0 || held_>0) yield return Frames(1);
                }
                Save("stonepip-pellets");
                CheckPat(pat);
                field.Dispose();
                yield break;
            }
            throw new InvalidOperationException("No town left pellets");
        }

        // One spot gives what its tufts can spare and no more, until they have grown it again.
        static void CheckRoots(ColonyField town,ColonyField.Town t)
        {
            double now=LifeClock.Now+2*LifeClock.RoundSeconds;
            for(int h=0;h<t.holes;h++)
            for(int k=0;k<8;k++)
            {
                double e=t.east+t.hole[h].x+4*Mathf.Sin(k),n=t.north+t.hole[h].y+4*Mathf.Cos(k);
                float all=town.PullRoots(e,n,1000,now);
                if(all<=0) continue;
                float again=town.PullRoots(e,n,1000,now),half=town.PullRoots(e,n,1000,now+.5*LifeClock.RoundSeconds);
                if(again>.01f || half<=0 || half>all+.01f) throw new InvalidOperationException($"Roots from nothing: {all} {again} {half}");
                Debug.Log(FormattableString.Invariant($"LOOK one spot spares {all:F1} g, then {again:F1}, {half:F1} half a round later"));
                return;
            }
            throw new InvalidOperationException("Nobody could have dug here");
        }

        // The three heaps on open ground: fresh, old and in rain, from standing height
        // and close, then under the glove and in the pack. Logs what they cost.
        [LookView("vesper-dung")]
        static IEnumerator VesperDung(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            game.Pack.Stow();
            game.enabled=false;
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            var plants=game.weather.GetComponent<FloraField>();
            var inv=Quaternion.Inverse(game.Rotation);
            var up=inv*Vector3.up;
            var sunny=Vector3.ProjectOnPlane(light,up).normalized;
            var walk=game.Rotation*game.transform.position;
            double east=game.Latitude*OceanWorld.Radius+walk.x,north=game.SurfaceAngle*OceanWorld.Radius+walk.z;
            Vector3 At(double e,double n,float high)
            {
                OceanWorld.TryFloor(e,n,out float y);
                return Place(e,n,y)+up*high;
            }
            // Short turf with the sun from the side and nothing before the lens.
            var way=(Quaternion.AngleAxis(65,up)*sunny).normalized;
            var flat=game.Rotation*way;
            double be=east,bn=north;
            int fewest=int.MaxValue;
            for(int k=0;k<260;k++)
            {
                double e=east+.8*Math.Sqrt(k)*Math.Cos(k*2.4),n=north+.8*Math.Sqrt(k)*Math.Sin(k*2.4);
                if(!OceanWorld.TryFloor(e,n,out float y) || y<1 || OceanWorld.OverlapsRock(e,n,1.5f)) continue;
                int leaves=0;
                var eye=At(e+flat.x*.75,n+flat.z*.75,.6f);
                for(int a=-3;a<=3;a++)
                {
                    var aim=At(e+.09*a*flat.z,n-.09*a*flat.x,.03f)-eye;
                    if(plants.Identify(new Ray(eye,aim.normalized),aim.magnitude,out _,out _,out _)) leaves+=4;
                }
                // Some sedge round about, or it could be anywhere.
                bool green=false;
                for(int a=0;a<8 && !green;a++) green=plants.AimSedge(e+.6*Math.Cos(a*.785),n+.6*Math.Sin(a*.785),out _,out _);
                if(!green) leaves+=3;
                if(leaves<fewest) (fewest,be,bn)=(leaves,e,n);
            }
            var clock=System.Diagnostics.Stopwatch.StartNew();
            DungForm.Ware((_,_,_)=>new Material(Shader.Find("Universal Render Pipeline/Lit")),out var used);
            foreach(var m in used) UnityEngine.Object.Destroy(m);
            Debug.Log(FormattableString.Invariant($"LOOK the good is cast in {clock.Elapsed.TotalMilliseconds:F0} ms at the start"));
            for(int i=0;i<2*DungForm.Shapes;i++) while(!DungForm.Heap(i/2,i%2==0)) yield return null;
            string text="";
            for(int i=0;i<DungForm.Shapes;i++)
            {
                var (near,far)=(DungForm.Heap(i,true),DungForm.Heap(i,false));
                text+=$" {(near.GetIndexCount(0)+near.GetIndexCount(1))/3}+{far.GetIndexCount(0)/3}";
            }
            Debug.Log(FormattableString.Invariant($"LOOK dung triangles near+far{text}, leaves {fewest}"));
            game.Dung.Clear();
            var spots=new (double e,double n)[3];
            for(int i=0;i<3;i++)
            {
                float a=i*.62f,b=i==0?0:i==1?.5f:-.42f;
                spots[i]=(be-flat.x*a+flat.z*b,bn-flat.z*a-flat.x*b);
                game.Dung.Add(new DungPat{id=360L*(i+3)+70*i+20,east=spots[i].e,north=spots[i].n,units=i==0?11:i==1?9:13});
            }
            var suit=Array.FindAll(game.GetComponentsInChildren<Renderer>(),r=>r.enabled);
            var home=(game.transform.position,game.eyes.transform.localPosition,game.eyes.transform.localRotation,game.eyes.fieldOfView);
            IEnumerator Take(string label,int which,float off,float high,float fov)
            {
                foreach(var part in suit) if(part) part.enabled=false;
                var (e,n)=spots[which];
                var eye=At(e+flat.x*off,n+flat.z*off,high);
                game.transform.position=eye-up*high;
                for(int i=0;i<40 || ShaderUtil.anythingCompiling;i++)
                {
                    game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(At(e,n,.03f)-eye,up));
                    game.eyes.fieldOfView=fov;
                    game.weather.Simulate(game,1f/60);
                    plants.Refresh(false);
                    game.Fauna.Tick(0);
                    yield return Frames(1);
                }
                Save("vesper-dung-"+label);
            }
            void Turn(float dry,float rain)
            {
                for(int i=0;i<3;i++)
                {
                    var pat=game.Dung[i];
                    (pat.dry,pat.rain)=(dry,rain);
                    game.Dung[i]=pat;
                }
            }
            yield return Take("fresh",0,1.5f,1.65f,50);
            yield return Take("fresh-close",0,.62f,.55f,34);
            clock.Restart();
            for(int i=0;i<200;i++) game.Fauna.PastureFloor(0,true);
            Debug.Log(FormattableString.Invariant($"LOOK three heaps take {clock.Elapsed.TotalMilliseconds/200:F3} ms to send"));
            yield return Frames(3);
            yield return Take("fresh-row",1,.62f,.55f,34);
            yield return Take("fresh-soft",2,.62f,.55f,34);
            Turn(1,0);
            yield return Take("old",0,1.5f,1.65f,50);
            yield return Take("old-close",0,.62f,.55f,34);
            game.weather.DebugPanel.Set(game,WeatherPreset.Rain);
            for(int i=0;i<240;i++) { game.weather.Simulate(game,1f/30); if(i%8==0) yield return Frames(1); }
            Turn(.3f,.5f);
            yield return Take("rain",0,1.5f,1.65f,50);
            yield return Take("rain-close",0,.62f,.55f,34);
            Debug.Log(FormattableString.Invariant($"LOOK rain {game.weather.LocalAir.Rain:F2}"));
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            foreach(var part in suit) if(part) part.enabled=true;
            (_,game.eyes.transform.localPosition,game.eyes.transform.localRotation,game.eyes.fieldOfView)=home;
            Turn(.2f,0);
            // He picks the first one up himself. The last picture before it goes stays.
            game.enabled=true;
            float yaw=Mathf.Atan2(-way.x,-way.z)*Mathf.Rad2Deg;
            Place(At(spots[0].e+flat.x*.8f,spots[0].n+flat.z*.8f,0),yaw);
            for(int i=0;i<90;i++) { Face(yaw,62); yield return Frames(1); }
            Press(Key.E); yield return Frames(1); Press();
            for(int i=0;i<60 && game.Dung.Count==3;i++) { Save("vesper-dung-hand"); yield return Frames(1); }
            if(game.Dung.Count!=2 || game.Pack.Store.Holds(Inventory.Tool.Dung)!=11) throw new InvalidOperationException("E did not pick the dung up: "+game.Prompt);
            yield return Frames(30);
            game.GetComponent<Instruments>().enabled=true;
            Press(Key.Tab); yield return Frames(3); Press();
            yield return Frames(60);
            Save("vesper-dung-pack");
            Press(Key.Tab); yield return Frames(3); Press();
        }

        static void CheckPat(DungPat pat)
        {
            for(int g=0;g<=5000;g++)
                if(DungPat.Portion(g)*DungPat.Grams*8>g) throw new InvalidOperationException("Excess dung");
            var saved=JsonUtility.ToJson(new JourneyRecord{Dung=game.Dung.ToArray()});
            game.RestoreDung(JsonUtility.FromJson<JourneyRecord>("{}").Dung);
            if(game.Dung.Count!=0) throw new InvalidOperationException("Old journey gained dung");
            game.RestoreDung(JsonUtility.FromJson<JourneyRecord>(saved).Dung);
            int i=game.PatIndex(pat.id);
            if(i<0 || game.Dung[i].units!=pat.units) throw new InvalidOperationException("Lost pat on reload");
            var first=new ItemStore(ItemStore.Pack){Open=0};
            var second=new ItemStore(ItemStore.Pack);
            if(game.TakePat(pat.id,first)) throw new InvalidOperationException("Lost pat to a full pack");
            first.Open=uint.MaxValue;
            if(!game.TakePat(pat.id,first) || game.TakePat(pat.id,second) || !second.Empty ||
               Mathf.Abs(first.Kg-pat.units*DungPat.Grams*.001f)>.0001f) throw new InvalidOperationException("Pat claimed twice or wrong weight");
            if(pat.Weather(180,1,0) || pat.dry!=1 || !pat.Weather(300,0,1)) throw new InvalidOperationException("Weather failed");
            Debug.Log($"LOOK wild bed {pat.units*DungPat.Grams} g, mass bound, save, contested pickup and weather passed");
        }
    }
}
