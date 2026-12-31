using UnityEngine;
using static Heliopause.OceanWorld;
using static UnityEngine.Mathf;
using Action=Heliopause.KeeperTray.Action;

namespace Heliopause
{
    internal partial struct KeeperTray
    {
        // A curled, pointed husk with a raised central vein. Both sides show.
        internal static Mesh Skin()
        {
            var vertices=new Vector3[9*5*2];
            var faces=new int[8*4*6*2];
            int f=0;
            for(int i=0;i<=8;i++)
            for(int j=0;j<5;j++)
            {
                float t=i/8f,u=j*.5f-1,w=Sin(PI*t);
                int a=i*5+j;
                vertices[a]=vertices[a+45]=new Vector3((t-.5f)*.072f,
                    .002f+.014f*Pow(t,4)+w*(.006f*u*u+.003f*(j==2?1:0)+.003f*u*Sin(9*t)),.016f*u*(.04f+w));
                if(i==0 || j==0) continue;
                foreach(int k in new[]{a-6,a-5,a,a-6,a,a-1})
                {
                    faces[f]=k;
                    faces[faces.Length-1-f++]=k+45;
                }
            }
            var mesh=new Mesh {vertices=vertices,triangles=faces};
            mesh.RecalculateNormals();
            return mesh;
        }

        // A rolled lip around a shallow rectangular pan.
        internal static Mesh Pan()
        {
            float[] sizes={0,.89f,.96f,1,.94f,0};
            float[] heights={.005f,.005f,.022f,.021f,-.002f,-.002f};
            const int sides=48;
            var points=new Vector3[sides*sizes.Length];
            var faces=new int[sides*(sizes.Length-1)*6];
            int f=0;
            for(int r=0;r<sizes.Length;r++)
            for(int s=0;s<sides;s++)
            {
                float a=s*2*PI/sides,x=Sin(a),z=Cos(a);
                float scale=sizes[r]/Pow(Pow(Abs(x),6)+Pow(Abs(z),6),1f/6);
                int i=r*sides+s,j=r*sides+(s+1)%sides;
                points[i]=new Vector3(.096f*x*scale,heights[r],.065f*z*scale);
                if(r==0) continue;
                faces[f++]=i-sides; faces[f++]=i; faces[f++]=j-sides;
                faces[f++]=j-sides; faces[f++]=i; faces[f++]=j;
            }
            var mesh=new Mesh {name="Folded tray",vertices=points,triangles=faces};
            mesh.RecalculateNormals();
            return mesh;
        }
    }

    internal sealed partial class ColonyField
    {
        Mesh trayMesh;

        // Workers travel radially. Put the pan to one side and loose skins on
        // the bed side, away from the 26 cm rim. Neither touches the mouth.
        internal static Vector2 TrayOffset(LifeTown town,int i,bool loose)
        {
            var m=town.Mouths[i];
            var outward=new Vector2((float)(m.East-town.East),(float)ImpactField.Wrap(Ochre,m.North-town.North)).normalized;
            return loose?-.72f*outward:.46f*new Vector2(outward.y,-outward.x);
        }

