using UnityEngine;

namespace Heliopause
{
    public sealed partial class TwoPilots
    {
        static void CheckServiceRoute()
        {
            var path=new TrikeHose().Path;
            foreach(var (spec,far,yaw) in new[]{(VehicleSpec.Trike,new Vector3(1.2f,TrikeModel.Deck,-11.2f),180f),(VehicleSpec.Drover,new(1.3f,TrikeModel.Deck,-16.25f),0)})
            {
                var (berth,home)=(spec.Hold.Start.position,spec.Hold.Start.rotation);
                Verify(Vehicle.InRange(spec,berth,home) && Vehicle.InBay(spec,far,Quaternion.Euler(0,yaw,0)) && !Vehicle.InRange(spec,far,Quaternion.Euler(0,yaw,0)) && !Vehicle.InRange(spec,berth+Vector3.up,home),
                    $"the {spec.Name}'s service reel reaches it in its berth, only on the deck and within hose length");
            }
            var top=VehicleSpec.Drover.Shape.Masts[0].y;
            TrikeService.Route(VehicleSpec.Drover.Hold.Outlet,VehicleSpec.Drover.Hold.Start.position+VehicleSpec.Drover.Hold.Start.rotation*VehicleSpec.Drover.Hold.Socket,path);
            float near=float.PositiveInfinity;
            foreach(var point in path)
            {
                // Its own bottle stands right behind the fitting.
                var local=Quaternion.Inverse(VehicleSpec.Drover.Hold.Start.rotation)*(point-VehicleSpec.Drover.Hold.Start.position);
                near=Mathf.Min(near,local.y<1.26f?new Vector2(local.x-.432f,local.z+.505f).magnitude-.072f:9);
            }
            Verify(near>.03f && top<path[0].y,$"its hose passes {1000*near:F0} mm clear of the bottle");
            var bike=VehicleSpec.Trike;
            // The trike's reel hangs above the fuel cell dock.
            TrikeService.Route(bike.Hold.Outlet,bike.Hold.Start.position+bike.Hold.Start.rotation*bike.Hold.Socket,path);
            near=float.PositiveInfinity;
            foreach(var point in path) near=Mathf.Min(near,point.y<1.46f && Mathf.Abs(point.z-CellDock.Center.z)<.43f?point.x+1.97f:9);
            Verify(near>.03f,$"the trike's passes {1000*near:F0} mm clear of the fuel cell dock");

            bool safe=true;
            int served=0,limited=0;
            for(int i=0;i<24;i++)
            {
                float half=i*Mathf.PI/24;
                var facing=new Quaternion(0,Mathf.Sin(half),0,Mathf.Cos(half));
                var inverse=new Quaternion(0,-facing.y,0,facing.w);
                for(int x=-3;x<=3;x++)
                for(int z=-6;z<=6;z++)
                {
                    var p=new Vector3(x*.44f,TrikeModel.Deck,-13.6f+z*.5f);
                    if(!CargoTrike.InBay(p,facing)) continue;
                    var socket=p+facing*bike.Hold.Socket;
                    float length=TrikeService.Route(bike.Hold.Outlet,socket,path);
                    bool inRange=Vehicle.InRange(bike,p,facing);
                    safe&=inRange==(length<=TrikeService.Reach);
                    if(!inRange) { limited++; continue; }
                    served++;
                    safe&=path[0]==bike.Hold.Outlet && path[^1]==socket &&
                        path[1].x==path[0].x && path[^2].z==socket.z &&
                        length>=Vector3.Distance(path[0],socket);
                    foreach(var point in path)
                    {
                        // The top of the seat is 848 mm. The tall oxygen
                        // swivel is the closest fitting behind the rider.
                        var local=inverse*(point-p);
                        float dx=local.x-.24f,dz=local.z+.419f;
                        safe&=local.y>.854f && point.y<=2.068f &&
                            (local.y>1.14f || dx*dx+dz*dz>.055f*.055f) &&
                            (local.y>1.13f || local.z<.45f);
                    }
                }
            }
            Verify(safe && served>500 && limited>0,"service hose clears saddle, steering and swivel across parking headings");
        }
    }
}
