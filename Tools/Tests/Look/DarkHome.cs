#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // A small lit home for a return at night. DarkReturnViews.cs flies to it.
    public static partial class HomeViews
    {
        internal static HomeSite ToolShelter(Expedition owner)
        {
            game=owner;
            Clear();
            Ledger.Provision(0,50000);
            var no=Ledger.Commit(new HomeEdit { Action=HomeAction.Bundle, Key=HomeShape.Origin,
                Kind=HomeKind.FieldFloor, Anchor=Find(1,1,1.2f,0,25), Amount=2|3<<2 },Free,out var site);
            Require(no==HomeRefusal.None,"shelter for the hand tools");
            Fit(site,HomeKind.Furnace,new Vector3(0,0,.8f),180,HomeMount.Floor);
            return site;
        }

        internal static HomeSite NightHome(Expedition owner)
        {
            game=owner;
            if(!game.GetComponent<Painter>()) game.gameObject.AddComponent<Painter>();
            Clear();
            Ledger.Provision(0,50000);
            HomeSite site=null;
            Room(ref site,Find(4,2,2.6f,from:30),0,3,0,1,new Dictionary<ushort,HomeKind>
            {
                [K(1,0,0,2)]=HomeKind.Door, [K(0,0,0,2)]=HomeKind.Window, [K(3,0,0,2)]=HomeKind.Window,
                [K(0,1,0,1)]=HomeKind.Window, [K(4,1,0,1)]=HomeKind.Window, [K(1,2,0,2)]=HomeKind.Window, [K(2,2,0,2)]=HomeKind.Window
            });
            foreach(float x in new[]{1.5f,4.5f,7.5f}) Fit(site,HomeKind.Lamp,new Vector3(x,2.75f,1.5f),0,HomeMount.Ceiling);
            Fit(site,HomeKind.Battery,new Vector3(9.6f,0,1.5f),270,HomeMount.Floor);
            site.Name="First Light";
            Feed(site,9);
            return site;
        }

        internal static void Feed(HomeSite site,double each) => Fill(site,each);
        internal static Vector3 Spot(HomeSite site,Vector3 local) => World(site,local);
    }
}
#endif
