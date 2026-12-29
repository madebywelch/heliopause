using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // Four straps from the frame of a parked vehicle to the rails in the floor of the
    // Dray, the front pair pulling forward and the rear pair aft. Only whether it is
    // lashed is known. Where the straps end follows from where it stands.
    sealed class VehicleLash
    {
        // How far along the ship a strap runs, and the least it runs across. A strap
        // straight down holds nothing sideways and would go through a wheel.
        const float Along=.6f, Across=.25f;
        readonly VehicleModel model;
        readonly GameObject band;
        readonly Mesh mesh;
        readonly CaseLash.Fittings[] fittings;
        readonly List<Vector3> points=new(), normals=new();
        readonly List<int> faces=new();
        (Vector3 at,Quaternion turn,Vector3 sway,Quaternion lean) laid;

        internal VehicleLash(VehicleModel model)
        {
            this.model=model;
            mesh=new Mesh { name="Vehicle lashing" };
            band=new GameObject(mesh.name);
            band.transform.SetParent(model.Root,false);
            band.AddComponent<MeshFilter>().sharedMesh=mesh;
            band.AddComponent<MeshRenderer>().sharedMaterial=CaseLash.Web;
            fittings=new CaseLash.Fittings[2*model.Spec.Lashing.Length];
            for(int i=0;i<fittings.Length;i++) fittings[i]=new CaseLash.Fittings(band.transform);
        }

        internal void Show(bool taut)
        {
            if(band.activeSelf!=taut) band.SetActive(taut);
            if(!taut) return;
            // The frame moves on its springs while the hooks in the floor stay.
            var now=(model.Root.localPosition,model.Root.localRotation,model.Body.localPosition,model.Body.localRotation);
            if(mesh.vertexCount>0 && now==laid) return;
            laid=now;
            Lay();
        }

        internal void Dispose()
        {
            if(band) { band.SetActive(false); Object.Destroy(band); }
            Object.Destroy(mesh);
        }

        void Lay()
        {
            points.Clear(); normals.Clear(); faces.Clear();
            var (at,turn,sway,lean)=laid;
            var local=Quaternion.Inverse(turn);
            int i=0;
            foreach(var hook in model.Spec.Lashing)
                for(int side=-1;side<=1;side+=2)
                {
                    var frame=sway+lean*new Vector3(side*hook.x,hook.y,hook.z);
                    var (floor,pull)=Floor(at+turn*frame,at);
                    var parts=fittings[i++];
                    parts.Claws[0].SetLocalPositionAndRotation(local*(floor-at),local*Quaternion.LookRotation(Vector3.forward*pull));
                    Strap(parts,frame,local*(floor+Vector3.up*CaseLash.Pin-at),local*Vector3.up);
                }
            mesh.Clear();
            mesh.SetVertices(points);
            mesh.SetNormals(normals);
            mesh.SetUVs(0,new Vector2[points.Count]);
            mesh.SetTriangles(faces,0);
            mesh.RecalculateBounds();
        }

        // The nearest rail on the outer side of the hook, in ship axes. Against the wall
        // there is none left, and the strap goes to the last one.
        static (Vector3 floor,float pull) Floor(Vector3 hook,Vector3 middle)
        {
            float outward=hook.x<middle.x ? -1 : 1, rail=float.PositiveInfinity;
            foreach(float x in CaseLash.Rails)
                if((x-hook.x)*outward>=Across && Abs(x-hook.x)<Abs(rail-hook.x)) rail=x;
            if(float.IsInfinity(rail)) rail=outward<0 ? CaseLash.Rails[0] : CaseLash.Rails[^1];
            float pull=hook.z<middle.z ? 1 : -1;
            float z=CaseLash.AtRung(hook.z-pull*Along,pull);
            return (new Vector3(rail,0,z),pull);
        }

        void Strap(CaseLash.Fittings parts,Vector3 frame,Vector3 pin,Vector3 up)
        {
            var way=(frame-pin).normalized;
            var wide=Vector3.Cross(way,up).normalized;
            if(wide==Vector3.zero) wide=Vector3.Cross(way,Vector3.right).normalized;
            var over=Vector3.Cross(wide,way);
            var down=Quaternion.LookRotation(-way,over);
            // The frame claw bites into the frame with its pin pointing out along the strap.
            parts.Claws[1].SetLocalPositionAndRotation(frame,Quaternion.LookRotation(over,-way));
            var top=frame-way*CaseLash.Pin;
            parts.Shanks[0].SetLocalPositionAndRotation(pin,Quaternion.LookRotation(way,over));
            parts.Shanks[1].SetLocalPositionAndRotation(top,down);
            parts.Lever.SetLocalPositionAndRotation(pin+way*CaseLash.Ratchet,down);
            var from=pin+way*CaseLash.Shank;
            var to=top-way*CaseLash.Shank;
            for(int k=0;k<4;k++)
            {
                // Round the band: its upper face, one edge, the lower face, the other edge.
                var face=k switch { 0=>over, 1=>wide, 2=>-over, _=>-wide };
                var edge=Vector3.Cross(way,face)*((k&1)==0 ? CaseLash.Half : CaseLash.Thick*.5f);
                var lift=face*((k&1)==0 ? CaseLash.Thick*.5f : CaseLash.Half);
                int n=points.Count;
                points.Add(from+lift-edge); points.Add(from+lift+edge); points.Add(to+lift+edge); points.Add(to+lift-edge);
                for(int i=0;i<4;i++) normals.Add(face);
                bool front=Vector3.Dot(Vector3.Cross(points[n+1]-points[n],points[n+2]-points[n]),face)>0;
                foreach(int i in front ? new[]{ 0,1,2,0,2,3 } : new[]{ 0,2,1,0,3,2 }) faces.Add(n+i);
            }
        }
    }
}
