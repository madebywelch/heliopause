using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // Draws every land animal, and answers where its feet belong. All
    // dimensions are metres in a neutral stance.
    internal sealed class FaunaModels
    {
        static readonly int Relief=Shader.PropertyToID("_HideRelief");
        // Reading a creature takes longer than a frame. Start them all now so
        // none is unpacked when an animal first appears.
        readonly FaunaRig[] rigs;

        // Standalone views can draw a rig in the landscape without a FaunaField.
        internal FaunaModels() : this(Object.FindAnyObjectByType<Expedition>()) {}

        internal FaunaModels(Expedition game)
        {
            var batch=new FaunaRig.Batch();
            rigs=Array.ConvertAll(FaunaBuild.All,build=>build==null?null:new FaunaRig(build,game,batch));
        }

        Vector3? viewer;
        float zoom=1,focalPixels;
        RenderTexture relief;
        Mesh cube;
        Material shade;
        Matrix4x4[] shadows;
        int shadowCount;

        internal static FaunaBuild Build(int species) => FaunaBuild.All[species];

        // Tileable coat, scale and leather relief, 0.36 m across. Red and green
        // hold the slope so that distant mips flatten instead of sparkling.
        void BakeRelief()
        {
            const int size=1024, layers=3;
            if(!relief)
                relief=new RenderTexture(size,size,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear) {
                    name="Hide relief",hideFlags=HideFlags.HideAndDontSave,dimension=TextureDimension.Tex2DArray,
                    volumeDepth=layers,useMipMap=true,autoGenerateMips=false,wrapMode=TextureWrapMode.Repeat,
                    filterMode=FilterMode.Trilinear,anisoLevel=4
                };
            relief.Create();
            var prior=RenderTexture.active;
            var brush=rigs[0].Material;
            int pass=brush.FindPass("Relief");
            var props=new MaterialPropertyBlock();
            using var draw=new CommandBuffer{name="Hide relief"};
            for(int i=0;i<layers;i++)
            {
                props.SetFloat("_Layer",i);
                draw.SetRenderTarget(relief,0,CubemapFace.Unknown,i);
                draw.DrawProcedural(Matrix4x4.identity,brush,pass,MeshTopology.Triangles,3,1,props);
            }
            draw.GenerateMips(relief);
            Graphics.ExecuteCommandBuffer(draw);
            RenderTexture.active=prior;
            Shader.SetGlobalTexture(Relief,relief);
        }

        internal int Opened { get; private set; }
        internal bool OpenNext()
        {
            if(Opened==rigs.Length || !rigs[Opened].Read) return false;
            rigs[Opened++].MeshAt(0);
            return true;
        }

        // A sleeper can be the only animal about, as in a hold between two worlds.
        internal FaunaRig Sleeping(int species)
        {
            if(!relief || !relief.IsCreated()) BakeRelief();
            return rigs[species];
        }

        public Bounds RestBounds(int species)
        {
            rigs[species].MeshAt(0);
            return rigs[species].Rest;
        }
        public Mesh MeshFor(int species,bool detailed) => rigs[species].MeshAt(detailed?0:2);

        static readonly float[] ManeArea={46.55f,85.76f,179.73f}; // mm², fine to coarse

        // Animals choose their level of detail by distance from this camera.
        public void Look(Camera eye)
        {
            viewer=eye.transform.position;
            float tangent=Mathf.Tan(.5f*Mathf.Deg2Rad*eye.fieldOfView);
            zoom=tangent/Mathf.Tan(30*Mathf.Deg2Rad);
            float scale=UniversalRenderPipeline.asset?.renderScale??1;
            focalPixels=.5f*eye.scaledPixelHeight*scale/tangent;
        }

        public void Draw(in FaunaContact animal,bool detailed) => Draw(animal,detailed,Time.time);

        public void Draw(in FaunaContact animal,bool detailed,float seconds)
        {
            var scale=Vector3.one*animal.Scale;
            // A body trapped under a hull is pressed to the room that remains.
            if(animal.Dead && animal.Clearance>0)
                scale.y=Mathf.Min(scale.y,animal.Clearance/Build(animal.Species).Height);
            var pose=Matrix4x4.TRS(animal.Position,Facing(in animal),scale);
            var build=Build(animal.Species);
            float distance=viewer is {} eye?(eye-animal.Position).magnitude:0;
            float metres=distance*zoom/(animal.Scale*build.Bulk);
            int level=Mathf.Max(FaunaRig.LevelAt(metres),detailed?0:2);
            int mane=level;
            if(animal.Species==FaunaKinds.Reedhart && level<3)
            {
                // Square pixels face on = median FAN1 area in m² * (focal pixels / distance)².
                // Keep the body and its shadow on their usual schedule.
                float pixels=focalPixels*animal.Scale;
                float area=distance*distance*2e6f;
                while(mane<3 && area>ManeArea[mane]*pixels*pixels) mane++;
            }
            rigs[animal.Species].Draw(in animal,pose,level,seconds,mane,metres);

            // At a few millimetres high the belly can disappear into the sun's
            // shadow bias. Fit a soft footprint to the chest and head at rest.
            if(build.Size>.05f || animal.Leap>0 || animal.Grip>0 || level>=3) return;
            shadows??=new Matrix4x4[FaunaRig.Slots];
            if(shadowCount==shadows.Length) return;
            float back=build.Chest.z-build.Girth.z;
            float front=Mathf.Max(build.Chest.z+build.Girth.z,build.Head.z+build.Cranium.z);
            var centre=new Vector3(0,0,(back+front)*.5f);
            var extent=new Vector3(3.6f*build.Girth.x,build.Girth.y,1.55f*(front-back));
            shadows[shadowCount++]=pose*Matrix4x4.TRS(centre,Quaternion.identity,extent);
        }

        static Quaternion Facing(in FaunaContact a) =>
            Quaternion.LookRotation(Vector3.ProjectOnPlane(a.Forward,a.Normal),a.Normal);

        // Where a point of the sculpt is on an animal that this frame has drawn.
        internal bool Carried(in FaunaContact a,int bone,ref Vector3 point)
        {
            if(!rigs[a.Species].Carried(a.Id,bone,ref point)) return false;
            point=a.Position+Facing(in a)*(point*a.Scale);
            return true;
        }

        // A figure in a distant herd. It wears one of a few poses that its whole
        // species shares.
        internal void DrawFar(int species,uint id,float scale,Vector3 position,Quaternion facing,int pose,float young,float old) =>
            rigs[species].DrawFar(id,Matrix4x4.TRS(position,facing,Vector3.one*scale),pose,young,old);

        // Name a camera to draw for a helmet reflection and nobody else.
        public void Flush(Camera mirror=null)
        {
            if(!relief || !relief.IsCreated()) BakeRelief();
            foreach(var rig in rigs) rig?.Flush(mirror);
            if(shadowCount>0 && !mirror)
            {
                if(!shade)
                {
                    cube=Resources.GetBuiltinResource<Mesh>("Cube.fbx");
                    shade=new Material(Resources.Load<Shader>("FaunaShade")) {hideFlags=HideFlags.HideAndDontSave,enableInstancing=true};
                }
                var draw=new RenderParams(shade) {layer=FloraField.Scenery,lightProbeUsage=LightProbeUsage.Off};
                Graphics.RenderMeshInstanced(draw,cube,0,shadows,shadowCount);
            }
            shadowCount=0;
            if(!mirror) foreach(var rig in rigs) if(rig!=null && rig.Prepare()) break;
        }

        public void Dispose()
        {
            foreach(var rig in rigs) rig?.Dispose();
            if(shade) Object.Destroy(shade);
            if(relief) Object.Destroy(relief);
        }

        // Read from the feet of the sculpts in Tools/Blender/fauna.
        public static Vector3 Foot(int species,int index)
        {
            var foot=Build(species).Feet[index/2];
            if((index&1)==0) foot.x=-foot.x;
            return foot;
        }

        // Translation and ground support belong to the field. Preserve the
        // contact pose, roll over the lower flank, then let the neck settle.
        internal static Vector4 Collapse(in FaunaContact a)
        {
            float side=Mathf.Abs(a.Impact.x)>.25f?Mathf.Sign(a.Impact.x):(a.Id%2==0?1:-1);
            float time=a.DeathTime*Mathf.Lerp(1,1.32f,Mathf.Clamp01(a.Impact.magnitude/6.5f));
            float fold=Mathf.SmoothStep(0,1,time/.38f);
            float t=Mathf.Clamp01(time/.49f);
            float rebound=Mathf.Clamp01((time-.49f)/.19f);
            float roll=Mathf.PI*.5f*t*t*(2-t)+.38f*rebound*(1-rebound);
            return new Vector4(side,fold,roll,Mathf.SmoothStep(0,1,(time-.12f)/.6f));
        }

        // Walking steps shorten on turns and sidesteps so the toes stay clear.
        // Beyond a trot the body covers more distance in flight. Compress the
        // stance fraction by the same ratio as cadence to preserve ground speed.
        static float Effort(float speed,float turnRate,float scale,Vector2 travel) =>
            speed*(1.25f+1.72f*Mathf.Abs(travel.x))+1.96f*scale*Mathf.Abs(turnRate);

        public static float Pace(in FaunaContact a)
        {
            float effort=Effort(a.Speed,a.TurnRate,a.Scale,a.Travel);
            float excess=effort-2.1f*a.Scale;
            float range=1.74f*a.Scale;
            float pace=excess<=0?effort:2.1f*a.Scale+range*excess/(range+excess);
            // Most of the feet stay down in a walk, so each one stays down for
            // longer. Step faster by the same ratio to keep the reach of a stride.
            Gait(in a,out float trot,out _);
            return pace*Mathf.Lerp(Build(a.Species).Cadence,1,trot);
        }

        // Thresholds are in body scales per second.
        internal static void Gait(in FaunaContact a,out float trot,out float bound)
        {
            var build=Build(a.Species);
            float speed=a.Speed/Mathf.Max(.01f,a.Scale);
            trot=Mathf.SmoothStep(0,1,Mathf.InverseLerp(build.Trot.x,build.Trot.y,speed));
            bound=Mathf.SmoothStep(0,1,Mathf.InverseLerp(build.Bound.x,build.Bound.y,speed));
        }

        // Fraction of a stride by which a foot leads the first hind foot.
        // Walking, a wave runs forward along each side from the hind foot, with
        // the far side half a stride behind. On six legs that is even sixths, on
        // four it is quarters. Trotting, each foot works against its neighbours,
        // so two tripods or two diagonals alternate. Bounding, pairs land close
        // together and the wave runs through the spine. Neighbouring gaits stay
        // close in phase, and gathering speed hurries a foot along instead of
        // holding it down, so few feet have to drag.
        internal static float Lag(in FaunaContact a,int i)
        {
            Gait(in a,out float trot,out float bound);
            var build=Build(a.Species);
            int row=i/2;
            float wave=Mathf.Lerp(Mathf.Lerp(build.Walking[row],build.Trotting[row],trot),build.Bounding[row],bound);
            return (i&1)*Mathf.Lerp(.5f,build.Pair,bound)-wave;
        }

        // Strides since this foot landed, and the share of one it stays down.
        internal static float Cycle(in FaunaContact a,int i,out float duty)
        {
            float effort=Effort(a.Speed,a.TurnRate,a.Scale,a.Travel);
            duty=.5f*(effort>.001f?Pace(in a)/effort:Build(a.Species).Cadence);
            return Mathf.Repeat(a.Phase/(2*Mathf.PI)+Lag(in a,i)+.5f*duty-.25f,1);
        }

        // Where the sole belongs, with the yaw it was planted at.
        internal static Vector4 Aim(in FaunaContact a,int i) => Target(in a,i,Pace(in a),true);

        internal static float Run(in FaunaContact a) =>
            Mathf.SmoothStep(0,1,(a.Speed/Mathf.Max(.01f,a.Scale)-1.45f)/2.3f);

        static float Swing(in FaunaContact a,int i,out float offset)
        {
            float u=Cycle(in a,i,out float duty);
            float swing=Mathf.Clamp01((u-duty)/(1-duty));
            offset=.5f*duty-u;
            if(swing>0)
            {
                // Match ground velocity at toe-off and landing, but avoid
                // overextending the shin during a long recovery.
                float arch=swing*(1-swing);
                offset=(swing-.5f)*(duty+2*arch/(1+(2/duty-4)*arch));
            }
            return swing;
        }

        public static float Stance(in FaunaContact a,int index)
        {
            float pace=Pace(in a);
            float swing=Swing(in a,index,out _);
            float fold=Fold(a.Rest);
            float weight=1-Mathf.Max(Mathf.Min(1,pace/.31f)*4*swing*(1-swing),4*fold*(1-fold));
            return weight*(1-Mathf.Clamp01((a.Predator?a.Pounce:a.Leap)*3));
        }

        static float Fold(float rest) => Mathf.SmoothStep(0,1,Mathf.Clamp01(rest*1.4f));

        public static Vector3 Step(in FaunaContact a,int index) =>
            Target(a,index,Pace(in a),false);

        public static Vector3 Foot(in FaunaContact a,int index) =>
            Target(a,index,Pace(in a),true);

        static Vector4 Target(in FaunaContact a,int index,float pace,bool lockFoot)
        {
            var build=Build(a.Species);
            var p=Foot(a.Species,index);
            var f=p;
            float yaw=0;
            if(pace>.001f)
            {
                float swing=Swing(in a,index,out float offset);
                float travel=Mathf.SmoothStep(0,1,Mathf.Clamp01(pace/.31f));
                float time=offset*a.Stride*travel/pace;
                // Integrate the turning body frame over the planted interval.
                // The signed time also handles backing and pivoting in place.
                yaw=a.TurnRate*time;
                float sin=Mathf.Sin(yaw), cos=Mathf.Cos(yaw);
                float along=Mathf.Abs(yaw)<.001f ? 1 : sin/yaw;
                float across=Mathf.Abs(yaw)<.001f ? yaw*.5f : (1-cos)/yaw;
                Vector2 d=a.Travel.sqrMagnitude>.0001f?a.Travel:Vector2.up;
                float distance=time*a.Speed/Mathf.Max(.01f,a.Scale);
                f.x=p.x*cos+p.z*sin+distance*(d.x*along+d.y*across);
                f.z=p.z*cos-p.x*sin+distance*(d.y*along-d.x*across);
                float lift=Mathf.Sin(Mathf.PI*swing);
                f.y=build.Step*(1+.76f*Mathf.Clamp01(a.Speed*.23f))*lift*lift*travel;
            }
            if(a.Rest>0)
            {
                float fold=Fold(a.Rest);
                f.z=Mathf.Lerp(f.z,build.Folded[index/2],fold);
                f.x=Mathf.Lerp(f.x,p.x+Mathf.Sign(p.x)*.094f,fold);
                f.y+=.06f*4*fold*(1-fold);
            }
            // A hop gathers the feet under the body.
            if(a.Leap>0 && !a.Predator && build.Grip==0)
            {
                f.y=Mathf.Max(f.y,.15f*a.Leap);
                f.z=Mathf.Lerp(f.z,p.z*.72f,.4f*a.Leap);
            }
            if(a.Predator && a.Pounce>0)
            {
                var reach=new Vector3(p.x,index<2?.49f:.31f,index<2?1.19f:-1.045f);
                f=Vector3.Lerp(f,reach,a.Pounce);
            }
            else if(a.Leap>0 && build.Grip>0)
            {
                // Rising, the hind feet trail from the push and the fore feet
                // fold. Falling, the fore feet reach for the hold and the hind
                // gather under the belly to land behind them.
                bool hind=index/2==build.Rows-1;
                float rise=Mathf.SmoothStep(0,1,(a.Air.w+14)/28), tall=build.KneelBy;
                var reach=hind ? new Vector3(p.x,Mathf.Lerp(.46f,.02f,rise)*tall,p.z*Mathf.Lerp(.42f,1.62f,rise)) :
                    new Vector3(p.x,Mathf.Lerp(.06f,.62f,rise)*tall,p.z*Mathf.Lerp(1.45f,.86f,rise));
                f=Vector3.Lerp(f,reach,a.Leap);
            }
            if(lockFoot && a.Scuffs!=null && index<a.Scuffs.Length)
            {
                f.x+=a.Scuffs[index].x;
                f.z+=a.Scuffs[index].y;
            }
            return new Vector4(f.x,f.y,f.z,yaw);
        }
    }
}
