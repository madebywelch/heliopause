// Short topic queries can be answered directly, even when the answer service is offline.
export function topic(query: string) {
  switch (query.toLowerCase().replace(/\?$/, "")) {
    case "iron":
    case "banded iron":
      return {
        message:
          "Three diagonal stripes mark Iron on your visor. The hand scanner calls it Banded iron.",
        ids: ["ores", "getting-started"],
      };
    case "worlds":
    case "planets":
      return {
        message:
          "The three planets are Vesper, Ochre and Lumen. Cinder orbits Vesper and Rime orbits Lumen.",
        ids: ["system", "vesper", "ochre", "lumen", "rime"],
      };
    case "moon":
    case "moons":
      return {
        message: "Rime is Lumen’s frozen moon. Cinder is Vesper’s moon.",
        ids: ["rime", "system"],
      };
    case "new":
    case "what’s new":
    case "what's new":
    case "latest update":
      return { message: "See the latest changes by day.", ids: ["builds"] };
  }
}
export const news = {
  id: "builds",
  name: "What’s new",
  kind: "Updates",
  words: "what’s new latest update builds changes",
};
