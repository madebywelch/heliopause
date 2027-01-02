using System;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    public sealed partial class FloraField
    {
        // Sample the same loaded stand as the scanner. The nearest root
        // remains identifiable between bites, even as the shoots shorten.
        public bool SamplePlant(double east,double north,float radius,out FloraEcology ecology,out float remaining)
        {
            ecology=default;
            remaining=0;
            if(!Foraging || !(radius>0) || !float.IsFinite(radius) ||
                !double.IsFinite(east) || !double.IsFinite(north)) return false;
            double best=radius*(double)radius;
            foreach(var layer in layers)
            foreach(var patch in layer.patches)
            {
                if(patch.count==0) continue;
                double x=east-patch.x*(double)layer.side,z=north-patch.z*(double)layer.side;
                if(x< -radius || x>layer.side+radius || z< -radius || z>layer.side+radius) continue;
                var plants=patch.plants;
                for(int i=0;i<patch.count;i++)
                {
                    ref var plant=ref plants[i];
                    double dx=x-plant.root.x,dz=z-plant.root.z;
                    double distance=dx*dx+dz*dz;
                    if(distance>best) continue;
                    best=distance;
                    ecology=plant.ecology;
                    remaining=plant.remaining;
                }
            }
            return remaining>0;
        }

        void Resize(ref Specimen plant,int species)
        {
            // A clipped tuft retains its crown and roots. Change the scan
            // surface and instance together, anchored at the original soil.
            // Lowmanes take the berries, never the solid cushion underfoot.
            float crown=plant.bloom || plant.redArch || plant.ecology.Role is FloraRole.Cushion or FloraRole.PeatFormer?1:.23f+.77f*plant.remaining;
            float growth=plant.shrub!=0?ShrubScale(plant.ecology):plant.bloom?1:plant.ecology.Scale;
            plant.scale=plant.adultScale*growth*crown*(1-plant.harm.lost);
            if(world==2 && species==0) plant.scale=Mathf.Max(Wickwood.Minimum,plant.scale);
            if(plant.ecology.Role==FloraRole.Cushion)
                plant.scale=Mathf.Clamp(plant.scale,.15f,plant.adultScale);
            Seat(ref plant,species);
            if(plant.solid!=0) Solid(in plant).transform.localScale=Vector3.one*plant.scale;
        }

        Patch Stand(int species,double x,double z)
        {
            var layer=layers[species];
            int col=(int)Math.Floor(x/layer.side),row=(int)Math.Floor(z/layer.side);
            var patch=layer.At(col,row);
            return patch.x==col && patch.z==row && patch.count>0 ? patch : null;
        }

        // Only visit tree cells within reach of this patch, including across
        // seams. Rebuild the original root even if its log slid downhill.
        readonly System.Collections.Generic.List<(float x,float z,float change)> gaps=new();
        const float GapRadius=7;
        void TreeGaps(Patch patch,int side,int species,double now)
        {
            gaps.Clear();
            if(world!=0 || species is <1 or >3 || fallen.Count==0) return;
            // Turf fills the opening in a juvenile growth interval. The
            // shade community returns over a full understory generation.
            float recovery=species switch { 3=>120, 2=>720, _=>2400 };
            double x=patch.x*(double)side,z=patch.z*(double)side;
            int rows=layers[0].rows;
            double spacing=TreeSide/(double)rows;
            for(int j=(int)Math.Floor((z-GapRadius)/spacing);j<=(z+side+GapRadius)/spacing;j++)
            for(int i=(int)Math.Floor((x-GapRadius)/spacing);i<=(x+side+GapRadius)/spacing;i++)
            {
                if(!fallen.TryGetValue((world,seed,i,j),out var log) || log.FellAt==0) continue;
                float age=(float)(now-log.FellAt);
                if(age<0 || age>=recovery) continue;
                int col=(int)Math.Floor(i/(double)rows),row=(int)Math.Floor(j/(double)rows);
                int site=i-col*rows+(j-row*rows)*rows;
                RootOffset(world,0,col,row,site,rows,(float)spacing,out _,out float u,out float v);
                float change=.60f*(1-Mathf.SmoothStep(0,1,age/recovery));
                gaps.Add(((float)(col*(double)TreeSide-x)+u,(float)(row*(double)TreeSide-z)+v,change));
            }
        }

        float Spread(Vector3 root)
        {
            float strongest=0;
            foreach(var gap in gaps)
            {
                float dx=root.x-gap.x,dz=root.z-gap.z;
                float weight=1-(dx*dx+dz*dz)/(GapRadius*GapRadius);
                if(weight<=0) continue;
                float change=gap.change*Mathf.SmoothStep(0,1,weight);
                strongest=Mathf.Max(strongest,change);
            }
            return 1-strongest;
        }

        // Average sky transmission under Tidewillow boughs. Rebuild from the
        // standing trees each growth tick so cuts and streamed patches need no cache.
        void CrownLight(Patch patch,Span<float> transmission,Span<bool> margins=default) =>
            CrownLight(patch.x*(double)patch.layer.side,patch.z*(double)patch.layer.side,
                patch.layer.side,patch.plants,transmission,margins);

        void CrownLight(double x,double z,int side,Span<Specimen> plants,Span<float> transmission,Span<bool> margins=default)
        {
            transmission.Fill(1);
            // Allow for the longest bough at full scale on either side of a seam.
            int margin=MaxCrownReach;
            int west=(int)Math.Floor((x-margin)/TreeSide),east=(int)Math.Floor((x+side+margin)/TreeSide);
            int south=(int)Math.Floor((z-margin)/TreeSide),north=(int)Math.Floor((z+side+margin)/TreeSide);
            var trees=layers[0];
            for(int j=south;j<=north;j++)
            for(int i=west;i<=east;i++)
            {
                var stand=trees.At(i,j);
                if(stand.x!=i || stand.z!=j || stand.count==0) continue;
                var stems=stand.plants;
                for(int k=0;k<stand.count;k++)
                {
                    ref readonly var tree=ref stems[k];
                    ref readonly var line=ref lines[tree.line];
                    float radius=(line.TreeKind==0 ? (line.Variant==1?2.28f:line.Tree.Crown)*line.Spread*1.25f
                        : line.Tree.Crown)*tree.CrownScale;
                    float cx=(float)(i*(double)TreeSide-x)+tree.root.x;
                    float cz=(float)(j*(double)TreeSide-z)+tree.root.z;
                    if(radius<=0 || cx< -radius || cx>side+radius || cz< -radius || cz>side+radius ||
                        Fallen(stand,trees,tree.site)) continue;
                    float inverse=1/(radius*radius);
                    bool host=!margins.IsEmpty && line.Tree.Name is "Sunroof" or "Bowfall";
                    for(int n=0;n<transmission.Length;n++)
                    {
                        float dx=plants[n].root.x-cx,dz=plants[n].root.z-cz;
                        float edge=(dx*dx+dz*dz)*inverse;
                        if(host && edge is >.55f and <1) margins[n]=true;
                        if(edge<1) transmission[n]*=1-line.Tree.Shade*(1-edge);
                    }
                }
            }
        }

        static float FanThaw(double east,double north,in Specimen plant,double epoch,out float pocket,out float air)
        {
            var point=OceanWorld.Point(east/OceanWorld.Radius,north/OceanWorld.Radius);
            air=WorldClimate.Celsius(2,east/OceanWorld.Radius,north/OceanWorld.Radius,
                plant.ground,plant.ground,epoch);
            // Low noise marks the cold end of the run. The measured row spans
            // 0.12 C in closure thresholds, so a 0.05 C fold leaves both poses visible.
            pocket=1-Mathf.InverseLerp(.30f,.85f,OceanWorld.Noise(point*.19f));
            float close=1.45f*pocket+.06f*(255-(plant.lineageSite&255))/255;
            return Mathf.InverseLerp(close,close+.05f,air);
        }

#if UNITY_EDITOR
        // After a clock jump patches grow a few a frame, many of them while the
        // snow maps are still on their way. Growth is next due seconds later, on
        // a clock that a still holds, so they would stay buried as deep as they
        // first read. Call this once the maps have settled. Twice, because the
        // stands shade and feed each other.
        internal void RegrowAtOnce()
        {
            for(int pass=0;pass<2;pass++)
            for(int species=0;species<layers.Length;species++)
            foreach(var patch in layers[species].patches)
            {
                if(patch.x==int.MinValue || patch.count==0) continue;
                if(species==1 && world==0 && KeepnutPair.Arrived && !PocketbillFood.Ready(patch.x,patch.z)) continue;
                Nourish(patch,species);
                if(species==0) Record(patch,true);
            }
        }
#endif

        // Soil, moisture and litter stay shared across the stand.
        void Nourish(Patch patch,int species,bool recruit=false)
        {
            var layer=layers[species];
            double x=(patch.x+.5)*layer.side,z=(patch.z+.5)*layer.side;
            var canopy=species==0?null:Stand(0,x,z);
            var ferns=species==1?null:Stand(1,x,z);
            var bed=species==2?null:Stand(2,x,z);
            var grass=species==3?null:Stand(3,x,z);
            var fungi=species==4?null:Stand(4,x,z);
            float leafFall=(canopy?.litter??0)+(ferns?.litter??0)+(bed?.litter??0)+(grass?.litter??0);
            float compost=leafFall*(species==4 ? 1 : .46f+.54f*(fungi?.cover??0));
            float rain=game.weather.LocalAir.Rain;
            float keep=.14f*(bed?.cover??0)+.05f*(ferns?.cover??0);
            var sun=game.Sun;
            // What grows here is made for the light of its own world.
            bool local=world==0 && species is >=1 and <=3;
            Span<float> transmission=stackalloc float[local?patch.count:0];
            // Choose once at recruitment. A passing shadow or a felled tree
            // changes subsequent growth without replacing a standing plant.
            Span<bool> margins=stackalloc bool[recruit && local && species==2 ? patch.count : 0];
            margins.Clear();
            if(local) CrownLight(patch,transmission,margins);
            float light=Mathf.Clamp01(sun.Irradiance/WorldClimate.MeanLight(world)*sun.Visibility)*(1-.60f*rain)*
                (local?1:1-.52f*(canopy?.cover??0))*(1-.20f*(ferns?.cover??0));
            double now=game.EcologyTime;
            TreeGaps(patch,layer.side,species,now);
            float cover=0,litter=0;
            bool marked=species!=0 && tread.Any(world,seed,patch.x*(double)layer.side,patch.z*(double)layer.side,layer.side);
            patch.trodden=patch.cut=false;
            var plants=patch.plants;
            bool lichen=world==2 && species==2, cushion=world==2 && species==1;
            Stovecushion.Day stove=default;
            float baseHeight=0,temperature=0,cap=0,opening=0;
            Vector3 beam=default;
            float foliage=0;
            if(patch.flowers)
            {
                patch.paintFlowers=true;
                var day=FlowerDay(patch.x,patch.z,now);
                foliage=Knotbloom.Leaves(day.Low);
                opening=day.Mean>3 ? Knotbloom.Open(day,now) : 0;
            }
            if(world==2 && patch.count>0)
            {
                baseHeight=plants[0].ground;
                double radius=OceanWorld.RadiusOf(world);
                // Centre the air reading in the same three hours as the rock's heat.
                double epoch=BinarySystem.Time;
                if(cushion)
                {
                    stove=new(x,z,baseHeight,game.weather.LocalAir.Seconds,epoch,patch.dawn);
                    float depth=game.weather.Snow.On(x,z,baseHeight,Vector3.up).depth;
                    cap=SnowReading.Rise(.24f,.83f,depth);
                }
                else temperature=WorldClimate.Celsius(world,x/radius,z/radius,baseHeight,baseHeight,lichen?epoch-5400:epoch);
                if(lichen)
                    beam=Raintripe.Warmth(x/radius,z/radius,baseHeight,game.weather.LocalAir.Seconds,epoch);
                else if(species==0)
                    opening=patch.wick.Open(x/radius,z/radius,baseHeight,game.weather.LocalAir.Seconds,epoch);
            }
            for(int i=0;i<patch.count;i++)
            {
                ref var plant=ref plants[i];
                if(species==0 && world==0 && lines[plant.line].Tree.Swept)
                    plant.rotation=FloraGeometry.TreeKind.Downwind;
                float water=Mathf.Clamp01(plant.water*(.84f+keep)+rain*.29f);
                float nutrients=Mathf.Clamp01(plant.humus+compost);
                float exposure=light*Mathf.Max(0,Vector3.Dot(sun.Direction,plant.rotation*Vector3.up));
                if(local) exposure*=transmission[i];
                if(!margins.IsEmpty && margins[i] && transmission[i]>.65f && !plant.shy && !plant.bank &&
                    Hash01(plant.lineageSite^0xab7325u)<.22f)
                {
                    plant.redArch=true;
                    plant.adultScale=.82f+.38f*Hash01(plant.lineageSite^0x234b17u);
                    approaching[ArchModel]=true;
                }
                FloraEcology Live(in Specimen shoot,double when) => species==4
                    ? FloraEcology.Fungus(world,shoot.lineageSite,exposure,water,nutrients,when)
                    : FloraEcology.At(in lines[shoot.line],shoot.lineageSite,exposure,water,nutrients,when,
                        gaps.Count==0 ? 1 : Spread(shoot.root),species==0 && layers[0].rows!=TreeRows);
                if(lichen)
                {
                    exposure=Mathf.Max(0,Vector3.Dot(beam,plant.rotation*Vector3.up));
                    const float lapse=ThermalZone.Lapse*(WorldClimate.Warmest-WorldClimate.Coldest);
                    float surface=temperature-lapse*(plant.ground-baseHeight)+5*exposure;
                    ref var supply=ref (plant.meltOnly ? ref patch.melt : ref patch.rain);
                    float hydration=supply.Sample(x,z,game.weather.LocalAir.Seconds,BinarySystem.Time,plant.meltOnly);
                    plant.thaw=Raintripe.Open(hydration,surface);
                    water=plant.thaw;
                    nutrients=plant.humus;
                }
                else if(world==2 && species==0)
                {
                    const float lapse=ThermalZone.Lapse*(WorldClimate.Warmest-WorldClimate.Coldest);
                    plant.frozen=temperature-lapse*(plant.ground-baseHeight)<=-.4f;
                    plant.thaw=opening;
                    plant.plumes=Plumes(patch,plant.site);
                }
                else if(cushion)
                {
                    const float lapse=ThermalZone.Lapse*(WorldClimate.Warmest-WorldClimate.Coldest);
                    plant.thaw=stove.Air-lapse*(plant.ground-baseHeight);
                    plant.warmth=stove.Heat;
                    plant.snow=cap;
                }
                else if(world==2)
                {
                    if(species==3 && lines[plant.line].Thawfold)
                    {
                        double east=x-.5*layer.side+plant.root.x,north=z-.5*layer.side+plant.root.z;
                        plant.thaw=FanThaw(east,north,in plant,BinarySystem.Time,out _,out _);
                    }
                    else plant.thaw=Mathf.InverseLerp(-1.5f,1.5f,temperature-.16f*(plant.ground-baseHeight)+.5f*exposure);
                    if(species==3) plant.snow=SnowField.Powder*game.weather.Snow.On(x-.5*layer.side+plant.root.x,
                        z-.5*layer.side+plant.root.z,plant.ground,plant.rotation*Vector3.up).depth;
                }
                double clock=now;
                if(plant.transplanted && plant.shrub!=0 &&
                    shrubBeds.TryGetValue((patch.x,patch.z,plant.site+CrewPlants.Change.ShrubTag),out var source))
                {
                    var shrub=sedges[source];
                    clock=shrub.ShrubClock(now);
                    float wilt=shrub.Wilt(now);
                    plant.adultScale=shrub.size*(1-.48f*wilt);
                    if(wilt>0) plant.rotation=Quaternion.AngleAxis(68*wilt,Vector3.forward);
                }
                plant.ecology=Live(in plant,clock);
                if(plant.bloom)
                {
                    plant.warmth=foliage;
                    plant.thaw=opening;
                    // Stagger the heads. The first reaches seed at .55 in Knot.
                    // The rare ivory spiral stands in full flower, no petal spent.
                    plant.fruit=plant.flowerForm==Knotbloom.Ivory ? .36f : .32f+.22f*Hash01(plant.lineageSite^0x734b35u);
                }
                else if(plant.shrub!=0)
                {
                    double year=LifeClock.Year(0,LifeClock.Now);
                    if(!plant.transplanted) plant.ecology=new FloraEcology(plant.ecology,NutAge((patch.x,patch.z,plant.site),(int)Math.Floor(year)));
                    plant.fruit=(float)(year-Math.Floor(year));
                    // Use the flower channel for nuts. A picked shrub keeps its crown.
                    plant.warmth=plant.ecology.Stage==FloraStage.Mature ?
                        CropLeft(patch.x,patch.z,plant.site,(int)Math.Floor(year)) : 0;
                }
                if(plant.transplanted && plant.shrub==0 && sedgeBeds.TryGetValue((patch.x,patch.z,plant.site),out var donor))
                {
                    var plug=sedges[donor];
                    plant.remaining=plug.Blades(now,visible:true);
                    // Planted sedge has no fruit. Carry chlorosis in that slot.
                    if(!plug.bloom) plant.fruit=plug.deficit/(float)PaleAt;
                    float wilt=plug.Wilt(now);
                    float tillers=plug.composted?.18f*Mathf.InverseLerp(Stubble,.9f,plant.remaining):0;
                    plant.adultScale=plug.size*(1+tillers-.48f*wilt);
                    if(wilt>0) plant.rotation=Quaternion.AngleAxis(68*wilt,Vector3.forward);
                }
                if(cushion) plant.fruit=plant.ecology.Stage is FloraStage.Sprout or FloraStage.Juvenile ?
                    8 : stove.Fruit(plant.lineageSite);
                plant.harm=default;
                if(marked && !plant.shy && !cushion)
                {
                    Injure(ref plant,patch,layer.side,species,now);
                    patch.trodden|=plant.harm.Any;
                    // A dead shoot keeps the age at which it was run over.
                    if(plant.harm.Dead) plant.ecology=Live(in plant,plant.harm.struck/(double)FloraTread.Ticks);
                }
                if(species==0 && fallen.Count!=0 && fallen.TryGetValue((world,seed,
                    patch.x*layer.rows+plant.site%layer.rows,patch.z*layer.rows+plant.site/layer.rows),out var log))
                {
                    patch.cut=true;
                    if(world==0 && log.FellAt>0) plant.ecology=Live(in plant,log.FellAt);
                    plant.scale=log.Scale;
                    plant.root.y=plant.ground-Burial(species)*plant.scale;
                    litter+=plant.scale*plant.scale*2;
                    continue;
                }
                Resize(ref plant,species);
                cover+=plant.CrownScale*plant.CrownScale;
                // Fixed nitrogen reaches the surrounding moss even before
                // the slow-growing colony sheds its first lobes.
                if(lichen) litter+=.6f*plant.thaw*exposure*plant.remaining;
                litter+=plant.ecology.Litter*plant.remaining+.12f*(1-plant.remaining);
            }
            float density=1f/(layer.rows*layer.rows);
            patch.cover=Mathf.Clamp01(cover*density*(species==4?5:1.7f));
            patch.litter=Mathf.Clamp01(litter*density);
            // Advance against the shared system clock. Unloading never
            // resets plant age or synchronises growth across a whole world.
            patch.nextGrowth=now+2+2*(patch.plants[0].lineageSite&1023)/1023d;
        }
    }
}
