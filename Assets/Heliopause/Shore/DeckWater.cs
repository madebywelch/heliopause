using System;
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using Heliopause;

// Tells the sea where the ships are, and runs the water that comes over their rims.
// Every ship near the water takes part, the pilot's own in slot 0. Nothing is sent
// between players: each works out the same decks from the same sea.
sealed class DeckWater : IDisposable
{
    const int Ships=4;
    // Beyond this a deck is too small on screen to run its water.
    const float Near=110;
    static readonly Vector3[] Ends={new(0,0,0),new(0,0,15),new(0,0,-16),new(7,0,0),new(-7,0,0)};
    static readonly int State=Shader.PropertyToID("_DeckState"), Raw=Shader.PropertyToID("_DeckRaw"),
        Levels=Shader.PropertyToID("_DeckLevels"), Step=Shader.PropertyToID("_DeckStep"), Slip=Shader.PropertyToID("_DeckSlip"),
        ToSea=Shader.PropertyToID("_DeckToSea"), Pose=Shader.PropertyToID("_DeckPose"), Slot=Shader.PropertyToID("_DeckShip"),
        Count=Shader.PropertyToID("_HullCount");

    sealed class Hull
    {
        internal int peer, seen;
        internal HullVolume volume;
        internal Matrix4x4 pose=Matrix4x4.identity;
        internal Vector3 last;
        internal bool live;
        internal float dry;
        internal MeshRenderer sheet;
        internal Mesh grid;
        internal readonly MaterialPropertyBlock block=new();
    }

    readonly MeshRenderer sea;
    readonly Material flow, aboard;
    readonly Hull[] hulls=new Hull[Ships];
    // One survey for each type of ship met this session.
    readonly Dictionary<string,(HullVolume volume,int layer,Mesh deck)> surveys=new();
    readonly Matrix4x4[] frames=new Matrix4x4[Ships];
    readonly Vector4[] boxes=new Vector4[Ships], limits=new Vector4[Ships], planes=new Vector4[Ships];
    Texture3D clearance;
    Texture2DArray decks;
    RenderTexture state, next, raw, level, nextLevel;

    internal DeckWater(MeshRenderer sea,Material water)
    {
        this.sea=sea;
        flow=new Material(Resources.Load<Shader>("DeckWater")) { hideFlags=HideFlags.HideAndDontSave };
        aboard=new Material(water) { name="Water on deck", hideFlags=HideFlags.HideAndDontSave };
        aboard.SetInt("_SeaWriteMask",0);
        aboard.EnableKeyword("_DECK_WATER");
    }

    // The ship that the world is drawn around.
    internal void Board(string name,Func<HullVolume> survey)
    {
        if(hulls[0]?.volume.Name==name) return;
        Leave(0);
        hulls[0]=new Hull { volume=Survey(name,survey), seen=int.MaxValue };
    }

    HullVolume Survey(string name,Func<HullVolume> make)
    {
        if(!surveys.TryGetValue(name,out var known)) surveys[name]=known=(make(),-1,null);
        return known.volume;
    }

    internal HullVolume Own => hulls[0]?.volume;

    // Called every frame for each ship of the crew. The nearest ones get a place.
    internal void Peer(int peer,Vector3 position,Quaternion rotation,KestrelModel model)
    {
        float away=position.magnitude;
        if(away>1.4f*Near) return;
        int slot=-1, last=-1;
        for(int i=1;i<Ships && slot<0;i++)
        {
            if(hulls[i]?.peer==peer) slot=i;
            else if(last<0 || hulls[last]!=null && (hulls[i]==null || Away(i)>Away(last))) last=i;
        }
        if(slot<0)
        {
            // Two ships at one distance must not trade places every frame.
            if(hulls[last]!=null && Away(last)<away+8) return;
            slot=last;
        }
        if(hulls[slot]==null || hulls[slot].peer!=peer || hulls[slot].volume.Name!=model.Type.Name) Join(slot,peer,position,model);
        hulls[slot].seen=Time.frameCount;
        hulls[slot].pose=Matrix4x4.TRS(position,rotation,Vector3.one);
    }

    float Away(int slot) => hulls[slot].pose.GetPosition().magnitude;

    void Join(int slot,int peer,Vector3 position,KestrelModel model)
    {
        Leave(slot);
        hulls[slot]=new Hull { peer=peer, volume=Survey(model.Type.Name,() => HullVolume.Of(model)), last=position };
    }

    void Leave(int slot)
    {
        if(hulls[slot]?.sheet) CoreUtils.Destroy(hulls[slot].sheet.gameObject);
        hulls[slot]=null;
    }

