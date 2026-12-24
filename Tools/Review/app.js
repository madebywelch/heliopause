"use strict";
const $ = id => document.getElementById(id);
const catalog = window.REVIEW;
const items = catalog.filter(i => !i.archived);
const byId = new Map(catalog.map(i => [i.id, i]));
// The filmstrip stays at species level. Each relative has its own deep
// link, pin coordinates and replies, even if two share a common ancestor.
for (const species of items) {
  for (const relative of species.relatives || []) {
    byId.set(relative.id, {...species, ...relative, parent:species.id});
  }
}
const parentOf = view => byId.get(view.parent) || view;
const groups = [...new Set(items.map(i => i.group))];
const labels = {keep:"Keep", change:"Refine", drop:"Cut", "":"Note"};
const hosted = location.protocol !== "file:";
const storageKey = "heliopause.field.v1";
const pending = new Map();
let active, other, notes = {}, saving = false, local = true, failed = false;
const create = (tag, text) => {
  const el = document.createElement(tag);
  if (text !== undefined) el.textContent = text;
  return el;
};
function button(text, callback) {
  const el = create("button", text);
  el.onclick = callback;
  return el;
}
const list = () => catalog.filter(i => i.group === active.group && !!i.archived === !!active.archived);
// A quick reply owns one server key. Undo removes that reply alone.
// Typed notes keep their own identity, including a pin or frame if supplied.
const tips = {
  tidewillow: {gaps:"Open up the hanging tiers", height:"Vary the branch heights", low:"Lift the lowest fronds"},
  crownspire: {arms:"Spread the upper arms", scales:"Vary the scale lengths", crown:"Break up the crown symmetry"},
  rainfern: {arch:"Curve the stems lower", tips:"Taper the leaflets", spacing:"Space the leaflets farther apart"},
  shieldcoral: {cup:"Deepen the leaf cups", width:"Widen the fan", stems:"Vary the stem angles"},
  lanternmat: {pods:"Vary the pod heights", base:"Blend the edges into the soil", runners:"Show more trailing stems"},
  ambercushion: {lobes:"Vary the lobe sizes", tips:"Shorten the spikes", base:"Flatten the base"},
  ribbonsedge: {twist:"Twist the blades more", clumps:"Separate the tufts", width:"Vary the blade widths"},
  spearreed: {heads:"Vary the seed head heights", base:"Thicken the lower blades", tilt:"Lean the stems farther apart"},
  squall: {lag:"Delay the heavy branches", tips:"Soften the tip flutter", weight:"Let the wet fronds droop more"},
  breeze: {stem:"Steady the woody stem", scales:"Move the scales independently", gusts:"Add pauses between gusts"},
  grass: {wave:"Slow the gust across the field", sync:"Vary the timing between tufts", rebound:"Soften the rebound"},
  "vesper-basin": {paths:"Widen the paths", ferns:"Cluster ferns under the trees", clearings:"Add more open ground"},
  "vesper-coast": {shore:"Thin the waterline", wind:"Lean plants away from the sea", color:"Vary the coastal greens"},
  "ochre-basin": {layers:"Group succulents around spires", paths:"Open a path through the basin", color:"Blend the color transitions"},
  "ochre-ridge": {gaps:"Leave more bare rock", shelter:"Cluster trees in sheltered spots", horizon:"Lower the skyline"}
};
// Keep captions descriptive when browsing. Decisions live in the inbox.
const captions = {
  tidewillow:"Gaps between the hanging fronds let light through the crown.",
  crownspire:"Upturned branches carry layers of scales that catch the light at their ends.",
  rainfern:"Paired leaflets trace each arching stem.",
  lanternmat:"A low mat of leaves supports hanging pods just above the soil.",
  spearreed:"Upright stems lift the seed heads above the shorter blades.",
  squall:"Fine leaf tips respond first. Larger branches turn more slowly in the rain.",
  breeze:"The scales flutter in a dry breeze while the woody stem stays steadier.",
  grass:"A gust travels through the sedge, bending neighboring tufts at different rates.",
  "vesper-basin":"Tall crowns and low ferns share a wet hollow, with paths between clusters.",
  "vesper-coast":"Blue-green plants follow the exposed shoreline."
};
const drafts = new Map();
let armed = false, preview = null, revision = 0, reading = false, readAgain = false;
let retryTimer, retryDelay = 2500, readFailed = false;
const viewOf = id => byId.get(id) || byId.get(id.split("--")[0]);
function restore() {
  try { return JSON.parse(localStorage.getItem(storageKey) || "{}") || {}; }
  catch { local = false; return {}; }
}
function remember() {
  try {
    const value = hosted ? Object.fromEntries(pending) : notes;
    localStorage.setItem(storageKey, JSON.stringify(value));
    local = true;
  } catch { local = false; }
}
function state() {
  const offline = failed || readFailed;
  $("status").hidden = !offline && local && !pending.size;
  $("status").textContent = offline ? (local ? "Offline · Retry" : "Unsaved · Retry") :
    pending.size ? "Saving…" : "Copy notes before closing";
  $("status").classList.toggle("retry", offline);
  $("status").disabled = !offline;
  $("instructions").textContent = hosted ?
    "Select a note to return to its view. Changes sync to this Mac." :
    "Notes stay in this browser. Copy or download them to share.";
  clearTimeout(retryTimer);
  if (offline && hosted) {
    retryTimer = setTimeout(retry, retryDelay);
    retryDelay = Math.min(30000, retryDelay*2);
  } else retryDelay = 2500;
}
function retry() {
  if (pending.size) sync();
  refresh();
}
function apply(item) {
  if (item.text.trim() || item.status || item.x != null || item.time != null) notes[item.id] = item;
  else delete notes[item.id];
}
function replaceNotes(data) {
  if (!data || Array.isArray(data) || typeof data !== "object") throw Error("Invalid feedback");
  notes = data;
  for (const value of pending.values()) apply(value);
  indicators();
  if ($("summary").open) summary();
}
// A delayed GET must not undo a newer POST acknowledgement. Re-read if
// another event arrived in flight. Never rebuild the media or draft fields.
async function refresh() {
  if (!hosted) return;
  if (reading) { readAgain = true; return; }
  reading = true;
  const start = revision;
  try {
    const res = await fetch("/feedback",{cache:"no-store",signal:AbortSignal.timeout(4000)});
    if (!res.ok) throw Error(res.status);
    const data = await res.json();
    if (start === revision) replaceNotes(data);
    else readAgain = true;
    readFailed = false;
  } catch { readFailed = true; }
  finally {
    reading = false;
    state();
    if (readAgain) { readAgain = false; refresh(); }
  }
}
async function sync() {
  if (!hosted || saving || !pending.size) return;
  saving = true;
  failed = false;
  state();
  try {
    while (pending.size) {
      const [id, value] = pending.entries().next().value;
      const res = await fetch("/feedback", {method:"POST", headers:{"Content-Type":"application/json"},
        body:JSON.stringify(value), keepalive:true, signal:AbortSignal.timeout(6000)});
      if (!res.ok) throw Error(res.status);
      // An earlier POST response may arrive after a newer live snapshot.
      // Acknowledge this write without replacing other views from its body.
      await res.json();
      revision++;
      if (pending.get(id) === value) pending.delete(id);
      remember();
    }
  } catch { failed = true; }
  finally { saving = false; state(); }
}
function save(id, text, point = {}) {
  const item = {id, title:active.parent ? active.name + " · " + active.population : active.name, team:active.team, status:"", text, x:null, y:null, time:null, ...point};
  apply(item);
  if (hosted) pending.set(id,item);
  remember();
  indicators();
  state();
  sync();
}
function indicators() {
  for (const b of $("snippets").children) {
    const selected = !!notes[b.dataset.key];
    b.setAttribute("aria-pressed",selected);
    b.textContent = (selected ? "Undo · " : "") + b.dataset.text;
  }
}
function newMenu() {
  $("snippets").replaceChildren(...Object.entries(tips[parentOf(active).id] || {}).map(([key,text]) => {
    const id = active.id + "--tip--" + key;
    const b = button(text, () => {
      const undo = !!notes[id];
      save(id,undo ? "" : text);
      $("hint").textContent = undo ? "Feedback removed" : hosted ? "Feedback added" : "Added in browser";
    });
    b.dataset.key = id;
    b.dataset.text = text;
    return b;
  }));
  indicators();
}
function showFeedback(open) {
  $("feedback").setAttribute("aria-expanded",open);
  $("tools").hidden = !open;
  showEditor(false);
  if (open) {
    newMenu();
    $("hint").textContent = other ? "Feedback applies to A" :
      $("snippets").children.length ? "Tap to send. Tap again to undo." : "";
  }
}
function showEditor(open) {
  armed = false;
  $("composer").hidden = !open;
  $("write").setAttribute("aria-expanded",open);
  $("write").textContent = open ? "Hide note" : drafts.has(active.id) ? "Resume note" : "Write a note";
  $("hint").textContent = "";
  $("note").value = drafts.get(active.id)?.text || "";
  $("frame").hidden = !active.clip;
  $("arm").hidden = !!active.clip;
  updateDraft();
  if (open) $("note").focus({preventScroll:true});
}
function updateDraft() {
  const draft = drafts.get(active.id);
  const point = draft?.point;
  $("pin").hidden = !point;
  $("pin").textContent = point?.time != null ? "Remove " + point.time.toFixed(2) + " s" : "Remove pin";
  $("arm").textContent = armed ? "Cancel pin" : point ? "Move pin" : "Pin on image";
  $("arm").setAttribute("aria-pressed",armed);
  $("send").disabled = !point && !draft?.text.trim();
  document.body.classList.toggle("pinning",armed);
  const marker = $("composer").hidden ? preview : point;
  for (const el of document.querySelectorAll(".marker")) {
    el.hidden = marker?.x == null;
    if (!el.hidden) {
      el.style.left = (100*marker.x) + "%";
      el.style.top = (100*marker.y) + "%";
    }
  }
}
function edit(point) {
  const text = $("note").value;
  if (text.trim() || point) drafts.set(active.id,{text,point});
  else drafts.delete(active.id);
  updateDraft();
}
function mark(point) {
  if ($("composer").hidden) return;
  armed = false;
  $("hint").textContent = "";
  edit(point);
}
function figure(view, primary, enlarged) {
  const fig = create("figure");
  if (other) {
    const top = create("div");
    top.className = "pair";
    if (active.parent && other.parent === active.parent)
      top.textContent = (primary ? "A · " : "B · ") + view.population;
    else if (primary || enlarged || view.group === "Lighting") top.textContent = (primary ? "A · " : "B · ") + view.name;
    else {
      const select = create("select");
      select.setAttribute("aria-label","Compare with");
      for (const g of groups) {
        const opt = create("optgroup");
        opt.label = g;
        catalog.filter(i => i.group === g && i !== active).forEach(i => opt.append(new Option(i.name, i.id)));
        if (opt.children.length) select.append(opt);
      }
      select.value = view.id;
      select.onchange = () => { other = byId.get(select.value); stage(); };
      top.append("B",select);
    }
    fig.append(top);
  }
  const frame = create("div"), surface = create("div");
  frame.className = "frame";
  surface.className = "surface";
  const media = create(view.clip ? "video" : "img");
  if (view.clip) {
    media.controls = media.muted = media.loop = media.playsInline = true;
    media.poster = view.thumb;
    media.autoplay = !matchMedia("(prefers-reduced-motion: reduce)").matches;
    media.setAttribute("aria-label", view.name);
    if (primary && preview?.time != null) {
      media.autoplay = false;
      media.currentTime = preview.time;
    }
  } else {
    media.alt = captions[view.id] || view.caption || view.description;
    if (primary) {
      media.dataset.active = "";
      media.onclick = event => {
        if (!armed || $("composer").hidden) return;
        const box = media.getBoundingClientRect();
        const unit = v => Math.max(0, Math.min(1, v));
        mark({x:unit((event.clientX-box.left)/box.width), y:unit((event.clientY-box.top)/box.height)});
      };
    }
  }
  const fit = () => surface.style.setProperty("--ratio",view.clip ?
    media.videoWidth/media.videoHeight : media.naturalWidth/media.naturalHeight);
  if (view.clip) media.onloadedmetadata = fit;
  else media.onload = fit;
  media.src = view.src;
  surface.append(media);
  if (primary && !view.clip) {
    const pin = create("span");
    pin.className = "marker";
    surface.append(pin);
  }
  frame.append(surface);
  fig.append(frame);
  return fig;
}
function stage(enlarged = false) {
  const container = enlarged ? $("full") : $("stage");
  container.replaceChildren(figure(active,true,enlarged));
  if (other) container.append(figure(other,false,enlarged));
  $("compare").disabled = items.length === 1;
  $("compare").setAttribute("aria-pressed",!!other);
  container.classList.toggle("plans",active.group === "Layout");
  updateDraft();
}
function lineage(view) {
  const parent = parentOf(view);
  const rail = $("family");
  rail.hidden = !parent.relatives;
  rail.replaceChildren();
  if (!parent.relatives) return;
  for (const option of [parent,...parent.relatives.filter(v=>!v.sibling)]) {
    const b = button(option === parent ? "Family" : option.short,()=>{
      other = null;
      select(byId.get(option.id));
    });
    b.title = option.name;
    b.setAttribute("aria-pressed",view.id === option.id || !!view.sibling && view.pair === option.id);
    rail.append(b);
  }
  if (view.parent) {
    const partner = byId.get(view.pair);
    const sibling = button("Swap sibling",()=>{ other=null; select(partner); });
    sibling.title = "View the other population of this variety";
    rail.append(sibling);
  }
}
function select(view, annotation = null) {
  $("note").blur();
  preview = annotation;
  if (other?.parent) other = null;
  else if (other === view) other = active;
  active = view;
  showFeedback(false);
  if (location.hash !== "#" + active.id) location.replace("#" + active.id);
  $("category").value = active.group;
  $("passes").hidden = active.group !== "Lighting";
  lineage(view);
  $("caption").textContent = active.line || captions[active.id] || active.caption || active.description;
  $("compare").hidden = !byId.has(active.pair);
  $("compare").textContent = active.parent ? "Compare siblings" : "Compare";
  $("learn").textContent = active.group === "Flora" ? "Terms" : "Details";
  const row = list();
  $("groups").replaceChildren(...groups.map(g => {
    const b = button(g, () => group(g));
    b.setAttribute("aria-current",g === active.group);
    return b;
  }));
  $("context").textContent = active.id === "stern" ? "Layout  /  Engineering" : active.context;
  $("title").textContent = $("termTitle").textContent = active.name;
  $("title").title = active.name;
  $("source").textContent = active.source;
  $("detail").textContent = active.line || captions[active.id] || active.caption || active.description;
  $("terms").replaceChildren(...active.terms.flatMap(([key, value]) => [create("dt",key),create("dd",value)]));
  $("strip").replaceChildren(...row.map(i => {
    const b = button("", () => { other = null; select(i); }), img = create("img");
    img.src = i.thumb;
    img.alt = "";
    b.title = i.name;
    b.setAttribute("aria-current",i === parentOf(view));
    b.append(img,create("span",i.short || i.name));
    return b;
  }));
  stage();
  for (const rail of [$("strip"),$("groups")]) {
    const b = rail.querySelector('[aria-current=true]');
    if (b && rail.clientWidth) rail.scrollLeft += b.getBoundingClientRect().left - rail.getBoundingClientRect().left -
      (rail.clientWidth-b.offsetWidth)/2;
  }
}
function group(name) {
  other = null;
  select(items.find(i => i.group === name));
}
function step(dir) {
  const row = list();
  if (!row.length) return;
  if (active.parent) other = null;
  select(row[(row.indexOf(parentOf(active))+dir+row.length)%row.length]);
}
function line(n) {
  const where = n.x != null ? " · " + Math.round(100*n.x) + "% across, " + Math.round(100*n.y) + "% down" :
    n.time != null ? " · " + n.time.toFixed(2) + " s" : "";
  return [(n.team || "Gallery") + " / " + (n.title || n.id) + " · " + (labels[n.status] || "Note") + where, n.text.trim()].filter(Boolean).join("\n");
}
function summary() {
  const all = Object.values(notes).sort((a,b) => (a.team || "").localeCompare(b.team || ""));
  const text = ["Heliopause field review", ...all.map(line)].join("\n\n");
  $("entries").replaceChildren(...all.map(n => {
    const view = viewOf(n.id);
    const b = button(line(n), () => { $("summary").close(); other = null; select(view,n); });
    b.disabled = !view;
    return b;
  }));
  if (!all.length) $("entries").append(create("p","Your comments and marked details will appear here."));
  $("copy").textContent = "Copy brief";
  $("copy").disabled = $("download").disabled = !all.length;
  $("copy").onclick = async () => {
    try { await navigator.clipboard.writeText(text); $("copy").textContent = "Copied"; }
    catch { $("copy").textContent = "Use Save text file"; }
  };
  $("download").onclick = () => {
    const link = create("a");
    link.download = "Heliopause review.txt";
    link.href = URL.createObjectURL(new Blob([text], {type:"text/plain"}));
    link.click();
    setTimeout(() => URL.revokeObjectURL(link.href),10000);
  };
  if (!$("summary").open) $("summary").showModal();
}
function init() {
  if (!items.length) { $("title").textContent = "No views available"; return; }
  const cache = restore();
  if (hosted) Object.values(cache).forEach(n => { pending.set(n.id,n); apply(n); });
  else notes = cache;
  $("status").onclick = retry;
  $("feedback").onclick = () => showFeedback($("tools").hidden);
  $("write").onclick = () => showEditor($("composer").hidden);
  $("arm").onclick = () => {
    armed = !armed;
    $("hint").textContent = armed ? (other ? "Tap image A to place a pin" : "Tap the image to place a pin") : "";
    updateDraft();
  };
  for (const name of groups) $("category").append(new Option(name,name));
  $("category").onchange = e => { group(e.target.value); e.target.blur(); };
  $("learn").onclick = () => $("glossary").showModal();
  $("frame").onclick = () => {
    const video = $("stage").querySelector("figure:first-child video");
    if (!video || $("composer").hidden) return;
    video.pause();
    mark({time:video.currentTime});
  };
  $("prev").onclick = () => step(-1);
  $("next").onclick = () => step(1);
  $("review").onclick = summary;
  $("compare").onclick = () => {
    other = other ? null : byId.get(active.pair) || list().find(i => i !== active) || items.find(i => i !== active);
    stage();
  };
  $("expand").onclick = () => {
    $("stage").querySelectorAll("video").forEach(v => v.pause());
    $("largeTitle").textContent = active.name;
    stage(true);
    $("large").showModal();
  };
  $("large").onclose = () => $("full").replaceChildren();
  $("pin").onclick = () => mark(null);
  $("note").oninput = () => edit(drafts.get(active.id)?.point);
  $("send").onclick = () => {
    const entry = drafts.get(active.id);
    if (!entry || (!entry.text.trim() && !entry.point)) return;
    const suffix = crypto.randomUUID?.() || Array.from(crypto.getRandomValues(new Uint32Array(4))).join("-");
    save(active.id + "--note--" + suffix, entry.text, entry.point);
    drafts.delete(active.id);
    showEditor(false);
    $("hint").textContent = "Note added";
    $("write").focus({preventScroll:true});
  };
  $("note").onkeydown = e => {
    if (e.key === "Enter" && !e.shiftKey && !e.isComposing) {
      e.preventDefault();
      $("send").click();
    }
    if (e.key === "Escape") e.target.blur();
  };
  document.onkeydown = e => {
    if (document.querySelector("dialog[open]") || e.target.matches("textarea,select,video") || e.metaKey || e.altKey || e.ctrlKey) return;
    if (["ArrowLeft","ArrowRight"].includes(e.key)) { e.preventDefault(); step(e.key === "ArrowRight" ? 1 : -1); }
    if (e.repeat) return;
    const key = e.key.toLowerCase();
    if (key === "f") $("expand").click();
    if (key === "escape" && !$("tools").hidden) showFeedback(false);
  };
  window.onhashchange = () => {
    const item = byId.get(location.hash.slice(1));
    if (item && item !== active) select(item);
  };
  const start = byId.get(location.hash.slice(1));
  select(start && !start.archived ? start : items[0]);
  if (location.search === "?compare" && start === active) $("compare").click();
  state();
  if (pending.size) sync();
  refresh();
}
window.addEventListener("heliosphere-feedback", refresh);
window.addEventListener("heliosphere-inbox", event => {
  const count = event.detail?.pending || 0;
  $("pending").textContent = count ? String(count) : "";
  $("pending").hidden = !count;
});
window.addEventListener("heliosphere-reloading", event => {
  if (pending.size || saving || drafts.size) event.preventDefault();
});
window.addEventListener("online", retry);
init();
