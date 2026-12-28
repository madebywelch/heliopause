using System;

namespace Heliopause
{
    // What the parts of a model are to its hull. Damage, ice, heat, rain and the
    // survey all ask the same questions of every ship.
    internal class HullSkin
    {
        internal static readonly HullSkin Cutter=new(), Hauler=new HaulerSkin();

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
        internal virtual bool Outer(KestrelModel.Part part) => part.Path is "Kestrel/Upper aeroshell" or "Kestrel/Lower monocoque";
        internal virtual bool Engine(KestrelModel.Part part) => part.Path=="Kestrel/Drives/Engine cowls";
        internal virtual bool Glass(KestrelModel.Part part) => part.Path=="Kestrel/Observation glazing";
        // Wall and ceiling linings of the rooms that spring loose in a wreck.
        internal virtual bool Lining(KestrelModel.Part part) => (Is(part,"Kestrel/Interior") || Is(part,"Kestrel/Engineering")) &&
            !part.Name.StartsWith("Kestrel moving",StringComparison.Ordinal) && part.Bounds.max.y>1.2f;

        // What is fixed to the rooms and bends with their walls. Moving things and
        // the small bodies that a rig gathers keep their shape.
        internal virtual bool Indoors(KestrelModel.Part part) => (Is(part,"Kestrel/Interior") || Is(part,"Kestrel/Engineering") || part.Path=="Kestrel/Pressure deck") &&
            part.Parent=="" && !Clear(part) && !part.Name.StartsWith("Kestrel moving",StringComparison.Ordinal) &&
            !part.Name.Contains("suspension chair",StringComparison.Ordinal) && !part.Name.Contains("| Throttle",StringComparison.Ordinal) &&
            !part.Name.Contains("| Stick",StringComparison.Ordinal) && !part.Name.Contains("Control bearings",StringComparison.Ordinal);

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

        internal static bool Inside(KestrelModel.Part part) => part.Path.Contains(" inside",StringComparison.Ordinal) ||
            part.Path.StartsWith("Dray/Lamps ",StringComparison.Ordinal) || part.Path.StartsWith("Dray/Blind ",StringComparison.Ordinal) ||
            part.Path is "Dray/Steps" or "Dray/Screens" or "Dray/Inside";
    }
}