    // One new set of maps, filled off the main thread.
    sealed class Atlas
    {
        internal Texture3D clearance;
        internal Texture2DArray decks;
        internal readonly List<string> names=new();
        internal int3 size;
        internal JobHandle work;
    }
    Atlas coming;

    [BurstCompile]
    struct Compose : IJob
    {
        [ReadOnly] internal NativeArray<short> from;
        [ReadOnly] internal NativeArray<float4> plan;
        [NativeDisableContainerSafetyRestriction] internal NativeArray<short> clearance;
        [NativeDisableContainerSafetyRestriction] internal NativeArray<float4> decks;
        internal int3 own, size;
        internal int layer, layers;

        public void Execute()
        {
            for(int z=0;z<size.z;z++)
            for(int y=0;y<size.y;y++)
            for(int x=0;x<size.x;x++)
                clearance[x+size.x*(layer*size.y+y+size.y*layers*z)]=
                    x<own.x && y<own.y && z<own.z ? from[x+own.x*(y+own.y*z)] : short.MaxValue;
            for(int z=0;z<size.z;z++)
            for(int x=0;x<size.x;x++)
                decks[x+size.x*z]=x<own.x && z<own.z ? plan[x+own.x*z] : new float4(-99,-1,-99,0);
        }
    }

    // Lay the surveys side by side in one pair of maps, so that a pixel of the sea
    // can ask about any ship without knowing its type.
    Atlas Begin()
    {
        var next=new Atlas();
        foreach(var (name,(volume,_,_)) in surveys)
        {
            if(!volume.Ready) continue;
            volume.Finish();
            next.names.Add(name);
            next.size=math.max(next.size,volume.Size);
        }
        var size=next.size;
        int layers=next.names.Count;
        next.clearance=new Texture3D(size.x,size.y*layers,size.z,GraphicsFormat.R16_SNorm,TextureCreationFlags.DontInitializePixels)
            { name="Hull clearance", wrapMode=TextureWrapMode.Clamp, filterMode=FilterMode.Bilinear, hideFlags=HideFlags.HideAndDontSave };
        next.decks=new Texture2DArray(size.x,size.z,layers,GraphicsFormat.R32G32B32A32_SFloat,TextureCreationFlags.DontInitializePixels)
            { name="Hull decks", wrapMode=TextureWrapMode.Clamp, filterMode=FilterMode.Bilinear, hideFlags=HideFlags.HideAndDontSave };
        for(int layer=0;layer<layers;layer++)
        {
            var volume=surveys[next.names[layer]].volume;
            next.work=JobHandle.CombineDependencies(next.work,new Compose
            {
                from=volume.Clearance, plan=volume.Deck, clearance=next.clearance.GetPixelData<short>(0),
                decks=next.decks.GetPixelData<float4>(0,layer), own=volume.Size, size=size, layer=layer, layers=layers
            }.Schedule());
        }
        JobHandle.ScheduleBatchedJobs();
        return next;
    }

    void Fit(Atlas atlas)
    {
        atlas.work.Complete();
        var (oldState,oldLevel)=(state,level);
        state=level=null;
        Unmap();
        (clearance,decks)=(atlas.clearance,atlas.decks);
        var size=atlas.size;
        int mapped=atlas.names.Count;
        for(int layer=0;layer<mapped;layer++)
        {
            var (volume,_,mesh)=surveys[atlas.names[layer]];
            surveys[atlas.names[layer]]=(volume,layer,mesh ? mesh : Sheet(volume));
        }
        clearance.Apply(false,true);
        decks.Apply(false,true);
        RenderTexture Field(string name) => new(size.x,size.z,0,GraphicsFormat.R16G16B16A16_SFloat)
        {
            name=name, dimension=TextureDimension.Tex2DArray, volumeDepth=Ships,
            wrapMode=TextureWrapMode.Clamp, filterMode=FilterMode.Bilinear, hideFlags=HideFlags.HideAndDontSave
        };
        (state,next,raw,level,nextLevel)=(Field("Deck water"),Field("Deck water next"),Field("Deck level"),Field("Deck surface"),Field("Deck surface next"));
        for(int i=0;i<Ships;i++)
        {
            Dry(i);
            // Water already aboard stays there while a guest's ship is added.
            if(!oldState) continue;
            Graphics.CopyTexture(oldState,i,0,0,0,oldState.width,oldState.height,state,i,0,0,0);
            Graphics.CopyTexture(oldLevel,i,0,0,0,oldLevel.width,oldLevel.height,level,i,0,0,0);
        }
        CoreUtils.Destroy(oldState);
        CoreUtils.Destroy(oldLevel);
        Shader.SetGlobalVector("_HullMap",new Vector4(size.x,size.y,size.z,mapped));
        Bind();
    }

