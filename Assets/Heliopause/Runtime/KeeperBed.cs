using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // The twin case for cold sleep. On the Drover, on the sand at home and at the
    // mouth it is this one body. Origin at the centre of its envelope, a channel to
    // each side of Z, belts across both ends. Feet stand on the two receivers.
    public static partial class FreightCase
    {
        internal static readonly Vector3 BedSize=new(.46f,.36f,.56f);
        internal const float BedFloor=.066f, BedChannel=.119f; // Floor above the centre, middle of a channel.
        static Stamp bed=default,lid=default,ramp=default,charge=default;
        static Material bedGlass,bedLiner;
        internal static Material LowReserve { get; private set; }
        internal static Material LastReserve { get; private set; }

        internal static Material SleepWindow()
        {
            var glass=Lens("Cold sleep window",0x9bd5e7,.48f,0);
            glass.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            var tint=glass.GetColor("_BaseColor");
            tint.a=.045f;
            glass.SetColor("_BaseColor",tint);
            glass.SetOverrideTag("RenderType","Transparent");
            glass.SetFloat("_Surface",1);
            glass.SetInt("_SrcBlend",(int)BlendMode.SrcAlpha);
            glass.SetInt("_DstBlend",(int)BlendMode.OneMinusSrcAlpha);
            glass.SetInt("_ZWrite",0);
            glass.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            glass.renderQueue=(int)RenderQueue.Transparent;
            return glass;
        }

        internal static Material SleepLiner() => Lens("Cold sleep diffuser",0x79aabe,.24f,.48f);

        static void MakeBed()
        {
            bedGlass=SleepWindow();
            bedLiner=SleepLiner();
            LowReserve=Lens("Low reserve",0xffa62b,.4f,1.6f);
            LastReserve=Lens("Last reserve",0xff1408,.4f,1.6f); // Apart from the orange of the latches.
            int pane=Palette.Length,liner=pane+1;
            var paints=new Material[Palette.Length+2];
            Palette.CopyTo(paints,0);
            (paints[pane],paints[liner])=(bedGlass,bedLiner);
            var c=new FreightCasting();

            // Battery and cooler fill the tub. The sleepers lie above them.
            c.Body(Shell,new(0,-74,0),452,528,176,28,10,Up);
            c.Body(Alloy,new(0,19,0),456,532,10,28,3,Up);
            c.Body(liner,new(0,43.5f,0),410,484,45,18,3,Up);
            // Two channels between four walls. The divider ends below the pane.
            c.Body(Shell,new(0,95,0),392,12,62,6,3,Up);
            for(int s=-1;s<=1;s+=2)
            {
                c.Body(Shell,new(s*211,79,0),30,528,110,14,5,Up);
                c.Body(Shell,new(0,79,s*249),440,30,110,14,5,Up);
                c.Body(liner,new(s*194.5f,82,0),4,470,102,2,.8f,Up);
                c.Body(liner,new(0,82,s*232.5f),390,4,102,2,.8f,Up);
                c.Body(Boot,new(s*209,136,0),26,520,6,8,2,Up);
                c.Body(Boot,new(0,136,s*234),430,58,6,8,2,Up);
                for(int k=-1;k<=1;k+=2)
                {
                    c.Body(Boot,new(s*158,-170,k*146),82,222,20,19,6,Up);
                    c.Body(Boot,new(s*211,-86,k*261),38,38,150,14,7,Up);
                    c.Body(Lock,new(s*150,128,k*266),34,48,10,6,3);
                    c.Body(Steel,new(s*150,133,k*272),20,8,3,3,1);
                    c.Body(Alloy,new(s*62,-60,k*268),18,30,18,6,3);
                }
                // Grip in a dark recess and the charge above it, readable from either end.
                c.Body(Ink,new(0,-60,s*263),172,66,4,14,1.5f);
                c.Body(Boot,new(0,-60,s*272),16,16,150,8,3,Across);
                c.Body(Alloy,new(0,76,s*265),150,40,5,8,2);
                c.Body(Ink,new(0,76,s*268),136,28,3,5,1);
                for(int i=0;i<=4;i++) c.Body(Steel,new(-60+i*30,67,s*270),1.6f,5,1,.6f,.3f);
            }
            bed=new Stamp("Twin cold sleep case",c,paints,readable:true);
            for(int s=-1;s<=1;s+=2)
            {
                // The lid leaves flat ends for the belts.
                c.Body(Shell,new(s*207,157,0),34,538,38,14,9,Up);
                c.Body(Shell,new(0,157,s*235),448,70,38,14,9,Up);
                c.Body(Boot,new(s*190,175,0),9,406,8,3,2,Up);
                c.Body(Boot,new(0,175,s*199),389,9,8,3,2,Up);
            }
            c.Body(pane,new(0,167,0),380,398,5,8,2,Up);
            lid=new Stamp("Cold sleep window",c,paints,readable:true);
            c.Body(IndicatorReady,new(60,0,0),120,11,2,3,.8f);
            charge=new Stamp("Cold sleep charge",c);
        }

        internal static KeeperBed BuildBed(Transform parent)
        {
            if(!bed.Mesh) MakeBed();
            var root=bed.Instance(parent);
            var gauges=new Transform[2];
            for(int i=0;i<2;i++)
            {
                gauges[i]=charge.Instance(root);
                // Each reads from left to right for whoever stands before it.
                gauges[i].localRotation=Quaternion.Euler(0,180*i,0);
                gauges[i].localPosition=new((2*i-1)*.060f,.079f,(2*i-1)*.270f);
            }
            var made=root.gameObject.AddComponent<KeeperBed>();
            made.Fit(gauges,lid.Instance(root));
            return made;
        }

        // Unit run along X. Top face through the hinge, grip bars across the tread.
        internal static Transform BuildRamp(Transform parent)
        {
            if(!ramp.Mesh)
            {
                var c=new FreightCasting();
                c.Body(Alloy,new(500,-7,0),1000,222,14,10,3,Up);
                for(int i=0;i<10;i++) c.Body(Boot,new(50+i*100,0,0),22,208,4,6,1,Up);
                ramp=new Stamp("Cellarer ramp",c);
            }
            return ramp.Instance(parent);
        }

        static void DisposeBed()
        {
            bed.Dispose();
            charge.Dispose();
            lid.Dispose();
            ramp.Dispose();
            bed=lid=ramp=charge=default;
            foreach(var m in new[]{bedGlass,bedLiner,LowReserve,LastReserve}) if(m) Object.Destroy(m);
            bedGlass=bedLiner=LowReserve=LastReserve=null;
        }
    }

    internal sealed class KeeperBed : MonoBehaviour
    {
        const int Always=-1;
        readonly MeshRenderer[] sleepers=new MeshRenderer[2];
        Transform[] gauges;
        Transform lid;
        Transform[] ramps;
        Light lamp;
        float opened=-1;
        FaunaRig rig;
        string shown;
        int drawn=Always;

        internal void Fit(Transform[] gauges,Transform lid)
        {
            this.gauges=gauges;
            this.lid=lid;
            // From under the lid, so that the pane stays clear.
            lamp=new GameObject("Case inspection light").AddComponent<Light>();
            lamp.transform.SetParent(transform,false);
            lamp.transform.localPosition=new(0,.158f,0);
            lamp.transform.localRotation=Quaternion.Euler(90,0,0);
            lamp.type=LightType.Spot;
            lamp.spotAngle=150;
            lamp.innerSpotAngle=110;
            lamp.range=.34f;
            lamp.intensity=.05f;
            Charge(-1);
        }

        internal Bounds ClosedBounds
        {
            get
            {
                var bounds=GetComponent<MeshFilter>().sharedMesh.bounds;
                bounds.Encapsulate(lid.GetComponent<MeshFilter>().sharedMesh.bounds);
                return bounds;
            }
        }

        // A new ship takes the meshes of the old hold with it.
        internal bool Whole => GetComponent<MeshFilter>().sharedMesh;

        // For a case that no strap or fitting owns: it goes when nobody draws it.
        internal void Place(Matrix4x4 frame)
        {
            transform.SetPositionAndRotation(frame.MultiplyPoint3x4(Vector3.up*(.5f*FreightCase.BedSize.y)),frame.rotation);
            drawn=Time.frameCount;
            if(!gameObject.activeSelf) gameObject.SetActive(true);
        }

        void LateUpdate()
        {
            if(drawn!=Always && Time.frameCount>drawn+1) gameObject.SetActive(false);
        }

        internal void Open(float age)
        {
            age=Mathf.Clamp(age,0,.9f);
            if(age==opened) return;
            opened=age;
            var hinge=new Vector3(0,.138f,.265f);
            lid.localRotation=Quaternion.Euler(104*Mathf.SmoothStep(0,1,age/.7f),0,0);
            lid.localPosition=hinge-lid.localRotation*hinge;
            lamp.enabled=false;
            ramps??=new Transform[4];
            float reach=Mathf.SmoothStep(0,1,(age-.35f)/.55f);
            for(int i=0;i<2;i++)
            {
                var path=new CellarerPath(2*i-1);
                Extend(i*2,path.Inner,path.Floor);
                Extend(i*2+1,path.Outer,path.Landing);
            }

            void Extend(int i,Vector3 from,Vector3 to)
            {
                if(!ramps[i]) ramps[i]=FreightCase.BuildRamp(transform);
                var part=ramps[i];
                part.gameObject.SetActive(reach>0);
                if(reach<=0) return;
                part.localPosition=from-Vector3.up*(FreightCase.BedSize.y*.5f);
                var run=to-from;
                part.localRotation=Quaternion.Euler(0,run.x<0?180:0,Mathf.Atan2(run.y,Mathf.Abs(run.x))*Mathf.Rad2Deg);
                part.localScale=new(run.magnitude*reach,1,1);
            }
        }

        // Ballast has no founders and leaves both channels empty. Only the host
        // meters the reserve, so a guest sees a dark gauge and not a wrong one.
        internal void Show(Expedition game,FounderCargo? cargo)
        {
            Charge(cargo is {} metered && game.TendingBeds?metered.Reserve:-1);
            bool awake=cargo is {Awake:true};
            if(!awake && opened>=0)
            {
                opened=-1;
                lid.localRotation=Quaternion.identity;
                lid.localPosition=Vector3.zero;
                lamp.enabled=true;
                foreach(var part in ramps) part.gameObject.SetActive(false);
            }
            var now=!awake && cargo is {} full && game.Fauna!=null?game.Fauna.SleepingCellarers:null;
            string id=now==null?null:cargo.Value.bed.id;
            if(id==shown && now==rig) return;
            (shown,rig)=(id,now);
            for(int seat=0;seat<2;seat++)
            {
                if(id==null)
                {
                    if(sleepers[seat]) sleepers[seat].enabled=false;
                    continue;
                }
                if(!sleepers[seat])
                {
                    var body=new GameObject("Sleeping Cellarer",typeof(MeshFilter),typeof(MeshRenderer));
                    body.transform.SetParent(transform,false);
                    int side=2*seat-1;
                    body.transform.localPosition=new(0,FreightCase.BedFloor,side*FreightCase.BedChannel);
                    body.transform.localRotation=Quaternion.LookRotation(Vector3.right*side,Vector3.up);
                    sleepers[seat]=body.GetComponent<MeshRenderer>();
                }
                sleepers[seat].enabled=true;
                rig.Resting(sleepers[seat],cargo.Value.bed.Animal(cargo.Value.town,seat));
            }
        }

        // Green, then an amber pulse in the last hour and a red bar in the last quarter.
        void Charge(double wh)
        {
            double minutes=wh*60/FounderCargo.HoldW;
            bool dark=wh<0 || minutes is >15 and <=60 && Time.time%1.2f>.7f;
            var glass=dark?FreightCase.Palette[FreightCase.Ink]:minutes<=15?FreightCase.LastReserve:
                minutes<=60?FreightCase.LowReserve:FreightCase.Palette[FreightCase.IndicatorReady];
            // An almost empty bar would hide the warning, so the last hour keeps a quarter.
            float level=Mathf.Max(.25f,(float)(wh/FounderCargo.CapacityWh));
            foreach(var gauge in gauges)
            {
                gauge.localScale=new(level,1,1);
                var skin=gauge.GetComponent<MeshRenderer>();
                if(skin.sharedMaterial!=glass) skin.sharedMaterial=glass;
            }
        }
    }
}
