using UnityEngine;

namespace Heliopause
{
    // A beach under the turntable. The same sea as in the game runs up a slope of
    // seven in a hundred, with the plant in a third of a metre of still water.
    // Forward on the turntable is out to sea.
    internal sealed class FloraViewSurf
    {
        const int Stride=33, Width=7;
        const float Slope=.07f, Depth=.34f;
        readonly SeaState sea=new();
        readonly Texture2D floor, coast;

        public FloraViewSurf()
        {
            floor=Chart(TextureFormat.RGFloat);
            coast=Chart(TextureFormat.RGFloat);
            var ground=new Vector2[Stride*Width*Stride*Width];
            var shore=new Vector2[ground.Length];
            for(int z=0;z<Stride*Width;z++)
            for(int x=0;x<Stride*Width;x++)
            {
                // Metres out to sea from the plant, which stands in the middle of a tile.
                float away=(z%Stride-16)*OceanWorld.Spacing;
                ground[z*Stride*Width+x]=new Vector2(-OpenOcean.Draft-Depth-Slope*away,0);
                shore[z*Stride*Width+x]=new Vector2(Depth/Slope+away,1);
            }
            floor.SetPixelData(ground,0);
            coast.SetPixelData(shore,0);
            floor.Apply(false,true);
            coast.Apply(false,true);
        }

        static Texture2D Chart(TextureFormat format) =>
            new(Stride*Width,Stride*Width,format,false,true) {filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};

        public void Tick(float seconds)
        {
            sea.Sample(0,0,null,seconds);
            sea.Upload();
            Shader.SetGlobalTexture("_FloorAtlas",floor);
            Shader.SetGlobalTexture("_CoastAtlas",coast);
            Shader.SetGlobalVector("_FloorOrigin",new Vector4(16*OceanWorld.Spacing,16*OceanWorld.Spacing,1,1));
        }

        public void Dispose()
        {
            Object.Destroy(floor);
            Object.Destroy(coast);
        }
    }
}