    void Bind()
    {
        Shader.SetGlobalTexture("_HullClearance",clearance);
        Shader.SetGlobalTexture("_HullDecks",decks);
        Shader.SetGlobalTexture(Levels,level);
    }

    void Dry(int slot)
    {
        var active=RenderTexture.active;
        foreach(var (field,value) in new[]{(state,Color.clear),(next,Color.clear),
            (level,new Color(-99,-20,0,-99)),(nextLevel,new Color(-99,-20,0,-99))})
        {
            Graphics.SetRenderTarget(field,0,CubemapFace.Unknown,slot);
            GL.Clear(false,true,value);
        }
        RenderTexture.active=active;
    }

    // A grid over the decks and a hand's breadth beyond their rims.
    static Mesh Sheet(HullVolume volume)
    {
        var plan=volume.Deck;
        var size=volume.Size;
        var place=new int[size.x*size.z];
        var points=new List<Vector3>();
        var corners=new List<int>();
        int At(int x,int z)
        {
            ref int k=ref place[x+z*size.x];
            if(k==0)
            {
                points.Add(volume.Origin+new Vector3(x,0,z)*HullVolume.Cell);
                k=points.Count;
            }
            return k-1;
        }
        for(int z=0;z<size.z-1;z++)
        for(int x=0;x<size.x-1;x++)
        {
            float Inside(int a,int b) => plan[x+a+(z+b)*size.x].y;
            if(Mathf.Min(Mathf.Min(Inside(0,0),Inside(1,0)),Mathf.Min(Inside(0,1),Inside(1,1)))<-.4f) continue;
            float Kind(int a,int b) => plan[x+a+(z+b)*size.x].w;
            if(Kind(0,0)+Kind(1,0)+Kind(0,1)+Kind(1,1)==0) continue;
            int a=At(x,z), b=At(x+1,z), c=At(x,z+1), d=At(x+1,z+1);
            corners.AddRange(new[]{a,c,b,b,c,d});
        }
        var mesh=new Mesh { name="Water on deck", indexFormat=points.Count>65535 ? IndexFormat.UInt32 : IndexFormat.UInt16, hideFlags=HideFlags.HideAndDontSave };
        mesh.SetVertices(points);
        mesh.SetTriangles(corners,0);
        return mesh;
    }

    // Once the wake has moved on. Slip is the way of the ship through the water.
    internal void Run(Vector3 slip,SeaState water,float dt)
    {
        if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null || hulls[0]==null) return;
        for(int i=1;i<Ships;i++)
            if(hulls[i]!=null && Time.frameCount-hulls[i].seen>2) Leave(i);
        float Height(Hull hull) => sea.transform.InverseTransformPoint(hull.pose.GetPosition()).y-water.Mean;
        // Still far up, the survey may take its time. On the water it must be there.
        if(Height(hulls[0])<12) hulls[0].volume.Finish();
        bool near=false, map=false;
        foreach(var hull in hulls)
        {
            if(hull==null || !hull.volume.Ready) continue;
            near|=Height(hull)<40;
            map|=surveys[hull.volume.Name].layer<0;
        }
        if(!near) { Shader.SetGlobalFloat(Count,0); return; }
        // The first maps must be there before the sea is drawn. A guest's ship waits
        // a few frames for its own.
        if(map) coming??=Begin();
        if(coming!=null && (!clearance || coming.work.IsCompleted))
        {
            Fit(coming);
            coming=null;
        }
        else if(!state.IsCreated()) for(int i=0;i<Ships;i++) Dry(i);

