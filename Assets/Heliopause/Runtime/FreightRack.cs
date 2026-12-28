using UnityEngine;
using static Heliopause.FreightCase;
using static UnityEngine.Mathf;

namespace Heliopause
{
    public sealed partial class FreightRack : System.IDisposable
    {
        static readonly Vector3 Face=new(0,-.198f,-.159f);
        static readonly Quaternion Tilt=Quaternion.Euler(28,0,0);
        readonly Cradle[] slots=new Cradle[3];
        Stamp tray,jaw;
        Transform frame;
        public Transform Interior => frame;
        Material ink;
        Font typeface;
        Light overhead,task;
        CargoInterior cargo;
        CellDock cells;
        DrayCrane crane;
        ShipRig rig;
        // A place that takes a pallet, not only a case.
        bool Large => cargo!=null || rig!=null;
        internal DrayCrane Crane => crane;
        // A save may name a place before the first frame has built the crane.
        CranePose? left;
        internal void Restore(CranePose? at)
        {
            left=at;
            Park();
        }
        void Park()
        {
            if(left is CranePose at) crane?.Settle(at);
        }
        // The deck under a guest is the captain's. His own crane waits as he left her.
        bool own=true;
        bool owner;
        ShipType ship;

        sealed class Cradle
        {
            public Transform Root,Case,Left,Right;
            public Panel Label,Marking;
            public float Stroke;
            public string Id;
            public FreightStage Stage;
            public int Condition=-1;
        }

        void Install(Expedition game,Transform parent,ShipType hull,KestrelModel model,ShipRig bodies)
        {
            if(frame) Remove();
            ship=hull;
            frame=new GameObject(ship.Stern?ship.Name+" freight hold":"Hatch freight rack").transform;
            frame.SetParent(parent,false);
            ink=new Material(game.avionics.Graphics);
            typeface=game.avionics.Typeface;
            Font.textureRebuilt+=Invalidate;
            if(ship.Stern)
            {
                cargo=new CargoInterior(frame,owner);
                cells=new CellDock(game.Cells,frame,owner,ship.Garage.Cells);
                return;
            }
            rig=bodies;
            if(rig!=null)
            {
                crane=new DrayCrane(rig,model);
                if(owner) Park();
                tray=DrayCrane.Crate();
                cells=new CellDock(game.Cells,frame,owner,ship.Garage.Cells);
                Dogs();
                return;
            }
            // The front edge of the entry light well is 1.13 m forward
            // of its central downlight. Aim it at the cradle, sharing
            // the same circuit and damage state as the diffuser.
            foreach(var lamp in game.weather.cabin)
            {
                if(!lamp || (lamp.transform.position-new Vector3(.754f,1.97f,-4.117f)).sqrMagnitude>.05f)
                    continue;
                overhead=lamp;
                var rim=new GameObject("Freight wash").transform;
                rim.SetParent(frame,false);
                rim.localPosition=new(1.737f,2,-3.002f);
                rim.localRotation=Quaternion.LookRotation(new(0,-1,-2));
                task=rim.gameObject.AddComponent<Light>();
                task.type=LightType.Spot;
                task.color=new(1,.9f,.78f);
                task.range=3.25f;
                task.intensity=3.82f;
                task.spotAngle=61;
                task.innerSpotAngle=39;
                break;
            }
            var c=new FreightCasting();
            // Compression pads touch the rubber corners. Channels carry the
            // weight before the two dogs slide inboard along their guides.
            c.Body(Alloy,new(0,-30,156),479,356,25,33,7);
            c.Body(Boot,new(0,-35,145),410,256,18,28,6);
            c.Body(Alloy,new(0,-200,1),522,34,312,13,6);
            c.Body(Ink,Face*1000,350,38,9,9,3,Tilt);
            for(int s=-1;s<=1;s+=2)
            {
                c.Body(Boot,new(s*156,-185,0),107,10,237,5,3);
                c.Body(Steel,new(s*190,-46,139),43,229,19,14,5);
                c.Body(Alloy,new(s*244,-137,4),28,139,298,13,6);
                c.Body(Boot,new(s*163,-200,-150),177,27,16,8,3);
                c.Body(Steel,new(s*213,-199,-158),75,10,5,5,1);
                for(int y=-1;y<=1;y+=2)
                {
                    c.Body(Steel,new(s*216,-25+y*147,142),13,13,5,6.5f,1);
                    c.Body(Ink,new(s*216,-25+y*147,139.5f),6,6,2,3,.7f);
                }
            }
            tray=new Stamp("Shock cradle",c);
            Dogs();
        }

