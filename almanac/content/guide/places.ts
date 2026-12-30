// Named places shipped in 0032. Runtime/PlaceMap.cs (SurfacePinLimit, Travel, Insertion),
// Transfer.cs, OrbitDisplay.cs (FindStops), LeftBehind.cs and TrikeDash.cs (OnDash, ReturnPoint).
export default {
  name: "Places",
  since: "0032",
  changed: "0338",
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
  related: ["first-flight", "system", "dray", "freight"],
  summary: "Places are landmarks you can follow on foot, at the helm or on a trike.",
  action: "Press K where you stand, then open the map with M to name the spot.",
  facts: [["Saved places", "24", "per world"]],
  hero: {
    src: "/place-helm.webp",
    alt: "A marker in the windscreen points to Home, by the big mast, 19 m ahead.",
  },
  sections: [
    {
      // Runtime/CrewSatellites.cs (Joined), FreightPin.cs (nearby), StarMap.cs (DrawSatellite), Satellite.cs (Readout).
      heading: "Track a satellite with friends",
      keywords: ["satellites", "orbit", "join late", "Silent for"],
      body: "If a satellite is in orbit, everyone in the crew sees it, even friends who join late. Press M and select the world a satellite orbits. Follow the dotted line to its number, altitude and battery charge. “Silent for” tells you how long the radio has been out of power. Within 10 km, look for the satellite’s marker in your view.",
      picture: {
        src: "/0338-satellite.webp",
        alt: "A dotted gold orbit circles Vesper. Satellite 1 shows full charge at 145 km.",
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
      // Runtime/StarMap.cs (Set waypoint), KeyMap.cs and HelmPointer.cs.
      heading: "From orbit to the ramp",
      keywords: ["another planet", "travel between worlds", "warp"],
      body: "To reach another planet, climb clear of the atmosphere. At the helm, press M to open the map, choose the planet and click Set waypoint. Close the map and press J to align and warp. For a place on another world, choose Set course. You arrive in orbit with the place ahead, even at night. Navigation lists it first with a bearing and distance. On the trike, use Tab to show NAV. Press N to switch between your place and the ship’s ramp.",
      picture: {
        src: "/dray-deck.webp",
        alt: "A trike and a Drover parked under the crane rail in Dray’s hold.",
      },
    },
  ],
};
