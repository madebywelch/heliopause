using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // Every small fitting cost one draw in each lamp and each sun cascade that
    // reached it, and the ship has hundreds. Now the fittings of one drawer, one
    // stair or one stretch of deck cast as a single mesh that rides along with
    // them. The skin and the engines still cast alone, since they dent.
    sealed class HullShade
    {
        // A large casting is worth testing against each lamp by itself.
        const int Small=8000;
        const float Stretch=2.5f;
        readonly List<Mesh> meshes=new();
        readonly List<(KestrelModel.Part part,Transform shade,uint casts)> merged=new();

        // Build this after the rigs have taken their own parts off the hull.
        internal HullShade(KestrelModel model)
        {
            var hull=model.transform;
            var groups=new Dictionary<(uint casts,Transform mount,int stretch),List<KestrelModel.Part>>();
            foreach(var part in model.Parts)
            {
                if(!Joins(model,part)) continue;
                var mount=part.Transform.parent;
                int stretch=mount!=hull ? 0 : Mathf.FloorToInt((part.Bounds.center.z+20)/Stretch);
                var key=((uint)part.Renderer.renderingLayerMask,mount,stretch);
                if(!groups.TryGetValue(key,out var group)) groups.Add(key,group=new());
                group.Add(part);
            }
            foreach(var ((casts,mount,_),group) in groups)
            {
                if(group.Count<2) continue;
                var shade=Add(group,mount,casts);
                foreach(var part in group)
                {
                    merged.Add((part,shade,casts));
                    part.Renderer.renderingLayerMask=HullFinish.Merged;
                }
            }
        }

        // Everything aft of the engine room door is another part on a Sounder.
        // A guest there hides ours, so those keep their own shadows.
        static bool Joins(KestrelModel model,KestrelModel.Part part)
        {
            var renderer=part.Renderer;
            return renderer.enabled && renderer.shadowCastingMode!=ShadowCastingMode.Off && !model.Replaces(part) &&
                (renderer.renderingLayerMask&~(HullFinish.Lamplit|HullFinish.Sunlit))==0 && part.Mesh.GetIndexCount(0)<3*Small &&
                HullFinish.Site(part.Material) is HullFinish.Place.Cabin or HullFinish.Place.Entry &&
                (part.Bounds.max.z>-5.4f || part.Name.StartsWith("Kestrel moving Bay",System.StringComparison.Ordinal));
        }

        Transform Add(List<KestrelModel.Part> group,Transform mount,uint casts)
        {
            var points=new List<Vector3>();
            var normals=new List<Vector3>();
            var faces=new List<int>();
            var some=new List<Vector3>();
            foreach(var part in group)
            {
                int first=points.Count;
                part.Mesh.GetVertices(some);
                points.AddRange(some);
                part.Mesh.GetNormals(some);
                normals.AddRange(some);
                foreach(int index in part.Mesh.GetIndices(0)) faces.Add(first+index);
            }
            var mesh=new Mesh { name="Hull shade", indexFormat=points.Count>ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(points);
            mesh.SetNormals(normals);
            mesh.SetIndices(faces,MeshTopology.Triangles,0);
            mesh.UploadMeshData(true);
            meshes.Add(mesh);
            var shade=new GameObject("Hull shade").transform;
            shade.SetParent(mount,false);
            var pose=group[0].Transform;
            shade.SetLocalPositionAndRotation(pose.localPosition,pose.localRotation);
            shade.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=shade.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=group[0].Renderer.sharedMaterial;
            renderer.shadowCastingMode=ShadowCastingMode.ShadowsOnly;
            renderer.renderingLayerMask=casts;
            return shade;
        }

        internal int Count => merged.Count;
        internal int Draws => meshes.Count;

        // A part that moves on its own would leave its shadow behind.
        internal bool Still
        {
            get
            {
                foreach(var (part,shade,_) in merged)
                    if(part.Transform.parent!=shade.parent || (part.Transform.localPosition-shade.localPosition).sqrMagnitude>1e-8f ||
                        Quaternion.Angle(part.Transform.localRotation,shade.localRotation)>.05f) return false;
                return merged.Count>0;
            }
        }

        internal void Dispose()
        {
            foreach(var (part,shade,casts) in merged)
            {
                if(part.Renderer) part.Renderer.renderingLayerMask=casts;
                if(shade) Object.Destroy(shade.gameObject);
            }
            foreach(var mesh in meshes) if(mesh) Object.Destroy(mesh);
        }
    }
}