        void Dogs()
        {
            var c=new FreightCasting();
            c.Body(Alloy,new(0,-156,-142),31,103,17,8,3);
            c.Body(Boot,new(0,-132,-134),25,45,9,7,3);
            c.Body(Lock,new(0,-140,-151),24,54,6,7,2);
            c.Body(Steel,new(0,-113,-151),13,13,4,6.5f,1);
            for(int i=0;i<4;i++)
                c.Body(Boot,new(0,-136-7*i,-154),16,2,1,1,.4f);
            jaw=new Stamp("Locking dog",c);
        }

        Cradle BuildSlot(int index)
        {
            bool large=Large, crate=rig!=null;
            var root=cargo!=null?cargo.Pallet(frame,index):tray.Instance(frame);
            root.name="Cradle "+(index+1);
            if(crate)
            {
                root.localPosition=Stand(index);
                root.localRotation=Quaternion.Euler(0,StandTurn,0);
                if(owner)
                {
                    var contact=root.gameObject.AddComponent<BoxCollider>();
                    contact.center=new(0,-.498f,0);
                    contact.size=new(1.19f,.604f,1.19f);
                }
            }
            else if(!large)
            {
                root.localPosition=ship.Bay(index);
                root.localRotation=Quaternion.Euler(0,180,0);
                var contact=root.gameObject.AddComponent<BoxCollider>();
                contact.center=new(0,-.025f,0);
                contact.size=new(.522f,.410f,.336f);
            }
            var face=new GameObject("Bill of lading").transform;
            face.SetParent(root,false);
            face.localRotation=crate?DrayCrane.Tilt:large?CargoInterior.Tilt:Tilt;
            face.localPosition=crate?DrayCrane.Label:large?CargoInterior.Label:Face-Tilt*Vector3.forward*.005f;
            if(large) face.localScale=Vector3.one*1.74f;
            Transform Dog()=>cargo!=null?cargo.Dog(root):jaw.Instance(root);
            var cargoCase=Build(root);
            if(large && owner) cargoCase.gameObject.AddComponent<BoxCollider>().size=FreightCase.Size;
            return new Cradle{
                Root=root,Case=cargoCase,Left=Dog(),Right=Dog(),
                Label=new Panel(face,typeface,ink),
                Marking=cargo?.Mark(frame,index,typeface,ink)
            };
        }

        void Invalidate(Font type)
        {
            if(type==typeface)
                foreach(var slot in slots) if(slot!=null) slot.Condition=-1;
        }

        void Lettering(Cradle item,int index,Shipment job,int condition)
        {
            var panel=item.Label;
            bool locked=job?.Stage==FreightStage.Secured;
            var text=job==null?"AVAILABLE":job.Away?"LEFT OUTSIDE":job.Stage==FreightStage.Pickup?"RESERVED":
                locked?OceanWorld.Name(job.Destination).ToUpperInvariant():job.Stage==FreightStage.Strapped?"ON DROVER":
                job.Stage==FreightStage.Deck?"ON THE FLOOR":job.Stage==FreightStage.Hoisted?"ON THE HOOK":"IN HAND";
            typeface.RequestCharactersInTexture("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789 %",64);
            ink.mainTexture=typeface.material.mainTexture;
            Color glow=locked?condition<100?new(1,.30f,.11f):new(.32f,1,.77f):new(1,.68f,.29f);
            if(Large)
            {
                // The hauler's own stands are painted with their numbers.
                if(item.Marking!=null)
                {
                    item.Marking.Text(0,-119,$"{index+1}",337,new Color(0,0,0,.88f),true);
                    item.Marking.Present();
                }
                panel.Text(-163,-14,$"{index+1}",44,Color.white);
                panel.Bar(-127,0,2,34,glow);
                panel.Text(-114,5,text,17,glow,false,173);
                panel.Text(-114,-17,job?.Contents??(rig!=null?"Empty crate":"Freight pallet"),20,Color.white,false,200);
                if(locked) panel.Text(96,-9,$"{condition}%",25,glow,false,63);
            }
            else
            {
                panel.Text(-153,-8,$"RACK {index+1}",23,Color.white);
                panel.Text(-38,-8,text,21,glow,false,125);
                if(locked) panel.Text(102,-8,$"{condition}%",20,glow,false,55);
            }
            panel.Present();
        }

