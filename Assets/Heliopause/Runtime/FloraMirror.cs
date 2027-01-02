using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    public sealed partial class FloraField
    {
        // Plants for the player's eyes are culled to that view. They sit on a
        // layer of their own, which every camera sees except a helmet reflection.
        internal const int Scenery=21;

        // A mirrored dome faces the viewer, so it shows the plants behind them.
        // Submit those to the reflection camera alone. The picture then does not
        // depend on where the player looks, and the main view does not pay.
        internal int Reflect(Camera lens)
        {
            if(!forest || !forest.gameObject.activeSelf || Nursed) return 0;
            int shown=0;
            var inverse=forest.rotation;
            var eye=game.Rotation*lens.transform.position;
            var cone=new PlantView(game.Rotation*lens.transform.rotation,lens.fieldOfView,lens.aspect);
            var plain=farParams;
            plain.layer=0;
            plain.camera=lens;
            var casting=plain;
            casting.shadowCastingMode=ShadowCastingMode.On;
            for(int species=0;species<layers.Length;species++)
            {
                var layer=layers[species];
                // Everything is small in a dome. Only what stands close, where
                // its shadow falls in the picture too, needs the middle mesh.
                var (reach,close,margin)=species switch
                {
                    0=>(170f,26f,35f), 1=>(55f,9f,5f), 2=>(28f,0f,2.4f), 3=>(17f,0f,1.6f), _=>(9f,0f,1.6f)
                };
                foreach(var patch in layer.patches)
                {
                    if(patch.count==0) continue;
                    var offset=new Vector3((float)(patch.x*(double)layer.side-east),-height,
                        (float)(patch.z*(double)layer.side-north));
                    float x=eye.x-offset.x, z=eye.z-offset.z;
                    x-=Mathf.Clamp(x,0,layer.side);
                    z-=Mathf.Clamp(z,0,layer.side);
                    if(x*x+z*z>=reach*reach) continue;
                    var plants=patch.plants;
                    for(int i=0;i<patch.count;i++)
                    {
                        ref var plant=ref plants[i];
                        if(plant.shy && Shy.Hidden(in plant,in sun,game.EcologyTime)>.3f) continue;
                        var p=plant.root+offset;
                        var delta=p-eye;
                        float square=delta.sqrMagnitude;
                        if(square>=reach*reach || !cone.Visible(delta,square,margin,close*close)) continue;
                        bool near=square<close*close;
                        int lod=near?1:2;
                        float weight=1-Blend(.8f,1,Mathf.Sqrt(square)/reach);
                        if(weight<=0) continue;
                        int slot=plant.Model*3+lod;
                        var batch=batches[slot];
                        var turn=plant.rotation;
                        var scale=Vector3.one*plant.scale;
                        var life=plant.Life(species,(int)plant.ecology.Mutation);
                        if(species==0)
                        {
                            if(fallen.Count!=0 && fallen.TryGetValue((world,seed,patch.x*layer.rows+plant.site%layer.rows,
                                patch.z*layer.rows+plant.site/layer.rows),out var fall))
                            {
                                if(world==0)
                                {
                                    if(!cutsReady[plant.Model]) continue;
                                    CutBatch(TreeSlots+slot).Add(Matrix4x4.TRS(inverse*p,inverse*fall.initial,scale),
                                        near?-weight:weight,plant.brush,life,near?casting:plain);
                                    batch=CutBatch(slot);
                                }
                                fall.Pose(ref p,ref turn);
                            }
                            else if(Solid(in plant) is FloraTrunk trunk) turn=trunk.Flex*turn;
                        }
                        if(!batch.mesh) batch.mesh=Build(plant.Model,lod);
                        batch.Add(Matrix4x4.TRS(inverse*p,inverse*turn,scale),near?-weight:weight,plant.brush,
                            life,near?casting:plain);
                        shown++;
                    }
                }
            }
            for(int i=0;i<batches.Length;i++) batches[i].Flush(i%3==1?casting:plain);
            for(int i=0;i<cutWillows.Length;i++) cutWillows[i]?.Flush(i%3==1?casting:plain);
            return shown;
        }
    }
}
