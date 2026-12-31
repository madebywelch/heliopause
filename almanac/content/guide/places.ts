// Named places shipped in 0032. Runtime/PlaceMap.cs (SurfacePinLimit, Travel, Insertion),
// Transfer.cs, OrbitDisplay.cs (FindStops), LeftBehind.cs and TrikeDash.cs (OnDash, ReturnPoint).
export default {
  name: "Places",
  since: "0032",
  changed: "0390",
  keywords: [
    "waypoint",
    "map marker",
    "bookmark",
    "navigation",
    "lost",
    "pin",
    "job markers",
    "star map",
  ],
  related: ["first-flight", "ores", "system", "dray", "freight", "home", "battery", "satellite"],
  summary: "Places are landmarks you can follow on foot, at the helm or on a trike.",
  action: "Press K where you stand, then open the map with M to name the spot.",
  facts: [
    ["Saved places", "24", "per planet or moon"],
    // Runtime/Satellite.cs (Advance, Receive).
    ["Minimum time between reports per satellite above the home’s horizon", "60", "s"],
  ],
  hero: {
    src: "/place-helm.webp",
    alt: "A marker in the windscreen points to Home, by the big mast, 19 m ahead.",
  },
  sections: [
    {
      // Runtime/PlaceMap.cs (OfferCourse, Travel, Places), Transfer.cs (CanHop, HopCourse).
      heading: "Warp to the far side of the same planet or moon",
      body: "Climb into orbit above the atmosphere. At the helm, press M and right-click a distant saved place in the list. Choose Set course, close the map and press J. You come out in orbit with the marker ahead, even on the night side. If the place is too close for warp, choose Guide me here and follow the marker.",
      picture: {
        src: "/left-map.webp",
        alt: "The list of places on Vesper includes a storm recorder and a trike.",
      },
    },
    {
      // Runtime/PlaceMap.cs (FindOre, oreMethod).
      heading: "Find ore",
      body: "Open the map with M. Under Places, choose Find ore. Scan tells you how to identify bare rock. Dig shows how to take a sample. The last tab covers the helm scanner or the well on a drilling ship.",
      picture: {
        src: "/ores-field.webp",
        alt: "Green copper rocks break through the rust-coloured ground on Vesper.",
      },
    },
    {
      // Runtime/CrewSatellites.cs (Joined, Walk, Tick), FreightPin.cs (nearby), Orbit.cs (Apsides), StarMap.cs (DrawSatelliteCard), Satellite.cs (Readout).
      // Tools/Tests/Look/RelayViews.cs (orbit-before and orbit-after).
      heading: "Track a satellite with friends",
      keywords: ["satellites", "orbit", "join late", "Silent for", "nearby relays"],
      body: "Press M and select the planet or moon the satellites orbit. Follow the dotted paths to their numbered cards. Low and High show the lowest and highest altitudes in kilometres. Compare the cards pictured before and after a bump. The satellite is still at 145 km, but its orbit now takes it higher. “Escape” replaces High when the path leads away for good. “Silent for” replaces the charge when the radio runs out of power. Within 10 km, look for the satellite’s marker in your view.",
      picture: {
        src: "/0367-orbit.webp",
        alt: "Satellite 1 before and after a bump. Low drops from 144.9 to 144.8 km. High rises from 145.0 to 146.6 km.",
      },
    },
    {
      // Runtime/PlaceMap.cs (DrawHomePacket), Satellite.cs (Advance, Receive), HomeNight.cs and HomePower.cs.
      heading: "Read your home’s overnight lows",
      keywords: ["last satellite pass", "battery low", "heating off", "partial night"],
      body: "Point to a linked home in Places. Everyone in the crew sees the same Last pass and overnight lows, even friends who join late. Last pass shows the newest report from any linked satellite, with its age, stored energy in kWh and the temperature in the largest room (Hall). Low and Hall low give the overnight minimums. A full night takes priority over a newer Partial night. Heating off means the hall went without heat at some point. Ship fed means the ship supplied power.",
      picture: {
        src: "/0339-pass.webp",
        alt: "North Ridge had 6.4 kWh left at the pass. Overnight, charge fell to 0.3 kWh and the hall reached 36 °F.",
      },
    },
    {
      heading: "Find your way back",
      body: "Click a place on the globe or in the list. A name and distance appear in your view. The map also lists cases and vehicles you left behind. Cargo jobs no longer add markers or take over your course.",
      picture: {
        src: "/left-map.webp",
        alt: "The map of Vesper lists a storm recorder and a trike.",
      },
    },
    {
      // Runtime/StarMap.cs (Set waypoint), Avionics.cs, KeyMap.cs and HelmPointer.cs.
      heading: "From orbit to the ramp",
      keywords: ["polar landing", "another planet", "travel between planets", "warp"],
      body: "To reach another planet, climb clear of the atmosphere. At the helm, press M to open the map, choose the planet and click Set waypoint. “Waypoint set” confirms your choice. Close the map and press J to align and warp. When Navigation reads IN WARP, press J again to stop early or let the ship finish the crossing. For a place on another planet or moon, choose Set course. You arrive in orbit with the marker straight ahead, even at night or near either pole. Navigation lists it first with a bearing and distance. On the trike, use Tab to show NAV. Press N to switch between your place and the ship’s ramp.",
      picture: {
        src: "/dray-deck.webp",
        alt: "A trike and a Drover parked under the crane rail in Dray’s hold.",
      },
    },
  ],
};
