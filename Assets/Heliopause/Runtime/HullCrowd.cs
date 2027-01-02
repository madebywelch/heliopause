using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace Heliopause
{
    public sealed partial class Expedition
    {
        // Other players' Swifts from afar. Null until the first is needed.
        internal HullCrowd Hulls { get; set; }
        // Without it every hull draws all its levels by itself, as other classes do.
        internal bool LoneHulls { get; set; }
    }

    // The whole levels of other players' hulls. Each level is one mesh with a number at
    // every corner for its finish and its body, so any number of hulls at that level is
    // one draw for the hull, one for the glass and one for the shadows. Doors, steps,
    // engines and legs stand as their own rig has them.
    internal sealed class HullCrowd : IDisposable
    {
        const int ShipRows=3, Bodies=24, Finishes=24, Row=7; // as in HullCrowd.hlsl and HullCrowd.shader
        // As GroupDetail chooses, so that both change at the same place.
        const float Pixel=.9f, Linger=1.12f;
        // Metres before the full parts are needed at which a ship begins to hang them.
        internal const float Ahead=25;

        sealed class Level
        {
            internal Mesh Mesh;
            internal float Slack;
            internal readonly List<int> Seen=new(), Cast=new();
            internal Bounds SeenIn, CastIn;
        }

        // What one ship keeps here.
        internal sealed class Berth
        {
            internal int Slot=-1;
            internal Transform[] Bodies;
            internal int Revision=-1, Lost=-1;
        }

        readonly Expedition game;
        internal readonly ShipType Type;
        // The first level that is a whole ship.
        internal readonly int First;
        // The parts of all levels before it, for a ship close by.
        internal readonly List<ChannelHull.Shown> Close=new();
        internal readonly Dictionary<MeshRenderer,KestrelModel.Part> Known=new();
        readonly Level[] levels;
        readonly List<string> bodies=new(){ "" };
        readonly Material solid, glass;
        readonly MaterialPropertyBlock[] blocks;
        readonly Stack<int> free=new();
        readonly List<(int slot,int level)> shown=new();
        readonly Plane[] planes=new Plane[6];
        Bounds box;
        Vector4[] ships=Array.Empty<Vector4>(), poses=Array.Empty<Vector4>();
        int[] draws=Array.Empty<int>();
        GraphicsBuffer shipRows, bodyRows, drawRows;
        int top, stamp;

        internal int Count { get; private set; }
        internal int Submitted { get; private set; }

        // Null when this class has none, or nothing can be drawn. A fault here costs speed, never the session.
        internal static HullCrowd For(Expedition game,KestrelModel model)
        {
            if(model.Type!=ShipType.Swift || game.LoneHulls || SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null) return null;
            if(game.Hulls!=null) return game.Hulls;
            try { return game.Hulls=new HullCrowd(game,model); }
            catch(Exception error)
            {
                Debug.LogError("Every hull is drawn alone. "+error);
                game.LoneHulls=true;
                return null;
            }
        }

        HullCrowd(Expedition game,KestrelModel model)
        {
            this.game=game;
            Type=model.Type;
            var plan=model.Works.Rig.Plan;
            First=Array.FindIndex(plan.levels,level=>level.whole);
            foreach(var part in model.Parts) Known.Add(part.Renderer,part);
            bool sized=false;
            foreach(var part in model.Works.All)
            {
                if(part.Level>=First) continue;
                Close.Add(part);
                if(part.Level!=0) continue;
                // Near enough at rest. What opens stays within a hand or two of it, apart from the steps.
                var local=part.Skin.localBounds;
                var to=model.Works.Rest(part.Body);
                for(int i=0;i<8;i++)
                {
                    var p=to.MultiplyPoint3x4(local.center+Vector3.Scale(local.extents,new((i&1)*2-1,(i&2)-1,(i>>2)*2-1)));
                    if(!sized) (box,sized)=(new Bounds(p,Vector3.zero),true);
                    else box.Encapsulate(p);
                }
            }
            solid=new Material(Resources.Load<Shader>("HullCrowd")) {name="Hull crowd",hideFlags=HideFlags.HideAndDontSave};
            glass=new Material(Shader.Find("Heliopause/Pressure glass")) {name="Hull crowd glass",hideFlags=HideFlags.HideAndDontSave};
            glass.EnableKeyword("_HULL_CROWD");
            SwiftPaint.Crown(glass);
            solid.SetVector("_Engines",Type.Exhaust);
            levels=new Level[plan.levels.Length-First];
            blocks=new MaterialPropertyBlock[3*levels.Length];
            for(int i=0;i<blocks.Length;i++)
            {
                blocks[i]=new MaterialPropertyBlock();
                blocks[i].SetFloat("_FaultCount",0);
            }
            var finishes=new Dictionary<string,byte>();
            var swift=(SwiftModel)model.Works;
            ShipPack low=null;
            var table=new Vector4[Row*Finishes];
            var paints=new Dictionary<string,Material>();
            ShipPack finer=null;
            try
            {
                for(int i=0;i<levels.Length;i++)
                {
                    var level=plan.levels[First+i];
                    var asset=Resources.Load<TextAsset>(level.asset);
                    var pack=new ShipPack(asset.bytes,null);
                    Resources.UnloadAsset(asset);
                    low??=pack;
                    foreach(var part in model.Level(level.asset).Parts) paints[part.Material]=part.Paint;
                    var gear=i==levels.Length-1 ? finer : null;
                    levels[i]=new Level { Slack=level.slack, Mesh=ShipPack.Gather($"{Type.Name} crowd {i}",Pieces(pack,gear,low),piece=>
                    {
                        int body=bodies.IndexOf(piece.Parent);
                        if(body<0) { body=bodies.Count; bodies.Add(piece.Parent); }
                        if(!paints.TryGetValue(piece.Finish,out var paint))
                            paint=model.Level(plan.levels[First].asset).Finish(piece.Finish);
                        bool clear=paint.shader==glass.shader;
                        if(!finishes.TryGetValue(piece.Finish,out byte finish))
                        {
                            finishes.Add(piece.Finish,finish=(byte)finishes.Count);
                            if(finishes.Count>Finishes) throw new InvalidOperationException("More finishes than the hull table holds");
                            if(!clear)
                            {
                                Fill(table,Row*finish,paint);
                                if(swift.Lenses.TryGetValue(paint,out var lamp))
                                {
                                    table[Row*finish+5]=new(lamp.glow.r,lamp.glow.g,lamp.glow.b,0);
                                    table[Row*finish+6].y=lamp.bit;
                                }
                            }
                        }
                        var leg=gear==null ? null : Array.Find(plan.legs,l=>l.piston==piece.Parent);
                        return (finish,(byte)body,clear,leg);
                    }) };
                    finer=pack;
                }
                if(bodies.Count>Bodies) throw new InvalidOperationException("More bodies than the hull table holds");
            }
            catch { Dispose(); throw; }
            solid.SetVectorArray("_HullFinish",table);
            Grow(32);
        }

        // The last level has its legs flattened to ribbons, which fall apart into single pixels.
        // Those of the level before stay whole and cost few triangles.
        static IEnumerable<(ShipPack,ShipPack.Piece)> Pieces(ShipPack pack,ShipPack finer,ShipPack low)
        {
            static bool Leg(ShipPack.Piece piece) => piece.Parent.StartsWith("Leg ",StringComparison.Ordinal) || piece.Parent.StartsWith("Foot ",StringComparison.Ordinal);
            // Paints span all levels. Only this level's geometry tells us which lenses it lacks.
            var present=new HashSet<string>();
            foreach(var piece in pack.Pieces)
            {
                if(piece.Empty || (finer!=null && Leg(piece))) continue;
                present.Add(piece.Finish);
                yield return (pack,piece);
            }
            if(pack!=low)
                foreach(var piece in low.Pieces)
                    if((piece.Finish is "Swift lamp / head" or "Swift lamp / red") && !present.Contains(piece.Finish))
                        yield return (low,piece);
            if(finer!=null)
                foreach(var piece in finer.Pieces) if(Leg(piece)) yield return (finer,piece);
        }

        // One finish as HullSurface.shader takes it. Lamps have the stock shader and only a few of the values.
        void Fill(Vector4[] table,int at,Material m)
        {
            float F(string name) => m.HasFloat(name) ? m.GetFloat(name) : 0;
            static Vector4 With(Color c,float w) => new(c.r,c.g,c.b,w);
            var low=m.GetColor("_BaseColor").linear;
            table[at]=With(low,F("_Metallic"));
            table[at+1]=With(m.HasColor("_Tint") ? m.GetColor("_Tint").linear : low,F("_Smoothness"));
            table[at+2]=new(F("_Grain"),F("_Pitch"),F("_Relief"),F("_Wear"));
            table[at+3]=new(F("_Soil"),F("_Deck"),F("_Oil"),F("_Shelter"));
            bool hull=m.HasFloat("_Veneer");
            table[at+4]=new(hull ? F("_ClearCoatMask") : 0,F("_ClearCoatSmoothness"),F("_Plating"),F("_Field"));
            // A glow is stored as light already.
            table[at+5]=With(m.GetColor("_EmissionColor"),F("_Veneer"));
            table[at+6]=new(F("_Turn"),0,0,0);
            if(F("_Veneer")<=1.5f) return;
            solid.SetTexture("_BaseMap",m.GetTexture("_BaseMap"));
            solid.SetTexture("_MakeMap",m.GetTexture("_MakeMap"));
            solid.SetVector("_BaseMap_ST",m.GetVector("_BaseMap_ST"));
        }

        void Grow(int room)
        {
            Array.Resize(ref ships,ShipRows*room);
            Array.Resize(ref poses,2*Bodies*room);
            shipRows?.Dispose();
            bodyRows?.Dispose();
            shipRows=new(GraphicsBuffer.Target.Structured,ships.Length,16) {name="Hull places"};
            bodyRows=new(GraphicsBuffer.Target.Structured,poses.Length,16) {name="Hull bodies"};
            bodyRows.SetData(poses);
        }

        // Metres from the skin.
        internal float Distance(Transform root,Vector3 eye) => Mathf.Sqrt(box.SqrDistance(root.InverseTransformPoint(eye)));

        // How far away the first whole level will do, for a pixel that covers so many millimetres at one metre.
        internal float Edge(float grain) => 1000*levels[0].Slack*Linger/(Pixel*grain);

        // The level to draw, or -1 where the groups of the ship choose for themselves.
        internal int Choose(float metres,float grain,int now)
        {
            int level=First-1;
            while(level-First+1<levels.Length && 1000*levels[level-First+1].Slack*(level<now ? 1 : Linger)<=Pixel*grain*metres) level++;
            return level<First ? -1 : level;
        }

        // Once a frame for every ship that stands at one of these levels.
        internal void Show(Berth berth,Transform root,ChannelRig rig,int lost,int level,uint snow,uint powered)
        {
            // Nobody has drawn the last frame, as while the game is held.
            if(stamp!=Time.frameCount) { shown.Clear(); stamp=Time.frameCount; }
            if(berth.Slot<0)
            {
                berth.Slot=free.Count>0 ? free.Pop() : top++;
                if(ShipRows*top>ships.Length) Grow(2*top);
                berth.Bodies=bodies.ConvertAll(rig.At).ToArray();
                berth.Revision=-1;
            }
            int at=ShipRows*berth.Slot;
            var place=root.position;
            var turn=root.rotation;
            ships[at]=new(place.x,place.y,place.z,BitConverter.Int32BitsToSingle((int)snow));
            ships[at+1]=new(turn.x,turn.y,turn.z,turn.w);
            ships[at+2]=new(powered,0,0,0);
            shown.Add((berth.Slot,level-First));
            if(berth.Revision==rig.Revision && berth.Lost==lost) return;
            (berth.Revision,berth.Lost)=(rig.Revision,lost);
            var back=Quaternion.Inverse(turn);
            int first=2*Bodies*berth.Slot;
            for(int i=0;i<berth.Bodies.Length;i++)
            {
                var body=berth.Bodies[i];
                var q=i==0 ? Quaternion.identity : back*body.rotation;
                var p=i==0 ? Vector3.zero : root.InverseTransformPoint(body.position);
                bool gone=false;
                for(var t=body;t!=root && !gone;t=t.parent) gone=!t.gameObject.activeSelf;
                poses[first+2*i]=new(q.x,q.y,q.z,q.w);
                poses[first+2*i+1]=new(p.x,p.y,p.z,gone ? 0 : 1);
            }
            bodyRows.SetData(poses,first,first,2*Bodies);
        }

        internal void Leave(Berth berth)
        {
            if(berth.Slot<0) return;
            free.Push(berth.Slot);
            berth.Slot=-1;
        }

        // After every ship has been placed.
        internal void Draw(Camera eyes)
        {
            Submitted=0;
            Count=stamp==Time.frameCount ? shown.Count : 0;
            if(Count==0) { shown.Clear(); return; }
            foreach(var level in levels) { level.Seen.Clear(); level.Cast.Clear(); }
            GeometryUtility.CalculateFrustumPlanes(eyes,planes);
            var pipeline=UnityEngine.Rendering.Universal.UniversalRenderPipeline.asset;
            float shade=pipeline ? pipeline.shadowDistance : 0;
            var sun=RenderSettings.sun ? RenderSettings.sun.transform.forward : Vector3.down;
            float radius=box.extents.magnitude+.5f;
            // A shadow reaches the picture from outside it.
            var fall=sun*Mathf.Min(60,2*radius/Mathf.Max(.15f,Mathf.Abs(sun.y)));
            foreach(var (slot,k) in shown)
            {
                Vector3 middle=ships[ShipRows*slot];
                var q=ships[ShipRows*slot+1];
                middle+=new Quaternion(q.x,q.y,q.z,q.w)*box.center;
                bool seen=true, cast=(middle-eyes.transform.position).magnitude<shade+radius;
                foreach(var plane in planes)
                {
                    float near=plane.GetDistanceToPoint(middle);
                    seen&=near>-radius;
                    cast&=near>-radius || plane.GetDistanceToPoint(middle+fall)>-radius;
                }
                var ball=new Bounds(middle,2*radius*Vector3.one);
                static void Add(List<int> to,ref Bounds all,int slot,Bounds ball)
                {
                    if(to.Count==0) all=ball;
                    else all.Encapsulate(ball);
                    to.Add(slot);
                }
                if(seen) Add(levels[k].Seen,ref levels[k].SeenIn,slot,ball);
                // All shadows of a level are drawn into every cascade that one of them reaches. The next
                // coarser level is enough for them.
                var shadow=levels[Mathf.Min(k+1,levels.Length-1)];
                if(cast) Add(shadow.Cast,ref shadow.CastIn,slot,ball);
            }
            shown.Clear();
            int total=0;
            foreach(var level in levels) total+=level.Seen.Count+level.Cast.Count;
            if(total==0) return;
            if(draws.Length<total)
            {
                draws=new int[Mathf.NextPowerOfTwo(Mathf.Max(64,total))];
                drawRows?.Dispose();
                drawRows=new(GraphicsBuffer.Target.Structured,draws.Length,4) {name="Hull draws"};
            }
            int next=0;
            foreach(var level in levels)
            {
                level.Seen.CopyTo(draws,next); next+=level.Seen.Count;
                level.Cast.CopyTo(draws,next); next+=level.Cast.Count;
            }
            shipRows.SetData(ships,0,0,ShipRows*top);
            drawRows.SetData(draws,0,0,total);
            next=0;
            for(int i=0;i<levels.Length;i++)
            {
                var level=levels[i];
                Submit(solid,level.Mesh,0,blocks[3*i],next,level.Seen.Count,level.SeenIn,ShadowCastingMode.Off);
                Submit(glass,level.Mesh,1,blocks[3*i+1],next,level.Seen.Count,level.SeenIn,ShadowCastingMode.Off);
                next+=level.Seen.Count;
                Submit(solid,level.Mesh,0,blocks[3*i+2],next,level.Cast.Count,level.CastIn,ShadowCastingMode.ShadowsOnly);
                next+=level.Cast.Count;
            }
        }

        void Submit(Material material,Mesh mesh,int part,MaterialPropertyBlock block,int first,int count,Bounds bounds,ShadowCastingMode shadows)
        {
            if(count==0) return;
            block.SetInteger("_HullFirst",first);
            block.SetBuffer("_HullShips",shipRows);
            block.SetBuffer("_HullBodies",bodyRows);
            block.SetBuffer("_HullDraws",drawRows);
            Graphics.RenderMeshPrimitives(new RenderParams(material)
            {
                worldBounds=bounds,matProps=block,shadowCastingMode=shadows,receiveShadows=true,lightProbeUsage=LightProbeUsage.Off
            },mesh,part,count);
            Submitted++;
        }

        public void Dispose()
        {
            if(game.Hulls==this) game.Hulls=null;
            foreach(var level in levels) if(level?.Mesh) Object.Destroy(level.Mesh);
            Object.Destroy(solid);
            Object.Destroy(glass);
            shipRows?.Dispose();
            bodyRows?.Dispose();
            drawRows?.Dispose();
        }
    }
}
