// Run from a shipped checkout. An optional revision replays the check with that build's
// pictures and assets. Compare endpoints so reverting an art change clears the warning.
import { execFileSync } from "node:child_process";
import { readFileSync } from "node:fs";
import { matchesGlob } from "node:path";

const git = (...args) =>
  execFileSync("git", args, { cwd: new URL("../", import.meta.url), encoding: "utf8" });
const release = process.argv[2] ?? "HEAD";
const root = "Assets/Heliopause/";
const changes = new Map();
function changedSince(commit) {
  if (!changes.has(commit)) {
    const paths = git("diff", "--no-renames", "--name-only", commit, release, "--", root)
      .split("\n")
      .filter((p) => /\.(bytes|fbx|mat|png|jpe?g|tga|psd)$/i.test(p))
      .map((p) => p.slice(root.length));
    changes.set(commit, paths);
  }
  return changes.get(commit);
}

function rows(file) {
  const data = readFileSync(new URL(file, import.meta.url), "utf8");
  return data
    .split("\n")
    .filter((line) => line && !line.startsWith("#"))
    .map((line) => line.split("\t"));
}
const assets = new Map(rows("picture-assets.tsv").map(([name, paths]) => [name, paths.split(" ")]));
const pictures = new Map();
const history = new Set(
  git("rev-list", "--first-parent", release)
    .trim()
    .split("\n")
    .map((id) => id.slice(0, 12)),
);
for (const [path, blob, capture, subjects, reviewed] of rows("pictures.tsv")) {
  if (pictures.has(path)) throw new Error(`Duplicate picture: ${path}`);
  if (!/^[a-f0-9]{12,40}$/.test(blob) || !/^~?[a-f0-9]{12,40}$/.test(capture) || !subjects)
    throw new Error(`Incomplete picture: ${path}`);
  const commit =
    reviewed && history.has(reviewed.slice(0, 12)) ? reviewed : capture.replace(/^~/, "");
  pictures.set(path, { blob, commit, subjects: subjects.split(" ") });
}

const files = git("ls-tree", "-r", "-z", release, "almanac/public/").split("\0");
const legacy = !files.some((file) => file.includes("\talmanac/public/almanac/"));
for (const file of files) {
  const [info, path] = file.split("\t");
  if (!/\.(avif|webp|png|jpe?g|svg|gif|mp4|webm)$/i.test(path)) continue;
  const relative = path.slice("almanac/public/".length);
  // Before build 0375 the guide occupied the site root.
  const name = legacy ? `almanac/${relative}` : relative;
  const picture = pictures.get(name);
  if (!picture || !info.split(" ")[2].startsWith(picture.blob)) {
    console.log(`${relative} - ${picture ? "update" : "add"} capture and subjects in pictures.tsv`);
    continue;
  }
  const stale = picture.subjects.filter((subject) => {
    const patterns = assets.get(subject);
    if (!patterns) throw new Error(`Unknown subject in ${name}: ${subject}`);
    return (
      patterns[0] !== "-" &&
      changedSince(picture.commit).some((p) => patterns.some((pattern) => matchesGlob(p, pattern)))
    );
  });
  if (stale.length) console.log(`${relative} - check ${stale.join(", ")} since ${picture.commit}`);
}
