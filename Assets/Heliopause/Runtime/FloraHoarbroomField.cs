using System;
using UnityEngine;
using static Heliopause.OceanWorld;
using static UnityEngine.Mathf;

namespace Heliopause
{
    public sealed partial class FloraField
    {
        // The same roots and weather history for a late guest and a returning pilot.
        internal sealed class Broom
        {
            internal readonly double x,z;
            internal readonly WorldClimate.OchreAir air;
            internal readonly Quaternion turn;
            readonly float productive,scale;
            readonly Vector3 point,axis;
            internal Mesh mesh;
            internal FloraHoarbroom state;
            double next=double.NegativeInfinity;
            int last=-1;
            bool broken;
            float size;

            Broom(double x,double z,WorldClimate.OchreAir air,float productive,ref uint random)
            {
                (this.x,this.z,this.air,this.productive)=(x,z,air,productive);
                point=Point(x/Radius,z/Radius);
                turn=Quaternion.AngleAxis(360*Draw(ref random),Vector3.up);
                axis=turn*Vector3.right;
                scale=.67f+.38f*Draw(ref random);
            }

            internal static Broom Survey(int i,int j)
            {
                uint random=SiteSeed(Ochre,i,j)|1;
                double x=i*BroomSpacing+4d+12*Draw(ref random),z=j*BroomSpacing+4d+12*Draw(ref random);
                if(!TryLand(x,z,out float deck,out var up)) return null;
                float ground=deck+LandingGear.Feet[0].y;
                var h=Habitat.Sample(x,z,ground,up);
                if(h.Sand>.5f || h.Bedrock<=.55f || h.Wind>=.49f || h.Zone.Celsius is <14 or >22) return null;
                var air=new WorldClimate.OchreAir(x,z);
                if(air.Damp(Vector3.zero)<.72f) return null;
                // Sample six fixed nights, independent of the observer's arrival.
                var day=WorldClimate.DayAt(Ochre,x/Radius,z/Radius,ground,0);
                int nights=0;
                for(int d=0;d<6;d++)
                for(int k=1;k<=6;k++)
                {
                    double t=day.Sunrise+(d+1-k/14.0)*day.Length;
                    if(!air.At(t,t).FreezingFog) continue;
                    nights++;
                    break;
                }
                return nights>=3 ? new Broom(x,z,air,nights/6f,ref random) : null;
            }

            internal FloraHoarbroom Weather(double now,double lead,double brushed)
            {
                var day=WorldClimate.DayAt(Ochre,x/Radius,z/Radius,air.Floor,now);
                double rise=now+day.Sunrise-(day.Sunlit?day.Length:0);
                double hour=6+24*(now-rise)/day.Length;
                FloraHoarbroom result=default;
                if(hour>=12 || day.Now>=32) return result;
                // Integrate from dusk, not from the frame the patch streamed in.
                // Shorter steps after dawn resolve the melt and the leaf margins.
                for(double t=rise-day.Length*.5;t<now;)
                {
                    double end=Math.Min(now,t+(t<rise?1800:300));
                    double mid=(t+end)*.5;
                    var dew=air.At(mid,mid+lead);
                    float wind=mid>=brushed && dew.FreezingFog ?
                        Vector3.Dot(axis,new Squall.FrontReading(Ochre,point,(float)(mid+lead),air.Floor).SurfaceWind) : 0;
                    result.Advance((float)(end-t)/3600,(float)(6+24*(end-rise)/day.Length),
                        dew.Air,dew.FreezingFog?1:0,wind);
                    t=end;
                }
                return result;
            }

            internal float Update(FloraField field,double now,double lead)
            {
                var hit=field.tread.Look(Ochre,field.seed,x,z,.48f);
                int stamp=hit.Live?hit.last:-1;
                bool snapped=Max(hit.press,hit.sweep)>FloraTread.Tread;
                if(mesh && now>=next-60 && now<next && stamp==last && broken==snapped) return size;
                next=Math.Floor(now/60)*60+60;
                last=stamp;
                double brushed=hit.Live?hit.last/(double)FloraTread.Ticks:double.NegativeInfinity;
                broken=snapped;
                // 2.3 g per hollow tube, 0.25 g per productive day. The bulb survives.
                float fraction=broken ? Clamp01((float)((next-60-brushed)/SolarSystem.DayOf(Ochre))*productive*.25f/(112*2.3f)) : 1;
                size=scale*Pow(fraction,1f/3);
                var fresh=Weather(next-60,lead,brushed);
                if(!mesh || fresh.Left!=state.Left || fresh.Right!=state.Right || fresh.Leaves!=state.Leaves)
                {
                    if(!mesh) mesh=new Mesh {name="Hoarbroom"};
                    state=fresh;
                    field.straw??=new HoarbroomMesh(0);
                    field.straw.Update(mesh,state,0,0,0,state.Ice>0 && state.Leaves>0?(float)(now%60):-1);
                }
                return size;
            }

