using UnityEngine;
using static Heliopause.FreightCase;

namespace Heliopause
{
    // Two reels hang on the port wall, one for each vehicle, with an inlet beside
    // its bottles. The flexible jacket carries air and charge on isolated lines.
    internal sealed class TrikeService : System.IDisposable
    {
        internal const float Reach=8;

        Vector3 outlet;
        System.Func<Vector3,Vector3> nearest;
        readonly Transform reel,plate,port,plug,stored;
        readonly TrikeHose hose=new();
        readonly Stamp wall,bracket,receiver,connector;
        bool connected;
        Vector3 last;

        // Upright its plate lies flat on a post, across it on a strip of wall.
        internal void Hang(Vector3 at,bool post,System.Func<Vector3,Vector3> nearest)
        {
            reel.localPosition=outlet=at;
            plate.localRotation=post ? Quaternion.Euler(0,0,90) : Quaternion.identity;
            this.nearest=nearest;
        }

        // Use the actual deployed length, including the downward bend
        // before the dry-break plug. Do not feed a hose through the saddle.
        internal static float Route(Vector3 start,Vector3 end,Vector3[] path)
        {
            // Both ferrules face vertically. The pressure-stiffened last
            // bend must descend between the seat and oxygen swivel.
            float span=Vector3.ProjectOnPlane(end-start,Vector3.up).magnitude;
            var a=start-Vector3.up*Mathf.Lerp(.31f,.50f,span/4.5f);
            var b=end+Vector3.up*Mathf.Lerp(.76f,1.12f,span/4.5f);
            // The reel retracts excess slack near full extension. Keep the
            // last bend clear of the adjacent oxygen outlet.
            float sag=.14f*Mathf.Clamp01(span)*Mathf.InverseLerp(4.5f,2.4f,span);
            int count=path!=null?path.Length-1:32;
            var previous=start;
            if(path!=null) path[0]=start;
            float length=0;
            for(int i=1;i<=count;i++)
            {
                float t=(float)i/count,u=1-t;
                var point=start*(u*u*u)+a*(3*t*u*u)+b*(3*t*t*u)+end*(t*t*t);
                point.y-=32*sag*u*u*u*t*t;
                if(i==1) point=start-Vector3.up*.028f;
                if(i==count-1) point=end+Vector3.up*.028f;
                if(path!=null) path[i]=point;
                length+=Vector3.Distance(point,previous);
                previous=point;
            }
            return length;
        }

        internal TrikeService(Transform deck,VehicleModel bike)
        {
            outlet=bike.Spec.Hold.Outlet;
            var casting=new FreightCasting();
            var side=Quaternion.Euler(0,90,0);
            var up=Quaternion.Euler(-90,0,0);
            casting.Body(Alloy,new(0,116,-160),135,58,205,24,7);
            casting.Body(Ink,new(0,112,-103),173,148,121,53,9,side);
            casting.Body(Alloy,new(0,96,-13),137,137,120,60,9,side);
            for(int s=-1;s<=1;s+=2)
            {
                casting.Body(Alloy,new(s*65,112,-103),175,175,17,87.5f,4,side);
                casting.Body(Steel,new(s*75,112,-103),63,63,15,31.5f,4,side);
                casting.Body(Ink,new(s*83,112,-103),35,35,9,17.5f,3,side);
            }
            casting.Body(Ink,new(0,37,0),79,79,29,39.5f,4,up);
            casting.Body(Lock,new(0,26,0),74,74,16,37,3,up);
            casting.Body(Steel,new(0,14,0),54,54,14,27,3,up);
            casting.Body(Boot,new(0,4,0),41,41,12,20.5f,3,up);
            wall=new Stamp("Service reel",casting);
            reel=wall.Instance(deck);
            reel.SetLocalPositionAndRotation(outlet,side);
            // The bracket that carries it, bolted down at both ends.
            casting=new FreightCasting();
            casting.Body(Ink,new(0,0,-275),320,108,10,23,3);
            casting.Body(Alloy,new(0,0,-265),312,102,17,22,5);
            for(int s=-1;s<=1;s+=2)
                for(int k=-1;k<=1;k+=2) casting.Body(Steel,new(s*129,27*k,-254),16,16,13,8,2);
            bracket=new Stamp("Service bracket",casting);
            plate=bracket.Instance(reel);
            plate.localPosition=new(0,.105f,0);

            casting=new FreightCasting();
            casting.Body(Alloy,new(0,0,-129),163,79,42,24,6);
            casting.Body(Boot,new(0,0,-105),98,71,16,26,4);
            casting.Body(Steel,new(0,0,-97),61,61,18,30.5f,3);
            casting.Body(Ink,new(0,0,-86),53,53,11,26.5f,3);
            for(int s=-1;s<=1;s+=2)
            {
                casting.Body(Steel,new(s*64,0,-105),15,15,12,7.5f,3);
                casting.Body(s<0?Lock:Alloy,new(s*11,0,-80),17,17,7,8.5f,2);
                casting.Body(Ink,new(s*11,0,-76),10,10,4,5,1);
            }
            receiver=new Stamp(bike.Spec.Callsign+" inlet",casting);
            port=receiver.Instance(bike.Body);
            port.SetLocalPositionAndRotation(bike.Spec.Hold.Socket,up);
            casting=new FreightCasting();
            casting.Body(Steel,new(0,0,-72),68,68,22,34,4);
            casting.Body(Lock,new(0,0,-51),72,72,26,36,5);
            casting.Body(Alloy,new(0,0,-35),59,59,14,29.5f,3);
            casting.Body(Boot,new(0,0,-15),46,46,30,23,5);
            connector=new Stamp("Service plug",casting);
            plug=connector.Instance(port);
            plug.gameObject.SetActive(false);
            stored=connector.Instance(reel);
            stored.localRotation=up;
        }

        internal void Visible(bool visible)
        {
            if(reel && reel.gameObject.activeSelf!=visible) reel.gameObject.SetActive(visible);
        }

        // The receiver rides on the springs. Follow it.
        internal void Show(bool active)
        {
            var end=reel.parent.InverseTransformPoint(port.position);
            if(connected==active && (!active || last==end)) return;
            connected=active;
            plug.gameObject.SetActive(active);
            stored.gameObject.SetActive(!active);
            if(!active) { hose.Hide(); return; }
            last=end;
            var path=hose.Path;
            Route(nearest?.Invoke(end)??outlet,end,path);
            for(int i=0;i<path.Length;i++) path[i]=reel.parent.TransformPoint(path[i]);
            hose.Render(reel);
        }

        public void Dispose()
        {
            hose.Dispose();
            if(reel) Object.Destroy(reel.gameObject);
            wall.Dispose();
            bracket.Dispose();
            receiver.Dispose();
            connector.Dispose();
        }
    }
}
