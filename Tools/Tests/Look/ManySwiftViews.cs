using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using UnityEngine;
using Debug=UnityEngine.Debug;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("swift-lamps")]
        static IEnumerator SwiftLamps(Vector3 spot,Vector3 light)
        {
            if(game.Hull!=ShipType.Swift || game.Crew.Active) throw new InvalidOperationException("Use a solo Swift");
            Helmet(false);
            yield return Berth(0);
            game.enabled=false;
            var home=game.transform.position;
            var suit=Array.FindAll(game.GetComponentsInChildren<Renderer>(),r=>r.enabled);
            foreach(var part in suit) part.enabled=false;
            using var left=new CrewShip(game);
            using var right=new CrewShip(game);
            var eye=Vector3.up*65;
            var ahead=Vector3.ProjectOnPlane(RenderSettings.sun.transform.forward,Vector3.up).normalized;
            var side=Vector3.Cross(Vector3.up,ahead);
            game.transform.position=eye;
            foreach(bool stern in new[]{false,true})
            {
                var center=eye+ahead*(stern ? 35 : 12)+Vector3.up*(stern ? -3 : .5f);
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(center-eye));
                game.eyes.fieldOfView=stern ? 40 : 68;
                var turn=Quaternion.LookRotation(stern ? ahead : -ahead);
                void Fly(CrewShip ship,int peer,float offset,bool lights)
                {
                    var frame=new CrewFrame { Lights=lights,Power=1,Rotation=turn };
                    ship.Show(center+side*offset,turn,false,0,0,Time.deltaTime,lights);
                    ship.Aft(peer,frame,default,Time.deltaTime,null);
                }
                for(int i=0;i<60 || UnityEditor.ShaderUtil.anythingCompiling;i++)
                {
                    Fly(left,1,-5.6f,!stern);
                    Fly(right,2,5.6f,stern);
                    game.Hulls?.Draw(game.eyes);
                    yield return Frames(1);
                }
                Debug.Log($"LOOK swift-lamps stern={stern} shared={game.Hulls?.Count}");
                Save(stern ? "swift-lamps-stern" : "swift-lamps-head");
            }
            game.transform.position=home;
            foreach(var part in suit) if(part) part.enabled=true;
            game.enabled=true;
        }

        // What another player's Swift costs at four distances and what forty cost side by side, each
        // drawn alone as before and then together. Counts and shares only, the machine is shared.
        // HELIOPAUSE_SHIP=Swift HELIOPAUSE_LOOK_VIEWS=many-swifts bash Tools/Tests/Look/render.sh . "$OUT"
        [LookView("many-swifts")]
        static IEnumerator ManySwifts(Vector3 spot,Vector3 light)
        {
            if(game.Hull!=ShipType.Swift || game.Crew.Active) throw new InvalidOperationException("Use a solo Swift");
            var type=ShipType.Swift;
            var gear=type.Gear;
            Helmet(false);
            BinarySystem.Reset(0);

            // Forty level berths a wing apart, seen along the light. Own ship stands at the origin.
            var berths=new List<(Vector3 at,Quaternion turn)>();
            Vector3 ahead=default,right=default;
            bool Square()
            {
                berths.Clear();
                var site=LandingSite.Current;
                ahead=RenderSettings.sun.transform.forward;
                ahead.y=0;
                ahead.Normalize();
                right=new Vector3(ahead.z,0,-ahead.x);
                var back=Quaternion.Inverse(game.Rotation);
                var found=new List<(float far,Vector3 at,Quaternion turn)>();
                for(int z=0;z<11;z++) for(int x=-5;x<=5;x++)
                {
                    var p=ahead*(30+14*z)+right*(13*x);
                    double e=site.East+p.x,n=site.North+p.z;
                    if(!OceanWorld.TryLand(site.World,e,n,out float deck,out var normal) || normal.y<.985f) continue;
                    if(deck+LandingGear.Feet[0].y<1 || OceanWorld.OverlapsRock(e,n,7)) continue;
                    if(!CrewCoordinates.Relative(game.Berth,new Place(site.World,e,n,deck+LandingGear.Feet[0].y-gear.Feet[0].y),out var at,out var basis)) continue;
                    found.Add(((at-ahead*75).sqrMagnitude,at,basis*Quaternion.FromToRotation(Vector3.up,normal)*Quaternion.LookRotation(-ahead+.55f*right)));
                }
                foreach(var b in found.OrderBy(b=>b.far).Take(40)) berths.Add((b.at,b.turn));
                return berths.Count==40;
            }
            bool level=false;
            for(uint seed=1;seed<=40 && !level;seed++)
            {
                game.Local.Park(LandingSite.Find(seed));
                game.StopTurn(LandingSite.Current.Pose);
                yield return Frames(3);
                level=Square();
                if(level) Debug.Log($"LOOK many-swifts seed {seed}");
            }
            if(!level) throw new InvalidOperationException("No square for forty");
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            yield return Frames(150);
            Square();
            game.enabled=false;
            // The suit would stand before the ships.
            var suit=Array.FindAll(game.GetComponentsInChildren<Renderer>(),r=>r.enabled);
            foreach(var part in suit) part.enabled=false;
            var camera=game.eyes;
            var home=game.transform.position;
            void Look(Vector3 from,Vector3 to,float fov)
            {
                game.transform.position=from;
                camera.transform.SetPositionAndRotation(from,Quaternion.LookRotation(to-from));
                camera.fieldOfView=fov;
            }

            var whole=new CrewDamage.Snapshot { Revision=1,Strikes=Array.Empty<HullDamage.StrikeRecord>(),Frames=Array.Empty<HullDamage.FrameRecord>() };
            var limping=new CrewDamage.Snapshot { Revision=1,LostGear=1,Strikes=whole.Strikes,Frames=whole.Frames };
            var rootOf=typeof(CrewShip).GetField("root",BindingFlags.NonPublic|BindingFlags.Instance);
            var ships=new List<(CrewShip ship,Vector3 at,Quaternion turn,CrewDamage.Snapshot state)>();
            Throng crowd=null;
            double spent=0;
            int ticks=0;
            IEnumerator Go(int frames)
            {
                for(int f=0;f<frames;f++)
                {
                    var clock=Stopwatch.StartNew();
                    for(int k=0;k<ships.Count;k++)
                    {
                        var s=ships[k];
                        if(crowd!=null) s.ship.Simplify(crowd,k,s.at,s.turn,type,true);
                        s.ship.Stand(s.at,s.turn,s.state);
                    }
                    if(crowd!=null) crowd.Draw(camera,Time.deltaTime);
                    else game.Hulls?.Draw(camera);
                    spent+=clock.Elapsed.TotalMilliseconds;
                    ticks++;
                    yield return Frames(1);
                }
            }
            IEnumerator Settle()
            {
                yield return Go(50);
                while(UnityEditor.ShaderUtil.anythingCompiling) yield return Go(1);
                yield return Go(10);
            }
            void Away()
            {
                foreach(var s in ships) s.ship.Dispose();
                ships.Clear();
            }
            // Medians of the whole picture: draws, passes set, shadow casters, thousand triangles, own work.
            var seen=new double[5];
            IEnumerator Count()
            {
                var rows=new List<double>[4];
                for(int i=0;i<4;i++) rows[i]=new();
                spent=ticks=0;
                for(int i=0;i<15;i++)
                {
                    yield return Go(1);
                    rows[0].Add(UnityEditor.UnityStats.drawCalls);
                    rows[1].Add(UnityEditor.UnityStats.setPassCalls);
                    rows[2].Add(UnityEditor.UnityStats.shadowCasters);
                    rows[3].Add(UnityEditor.UnityStats.triangles/1000.0);
                }
                for(int i=0;i<4;i++) { rows[i].Sort(); seen[i]=rows[i][7]; }
                seen[4]=spent/ticks;
            }
            string Parts()
            {
                int objects=0,drawn=0,slots=0,casts=0,lights=0,scripts=0,solids=0;
                var paints=new HashSet<Material>();
                foreach(var s in ships)
                {
                    var root=(Transform)rootOf.GetValue(s.ship);
                    objects+=root.GetComponentsInChildren<Transform>(true).Length;
                    lights+=root.GetComponentsInChildren<Light>(true).Length;
                    scripts+=root.GetComponentsInChildren<MonoBehaviour>(true).Length;
                    solids+=root.GetComponentsInChildren<Collider>(true).Length;
                    foreach(var r in root.GetComponentsInChildren<Renderer>())
                    {
                        if(!r.enabled || r.forceRenderingOff) continue;
                        drawn++;
                        slots+=r.sharedMaterials.Length;
                        paints.UnionWith(r.sharedMaterials);
                        if(r.shadowCastingMode!=UnityEngine.Rendering.ShadowCastingMode.Off) casts++;
                    }
                }
                return $"objects={objects} renderers={drawn} slots={slots} materials={paints.Count} casters={casts} lights={lights} scripts={scripts} colliders={solids}";
            }

            // Mean colour of the middle of a saved picture, where the ship stands.
            Vector3 Tone(string label)
            {
                var image=new Texture2D(2,2);
                image.LoadImage(System.IO.File.ReadAllBytes(System.IO.Path.Combine(Folder,label+".png")));
                int side=image.height/20;
                var sum=Vector3.zero;
                foreach(var c in image.GetPixels((image.width-side)/2,(image.height-side)/2,side,side)) sum+=new Vector3(c.r,c.g,c.b);
                UnityEngine.Object.Destroy(image);
                return sum/(side*side);
            }
            var ranges=new[]{ 20,60,150,400 };
            // In open air, so that nothing of the land comes and goes between two pictures.
            var eye=Vector3.up*45;
            var turned=Quaternion.LookRotation(-ahead+.7f*right);
            var above=berths.Aggregate(Vector3.zero,(sum,b)=>sum+b.at)/berths.Count;
            var post=above-ahead*62+Vector3.up*15;
            foreach(bool alone in new[]{ true,false })
            {
                string way=alone ? "old" : "new";
                game.Hulls?.Dispose();
                game.LoneHulls=alone;
                if(alone)
                {
                    crowd=Throng.Create(game) ?? throw new InvalidOperationException("No crowd");
                    for(int i=0;i<4000 && !crowd.Ready(Throng.Vessel(type));i++) { crowd.Learn(game); yield return Go(1); }
                    if(!crowd.Ready(Throng.Vessel(type))) throw new InvalidOperationException("The crowd never learnt the Swift");
                }
                foreach(int range in ranges)
                {
                    var at=eye+ahead*range;
                    Look(eye,at,60);
                    yield return Settle();
                    yield return Count();
                    var empty=(double[])seen.Clone();
                    ships.Add((new CrewShip(game),at-Vector3.up*.6f,turned,whole));
                    yield return Settle();
                    yield return Count();
                    Debug.Log(FormattableString.Invariant($"LOOK many-swifts {way} {range} m: draws {seen[0]-empty[0]:F0} setpass {seen[1]-empty[1]:F0} casters {seen[2]-empty[2]:F0} ktris {seen[3]-empty[3]:F1} {Parts()} shared={game.Hulls?.Count??0}/{game.Hulls?.Submitted??0}"));
                    Save($"many-swifts-{range}-{way}");
                    // Beyond 125 m the old way was plain white.
                    if(!alone && range<125)
                    {
                        Vector3 before=Tone($"many-swifts-{range}-old"),now=Tone($"many-swifts-{range}-new");
                        Debug.Log($"LOOK many-swifts tone {range} m: {before:F3} {now:F3}");
                        if((before-now).magnitude>.1f) throw new InvalidOperationException($"Other colours at {range} m: {before:F3} {now:F3}");
                    }
                    Away();
                }
                Look(post,above,60);
                yield return Settle();
                yield return Count();
                var bare=(double[])seen.Clone();
                foreach(var (at,turn) in berths) ships.Add((new CrewShip(game),at,turn,whole));
                yield return Settle();
                yield return Go(60);
                yield return Count();
                Debug.Log(FormattableString.Invariant($"LOOK many-swifts {way} forty: draws {seen[0]-bare[0]:F0} setpass {seen[1]-bare[1]:F0} casters {seen[2]-bare[2]:F0} ktris {seen[3]-bare[3]:F1} placing {seen[4]-bare[4]:F3} ms {Parts()} shared={game.Hulls?.Count??0}/{game.Hulls?.Submitted??0} picture without {bare[0]:F0}"));
                Save($"many-swifts-forty-{way}");
                Away();
                crowd?.Dispose();
                crowd=null;
            }

            // A leg that sheared off is missing from afar too.
            Look(eye,eye+ahead*30,40);
            ships.Add((new CrewShip(game),eye+ahead*30-right*6,turned,whole));
            ships.Add((new CrewShip(game),eye+ahead*30+right*6,turned,limping));
            yield return Settle();
            Save("many-swifts-leg");
            Away();
            // Somebody walks up to one and leaves again.
            ships.Add((new CrewShip(game),eye+ahead*90,turned,whole));
            string Walked(float range) => $"LOOK many-swifts walk {range} m: {Parts()} shared={game.Hulls.Count}";
            foreach(float range in new[]{ 90f,30,9,30,160 })
            {
                Look(eye+ahead*(90-range),eye+ahead*90,60);
                yield return Go(60);
                Debug.Log(Walked(range));
                int drawn=((Transform)rootOf.GetValue(ships[0].ship)).GetComponentsInChildren<MeshRenderer>().Count(r=>r.enabled);
                if((range==9)!=(game.Hulls.Count==0) || range==9 && drawn<100) throw new InvalidOperationException($"Wrong hull at {range} m");
                if(range==9) Save("many-swifts-close");
            }
            Away();
            game.transform.position=home;
            foreach(var part in suit) if(part) part.enabled=true;
            game.enabled=true;
        }
    }
}
