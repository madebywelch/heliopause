# Ecology checks

Run `python3 Tools/Tests/Ecology/verify.py` from the repository root on macOS with the Unity editor listed in `ProjectSettings/ProjectVersion.txt`. Set `UNITY_EDITOR` to override the executable or `UNITY_TIMEOUT` to change the default 600-second limit.

The runner reuses the flight verifier to snapshot saved assets, disable graphics and audio and start Play Mode in its own copy. The default cache is `Build/EcologyChecks`. Use `--cache PATH` to move it. The runner writes `ecology.json` and the Unity log there. A `superseded` result means input files changed during the run. Run again against the newer files.

The checks hold plant densities on every planet to the rules of `Habitat`, measure ground-cover geometry and compare visible submissions at level and downward viewing angles. These are workload counts. Frame rate still needs a rendered playtest.

The simulation starts on Vesper with landing seed `160`, chosen for a nearby wild herd. The runner logs the active count and herd distances even if all herds are outside the active range. Checks that need a live herd visit one or place their own animals. Plant lifecycle checks sample all four worlds. The hunt trials place known animals on local terrain for repeatable pursuits. An obstruction tests loss of sight, then a clear run follows the same quarry through capture and the hunter through feeding and rest. The tests check both mesh detail levels and shader compilation. They do not judge visual quality.

## Who lives where

Every `*Checks.cs` file here compiles beside `EcologyChecks.cs`. A static method marked `[EcologyCheck]` that takes an `Expedition` runs by itself, and may return an `IEnumerator`. Set `HELIOPAUSE_ECOLOGY=Placement,Walks` to run only those and skip the rest. `HELIOPAUSE_SOFT=1` notes a failure as `LIFE MISS` and goes on with the next check. The whole lane takes about ten minutes on a quiet machine, so raise `UNITY_TIMEOUT` to 2400.

- `SurfaceStream` checks ground under a walker and the parked ship, then streams wet and dry approaches at 900 m/s.
- `LandingFlora` checks roots, fungi, canopy removal and falling trunks. `TreePassage` uses a separate clearing to sweep Kestrel through a tree with and without a rock behind it.
- `Wildlife` follows live families through alarm, escape and recovery and checks scanner returns across four worlds. `AnimalStrike` compares a high pass with a direct hit and checks the detector and herd after streaming back.
- `LandingPasture` checks for at least three animals within 1.2 km at startup, including distant herds that still follow the script.
- `Communities` holds plant densities, `Vegetation` the ages and ground-cover meshes of plants, `Geometry` the animal meshes.
- `Placement` holds 100,000 sites and animals on each world to the rules of where a species may live. The rules are written a second time in the check, apart from the table in `LifeNiche.cs`. It takes a minute or two for each world.
- `Repeatable` surveys the same squares in two orders, in slices and across the date line.
- `Generations` follows 60 squares for 40 years: herd sizes, a mother for every calf, and the cost of a date a million years on.
- `Walks` follows herds through a year and down their seasonal paths.
- `Landings` asks what stands round first landings. `Pages` prints twenty minutes of the script beside a herd.
- `Memory` kills, saves, loads, ages and damages the ledger.
- `Handover` walks away from a live herd and back, and measures where every animal was drawn and where it began to act.
- `Following` compares acting animals with their script through a round. `Turnover` watches a birth, an end put off, a body found and a low pass over a distant herd.
- `Hemline` holds the Hemlings of one lake on Rime to a third of the growth of their felt, and to the water line through every tide. The look view `hemling-hem` films them at one step.
- `SurveyCost` times one place in the script and the slices of a survey.

## What they do

`LivesChecks.cs` puts animals of its own on a flat plain or beside a shore, with a stand-in for the script. The stage is closed meanwhile, so no wild herd walks in.

- `Movement`, `Gestures` and `Bodies` run every body through its gaits and acts and measure the largest step of any joint.
- `Approach` walks up to each species. `Lure`, `Rings`, `File` and `Hunts` cover the calf in the grass, the closed ring, the order at the water and the odds of a hunt. `HELIOPAUSE_HUNTS=1000` hunts longer than the default 300.
- `Sit` writes down twenty minutes at five waters on each world. `HELIOPAUSE_SIT=V` picks a world by its first letter.
- `Cost` prints the bill for one tick, part by part, with the bytes it allocates.

`ClimberChecks.cs` covers the Ledgehorn, its leaps and the towns of the Stonepip. `WingChecks.cs` covers the Galekite and the Ferndiver.

## Going out to look

`NatureChecks.cs` uses nothing but the real atlas, the real script and minds that act for themselves.

- `Everywhere` stands in nine kinds of country on each world at random hours and lists who is within 300 m. Nobody may be where it does not belong.
- `Waterhole` sits down where a real herd is about to drink, bask or feed, and writes down twenty minutes.
- `Wanderer` walks with a herd for a third of its year, or for all of it with `HELIOPAUSE_YEAR=1`. It prints how the time was spent at each kind of place and how far the herd fell behind its script. `HELIOPAUSE_TRACE=1` adds a line every thirty seconds.
- `Trespass` walks straight in on a pair of Ferndivers, a band of Ledgehorns and a den.
- `MarshPair` looks for a Riftstalker route past an occupied Thimbleback bank in daylight. It does nothing unless `HELIOPAUSE_MARSH=1.5` (minutes to search, `HELIOPAUSE_SHARD=2` for other squares) or `HELIOPAUSE_BANK=herd,east,north,start` (sit fifteen minutes at one known bank and log each hunt) is set. A good one is `719617728,518733.5,2811592.8,540`. The Look view `marsh-hunt` films the hunt there and writes `marsh-hunt.txt`.
- `ThawfoldFamily` in `LowmaneChecks.cs` looks for wild Lowmanes whose feeding ground holds a Thawfold channel, with hours when its fans are open by day. It does nothing unless `HELIOPAUSE_CHANNEL=1` (minutes to search, `HELIOPAUSE_SHARD=2` for other squares) is set. The look view `lowmane-channel` films family `1322541024` from `208920`, or another one with `HELIOPAUSE_CHANNEL=family,time`.
- `PlantedBite` in `PastureChecks.cs` moves a Ribbon Sedge beside ten wild Reedhart herds by day, 40 m down the wind of their middle, and walks off. Nine must have eaten it within five minutes, and none may come while he stands six metres from it. It also hands one bite to a guest as bytes. `HELIOPAUSE_PASTURE=740,2,0` takes a share: first seed, tries with him away, tries with him beside it. Five or six shares at once are done in three minutes. The look view `pasture-bite` films seed 741.

Look views for the same subjects are in `Tools/Tests/Look/PlacesViews.cs`: `atlas`, `far-herd`, `water`, `frostback-home`, `ledgehorn-home` and `far-cost`. `SeatViews.cs` films twenty minutes beside a real herd: `nature-sit`, `nature-sit-ochre`, `nature-sit-lumen` and `nature-sit-rime`. `LivesViews.cs`, `ClimberViews.cs` and `WingViews.cs` show the acts and the newer bodies.
