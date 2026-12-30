using UnityEngine;
using static Heliopause.FreightCase;

namespace Heliopause
{
    // On the hard shell of the sliding crane chair, facing the aisle.
    sealed class HeronCrane : ICraneView
    {
        readonly Transform deck, cradle, remote;
        readonly Stamp casting;

        readonly HeronModel model;
        public Transform Deck => deck;
        int moved=-1;
        public bool Moving => moved==Time.frameCount;
        public bool Out => true;
        Vector3 Roof => model.Plan.load.roof;
        public Vector3 Hook => Roof+new Vector3(model.Rig["trolley across"],-model.Rig["lines"],model.Rig["trolley along"]);
        // Keep the frame in the picture and clip the hull above it.
        public float Cut => Hook.y+1.1f;
        public Vector3 Lens => Hook+Vector3.up*1.4f;
        public Rect Reach { get; }
        public Rect Room => Rect.MinMaxRect(-12,Roof.z-6,12,Roof.z+6);

        internal string Drive(Hands keys,float dt)
        {
            int before=model.Rig.Revision;
            string prompt=model.Jog(keys,dt);
            if(model.Rig.Revision!=before) moved=Time.frameCount;
            return prompt;
        }

        internal HeronCrane(ShipRig rig,HeronModel model)
        {
            this.model=model;
            Reach=model.Reach;
            deck=rig.Root;
            // The shoe takes the heel of the grip. Rubber cheeks hold it between the
            // collars and two pads support the glass, leaving the stick free.
            var c=new FreightCasting();
            c.Body(Alloy,new(0,57,29.5f),86,254,9,10,2);
            c.Body(Alloy,new(0,-65.5f,-2),82,12,58,5,2);
            for(int s=-1;s<=1;s+=2)
            {
                c.Body(Boot,new(s*22,-17,5),10,60,42,4,2);
                c.Body(Boot,new(s*27,126,17),20,64,16,6,2);
                for(int i=0;i<2;i++) c.Body(Steel,new(s*33,-46+i*95,24),9,9,3,4.5f,1);
            }
            casting=new Stamp("Crane control cradle",c);
            cradle=casting.Instance(rig.Body("Crane seat"));
            // The seat back leans nine degrees. The grip stands 34 mm off its rear face.
            cradle.SetLocalPositionAndRotation(new(.145f,3.31247f,7.43227f),Quaternion.Euler(-9,180,0));
            remote=CraneRemote.Copy(cradle);
        }

        public Pose Holder => new(deck.InverseTransformPoint(cradle.position),Quaternion.Inverse(deck.rotation)*cradle.rotation);
        public Vector3 Control => deck.InverseTransformPoint(cradle.TransformPoint(new(0,.088f,-.020f)));
        public bool Empty
        {
            get => !remote.gameObject.activeSelf;
            set { if(Empty!=value) remote.gameObject.SetActive(!value); }
        }

        public void Dispose()
        {
            if(cradle) Object.Destroy(cradle.gameObject);
            casting.Dispose();
        }
    }
}
