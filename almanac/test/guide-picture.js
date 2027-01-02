// Run in the browser console on the exported /almanac/getting-started/#step-4
// or on an entry with section pictures, such as /almanac/ores/.
(async () => {
  const frame = () => new Promise(requestAnimationFrame);
  const link = document.querySelector(':is(:target, .chapter) a[aria-label^="Enlarge picture"]');
  if (!link) throw Error("No section picture");
  link.scrollIntoView({ block: "center" });
  await frame();
  const start = scrollY;
  const url = location.href;
  for (let pass = 1; pass <= 2; pass++) {
    link.click();
    await frame();
    const viewer = document.querySelector("dialog[open]");
    if (!viewer?.contains(document.activeElement) || viewer.querySelector("output").textContent !== "1×")
      throw Error(`Open ${pass} did not start focused and fitted`);
    viewer.querySelector('[aria-label="Zoom in"]').click();
    await frame();
    if (viewer.querySelector("output").textContent !== "2×") throw Error("Zoom failed");
    viewer.querySelector("button").click();
    await frame();
    await frame();
    if (viewer.open || document.activeElement !== link || scrollY !== start || location.href !== url)
      throw Error(`Close ${pass} lost the reader's place`);
  }
  return "Picture return passed";
})();
