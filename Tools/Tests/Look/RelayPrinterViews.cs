using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("relay-printer")]
        static IEnumerator RelayPrinter(Vector3 spot,Vector3 light)
        {
            void Require(bool ok,string step)
            {
                if(!ok) throw new System.InvalidOperationException($"relay {step} at {game.transform.position}, {game.Prompt}, cursor {game.Hands.Point}");
            }
            deadline+=4000;
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            Helmet(false);
            Lit(48,121);
            int row=Print.Row(Inventory.Tool.Satellite)-1;
            foreach(var (what,count) in Print.Table[row].Cost)
                game.Pack.Store.Add(ItemStack.Of(Stuff.Item(what),count),Inventory.BeltSize);
            Stand(new Vector3(-.31f,.05f,.72f),270,14);
            yield return Frames(90);
            Look(game.Hull.Printer.Value.position+new Vector3(.25f,.21f,0));
            yield return Frames(15);
            Log($"relay {game.transform.position} {game.Prompt}");
            yield return Tap(Key.E);
            yield return Frames(8);
            Require(game.Pack.Printer==game.Goods,"Swift printer opened");
            var pad=InputSystem.AddDevice<Gamepad>();
            IEnumerator Button(GamepadButton button)
            {
                InputSystem.QueueStateEvent(pad,new GamepadState().WithButton(button));
                InputSystem.Update();
                yield return Frames(2);
                InputSystem.QueueStateEvent(pad,new GamepadState());
                InputSystem.Update();
                yield return Frames(3);
            }
            var rows=(List<int>)Get(hud,"prints");
            Log($"relay rows {rows.Count}, satellite {rows.IndexOf(row)}, affordable {game.Goods.Affords(Print.Table[row])}");
            Require(rows.Contains(row),"satellite listed");
            yield return Button(GamepadButton.DpadUp);
            for(int i=0;i<rows.IndexOf(row);i++) yield return Button(GamepadButton.DpadDown);
            yield return Button(GamepadButton.South);
            Log($"relay cursor {game.Hands.Point}, selected {Get(hud,"chosenPrint")} wanted {row}");
            Require((int)Get(hud,"chosenPrint")==row,"satellite selected");
            yield return Button(GamepadButton.DpadDown);
            yield return Button(GamepadButton.South);
            Require(game.Goods.State.Recipe==row+1,"printing satellite");
            yield return Button(GamepadButton.East);
            Require(!game.Pack.Open,"leave printer running");
            Time.captureDeltaTime=1f/15;
            yield return Until("printed satellite",()=>game.Goods.State.Finished,1500);
            yield return Frames(4);
            Log($"relay tray {game.Prompt}");
            yield return Tap(Key.E);
            Require(game.Manifest.CarriedBy(game.FreightPeer) is { Relay:true } && !game.Pack.Open,"satellite in hand");
            Log($"relay printed and taken at {game.transform.position}");

            Time.captureDeltaTime=1f/30;
            Face(120,0);
            yield return Until("aisle",()=>game.transform.position.x>.85f,90,Key.W);
            Face(90,5);
            Press();
            yield return Frames(10);
            Log($"relay hatch {game.transform.position} {game.Prompt}");
            Require(game.transform.position.x>.85f,"cross aisle");
            yield return Tap(Key.E);
            yield return Until("open Swift hatch",()=>game.HatchAperture>.99f,600);
            Require(game.HatchAperture>.99f,"open hatch");
            yield return Until("outside",()=>game.Outside,120,Key.W);
            yield return Tap(Key.Space);
            yield return Until("clear of Swift",()=>game.RelayHands!=null && Way>10,240,Key.W);
            Press();
            Note("printed satellite");
            Require(game.RelayHands!=null,"on line");
            yield return Turn(()=>new Vector3(1,-3,3),45,Key.LeftShift);
            bool sticks=System.Environment.GetEnvironmentVariable("HELIOPAUSE_RELAY_PAD")=="1";
            yield return FilmRelay(sticks?pad:null);
            yield return Tap(Key.M);
            yield return Frames(20);
            InputSystem.RemoveDevice(pad);
            Require(game.Map.Open && game.Map.FocusedWorld==game.Path.World,"map above Swift");
            Save("swift-satellite-map");
        }
    }
}
