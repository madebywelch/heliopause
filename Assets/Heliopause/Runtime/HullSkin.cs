using System;

namespace Heliopause
{
    // What the parts of a model are to its hull. Damage, ice, heat, rain and the
    // survey all ask the same questions of every ship.
    internal class HullSkin
    {
        internal static readonly HullSkin Cutter=new(), Hauler=new HaulerSkin(), Driller=new DrillerSkin(), Builder=new BuilderSkin(), Van=new VanSkin();

        static bool Is(KestrelModel.Part part,string path) => part.Path.StartsWith(path,StringComparison.Ordinal);

        // Fixed parts outside, which bend with the hull.
        internal virtual bool Fixed(KestrelModel.Part part) =>
            part.Path is "Kestrel/Upper aeroshell" or "Kestrel/Lower monocoque" or "Kestrel/Drives/Engine cowls";
        // Painted sheet that a contact finds, dents and scratches.
        internal virtual bool Plate(KestrelModel.Part part) => KestrelLiner.Plating(part) && part.Path!="Kestrel/Drives/Engine cowls";
        // Sheet over a room. A hole in it lets the air out.
        internal virtual bool Shell(KestrelModel.Part part) => KestrelLiner.Plating(part) &&
            (part.Name.StartsWith("Lower shell",StringComparison.Ordinal) || part.Name.StartsWith("Crown fairing",StringComparison.Ordinal) ||
             part.Name.StartsWith("Topsides",StringComparison.Ordinal) || part.Name.StartsWith("Hatch crown",StringComparison.Ordinal) ||
             part.Name.StartsWith("Lift well / aperture",StringComparison.Ordinal));
        // Girders that hold until the blow wrecks what they carry.
        internal virtual bool Girder(KestrelModel.Part part) => false;
        // Paint that acid eats and that chars or ices over.
        internal virtual bool Weathers(KestrelModel.Part part) => KestrelLiner.Plating(part) ||
            part.Material is "Kestrel  /  Drive  /  Pearl ceramic" or "Kestrel  /  Drive  /  Smoked pearl";
        // The skin that the airstream heats, apart from the engines.
        internal virtual bool Outer(KestrelModel.Part part) =>
            part.Path is "Kestrel/Upper aeroshell" or "Kestrel/Lower monocoque" ||
            part.Parent is "Side door" or "Ladder lid" && KestrelLiner.Plating(part);
        internal virtual bool Engine(KestrelModel.Part part) => part.Path=="Kestrel/Drives/Engine cowls";
        internal virtual bool Glass(KestrelModel.Part part) => part.Path=="Kestrel/Observation glazing";
        // What hangs on a side door that a blow can tear. Its paint dents, the rest holds its
        // shape, and it slides as one.
        internal virtual bool Leaf(KestrelModel.Part part) => false;
        // Wall and ceiling linings of the rooms that spring loose in a wreck.
        internal virtual bool Lining(KestrelModel.Part part) => (Is(part,"Kestrel/Interior") || Is(part,"Kestrel/Engineering")) &&
            !part.Name.StartsWith("Kestrel moving",StringComparison.Ordinal) && part.Bounds.max.y>1.2f;

        // What is fixed to the rooms and bends with their walls. Moving things and
        // the small bodies that a rig gathers keep their shape.
        internal virtual bool Indoors(KestrelModel.Part part) => Sheltered(part.Path) &&
            part.Parent=="" && !Clear(part) && !part.Name.StartsWith("Kestrel moving",StringComparison.Ordinal) &&
            !part.Name.Contains("suspension chair",StringComparison.Ordinal) && !part.Name.Contains("| Throttle",StringComparison.Ordinal) &&
            !part.Name.Contains("| Stick",StringComparison.Ordinal) && !part.Name.Contains("Control bearings",StringComparison.Ordinal);
        // The room is known before the mesh receives its paint. Shared
        // hardware can have an outdoor finish on one side of the glass.
        internal virtual bool Sheltered(string path) => path.StartsWith("Kestrel/Interior",StringComparison.Ordinal) ||
            path.StartsWith("Kestrel/Engineering",StringComparison.Ordinal) || path=="Kestrel/Pressure deck";

        // For a hull with a plan: rooms and what stands in them, the room that the pilot
        // looks out of, and the shell round its windows.
        internal virtual bool Within(KestrelModel.Part part) => false;
        internal virtual bool Lookout(KestrelModel.Part part) => false;
        internal virtual bool Bow(KestrelModel.Part part) => false;

        // Whether a blow tears her as long as it dragged, in the metal and in the glass. The
        // other ships keep the small burst of a hard blow for now.
        internal virtual bool Rends => false;

        internal static bool Clear(KestrelModel.Part part) => part.Material=="K / silica laminate";
    }

