#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // The pilot takes an ore box out of the ship's printer, seen from the side, from the
    // stance of LoadTrial and from as close as his feet can walk. The meshes that are drawn
    // are tested, because the printer's collider is a plain block and its chamber is hollow.
    // HELIOPAUSE_LOOK_VIEWS=power-loads-printer, with HELIOPAUSE_SHIP for another hull.
    public static partial class HomeViews
    {
        const int Probe=31;

        static Mesh Readable(Mesh from)
        {
            using var all=MeshUtility.AcquireReadOnlyMeshData(from);
            var data=all[0];
            using var points=new Unity.Collections.NativeArray<Vector3>(data.vertexCount,Unity.Collections.Allocator.Temp);
            data.GetVertices(points);
            var corners=new List<int>();
            for(int s=0;s<data.subMeshCount;s++)
            {
                if(data.GetSubMesh(s).topology!=MeshTopology.Triangles) continue;
                using var some=new Unity.Collections.NativeArray<int>(data.GetSubMesh(s).indexCount,Unity.Collections.Allocator.Temp);
                data.GetIndices(some,s);
                corners.AddRange(some);
            }
            var mesh=new Mesh { indexFormat=IndexFormat.UInt32 };
            mesh.SetVertices(points);
            mesh.SetTriangles(corners,0);
            return mesh;
        }

        static IEnumerable<MeshFilter> Drawn(Transform under) => under.GetComponentsInChildren<MeshFilter>().Where(f=>f.sharedMesh &&
            f.TryGetComponent<MeshRenderer>(out var r) && r.enabled && !r.forceRenderingOff && r.shadowCastingMode!=ShadowCastingMode.ShadowsOnly);

        // Every edge of the suit and the box against every face of the printer, then the
        // lowest point of each boot against the deck. Call it when the frame is drawn.
        static void Clearance(string pose)
        {
            var machine=game.Goods.Machine;
            var mount=game.eyes.transform.Find("Hand instruments");
            var made=new List<UnityEngine.Object>();
            bool back=Physics.queriesHitBackfaces;
            try
            {
                foreach(var part in Drawn(machine).ToArray())
                {
                    var probe=new GameObject(part.name) { layer=Probe };
                    probe.transform.SetPositionAndRotation(part.transform.position,part.transform.rotation);
                    probe.transform.localScale=part.transform.lossyScale;
                    var mesh=Readable(part.sharedMesh);
                    made.Add(mesh);
                    made.Add(probe);
                    probe.AddComponent<MeshCollider>().sharedMesh=mesh;
                }
                Physics.SyncTransforms();
                Physics.queriesHitBackfaces=true;
                Require(made.Count>10,"the printer is drawn");
                var parts=Drawn(game.suit).Concat(mount.gameObject.activeInHierarchy?Drawn(mount):Array.Empty<MeshFilter>()).Distinct().ToArray();
                Require(parts.Any(p=>p.name.EndsWith("Forearm")) && parts.Any(p=>p.name.EndsWith("Boot") || p.name.EndsWith("Foot") || p.name.EndsWith("Shin")),
                    "suit parts "+string.Join(" ",parts.Select(p=>p.name)));
                foreach(var part in parts)
                {
                    var mesh=Readable(part.sharedMesh);
                    made.Add(mesh);
                    var points=mesh.vertices;
                    var corners=mesh.triangles;
                    for(int i=0;i<points.Length;i++) points[i]=part.transform.TransformPoint(points[i]);
                    float gap=float.PositiveInfinity, low=float.PositiveInfinity;
                    var sole=Vector3.zero;
                    foreach(var p in points)
                    {
                        if(p.y<low) (low,sole)=(p.y,p);
                        if(Physics.Raycast(p,-machine.forward,out var ahead,3,1<<Probe)) gap=Mathf.Min(gap,ahead.distance);
                    }
                    int cuts=0;
                    float deep=0;
                    var into=new SortedDictionary<string,int>();
                    var first=Vector3.zero;
                    var near=new Bounds(points[0],Vector3.zero);
                    foreach(var p in points) near.Encapsulate(p);
                    if(made.OfType<GameObject>().Any(g=>g.GetComponent<MeshCollider>().bounds.Intersects(near)))
                    for(int i=0;i<corners.Length;i++)
                    {
                        var a=points[corners[i]];
                        var b=points[corners[i%3==2?i-2:i+1]];
                        var way=b-a;
                        float length=way.magnitude;
                        if(length<1e-5f || !Physics.Raycast(a,way/length,out var hit,length,1<<Probe)) continue;
                        if(cuts++==0) first=machine.InverseTransformPoint(hit.point);
                        into[hit.collider.name]=into.GetValueOrDefault(hit.collider.name)+1;
                        // How far the end behind the face it cuts lies under that face.
                        deep=Mathf.Max(deep,Mathf.Min(Mathf.Abs(Vector3.Dot(b-hit.point,hit.normal)),Mathf.Abs(Vector3.Dot(a-hit.point,hit.normal))));
                    }
                    // The test itself: the same box 20 mm deeper than its gap has to cut the printer.
                    if(FreightCase.IsCase(part.sharedMesh) && cuts==0 && float.IsFinite(gap))
                    {
                        var push=-machine.forward*(gap+.02f);
                        int caught=0;
                        for(int i=0;i<corners.Length;i++)
                        {
                            var a=points[corners[i]]+push;
                            var way=points[corners[i%3==2?i-2:i+1]]+push-a;
                            if(way.sqrMagnitude>1e-10f && Physics.Raycast(a,way.normalized,way.magnitude,1<<Probe)) caught++;
                        }
                        Require(caught>0,$"the box pushed 20 mm into the printer is caught, {caught} edges");
                    }
                    string deck="";
                    if(sole.y-game.transform.position.y<.2f && Physics.Raycast(sole+Vector3.up*.3f,Vector3.down,out var floor,1,Physics.DefaultRaycastLayers & ~(1<<Probe),QueryTriggerInteraction.Ignore) &&
                        floor.collider!=game.GetComponent<CharacterController>())
                        deck=FormattableString.Invariant($", sole {1000*(low-floor.point.y):F1} mm over {floor.collider.name}");
                    Load($"clearance {pose} {part.name}: {(cuts>0?$"CUTS {cuts} edges, {1000*deep:F1} mm, in {string.Join(" ",into)}, first {first:F3}":$"clear, printer ahead {1000*gap:F0} mm")}{deck}");
                }
            }
            finally
            {
                Physics.queriesHitBackfaces=back;
                foreach(var thing in made) UnityEngine.Object.DestroyImmediate(thing);
            }
        }

        // The hand hangs on the eye, so it is let go while the camera stands aside.
        static IEnumerator Beside(string label)
        {
            yield return new WaitForEndOfFrame();
            var machine=game.Goods.Machine;
            var body=game.transform.position;
            var front=machine.InverseTransformPoint(body);
            Load($"{label}: {front.z:F3} m from the back of the printer, {front.x:F3} aside, prompt '{game.Prompt}', says '{game.Message}'");
            Clearance(label);
            var middle=Vector3.Lerp(new Vector3(body.x,0,body.z),new Vector3(machine.position.x,0,machine.position.z),.4f)+Vector3.up*(body.y+.9f);
            // From whichever side of him has more room.
            float Room(Vector3 way) => Physics.SphereCast(middle,.12f,way,out var wall,2.3f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)?wall.distance:2.3f;
            var ways=new[]{machine.right,-machine.right}.SelectMany(s=>new[]{s,(s+machine.forward*.35f).normalized,(s+machine.forward*.7f).normalized});
            var side=ways.OrderByDescending(Room).First();
            float far=Room(side);
            Load($"{label}: camera {far:F2} m to the side");
            var mount=game.eyes.transform.Find("Hand instruments");
            mount.SetParent(null,true);
            try { yield return shot(label,middle+side*far,middle,Mathf.Clamp(2*Mathf.Atan(1.3f/far)*Mathf.Rad2Deg,40,95)); }
            finally { mount.SetParent(game.eyes.transform,true); }
        }

        static IEnumerator PrinterPickup()
        {
            Require(MakerPlaces.Of(game.Hull,out var pose),"the ship has a printer");
            var middle=pose.position+pose.up*.33f+pose.forward*.2f;
            foreach(var stance in new[]{"far","near"})
            {
                if(Box is { } old) typeof(CourierManifest).GetMethod("Remove",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(game.Manifest,new object[]{old.Slot});
                game.Pack.Stow();
                var front=pose.position+pose.forward*1.15f;
                Stand(new Vector3(front.x,.06f,front.z));
                yield return frames(20);
                game.Goods.Restore(new JourneyRecord { Printing=(int)Tool.Box, Printed=1 });
                yield return Aim(middle);
                // The panes open and the bed comes out before he steps up to it.
                yield return frames(120);
                if(stance=="near")
                {
                    press(new[]{Key.W});
                    for(int i=0;i<60;i++) { Look(middle); yield return frames(1); }
                    press(Array.Empty<Key>());
                    yield return frames(20);
                }
                yield return Aim(middle);
                yield return frames(10);
                yield return Beside("loads-printed-"+stance);
                yield return Aim(middle);
                yield return Tap(Key.E);
                Require(Box is { Stage:FreightStage.Carried },"the box is in the hands, "+game.Message);
                yield return frames(30);
                Snap("loads-hands-"+stance+"-eyes");
                yield return Beside("loads-hands-"+stance);
            }
        }
    }
}
#endif