            // Call after a mark is laid. Returns the ice it knocked off, once.
            // A mark that comes late, or none at all, returns zero.
            internal float Brush(FloraField field,double now,double lead)
            {
                if(!mesh || size<=0) return 0;
                var hit=field.tread.Look(Ochre,field.seed,x,z,.48f);
                if(!hit.Live || hit.last<=last || now-hit.last/(double)FloraTread.Ticks>2) return 0;
                var before=Weather(now,lead,last<0?double.NegativeInfinity:last/(double)FloraTread.Ticks);
                last=hit.last;
                next=double.NegativeInfinity; // Draw it bare in the next frame.
                return before.Brush();
            }

            // Middle of the fan above the root, leaning the way it grows.
            internal Vector3 Fan => turn*new Vector3(.3f,.9f,0)*size;
        }

        const int BroomSpacing=20;
        const int Across=7;
        internal readonly Broom[] brooms=new Broom[Across*Across];
        int broomX=int.MinValue,broomZ;
        HoarbroomMesh straw;
        HoarbroomVoice broomVoice;
        MaterialPropertyBlock broomCover;

        void ClearBrooms()
        {
            foreach(var site in brooms) if(site?.mesh) Destroy(site.mesh);
            Array.Clear(brooms,0,brooms.Length);
            broomX=int.MinValue;
        }

        void BrushBrooms(double left,double low,double right,double high)
        {
            if(world!=Ochre) return;
            const float pad=.75f;
            double now=game.EcologyTime;
            foreach(var site in brooms)
            {
                if(site==null || site.x<left-pad || site.x>right+pad || site.z<low-pad || site.z>high+pad) continue;
                float load=site.Brush(this,now,game.weather.Airflow.SeaTime-now);
                // Dug away or built over, it is no longer drawn.
                if(load<=0 || Scoured(site.x,site.z) || Homes.Overgrown(world,site.x,site.z,1)) continue;
                var at=new Vector3((float)(site.x-game.Latitude*Radius),site.air.Floor-game.Local.Position.y,
                    (float)(site.z-game.SurfaceAngle*Radius))+site.Fan;
                (broomVoice??=new HoarbroomVoice(game)).Fall(Quaternion.Inverse(game.Rotation)*at,load);
            }
        }

        void DrawBrooms(Vector3 camera,Quaternion inv)
        {
            if(Abs(height+camera.y)>320) return;
            int cx=(int)Math.Floor((east+camera.x)/BroomSpacing),cz=(int)Math.Floor((north+camera.z)/BroomSpacing);
            if(cx!=broomX || cz!=broomZ)
            {
                const int half=Across/2;
                for(int j=cz-half;j<=cz+half;j++)
                for(int i=cx-half;i<=cx+half;i++)
                {
                    if(broomX!=int.MinValue && Math.Abs(i-broomX)<=half && Math.Abs(j-broomZ)<=half) continue;
                    int slot=(i%Across+Across)%Across+Across*((j%Across+Across)%Across);
                    if(brooms[slot]?.mesh) Destroy(brooms[slot].mesh);
                    brooms[slot]=Broom.Survey(i,j);
                }
                (broomX,broomZ)=(cx,cz);
            }
            double now=game.EcologyTime;
            foreach(var site in brooms)
            {
                if(site==null) continue;
                var p=new Vector3((float)(site.x-east),site.air.Floor-height,(float)(site.z-north));
                var delta=p-camera;
                float square=delta.sqrMagnitude;
                if(square>=60*60 || view.cone!=Vector3.zero && !view.Visible(delta,square,3,12*12)) continue;
                if(Scoured(site.x,site.z) || Homes.Overgrown(world,site.x,site.z,1) ||
                    !Ground(site.x,site.z,1,out float ground,out _)) continue;
                p.y=ground-height-.02f;
                float size=site.Update(this,now,game.weather.Airflow.SeaTime-now);
                if(size<=0) continue;
                var draw=nearParams;
                draw.matProps=broomCover??=new MaterialPropertyBlock();
                broomCover.SetVector("_PlantCoverage",new Vector4(1-SmoothStep(0,1,InverseLerp(38,60,Sqrt(square))),0,0,0));
                Graphics.RenderMesh(draw,site.mesh,0,Matrix4x4.TRS(inv*p,inv*site.turn,Vector3.one*size));
            }
        }
    }
}