    // The hauler wears plates only over its rooms and engines. Between them the
    // yellow frame lies open, and that is what carries the ship.
    sealed class HaulerSkin : HullSkin
    {
        static bool Armour(KestrelModel.Part part) => part.Material is "Dray armour  /  Gear  /  Enamel" or
            "Dray replaced armour  /  Gear  /  Enamel" or "Dray hold  /  Gear  /  Enamel" or "Dray hold ribs  /  Gear  /  Enamel";

        // Everything outside that no plan moves, except the glass and the spokes
        // of machines. The cab hangs on springs but takes blows like the rest.
        internal override bool Fixed(KestrelModel.Part part) => part.Parent is "" or "Cab" && !part.Gathered && !Clear(part) && !Inside(part) &&
            part.Path is not ("Dray/Gear" or "Dray/Lift" or "Dray/Springs" or "Dray/Chamber");
        internal override bool Plate(KestrelModel.Part part) => Armour(part) &&
            part.Path is "Dray/Hold skin" or "Dray/Nacelles" or "Dray/Cab" or "Dray/Hold roof" && part.Parent is "" or "Cab";
        internal override bool Shell(KestrelModel.Part part) => Armour(part) && part.Path is "Dray/Hold skin" or "Dray/Cab" or "Dray/Hold roof" && part.Parent is "" or "Cab";
        internal override bool Girder(KestrelModel.Part part) => part.Path is "Dray/Spine" or "Dray/Fore frame" or "Dray/Arms" or "Dray/Keel" or "Dray/Sill" or "Dray/Stern frame";
        internal override bool Weathers(KestrelModel.Part part) => Plate(part);
        internal override bool Outer(KestrelModel.Part part) => Plate(part) && part.Path!="Dray/Nacelles";
        internal override bool Engine(KestrelModel.Part part) => Plate(part) && part.Path=="Dray/Nacelles";
        internal override bool Glass(KestrelModel.Part part) => Clear(part) && part.Path=="Dray/Cab";
        // The rooms are modelled, but nothing in them comes loose yet.
        internal override bool Lining(KestrelModel.Part part) => false;

        internal override bool Indoors(KestrelModel.Part part) => Inside(part) && part.Parent is "" or "Cab" && !part.Gathered && !Clear(part);
        internal override bool Within(KestrelModel.Part part) => Inside(part);
        internal override bool Lookout(KestrelModel.Part part) => part.Path is "Dray/Cab inside" or "Dray/Cell inside";
        internal override bool Bow(KestrelModel.Part part) => part.Path=="Dray/Cab";

        internal static bool Inside(KestrelModel.Part part) => Hauler.Sheltered(part.Path);
        internal override bool Sheltered(string path) => path.Contains(" inside",StringComparison.Ordinal) ||
            path.StartsWith("Dray/Lamps ",StringComparison.Ordinal) || path.StartsWith("Dray/Blind ",StringComparison.Ordinal) ||
            path is "Dray/Steps" or "Dray/Screens" or "Dray/Inside" or "Dray/Stores drawer";
    }

    // The driller's rooms are groups of their own. All paint on her bow, waist and
    // stern is sheet, and only that of the bow lies over a room.
    sealed class DrillerSkin : HullSkin
    {
        static bool Outside(KestrelModel.Part part) => part.Parent=="" && part.Path is "Turnstone/Bow" or "Turnstone/Waist" or "Turnstone/Stern";

        internal override bool Fixed(KestrelModel.Part part) => Outside(part) && !Clear(part) &&
            !part.Material.StartsWith("Turnstone lamp",StringComparison.Ordinal) && part.Material is not (TurnstoneModel.Glass or TurnstoneModel.Liquid);
        internal override bool Plate(KestrelModel.Part part) => Outside(part) && part.Name=="main" &&
            part.Material is "Turnstone white  /  Gear  /  Enamel" or "Turnstone teal  /  Gear  /  Enamel" or "Turnstone frames  /  Gear  /  Enamel";
        internal override bool Shell(KestrelModel.Part part) => part.Path=="Turnstone/Bow" && Plate(part);
        internal override bool Weathers(KestrelModel.Part part) => Plate(part);
        internal override bool Outer(KestrelModel.Part part) => Plate(part);
        internal override bool Engine(KestrelModel.Part part) => false;
        internal override bool Glass(KestrelModel.Part part) => Clear(part) && Bow(part);
        internal override bool Lining(KestrelModel.Part part) => false;
        internal override bool Within(KestrelModel.Part part) => Sheltered(part.Path);
        internal override bool Sheltered(string path) => path is "Turnstone/Cab" or "Turnstone/Shop" or "Turnstone/Lock" or
            "Turnstone/Toilet" or "Turnstone/Shop door" or "Turnstone/Pool door" or "Turnstone/Toilet door" or "Turnstone/Stores drawer" or "Turnstone/Drill seat" or "Turnstone/Stick" or "Turnstone/Throttle";
        internal override bool Indoors(KestrelModel.Part part) => part.Parent=="" && !Clear(part) && part.Material is not (TurnstoneModel.Glass or TurnstoneModel.Liquid) &&
            part.Path is "Turnstone/Cab" or "Turnstone/Shop" or "Turnstone/Lock" or "Turnstone/Toilet" or "Turnstone/Well";
        internal override bool Lookout(KestrelModel.Part part) => part.Path=="Turnstone/Cab";
        internal override bool Bow(KestrelModel.Part part) => part.Path=="Turnstone/Bow";
    }