        int count=0;
        var toSea=sea.transform.worldToLocalMatrix;
        var active=RenderTexture.active;
        int steps=Mathf.Clamp(Mathf.CeilToInt(dt/.0075f),1,6);
        aboard.renderQueue=sea.sharedMaterial.renderQueue+1;
        for(int i=0;i<Ships;i++)
        {
            var hull=hulls[i];
            if(hull==null || surveys[hull.volume.Name].layer<0) { limits[i]=default; boxes[i]=default; frames[i]=Matrix4x4.Translate(Vector3.one*1e4f); continue; }
            count=i+1;
            var (volume,layer,mesh)=surveys[hull.volume.Name];
            frames[i]=hull.pose.inverse;
            var o=volume.Origin;
            boxes[i]=new(o.x,o.y,o.z,layer);
            var matrix=toSea*hull.pose;
            bool Floats()
            {
                foreach(var end in Ends)
                {
                    water.Surface(matrix.MultiplyPoint3x4(end),out float depth);
                    if(depth>0) return true;
                }
                return false;
            }
            // Water leaves a rising ship within seconds. Past that, or on its side,
            // there is no deck left to hold any.
            bool wet=Height(hull)<7 && matrix.m11>.5f && hull.pose.GetPosition().sqrMagnitude<Near*Near && Floats();
            hull.dry=wet ? 0 : hull.dry+dt;
            bool live=hull.dry<12 && matrix.m11>.5f;
            if(live && !hull.live) Dry(i);
            hull.live=live;
            var rise=matrix.GetRow(1);
            rise.w-=water.Surface(matrix.GetPosition());
            planes[i]=rise;
            limits[i]=new(volume.Size.x-1,volume.Size.y-1,volume.Size.z-1,live ? 1 : 0);
        }
        Shader.SetGlobalMatrixArray("_HullFrames",frames);
        Shader.SetGlobalVectorArray("_HullBoxes",boxes);
        Shader.SetGlobalVectorArray("_HullLimits",limits);
        Shader.SetGlobalVectorArray("_HullWaters",planes);
        Shader.SetGlobalFloat(Count,count);
        for(int i=0;i<count;i++)
        {
            var hull=hulls[i];
            if(hull==null || surveys[hull.volume.Name].layer<0) continue;
            if(!hull.sheet)
            {
                var sheet=new GameObject("Water on deck") { hideFlags=HideFlags.DontSave, layer=sea.gameObject.layer };
                sheet.transform.SetParent(sea.transform,false);
                sheet.AddComponent<MeshFilter>().sharedMesh=hull.grid=surveys[hull.volume.Name].deck;
                hull.sheet=sheet.AddComponent<MeshRenderer>();
                hull.sheet.sharedMaterial=aboard;
                hull.sheet.shadowCastingMode=ShadowCastingMode.Off;
                hull.sheet.localBounds=new Bounds(Vector3.zero,Vector3.one*400);
            }
            hull.sheet.enabled=hull.live;
            if(!hull.live || dt<=0) continue;
            var matrix=toSea*hull.pose;
            // The sea rushes at a moving hull, and only so fast up a bow.
            var pace=(hull.pose.GetPosition()-hull.last)/dt;
            hull.last=hull.pose.GetPosition();
            var way=slip+(i==0 ? Vector3.zero : toSea.MultiplyVector(pace));
            var stream=Vector3.ClampMagnitude(matrix.inverse.MultiplyVector(-new Vector3(way.x,0,way.z)),3);
            flow.SetMatrix(ToSea,matrix);
            flow.SetVector(Slip,stream);
            flow.SetVector(Step,new Vector4(i,boxes[i].w,dt/steps,Orbit.GravityAt(0)*matrix.m11));
            for(int k=0;k<steps;k++)
            {
                flow.SetTexture(State,state);
                Graphics.Blit(null,next,flow,0,i);
                // The other ships' slices stay behind in the old field.
                Graphics.CopyTexture(next,i,state,i);
            }
            flow.SetVector(Step,new Vector4(i,boxes[i].w,dt,0));
            flow.SetTexture(State,state);
            Graphics.Blit(null,raw,flow,1,i);
            flow.SetTexture(Raw,raw);
            Graphics.Blit(null,nextLevel,flow,2,i);
            Graphics.CopyTexture(nextLevel,i,level,i);
            hull.block.SetFloat(Slot,i);
            hull.block.SetMatrix(Pose,hull.pose);
            hull.sheet.SetPropertyBlock(hull.block);
        }
        RenderTexture.active=active;
        Bind();
    }

    internal void Hide() => Shader.SetGlobalFloat(Count,0);

    // The first-person camera draws the sea in a pass of its own, and the water on
    // deck straight after it.
    internal void Separate(bool apart,List<(Mesh,Matrix4x4,MaterialPropertyBlock)> into)
    {
        into.Clear();
        foreach(var hull in hulls)
        {
            if(hull==null || !hull.sheet) continue;
            hull.sheet.forceRenderingOff=apart || !sea.enabled;
            if(apart && hull.sheet.enabled) into.Add((hull.grid,hull.sheet.localToWorldMatrix,hull.block));
        }
    }

    internal Material Sheets => aboard;

    void Unmap()
    {
        foreach(var texture in new Texture[]{clearance,decks,state,next,raw,level,nextLevel})
            if(texture) CoreUtils.Destroy(texture);
    }

    public void Dispose()
    {
        Shader.SetGlobalFloat(Count,0);
        for(int i=0;i<Ships;i++) Leave(i);
        coming?.work.Complete();
        foreach(var (volume,_,mesh) in surveys.Values)
        {
            volume.Dispose();
            if(mesh) CoreUtils.Destroy(mesh);
        }
        surveys.Clear();
        if(coming!=null)
        {
            CoreUtils.Destroy(coming.clearance);
            CoreUtils.Destroy(coming.decks);
        }
        Unmap();
        CoreUtils.Destroy(flow);
        CoreUtils.Destroy(aboard);
    }
}
