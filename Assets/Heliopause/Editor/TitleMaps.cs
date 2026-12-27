using System.IO;
using UnityEditor;
using UnityEngine;

namespace Heliopause
{
    // Draws the title's prepared pictures: the weather below, its close detail,
    // the dust behind the stars and the air's table of light loss. All of them
    // take far longer than a frame, so the game only loads them.
    static class TitleMaps
    {
        const string Folder="Assets/Heliopause/Models/Resources/Title/";

        [MenuItem("Heliopause/Bake title pictures")]
        public static void Bake()
        {
            Directory.CreateDirectory(Folder);
            var draw=new Material(Shader.Find("Hidden/Heliopause/Title maps"));
            draw.SetVectorArray("_Eddies",TitleView.Eddies);
            draw.SetVectorArray("_Bends",new Vector4[]{new(1.75f,2.4f,1.15f,1),new(1.2f,2.0f,1.3f,.8f),new(2.1f,2.7f,1.1f,.95f),new(.7f,1.9f,1.2f,.7f),new(1.5f,2.2f,1.2f,.8f)});
            Draw(draw,0,4096,2048,"Clouds",false);
            Draw(draw,1,1024,1024,"CloudDetail",false);
            Draw(draw,2,2048,1024,"Dust",false);
            Draw(draw,3,256,512,"Loss",true);
            Object.DestroyImmediate(draw);
        }

        static void Draw(Material draw,int pass,int width,int height,string name,bool table)
        {
            var format=table ? RenderTextureFormat.ARGBHalf : RenderTextureFormat.ARGB32;
            var target=new RenderTexture(width,height,0,format,RenderTextureReadWrite.Linear);
            var prior=RenderTexture.active;
            RenderTexture.active=target;
            // A strip at a time, or the driver gives up on so long a draw.
            const int strips=32;
            for(int i=0;i<strips;i++)
            {
                draw.SetVector("_Strip",new Vector4((float)i/strips,1f/strips,0,0));
                draw.SetPass(pass);
                GL.Viewport(new Rect(0,0,width,height));
                Graphics.DrawProceduralNow(MeshTopology.Triangles,6);
                GL.Flush();
            }
            var image=new Texture2D(width,height,table?TextureFormat.RGBAHalf:TextureFormat.RGBA32,false,true);
            image.ReadPixels(new Rect(0,0,width,height),0,0);
            RenderTexture.active=prior;
            string path=Folder+name+(table?".exr":".png");
            File.WriteAllBytes(path,table?image.EncodeToEXR():image.EncodeToPNG());
            Object.DestroyImmediate(target);
            Object.DestroyImmediate(image);
            AssetDatabase.ImportAsset(path);
            var import=(TextureImporter)AssetImporter.GetAtPath(path);
            import.sRGBTexture=false;
            import.maxTextureSize=4096;
            import.mipmapEnabled=pass<2;
            import.wrapModeU=pass<2?TextureWrapMode.Repeat:TextureWrapMode.Clamp;
            import.wrapModeV=pass==1?TextureWrapMode.Repeat:TextureWrapMode.Clamp;
            import.filterMode=pass<2?FilterMode.Trilinear:FilterMode.Bilinear;
            import.anisoLevel=pass<2?8:1;
            import.alphaSource=pass==1?TextureImporterAlphaSource.FromInput:TextureImporterAlphaSource.None;
            import.alphaIsTransparency=false;
            import.textureCompression=table?TextureImporterCompression.Uncompressed:TextureImporterCompression.CompressedHQ;
            import.SaveAndReimport();
            Debug.Log("TITLE baked "+path);
        }
    }
}
