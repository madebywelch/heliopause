using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class TwoPilots
    {
        static readonly string PlantPhase=Environment.GetEnvironmentVariable("CREW_PLANTS");
        static bool PlantRun=>PlantPhase is "save" or "resume";

        // The two native Wickwood sites from Look/WickwoodViews. The sheltered
        // stand falls. The frozen stand loses three plumes across the visits.
        const int BankX=32120,BankZ=511328,IceX=79795,IceZ=529023;

        IEnumerator PlantReturn()
        {
            bool writer=PlantPhase=="save";
            yield return Connect(continuing:IsHost && !writer,announce:false);
            yield return Wait("landed and ready to keep the crew journey",()=>!game.Boarding && crew.Me.Frame.Landed);
            // As in the crowd checks, pick two fixture cells near the home
            // berths so both processes can identify them without sharing a file.
            const double step=FloraField.TreeSide/(double)FloraField.TreeRows;
            var home=LandingSite.Berths[0];
            int x=(int)Math.Floor(home.x/step),z=(int)Math.Floor(home.y/step);
            var tree=new TreeFall(Vector3.right,Quaternion.Euler(0,37,0),1.48f,new(0,-.2f,3),.7f,2,1.4f){Scale=1.18f};
            var wick=new TreeFall(Vector3.forward,Quaternion.Euler(0,22,0),1.34f,new(-1,.15f,0),.8f,1,.9f){Scale=.92f};
            var visitor=new TreeFall(Vector3.left,Quaternion.identity,1.61f,new(0,.1f,-2),.45f,1.2f,1.7f){Scale=.83f};
            uint vesper=OceanWorld.Seed(0),lumen=OceanWorld.Seed(2);
            IEnumerator Observe(string label,byte mask,bool guestCut=false)
            {
                var field=game.weather.GetComponent<FloraField>();
                yield return Wait(label+" settled Vesper and Lumen poses, plume mask "+mask,()=>
                    field.SettledForCrew(0,x+6,z,tree) && field.SettledForCrew(2,BankX,BankZ,wick) &&
                    field.SettledForCrew(0,x-6,z,guestCut?visitor:null) && field.PlumesForCrew(IceX,IceZ)==mask);
                Verify(field.SettledForCrew(0,x+5,z,null) && field.SettledForCrew(2,BankX+1,BankZ,null) &&
                    field.SettledForCrew(2,IceX,IceZ,null) && field.PlumesForCrew(IceX+1,IceZ)==0,
                    label+" neighbours stand and the damaged clump stays rooted");
            }
            var plants=crew.Get<CrewPlants>();
            if(writer)
            {
                CheckPlantPackets();
                CheckPlantHistory(game.weather.GetComponent<FloraField>());
                plants.Fell(0,vesper,x+6,z,tree);
                plants.Fell(2,lumen,BankX,BankZ,wick);
                plants.Strip(lumen,IceX,IceZ,1);
                yield return Observe("before shutdown",1);
                crew.Disconnect();
                yield return Title();
                Verify(!string.IsNullOrEmpty(Journey.Shelf(Role+".Host")?.Latest?.PlantDamage),
                    "host wrote plant damage with the flight");
            }
            else
            {
                if(IsHost)
                {
                    yield return Observe("cold reopen before guest",1);
                    File.WriteAllText(Path.Combine(Run,"listening"),"");
                }
                yield return Wait("late guest admitted",()=>crew.Pilots.Length==2,60);
                yield return Observe("late join",1);
                yield return Sync("initial-forest");
                if(IsHost) plants.Strip(lumen,IceX,IceZ,2);
                else
                {
                    var request=new CrewPlants.Change{planet=0,x=x-6,z=z};
                    Verify(request.Near(crew.Me.Frame,crew.Me.Frame),"visitor near the second Vesper tree");
                    // The guest stands on Vesper. Its request to damage
                    // the neighbouring Lumen root must never be accepted.
                    plants.Strip(lumen,IceX+1,IceZ,8);
                    plants.Fell(0,vesper,x-6,z,visitor);
                }
                yield return Observe("live guest fall and host brush",3,true);
                yield return Sync("live-forest");
                if(IsHost)
                {
                    yield return Wait("guest left the session",()=>crew.Pilots.Length==1);
                    plants.Strip(lumen,IceX,IceZ,4);
                    yield return Observe("while guest away",7,true);
                }
                else
                {
                    crew.Disconnect();
                    yield return Title();
                    var guestSave=Journey.Shelf(Role+".Guest")?.Latest;
                    Verify(guestSave!=null && string.IsNullOrEmpty(guestSave.PlantDamage),
                        "guest flight holds no copy of host vegetation");
                }
                yield return Sync("new-damage");
                if(!IsHost) yield return Connect();
                yield return Wait("guest readmitted",()=>crew.Pilots.Length==2,60);
                yield return Observe("rejoin",7,true);
                int guest=IsHost ? crew.Pilots[1].Peer : crew.LocalPeer;
                yield return Sync("interrupt");
                if(IsHost)
                {
                    yield return Wait("guest seat retained on a broken line",()=>crew.Absent(guest));
                    // Split the returning snapshot across two packets.
                    for(int i=0;i<52;i++) plants.Strip(lumen,IceX+100+i,IceZ,1);
                    plants.Strip(lumen,IceX,IceZ,8);
                }
                else
                {
                    yield return Wait("line interrupted",()=>crew.Returning);
                    var field=game.weather.GetComponent<FloraField>();
                    yield return Wait("authoritative history replaced without raising either tree",()=>
                    {
                        if(!field.SettledForCrew(0,x+6,z,tree) || !field.SettledForCrew(2,BankX,BankZ,wick))
                            throw new InvalidOperationException("The forest reset during connection recovery.");
                        return !crew.Returning && field.PlumesForCrew(IceX,IceZ)==15 &&
                            field.PlumesForCrew(IceX+151,IceZ)==1;
                    },35);
                    Verify(crew.LocalPeer==guest,"same pilot recovered the line");
                }
                yield return Observe("repaired line",15,true);
                yield return Sync("drop");
                if(IsHost) { yield return Wait("host termination",()=>false); yield break; }
                yield return Title();
            }
            finished=true;
            Debug.Log("CREW DONE "+Role);
            Application.Quit(0);
        }
    }

    public sealed partial class FloraField
    {
        internal byte PlumesForCrew(int x,int z) => stripped.GetValueOrDefault((OceanWorld.Seed(2),x,z));

        internal bool SettledForCrew(int planet,int x,int z,TreeFall expected)
        {
            if(!fallen.TryGetValue((planet,OceanWorld.Seed(planet),x,z),out var log)) return expected==null;
            // A guest's unconfirmed prediction must never satisfy this check.
            if(expected==null || !Timber.Any(c=>c.log==log)) return false;
            var root=Vector3.zero;
            var turn=Quaternion.identity;
            var pose=Quaternion.AngleAxis(expected.limit*Mathf.Rad2Deg,expected.axis)*expected.initial;
            return !log.Pose(ref root,ref turn) && root==expected.displacement && log.Scale==expected.Scale &&
                Mathf.Abs(Quaternion.Dot(turn,pose))>.99999f;
        }
    }
}
