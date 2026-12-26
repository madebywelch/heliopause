using UnityEngine;

namespace Heliopause
{
    public sealed partial class TwoPilots
    {
        static void CheckServiceRoute()
        {
            var path=new TrikeHose().Path;
            var berth=new Vector3(TrikeModel.ParkX,TrikeModel.Deck,TrikeModel.Berth);
            Verify(TrikeModel.InRange(berth,new Quaternion(0,1,0,0)) &&
                !TrikeModel.InRange(new(1.2f,TrikeModel.Deck,-16.35f),Quaternion.identity) &&
                !TrikeModel.InRange(berth+Vector3.up,Quaternion.identity),
                "service reel reaches the parked bike only on its deck and within hose length");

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
                    var p=new Vector3(x*.44f,TrikeModel.Deck,TrikeModel.Berth+z*.5f);
                    if(!CargoTrike.InBay(p,facing)) continue;
                    var socket=p+facing*TrikeService.Socket;
                    float length=TrikeService.Route(socket,path);
                    bool inRange=TrikeModel.InRange(p,facing);
                    safe&=inRange==(length<=TrikeService.Reach);
                    if(!inRange) { limited++; continue; }
                    served++;
                    safe&=path[0]==TrikeService.Outlet && path[^1]==socket &&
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
