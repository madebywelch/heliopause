using UnityEngine;

namespace Heliopause
{
    // The protected starter stays legible on a flat battery. Isolation of the
    // propulsion bus below the console does not shut down the reactor.
    sealed class ReactorPanel
    {
        static readonly Color Ink=CabinLight.Porcelain, Quiet=CabinLight.Rain;
        static readonly Color Line=CabinLight.Rule, Cyan=CabinLight.Sounding, Amber=CabinLight.Cabin;
        readonly Expedition game;
        readonly Panel display;
        readonly Material ink, lens;
        readonly BoxCollider start, boost;
        float redraw;

        public ReactorPanel(Expedition game,Transform equipment)
        {
            this.game=game;
            var mount=new GameObject("Reactor console").transform;
            mount.SetParent(equipment,false);
            mount.SetLocalPositionAndRotation(new(0,1.481f,-9.208f),Quaternion.Euler(0,180,0));
            ink=new Material(game.avionics.Graphics);
            display=new Panel(mount,game.avionics.Typeface,ink);
            foreach(var part in game.Model.Parts)
                if(part.Material=="Kestrel  /  Reactor witness glass")
                    lens=part.Renderer.sharedMaterial;

            // Match core.py. The pad faces stand proud of the backplate and
            // leave an unselectable gap between power and overdrive.
            BoxCollider Contact(string name, Vector3 center, Vector3 size)
            {
                var node=new GameObject(name).transform;
                node.SetParent(mount,false);
                node.localPosition=center;
                var shape=node.gameObject.AddComponent<BoxCollider>();
                shape.size=size;
                return shape;
            }
            Contact("Reactor casing",new(0,-.005f,.055f),new(.754f,.451f,.089f));
            start=Contact("Reactor power",new(-.166f,-.14f,.006f),new(.304f,.083f,.008f));
            boost=Contact("Reactor overdrive",new(.166f,-.14f,.006f),new(.304f,.083f,.008f));
        }

        public bool TryTarget(RaycastHit hit,out bool overdrive)
        {
            overdrive=hit.collider==boost;
            return (overdrive || hit.collider==start) && Vector3.Dot(hit.normal,display.Mount.forward)<-.9f;
        }

        public void Dispose()
        {
            display.Dispose();
            if(display.Mount) Object.Destroy(display.Mount.gameObject);
            Object.Destroy(ink);
        }

        public void Tick(float dt)
        {
            redraw-=dt;
            if(redraw>0) return;
            redraw=.2f;
            var power=game.Power;
            var core=power.Reactor;
            bool hot=core.Overdrive || core.Cooling;
            var color=!core.Enabled?Quiet:hot?Amber:Cyan;
            if(lens)
            {
                float gain=core.Enabled?1.25f+1.3f*core.OutputKW/Reactor.BoostKW:0;
                lens.SetColor("_EmissionColor",color*gain);
                lens.SetColor("_BaseColor",core.Enabled?color.gamma*.63f:CabinLight.Rule.gamma);
            }
            var font=game.avionics.Typeface;
            font.RequestCharactersInTexture("ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789kW.s%/",64);
            ink.mainTexture=font.material.mainTexture;
            string state=!core.Enabled?"OFFLINE":core.Overdrive?"OVERDRIVE":core.Cooling?"COOLING":"ONLINE";
            display.Bar(-310,151,6,26,color);
            display.Text(-291,141,"REACTOR",24,Ink);
            display.Text(230,141,state,21,color,true,153);
            display.Bar(-310,123,620,2,Line);

            display.Text(-310,86,"GENERATION",18,Quiet);
            display.Text(-310,31,$"{core.OutputKW:0.0} kW",39,Ink,false,210);
            if(core.Enabled) display.Text(-86,34,$"/ {core.LimitKW:0} kW",20,color,false,113);
            display.Bar(52,61,2,86,Line);
            float net=power.NetKW;
            string pack=!power.Live?"PACK EMPTY":net>.05f?"PACK DRAW":net<-.05f?"CHARGING":"BALANCED";
            display.Text(78,86,pack,18,power.Live?Quiet:CabinLight.Flare);
            display.Text(78,31,$"{Mathf.Abs(net):0.0} kW",32,net>.05f?Amber:Ink,false,230);

            display.Text(-310,-22,"CORE HEAT",18,Quiet);
            display.Text(-128,-22,$"{100*core.Heat:0}%",19,hot?Amber:Ink,true,76);
            display.Bar(-310,-49,622,10,Line);
            display.Bar(-310,-49,622*core.Heat,10,hot?Amber:Cyan);
            // Room for the isotope that will run it one day. Nothing burns yet.
            display.Text(-310,-73,"ISOTOPE FUEL",15,Quiet);
            Gauge(display,-128,-67.5f,152,11,Line);
            var home=game.Home;
            float cable=home==null?0:home.ShipKW(game.Crew.Visiting?game.Crew.Me.Aboard:game.FreightPeer);
            if(cable!=0) display.Text(196,-73,cable>0?$"TO HOME {cable:0.0} kW":$"FROM HOME {-cable:0.0} kW",15,Cyan,true,226);
            else display.Text(196,-73,"NOT IN USE",15,Quiet,true,226);
            int seconds=Mathf.CeilToInt(core.Cooling?core.CooldownSeconds:core.BoostSeconds);
            string budget=core.Cooling?"LOCKOUT":"FULL LOAD";
            if(core.Enabled || core.Cooling)
                display.Text(193,-22,$"{budget}   {seconds} s",19,hot?Amber:Cyan,true,232);

            bool guest=game.Crew.Visiting;
            display.Text(-166,-149,guest?"READ ONLY":core.Enabled?"SHUT DOWN":"START",24,guest?Quiet:Ink,true);
            string action=guest || !core.Enabled || core.Cooling?"LOCKED":core.Overdrive?"END OVERDRIVE":"OVERDRIVE";
            display.Text(166,-149,action,23,action=="LOCKED"?Quiet:Amber,true,260);
            display.Present();
        }

        // An outline with nothing in it.
        internal static void Gauge(Panel p,float x,float y,float w,float h,Color tint)
        {
            foreach(float side in new[]{-.5f,.5f}) p.Bar(x-1,y+side*h,w+2,2,tint);
            foreach(float end in new[]{x,x+w}) p.Bar(end-1,y,2,h,tint);
        }
    }
}
