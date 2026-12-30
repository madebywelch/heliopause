using UnityEngine;
using UnityEngine.Rendering;
using static Heliopause.FreightCase;

namespace Heliopause
{
    // The standard freight envelope on its side, with the window towards the keeper.
    internal sealed class KeeperCase
    {
        readonly Stamp shell;
        readonly Material glass;
        internal readonly Transform Frame;

        internal KeeperCase(Transform mount)
        {
            glass=Lens("Cold sleep window",0x9bd5e7,.96f,0);
            var tint=glass.GetColor("_BaseColor");
            tint.a=.09f;
            glass.SetColor("_BaseColor",tint);
            glass.SetOverrideTag("RenderType","Transparent");
            glass.SetFloat("_Surface",1);
            glass.SetInt("_SrcBlend",(int)BlendMode.SrcAlpha);
            glass.SetInt("_DstBlend",(int)BlendMode.OneMinusSrcAlpha);
            glass.SetInt("_ZWrite",0);
            glass.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            glass.renderQueue=(int)RenderQueue.Transparent;

            var paints=new Material[Palette.Length+1];
            Palette.CopyTo(paints,0);
            paints[Palette.Length]=glass;
            var c=new FreightCasting();
            c.Body(Shell,new(0,0,100),452,252,152,24,10);
            c.Body(Alloy,new(0,0,22),454,254,12,23,4);
            c.Body(Boot,new(0,0,14),450,250,6,22,2);
            c.Body(Ink,new(0,0,7),430,230,10,18,4);
            for(int side=-1;side<=1;side+=2)
            {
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
        }

        internal void Dispose()
        {
            shell.Dispose();
            Object.Destroy(glass);
        }
    }
}
