using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    sealed partial class TurnstoneModel
    {
        // Peer skins usually share meshes and paint. A working drill changes
        // the mesh ranges on its drums, the hose and the liquid material.
        // Sharing these would make another pilot's rig follow our own.
        internal sealed class WellCopy : IDisposable
        {
            readonly Dictionary<(string,Held),List<GameObject>> loads=new();
            readonly List<(Mesh mesh,int count,int side)> stock=new();
            readonly List<MeshRenderer> liquidSkins=new();
            readonly Material fluid;
            readonly TurnstoneHose line;
            int hoseState=-1,revision=-1;

            internal WellCopy(TurnstoneModel source,ShipRig ship,Dictionary<MeshRenderer,MeshRenderer> copies)
            {
                var hose=source.hose.Skin;
                line=new TurnstoneHose(ship.Works,copies[hose].sharedMaterial);
                line.Skin.enabled=false;
                var mesh=line.Skin.GetComponent<MeshFilter>().sharedMesh;
                var original=hose.GetComponent<MeshFilter>().sharedMesh;
                var racks=new Dictionary<Mesh,(int one,int side)>();
                foreach(var rack in source.racks) racks.Add(rack.mesh,(rack.one,rack.drum));
                foreach(var copy in copies)
                {
                    var skin=copy.Key;
                    if(skin.name!="Pipe" && skin!=hose) continue;
                    var filter=copy.Value.GetComponent<MeshFilter>();
                    if(filter.sharedMesh==original) filter.sharedMesh=mesh;
                    else if(racks.TryGetValue(filter.sharedMesh,out var rack))
                    {
                        var own=Instantiate(filter.sharedMesh);
                        filter.sharedMesh=own;
                        stock.Add((own,rack.one,rack.side));
                    }
                }
                foreach(var pair in source.carried)
                {
                    var shapes=loads[pair.Key]=new();
                    foreach(var part in pair.Value)
                        if(copies.TryGetValue(part.GetComponent<MeshRenderer>(),out var copy)) shapes.Add(copy.gameObject);
                    Hold(pair.Key.place,pair.Key.place=="Drum starboard"?Held.Head:Held.Nothing);
                }
                fluid=new Material(source.liquid);
                foreach(var part in source.wet)
                    if(copies.TryGetValue((MeshRenderer)part,out var copy))
                    {
                        copy.sharedMaterial=fluid;
                        liquidSkins.Add(copy);
                        copy.gameObject.SetActive(false);
                    }
                Pipes(76);
                Draw(ship);
            }

            internal void Draw(ShipRig ship)
            {
                if(revision==ship.Works.Revision) return;
                revision=ship.Works.Revision;
                line.Draw();
                float on=ship.Works["well hose"];
                int state=on<=0 ? 0 : on>=1 ? 1 : 2;
                if(hoseState==state) return;
                hoseState=state;
                if(loads.TryGetValue(("Well hose",Held.Nothing),out var down)) foreach(var part in down) part.SetActive(state==1);
                if(loads.TryGetValue(("Well hose stowed",Held.Nothing),out var up)) foreach(var part in up) part.SetActive(state==0);
            }

            internal void Pipes(int count)
            {
                foreach(var (mesh,one,side) in stock)
                    mesh.SetSubMesh(0,new SubMeshDescriptor(0,one*((count+1-side)/2)),MeshUpdateFlags.DontRecalculateBounds);
            }

            internal void Hold(string place,Held load)
            {
                foreach(var piece in loads)
                    if(piece.Key.Item1==place)
                        foreach(var part in piece.Value) part.SetActive(piece.Key.Item2==load);
            }

            internal void Flow(Color color,float front,float speed,float dt)
            {
                foreach(var part in liquidSkins) part.gameObject.SetActive(front>0);
                if(front<=0) return;
                fluid.SetColor("_BaseColor",color);
                fluid.SetFloat("_Front",front);
                fluid.SetFloat("_Run",Mathf.Repeat(fluid.GetFloat("_Run")+speed*dt,64));
            }

            public void Dispose()
            {
                line.Dispose();
                Destroy(fluid);
                foreach(var (mesh,_,_) in stock) Destroy(mesh);
            }
        }
    }
}
