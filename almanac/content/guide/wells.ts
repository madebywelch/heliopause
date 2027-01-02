import { wells } from "../../lib/ground";
import { altKey } from "../../lib/platforms.mjs";
import { wellFact } from "../../lib/ships";
// Runtime/Pools.cs, Drilling.cs, WellPanel.cs and WellState.cs.
export default {
  name: "Wells",
  keywords: ["oil field", "brine deposit"],
  order: 11,
  since: "0119",
  changed: "0266",
  summary: "A well taps a buried bed of light oil on Vesper or lithium brine on Ochre.",
  action: "Use Turnstone’s WELL display to find a bed within reach and centre the drill over it.",
  related: ["turnstone", "drilling", "vesper"],
  hero: {
    src: "/turnstone.webp",
    alt: "A ram holds Turnstone’s orange mast upright behind the cab.",
  },
  facts: [
    ["Scan altitude limit", "3,000", "m"],
    ["Search radius", "3", "km"],
    wellFact("Depth limit", "Reach", "m"),
  ],
  sections: [
    {
      heading: "Search the low ground",
      body: `Oil gathers in Vesper’s basins, brine under Ochre’s low salt flats. ${wells ? `On new flights, look near the first seep for a second oil bed ${wells.prospect} m down. ` : ""}Fly low, hold ${altKey} at the helm and click WELL. If NO BED appears, keep flying low. TOO DEEP means the pipe cannot reach. Look for another bed.`,
      picture: {
        src: "/well-screen.webp",
        alt: "WELL shows a light oil bed 18 m deep, with the pump running and the feet locked.",
      },
    },
    {
      // Runtime/WellMotion.cs, WellState.cs, RigSound.cs and ShipAcoustics.cs.
      heading: "Line up the drill",
      body: "Read the sideways and forward distances from the drill. If the centre is left and aft, slide left and reverse. When ON TARGET appears, press L if the gear is up, then land. If the slope is too steep, move to flatter ground within the radius or level a pad. Once all four feet are down, select DRILL. Watch the mast rise behind the cab and listen for it to lock upright. When you select RECOVER, the mast hums as it lowers and clunks into place.",
      picture: {
        src: "/drill-room.webp",
        alt: "The drill passes through the floor of Turnstone’s drill room.",
      },
    },
  ],
  drawing: {
    src: "/bed.svg",
    alt: "Top view of the drill inside the circular target, offset from the centre by less than the radius.",
    caption:
      "The radius measures sideways from the centre of the bed. Depth measures down from the ground. You only need to be inside the circle.",
  },
};
