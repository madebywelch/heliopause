// Named places shipped in 0032. Runtime/PlaceMap.cs (SurfacePinLimit, Travel, Insertion),
// KeyMap.cs, Hands.cs, Transfer.cs (DirectRange), FreightRoute.cs (LeadOn), OrbitDisplay.cs (FindStops), LeftBehind.cs and TrikeDash.cs (OnDash, ReturnPoint).
export default {
  name: "Places",
  since: "0032",
  changed: "0552",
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
    alt: "A marker in the windscreen points to “Home, by the big mast” 18 m ahead.",
  },
  sections: [
    {
      // PlaceMap.cs (ScrollPlaces), StarMap.cs (Back), SpotMap.cs (ChooseSpot).
      heading: "Find and follow a known place",
      keywords: [
        "wheel",
        "zoom",
        "triggers",
        "ore",
        "ground map",
        "pointer",
        "close map",
        "sunrise",
        "sunset",
      ],
      body: "Press M on the ground. Choose Places if the list is hidden. It shows marks you already know, including ore you’ve identified. Point at a long list to light its edge. Use the wheel or triggers to scroll. Move off the list to zoom. If all rows fit, you can zoom over the list too. Pick a saved place and choose Follow, or click bare ground for a temporary marker. Choose Name place on the card to keep it. Press M to close the map and follow the marker.",
      picture: {
        src: "/0394-ground.webp",
        alt: "Iron lies 90 m from You. The selected place has a Follow button.",
      },
    },
    {
      // StarMap.cs (Inspect, scale and daylight), SpotMap.cs (DrawSpot).
      heading: "Check daylight before landing",
      body: "Choose the world’s name to return to the globe or System to see the planets and moons around the star. Click one for its details. Double-click to zoom in. Drag to turn the globe and use the wheel to zoom. The shaded half shows where it’s night. Zoom in until the scale shows the distance across the map. Click a spot or select a marked place. Read how long until sunset by day or sunrise at night. On foot, choose Follow. At the helm in orbit, choose Set course for a distant spot.",
      picture: {
        src: "/0417-map.webp",
        alt: "Swift is above the sunlit side of Vesper. The map controls run along the bottom.",
      },
    },
    {
      // Runtime/PlaceMap.cs (OfferCourse, Travel, Places), Transfer.cs (CanHop, HopCourse).
      heading: "Warp to a mark on the same planet or moon",
      body: "Check the distance along the surface. Fly directly within 190 km on a planet or 64 km on a moon. For a longer trip, climb into orbit above the atmosphere. At the helm, press M and right-click a distant saved place in the list. Choose Set course, close the map and press J. You come out in orbit with the marker ahead, even on the night side. If the place is too close for warp, choose Guide me here and follow the marker.",
      picture: {
        src: "/0393-globe.webp",
        alt: "Swift and an iron marker sit close together on the globe of Vesper.",
      },
    },
    {
      // Runtime/OreDisplay.cs (SwitchScan, OreDisplay), ShipType.cs (OreRange), HandheldScanner.cs, HandsTools.cs.
      heading: "Find ore",
      body: "At Swift’s helm, check the right screen. If it reads Wildlife, press N to switch to Ore. Fly below 1,500 m and press Tab to scan. Follow the ore marker and land nearby. On foot, choose Scan on the multi-tool. Hold the right mouse button or L2 over exposed rock to check its grade. Press K to mark the spot for your next trip.",
      picture: {
        src: "/ores-field.webp",
        alt: "Green and blue patches mark a broken copper outcrop and loose stones on Vesper.",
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
      // Runtime/PlaceMarks.cs (DrawFollowed), FreightPin.cs (DrawPin, ConsiderMark).
      heading: "Find your way back",
      body: "Choose a place in the list and select Follow. If the marker falls behind your pinned quest, turn towards the arrow beside it. With the multi-tool out, look just above or beside its screen for the arrow back to Swift or Home. On foot, centre the marker in your view to read the name and distance. The map also lists cases and vehicles you left behind. Cargo jobs no longer add markers or take over your course.",
      picture: {
        src: "/0394-ground.webp",
        alt: "Swift and Home appear near You on the ground map, with the iron marker 90 m away.",
      },
    },
    {
      // Runtime/StarMap.cs (SetWaypoint, CanJump), Avionics.cs, KeyMap.cs and HelmPointer.cs.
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
