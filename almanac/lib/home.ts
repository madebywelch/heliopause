function photo(name: string, alt: string) {
  return { src: `/${name}.webp`, alt };
}
export const photos = {
  keel: photo(
    "home-dray-keel",
    "Dray’s orange frame stands on its landing legs above a long steel pad, with the keel visible below.",
  ),
  charger: photo(
    "home-robots-charging",
    "A tracked robot backed up to a white charging post. A green ring lights the base of its arm.",
  ),
  pad: photo("home-pad-landing", "A ship’s landing foot rests flat where four steel plates meet."),
  strip: photo(
    "home-strip-paved",
    "Two finished pads form a strip four plates wide and eight plates long.",
  ),
  weld: photo(
    "home-robots-weld",
    "A builder robot welds a seam between plates beside a stack of steel.",
  ),
  furnace: photo(
    "home-lived-furnace",
    "A coil glows around the open pot. The furnace screen reads “Making Steel” and five bars sit in the drawer below.",
  ),
  hearth: photo(
    "home-lived-hearth",
    "The furnace screen is dark. The prompt below it says to connect the shelter cable to your ship.",
  ),
  printer: photo(
    "large-printer",
    "A pilot stands beside a grey printer on the floor. Behind its glowing window a red suit pack takes shape.",
  ),
  suit: photo(
    "suit-print",
    "A glowing nozzle builds up a red deep cold suit behind the printer’s window. A progress bar shows on the display.",
  ),
  builder: photo(
    "builder",
    "A yellow tracked robot welds a door panel beside an unfinished steel frame.",
  ),
  house: photo(
    "power-home-dusk",
    "A home at dusk with two solar panels outside and one on the roof.",
  ),
  press: photo(
    "home-lived-press",
    "Two piles of building blocks beside a soil press in the grass.",
  ),
  room: photo("home-lived-room", "A lit room with a bunk, a table and two chairs beneath a shelf."),
  port: photo(
    "power-port-open",
    "Swift’s left socket with the cable connected. The prompt reads “Unplug the power cable”.",
  ),
  yard: photo("home-lived-wide", "A low home with a red door in a clearing on Vesper."),
  shelter: photo(
    "home-shelter",
    "A folding shelter with a round rain cap above the power socket to the right of the doors.",
  ),
  inside: photo("power-inside", "Air unit and batteries along the back wall."),
  panel: photo(
    "home-panel-tabs",
    "The battery gauge reads 75%. Sources lights up gold with an E prompt. Power shows 20.9 kW total demand and 20.0 kW supplied to the furnace. The Power cable row reads “No power post”.",
  ),
  board: photo("home-panel-tabs", "The home panel shows 75% charge and 20.9 kW total demand."),
  post: photo(
    "power-post",
    "An orange lever above the plug. The prompt reads “Take the power cable”.",
  ),
  solar: photo("power-solar-dusk", "A tilted solar panel in low light."),
  wind: photo("power-turbine", "A turbine on its narrow mast."),
  dock: photo("power-dock", "Two fuel cell sockets beside the batteries."),
  battery: photo(
    "power-night-battery",
    "Two batteries each show 37% and 4.4 kWh above the charge lights.",
  ),
};
// QuestText.cs (RecoverPort), HomeYard.cs (HighPort), HomeBoard.cs (HandlePost).
export const highPort = {
  heading: "If you see “Ship socket too high”",
  keywords: ["socket out of reach", "level Swift"],
  body: "Swift’s left socket points up, out of reach. If you’re carrying the plug, press E or Square at the shelter socket or power post to stow it.\nReturn to the helm. Start the engines with I or D-pad left if needed. Hold Space or R2 to lift clear. Press R once or choose D-pad down → More → Level the ship. Let Swift level out.\nFollow the landing cues back to flat ground within cable reach. Pick up the cable and plug it into Swift’s left side, opposite the steps.",
  picture: {
    src: "/drawing-0491-level.webp",
    alt: "Press R once and wait for the ground to settle below the horizon before landing again.",
  },
};

export const flow = {
  src: "/home.svg",
  alt: "Solar, wind and the ship feed one room. Air and lights draw power. The battery stores spare power and supplies the room when production falls.",
  caption: "Read power in kW and stored energy in kWh. A steady draw of 1 kW uses 1 kWh each hour.",
};
export const work = {
  src: "/work.svg",
  alt: "Power feeds the charger. The robot takes steel crates to the pad, one per plate.",
  caption:
    "A 6 × 6 m pad takes four rows of four plates. Leave the route between the charger, stock and pad clear.",
};
