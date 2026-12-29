using UnityEngine;

namespace Heliopause
{
    public sealed partial class TwoPilots
    {
        static void CheckServiceRoute()
        {
            var hold=VehicleHold.Hauler;
            var path=new TrikeHose().Path;
            foreach(var (spec,far,yaw) in new[]{(VehicleSpec.Trike,new Vector3(1.2f,0,2.75f),180f),(VehicleSpec.Drover,new(1.2f,0,-5.8f),180)})
            {
                var start=hold.Start(spec);
                var (berth,home)=(start.position,start.rotation);
                Verify(hold.Serves(spec,berth,home) && hold.Serves(spec,far,Quaternion.Euler(0,yaw,0)) && !hold.Serves(spec,berth+Vector3.up,home),
                    $"the {spec.Name} can charge in its berth and across the deck, never above it");
            }
            var top=VehicleSpec.Drover.Shape.Masts[0].y;
            var rover=hold.Start(VehicleSpec.Drover);
            TrikeService.Route(hold.Outlet(VehicleSpec.Drover),rover.position+rover.rotation*VehicleSpec.Drover.Hold.Socket,path);
            float near=float.PositiveInfinity;
            foreach(var point in path)
            {
                // Its own bottle stands right behind the fitting.
                var local=Quaternion.Inverse(rover.rotation)*(point-rover.position);
                near=Mathf.Min(near,local.y<1.26f?new Vector2(local.x-.432f,local.z+.505f).magnitude-.072f:9);
            }
            Verify(near>.03f && top<path[0].y,$"its hose passes {1000*near:F0} mm clear of the bottle");
            var bike=VehicleSpec.Trike;
            var parked=hold.Start(bike);
            TrikeService.Route(hold.Outlet(bike),parked.position+parked.rotation*bike.Hold.Socket,path);
            near=float.PositiveInfinity;
            foreach(var point in path) near=Mathf.Min(near,point.y<1.46f && Mathf.Abs(point.z-hold.Cells.z)<.43f?point.x-hold.Cells.x:9);
            Verify(near>.03f,$"the trike's passes {1000*near:F0} mm clear of the fuel cell dock");

            bool safe=true;
            int served=0;
            for(int i=0;i<24;i++)
            {
                float half=i*Mathf.PI/24;
                var facing=new Quaternion(0,Mathf.Sin(half),0,Mathf.Cos(half));
                var inverse=new Quaternion(0,-facing.y,0,facing.w);
                for(int x=-3;x<=3;x++)
                for(int z=-6;z<=6;z++)
                {
                    var p=new Vector3(x*.44f,0,-2+z*.9f);
                    if(!hold.Holds(bike,p,facing)) continue;
                    var socket=p+facing*bike.Hold.Socket;
                    var outlet=hold.Outlet(bike,socket);
                    float length=TrikeService.Route(outlet,socket,path);
                    // The reels hang at both ends. Between them the line may be too short, and says so.
                    if(hold.Serves(bike,p,facing)!=(length<=TrikeService.Reach)) safe=false;
                    if(length>TrikeService.Reach) continue;
                    served++;
                    safe&=path[0]==outlet && path[^1]==socket &&
                        path[1].x==path[0].x && path[^2].z==socket.z &&
                        length>=Vector3.Distance(path[0],socket);
                    foreach(var point in path)
                    {
                        // The top of the seat is 848 mm. The tall oxygen
                        // swivel is the closest fitting behind the rider.
                        var local=inverse*(point-p);
                        float dx=local.x-.24f,dz=local.z+.419f;
                        safe&=local.y>.854f && point.y<=outlet.y+.001f &&
                            (local.y>1.14f || dx*dx+dz*dz>.055f*.055f) &&
                            (local.y>1.13f || local.z<.45f);
                    }
                }
            }
            Verify(safe && served>500,"service hose clears saddle, steering and swivel across parking headings");
        }
    }
}
