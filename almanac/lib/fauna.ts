import { find, number, readGame, SourceError, text } from "./game";
export const fauna = readGame("animal tables", () => {
  // LifeContract.cs numbers the species, and every table below keeps that order.
  const contract = text("LifeContract");
  const niche = text("LifeNiche");
  const kinds = [...find(contract, /const int (Reedhart=[^;]+),Count=/)[0].matchAll(/(\w+)=(\d+)/g)]
    .sort((a, b) => number(a[2]) - number(b[2]))
    .map((m) => m[1].toLowerCase());

  // LifeNiche.cs: which world each lives on, and how many a herd can hold.
  const rows = [
    ...find(niche, /Row\[\] Table=\s*\{([\s\S]*?)\n {8}\};/)[0].matchAll(
      /Worlds=([\w<]+),[\s\S]*?Seats=(\d+)/g,
    ),
  ];
  // FaunaTemper.cs: metres at which a walker is noticed and fled, and degrees to either side.
  const tempers = [
    ...text("FaunaTemper").matchAll(/Look=(\d+),Leave=(\d+),Sprint=[\d.]+f?,.*?Sight=\((\d+),/g),
  ];
  if (rows.length !== kinds.length || tempers.length !== kinds.length)
    throw new SourceError("The tables of the animals no longer match");
  const onVesper = kinds.filter((_, i) => rows[i][1] === "Vesper");

  // FaunaShy.cs: a Ferndiver has distances of its own.
  const shy = find(text("FaunaShy"), /Freeze=(\d+), Dive=(\d+)/).map(number);

  // LifeScript.cs: one round of a herd, and how the time at its places is shared.
  const script = text("LifeScript");
  const roundMinutes = number(find(text("LifeClock"), /RoundSeconds=(\d+)/)[0]) / 60;
  const verbs: Record<string, string> = {
    Drink: "Drink",
    Graze: "Graze",
    Lie: "Rest",
    Watch: "Look out",
    Ambush: "Lie in wait",
  };
  const rounds = find(script, /Stop\[\]\[\] Rounds=\s*\{([\s\S]*?)\n {8}\};/)[0]
    .split("\n")
    .filter((l) => l.includes("Stop"))
    .map((l) =>
      [...l.matchAll(/new\([\w.]+,(\d+),FaunaAct\.(\w+)\)/g)].map((m) => ({
        act: m[2],
        share: number(m[1]),
      })),
    );

  // FaunaPopulation.cs, Profile: the middle of the range of adult sizes.
  const middle = (id: string) => (id === "riftstalker" ? 1.1 : 0.97);

  function animal(id: string) {
    const i = kinds.indexOf(id);
    if (!onVesper.includes(id)) throw new SourceError(`${id} does not live on Vesper`);
    const [look, leave, wide] = tempers[i].slice(1).map(number);
    if (!rounds[i]?.length) throw new SourceError(`Missing round for ${id}`);
    const total = rounds[i].reduce((sum, s) => sum + s.share, 0);
    return {
      herd: number(rows[i][2]),
      look: id === "ferndiver" ? shy[0] : look,
      leave: id === "ferndiver" ? shy[1] : leave,
      view: 2 * wide,
      scale: middle(id),
      day: rounds[i].map((s) => {
        if (!verbs[s.act]) throw new SourceError(`No word for ${s.act}`);
        return { act: s.act, word: verbs[s.act], share: s.share / total };
      }),
    };
  }

  return { animal, roundMinutes, onVesper };
});
export const animal = (id: string) => readGame(id, () => fauna?.animal(id) ?? null);
export function animalFacts(id: string, shoulder: string): [string, string, string][] {
  const a = animal(id);
  if (!a) return [["Height at the shoulder", `about ${shoulder}`, "m"]];
  const shyOne = id === "ferndiver";
  return [
    ["Height at the shoulder", `about ${shoulder}`, "m"],
    [shyOne ? "Family" : "Group", `up to ${a.herd}`, "animals"],
    [shyOne ? "Freezes when you are within" : "Notices a walker", `about ${a.look}`, "m"],
    ["Runs from a walker", `about ${a.leave}`, "m"],
    ["Field of view", `${a.view}`, "degrees"],
  ];
}