        public void Tick(Expedition game,float dt)
        {
            if(!game.Model) return;
            owner=true;
            this.game=game;
            var ledger=game.Freight;
            // Visiting crews use the captain's layout.
            if(!frame || ship!=game.ObservedHull) Install(game,game.weather.transform,game.ObservedHull,game.Crew?.Deck ? game.Crew.Deck : game.Model,(game.Crew?.Deck ? game.Crew.Deck : game.Model).Rig);
            if(task) task.enabled=overhead && overhead.enabled;
            bool visible=ledger!=null && !game.damage.Debris;
            if(frame.gameObject.activeSelf!=visible) frame.gameObject.SetActive(visible);
            if(!visible) return;
            cargo?.Lighting(game);
            bool home=game.Crew?.Visiting!=true;
            if(own!=home && crane!=null)
            {
                if(own) left=crane.Pose; else Park();
            }
            own=home;
            if(crane!=null)
            {
                crane.Touches??=(at,half,turn) => Touches(game,at,half,turn);
                crane.Out=game.FreightLanded && game.ObservedRamp is { Open:true };
                if(home) Rest(game,dt);
            }
            Refresh(game,ledger,game.Crew?.Visiting==true?game.Crew.Me.Aboard:game.FreightPeer,dt);
        }

        // A remote model receives geometry and labels only. The local player
        // always interacts with the deck mounted in the stationary ship frame.
        internal void Present(Expedition game,Transform parent,KestrelModel model,CourierManifest remote,int peer,float dt,ShipRig bodies=null)
        {
            if(!frame) Install(game,parent,model.Type,model,bodies);
            Refresh(game,remote,peer,dt);
        }

        void Refresh(Expedition game,CourierManifest ledger,int peer,float dt)
        {
            cells?.Tick(peer,dt);
            if(crane!=null)
            {
                var hooked=ledger?.Hooked;
                // It hangs the way it stood.
                if(hooked!=null && drawn.TryGetValue(hooked.Id,out var stood) && stood.Stage!=FreightStage.Hoisted) crane.Take(stood.Turn);
                crane.Load=hooked?.Kilograms??0;
                if(!(owner && game.Craning) && game.Crew?.Active==true && game.Crew.Get<CrewCrane>() is CrewCrane others && others.Seen(peer,out var there)) crane.Follow(there,dt);
                else crane.Tick(dt);
            }
            for(int i=0;i<ship.Bays;i++)
            {
                var item=slots[i]??=BuildSlot(i);
                var job=ledger?[i];
                bool locked=job?.Stage==FreightStage.Secured;
                int health=job==null?0:RoundToInt(job.Condition*100);
                if(item.Condition!=health || item.Id!=job?.Id || item.Stage!=(job?.Stage??default))
                {
                    item.Condition=health;
                    item.Id=job?.Id;
                    item.Stage=job?.Stage??default;
                    item.Case.gameObject.SetActive(locked);
                    if(locked) FreightCase.Condition(item.Case,job.Condition,job.Kind);
                    Lettering(item,i,job,health);
                }
                if(crane!=null) Lay(game,item,i,job,peer,dt);
                float goal=locked?1:0;
                if(item.Stroke==goal && item.Left.localPosition.x!=0) continue;
                item.Stroke=MoveTowards(item.Stroke,goal,dt/.23f);
                float offset=SmoothStep(cargo!=null?.381f:.247f,.190f,item.Stroke);
                item.Left.localPosition=Vector3.left*offset;
                item.Right.localPosition=Vector3.right*offset;
            }
        }