    // The cab and bunk share the bow. The rest of the spine carries the lifting
    // frame in the open. The four nacelles turn independently of the spine.
    sealed class BuilderSkin : HullSkin
    {
        static bool Outside(KestrelModel.Part part) => part.Parent=="" && part.Path is "Heron/Sheet" or "Heron/Bow" or "Heron/Waist" or "Heron/Stern";
        static bool Enamel(KestrelModel.Part part) => part.Name=="main" &&
            part.Material is "Heron hull  /  Gear  /  Enamel" or "Heron belly  /  Gear  /  Enamel" or "Heron frames  /  Gear  /  Enamel" or "Heron joints  /  Gear  /  Enamel";

        internal override bool Fixed(KestrelModel.Part part) => Outside(part) && !Clear(part) && !part.Material.StartsWith("Heron lamp",StringComparison.Ordinal);
        internal override bool Plate(KestrelModel.Part part) => Outside(part) && Enamel(part);
        internal override bool Shell(KestrelModel.Part part) => Bow(part) && Plate(part);
        internal override bool Girder(KestrelModel.Part part) => part.Path is "Heron/Waist" or "Heron/Stern";
        internal override bool Weathers(KestrelModel.Part part) => Outer(part) || Engine(part);
        internal override bool Outer(KestrelModel.Part part) => Plate(part) || part.Parent=="Door" && Enamel(part);
        internal override bool Engine(KestrelModel.Part part) => part.Parent.StartsWith("Engine ",StringComparison.Ordinal) && Enamel(part);
        internal override bool Glass(KestrelModel.Part part) => Clear(part) && Bow(part);
        internal override bool Lining(KestrelModel.Part part) => false;
        internal override bool Within(KestrelModel.Part part) => part.Name=="inside" || Sheltered(part.Path);
        internal override bool Sheltered(string path) => path is "Heron/Cab" or "Heron/Bunk" or "Heron/Lock" or "Heron/Store" or
            "Heron/Store door" or "Heron/Lock door" or "Heron/Pilot seat" or "Heron/Crane seat";
        internal override bool Indoors(KestrelModel.Part part) => part.Parent=="" && Within(part) && !Clear(part);
        internal override bool Lookout(KestrelModel.Part part) => part.Path is "Heron/Cab" or "Heron/Bunk";
        internal override bool Bow(KestrelModel.Part part) => part.Path=="Heron/Bow";
    }

    // One rounded shell over all rooms, with glass before the helm.
    sealed class VanSkin : HullSkin
    {
        static bool Outside(KestrelModel.Part part) => part.Parent=="" && part.Path is "Swift/Shell" or "Swift/Sheet" or "Swift/Belly" or "Swift/Bell";
        internal override bool Sheltered(string path) => path.EndsWith(" inside",StringComparison.Ordinal);
        internal override bool Rends => true;

        internal override bool Fixed(KestrelModel.Part part) => Outside(part) && !Clear(part) && !part.Material.StartsWith("Swift lamp",StringComparison.Ordinal);
        internal override bool Plate(KestrelModel.Part part) => part.Parent=="" && part.Path is "Swift/Shell" or "Swift/Sheet" && part.Material.EndsWith("Enamel",StringComparison.Ordinal);
        // Rails, doublers and plate edges lie on the shell and go where it goes.
        internal override bool Shell(KestrelModel.Part part) => Plate(part) && part.Path=="Swift/Shell";
        // Her side door lies in the same stream.
        internal override bool Weathers(KestrelModel.Part part) => Plate(part) || part.Parent=="Door" && part.Material.EndsWith("Gear  /  Enamel",StringComparison.Ordinal);
        internal override bool Outer(KestrelModel.Part part) => Weathers(part);
        internal override bool Engine(KestrelModel.Part part) => part.Path=="Swift/Engines" && part.Material.EndsWith("Enamel",StringComparison.Ordinal);
        internal override bool Glass(KestrelModel.Part part) => Clear(part) && part.Path=="Swift/Glass";
        internal override bool Leaf(KestrelModel.Part part) => part.Parent=="Door";
        internal override bool Lining(KestrelModel.Part part) => false;
        internal override bool Within(KestrelModel.Part part) => Sheltered(part.Path);
        internal override bool Indoors(KestrelModel.Part part) => Within(part) && part.Parent=="" && !Clear(part);
        internal override bool Lookout(KestrelModel.Part part) => part.Path=="Swift/Helm inside";
        internal override bool Bow(KestrelModel.Part part) => part.Path=="Swift/Glass";
    }
}
