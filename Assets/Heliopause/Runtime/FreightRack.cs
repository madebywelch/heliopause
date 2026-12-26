using UnityEngine;
using static Heliopause.FreightCase;
using static UnityEngine.Mathf;

namespace Heliopause
{
    public sealed class FreightRack : System.IDisposable
    {
        // Upper cradle clears the rail at y=.965 and coat hooks at 1.623.
        // The lower pair mount below the rail on the same liner.
        public static Vector3 Center(int slot) => slot switch
        {
            0=>new(1.737f,1.292f,-5.1f),
            1=>new(2.010f,.665f,-5.1f),
            2=>new(1.464f,.665f,-5.1f),
            _=>throw new System.ArgumentOutOfRangeException(nameof(slot))
        };

        public static bool WithinReach(Vector3 eye,int slot) => (uint)slot<3 &&
            eye.z> -4.935f && eye.x<2.67f && eye.x>-.84f && eye.y>=0 && eye.y<2.1f &&
            (eye-Center(slot)).sqrMagnitude<=2.7f*2.7f;

        static readonly Vector3 Face=new(0,-.198f,-.159f);
        static readonly Quaternion Tilt=Quaternion.Euler(28,0,0);
        readonly Cradle[] slots=new Cradle[3];
        Stamp tray,jaw;
        Transform frame;
        Material ink;
        Font typeface;
        Light overhead,task;

        sealed class Cradle
        {
            public Transform Root,Case,Left,Right;
            public Panel Label;
            public float Stroke;
            public string Id;
            public FreightStage Stage;
            public int Condition=-1;
        }

        void Install(Expedition game)
        {
            frame=new GameObject("Hatch freight rack").transform;
            frame.SetParent(game.weather.transform,false);
            ink=new Material(game.avionics.Graphics);
            typeface=game.avionics.Typeface;
            Font.textureRebuilt+=Invalidate;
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

        Cradle BuildSlot(Expedition game,int index)
        {
            var root=tray.Instance(frame);
            root.name="Cradle "+(index+1);
            root.localPosition=Center(index);
            root.localRotation=Quaternion.Euler(0,180,0);
            // Keep shoulders clear of retaining channels even on an empty shelf.
            var contact=root.gameObject.AddComponent<BoxCollider>();
            contact.center=new(0,-.025f,0);
            contact.size=new(.522f,.410f,.336f);
            var face=new GameObject("Bill of lading").transform;
            face.SetParent(root,false);
            face.localPosition=Face-Tilt*Vector3.forward*.005f;
            face.localRotation=Tilt;
            return new Cradle{
                Root=root,Case=Build(root),Left=jaw.Instance(root),Right=jaw.Instance(root),
                Label=new Panel(face,game.avionics.Typeface,ink)
            };
        }

        void Invalidate(Font type)
        {
            if(type==typeface)
                foreach(var slot in slots) if(slot!=null) slot.Condition=-1;
        }

        void Lettering(Expedition game,Cradle item,int index,Shipment job,int condition)
        {
            var panel=item.Label;
            bool locked=job?.Stage==FreightStage.Secured;
            var text=job==null?"AVAILABLE":job.Stage==FreightStage.Pickup?"RESERVED":
                locked?OceanWorld.Name(job.Destination).ToUpperInvariant():"IN HAND";
            var type=game.avionics.Typeface;
            type.RequestCharactersInTexture("ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789 %",64);
            ink.mainTexture=type.material.mainTexture;
            Color glow=locked?condition<100?new(1,.30f,.11f):new(.32f,1,.77f):new(1,.68f,.29f);
            panel.Text(-153,-8,$"RACK {index+1}",23,Color.white);
            panel.Text(-38,-8,text,21,glow,false,125);
            if(locked) panel.Text(102,-8,$"{condition}%",20,glow,false,55);
            panel.Present();
        }

        public void Tick(Expedition game,float dt)
        {
            if(!game.Model) return;
            if(!frame) Install(game);
            if(task) task.enabled=overhead && overhead.enabled;
            var ledger=game.Freight;
            bool visible=ledger!=null && !game.damage.Surveying && !game.damage.Debris;
            if(frame.gameObject.activeSelf!=visible) frame.gameObject.SetActive(visible);
            if(!visible) return;
            for(int i=0;i<slots.Length;i++)
            {
                if(i>=ledger.Capacity)
                {
                    if(slots[i]?.Root.gameObject.activeSelf==true) slots[i].Root.gameObject.SetActive(false);
                    continue;
                }
                var item=slots[i]??=BuildSlot(game,i);
                if(!item.Root.gameObject.activeSelf) item.Root.gameObject.SetActive(true);
                var job=ledger[i];
                bool locked=job?.Stage==FreightStage.Secured;
                int health=job==null?0:RoundToInt(job.Condition*100);
                if(item.Condition!=health || item.Id!=job?.Id || item.Stage!=(job?.Stage??default))
                {
                    item.Condition=health;
                    item.Id=job?.Id;
                    item.Stage=job?.Stage??default;
                    item.Case.gameObject.SetActive(locked);
                    if(locked) FreightCase.Condition(item.Case,job.Condition,job.Kind);
                    Lettering(game,item,i,job,health);
                }
                float goal=locked?1:0;
                if(item.Stroke==goal && item.Left.localPosition.x!=0) continue;
                item.Stroke=MoveTowards(item.Stroke,goal,dt/.23f);
                float offset=SmoothStep(.247f,.190f,item.Stroke);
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
                !Inventory.OnFoot(game) || ray.direction.z>=0 || ray.origin.z> -1.8f) return false;
            // Only the first solid hit counts. Aiming through the hatch wall,
            // engineering bulkhead or another slot cannot operate this one.
            if(!Physics.Raycast(ray,out var hit,3.2f,Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore)) return false;
            var ledger=game.Freight;
            for(int i=0;i<ledger.Capacity;i++)
            {
                if(slots[i]?.Root!=hit.transform) continue;
                var job=ledger[i];
                var held=ledger.CarriedBy(game.FreightPeer);
                string rack=$"Rack {i+1}";
                if(!WithinReach(ray.origin,i)) prompt=$"{rack}   Move closer";
                else if(held!=null && held.Slot==i)
                {
                    slot=i;
                    action=FreightAction.Secure;
                    prompt=$"E   Secure {held.Name} in rack {i+1}";
                }
                else if(held!=null) prompt=$"Use rack {held.Slot+1} for {held.Name}";
                else if(job==null) prompt=$"{rack}   Available";
                else if(job.Stage==FreightStage.Pickup) prompt=$"{rack}   Collect {job.Name} at terminal";
                else if(job.Stage==FreightStage.Carried) prompt=$"{rack}   Crew carrying {job.Name}";
                else if(!game.FreightLanded) prompt=$"{rack}   Land before releasing {job.Name}";
                else
                {
                    slot=i;
                    action=FreightAction.Release;
                    prompt=$"E   Release {job.Name}   {RoundToInt(100*job.Condition)}%";
                }
                return true;
            }
            return false;
        }

        public void Dispose()
        {
            Font.textureRebuilt-=Invalidate;
            foreach(var item in slots) item?.Label.Dispose();
            if(frame) Object.Destroy(frame.gameObject);
            if(ink) Object.Destroy(ink);
            tray.Dispose();
            jaw.Dispose();
            FreightCase.Dispose();
        }
    }
}
