// Named places shipped in 0032. Runtime/PlaceMap.cs (SurfacePinLimit, Travel, Insertion),
// Transfer.cs, OrbitDisplay.cs (FindStops), LeftBehind.cs and TrikeDash.cs (OnDash, ReturnPoint).
export default {
  name: "Places",
  since: "0032",
  changed: "0343",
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
  related: ["first-flight", "system", "dray", "freight", "home", "battery", "satellite"],
  summary: "Places are landmarks you can follow on foot, at the helm or on a trike.",
  action: "Press K where you stand, then open the map with M to name the spot.",
  facts: [
    ["Saved places", "24", "per world"],
    // Runtime/Satellite.cs (Advance, Receive).
    ["Minimum time between reports per satellite above the home’s horizon", "60", "s"],
  ],
  hero: {
    src: "/place-helm.webp",
    alt: "A marker in the windscreen points to Home, by the big mast, 19 m ahead.",
  },
  sections: [
    {
      // Runtime/CrewSatellites.cs (Joined, Walk, Tick), FreightPin.cs (nearby), StarMap.cs (DrawSatelliteCard), Satellite.cs (Readout).
      heading: "Track a satellite with friends",
      keywords: ["satellites", "orbit", "join late", "Silent for", "nearby relays"],
      body: "Press M and select the world the satellites orbit. Follow the dotted paths to their numbered cards. Even when two satellites pass close together, you can read each one’s altitude and battery charge separately. “Silent for” replaces the charge when the radio runs out of power. Within 10 km, look for the satellite’s marker in your view.",
      picture: {
        src: "/0343-pair.webp",
        alt: "Two cards at 145 km show Satellite 1 fully charged and Satellite 2 silent for 7 minutes and 14 seconds.",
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
