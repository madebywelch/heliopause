using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Heliopause
{
    // The Pocketbill brings a nut, buries it, pats the soil down and leaves.
    // Frames for a clip of 30 a second, and four stills.
    public static partial class LookViews
    {
        // Warm open ground with trees beside it, where a Keepnut would find sun.
        static bool WoodEdge(double x,double z)
        {
            if(!Bare(x,z,out float y) || y<4) return false;
            var h=Habitat.Sample(x,z,y,Vector3.up);
            if(h.Abundance(0)>.15f || h.Grass>.45f || h.Soil<.4f || h.Rock>.4f || Grade(x,z)>3) return false;
            if(WorldClimate.DayAt(0,x/OceanWorld.Radius,z/OceanWorld.Radius,y,BinarySystem.Time).Low<4) return false;
            int trees=0;
            for(int k=0;k<8;k++)
            {
                double e=x+20*Mathf.Cos(k*Mathf.PI/4),n=z+20*Mathf.Sin(k*Mathf.PI/4);
                if(Bare(e,n,out float at) && Habitat.Sample(e,n,at,Vector3.up).Abundance(0)>.3f) trees++;
            }
            return trees>=3;
        }

        static void Grab(Texture2D into)
        {
            var source=GameViewTarget();
            source.filterMode=FilterMode.Bilinear;
            var small=RenderTexture.GetTemporary(into.width,into.height,0,RenderTextureFormat.ARGB32);
            var prior=RenderTexture.active;
            if(SystemInfo.graphicsUVStartsAtTop) Graphics.Blit(source,small,new Vector2(1,-1),Vector2.up);
            else Graphics.Blit(source,small);
            RenderTexture.active=small;
            into.ReadPixels(new Rect(0,0,into.width,into.height),0,0);
            RenderTexture.active=prior;
            RenderTexture.ReleaseTemporary(small);
        }

        [LookView("pocketbill")]
        static IEnumerator Pocketbill(Vector3 spot,Vector3 light) => PocketbillScene(false);

        [LookView("pocketbill-stone")]
        static IEnumerator PocketbillStone(Vector3 spot,Vector3 light) => PocketbillScene(true);

        static IEnumerator PocketbillScene(bool feeding)
        {
            deadline+=600;
            Helmet(false);
            double x=0,z=0;
            yield return Settle(9,WoodEdge,12,2,(e,n)=>(x,z)=(e,n));
            var plants=game.weather.GetComponent<FloraField>();
            var sun=SolarSystem.Observe(game).Direction;
            var side=Vector3.ProjectOnPlane(sun,Vector3.up).normalized;
            var front=Quaternion.Euler(0,58,0)*side;
            // The floor so many metres ahead of a spot.
            Vector3 On(double e,double n,float ahead)
            {
                var way=game.Rotation*front*ahead;
                return Place(e+way.x,n+way.z,OceanWorld.TryFloor(e+way.x,n+way.z,out float y)?y:OceanWorld.IntactHeight(e+way.x,n+way.z));
            }
            Vector3 Eye(Vector3 at) => at+Quaternion.Euler(0,-8,0)*side*.80f+Vector3.up*.17f;
            game.eyes.transform.position=On(x,z,0)+Vector3.up;
            for(int i=0;i<90;i++) { game.weather.Simulate(game,1f/60); plants.Refresh(false); yield return Frames(1); }
            plants.Refresh(true);
            // The brightest spot near by that no blade hides from the camera.
            var (midEast,midNorth,best,tried)=(x,z,-1f,0);
            var patch=new Texture2D(96,54,TextureFormat.RGB24,false);
            var random=new System.Random(4);
            game.eyes.fieldOfView=26;
            for(int trial=0;trial<4000 && tried<30;trial++)
            {
                double e=midEast+(random.NextDouble()-.5)*24,n=midNorth+(random.NextDouble()-.5)*24;
                if(!Bare(e,n,out _) || Grade(e,n)>4 || OceanWorld.OverlapsRock(e,n,.8f)) continue;
                var eye=Eye(On(e,n,0));
                bool open=true;
                for(int k=-3;k<=1 && open;k++)
                {
                    var to=On(e,n,k*.17f)+Vector3.up*.05f-eye;
                    open=!plants.Identify(new Ray(eye,to.normalized),to.magnitude,out _,out _,out _);
                }
                if(!open) continue;
                tried++;
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(On(e,n,0)+Vector3.up*.03f-eye));
                for(int i=0;i<4;i++) { game.weather.Simulate(game,1f/4000); yield return Frames(1); }
                Grab(patch);
                float middle=0,all=0;
                for(int px=0;px<96;px++)
                for(int py=0;py<54;py++)
                {
                    float l=patch.GetPixel(px,py).grayscale;
                    all+=l/(96*54);
                    if(px is >=24 and <72 && py is >=8 and <28) middle+=l/(48*20);
                }
                float score=middle/(all+.05f);
                if(score>best) (x,z,best)=(e,n,score);
            }
            UnityEngine.Object.Destroy(patch);
            if(best<0) throw new System.InvalidOperationException("Grass everywhere");
            var at=On(x,z,0);
            Debug.Log($"LOOK pocketbill at {x:F2},{z:F2} light {best:F2} of {tried} spots, sun {sun}");
            float size=FaunaModels.Build(FaunaKinds.Pocketbill).Size;
            var a=new FaunaContact {Species=FaunaKinds.Pocketbill,Id=3,Scale=size,FullScale=size,Forward=front,
                Travel=Vector2.up,Normal=Vector3.up,Up=Vector3.up,Maturity=1,Vitality=1,Nut=true};
            const float beat=PocketbillMotion.Period, pace=PocketbillMotion.Pace;
            // When each part begins: arrive, look, dig, pat, look up, duck, flee.
            const float look=4*beat, dig=look+.8f, pat=dig+2.27f, wary=pat+1.6f, duck=wary+.9f, flee=duck+.8f, end=flee+1.1f*beat;
            const float step=1f/30;
            var models=new FaunaModels();
            if(feeding)
            {
                // Replay a funded patch at the same saved clock, including a late guest.
                int year=(int)LifeClock.Year(0,LifeClock.Now);
                var sites=Enumerable.Range(0,64).Select(i=>((int)System.Math.Floor(x/32),(int)System.Math.Floor(z/32),i)).ToArray();
                var roots=sites.Where(s=>s.Item3%8 is 2 or 5 && s.Item3/8 is 1 or 3 or 5 or 7).ToArray();
                var crop=PocketbillFood.Reserve(year,roots,sites,t=>true);
                var guest=PocketbillFood.Reserve(year,roots.Reverse(),sites.Reverse(),t=>true);
                var stores=crop.buried.ToArray();
                var source=crop.eaten[0].source;
                double now=crop.eaten[3].when+PocketbillFood.Split;
                if(stores.Length==0 || FeedingStone.Husks(crop,source,crop.eaten[0].when+PocketbillFood.Split-.01)!=0 ||
                    FeedingStone.Husks(crop,source,crop.eaten[2].when+PocketbillFood.Split)!=3 || FeedingStone.Husks(crop,source,now)!=4 ||
                    FeedingStone.Husks(crop,source,crop.eaten.Last().when+61)!=0 ||
                    FeedingStone.Husks(guest,source,now)!=4 || FeedingStone.Husks(crop,source,now)!=4 ||
                    FeedingStone.Husks(crop,roots[1],now)!=0 || !stores.SequenceEqual(crop.buried) || !stores.SequenceEqual(guest.buried))
                    throw new System.Exception("Feeding stone replay or winter stores");
                Debug.Log($"LOOK four split husks, {stores.Length} caches unchanged on replay and guest");
                using var stone=new FeedingStone(game.weather.Rock);
                var turn=Quaternion.LookRotation(-side);
                var target=at+Vector3.up*.075f;
                var eye=target+side*.63f+Vector3.up*.34f;
                game.eyes.fieldOfView=23;
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
                a.Position=at+turn*new Vector3(.013f,FeedingStone.Top,.081f);
                a.Forward=Quaternion.Euler(0,48,0)*side;
                a.Nut=false;
                models.Look(game.eyes);
                for(int i=0;i<60;i++)
                {
                    stone.Draw(Matrix4x4.TRS(at,turn,Vector3.one),crop,source,now);
                    models.Draw(in a,true,20+i*step);
                    models.Flush();
                    yield return Frames(1);
                }
                Save("pocketbill-stone");
                models.Dispose();
                game.enabled=true;
                yield break;
            }
            var image=new Texture2D(1280,720,TextureFormat.RGB24,false);
            float walked=-pace*look;
            // Motion JPEG: ffmpeg -f mjpeg -framerate 30 -i pocketbill-film.txt. A picture run brings back only png, txt and wav.
            using var film=File.Create(Path.Combine(Folder,"pocketbill-film.txt"));
            for(int i=-60;i*step<end;i++)
            {
                float t=Mathf.Max(0,i*step);
                (a.Speed,a.Act,a.ActAge,a.Vigilance,a.Alarm)=(0,FaunaAct.Free,0,0,0);
                if(t<look) { a.Speed=pace; a.Phase=2*Mathf.PI*t/beat; }
                else if(t<dig) { }
                else if(t<pat) { a.Act=FaunaAct.Dig; a.ActAge=t-dig; a.Nut=t<dig+1.6f; }
                else if(t<wary) { a.Act=FaunaAct.Tamp; a.ActAge=t-pat; }
                else if(t<duck) a.Vigilance=1;
                else if(t<flee) a.Act=FaunaAct.Freeze;
                else { a.Speed=.8f; a.Alarm=1; a.Phase=2*Mathf.PI*(t-flee)/beat; }
                float along=t<look?walked+pace*t:t<flee?0:.8f*(t-flee);
                a.Position=On(x,z,along);
                var target=at+Vector3.up*.045f+front*(.6f*Mathf.Clamp(along,-.45f,.2f)+.02f);
                var eye=Eye(at);
                game.eyes.fieldOfView=26;
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
                game.weather.Simulate(game,step);
                models.Look(game.eyes);
                models.Draw(in a,true,20+i*step);
                models.Flush();
                yield return Frames(1);
                if(i<0) continue;
                Grab(image);
                var frame=image.EncodeToJPG(93);
                film.Write(frame,0,frame.Length);
            }
            // Portraits, closer: with its nut, in flight, digging as in the sketch, ducked.
            foreach(string pose in new[]{"nut","hop","dig","duck"})
            {
                (a.Speed,a.Act,a.ActAge,a.Alarm,a.Nut)=(0,FaunaAct.Free,0,0,pose is "nut" or "dig");
                if(pose=="hop") { a.Speed=pace; a.Phase=Mathf.PI*.8f; }
                if(pose=="dig") { a.Act=FaunaAct.Dig; a.ActAge=.5f/2.2f; }
                if(pose=="duck") a.Act=FaunaAct.Freeze;
                a.Position=at;
                var target=at+Vector3.up*(pose=="hop"?.062f:.045f)+front*.012f;
                var eye=target+Quaternion.Euler(0,-4,0)*side*.52f+Vector3.up*.06f;
                game.eyes.fieldOfView=24;
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
                models.Look(game.eyes);
                for(int i=0;i<40;i++)
                {
                    models.Draw(in a,true,40+i*step);
                    models.Flush();
                    yield return Frames(1);
                }
                Save("pocketbill-"+pose);
            }
            UnityEngine.Object.Destroy(image);
            models.Dispose();
            game.enabled=true;
        }
    }
}
