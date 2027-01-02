# Adding a Vesper tree

Use Sunroof as the example. The model lives in `Assets/Heliopause/Runtime/FloraSunroof.cs`. Its row lives in `FloraTrees.cs` in the same folder. These are the only two pieces a new tree needs.

## Make the model

Add a partial `FloraGeometry` with a method like `void Sunroof(WillowPart part)`. The nursery can run it on a worker. Emit geometry with the existing stem, bark and blade helpers. Leave mesh creation and canopy lighting to the caller.

* Work in metres. Soil is at local y 0.17. Give the crown an uneven outline that still reads from the side. Use `lineage.Population` for two related shapes and stable sample numbers for the forks.
* Keep the trunk, branch joints and crown outline in place across `lod` 0, 1 and 2. Detail fades near 35 and 100 m. At 300 m the last shape still needs to read. Use the shared material and compare triangle counts with Tidewillow.
* Emit the complete tree for Whole. Split it at the same ring for Stump and Log. Keep the roots on Whole and Stump. With `collision` set, supply closed wood geometry for each part and omit foliage. This also supplies the crew building check, which reads the rotated points without Unity meshes.

## Append a row

Copy the Sunroof entry in `FloraGeometry.Trees`. Set the name, place, traits and model delegate. For a temporary stand-in, point the new row at an existing model of similar dimensions. Keep row order stable. Sunroof keeps its sites. Where several other rows fit, the highest score from the root seed and row index wins. Row zero remains the original Tidewillow fallback. The row index seeds the ages and variants.

| Fields | Meaning |
| --- | --- |
| warmth, water, wet | Minimum local °C and inclusive moisture range from 0 to 1 |
| up, ceiling, soil | Minimum ground normal y, maximum metres above the valley floor and minimum soil fraction |
| woodland, grass | Maximum wood density and minimum grass cover for the surrounding plant community |
| spacing | Positive block width in 4.57 m root cells. Each block offers one jittered candidate before habitat rejection |
| crown, trunk, shade | Mature radii in metres and fraction of light intercepted at the centre of the crown |
| lifetime, browse, litter | Base seconds through sprout, juvenile, mature and senescent stages, then forage and litter coefficients. Felling leaves a log and stump |

The field and building survey use the same candidates on Vesper terrain revisions 2 through 4. On the coarser grid, block widths round up to whole 9.14 m cells. New kinds occupy existing tree sites. The original plant identifiers, root coordinates and crew fall records stay intact. Keep the full crown clear of existing homes.

Check a mature tree in the field. The `vesper-sunroof` view selects a real plant by scanner name and frames it from the ground, 300 m and 1 km away. It records the approach through the 240 to 320 m transition. Each row supplies a 128 × 128 side mask projected from its first mature model. Each distant tree uses two triangles. The mask preserves the broad outline but cannot show every branch angle. Keep the row count within the 32 shader profiles.
