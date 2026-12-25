using System;
using System.Collections;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

public sealed class KestrelView : MonoBehaviour
{
    public Shader finish,sky;
    public Camera Eye {get; private set;}
    GameObject shell,station;
    Camera mirror;
    RenderTexture wet;
    Matrix4x4 reflected;
    float mirrorProjection;
    int current=-1;
    int view,request=-1;
    float yaw,pitch,zoom;
    Vector3 centre;
    bool hidden,drag;
    Vector2 previous;
    GUIStyle small,title,label;
    readonly string[] names={"Exterior","Stern","Deck plan","Helm","Salon","Engineering","Bridge","Berth","Boarding","Washroom","Lookout"};
    public void Assemble()
    {
        AudioListener.volume=0;
        QualitySettings.vSyncCount=1;
        Application.targetFrameRate=60;
        var camera=new GameObject("Inspection lens");
        Eye=camera.AddComponent<Camera>();
        camera.tag="MainCamera";
        Eye.nearClipPlane=.025f;
        Eye.farClipPlane=280;
        Eye.clearFlags=CameraClearFlags.Skybox;
        Eye.allowHDR=true;
        Eye.allowMSAA=true;
        Eye.depthTextureMode=DepthTextureMode.DepthNormals;
        var extra=Eye.GetUniversalAdditionalCameraData();
        extra.renderPostProcessing=true;
        extra.antialiasing=AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        extra.antialiasingQuality=AntialiasingQuality.High;
        RenderSettings.skybox=new Material(sky);
        var volume=new GameObject("Film").AddComponent<Volume>();
        volume.isGlobal=true;
        volume.profile=ScriptableObject.CreateInstance<VolumeProfile>();
        var toning=volume.profile.Add<Tonemapping>(true);
        toning.mode.Override(TonemappingMode.ACES);
        var tone=volume.profile.Add<ColorAdjustments>(true);
        tone.postExposure.Override(.24f);
        var bloom=volume.profile.Add<Bloom>(true);
        bloom.threshold.Override(1.18f);bloom.intensity.Override(.095f);
        bloom.scatter.Override(.53f);
        var sun=new GameObject("Hangar skylight").AddComponent<Light>();
        sun.type=LightType.Directional;sun.intensity=2;
        sun.transform.rotation=Quaternion.LookRotation(new Vector3(.52f,-1,.64f));
        sun.shadows=LightShadows.Soft;
        sun.shadowBias=.22f;
        sun.shadowNormalBias=.14f;
        RenderSettings.sun=sun;
        shell=new GameObject("Removable shell");
        var hull=new GameObject("Keel");
        station=new GameObject("Bay 07");
        string path=Path.Combine(Application.streamingAssetsPath,"Kestrel.bin");
        using var file=new BinaryReader(File.OpenRead(path));
        int total=file.ReadInt32(),tri=0;
        var layout=new[]{new VertexAttributeDescriptor(VertexAttribute.Position),new VertexAttributeDescriptor(VertexAttribute.Normal)};
        for(int i=0;i<total;i++)
        {
            int group=file.ReadInt32();
            string name=Encoding.UTF8.GetString(file.ReadBytes(file.ReadInt32()));
            var m=new Material(finish){name=name};
            float F()=> file.ReadSingle();
            Vector4 V()=>new(F(),F(),F(),1);
            m.SetVector("_Tone",V());m.SetVector("_Tint",V());
            m.SetVector("_Surface",new Vector4(F(),F(),F(),F()));
            m.SetVector("_Grain",V());bool glass=F()>.5f;
            if(group==2)
            {
                m.SetFloat("_Station",1);
                m.SetShaderPassEnabled("DepthNormals",false);
                m.SetShaderPassEnabled("DepthOnly",false);
            }
            if(glass)
            {
                m.SetFloat("_Glass",1);m.SetInt("_ZWrite",0);
                m.SetInt("_Src",5);m.SetInt("_Dst",10);
                m.renderQueue=3000;
                m.SetShaderPassEnabled("DepthNormals",false);
                m.SetShaderPassEnabled("DepthOnly",false);
            }
            int n=file.ReadInt32(), count=file.ReadInt32();
            var mesh=new Mesh{name=name};
            mesh.SetVertexBufferParams(n,layout);
            var raw=file.ReadBytes(n*24);
            mesh.SetVertexBufferData(raw,0,0,raw.Length);
            mesh.SetIndexBufferParams(count,IndexFormat.UInt32);
            raw=file.ReadBytes(count*4);
            mesh.SetIndexBufferData(raw,0,0,raw.Length);
            mesh.subMeshCount=1;
            mesh.SetSubMesh(0,new SubMeshDescriptor(0,count));
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);tri+=count/3;
            var go=new GameObject(name);
            go.transform.SetParent((group==2?station:group==1?shell:hull).transform,false);
            go.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=m;
            renderer.shadowCastingMode=glass||group==2?ShadowCastingMode.Off:ShadowCastingMode.TwoSided;
        }
        if(file.BaseStream.Position!=file.BaseStream.Length || tri<1000000) throw new Exception("Incomplete hull");
        var slab=GameObject.CreatePrimitive(PrimitiveType.Plane);
        slab.transform.localScale=Vector3.one*50;
        slab.name="Hangar floor";
        var floor=new Material(finish);
        floor.SetFloat("_Floor",1);
        slab.layer=3;
        mirror=new GameObject("Apron reflection").AddComponent<Camera>();
        mirror.CopyFrom(Eye);
        mirror.enabled=false;
        mirror.cullingMask=~(1<<3);
        mirror.allowMSAA=false;
        mirror.GetUniversalAdditionalCameraData().renderShadows=false;
        wet=new RenderTexture(896,512,24,RenderTextureFormat.ARGBHalf){
            name="Wet apron",useMipMap=true,autoGenerateMips=true,filterMode=FilterMode.Trilinear};
        wet.Create();
        mirror.targetTexture=wet;
        floor.SetTexture("_Mirror",wet);
        slab.GetComponent<MeshRenderer>().sharedMaterial=floor;
        slab.GetComponent<MeshRenderer>().shadowCastingMode=ShadowCastingMode.Off;
        Debug.Log($"KESTREL {tri} triangles   {total} finishes");
        Select(0);
    }

    void Start()
    {
        Assemble();
        string folder=Environment.GetEnvironmentVariable("KESTREL_CAPTURES");
        if(Application.isBatchMode && !string.IsNullOrWhiteSpace(folder)) StartCoroutine(Validate(folder));
    }
    IEnumerator Validate(string folder)
    {
        Directory.CreateDirectory(folder);
        Eye.enabled=false;
        var rt=new RenderTexture(1920,1080,24,RenderTextureFormat.ARGB32){antiAliasing=4};
        var frame=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
        Eye.targetTexture=rt;
        try
        {
            for(int i=0;i<names.Length;i++)
            {
                var keys=Keyboard.current??InputSystem.AddDevice<Keyboard>();
                InputSystem.QueueStateEvent(keys,new KeyboardState(i==10?Key.P:i==9?Key.Digit0:Key.Digit1+i));
                yield return null;
                InputSystem.QueueStateEvent(keys,new KeyboardState());
                yield return null;
                if(view!=i)throw new Exception("Keyboard preset did not select view "+i);
                for(int n=0;n<3;n++){Eye.Render();yield return null;}
                RenderTexture.active=rt;
                frame.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
                frame.Apply();
                RenderTexture.active=null;
                File.WriteAllBytes(Path.Combine(folder,i+".png"),frame.EncodeToPNG());
            }
            Select(0);
            var mouse=Mouse.current??InputSystem.AddDevice<Mouse>();
            var start=Eye.transform.position;
            var m=new MouseState {position=new Vector2(590,480)};
            InputSystem.QueueStateEvent(mouse,m.WithButton(MouseButton.Left));
            yield return null;
            m.position+=new Vector2(165,-46);
            InputSystem.QueueStateEvent(mouse,m.WithButton(MouseButton.Left));
            yield return null;
            if((Eye.transform.position-start).sqrMagnitude<1)throw new Exception("Orbit drag failed");
            m.scroll=new Vector2(0,120);
            float z=zoom;
            InputSystem.QueueStateEvent(mouse,m);
            yield return null;
            if(zoom>=z)throw new Exception("Scroll failed");
            var before=centre;
            m.scroll=Vector2.zero;
            InputSystem.QueueStateEvent(mouse,m.WithButton(MouseButton.Right));
            yield return null;
            m.position+=new Vector2(-61,8);
            InputSystem.QueueStateEvent(mouse,m.WithButton(MouseButton.Right));
            yield return null;
            if((centre-before).sqrMagnitude<.001f)throw new Exception("Pan failed");
            InputSystem.QueueStateEvent(mouse,m);
            InputSystem.QueueStateEvent(Keyboard.current,new KeyboardState(Key.R));
            yield return null;
            if((Eye.transform.position-start).sqrMagnitude>.0001f)throw new Exception("Reset failed");
            InputSystem.QueueStateEvent(Keyboard.current,new KeyboardState(Key.H));
            yield return null;
            if(!hidden)throw new Exception("Controls visibility failed");
            Debug.Log("KESTREL player checks complete   11 presets   orbit   zoom   pan   reset");
        }
        finally
        {
            Eye.targetTexture=null;
            rt.Release();
            Destroy(frame);Destroy(rt);
            Application.Quit();
        }
    }

    public void Select(int index)
    {
        view=index;
        shell.SetActive(index!=2);
        centre=new Vector3(-1.23f,2.20f,-.58f);
        yaw=34;pitch=6.2f;zoom=35f;
        switch(index)
        {
            case 1: centre.x=2.20f;centre.z=.05f;yaw=-142;pitch=8f;zoom=36f;break;
            case 2: centre=new Vector3(0,2.3f,-2.54f);yaw=0;pitch=90;zoom=40;break;
            case 3: centre=new Vector3(-8.68f,3.39f,-.91f);yaw=-90;pitch=6;zoom=61;break;
            case 4: centre=new Vector3(-7.74f,3.54f,-.51f);yaw=83;pitch=7;zoom=66;break;
            case 5: centre=new Vector3(5.1f,3.53f,0);yaw=90;pitch=5;zoom=60;break;
            case 6: centre=new Vector3(-5.65f,3.62f,-.88f);yaw=-73;pitch=8;zoom=58;break;
            case 7: centre=new Vector3(-5.52f,3.61f,.1f);yaw=-28;pitch=13;zoom=55;break;
            case 8: centre=new Vector3(-1.85f,2.22f,-12.8f);yaw=38;pitch=3;zoom=40;break;
            case 9: centre=new Vector3(3.428f,3.624f,1.409f);yaw=.6f;pitch=16;zoom=76;break;
            case 10: centre=new Vector3(-11.53f,3.37f,-.62f);yaw=-90;pitch=0;zoom=51.5f;break;
        }

        drag=false;
        Pose();
    }

    void Pose()
    {
        Quaternion q=Quaternion.Euler(pitch,yaw,0);
        if(view>=3)
        {
            Eye.fieldOfView=zoom;
            Eye.transform.SetPositionAndRotation(centre,q);
        }
        else
        {
            float a=Eye.aspect;
            Eye.fieldOfView=Mathf.Clamp(2*Mathf.Rad2Deg*Mathf.Atan(.447f/Mathf.Min(a,2.02f)),24,70);
            var eye=centre-q*Vector3.forward*zoom;
            if(eye.y<.12f){ centre.y+=.12f-eye.y;eye.y=.12f; }
            Eye.transform.SetPositionAndRotation(eye,q);
        }
        bool show=view!=2;
        if(station.activeSelf!=show) station.SetActive(show);
        if(Eye.worldToCameraMatrix!=reflected || Eye.fieldOfView!=mirrorProjection || current!=view ||
            mirror.projectionMatrix!=Eye.projectionMatrix)
        {
            reflected=Eye.worldToCameraMatrix;
            mirrorProjection=Eye.fieldOfView; current=view;
            var flip=Matrix4x4.Scale(new Vector3(1,-1,1));
            mirror.transform.position=flip.MultiplyPoint(Eye.transform.position);
            mirror.worldToCameraMatrix=reflected*flip;
            mirror.projectionMatrix=Eye.projectionMatrix;
            mirror.Render();
        }
    }
    void OnDestroy()
    {
        if(mirror)mirror.targetTexture=null;
        if(wet)wet.Release();
    }
    void Update()
    {
        if(request>=0){Select(request);request=-1;}
        var k=Keyboard.current;
        if(k!=null)
        {
            if(k.escapeKey.wasPressedThisFrame) { if(view==0)Application.Quit();else Select(0); }
            if(k.hKey.wasPressedThisFrame) hidden=!hidden;
            if(k.rKey.wasPressedThisFrame) Select(view);
            if(k.tabKey.wasPressedThisFrame) Select((view+1)%names.Length);
            if(k.digit1Key.wasPressedThisFrame)Select(0);
            if(k.digit2Key.wasPressedThisFrame)Select(1);
            if(k.digit3Key.wasPressedThisFrame)Select(2);
            if(k.digit4Key.wasPressedThisFrame)Select(3);
            if(k.digit5Key.wasPressedThisFrame)Select(4);
            if(k.digit6Key.wasPressedThisFrame)Select(5);
            if(k.digit7Key.wasPressedThisFrame)Select(6);
            if(k.digit8Key.wasPressedThisFrame)Select(7);
            if(k.digit9Key.wasPressedThisFrame)Select(8);
            if(k.digit0Key.wasPressedThisFrame)Select(9);
            if(k.pKey.wasPressedThisFrame)Select(10);
        }
        var m=Mouse.current;
        if(m==null)return;
        var p=m.position.ReadValue();
        bool inside=view>=3;
        if(m.leftButton.wasPressedThisFrame||m.rightButton.wasPressedThisFrame)
        {
            drag=hidden||p.y>88*Scale;
            previous=p;
        }
        if(!m.leftButton.isPressed&&!m.rightButton.isPressed)drag=false;
        if(drag)
        {
            var delta=(p-previous)/Screen.height;
            if(m.rightButton.isPressed || k!=null&&k.shiftKey.isPressed)
            {
                float d=inside?2.25f:zoom*2*Mathf.Tan(Eye.fieldOfView*Mathf.Deg2Rad*.5f);
                centre-=Eye.transform.rotation*(Vector3)(delta*d);
            }
            else
            {
                yaw+=delta.x*(inside?zoom:-140);
                pitch=Mathf.Clamp(pitch+delta.y*(inside?-zoom:115),inside?-80:1,90);
            }
            previous=p;
        }
        float scroll=m.scroll.ReadValue().y;
        if(Mathf.Abs(scroll)>.001f)
            zoom=Mathf.Clamp(zoom*Mathf.Exp(-Mathf.Clamp(scroll,-240,240)*.0009f),inside?20:.5f,inside?84:76);
        Pose();
    }
    float Scale=>Mathf.Min(Screen.width/1180f,Mathf.Clamp(Mathf.Min(Screen.width/1280f,Screen.height/780f),.48f,2.4f));
    static readonly Color cyan=new(.6f,.88f,.84f), pale=new(.933f,.95f,.927f), dim=new(.72f,.79f,.81f);
    void RectFill(Rect rect,Color c)
    {
        GUI.color=c; GUI.DrawTexture(rect,Texture2D.whiteTexture);GUI.color=Color.white;
    }
    GUIStyle Style(int points,TextAnchor align)=>new(GUI.skin.label){fontSize=Mathf.RoundToInt(points*Scale),alignment=align,wordWrap=false,clipping=TextClipping.Clip};
    void TextAt(Rect rect,string s,GUIStyle style,Color c){style.normal.textColor=c;GUI.Label(rect,s,style);}
    static readonly int[] widths={73,54,80,53,55,96,60,57,75,91,76};
    void OnGUI()
    {
        if(hidden)return;
        float u=Scale;
        if(title==null || title.fontSize!=Mathf.RoundToInt(17*u))
        {
            title=Style(17,TextAnchor.MiddleLeft); small=Style(12,TextAnchor.MiddleLeft);
            label=Style(14,TextAnchor.MiddleCenter);
        }
        float left=(Screen.width-1170*u)*.5f, y=Screen.height-77*u;
        Rect R(float x,float top,float w,float h)=>new(left+u*x,y+u*top,w*u,h*u);
        RectFill(R(0,0,1170,57),new Color(.037f,.065f,.078f,.935f));
        RectFill(R(0,0,1170,1),new Color(.72f,.88f,.9f,.21f));
        TextAt(R(21,3,154,30),"K E S T R E L",title,pale);
        TextAt(R(21,27,154,24),"27 m   /   Survey cutter",small,dim);
        int start=151;
        for(int i=0;i<names.Length;i++)
        {
            int n=widths[i];
            var r=R(start,10,n,36);bool hot=r.Contains(Event.current.mousePosition);
            if(i==view || hot) RectFill(r,i==view?new Color(.12f,.25f,.26f):new Color(.16f,.21f,.23f));
            if(i==view)RectFill(R(start,46,n,1.5f),cyan);
            TextAt(r,names[i],label,i==view?cyan:pale);
            if(GUI.Button(r,GUIContent.none,GUIStyle.none)) request=i;
            start+=n+3;
        }
        RectFill(R(956,10,1,37),new Color(.72f,.86f,.86f,.25f));
        TextAt(R(972,6,187,22),view>=3?"Drag to look    ·    Scroll to zoom":"Drag to orbit    ·    Scroll to zoom",small,dim);
        TextAt(R(972,27,187,22),"Shift drag pans  ·  R reset  ·  H hide",small,dim);
    }
}
