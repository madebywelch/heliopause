using System;
using System.Collections.Generic;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    public sealed partial class FloraField
    {
        // A storm turns the leaves, but recruitment follows the long-term
        // fetch (Shoreline), not the wave currently passing over this root.
        internal static bool BacksilverSite(int planet,float depth,float fetch,float marsh,
            float bedrock,float up,float loose,float celsius) =>
            planet==0 && depth is >=.15f and <=.50f && fetch<=.16f && marsh>=.26f &&
            bedrock<.5f && up>=.99f && loose==0 && celsius>0;

        internal readonly List<(double x,double z,float bed,Vector2 away,int age)> silver=new();
        readonly Vector3[] silverRocks=new Vector3[1536];
        readonly Mesh[] silverFans=new Mesh[6];
        Material silverSkin;
        double silverEast=double.NaN,silverNorth;
        int silverFrame;

        internal void SurveySilver(double x,double z)
        {
            x=Math.Round(x);
            z=Math.Round(z);
            silver.Clear();
            plates.Clear();
            silverEast=x;
            silverNorth=z;
            silverFrame=Time.frameCount;
            int count=RockSurvey?.Invoke(x,z,96,silverRocks)??0;
            for(int i=0;i<count;i++)
            {
                var rock=silverRocks[i];
                if(rock.z<.6f) continue;
                // RockSurvey returns offsets as floats. Pin the centre to
                // centimetres before seeding the runners across origin shifts.
                int ex=(int)Math.Round((x+rock.x)*100),nz=(int)Math.Round((z+rock.y)*100);
                double e=ex*.01,n=nz*.01;
                if(!TryFloor(e,n,out float baseY)) continue;
                float water=Waterline(e,n)-OpenOcean.Draft;
                if(RiverTree(World)) Raft(e,n,rock.z,baseY,water,SiteSeed(0,ex,nz)|1);
                if(water-baseY is <.12f or >1.5f || water-baseY>rock.z || Coast(e,n).y>.20f) continue;
                // Same shore normal as SeaState.Breaker, pointing out to sea.
                float right=Coast(e+4,n).x,left=Coast(e-4,n).x,top=Coast(e,n+4).x,bottom=Coast(e,n-4).x;
                if(right==Shoreline.Range || left==Shoreline.Range || top==Shoreline.Range || bottom==Shoreline.Range) continue;
                var away=new Vector2(right-left,top-bottom);
                if(away.sqrMagnitude<1) continue;
                away.Normalize();
                uint state=SiteSeed(0,ex,nz)|1;
                float reach=1.72f*rock.z+.65f;
                int half=Mathf.CeilToInt(reach);
                int gap=Mathf.FloorToInt(Draw(ref state)*(2*half-1))-half+1;
                for(int j=-half;j<=half;j++)
                {
                    float angle=.94f*(j+.22f*(Draw(ref state)-.5f))/half;
                    float radius=reach+.48f*(Draw(ref state)-.5f);
                    int age=Mathf.Clamp(5-(int)(3*Mathf.Abs(angle)+2*Draw(ref state)),0,5);
                    if(j==gap) continue;
                    float along=radius*Mathf.Sin(angle),back=radius*Mathf.Cos(angle);
                    double u=e-away.x*back+away.y*along,v=n-away.y*back-away.x*along;
                    if(!CachedFloor(u,v,out float bed,out var normal) || water-bed is <.15f or >.50f ||
                        OverlapsRock(u,v,.2f) || GroundLedger.Disturbed(u,v)) continue;
                    var coast=Coast(u,v);
                    if(coast.x<=0) continue;
                    var h=Habitat.Sample(u,v,bed,normal);
                    if(BacksilverSite(World,-h.Clearance,coast.y,h.Region.Marsh,h.Bedrock,normal.y,h.Sand,h.Zone.Celsius))
                        silver.Add((u,v,bed,away,age));
                }
            }
        }

        static Mesh SilverFan(int age,int detail) => Backsilver.Build(.1f+.18f*age,(uint)(11+age),detail);

        void DrawSilver(Vector3 camera,Quaternion inv)
        {
            if(world!=0 || shut || Mathf.Abs(height+camera.y)>64) return;
            double x=east+camera.x,z=north+camera.z;
            if(double.IsNaN(silverEast) || Math.Abs(x-silverEast)>14 || Math.Abs(z-silverNorth)>14 ||
                Time.frameCount-silverFrame>=30) SurveySilver(x,z);
            DrawPlates(camera,inv);
            foreach(var plant in silver)
            {
                var p=new Vector3((float)(plant.x-east),plant.bed-height,(float)(plant.z-north));
                var delta=p-camera;
                float square=delta.sqrMagnitude;
                if(square>=64*64 || view.cone!=Vector3.zero && !view.Visible(delta,square,3,18*18)) continue;
                float distance=Mathf.Sqrt(square);
                float scale=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(42,64,distance));
                int age=plant.age;
                if(!silverSkin) silverSkin=Backsilver.Skin();
                if(!silverFans[age]) silverFans[age]=SilverFan(age,0);
                var turn=Quaternion.LookRotation(new Vector3(plant.away.x,0,plant.away.y));
                var draw=new RenderParams(silverSkin){receiveShadows=true,shadowCastingMode=nearParams.shadowCastingMode};
                Graphics.RenderMesh(draw,silverFans[age],0,Matrix4x4.TRS(inv*p,inv*turn,Vector3.one*scale));
            }
        }
    }
}
