#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // Looks at every main engine from behind, as a pilot in the exterior view
    // does. An engine either stands on the hull with nothing around it, or it
    // sits in the middle of its opening with the gap closed all the way round.
    public static partial class SounderChecks
    {
        const int EngineLayer=31;
        const float Cell=.02f, Beyond=1.6f;

        static partial void CheckEngines(KestrelModel ship)
        {
            static bool Engine(KestrelModel.Part p) => p.Name.EndsWith("Twin fixed thrust",StringComparison.Ordinal);
            var none=Matrix4x4.identity;
            Engines(ship.Type.Name,ship.Parts.Where(Engine).Select(p=>(p.Mesh,none)),
                ship.Parts.Where(p=>p.Path is "Kestrel/Upper aeroshell" or "Kestrel/Lower monocoque").Select(p=>(p.Mesh,none)),
                Enumerable.Range(0,4).Select(i=>KestrelDrives.Outlet(i,ship.IsSounder)).ToArray(),KestrelHull.FairingsOf(ship.IsSounder));
            if(ship.IsSounder) return;

            // The first ship comes from Hull.fbx and has its own layout.
            var fbx=(GameObject)Object.Instantiate(AssetDatabase.LoadMainAssetAtPath("Assets/Heliopause/Models/Hull.fbx"));
            fbx.transform.rotation=Quaternion.Euler(0,180,0)*fbx.transform.rotation; // as Shipyard places it
            var parts=fbx.GetComponentsInChildren<MeshFilter>(true).ToLookup(f=>f.name is "VectorDrive" or "Nozzles",
                f=>(f.sharedMesh,f.transform.localToWorldMatrix));
            var exits=new[]{-DriveLayout.Outer,-DriveLayout.Inner,DriveLayout.Inner,DriveLayout.Outer}
                .Select(x=>new Vector3(x,DriveLayout.Height,DriveLayout.Exit)).ToArray();
            var chosen=Fleet.Active;
            Fleet.Select(ShipType.Surveyor);
            var fairings=HullSweep.Fairings.ToArray();
            Fleet.Select(chosen);
            Engines(ShipType.Surveyor.Name,parts[true],parts[false],exits,fairings,true);
            Object.DestroyImmediate(fbx);
        }

        static void Engines(string ship,IEnumerable<(Mesh mesh,Matrix4x4 place)> engine,IEnumerable<(Mesh mesh,Matrix4x4 place)> hull,
            Vector3[] exits,Bounds[] fairings,bool shelved=false)
        {
            var root=new GameObject("Engine check").transform;
            Transform Solid(string name,IEnumerable<(Mesh,Matrix4x4)> pieces)
            {
                var group=new GameObject(name).transform;
                group.SetParent(root,false);
                foreach(var (mesh,place) in pieces)
                {
                    var piece=new GameObject(mesh.name){layer=EngineLayer}.transform;
                    piece.SetParent(group,false);
                    piece.SetLocalPositionAndRotation(place.GetPosition(),place.rotation);
                    piece.localScale=place.lossyScale;
                    piece.gameObject.AddComponent<MeshCollider>().sharedMesh=mesh;
                }
                return group;
            }
            var drives=Solid("Engines",engine);
            Solid("Hull",hull);
            Physics.SyncTransforms();
            var skin=engine.SelectMany(e=>e.mesh.vertices.Select(v=>e.place.MultiplyPoint3x4(v))).ToArray();
            var text=new List<string>();
            try
            {
                for(int side=-1;side<=1;side+=2)
                {
                    string label=$"{ship} {(side<0?"port":"starboard")} engines";
                    var pair=exits.Where(e=>e.x*side>0).ToArray();
                    text.Add(Seat(label,pair,Around(skin.Where(p=>p.x*side>0)),drives,shelved));
                    float span=Mathf.Abs(pair[0].x-pair[1].x);
                    foreach(var exit in pair)
                    {
                        // The lip of a bell is the aftmost thing on its engine.
                        var bell=skin.Where(p=>Mathf.Abs(p.x-exit.x)<.5f*span && Mathf.Abs(p.y-exit.y)<.7f).ToArray();
                        Require(bell.Length>0,$"{label} have a bell at the exhaust {exit:F3}");
                        float aft=bell.Min(p=>p.z);
                        var lip=Around(bell.Where(p=>p.z<aft+.012f));
                        var off=lip.center-exit;
                        Require(Mathf.Abs(off.x)<.02f && Mathf.Abs(off.y)<.02f && Mathf.Abs(aft-exit.z)<.05f,
                            $"{label} blow from {exit:F3} but the bell is at {new Vector3(lip.center.x,lip.center.y,aft):F3}");
                        var inside=exit+Vector3.forward*.2f;
                        Require(fairings.Any(b=>b.Contains(inside)),$"{label} have a contact box round the bell at {exit:F3}");
                        Require(!Physics.Linecast(new(0,exit.y+2,exit.z-20),exit+Vector3.back*.03f,out var hit,1<<EngineLayer),
                            $"{label} hide a bell at {exit:F3} behind {hit.collider?.name} at {hit.point:F2}");
                        for(int i=0;i<16;i++)
                        {
                            var edge=exit+Vector3.back*.03f+Quaternion.Euler(0,0,i*22.5f)*Vector3.right*(.45f*span*.8f);
                            Require(!Physics.Raycast(edge,Vector3.back,out hit,6,1<<EngineLayer),
                                $"{label} blow on {hit.collider?.name} at {hit.point:F2}");
                        }
                    }
                }
            }
            finally { Object.DestroyImmediate(root.gameObject); }
            Debug.Log($"PASS {ship} main engines, {string.Join(", ",text)}");
        }

        static Bounds Around(IEnumerable<Vector3> points)
        {
            var box=new Bounds(points.First(),Vector3.zero);
            foreach(var p in points) box.Encapsulate(p);
            return box;
        }

        // Scans from the cowl outward and finds how far the hull reaches round
        // it at the depth where the engine comes out.
        static string Seat(string label,Vector3[] pair,Bounds cowl,Transform drives,bool shelved)
        {
            float start=pair[0].z-.5f, deepest=pair[0].z+1.2f;
            var hull=new List<(float d,float z)>();
            // Positive infinity where nothing closes the view, else the depth.
            float See(float x,float y,out bool engine)
            {
                engine=false;
                if(!Physics.Raycast(new(x,y,start),Vector3.forward,out var hit,12,1<<EngineLayer)) return float.PositiveInfinity;
                engine=hit.collider.transform.IsChildOf(drives);
                return hit.point.z<deepest ? hit.point.z : float.PositiveInfinity;
            }
            (float reach,bool open) Scan(Vector2 way)
            {
                var reaches=new List<float>();
                bool open=false;
                var across=new Vector2(way.y,way.x);
                float half=way.x!=0 ? cowl.extents.x : cowl.extents.y, width=way.x!=0 ? cowl.extents.y : cowl.extents.x;
                for(float s=-.5f*width;s<=.5f*width;s+=Cell)
                {
                    float edge=0;
                    bool hole=false;
                    hull.Clear();
                    for(float d=0;d<half+Beyond;d+=Cell)
                    {
                        var p=(Vector2)cowl.center+across*s+way*d;
                        float z=See(p.x,p.y,out bool engine);
                        if(engine) { edge=d; hole=false; hull.Clear(); }
                        else if(float.IsPositiveInfinity(z))
                        {
                            if(hull.Count>0) break;
                            hole=true;
                        }
                        // Whatever starts further away is another part of the ship.
                        else if(hull.Count==0 && d-edge>.6f) break;
                        else { open|=hole; hull.Add((d,z)); }
                    }
                    // The opening ends at its lip. The housing falls away outside it.
                    float lip=hull.Count==0 ? 0 : hull.Min(h=>h.z);
                    reaches.Add(hull.Count==0 ? 0 : hull.Last(h=>h.z<lip+.1f).d-edge);
                }
                reaches.Sort();
                return (reaches[reaches.Count/2],open);
            }
            var (left,a)=Scan(Vector2.left);
            var (right,b)=Scan(Vector2.right);
            var (above,c)=Scan(Vector2.up);
            var (below,d)=Scan(Vector2.down);
            string measured=$"{left:F2} left, {right:F2} right, {above:F2} above, {below:F2} below";
            // The first ship hangs its engines between two shelves, open to the side.
            if(shelved)
            {
                Require(Mathf.Abs(above-below)<.07f,$"{label} are not midway between their shelves, {measured}");
                return label+" midway between two shelves";
            }
            // Hull that only passes over or under is a mounting, not an opening.
            if(Mathf.Max(left,right)<.06f) return label+" stand on the hull";
            Require(Mathf.Min(Mathf.Min(left,right),Mathf.Min(above,below))>.08f && Mathf.Abs(left-right)<.07f && Mathf.Abs(above-below)<.07f,
                $"{label} are not in the middle of their opening, which reaches {measured}");
            Require(!(a||b||c||d),$"{label} leave a gap to look through");
            // Beside the lip the housing only falls away. A cut wing or an old mounting would stand out.
            foreach(var (edge,way) in new[]{(cowl.min.x-left,-1),(cowl.max.x+right,1)})
                for(float s=.06f;s<.74f;s+=Cell)
                    for(float y=cowl.min.y-.2f;y<cowl.max.y+.2f;y+=Cell)
                        Require(See(edge+way*s,y,out _)>pair[0].z+.88f,$"{label} have a part that juts out beside them at {edge+way*s:F2}, {y:F2}");
            return $"{label} in an opening that reaches {measured}";
        }
    }
}
#endif
