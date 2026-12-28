using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace Heliopause
{
    // What an instrument can see from where it is held. The walking boxes wall
    // off every window, and some stand where nothing is drawn. So a line that
    // passes glass is tried against the drawn cabin and window frames instead.
    // Triangles are kept in deck space, in groups of 32 with a box round each.
    public sealed class Lookout
    {
        public enum Obstacle { None, Ship, Ground, Trunk, Object }

        public readonly struct Sight
        {
            public readonly float Distance, Clarity;
            public readonly Obstacle Obstacle;
            public bool Clear => Obstacle==Obstacle.None;
            internal Sight(float distance,Obstacle obstacle,float clarity) =>
                (Distance,Obstacle,Clarity)=(distance,obstacle,clarity);
        }

        sealed class Part
        {
            internal Vector3[] Points;
            internal int[] Corners;
            internal Bounds Bounds;
            internal Bounds[] Blocks;
            internal bool Glass, Whole;
        }

        // Metal further than this from any window cannot stand in its view.
        const float Rim=1;
        // The accommodation ends at the lounge arch. Aft of it the boxes decide.
        const float Arch=-1.5f;
        const int Block=32*3;
        readonly Expedition game;
        readonly Queue<(Mesh mesh,Matrix4x4 place,bool glass,bool whole)> waiting=new();
        readonly List<Part> parts=new();
        Task<Part[]> sorting;
        Part[] ready;
        Bounds extent;
        RaycastHit[] hits=new RaycastHit[64];

        internal Lookout(Expedition owner)
        {
            game=owner;
            if(game.Model)
            {
                foreach(var part in game.Model.Parts)
                {
                    bool glass=part.Material=="K / silica laminate";
                    bool cabin=part.Path.StartsWith("Kestrel/Interior/",System.StringComparison.Ordinal);
                    // A hull with a plan has windows in its cab only.
                    if(Fleet.Active.Plan!=null)
                    {
                        var skin=Fleet.Active.Skin;
                        cabin=skin.Lookout(part);
                        if(glass && skin.Glass(part) || cabin || skin.Bow(part)) waiting.Enqueue((part.Mesh,Matrix4x4.identity,glass,cabin));
                    }
                    else if(glass || cabin || part.Path is "Kestrel/Observation glazing" or "Kestrel/Upper aeroshell"
                        or "Kestrel/Lower monocoque" or "Kestrel/Pressure deck")
                        waiting.Enqueue((part.Mesh,Matrix4x4.identity,glass,cabin));
                }
                return;
            }
            foreach(var source in game.damage.skin.GetComponentsInChildren<MeshFilter>(true))
            {
                if(source.name=="Hatch" || source.name.StartsWith("Gear",System.StringComparison.Ordinal)) continue;
                waiting.Enqueue((ShipDetail.PhysicalMesh(source),source.transform.localToWorldMatrix,
                    source.name is "WindowFront" or "WindowSide",false));
            }
        }

        // Copy a little each frame behind the title and sort on another thread.
        internal void Prepare(int budget=30000)
        {
            if(ready!=null) return;
            while(budget>0 && waiting.Count>0)
            {
                var (mesh,place,glass,whole)=waiting.Dequeue();
                var points=mesh.vertices;
                if(place!=Matrix4x4.identity)
                    for(int i=0;i<points.Length;i++) points[i]=place.MultiplyPoint3x4(points[i]);
                parts.Add(new Part{Points=points,Corners=mesh.triangles,Glass=glass,Whole=whole});
                budget-=points.Length;
            }
            if(waiting.Count>0) return;
            sorting??=Task.Run(()=>Sort(parts));
            if(!sorting.IsCompleted) return;
            ready=sorting.Result;
            extent=System.Array.Find(ready,p=>p.Glass).Bounds;
            foreach(var part in ready) if(part.Glass) extent.Encapsulate(part.Bounds);
        }

        static Part[] Sort(List<Part> parts)
        {
            var panes=new List<Bounds>();
            foreach(var part in parts)
            {
                part.Blocks=new Bounds[(part.Corners.Length+Block-1)/Block];
                for(int i=0;i<part.Corners.Length;i++)
                {
                    var p=part.Points[part.Corners[i]];
                    if(i%Block==0) part.Blocks[i/Block]=new Bounds(p,Vector3.zero);
                    else part.Blocks[i/Block].Encapsulate(p);
                }
                if(!part.Glass) continue;
                foreach(var block in part.Blocks)
                {
                    var near=block;
                    near.Expand(2*Rim);
                    panes.Add(near);
                }
            }
            var kept=new List<Part>();
            foreach(var part in parts)
            {
                var blocks=new List<Bounds>();
                var corners=new List<int>();
                for(int b=0;b<part.Blocks.Length;b++)
                {
                    var box=part.Blocks[b];
                    if(!part.Glass && !(part.Whole?box.max.z>Arch:panes.Exists(p=>p.Intersects(box)))) continue;
                    box.Expand(.002f);
                    blocks.Add(box);
                    for(int i=b*Block;i<Mathf.Min(part.Corners.Length,(b+1)*Block);i++) corners.Add(part.Corners[i]);
                    // Every group is full, so its number gives its first corner.
                    while(corners.Count%Block!=0) corners.Add(corners[^1]);
                }
                if(blocks.Count==0) continue;
                part.Blocks=blocks.ToArray();
                part.Corners=corners.ToArray();
                part.Bounds=blocks[0];
                foreach(var box in blocks) part.Bounds.Encapsulate(box);
                kept.Add(part);
            }
            return kept.ToArray();
        }

        // Either face stops the line. Trim is drawn from both sides.
        static bool Crosses(Part part,int at,Vector3 origin,Vector3 way,ref float nearest)
        {
            var a=part.Points[part.Corners[at]];
            var ab=part.Points[part.Corners[at+1]]-a;
            var ac=part.Points[part.Corners[at+2]]-a;
            var h=Vector3.Cross(way,ac);
            float det=Vector3.Dot(ab,h);
            if(det is >-1e-12f and <1e-12f) return false;
            var from=origin-a;
            float u=Vector3.Dot(from,h)/det;
            if(u<0 || u>1) return false;
            var q=Vector3.Cross(from,ab);
            float v=Vector3.Dot(way,q)/det;
            if(v<0 || u+v>1) return false;
            float t=Vector3.Dot(ac,q)/det;
            if(t<=0 || t>=nearest) return false;
            nearest=t;
            return true;
        }

        static bool Enters(in Bounds box,Vector3 origin,Vector3 inverse,float reach)
        {
            var c=box.center-origin;
            var e=box.extents;
            float x=c.x*inverse.x,y=c.y*inverse.y,z=c.z*inverse.z;
            float i=e.x*Mathf.Abs(inverse.x),j=e.y*Mathf.Abs(inverse.y),k=e.z*Mathf.Abs(inverse.z);
            float near=Mathf.Max(x-i,Mathf.Max(y-j,z-k)),far=Mathf.Min(x+i,Mathf.Min(y+j,z+k));
            return near<=far && far>=0 && near<reach;
        }

        // Distances along a line in deck space to the first glass and to the
        // first thing drawn in its way. Infinity where there is none.
        internal (float glass,float solid) Trace(Vector3 origin,Vector3 way,float reach)
        {
            while(ready==null)
            {
                Prepare(int.MaxValue);
                sorting?.Wait();
            }
            float glass=float.PositiveInfinity,solid=glass;
            static float Over(float v) => 1/(Mathf.Abs(v)<1e-7f?1e-7f:v);
            var inverse=new Vector3(Over(way.x),Over(way.y),Over(way.z));
            if(!Enters(extent,origin,inverse,reach)) return (glass,solid);
            // Most lines meet a wall, so look for the window first.
            for(int pass=0;pass<2;pass++)
            {
                float nearest=reach;
                foreach(var part in ready)
                {
                    if(part.Glass!=(pass==0) || !Enters(part.Bounds,origin,inverse,nearest)) continue;
                    for(int b=0;b<part.Blocks.Length;b++)
                    {
                        if(!Enters(part.Blocks[b],origin,inverse,nearest)) continue;
                        for(int i=b*Block;i<(b+1)*Block;i+=3)
                            if(Crosses(part,i,origin,way,ref nearest)) { if(pass==0) glass=nearest; else solid=nearest; }
                    }
                }
                if(float.IsPositiveInfinity(glass)) break;
            }
            return (glass,solid);
        }

        // Panes in doors and the shower. Their boxes cover frame and glass.
        bool Pane(in RaycastHit hit)
        {
            var box=hit.collider;
            switch(box.name)
            {
                case "Shower screen": return true;
                case "Bay0": case "Bay1":
                    var leaf=box.transform.InverseTransformPoint(hit.point);
                    return Mathf.Abs(leaf.x) is >.17f and <.66f && leaf.y is >1.39f and <1.78f;
                case "Pressure seal":
                    // A folded stair and its wind cover shut off the view outside.
                    if(box!=game.seal || game.steps.Deployment<1) return false;
                    var door=game.hatch.InverseTransformPoint(hit.point);
                    return Mathf.Abs(door.z)<.32f && door.y is >.205f and <.735f;
                default: return false;
            }
        }

        // The ship whose cabin boxes this is one of. Everything aft of the arch
        // and the freighter's wings and drives are solid on every line, and so are
        // the fittings of the old rig, whose cabin cannot be read back.
        Transform Structure(Collider box)
        {
            var root=box.transform.parent;
            if(box is not BoxCollider shape || !root) return null;
            return (Fleet.Active.Plan!=null ? root.name=="Cab" : root.name==KestrelWalk.StructureName ? box.transform.localPosition.z>Arch && (box.name!=WalkHull.Cladding || shape.center.z>Arch) :
                !game.Model && root==game.weather.transform && box.name is "Bow" or "Radome" or "Port" or "Starboard") ? root : null;
        }

        // Along a line from the eye, up to the first thing that is not glass.
        public Sight Look(Ray ray,float range)
        {
            Physics.SyncTransforms();
            int count;
            while((count=Physics.RaycastNonAlloc(ray,hits,range,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))==hits.Length)
                System.Array.Resize(ref hits,2*count);
            float limit=range,clarity=1;
            var obstacle=Obstacle.None;
            Transform traced=null;
            bool open=false;
            void Stop(float distance,Obstacle by)
            {
                if(distance>=limit) return;
                limit=distance;
                obstacle=by;
            }
            for(int i=0;i<count;i++)
            {
                ref var hit=ref hits[i];
                if(hit.distance>=limit) continue;
                if(Structure(hit.collider) is Transform ship)
                {
                    // Every ship here has the same windows as this one.
                    if(ship!=traced)
                    {
                        traced=ship;
                        var origin=ship.InverseTransformPoint(ray.origin);
                        var way=ship.InverseTransformDirection(ray.direction);
                        var (glass,solid)=Trace(origin,way,range);
                        open=glass<range && solid>=range;
                        if(glass<solid) Stop(solid,Obstacle.Ship);
                        if(open && ship.IsChildOf(game.weather.transform)) clarity=game.damage.PaneClarity(origin+glass*way);
                    }
                    if(open) continue;
                    Stop(hit.distance,Obstacle.Ship);
                }
                else if(!Pane(hit))
                    Stop(hit.distance,hit.collider.TryGetComponent<FloraTrunk>(out _)?Obstacle.Trunk:
                        GroundBed.Terrain(hit.collider)?Obstacle.Ground:
                        hit.collider.transform.IsChildOf(game.weather.transform)?Obstacle.Ship:Obstacle.Object);
            }
            return new Sight(limit,obstacle,clarity);
        }
    }

    public sealed partial class Expedition
    {
        public Lookout Lookout {get;private set;}
    }
}
