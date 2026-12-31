using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // Only the visible water samples this depth-tested layer. It never draws
    // over a bulkhead, an exposed beach or the silhouette of a passing hull.
    internal sealed partial class MarineModels : System.IDisposable
    {
        sealed class Batch
        {
            internal readonly Mesh mesh;
            internal readonly MaterialPropertyBlock props=new();
            internal readonly Matrix4x4[] pose=new Matrix4x4[MarineField.Capacity];
            internal readonly Vector4[] swim=new Vector4[MarineField.Capacity];
            internal int count;
            internal Batch(MarineSpecies species) => mesh=Build(species);
        }

        static readonly int Layer=Shader.PropertyToID("_MarineLayer");
        static readonly int Live=Shader.PropertyToID("_MarineVisible");
        readonly Batch[] species=new Batch[6];
        Material skin;
        RenderTexture layer;
        CommandBuffer pass;
        int total;

        public void Draw(in MarineContact animal)
        {
            var group=species[(int)animal.Species+(animal.Stranded?3:0)]??=new Batch(animal.Species);
            int slot=group.count++;
            group.pose[slot]=Matrix4x4.TRS(animal.Position,Quaternion.LookRotation(animal.Forward,animal.Up),
                Vector3.one*animal.Scale);
            group.swim[slot]=new(animal.Phase,animal.Depth,(int)animal.Species,(animal.Id&65535)/65535f);
            total++;
        }

        public void Hide()
        {
            Shader.SetGlobalFloat(Live,0);
            if(total==0) return;
            foreach(var group in species) if(group!=null) group.count=0;
            total=0;
        }

        public void Flush(Expedition game,SeaState waves)
        {
            if(total==0) { Hide(); return; }
            var camera=game.eyes;
            if(!skin)
            {
                // The asset preserves the instanced variant in player builds.
                skin=new Material(Resources.Load<Material>("ShoalSkin"))
                    {hideFlags=HideFlags.HideAndDontSave};
                pass=new CommandBuffer{name="Marine life"};
            }
            var eye=camera.transform.position;
            var pose=Quaternion.Inverse(game.Rotation);
            var light=pose*game.Sun.Direction;
            float sun=Mathf.Clamp01(game.Sun.Brightness*game.Sun.Visibility);
            skin.SetVector("_SeaEye",eye);
            skin.SetVector("_SeaLight",new Vector4(light.x,light.y,light.z,sun));
            skin.SetVector("_SeaUp",pose*Vector3.up);
            var observer=game.Rotation*eye;
            float altitude=game.Local.Position.y+observer.y;
            bool underwater=OceanWorld.HasSea(OceanWorld.World) && altitude<5 && altitude<waves.Surface(observer)-OpenOcean.Draft;
            skin.SetFloat("_Immersed",underwater?1:0);
            bool layerNeeded=!underwater && (species[0]?.count>0 || species[1]?.count>0 || species[2]?.count>0);
            if(layerNeeded)
            {
                // Keep the depth buffer separate from the cockpit's opaque
                // capture. The surface shader attenuates the measured distance
                // through the water, including light lost to foam and glints.
                int width=Mathf.Clamp(camera.pixelWidth,480,1440);
                int height=Mathf.Clamp(Mathf.RoundToInt(width/camera.aspect),256,1440);
                if(!layer || layer.width!=width || layer.height!=height)
                {
                    if(layer) Object.Destroy(layer);
                    layer=new RenderTexture(width,height,24,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear)
                        {name="Submerged colour and range",hideFlags=HideFlags.HideAndDontSave,wrapMode=TextureWrapMode.Clamp};
                    layer.Create();
                }
                skin.SetMatrix("_ShoalVP",GL.GetGPUProjectionMatrix(camera.projectionMatrix,true)*camera.worldToCameraMatrix);
                pass.Clear();
                pass.SetRenderTarget(layer);
                pass.ClearRenderTarget(true,true,Color.clear);
            }
            for(int i=0;i<species.Length;i++)
            {
                var group=species[i];
                if(group==null || group.count==0) continue;
                group.props.SetVectorArray("_Swim",group.swim);
                // Beaches have no water pass to composite the swimmer.
                if(i>=3) group.props.SetFloat("_Immersed",2);
                if(underwater || i>=3)
                {
                    var options=new RenderParams(skin){matProps=group.props,shadowCastingMode=ShadowCastingMode.Off,
                        lightProbeUsage=LightProbeUsage.Off};
                    Graphics.RenderMeshInstanced(options,group.mesh,0,group.pose,group.count);
                }
                else pass.DrawMeshInstanced(group.mesh,0,skin,0,group.pose,group.count,group.props);
                group.count=0;
            }
            if(layerNeeded)
            {
                Graphics.ExecuteCommandBuffer(pass);
                Shader.SetGlobalTexture(Layer,layer);
            }
            Shader.SetGlobalFloat(Live,layerNeeded?1:0);
            total=0;
        }

        public void Dispose()
        {
            Hide();
            Shader.SetGlobalTexture(Layer,Texture2D.blackTexture);
            pass?.Release();
            if(skin) Object.Destroy(skin);
            if(layer) Object.Destroy(layer);
            foreach(var group in species) if(group!=null) Object.Destroy(group.mesh);
        }
    }
}