        internal bool TrayTarget(double x,double z,out LifeTown town,out int index,out Action action,out string line)
        {
            town=null;
            index=-1;
            action=Action.None;
            line="";
            if(lookedSeed!=Seed(Ochre)) return false;
            foreach(var home in cellars)
            {
                // A saved tray needs a permanent plot to return to after loading.
                if(!home.Alive || LifeTown.Placed.Contains(home)) continue;
                game.Trays.TryGetValue(home.Seed,out var tray);
                for(int i=0;i<home.Mouths.Length;i++)
                {
                    var m=home.Mouths[i];
                    double dx=x-m.East,dz=ImpactField.Wrap(Ochre,z-m.North);
                    if(dx*dx+dz*dz>1 || !Dry(m.East,m.North,out _,out _)) continue;
                    var aim=new Vector2((float)dx,(float)dz);
                    town=home;
                    index=i;
                    var loose=TrayOffset(home,i,true);
                    var pan=TrayOffset(home,i,false);
                    if((aim-loose).sqrMagnitude<.22f*.22f && tray.Shed(i,BinarySystem.Time) &&
                        Dry(m.East+loose.x,m.North+loose.y,out _,out _))
                    {
                        action=Action.Gather;
                        line=$"E   Gather {KeeperTray.Windrow} shed Panewort skins";
                        return true;
                    }
                    if(aim.sqrMagnitude>.29f*.29f && (aim-pan).sqrMagnitude>.21f*.21f) continue;
                    if(tray.door==0)
                    {
                        if(!Dry(m.East+pan.x,m.North+pan.y,out _,out _)) return false;
                        action=Action.Set;
                        line="E   Fold a tray here   /   1 aluminium";
                    }
                    else if(tray.door!=i+1) line="Cellarers   /   Tray at another mouth";
                    else
                    {
                        if(tray.founders.sealedBed)
                        {
                            line="Cold sleep   /   Two Cellarers, covered starter and nuts";
                            return true;
                        }
                        bool kept=tray.founders.claim.Held;
                        if((aim-pan).sqrMagnitude<=.21f*.21f && ReadyFounders(home,i) &&
                            WithinReach(game.transform.position,game.eyes.transform.position) &&
                            (!kept || game.Crew is not {Active:true,IsHost:false}))
                        {
                            action=Action.Sleep;
                            line=kept?"Hold E   Put both Cellarers and their starter into cold sleep":
                                "Hold E   Claim both Cellarers";
                            return true;
                        }
                        if(kept)
                        {
                            line="Claimed Cellarers   /   Awake at the tray";
                            return true;
                        }
                        // An early press at the pan must not pack it up beneath the pair.
                        if(tray.founders.departing && departing==tray.founders.id && departureFrame>=Time.frameCount-1)
                        {
                            line="Stay still within 1 m of both Cellarers and aim at the tray";
                            return true;
                        }
                        bool fill=tray.count<KeeperTray.Full && game.Pack.Store.Holds(Inventory.Tool.PaneSkin)>0;
                        action=fill?Action.Fill:Action.Recover;
                        string amount=tray.count==0?"Empty":tray.count==KeeperTray.Full?"Full":$"{tray.count}/3 skins";
                        line=amount+(fill?"   E   Add skin     F   Take tray":"   E   Take tray");
                        if(tray.founders.visits==2) line+=tray.count==0?"   /   Leave a skin":"   /   Wait close and still at dusk after rain";
                        else if(tray.count>0) line+=$"   /   Stay still nearby before rain   {tray.founders.visits}/2";
                    }
                    return true;
                }
            }
            return false;
        }

        void DrawTray(LifeTown town,double x,double z,double now)
        {
            game.Trays.TryGetValue(town.Seed,out var tray);
            for(int i=0;i<town.Mouths.Length;i++)
            {
                var m=town.Mouths[i];
                if(RangeSquared(m.East-x,m.North-z)>12*12 || !Dry(m.East,m.North,out _,out _)) continue;
                if(tray.Shed(i,now)) DrawOffer(m,TrayOffset(town,i,true),true,KeeperTray.Full);
                if(tray.door!=i+1) continue;
                var offset=TrayOffset(town,i,false);
                if(tray.founders.sealedBed) DrawBed(m,offset,in tray);
                else DrawOffer(m,offset,false,tray.count);
            }
        }

        void DrawOffer(LifeTown.Mouth m,Vector2 offset,bool loose,int count)
        {
            double e=m.East+offset.x,n=m.North+offset.y;
            if(!Dry(e,n,out float y,out var up)) return;
            var frame=Surface(e,n,y,up,game);
            if(!GeometryUtility.TestPlanesAABB(frustum,new Bounds(frame.GetPosition(),Vector3.one*.36f))) return;
            if(!loose)
            {
                if(!trayMesh) trayMesh=KeeperTray.Pan();
                var metal=game.Tools.Real(Inventory.Tool.Aluminium).finish[1];
                Graphics.RenderMesh(new RenderParams(metal){layer=Sightlines.Landscape},trayMesh,0,frame);
            }
            if(count==0) return;
            var (mesh,finish)=game.Tools.Real(Inventory.Tool.PaneSkin);
            for(int k=0;k<count;k++)
            {
                var at=new Vector3((k-1)*.042f,.002f+(loose?0:.005f),(k==1?-.017f:.012f))*(loose?1.5f:1);
                var pose=frame*Matrix4x4.TRS(at,Quaternion.Euler(0,39+57*k,0),Vector3.one);
                Graphics.RenderMesh(new RenderParams(finish[0]){layer=Sightlines.Landscape},mesh,0,pose);
            }
        }
    }
}
