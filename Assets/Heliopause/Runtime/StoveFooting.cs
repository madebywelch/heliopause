using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class FloraField
    {
        // Colliders live only within walking reach. Keep an individual shell
        // under a planted boot while neighbouring plants enter or leave.
        internal const string CushionName="Stovecushion";
        Mesh cushionShell;
        Dictionary<(int x,int z,int site),MeshCollider> underfoot=new(),adjacent=new();
        readonly Stack<MeshCollider> spareCushions=new();

        void SupportCushions(Vector3 camera)
        {
            if(world==2)
            {
                var layer=layers[1];
                int x=(int)Math.Floor((east+camera.x)/layer.side),z=(int)Math.Floor((north+camera.z)/layer.side);
                for(int i=x-1;i<=x+1;i++)
                for(int j=z-1;j<=z+1;j++)
                {
                    var patch=layer.At(i,j);
                    if(patch.x!=i || patch.z!=j) continue;
                    var offset=new Vector3((float)(i*(double)layer.side-east),-height,(float)(j*(double)layer.side-north));
                    foreach(ref readonly var plant in patch.plants[..patch.count])
                    {
                        var root=plant.root+offset;
                        if((root-camera).sqrMagnitude>144) continue;
                        var key=(i,j,plant.site);
                        if(!underfoot.Remove(key,out var shape) && !spareCushions.TryPop(out shape))
                        {
                            if(!cushionShell) cushionShell=FloraGeometry.StoveShell();
                            shape=new GameObject(CushionName).AddComponent<MeshCollider>();
                            shape.transform.SetParent(forest,false);
                            shape.sharedMesh=cushionShell;
                        }
                        shape.transform.SetLocalPositionAndRotation(root,plant.rotation);
                        shape.transform.localScale=Vector3.one*plant.scale;
                        shape.enabled=true;
                        adjacent.Add(key,shape);
                    }
                }
            }
            foreach(var shape in underfoot.Values)
            {
                shape.enabled=false;
                spareCushions.Push(shape);
            }
            underfoot.Clear();
            (underfoot,adjacent)=(adjacent,underfoot);
        }
    }
}
