using System;
using System.Collections.Generic;
using UnityEngine;
using static Heliopause.FreightCase;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // The terrain and the bag stand still in the cabinet's frame, even when
    // the vessel moves. Only the last bend rises as liquid enters the bag.
    internal sealed class PillowHose : IDisposable
    {
        const float Radius=.023f, Ferrule=.165f;
        readonly List<Vector3> way=new(12), laid=new(166), path=new(166);
        readonly Func<Vector3,float> floor;
        readonly Stamp ferrule, indicator;
        HomeCord tube;
        Transform outlet,intake,flow;
        Vector3 centre,low;
        Quaternion axes;
        Perch spot;
        float bay;
        int grams=-1, terrain;

        internal PillowHose()
        {
            floor=Floor;
            // Bore, sight glass, two protective ribs, and a ribbed strain relief.
            var c=new FreightCasting();
            c.Body(Steel,new(0,0,8),76,76,16,38,3);
            c.Body(Alloy,new(0,0,24),68,68,16,34,3);
            c.Body(Ink,new(0,0,66),48,48,68,24,3);
            for(int s=-1;s<=1;s+=2) c.Body(Steel,new(s*29,0,66),6,8,74,3,1);
            c.Body(Steel,new(0,0,106),66,66,12,33,2);
            c.Body(Boot,new(0,0,138),54,54,54,27,3);
            for(int i=0;i<3;i++) c.Body(Alloy,new(0,0,118+12*i),59,59,5,29.5f,1);
            ferrule=new Stamp("Transfer hose connector",c);
            c.Body(6,new(0,0,0),50,50,7,25,1);
            indicator=new Stamp("Transfer flow witness",c);
        }

        float Floor(Vector3 p)
        {
            var d=axes*(p-centre);
            double east=spot.East+d.x,north=spot.North+d.z;
            float h=OceanWorld.TryLand(east,north,out float deck,out _)
                ? deck+LandingGear.Feet[0].y : OceanWorld.Height(east,north);
            // Haul sets the tube axis to 0.8 radii above the supplied surface.
            return centre.y+(h-spot.Level)+Radius*.2f;
        }

        // In plan there are only two obstacles. Use their eight corners to
        // take the shortest clear path, even if both fittings face away.
        void Route(Vector3 start,Vector3 end,Vector3 outward,Quaternion tank)
        {
            Vector3 right=Vector3.ProjectOnPlane(tank*Vector3.right,Vector3.up).normalized;
            var facing=Quaternion.LookRotation(Vector3.Cross(right,Vector3.up));
            var back=Quaternion.Inverse(facing);
            var cabinet=new Bounds(default,new Vector3(2.12f,100,1.08f));
            var bag=new Bounds(default,new Vector3(1.86f,100,3.02f));
            static bool Blocks(Bounds box,Vector3 a,Vector3 b)
            {
                Vector3 d=b-a;
                return box.Contains(a) || box.Contains(b) ||
                    box.IntersectRay(new Ray(a,d),out var t) && t*t<d.sqrMagnitude;
            }
            Span<Vector3> nodes=stackalloc Vector3[10];
            nodes[0]=start+Vector3.back*.40f;
            nodes[1]=end+outward*.32f;
            // A tank parked close beside the cabinet needs to turn sooner.
            if(bag.Contains(back*(nodes[0]-centre))) nodes[0]=start+Vector3.back*.14f;
            if(cabinet.Contains(nodes[1])) nodes[1]=end+outward*.055f;
            for(int i=0;i<4;i++)
            {
                int x=i<2 ? -1 : 1,z=(i&1)==0 ? -1 : 1;
                nodes[2+i]=new(x*1.20f,0,z*.68f);
                nodes[6+i]=centre+facing*new Vector3(x*1.07f,0,z*1.65f);
            }
            Span<float> cost=stackalloc float[10];
            Span<int> prior=stackalloc int[10];
            Span<bool> done=stackalloc bool[10];
            done.Clear();
            cost.Fill(float.PositiveInfinity);
            cost[0]=0;
            for(int i=0;i<nodes.Length;i++) nodes[i].y=0;
            for(;;)
            {
                int i=-1;
                for(int k=0;k<nodes.Length;k++)
                    if(!done[k] && cost[k]<float.PositiveInfinity && (i<0 || cost[k]<cost[i])) i=k;
                if(i<0 || i==1) break;
                done[i]=true;
                for(int j=1;j<nodes.Length;j++)
                {
                    if(done[j]) continue;
                    Vector3 a=nodes[i],b=nodes[j];
                    float next=cost[i]+Vector3.Distance(a,b);
                    if(next>=cost[j] || Blocks(cabinet,a,b) || Blocks(bag,back*(a-centre),back*(b-centre))) continue;
                    prior[j]=i;
                    cost[j]=next;
                }
            }
            way.Clear();
            way.Add(start);
            way.Add(nodes[0]);
            if(cost[1]<float.PositiveInfinity)
                for(int i=prior[1];i!=0;i=prior[i]) way.Insert(2,nodes[i]);
            way.Add(nodes[1]);
            way.Add(end);
            HomeCord.Haul(laid,way,Vector3.back,outward,Radius,.09f,0,0,floor);
        }

        internal void Show(Expedition game,Transform terminal,float x,Shipment job)
        {
            if(!job.Spot.Locate(game,out var pose))
            {
                if(tube!=null) tube.Visible=false;
                if(outlet) outlet.gameObject.SetActive(false);
                if(intake) intake.gameObject.SetActive(false);
                return;
            }
            if(tube==null)
            {
                tube=new HomeCord("Freight transfer hose",terminal);
                outlet=ferrule.Instance(terminal);
                intake=ferrule.Instance(terminal);
                flow=indicator.Instance(outlet);
            }
            tube.Visible=true;
            if(!outlet.gameObject.activeSelf) outlet.gameObject.SetActive(true);
            if(!intake.gameObject.activeSelf) intake.gameObject.SetActive(true);

            // An illuminated float moves inside the outlet's sight glass.
            float t=Repeat(Time.time*1.55f,1);
            if(job.Stage==FreightStage.Draining) t=1-t;
            flow.localPosition=new(0,0,Lerp(.039f,.093f,t));
            int kind=Pillow.Kind(job.Origin);
            var local=terminal.InverseTransformPoint(pose.position);
            var tank=Quaternion.Inverse(terminal.rotation)*pose.rotation;
            if(laid.Count==0 || terrain!=ImpactField.Version || !job.Spot.Same(spot) || x!=bay || (centre-local).sqrMagnitude>.0001f)
            {
                spot=job.Spot;
                centre=local;
                axes=game.Rotation*terminal.rotation;
                terrain=ImpactField.Version;
                bay=x;
                Vector3 outward=tank*Vector3.left;
                low=centre+tank*PillowShape.Port(kind,0);
                outlet.SetLocalPositionAndRotation(new(x,1.056f,-.274f),Quaternion.LookRotation(Vector3.back));
                intake.localRotation=Quaternion.LookRotation(outward);
                Route(outlet.localPosition+Vector3.back*Ferrule,low+outward*Ferrule,outward,tank);
                grams=-1;
            }
            if(grams==job.Grams) return;
            grams=job.Grams;
            intake.localPosition=centre+tank*PillowShape.Port(kind,grams);
            Vector3 lift=intake.localPosition-low;
            path.Clear();
            path.AddRange(laid);
            // Measure along the hose. A tight return can bring an unrelated
            // section right past the intake and it must stay on the ground.
            float reach=0;
            for(int i=laid.Count-1;i>=2 && reach<.8f;i--)
            {
                path[i]+=lift*(1-SmoothStep(0,1,InverseLerp(.07f,.8f,reach)));
                reach+=Vector3.Distance(laid[i],laid[i-1]);
            }
            tube.Clear();
            tube.Add(path,Radius);
            tube.Present();
        }

        public void Dispose()
        {
            tube?.Dispose();
            if(outlet) UnityEngine.Object.Destroy(outlet.gameObject);
            if(intake) UnityEngine.Object.Destroy(intake.gameObject);
            ferrule.Dispose();
            indicator.Dispose();
        }
    }
}
