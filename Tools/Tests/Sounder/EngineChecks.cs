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
            var parts=fbx.GetComponentsInChildren<MeshFilter>(true).ToLookup(f=>f.name is "VectorDrive" or "Nozzles",
                f=>(f.sharedMesh,f.transform.localToWorldMatrix));
            var exits=new[]{-DriveLayout.Outer,-DriveLayout.Inner,DriveLayout.Inner,DriveLayout.Outer}
                .Select(x=>new Vector3(x,DriveLayout.Height,DriveLayout.Exit)).ToArray();
            var chosen=Fleet.Active;
            Fleet.Select(ShipType.Surveyor);
            var fairings=HullSweep.Fairings.ToArray();
            Fleet.Select(chosen);
            Engines(ShipType.Surveyor.Name,parts[true],parts[false],exits,fairings);
            Object.DestroyImmediate(fbx);
        }

        static void Engines(string ship,IEnumerable<(Mesh mesh,Matrix4x4 place)> engine,IEnumerable<(Mesh mesh,Matrix4x4 place)> hull,
            Vector3[] exits,Bounds[] fairings)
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
                    text.Add(Seat(label,pair,Around(skin.Where(p=>p.x*side>0)),drives));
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
        static string Seat(string label,Vector3[] pair,Bounds cowl,Transform drives)
        {
            float start=pair[0].z-.5f, deepest=pair[0].z+1.2f;
            // Two for the engine, one for the hull at its seat, else zero.
            int See(float x,float y)
            {
                if(!Physics.Raycast(new(x,y,start),Vector3.forward,out var hit,12,1<<EngineLayer)) return 0;
                return hit.collider.transform.IsChildOf(drives) ? 2 : hit.point.z<deepest ? 1 : 0;
            }
            (float reach,bool open) Scan(Vector2 way)
            {
                var reaches=new List<float>();
                bool open=false;
                var across=new Vector2(way.y,way.x);
                float half=way.x!=0 ? cowl.extents.x : cowl.extents.y, width=way.x!=0 ? cowl.extents.y : cowl.extents.x;
                for(float s=-.5f*width;s<=.5f*width;s+=Cell)
                {
                    float edge=0, last=-1, hole=-1;
                    for(float d=0;d<half+Beyond;d+=Cell)
                    {
                        var p=(Vector2)cowl.center+across*s+way*d;
                        int seen=See(p.x,p.y);
                        if(seen==2) { edge=d; hole=-1; last=-1; continue; }
                        if(seen==1)
                        {
                            // Whatever starts further away is another part of the ship.
                            if(hole>=0 && last>=0 || d-edge>.6f && last<0) break;
                            open|=hole>=0;
                            last=d;
                        }
                        else if(hole<0) hole=d;
                    }
                    reaches.Add(last<0 ? 0 : last-edge);
                }
                reaches.Sort();
                return (reaches[reaches.Count/2],open);
            }
            var (left,a)=Scan(Vector2.left);
            var (right,b)=Scan(Vector2.right);
            var (above,c)=Scan(Vector2.up);
            var (below,d)=Scan(Vector2.down);
            string measured=$"{left:F2} left, {right:F2} right, {above:F2} above, {below:F2} below";
            // A wing that only passes underneath is a mounting, not an opening.
            if(Mathf.Max(left,Mathf.Max(right,above))<.06f) return label+" stand on the hull";
            Require(Mathf.Min(Mathf.Min(left,right),Mathf.Min(above,below))>.08f && Mathf.Abs(left-right)<.07f && Mathf.Abs(above-below)<.07f,
                $"{label} are not in the middle of their opening, which reaches {measured}");
            Require(!(a||b||c||d),$"{label} leave a gap to look through");
            return $"{label} in an opening that reaches {measured}";
        }
    }
}
#endif
