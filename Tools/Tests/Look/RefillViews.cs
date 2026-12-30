using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // A foam refill is printed from oil: before, while the canister stands on the printer,
    // and the blue refill in the tray. HELIOPAUSE_LOOK_VIEWS=printer-refill, HELIOPAUSE_SHIP for
    // another hull. The film is motion JPEG in a txt: ffmpeg -f mjpeg -framerate 30.
    public static partial class LookViews
    {
        [LookView("printer-refill")]
        static IEnumerator PrinterRefill(Vector3 spot,Vector3 light)
        {
            yield return Home();
            Helmet(false);
            var goods=game.Goods;
            var pack=game.Pack.Store;
            int row=Print.Row(Tool.FoamCharge)-1;
            game.Pack.Reset();
            while(pack.Take(Tool.Carbon)) {}
            pack.Add(ItemStack.Of(Tool.Carbon,2),Inventory.BeltSize);
            var full=Print.Table[Print.Row(Tool.Canister)-1].Thing;
            full.Charge=ItemStack.OilCapacity;
            pack.Slots[0]=full;
            pack.Revision++;
            Expect(MakerPlaces.Of(game.Hull,out var pose),"the ship has a printer");
            var front=pose.position+pose.forward*1.35f;
            Physics.Raycast(front,Vector3.down,out var deck,4,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            Board(new Vector3(front.x,deck.point.y+.05f,front.z),0,0);
            yield return Frames(40);
            var foot=MakerPlaces.Canister(game.Hull);
            var can=foot.GetTransformedBy(pose);
            var middle=pose.position+pose.rotation*new Vector3(foot.position.x*.4f,foot.position.y<0?.13f:.36f,.25f);
            Look(middle);
            yield return Frames(30);
            // The room the canister needs, against everything solid, and what its feet stand on.
            foreach(var solid in Physics.OverlapBox(can.position+can.rotation*new Vector3(0,.29f,-.02f),new Vector3(.083f,.27f,.185f),can.rotation,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                Debug.Log($"LOOK refill {game.Hull.Name}: {solid.name} where the canister stands");
            for(int corner=0;corner<4;corner++)
            {
                var at=can.position+can.rotation*new Vector3(corner%2==0?-.06f:.06f,.1f,corner<2?-.12f:.12f);
                bool bench=Physics.Raycast(at,-pose.up,out var under,1,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                Debug.Log(FormattableString.Invariant($"LOOK refill {game.Hull.Name}: foot {corner} {(bench?1000*(under.distance-.1f):-1):F0} mm over {(bench?under.collider.name:"nothing")}"));
            }
            yield return Grip(Tool.Canister);
            Look(middle);
            yield return Frames(20);

            float step=Time.captureDeltaTime;
            Time.captureDeltaTime=1f/30;
            var image=new Texture2D(1280,720,TextureFormat.RGB24,false);
            int before=0, during=0, after=0, taken=0;
            bool wrote=false;
            using(var film=File.Create(Path.Combine(Folder,"refill-film.txt")))
                yield return Minute("refill",11.5f,t=>
                {
                    Look(middle);
                    Press();
                    if(t>1 && before++==0)
                    {
                        Save("refill-1-before");
                        Expect(goods.Begin(row),"the refill begins");
                        Expect(goods.State.Can==ItemStack.OilCapacity-Print.RefillOil+1 && game.Pack.Held==Tool.None,"the canister leaves the hands with a litre less");
                    }
                    if(t>4 && during++==0)
                    {
                        Save("refill-2-during");
                        var saved=new JourneyRecord();
                        goods.Capture(saved);
                        var was=goods.Own;
                        goods.Restore(saved);
                        wrote=goods.Own.Can==was.Can && goods.Own.Done==was.Done && goods.Own.Running;
                    }
                    if(t>9.6f && after++==0) { Expect(goods.State.Finished,"the refill is ready"); Save("refill-3-after"); }
                    if(t>10.4f && taken++==0) Expect(goods.Take() && goods.State.Can==0 && pack.Holds(Tool.FoamCharge)==1,"the refill and the canister are taken");
                    Grab(image);
                    var frame=image.EncodeToJPG(92);
                    film.Write(frame,0,frame.Length);
                });
            Time.captureDeltaTime=step;
            UnityEngine.Object.Destroy(image);
            Expect(wrote,"Continue in the middle keeps the canister on the printer");
            yield return Grip(Tool.FoamCharge);
            yield return Frames(20);
            Save("refill-4-hand");
            Debug.Log($"LOOK refill {game.Hull.Name} passed, {pack.Slots[0].Charge} g left");
        }
    }
}
