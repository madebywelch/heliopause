using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Heliopause
{
    // The undercut bank of a stream nearest to a start, without its ledges and with
    // them, from five metres and from across the water.
    public static partial class LookViews
    {
        static bool IsLedge(Crag crag) => CragShapes.Forms[crag.form].Kind==CragShapes.Kind.Ledge;

        // Rivers lie kilometres apart. Look for standing water first, lay rocks only there.
        static bool NearestLedge(string label,double east,double north,out Crag best,out double away,bool lowland=false)
        {
            best=default;
            away=double.PositiveInfinity;
            const int step=CragRule.Side/2, reach=12000/step;
            var wet=new Dictionary<(int x,int z),double>();
            for(int j=-reach;j<=reach;j++) for(int i=-reach;i<=reach;i++)
            {
                double e=east+i*step,n=north+j*step,far=Math.Sqrt((double)i*i+j*j)*step;
                if(far>12000 || ReliefMap.Sample(e,n,0).standing<=0) continue;
                var key=((int)Math.Floor(e/CragRule.Side),(int)Math.Floor(n/CragRule.Side));
                if(!wet.TryGetValue(key,out double old) || far<old) wet[key]=far;
            }
            var found=new List<Crag>();
            int tried=0,ledges=0;
            foreach(var (key,far) in wet.OrderBy(w=>w.Value).Select(w=>(w.Key,w.Value)).Take(600))
            {
                if(far-2*CragRule.Side>away) break;
                tried++;
                found.Clear();
                CragRule.Lay(key.x,key.z,found);
                foreach(var crag in found)
                {
                    if(!IsLedge(crag) || (lowland && (crag.ground<1.5f || crag.ground>36))) continue;
                    ledges++;
                    double gap=Math.Sqrt(Math.Pow(crag.east-east,2)+Math.Pow(crag.north-north,2));
                    if(gap<away) (best,away)=(crag,gap);
                }
            }
            Debug.Log($"LOOK bank {label} squares with a river {wet.Count}, nearest {(wet.Count==0 ? -1 : wet.Values.Min()):F0} m, {tried} laid, {ledges} ledges");
            return ledges>0;
        }

        static void TakeLedges()
        {
            foreach(var square in (Array)typeof(CragField).GetField("squares",Instance).GetValue(Crags))
                ((List<Crag>)square.GetType().GetField("crags",Instance).GetValue(square))?.RemoveAll(IsLedge);
        }

        [LookView("stream-bank")]
        static IEnumerator StreamBank(Vector3 spot,Vector3 light) => ShowStreamBank();

        [LookView("vesper-moss")]
        static IEnumerator VesperMoss(Vector3 spot,Vector3 light) => ShowStreamBank(lace:true);

        [LookView("trailing-coins")]
        static IEnumerator TrailingCoins(Vector3 spot,Vector3 light) => ShowStreamBank(coins:true);

        [LookView("lowland-river")]
        static IEnumerator LowlandRiver(Vector3 spot,Vector3 light) => ShowStreamBank(lowland:true);

        [LookView("river-glints")]
        static IEnumerator RiverGlints(Vector3 spot,Vector3 light) => ShowStreamBank(glints:true);

        static IEnumerator ShowStreamBank(bool lace=false,bool coins=false,bool lowland=false,bool glints=false)
        {
            deadline+=1800;
            const string flag="HELIOPAUSE_VARIED_LANDINGS";
            string previous=Environment.GetEnvironmentVariable(flag);
            Helmet(false);
            HideShip(true);
            game.enabled=false;
            try
            {
                Environment.SetEnvironmentVariable(flag,"1");
                CragRule.Trial=null;
                game.SelectTerrain(LandingSite.PreviewTerrain);
                int shown=0;
                // The last one is a river that earlier pictures know, whatever the starts say.
                for(uint seed=1;seed<=9 && shown<2;seed++)
                {
                    if(seed<9) Call(game,"MoveSite",seed);
                    var site=LandingSite.Current;
                    var (e,n)=seed<9 ? (site.East,site.North) : (-99562.75,-110741.5);
                    if(!NearestLedge(seed<9 ? $"start {seed}" : "known river",e,n,out var ledge,out double away,lowland)) continue;
                    shown++;
                    yield return CragStand(ledge.east,ledge.north);
                    var ledges=Crags.All().Where(IsLedge).ToList();
                    if(ledges.Count==0) throw new InvalidOperationException("No river ledges streamed without a rock trial");
                    Debug.Log($"LOOK bank start {seed} nearest ledge {away:F0} m at {ledge.east:F1},{ledge.north:F1}, {ledges.Count} within reach, water {ledge.ground:F2}");
                    var front=(Vector3)Unity.Mathematics.math.rotate(ledge.turn,new Unity.Mathematics.float3(0,0,1));
                    front.y=0;
                    front.Normalize();
                    var along=new Vector3(front.z,0,-front.x);
                    var up=Quaternion.Inverse(game.Rotation)*Vector3.up;
                    IEnumerator Look(string label,float far,float aside,float rise,float aim)
                    {
                        var at=front*far+along*aside;
                        yield return Still($"bank-{seed}-{label}",Place(ledge.east+at.x,ledge.north+at.z,ledge.ground+rise),
                            Place(ledge.east+front.x*aim,ledge.north+front.z*aim,ledge.ground+.4f),up,62);
                        Debug.Log($"LOOK bank {label} rocks {string.Join(" ",Crags.Drawn)} triangles {Crags.Triangles}");
                    }
                    if(lowland)
                    {
                        yield return Look("lowland-river",5,3,1.6f,1);
                        yield break;
                    }
                    if(glints)
                    {
                        if(shown<2) continue;
                        Shader.SetGlobalFloat("_HideRiverGlints",1);
                        yield return Look("before-glints",13,8,2.4f,0);
                        Shader.SetGlobalFloat("_HideRiverGlints",0);
                        yield return Look("after-glints",13,8,2.4f,0);
                        yield break;
                    }
                    if(coins)
                    {
                        try
                        {
                            Crags.Coins.Shown=false;
                            yield return Look("before-coins",5,1.6f,1.6f,1);
                            Crags.Coins.Shown=true;
                            yield return Look("after-coins",5,1.6f,1.6f,1);
                        }
                        finally { Crags.Coins.Shown=true; }
                        yield break;
                    }
                    if(lace)
                    {
                        var eye=Place(ledge.east+front.x*2.8f+along.x,ledge.north+front.z*2.8f+along.z,ledge.ground+2.15f);
                        var aim=Place(ledge.east+front.x*.55f,ledge.north+front.z*.55f,ledge.ground+.95f);
                        Shader.SetGlobalFloat("_HideMossLace",1);
                        yield return Still("vesper-moss-before",eye,aim,up,52);
                        Shader.SetGlobalFloat("_HideMossLace",0);
                        yield return Still("vesper-moss-after",eye,aim,up,52);
                        yield break;
                    }
                    yield return Look("after",5,3,1.6f,1);
                    yield return Look("after-along",2.5f,-9,1.7f,1);
                    yield return Look("after-wide",13,8,2.4f,0);
                    TakeLedges();
                    game.weather.GetComponent<FloraField>().Refresh(true);
                    yield return Frames(10);
                    yield return Look("before",5,3,1.6f,1);
                    yield return Look("before-wide",13,8,2.4f,0);
                }
                if(glints) throw new InvalidOperationException("No second river bank for sunlight");
                if(shown==0) throw new InvalidOperationException("No stream bank near any start");
            }
            finally
            {
                if(glints) Shader.SetGlobalFloat("_HideRiverGlints",0);
                if(lace) Shader.SetGlobalFloat("_HideMossLace",0);
                Environment.SetEnvironmentVariable(flag,previous);
                HideShip(false);
                game.enabled=true;
            }
        }
    }
}
