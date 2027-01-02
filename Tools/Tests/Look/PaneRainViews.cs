using System.Collections;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("vesper-weather")]
        static IEnumerator VesperWeather(Vector3 spot,Vector3 light)
        {
            yield return RainHelm(spot,light);
            yield return VesperStars(spot,light);
            yield return VesperRanges(true);
        }

        [LookView("vesper-noon")]
        static IEnumerator VesperNoon(Vector3 spot,Vector3 light) => VesperRanges(false);

        static IEnumerator VesperRanges(bool includeDusk)
        {
            game.weather.DebugPanel.Set(game,WeatherPreset.Live);

            // Fly over the same broken cloud field at noon and as the sun sets.
            var at=Scout("vesper-noon",.96f,1,120,(a,b,c)=>Height(a,b)>10 &&
                Forecast(a,b,9000,f=>f.Storm<.4f) &&
                game.weather.Airflow.Front(a,b).Coverage is >.22f and <.68f);
            sizing="vesper-noon";
            yield return Sky(sizing,at,Height(at.Latitude,at.Angle)+340,30,-9,62);
            sizing=null;
            if(!includeDusk) yield break;
            for(int i=0;i<1000;i++)
            {
                at.Epoch+=SolarSystem.Period/2000;
                var sun=SolarSystem.Surface(0,at.Latitude,at.Angle,0,at.Epoch).Direction;
                if(sun.y>.025f) continue;
                at.Bearing=Mathf.Atan2(sun.x,sun.z);
                sizing="vesper-rose-dusk";
                yield return Sky(sizing,at,3400,30,3,58,16);
                sizing=null;
                yield break;
            }
            throw new System.InvalidOperationException("No sunset above the cloud field");
        }

        [LookView("rain-lamps")]
        static IEnumerator RainLamps(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            game.enabled=true;
            yield return Home();
            SitMinute(Expedition.Station.Helm);
            Set("Exterior",false);
            Set(game.GetComponent<Instruments>(),"ShowFps",false);
            BinarySystem.Reset(BinarySystem.Time+SolarSystem.Period*.5);
            yield return Frames(90);
            ((System.Collections.Generic.HashSet<string>)Get(game.systems,"disabled")).Remove("Landing");
            game.systems.Apply();
            if(!game.weather.DebugPanel.Set(game,WeatherPreset.Rain))
                throw new System.InvalidOperationException("Rain unavailable");
            yield return Frames(75);
            Debug.Log($"LOOK rain-lamps sun {Shader.GetGlobalVector("_LocalSun").x:F2} rain {game.weather.LocalAir.Rain:F3} drops {game.weather.shower.particleCount} lamps {game.systems.IsOn("Landing")}");
            Save("rain-lamps");
        }

        [LookView("rain-helm")]
        static IEnumerator RainHelm(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            Call(game,"SetStation",Expedition.Station.Helm);
            yield return Frames(30);
            if(!game.weather.DebugPanel.Set(game,WeatherPreset.Rain))
                throw new System.InvalidOperationException("Rain unavailable");
            var contact=game.weather.Contact;
            int hits=contact ? contact.ForwardHits : 0, fine=contact ? contact.FineHits : 0;
            yield return Frames(300);
            contact=game.weather.Contact;
            Debug.Log($"LOOK forward glass strikes {contact.ForwardHits-hits} fine strikes {contact.FineHits-fine} fine beads remaining {contact.FineCount}");
            Debug.Log($"LOOK rain-helm rain {game.weather.LocalAir.Rain:F3} pane radius {Shader.GetGlobalFloat("_PaneRadius"):F3}");
            InspectPane(contact,game.eyes);
            Save("rain-helm");
        }

        // Count centres before and after competing for the same atlas cell.
        // The viewport is split into thirds, with the grass in the middle row.
        static void InspectPane(RainContact contact,Camera eye)
        {
            var beads=(System.Array)Get(contact,"beads");
            var map=(Color32[])Get(contact,"map");
            int count=(int)Get(contact,"beadCount"),forward=0,inView=0;
            int[] live=new int[9],kept=new int[9];
            for(int i=0;i<count;i++)
            {
                var p=(Vector3)Get(beads.GetValue(i),"point");
                if(p.z<=3) continue;
                forward++;
                var v=eye.WorldToViewportPoint(p);
                if(v.z<=0 || v.x<0 || v.x>=1 || v.y<0 || v.y>=1) continue;
                inView++;
                int cell=3*(int)(3*v.y)+(int)(3*v.x);
                live[cell]++;
                var tile=(Vector2)Call(contact,"Tile",p);
                int x=Mathf.FloorToInt(tile.x),y=Mathf.FloorToInt(tile.y);
                if(x<0 || x>=320 || y<0 || y>=map.Length/320) continue;
                Color sample=map[y*320+x];
                var centre=new Vector2(x+2*sample.r-.5f,y+2*sample.g-.5f);
                if(sample.b>.002f && (centre-tile).sqrMagnitude<.00004f) kept[cell]++;
            }

            var shelter=(RainShelter)Get(contact,"shelter");
            var rain=shelter.Down;
            Debug.Log($"LOOK pane eye {eye.transform.position:F3} rain direction {rain:F3} live {count} forward {forward} in view {inView}");
            // Probe the catchment from outside towards the eye, then follow
            // the incoming rain back from each patch to distinguish lee from cover.
            var surfaces=(System.Collections.IDictionary)Get(contact,"surface");
            for(int cell=8;cell>=0;cell--)
            {
                int glass=0,lee=0,blocked=0,miss=0;
                float incidence=0;
                for(int j=0;j<25;j++)
                {
                    var uv=new Vector3((5*(cell%3)+j%5+.5f)/15,(5*(cell/3)+j/5+.5f)/15,0);
                    var ray=eye.ViewportPointToRay(uv);
                    if(!contact.Trace(ray.GetPoint(8),ray.origin,out var hit) ||
                        hit.point.z<=3 || surfaces[hit.colliderEntityId].ToString()!="Glass") continue;
                    glass++;
                    float facing=-Vector3.Dot(hit.normal,rain);
                    if(facing<=0) { lee++; continue; }
                    var offset=hit.point-new Vector3(0,1.7f,3.8f);
                    if(Mathf.Abs(Vector3.Dot(offset,shelter.Across))>2.3f ||
                       Mathf.Abs(Vector3.Dot(offset,shelter.Along))>2.3f) { miss++; continue; }
                    if(contact.Trace(hit.point-rain*20,hit.point-rain*.002f,out _)) { blocked++; continue; }
                    incidence+=facing;
                }
                Debug.Log($"LOOK pane col {cell%3} row {cell/3} live {live[cell]} kept {kept[cell]} glass {glass}/25 lee {lee} outside bow {miss} blocked {blocked} mean exposure {incidence/Mathf.Max(1,glass):F3}");
            }
        }
    }
}
