#if UNITY_EDITOR
using System.Collections;
using UnityEngine;

namespace Heliopause
{
    public static partial class HomeViews
    {
        // Use the power yard and the normal wall panel. Keep the cable
        // connected for both exposures, with the same load on the post.
        static IEnumerator HomeRound()
        {
            Ledger.Provision(0,50000);
            place(new Vector3(18,0,4),0);
            yield return Settle(60);
            var site=Powered(90);
            var post=PostWay(site);
            var port=game.Home.Into(site,Port.Contact);
            float yaw=Mathf.Round(Mathf.Atan2(port.x-post.x,port.z-post.z)*Mathf.Rad2Deg/15)*15;
            Require(Stand(site,HomeKind.PowerPost,post,yaw,out _,6),"place the power post");
            Fill(site,7.4);
            yield return Settle(90);
            site.Cable=new HomeCable { Carrier=-1, Ship=0, Lever=HomeLever.FromShip, Count=1 };
            place(new Vector3(9,0,9),0);
            game.Home.Of(site).Stale=true;
            yield return Settle(120);
            Require(site.Cable.Plugged,"Swift feeds the post");
            site.Find(HomeKind.PowerPost,out var column);
            var stand=At(site,HomeKind.PowerPost);

            foreach(string time in new[]{"day","night"})
            {
                yield return ScreenLight(time);
                for(int page=0;page<HomeBoard.Pages;page++)
                {
                    yield return shot($"board-{game.Board.Page}-{time}",World(site,new Vector3(3.83f,1.67f,-.16f)),
                        World(site,new Vector3(4.45f,1.65f,-.3f)),42);
                    game.Board.Next();
                    yield return Settle(15);
                }
                yield return shot("post-"+time,World(site,stand+column.Rotation*new Vector3(.75f,1.45f,1.6f)),
                    World(site,stand+new Vector3(0,.68f,0)),48);
            }
            Ledger.Release(site,CableEnd.None);
            Clear();
            site=LeafShelter();
            place(World(site,new Vector3(0,0,-5.5f)),25);
            foreach(string time in new[]{"day","night"})
            {
                yield return ScreenLight(time);
                yield return shot("shelter-"+time,World(site,new Vector3(-1,1.62f,1.1f)),World(site,new Vector3(.7f,1.2f,-1.3f)),70);
                yield return shot("socket-"+time,World(site,new Vector3(1.86f,1.58f,-3.55f)),World(site,new Vector3(.42f,1.28f,-1.5f)),61);
            }
            Clear();
        }

        static IEnumerator ScreenLight(string time)
        {
            double epoch=Dark();
            if(time=="day")
            {
                epoch=0;
                while(epoch<SolarSystem.Period && SolarSystem.Surface(OceanWorld.World,game.Latitude,game.SurfaceAngle,
                    game.Local.Position.y,epoch).Direction.y<.25f) epoch+=SolarSystem.Period/2000;
                Require(epoch<SolarSystem.Period,"daylight at home");
            }
            BinarySystem.Reset(epoch);
            yield return Settle(100);
        }
    }
}
#endif
