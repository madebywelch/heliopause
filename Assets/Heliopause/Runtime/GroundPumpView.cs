using System;
using System.Collections.Generic;
using UnityEngine;
using Part=Heliopause.GroundKit.Part;

namespace Heliopause
{
    internal sealed class GroundPumpView : IDisposable
    {
        internal static readonly Vector3 Tank=new(-2,0,1);
        // The small connector seats on the left face of the motor switch box.
        internal static readonly Vector3 Socket=new(-.117f,.237f,0);
        internal const float PlugScale=.35f;
        readonly Transform root, caps, strainer;
        readonly SkinnedMeshRenderer tank;
        readonly GroundHose outlet;
        readonly HomeCord lead, suction;
        readonly List<Vector3> path=new(), inlet=new();
        Perch site;
        Vector3 intake, end;
        readonly Plane[] frustum=new Plane[6];
        float depth, level=-1, shaken;
        bool laid, plugged, shaking, surface;

        internal GroundPumpView(Transform parent)
        {
            root=new GameObject("Oil pump").transform;
            root.SetParent(parent,false);
            GroundGear.Build(Part.Pump,root);
            caps=GroundGear.Build(Part.Caps,root);
            tank=GroundGear.Tank(root);
            strainer=GroundGear.Build(Part.Strainer,root);
            strainer.localRotation=Quaternion.LookRotation(Vector3.down);
            outlet=new GroundHose("Pillow hose",root,GroundKit.HoseRadius,true);
            suction=new HomeCord("Suction hose",root);
            lead=new HomeCord("Ship cable",root);
        }

        internal bool Visible { set => root.gameObject.SetActive(value); }

        float Floor(Vector3 p)
        {
            var offset=site.Pose*p;
            double x=site.East+offset.x,z=site.North+offset.z;
            return GroundLedger.Top(x,z,OceanWorld.IntactHeight(x,z))-site.Level;
        }

        // How far the hole reaches from the hose towards the pump, and the
        // height of the ground there. No more than the hose hangs down.
        float Rim(Vector3 pump,out float height)
        {
            var way=new Vector3(pump.x-intake.x,0,pump.z-intake.z);
            float most=Mathf.Min(way.magnitude-.3f,depth), reach=0;
            way.Normalize();
            var p=intake;
            while(reach<most && Sunk(p)) p=intake+way*(reach=Mathf.Min(most,reach+.1f));
            height=Mathf.Max(Floor(p),Whole(p)-.15f);
            return reach;
        }

        float Whole(Vector3 p)
        {
            var offset=site.Pose*p;
            return OceanWorld.IntactHeight(site.East+offset.x,site.North+offset.z)-site.Level;
        }

        bool Sunk(Vector3 p) => Floor(p)<Whole(p)-.15f;

        // Wider than the hose by more than it jumps, for its shadow and for a
        // head that still turns in this frame.
        bool Seen(Camera eyes)
        {
            var bounds=suction.Bounds;
            bounds.Expand(4);
            GeometryUtility.CalculateFrustumPlanes(eyes,frustum);
            return GeometryUtility.TestPlanesAABB(frustum,bounds);
        }

        internal void Show(Camera eyes,GroundPump kit,Pose pose,float drop,bool shake,Vector3 port,Vector3 facing=default)
        {
            root.SetPositionAndRotation(pose.position,pose.rotation);
            bool moved=!site.Same(kit.Site);
            site=kit.Site;
            float fill=kit.Grams/(float)GroundPump.Capacity;
            if(moved)
            {
                var middle=Tank+Vector3.up*(Floor(Tank)+.02f);
                var ahead=new Vector3(0,Floor(Tank+Vector3.forward)-Floor(Tank-Vector3.forward),2);
                var right=new Vector3(2,Floor(Tank+Vector3.right)-Floor(Tank-Vector3.right),0);
                tank.transform.SetLocalPositionAndRotation(middle,Quaternion.LookRotation(-ahead,Vector3.Cross(ahead,right)));
            }
            GroundGear.Fill(tank,fill);
            if(moved || Mathf.Abs(fill-level)>.01f)
            {
                level=fill;
                var from=GroundKit.Outlet;
                var to=GroundKit.TankPort(fill).From(tank.transform.localPosition,tank.transform.localRotation);
                HomeCord.Route(path,from.At,from.Out,to.At,to.Out,GroundKit.HoseRadius,.15f,Floor);
                outlet.Lay(path);
            }
            if(moved || plugged!=kit.Plugged || (end-port).sqrMagnitude>.01f)
            {
                plugged=kit.Plugged;
                end=port;
                lead.Visible=plugged;
                if(plugged)
                {
                    var start=Socket+Vector3.left*(PlugScale*.205f);
                    HomeCord.Route(path,start,Vector3.left,end,facing,.009f,.18f,Floor);
                    lead.Clear();
                    lead.Add(path,.009f);
                    lead.Present();
                }
            }
            bool redraw=moved || surface!=kit.Surface || laid!=kit.Laid || intake!=kit.Intake || depth!=drop;
            if(redraw)
            {
                surface=kit.Surface;
                laid=kit.Laid;
                intake=kit.Intake;
                depth=drop;
                caps.gameObject.SetActive(!laid);
                suction.Visible=laid;
                strainer.gameObject.SetActive(laid);
                if(laid)
                {
                    var from=GroundKit.Suction;
                    var tip=intake+Vector3.up*(kit.Surface?Floor(intake)+.08f:from.At.y-depth);
                    // A stiff hose does not follow the wall of a wide hole down. It bends
                    // over the rim in a quarter circle and hangs from there.
                    float bend=Rim(from.At,out float rim);
                    float Hang(Vector3 p)
                    {
                        float inside=bend-new Vector2(p.x-intake.x,p.z-intake.z).magnitude, y=Floor(p);
                        return inside<=0?y:Mathf.Max(y,rim-bend+Mathf.Sqrt(bend*bend-inside*inside));
                    }
                    var hang=new Vector3(intake.x,Mathf.Max(tip.y,rim+.1f-bend),intake.z);
                    HomeCord.Route(inlet,from.At,from.Out,hang,Vector3.up,GroundKit.HoseRadius,.08f,Hang,round:false);
                    if(tip.y<hang.y) inlet.Add(tip);
                    strainer.localPosition=tip;
                }
            }
            // A new route, the first jump and coming to rest are always drawn. In
            // between it jumps only for eyes that see it, and not in a pause.
            if(laid && (redraw || shake!=shaking || shake && shaken!=Time.time && Seen(eyes)))
            {
                path.Clear();
                for(int i=0;i<inlet.Count;i++)
                {
                    float jump=shake && i>1 && i<inlet.Count-2?.035f*(1+Mathf.Sin(42*Time.time-i)):0;
                    path.Add(inlet[i]+Vector3.up*jump);
                }
                HomeCord.RoundBends(path,GroundKit.Suction.Out,Vector3.up);
                suction.Clear();
                suction.Add(path,GroundKit.HoseRadius);
                suction.Present();
                shaking=shake;
                shaken=Time.time;
            }
        }

        public void Dispose()
        {
            lead.Dispose();
            suction.Dispose();
            outlet.Dispose();
            if(root) UnityEngine.Object.Destroy(root.gameObject);
        }
    }
}