        public bool Aim(Expedition game,Ray ray,out int slot,out FreightAction action,out string prompt)
        {
            slot=-1;
            action=default;
            prompt=null;
            if(!frame || !frame.gameObject.activeInHierarchy || game.Outside ||
                !Inventory.OnFoot(game) || rig==null && ray.origin.z> -1.8f || game.Freight==null) return false;
            if(!Large && ray.direction.z>=0) return false;
            // Only the first solid hit counts. Aiming through the hatch wall,
            // engineering bulkhead or another slot cannot operate this one.
            if(!Physics.Raycast(ray,out var hit,3.2f,Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore)) return false;
            var ledger=game.Freight;
            for(int i=0;i<ledger.Capacity;i++)
            {
                if(slots[i]==null || !hit.transform.IsChildOf(slots[i].Root)) continue;
                var job=ledger[i];
                var held=ledger.CarriedBy(game.FreightPeer);
                string noun=ship.Berth;
                string rack=$"{ship.BerthTitle} {i+1}";
                if(!ship.CanLoad(ray.origin,i)) prompt=$"{rack}   Move closer";
                else if(held!=null && held.Slot==i)
                {
                    slot=i;
                    action=FreightAction.Secure;
                    prompt=$"E   Secure {held.Contents} {(rig!=null?"on":"in")} {noun} {i+1}";
                }
                else if(held!=null) prompt=$"Use {noun} {held.Slot+1} for {held.Contents}";
                else if(job==null) prompt=$"{rack}   Available";
                else if(job.Stage==FreightStage.Pickup) prompt=$"{rack}   Collect {job.Contents} at terminal";
                else if(job.Away) prompt=$"{rack}   {job.Contents} was left on {OceanWorld.Name(job.Spot.World)}";
                else if(job.Stage==FreightStage.Strapped) prompt=$"{rack}   {job.Contents} is strapped to the Drover";
                else if(job.Stage==FreightStage.Carried) prompt=$"{rack}   Crew carrying {job.Contents}";
                else if(job.Stage==FreightStage.Deck) prompt=$"{rack}   {job.Contents} stands on the floor";
                else if(job.Stage==FreightStage.Hoisted) prompt=$"{rack}   {job.Contents} hangs on the crane";
                else if(!game.FreightLanded) prompt=$"{rack}   Land before releasing {job.Contents}";
                else
                {
                    slot=i;
                    action=FreightAction.Release;
                    prompt=$"E   Release {job.Contents}   {RoundToInt(100*job.Condition)}%";
                }
                return true;
            }
            return false;
        }

        void Remove()
        {
            Font.textureRebuilt-=Invalidate;
            foreach(var item in slots)
            {
                item?.Label.Dispose();
                item?.Marking?.Dispose();
            }
            System.Array.Clear(slots,0,slots.Length);
            if(frame)
            {
                frame.gameObject.SetActive(false);
                Object.Destroy(frame.gameObject);
            }
            cells?.Dispose();
            cells=null;
            if(crane!=null && owner && own) left=crane.Pose;
            crane?.Dispose();
            crane=null;
            System.Array.Clear(loose,0,loose.Length);
            System.Array.Clear(solid,0,solid.Length);
            drawn.Clear();
            rig=null;
            cargo=null;
            task=overhead=null;
            if(ink) Object.Destroy(ink);
            tray.Dispose();
            jaw.Dispose();
            tray=jaw=default;
        }

        public void Dispose()
        {
            Remove();
            if(!owner) return;
            CargoInterior.Release();
            FreightCase.Dispose();
        }
    }
}
