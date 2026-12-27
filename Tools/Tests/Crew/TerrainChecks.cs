using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class TwoPilots
    {
        (double x,double z,float deck) craterSite,skidSite;
        float craterDepth,skidDepth;

        (double x,double z,float deck) FindImpact(int pilot)
        {
            var own=Find(pilot).Frame;
            var other=Find(pilot==host?guest:host).Frame;
            // The highest ground within reach. A ship may come down near a shore, beside a herd that drinks there.
            (double x,double z,float deck) best=(0,0,4);
            for(int i=0;i<24;i++)
            {
                double angle=i*Math.PI/12;
                double x=Math.Round(own.Latitude*OceanWorld.Radius+30*Math.Cos(angle));
                double z=Math.Round(own.Longitude*OceanWorld.Radius+30*Math.Sin(angle));
                double dx=x-other.Latitude*OceanWorld.Radius,dz=z-other.Longitude*OceanWorld.Radius;
                if(dx*dx+dz*dz<42*42) continue;
                if(OceanWorld.TryLand(x,z,out var deck,out _) && deck>best.deck && Math.Abs(deck-own.Altitude)<30) best=(x,z,deck);
            }
            if(best.deck>4) return best;
            throw new InvalidOperationException("No dry crew impact fixture beside berth "+pilot);
        }

        IEnumerator SharedTerrain()
        {
            CheckSharedSea();
            craterSite=FindImpact(host);
            skidSite=FindImpact(guest);
            RejectInvalidTerrain();
            yield return Sync("impact-sites");
            if(IsHost)
                Verify(ImpactField.Strike(craterSite.x,craterSite.z,new Vector3(0,-19,0),Vector3.up,.15f),
                    "host cuts a crater beside its berth");
            else
                Verify(ImpactField.Strike(skidSite.x,skidSite.z,new Vector3(12,-4,0),Vector3.up,.2f,3,false,true) &&
                    ImpactField.Sample(skidSite.x,skidSite.z)==0,"guest defers its skid until the host commits");
            yield return Wait("host crater and guest skid on both ships",()=>ImpactField.Sample(craterSite.x,craterSite.z)<0 &&
                ImpactField.Sample(skidSite.x,skidSite.z)<0);
            craterDepth=ImpactField.Sample(craterSite.x,craterSite.z);
            skidDepth=ImpactField.Sample(skidSite.x,skidSite.z);
            Verify(ImpactField.Sample(skidSite.x-4,skidSite.z)<0 &&
                OceanWorld.TryLand(craterSite.x,craterSite.z,out var deck,out _) &&
                Math.Abs(deck-craterSite.deck-craterDepth)<.001f &&
                OceanWorld.TryLand(skidSite.x,skidSite.z,out deck,out _) &&
                Math.Abs(deck-skidSite.deck-skidDepth)<.001f,"shared collision follows crater and directional furrow");
            yield return Sync("impacts-applied");
            yield return SharedWreck();
        }

        // The guest's ship is pressed into the ground, then leaves its hole. The
        // host orders both, and the second takes the place of the first.
        IEnumerator SharedWreck()
        {
            var own=Find(guest).Frame;
            double x=0,z=0;
            for(int i=0;i<24;i++)
            {
                double angle=i*Math.PI/12;
                x=Math.Round(own.Latitude*OceanWorld.Radius+80*Math.Cos(angle));
                z=Math.Round(own.Longitude*OceanWorld.Radius+80*Math.Sin(angle));
                if(OceanWorld.TryLand(x,z,out var deck,out _) && deck>9 && !ImpactField.Intersects(x-24,z-24,x+24,z+24)) break;
            }
            double bank=x+7;
            int before=ImpactField.Count;
            yield return Sync("wreck-site");
            if(!IsHost) Verify(ImpactField.Lay(0,new GroundStroke(GroundStroke.Op.Press,0,x,z,6,4,Vector2.up,8,1,1.4f,10))==
                ImpactField.Laid.Asked,"guest asks the host for the ground its hull pushed up");
            yield return Wait("soil swells round the guest's hull on both ships",()=>
                ImpactField.Count==before+1 && ImpactField.Sample(bank,z)>.5f);
            yield return Sync("wreck-buried");
            if(!IsHost)
            {
                Verify(ImpactField.TryPress(0,x,z,5,out var press) && ImpactField.Lay(0,press.Vacate(0))==ImpactField.Laid.Asked,
                    "guest vacates its own stroke");
            }
            yield return Wait("both ships see the empty hole",()=>ImpactField.Sample(x,z)<-2);
            Verify(ImpactField.Count==before+1,"a hull and its hole share one stroke");
            yield return Sync("wreck-left");
        }

        void CheckSharedSea()
        {
            var live=game.weather.Airflow;
            Verify((float)live.SeaTime==live.Seconds,"crew waves use the shared weather clock");
            var local=new Squall();
            var arrival=new Squall();
            local.Seek(63000,0,OceanWorld.Point(0,.1));
            local.Tick(80,0,OceanWorld.Point(0,.1));
            arrival.Seek(63080,68000,OceanWorld.Point(.2,-.5));
            var a=new SeaState();
            var b=new SeaState();
            a.Sample(0,71600,local,local.SeaTime);
            b.Sample(0,71600,arrival,arrival.SeaTime);
            float wave=a.Surface(Vector3.zero,out float depth);
            Verify(depth>0 && local.Drift!=arrival.Drift && a.SurfaceWind==b.SurfaceWind &&
                wave==b.Surface(Vector3.zero) && a.Surface(Vector3.right*4)==b.Surface(Vector3.right*4),
                "late arrival and surface pilot resolve the same waterline and slope");
            arrival.Tick(1,0,OceanWorld.Point(0,.1));
            b.Sample(0,71600,arrival,arrival.SeaTime);
            Verify(Mathf.Abs(wave-b.Surface(Vector3.zero))>.0001f,"shared ocean advances over time");
        }

        void RejectInvalidTerrain()
        {
            int before=ImpactField.Count;
            var replica=crew.Get<CrewTerrain>();
            using var bytes=new MemoryStream();
            using var writer=new BinaryWriter(bytes);
            if(IsHost)
            {
                writer.Write(1u);
                writer.Write((byte)0);
                writer.Write(skidSite.x);
                writer.Write(skidSite.z);
                foreach(float value in new[]{12f,-4,0,0,float.NaN,0,.2f,3}) writer.Write(value);
                writer.Write((byte)2);
            }
            else
            {
                // The second record is not a kind of stroke.
                writer.Write((byte)2);
                foreach(byte kind in new byte[]{4,3})
                {
                    writer.Write((byte)0);
                    writer.Write((ushort)before);
                    writer.Write(kind);
                    writer.Write((int)(craterSite.x*100));
                    writer.Write((int)(craterSite.z*100));
                    foreach(short value in new short[]{100,0,0,0,600}) writer.Write(value);
                    writer.Write((byte)255);
                    writer.Write(0u);
                    writer.Write((ushort)0);
                }
            }
            bytes.Position=0;
            using var reader=new BinaryReader(bytes);
            Verify(replica.Receive(IsHost?guest:host,reader)==Verdict.Malformed && ImpactField.Count==before,
                "malformed impact or bad tail cannot partially modify terrain");
        }

        IEnumerator ReplayedTerrain()
        {
            yield return Wait("returning guest receives crater and skid exactly once",()=>
                craterDepth<0 && skidDepth<0 && ImpactField.Sample(craterSite.x,craterSite.z)==craterDepth &&
                ImpactField.Sample(skidSite.x,skidSite.z)==skidDepth);
            yield return Sync("impacts-replayed");
        }
    }
}
