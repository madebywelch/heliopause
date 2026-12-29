import swift from "../content/ship/swift";
import vesper from "../content/world/vesper";
import { catalog } from "./catalog";
export const entries = catalog({ vesper, swift });
export const builds = [...new Set(Object.values(entries).flatMap((e) => [e.since, e.changed]))];
