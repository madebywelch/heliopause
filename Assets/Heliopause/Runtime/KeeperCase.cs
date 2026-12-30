using UnityEngine;
using UnityEngine.Rendering;
using static Heliopause.FreightCase;

namespace Heliopause
{
    // The standard freight envelope on its side, with the window towards the keeper.
    internal sealed class KeeperCase
    {
        readonly Stamp shell;
        readonly Material glass,liner;
        internal static readonly Vector3 HandleCentre=new(0,-.203f,-.115f);
        internal readonly Transform Frame;

        internal KeeperCase(Transform mount)
        {
            glass=Lens("Cold sleep window",0x9bd5e7,.48f,0);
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

            liner=Lens("Cold sleep diffuser",0x79aabe,.24f,.48f);
            var paints=new Material[Palette.Length+2];
            Palette.CopyTo(paints,0);
            paints[Palette.Length]=glass;
            paints[Palette.Length+1]=liner;
            var c=new FreightCasting();
            c.Body(Shell,new(0,0,100),452,252,152,24,10);
            c.Body(Alloy,new(0,0,22),454,254,12,23,4);
            c.Body(Boot,new(0,0,14),450,250,6,22,2);
            c.Body(Palette.Length+1,new(0,0,7),430,230,10,18,4);

            // Leave knuckle room below the seal, with the freight grip across the palm.
            var handle=HandleCentre*1000;
            var across=Quaternion.Euler(0,90,0);
            c.Body(Boot,handle,36,34,128,15,4,across);
            for(int side=-1;side<=1;side+=2)
            {
                c.Body(Alloy,new(side*80,-167,handle.z),36,108,46,17,7);
                c.Body(Lock,handle+Vector3.right*(side*60),36,36,5,18,1,across);
                c.Body(Shell,new(0,side*112,-82),452,34,178,15,7);
                c.Body(Shell,new(side*210,0,-82),32,218,178,13,6);
                c.Body(Boot,new(0,side*96,-168),408,10,14,5,3);
                c.Body(Boot,new(side*194,0,-168),10,198,14,5,3);
                c.Body(Lock,new(side*212,0,-173),29,60,13,7,3);
                c.Body(Steel,new(side*212,5,-179),20,8,2,3,1);
                for(int end=-1;end<=1;end++)
                    c.Body(Boot,new(side*211,end*106,100),38,48,160,12,7);
            }
            c.Body(Palette.Length,new(0,0,-165),390,194,5,9,2);
            shell=new Stamp("Cold sleep case",c,paints);
            Frame=shell.Instance(mount);

            // Aim into the case from under the upper seal so the pane stays clear.
            var lamp=new GameObject("Sedge inspection light").AddComponent<Light>();
            lamp.transform.SetParent(Frame,false);
            lamp.transform.localPosition=new(0,.087f,-.155f);
            lamp.transform.localRotation=Quaternion.Euler(46,0,0);
            lamp.type=LightType.Spot;
            lamp.spotAngle=135;
            lamp.innerSpotAngle=105;
            lamp.range=.26f;
            lamp.intensity=.055f;
        }

        internal void Dispose()
        {
            shell.Dispose();
            Object.Destroy(glass);
            Object.Destroy(liner);
        }
    }
}
