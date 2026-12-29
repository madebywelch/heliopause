import swift from "../content/ship/swift";
import system from "../content/system/system";
import lumen from "../content/world/lumen";
import ochre from "../content/world/ochre";
import rime from "../content/world/rime";
import vesper from "../content/world/vesper";
import { catalog } from "./catalog";
export const entries = catalog({ system, ochre, vesper, lumen, rime, swift });
export const builds = [...new Set(Object.values(entries).flatMap((e) => [e.since, e.changed]))];
