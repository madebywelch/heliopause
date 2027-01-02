using System; using System.IO; using System.IO.Compression; using System.Threading.Tasks; using UnityEngine;
// The wear of the multi-tool's shell: bash Tools/ToolView/run.sh OUT ceramic writes MultiToolShell.png,
// which belongs in Assets/Heliopause/Models/Resources. Left to right from the ring to the glass, upwards
// round the neck from below. It multiplies the colour of the glaze, so white is a clean place. The
// lowest rows stay white for every part that has no place of its own on it.
namespace Heliopause {
public sealed partial class HeldTools {
 static float Hash(int x,int y){ uint h=(uint)x*374761393u+(uint)y*668265263u; h=(h^(h>>13))*1274126177u; return ((h^(h>>16))&0xffff)/65535f; }
 static float Noise(float x,float y){ int i=(int)MathF.Floor(x),j=(int)MathF.Floor(y); float u=x-i,v=y-j; u=u*u*(3-2*u); v=v*v*(3-2*v); return (Hash(i,j)*(1-u)+Hash(i+1,j)*u)*(1-v)+(Hash(i,j+1)*(1-u)+Hash(i+1,j+1)*u)*v; }
 static float Cloud(float x,float y){ float s=0,a=.5f; for(int o=0;o<4;o++){s+=a*Noise(x,y);x=x*2.03f+17;y=y*2.03f+9;a*=.5f;} return s/.9375f; }
 // u in mm along the shell, angle round it from the right over the top.
 internal static Vector3 Glaze(float u,float angle){
  float l=Mathf.Clamp(u,0,Casting.Long), y=Casting.Girth(l)*angle, gap=Casting.Gap(l,angle), pocket=Casting.Pocket(l,angle);
  float edge=MathF.Min(MathF.Max(0,gap-1.1f),MathF.Min(MathF.Abs(pocket-3.4f),MathF.Min(MathF.Abs(u-2),MathF.Abs(u-Casting.Long-4))));
  float often=Cloud(u*.09f,y*.09f+40), fine=Cloud(u*.95f,y*.95f);
  // Chips on the edges show the darker body below the glaze, most where hands and rock reach.
  float chip=Casting.Ease(.52f,.57f,fine-.42f*edge+.55f*(often-.60f));
  // A few knocks away from any edge.
  float knock=Casting.Ease(.90f,.92f,Noise(u*.21f+91,y*.21f))*Casting.Ease(.60f,.64f,fine);
  float bare=MathF.Min(1,chip+.8f*knock);
  // Dust lies on what looks up and stays where a cloth does not reach.
  float up=MathF.Max(0,MathF.Sin(angle)), corner=Casting.Ease(6,0,MathF.Min(gap,MathF.Abs(pocket-2)));
  float dust=Casting.Ease(.36f,.78f,Cloud(u*.16f+7,y*.16f))*(.16f+.34f*up)+.42f*corner*Casting.Ease(.3f,.7f,Cloud(u*.3f,y*.3f+70));
  if(u<14) dust+=.25f*Casting.Ease(14,0,u)*Cloud(u*.35f,y*.35f);
  // Hair scratches, all a little across the length.
  float way=u*.96f+y*.28f, across=y*.96f-u*.28f, hair=Casting.Ease(.90f,.97f,Noise(way*.055f+13,across*5.2f))*Casting.Ease(.45f,.65f,Noise(u*.08f,y*.08f+5));
  float tone=.965f+.05f*(Cloud(u*.05f+3,y*.05f)-.5f);
  var c=new Vector3(1,1,1)*tone; Vector3 Mix(Vector3 a,Vector3 b,float t)=>a+(b-a)*Math.Clamp(t,0,1);
  c=Mix(c,new(.74f,.63f,.49f),dust*.8f); c=Mix(c,new(.66f,.62f,.57f),hair*.5f);
  c=Mix(c,new(.36f,.35f,.34f),bare*.92f);
  c=c*(1-.55f*Casting.Ease(1.25f,.5f,gap)); // grime in the seams
  c=c*(1-.22f*Casting.Ease(2.2f,-.6f,pocket));
  return c; }
 // Linear values from a place on the map, as the game's sampler reads them.
 internal static Vector3 Glaze(Vector2 uv)=>uv.y<.03f?new(1,1,1):Glaze(uv.x*Casting.Whole,(uv.y-.04f)/.96f*2*MathF.PI-MathF.PI*.5f);
 internal static void Glaze(string file){ const int W=1024,H=2048; var rgb=new byte[W*H*3]; static byte G(float x)=>(byte)Math.Clamp(MathF.Round(255*(x<=.0031308f?12.92f*x:1.055f*MathF.Pow(x,1/2.4f)-.055f)),0,255);
  Parallel.For(0,H,row=>{ for(int x=0;x<W;x++){ var c=Glaze(new Vector2((x+.5f)/W,1-(row+.5f)/H)); int i=(row*W+x)*3; rgb[i]=G(c.x);rgb[i+1]=G(c.y);rgb[i+2]=G(c.z);} });
  File.WriteAllBytes(file,View.Png(W,H,rgb)); }
} }
