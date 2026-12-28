using UnityEngine;

namespace Heliopause
{
    public sealed partial class TwoPilots
    {
        static void CheckTrikeDash(Expedition game)
        {
            Verify(TrikeDash.At(new(-69,-38))==TrikeDash.Key.Power &&
                TrikeDash.At(new(0,-38))==TrikeDash.Key.Lamp &&
                TrikeDash.At(new(69,-38))==TrikeDash.Key.Route &&
                TrikeDash.At(new(69,38))==TrikeDash.Key.Page,
                "rider controls map to ignition, lamp, guidance and page keys");
            Verify(TrikeDash.At(new(-34,-38))==TrikeDash.Key.None &&
                TrikeDash.At(new(0,float.NaN))==TrikeDash.Key.None &&
                TrikeDash.At(Vector2.zero)==TrikeDash.Key.None &&
                TrikeDash.At(new(68,23))==TrikeDash.Key.None,
                "key spacing, gauge faces and bad aim reject a press");
            var delta=new Vector3(4,9,-3);
            Verify(TrikeDash.Direction(Vector3.forward,delta)==new Vector2(4,-3) &&
                TrikeDash.Direction(new Vector3(1,.6f,0),delta)==new Vector2(3,4),
                "return bearing stays relative to the rider uphill");
            Verify(TrikeDash.Scan.Degrees(-1)==359 && TrikeDash.Scan.Degrees(359.7f)==0 &&
                TrikeDash.Scan.Degrees(720)==0,"LIFE bearings wrap through north before transmission");
            var blank=TrikeDash.Scan.Read(new LifeDetector());
            Verify(blank.Active && blank.Count==0 && blank.Kind==0 && blank.Range==0,
                "empty receiver does not invent a detectable animal");
            if(game.Trike is not CargoTrike trike || trike.Model.Fork.Find("Trike instruments")) return;
            using var dash=new TrikeDash(trike.Model,game);
            dash.Render(true,true,trike.Gauges,4.6f,75,CargoRamp.Hinge);
            var screen=trike.Model.Fork.Find("Trike instruments");
            var mesh=screen.GetComponent<MeshFilter>().sharedMesh;
            bool Fits() => mesh.vertexCount>100 && mesh.bounds.min.x>=-.1055f && mesh.bounds.max.x<=.1055f &&
                mesh.bounds.min.y>=-.0535f && mesh.bounds.max.y<=.0535f;
            Verify(Fits(),"trike gauges fit the glass face");
            int navigation=mesh.vertexCount;
            dash.Render(true,true,new TrikeDash.Bays { Port=1, Starboard=-1 },4.6f,12,CargoRamp.Hinge,scan:new TrikeDash.Scan
                { Active=true, Count=1, Kind=3, Range=640, Bearing=270, Sweep=359 });
            Verify(Fits() && mesh.vertexCount!=navigation,"peer LIFE replaces NAV without waiting for redraw");
            int life=mesh.vertexCount;
            dash.Render(false,false,default,0,12,CargoRamp.Hinge,controls:false,inside:true,servicing:true);
            Verify(Fits() && mesh.vertexCount<life,"parked service view replaces the rider controls");
            dash.Hide();
            Verify(!screen.gameObject.activeSelf,"parked trike blanks its display");
        }

        static void CheckShipView(Expedition game)
        {
            CheckTrikeDash(game);
            if(!game.Model) return;
            using var ship=new CrewShip(game);
            var position=Vector3.right*26;
            var orientation=Quaternion.Euler(0,39,0);
            void Show(int lost,bool blocked)
            {
                ship.Show(position,orientation,true,1,.15f,.05f,lights:true,ramp:1,
                    rampPitch:-27,lostGear:lost,blocked:blocked);
            }
            Show(1,true);
            Verify(!ship.Shoe(0) && ship.Shoe(1) && !ship.Stair.enabled && !ship.Landing.enabled,
                "peer missing shoe and blocked stair disable their contacts");
            var root=ship.Shoe(1).parent;
            Verify(!root.Find("Landing 0 Body").gameObject.activeSelf &&
                root.Find("Landing 0 Socket").gameObject.activeSelf,"remote sheared strut retains its socket");
            var frame=new CrewFrame {Lights=true,DeckLight=true};
            var lens=root.Find("Refractor").GetComponent<MeshRenderer>();
            var intact=root.Find("Refractor.001").GetComponent<MeshRenderer>();
            var block=new MaterialPropertyBlock();
            bool Lit(Renderer renderer)
            {
                renderer.GetPropertyBlock(block,0);
                return block.GetColor("_EmissionColor").maxColorComponent>0;
            }
            var light=position+orientation*lens.localBounds.center;
            var damage=new CrewDamage.Snapshot { LostGear=1, LostLights=new[]{root.InverseTransformPoint(light)} };
            ship.Aft(-1,frame,game.Manifest,.05f,damage);
            Verify(!Lit(lens) && Lit(intact),"a damaged lamp leaves its neighbor powered");
            var leaf=root.Find("Accommodation/Bay0");
            Verify(leaf && leaf.localPosition==Vector3.zero,"peer engineering door starts seated");
            frame.BayProgress=frame.CargoDoorProgress=frame.WetProgress=1;
            frame.RampProgress=1;
            frame.RampSlope=22;
            Show(0,false);
            ship.Aft(-1,frame,game.Manifest,.05f,null);
            Verify(ship.Shoe(0) && ship.Stair.enabled && ship.Landing.enabled && Lit(lens),
                "repair and clearance restore peer hardware without rebuilding the hull");
            Verify(leaf.localPosition==EngineeringDoor.LeafOffset(1) &&
                root.Find("Accommodation/Privacy0").localPosition==Joinery.PrivacyOffset(0,1),
                "peer mechanisms follow both room apertures");
            if(game.Hull==ShipType.Sounder)
            {
                var gate=root.Find("Accommodation/Sounder cargo gate");
                Verify(gate && Mathf.Abs(gate.GetChild(0).localPosition.x)>.75f &&
                    ship.Stern.Open && ship.Stern.SlopeDegrees==22,"cargo gate and stern follow the same deck");
            }
            CheckPeerDamage(game,ship,root,frame);
            ship.Show(new Vector3(float.NaN,0,0),orientation,true,0,0,.05f);
            Verify(!root.gameObject.activeSelf,"invalid deck pose hides renderers and contacts together");
        }
    }
}
