using UnityEngine;
using static Heliopause.FreightCase;
using static UnityEngine.Mathf;

namespace Heliopause
{
    public sealed class FreightRack : System.IDisposable
    {
        // Visiting crews use the captain's layout.
        public static Vector3 Center(int slot) => Center(slot,Sounder.Active);
        public static Vector3 Center(int slot,bool sounder) => (sounder,slot) switch
        {
            (false,0)=>new(1.737f,1.292f,-5.1f),
            (true,0)=>new(-1.5f,.58f,-11.15f),
            (true,1)=>new(1.5f,.58f,-13.45f),
            // Leave the port wheel track open all the way to the ramp and
            // room aft of this receiver to reach the starboard ramp switch.
            (true,2)=>new(1.5f,.58f,-15.48f),
            _=>throw new System.ArgumentOutOfRangeException(nameof(slot))
        };

        public static bool WithinReach(Vector3 eye,int slot) => WithinReach(eye,slot,Sounder.Active);

        public static bool WithinReach(Vector3 eye,int slot,bool sounder)
        {
            if((uint)slot>=(sounder?3:1) || eye.y<0 ||
                (eye-Center(slot,sounder)).sqrMagnitude>2.7f*2.7f) return false;
            if(!sounder)
                return eye.z> -4.935f && eye.x<2.67f && eye.x>-.84f && eye.y<2.1f;
            return eye.z> -17.30f && eye.z< -9.55f && Abs(eye.x)<2.18f && eye.y<2.65f &&
                eye.x*Sign(Center(slot,true).x)<1.10f;
        }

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
        bool owner;

        sealed class Cradle
        {
            public Transform Root,Case,Left,Right;
            public Panel Label,Marking;
            public float Stroke;
            public string Id;
            public FreightStage Stage;
            public int Condition=-1;
        }

        void Install(Expedition game,Transform parent,bool sounder)
        {
            if(frame) Remove();
            frame=new GameObject(sounder?"Sounder freight hold":"Hatch freight rack").transform;
            frame.SetParent(parent,false);
            ink=new Material(game.avionics.Graphics);
            typeface=game.avionics.Typeface;
            Font.textureRebuilt+=Invalidate;
            if(sounder)
            {
                cargo=new CargoInterior(frame,owner);
                cells=new CellDock(game.Cells,frame,owner);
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
            bool large=cargo!=null;
            var root=large?cargo.Pallet(frame,index):tray.Instance(frame);
            root.name="Cradle "+(index+1);
            if(!large)
            {
                root.localPosition=Center(index,false);
                root.localRotation=Quaternion.Euler(0,180,0);
                var contact=root.gameObject.AddComponent<BoxCollider>();
                contact.center=new(0,-.025f,0);
                contact.size=new(.522f,.410f,.336f);
            }
            var face=new GameObject("Bill of lading").transform;
            face.SetParent(root,false);
            face.localRotation=large?CargoInterior.Tilt:Tilt;
            face.localPosition=large?CargoInterior.Label:Face-Tilt*Vector3.forward*.005f;
            if(large) face.localScale=Vector3.one*1.74f;
            Transform Dog()=>large?cargo.Dog(root):jaw.Instance(root);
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
            var text=job==null?"AVAILABLE":job.Stage==FreightStage.Pickup?"RESERVED":
                locked?OceanWorld.Name(job.Destination).ToUpperInvariant():"IN HAND";
            typeface.RequestCharactersInTexture("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789 %",64);
            ink.mainTexture=typeface.material.mainTexture;
            Color glow=locked?condition<100?new(1,.30f,.11f):new(.32f,1,.77f):new(1,.68f,.29f);
            if(cargo!=null)
            {
                var paint=new Color(0,0,0,.88f);
                item.Marking.Text(0,-119,$"{index+1}",337,paint,true);
                item.Marking.Present();
                panel.Text(-163,-14,$"{index+1}",44,Color.white);
                panel.Bar(-127,0,2,34,glow);
                panel.Text(-114,5,text,17,glow,false,173);
                panel.Text(-114,-17,job?.Contents??"Freight pallet",20,Color.white,false,200);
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
            var ledger=game.Freight;
            bool large=ledger?.Capacity==3;
            if(!frame || ledger!=null && large!=(cargo!=null)) Install(game,game.weather.transform,large);
            if(task) task.enabled=overhead && overhead.enabled;
            bool visible=ledger!=null && !game.damage.Debris;
            if(frame.gameObject.activeSelf!=visible) frame.gameObject.SetActive(visible);
            if(!visible) return;
            cargo?.Lighting(game);
            Refresh(ledger,game.Crew?.Visiting==true?game.Crew.Me.Aboard:game.FreightPeer,dt);
        }

        // A remote model receives geometry and labels only. The local player
        // always interacts with the deck mounted in the stationary ship frame.
        public void Present(Expedition game,Transform parent,CourierManifest remote,int peer,float dt)
        {
            if(!frame) Install(game,parent,true);
            Refresh(remote,peer,dt);
        }

        void Refresh(CourierManifest ledger,int ship,float dt)
        {
            cells?.Tick(ship,dt);
            for(int i=0;i<(cargo!=null?3:1);i++)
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
                !Inventory.OnFoot(game) || ray.origin.z> -1.8f || game.Freight==null) return false;
            if(cargo==null && ray.direction.z>=0) return false;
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
                string noun=cargo!=null?"bay":"rack";
                string rack=cargo!=null?$"Bay {i+1}":$"Rack {i+1}";
                if(!WithinReach(ray.origin,i,cargo!=null)) prompt=$"{rack}   Move closer";
                else if(held!=null && held.Slot==i)
                {
                    slot=i;
                    action=FreightAction.Secure;
                    prompt=$"E   Secure {held.Contents} in {noun} {i+1}";
                }
                else if(held!=null) prompt=$"Use {noun} {held.Slot+1} for {held.Contents}";
                else if(job==null) prompt=$"{rack}   Available";
                else if(job.Stage==FreightStage.Pickup) prompt=$"{rack}   Collect {job.Contents} at terminal";
                else if(job.Stage==FreightStage.Carried) prompt=$"{rack}   Crew carrying {job.Contents}";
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
