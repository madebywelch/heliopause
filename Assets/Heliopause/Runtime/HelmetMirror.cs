using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // A mirrored dome shows almost the whole sphere around it, so the picture
    // has to be the real one. One face of a cube is drawn at a time from the
    // most prominent helmet on screen, and every nearby helmet shares it.
    [DisallowMultipleComponent, DefaultExecutionOrder(480)]
    internal sealed class HelmetMirror : MonoBehaviour
    {
        const int Size=512;
        const float Open=40; // clear distance that counts as outdoors, in metres
        static readonly int LastId=Shader.PropertyToID("_DomeLast"), NextId=Shader.PropertyToID("_DomeNext"),
            EyeId=Shader.PropertyToID("_DomeEye"), LowId=Shader.PropertyToID("_DomeLow"),
            HighId=Shader.PropertyToID("_DomeHigh"), MixId=Shader.PropertyToID("_DomeMix"),
            RainId=Shader.PropertyToID("_DomeRain"), WearerId=Shader.PropertyToID("_DomeWearer"),
            ClothId=Shader.PropertyToID("_DomeCloth"), ShapeId=Shader.PropertyToID("_DomeShape"),
            SkyId=Shader.PropertyToID("_MirrorSky"), RestId=Shader.PropertyToID("_Rest"),
            ShoalId=Shader.PropertyToID("_MarineVisible");
        // Cube faces read left-handed, like Unity's own axes. A plain camera
        // turned to each side therefore needs no mirrored projection.
        static readonly (CubemapFace face,Vector3 ahead,Vector3 up)[] Faces=
        {
            (CubemapFace.PositiveX,Vector3.right,Vector3.up), (CubemapFace.NegativeX,Vector3.left,Vector3.up),
            (CubemapFace.PositiveZ,Vector3.forward,Vector3.up), (CubemapFace.NegativeZ,Vector3.back,Vector3.up),
            (CubemapFace.PositiveY,Vector3.up,Vector3.back), (CubemapFace.NegativeY,Vector3.down,Vector3.forward)
        };
        readonly Plane[] planes=new Plane[6];
        readonly Vector4[] eyes=new Vector4[2], lows=new Vector4[2], highs=new Vector4[2];
        readonly RenderTexture[] cubes=new RenderTexture[3];
        readonly UniversalRenderPipeline.SingleCameraRequest request=new();
        readonly List<(Light lamp,LightShadows mode)> lamps=new();
        // The wearer's shoulders from above, in the frame of their neck ring.
        readonly RenderTexture[] plan=new RenderTexture[2];
        CommandBuffer tailor;
        Expedition game;
        FloraField flora;
        WetMirror vanity;
        Camera lens;
        VolumeStack volumes;
        VolumeProfile plain;
        BubbleHelmet subject, dressed;
        Vector3 eye, low, high;
        internal int Drawn { get; private set; }
        int face, drawing, held, pictures;
        float due, blend, strength, period, clock, sewn;
        bool rehearsed;
        bool afar; // the picture belongs to somebody in the crowd
        int waited; // see WetMirror

        internal static void Install(Expedition game)
        {
            if(!QualitySettings.realtimeReflectionProbes || SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null) return;
            game.gameObject.AddComponent<HelmetMirror>().game=game;
        }

        void Start()
        {
            vanity=FindAnyObjectByType<WetMirror>();
            flora=game.weather.GetComponent<FloraField>();
        }

        void LateUpdate()
        {
            if(!game || game.Paused && !game.AtTitle || waited<3 && ++waited<3 || !Rehearsed() || game.AtTitle) return;
            float dt=Min(Time.unscaledDeltaTime,.05f);
            clock=Repeat(clock+dt,3600);
            Shader.SetGlobalVector(RainId,new Vector4(clock,0,0,0));
            var target=Prominent(out float size);
            // With nobody close, one slow picture still serves the whole crowd.
            var from=Vector3.zero;
            bool distant=!target && game.Throng?.Nearest(out from)==true;
            if(!target && !distant)
            {
                // Nothing is drawn and nothing is kept up to date.
                face=held=0;
                if(strength>0) Publish(0);
                return;
            }
            // Fill the first picture at once, then refresh by size on screen. The
            // cross-fade hides the rate, and a wearer who stands still needs less.
            period=distant ? 3 : Lerp(1.2f,.55f,InverseLerp(.02f,.14f,size));
            if(target && held>1 && (target.Eye-(Vector3)eyes[1]).sqrMagnitude<.01f) period*=1.8f;
            blend=Min(1,blend+dt/period);
            due=held==0 ? 1 : Min(2,due+dt*6/period);
            try
            {
                if(due>=1) { due-=1; Draw(target,from); }
                // The arms swing, so their picture is redrawn more often.
                if(target && ((sewn+=dt)>1/15f || target!=dressed)) Dress(target);
            }
            catch(Exception error)
            {
                Debug.LogWarning($"Helmet reflections disabled. {error.Message}",this);
                enabled=false;
                return;
            }
            Publish(held==0 ? 0 : Min(1,strength+dt*4));
        }

        // Draw one whole picture behind the title and throw it away. The first
        // use of a shader for a cube face takes far longer than a frame, and
        // that used to stop the game in front of the washroom mirror.
        bool Rehearsed()
        {
            if(rehearsed || BubbleHelmet.Worn.Count==0) return true;
            try
            {
                Draw(BubbleHelmet.Worn[0]);
                if(face>0) return false;
                Dress(BubbleHelmet.Worn[0]);
            }
            catch(Exception error)
            {
                Debug.LogWarning($"Helmet reflections disabled. {error.Message}",this);
                enabled=false;
            }
            held=Drawn=0;
            subject=dressed=null;
            return rehearsed=true;
        }

        // The largest helmet the player can see, in half screen heights.
        BubbleHelmet Prominent(out float size)
        {
            size=.02f;
            BubbleHelmet best=null;
            var view=game.eyes;
            if(!view.isActiveAndEnabled) return null;
            GeometryUtility.CalculateFrustumPlanes(view,planes);
            float scale=1/Tan(view.fieldOfView*.5f*Deg2Rad);
            var from=view.transform.position;
            foreach(var helmet in BubbleHelmet.Worn)
            {
                bool own=helmet.Dome.shadowCastingMode==ShadowCastingMode.ShadowsOnly;
                // The wearer meets their own helmet only in the vanity mirror.
                if(own && !(vanity && vanity.Reflecting && helmet.transform.IsChildOf(game.transform))) continue;
                if(!helmet.Dome.enabled || !own && !GeometryUtility.TestPlanesAABB(planes,helmet.Dome.bounds)) continue;
                var delta=helmet.Eye-from;
                float distance=delta.magnitude, seen=own ? .1f : .16f*scale/Max(.2f,distance);
                // Hold on to the current subject unless another is clearly larger.
                if(helmet==subject) seen*=1.25f;
                if(seen<=size || !own && !(Clear(from,delta) || Clear(from,delta+helmet.transform.up*.13f))) continue;
                size=seen;
                best=helmet;
            }
            return best;
        }

        // Stop short of the wearer's own collider.
        static bool Clear(Vector3 from,Vector3 delta)
        {
            float reach=delta.magnitude-.5f;
            return reach<=0 || !Physics.Raycast(from,delta,reach,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        }

        void Draw(BubbleHelmet target,Vector3 from=default)
        {
            if(!lens) Prepare();
            // A picture is finished by the helmet that began it.
            if(face==0 || afar==(bool)target || !afar && (!subject || !subject.isActiveAndEnabled)) Settle(target,from);
            var (side,ahead,up)=Faces[face];
            lens.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(ahead,up));
            lens.cullingMask=game.eyes.cullingMask & ~(1<<FloraField.Scenery);
            request.destination=cubes[drawing];
            request.face=side;
            // Open sky overhead looks the same from every point and hardly
            // changes, so most pictures take it from the one before.
            if(side==CubemapFace.PositiveY && held>0 && pictures%4!=0 && high.y-eye.y>=Open)
            {
                Graphics.CopyTexture(cubes[(drawing+cubes.Length-1)%cubes.Length],(int)side,0,cubes[drawing],(int)side,0);
                Advance();
                return;
            }
            var body=afar ? Array.Empty<MeshRenderer>() : subject.Wearer.GetComponentsInChildren<MeshRenderer>();
            // The request is synchronous. The wearer leaves the picture but keeps
            // a shadow on the ground, and a first-person player gets back the
            // helmet that others see.
            var modes=new ShadowCastingMode[body.Length];
            for(int i=0;i<body.Length;i++)
            {
                modes[i]=body[i].shadowCastingMode;
                if(modes[i]==ShadowCastingMode.On) body[i].shadowCastingMode=ShadowCastingMode.ShadowsOnly;
                else if(modes[i]==ShadowCastingMode.ShadowsOnly || body[i].forceRenderingOff) body[i]=null;
                else body[i].forceRenderingOff=true;
            }
            var rings=new ShadowCastingMode[BubbleHelmet.Worn.Count];
            var hidden=new BubbleHelmet[BubbleHelmet.Worn.Count];
            for(int i=0;i<hidden.Length;i++)
            {
                var other=BubbleHelmet.Worn[i];
                if(other==subject || other.Dome.shadowCastingMode!=ShadowCastingMode.ShadowsOnly) continue;
                hidden[i]=other;
                (other.Dome.shadowCastingMode,rings[i])=(ShadowCastingMode.On,other.Collar.shadowCastingMode);
                other.Collar.shadowCastingMode=ShadowCastingMode.On;
            }
            // Everything in a dome is small. Half the detail and the sun's nearest
            // shadows are enough. The lamps' own shadow maps cost more than all
            // the rest, and three cascades still fit the atlas the eyes use.
            var pipeline=UniversalRenderPipeline.asset;
            var (bias,reach,cascades)=(QualitySettings.lodBias,pipeline.shadowDistance,pipeline.shadowCascadeCount);
            QualitySettings.lodBias=.5f*bias;
            pipeline.shadowDistance=Min(reach,28);
            pipeline.shadowCascadeCount=Min(cascades,3);
            foreach(var (lamp,_) in lamps) if(lamp) lamp.shadows=LightShadows.None;
            // Fish are drawn into a picture that only fits the player's own view.
            float shoal=Shader.GetGlobalFloat(ShoalId);
            Shader.SetGlobalFloat(ShoalId,0);
            Shader.SetGlobalFloat(SkyId,1);
            try
            {
                if(flora) flora.Reflect(lens);
                game.Fauna?.Reflect(lens);
                game.Throng?.Reflect(lens);
                // A single camera request reuses the last camera's volumes, whose
                // screen space reflections need a target this camera lacks.
                var shared=VolumeManager.instance.stack;
                VolumeManager.instance.stack=volumes;
                try { RenderPipeline.SubmitRenderRequest(lens,request); }
                finally { VolumeManager.instance.stack=shared; }
            }
            finally
            {
                Shader.SetGlobalFloat(ShoalId,shoal);
                Shader.SetGlobalFloat(SkyId,0);
                QualitySettings.lodBias=bias;
                pipeline.shadowDistance=reach;
                pipeline.shadowCascadeCount=cascades;
                foreach(var (lamp,mode) in lamps) if(lamp) lamp.shadows=mode;
                for(int i=0;i<body.Length;i++)
                    if(body[i] && modes[i]==ShadowCastingMode.On) body[i].shadowCastingMode=modes[i];
                    else if(body[i]) body[i].forceRenderingOff=false;
                for(int i=0;i<hidden.Length;i++)
                    if(hidden[i]) (hidden[i].Dome.shadowCastingMode,hidden[i].Collar.shadowCastingMode)=(ShadowCastingMode.ShadowsOnly,rings[i]);
            }
            Drawn++;
            Advance();
        }

        // The wearer is left out of the cube, where they would sit at the wrong
        // depth and lag behind every step. The glass traces this plan instead.
        void Dress(BubbleHelmet target)
        {
            sewn=0;
            dressed=target;
            if(tailor==null)
            {
                tailor=new CommandBuffer{name="Wearer in the dome"};
                for(int i=0;i<plan.Length;i++)
                {
                    plan[i]=new RenderTexture(512,512,i==0?16:0,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear)
                    {
                        name="Wearer in the dome "+i,wrapMode=TextureWrapMode.Clamp,useMipMap=i==0,autoGenerateMips=false,
                        hideFlags=HideFlags.HideAndDontSave
                    };
                    if(!plan[i].Create()) throw new InvalidOperationException("Could not allocate the plan of the wearer");
                }
                Shader.SetGlobalTexture(ClothId,plan[0]);
                Shader.SetGlobalTexture(ShapeId,plan[1]);
            }
            var dome=target.Dome;
            tailor.Clear();
            tailor.SetRenderTarget(new RenderTargetIdentifier[]{plan[0],plan[1]},plan[0]);
            tailor.ClearRenderTarget(true,true,Color.clear);
            tailor.SetGlobalMatrix(WearerId,dome.sharedMaterial.GetMatrix(RestId)*dome.transform.worldToLocalMatrix);
            foreach(var part in target.Wearer.GetComponentsInChildren<MeshRenderer>())
            {
                if(part==dome || !part.enabled || part.forceRenderingOff) continue;
                var layers=part.sharedMaterials;
                for(int i=0;i<layers.Length;i++)
                    if(layers[i] && layers[i].FindPass("Relief") is >=0 and var pass) tailor.DrawRenderer(part,layers[i],i,pass);
            }
            tailor.GenerateMips(plan[0]);
            Graphics.ExecuteCommandBuffer(tailor);
        }

        void Advance()
        {
            if(++face<Faces.Length) return;
            face=0;
            pictures++;
            cubes[drawing].GenerateMips();
            (eyes[0],lows[0],highs[0])=(eyes[1],lows[1],highs[1]);
            (eyes[1],lows[1],highs[1])=(eye,low,high);
            blend=held==0 ? 1 : 0;
            held=Min(2,held+1);
            drawing=(drawing+1)%cubes.Length;
        }

        // All six faces share one point, even if the wearer walks on.
        void Settle(BubbleHelmet target,Vector3 from)
        {
            face=0;
            subject=target;
            afar=!target;
            eye=target ? target.Eye : from;
            lamps.Clear();
            foreach(var lamp in FindObjectsByType<Light>())
                if(lamp.type!=LightType.Directional && lamp.shadows!=LightShadows.None) lamps.Add((lamp,lamp.shadows));
            float Room(Vector3 axis,float limit) => Physics.Raycast(eye+axis*.2f,axis,out var hit,limit,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ? hit.distance+.2f : limit;
            low=eye-new Vector3(Room(Vector3.left,Open),Room(Vector3.down,4),Room(Vector3.back,Open));
            high=eye+new Vector3(Room(Vector3.right,Open),Room(Vector3.up,Open),Room(Vector3.forward,Open));
        }

        void Prepare()
        {
            volumes=VolumeManager.instance.CreateStack();
            VolumeManager.instance.Update(volumes,null,0);
            volumes.GetComponent<ScreenSpaceReflectionVolumeSettings>().mode.value=
                ScreenSpaceReflectionVolumeSettings.ReflectionMode.Disabled;
            lens=new GameObject("Helmet reflection"){hideFlags=HideFlags.HideAndDontSave}.AddComponent<Camera>();
            lens.enabled=false;
            lens.fieldOfView=90;
            lens.aspect=1;
            lens.nearClipPlane=.12f;
            lens.farClipPlane=1200; // the sky draws the land beyond
            lens.clearFlags=game.eyes.clearFlags;
            lens.backgroundColor=Color.black;
            lens.allowHDR=true;
            lens.allowMSAA=false;
            var data=lens.GetUniversalAdditionalCameraData();
            data.renderShadows=true;
            data.renderPostProcessing=data.requiresColorTexture=data.requiresDepthTexture=false;
            // Contact shading would draw the whole scene twice for a detail no
            // dome can show. Only this camera looks for volumes on its layer.
            lens.gameObject.layer=LayerMask.NameToLayer("Ignore Raycast");
            data.volumeLayerMask=1<<lens.gameObject.layer;
            for(int i=0;i<cubes.Length;i++)
            {
                cubes[i]=new RenderTexture(Size,Size,0,RenderTextureFormat.RGB111110Float,RenderTextureReadWrite.Linear)
                {
                    name="Helmet reflection "+i,dimension=TextureDimension.Cube,useMipMap=true,autoGenerateMips=false,
                    filterMode=FilterMode.Trilinear,hideFlags=HideFlags.HideAndDontSave
                };
                if(!cubes[i].Create()) throw new InvalidOperationException("Could not allocate a reflection cube");
            }
        }

        void Publish(float amount)
        {
            strength=amount;
            if(amount>0)
            {
                int next=(drawing+cubes.Length-1)%cubes.Length;
                Shader.SetGlobalTexture(NextId,cubes[next]);
                Shader.SetGlobalTexture(LastId,cubes[held>1 ? (next+cubes.Length-1)%cubes.Length : next]);
                Shader.SetGlobalVectorArray(EyeId,eyes);
                Shader.SetGlobalVectorArray(LowId,lows);
                Shader.SetGlobalVectorArray(HighId,highs);
            }
            Shader.SetGlobalVector(MixId,new Vector4(SmoothStep(0,1,blend),amount,Size*2/PI,dressed?1:0));
        }

        void OnDisable()
        {
            dressed=null;
            Publish(0);
            face=held=0;
            if(lens) Destroy(lens.gameObject);
            lens=null;
            if(volumes!=null) VolumeManager.instance.DestroyStack(volumes);
            volumes=null;
            tailor?.Release();
            tailor=null;
            foreach(var set in new[]{cubes,plan})
                for(int i=0;i<set.Length;i++)
                {
                    if(!set[i]) continue;
                    set[i].Release();
                    Destroy(set[i]);
                    set[i]=null;
                }
        }
    }
}
