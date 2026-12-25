"use strict";
const $ = id => document.getElementById(id);
const text = (tag, value, style) => {
  const el = document.createElement(tag);
  el.textContent = value;
  if (style) el.className = style;
  return el;
};
const act = (label, fn, style) => {
  const el = text("button",label,style);
  el.type = "button";
  el.onclick = fn;
  return el;
};
let version = -1, items = [], current, etag, busy = false, polling = false;
const textarea = $("comment").querySelector("textarea");
const dialog = document.querySelector("dialog");
const label = item => item.options.find(o => o.id === item.choice)?.label;
const route = () => location.hash.slice(1) || "inbox";
const isStudy = item => cameras.has(item.id);
const answered = item => !!item.choice;
const noteDrafts = new Map();
const hosted = location.protocol !== "file:";
function connection(ok) {
  $("connection").classList.toggle("live",ok);
  $("connection").textContent = ok ? "Live on this Mac" : hosted ? "Reconnecting…" : "Offline copy";
}
function banner(message = "") {
  $("banner").hidden = !message;
  $("banner").textContent = message;
}
function chooseImage(item,option) {
  const tile = text("div","","tile");
  const chosen = item.choice === option.id;
  const pick = act("",() => send(item,option.id),"pick");
  pick.setAttribute("aria-pressed", chosen);
  tile.classList.toggle("selected",chosen);
  tile.append(pick);
  if (option.image) {
    const image = new Image();
    image.src = option.image;
    image.alt = "";
    pick.append(image);
    const zoom = act("⤢",() => {
      $("big").src = image.src;
      $("bigTitle").textContent = (cameras.get(item.id) || item.team) + " · " + option.label;
      dialog.showModal();
    },"zoom");
    zoom.setAttribute("aria-label","Enlarge " + option.label);
    tile.append(zoom);
  }
  const row = text("span","","row");
  row.append(text("span",option.label,"label"));
  if (chosen) row.append(text("span",isStudy(item) ? "Your pick" : "Selected","tag"));
  else if (item.recommended === option.id) row.append(text("span","Recommended","tag"));
  pick.append(row);
  if (option.detail) pick.append(text("span",option.detail,"detail"));
  return tile;
}
function render() {
  const page = route();
  const questions = items.filter(i => !isStudy(i));
  const pending = questions.filter(i => !answered(i));
  const studies = items.filter(isStudy);
  const history = page === "history";
  const lighting = page === "lighting" || cameras.has(page);
  const listening = page === "sound" && !$("sound").hidden;
  $("listening").hidden = !listening;
  $("sound").setAttribute("aria-current",listening);
  if (!listening) for (const player of players) player.pause();
  $("decisions").setAttribute("aria-current",!history && !lighting && !listening);
  $("history").setAttribute("aria-current",history);
  $("lighting").setAttribute("aria-current",lighting);
  $("lighting").hidden = !studies.length;
  $("badge").textContent = pending.length || "";
  $("links").hidden = $("comment").hidden = true;
  $("cameras").hidden = !lighting;
  const main = $("focus");
  main.classList.toggle("light",lighting);
  main.replaceChildren();
  $("notice").replaceChildren();
  if (listening) {
    for (const player of players) player.preload = "auto";
    current = null;
    return;
  }
  if (history) {
    current = null;
    main.append(text("h1","Your choices"));
    const historyItems = items.filter(i => i.choice || i.note).sort((a,b) => b.revision-a.revision);
    if (!historyItems.length) main.append(text("p","Your choices and comments will appear here.","context"));
    for (const item of historyItems) {
      const b = act(item.question,()=>{location.hash=item.id},"history");
      if (item.choice) b.append(text("span",label(item)));
      if (item.note) b.append(text("span",item.note));
      main.append(b);
    }
    return;
  }
  current = items.find(item => item.id === page) || (lighting ? studies[0] : pending[0]);
  if (!current) {
    main.append(text("div","Heliopause","kicker"), text("h1","Nothing needs a decision."),
      text("p","The team is handling the rest.","context"));
    const last = questions.filter(answered).sort((a,b)=>b.revision-a.revision)[0];
    if (last) {
      const entry = act(last.team+" · "+label(last),()=>{location.hash=last.id},"history");
      entry.append(text("span","Saved · View or change"));
      main.append(entry);
    }
    return;
  }
  const item = current;
  if (lighting) {
    $("cameras").replaceChildren(...studies.map(i => {
      const b = act(cameras.get(i.id),()=>{location.hash=i.id});
      b.setAttribute("aria-pressed",i === item);
      return b;
    }));
  }
  const intro = lighting ? "Lighting update · Optional feedback" :
    item.team + (item.choice ? " · Saved" : " · Design choice");
  main.append(text("div",intro,"kicker"),text("h1",item.question));
  if (item.context) main.append(text("p",item.context,"context"));
  const choices = text("div","","choices");
  if (item.options.length===1) choices.style.gridTemplateColumns = "1fr";
  choices.append(...item.options.map(o => chooseImage(item,o)));
  main.append(choices);
  if (item.reason && !item.choice) main.append(text("p",item.reason,"reason"));
  if (item.choice) $("notice").append(text("span",label(item)+" saved"),
    act("Undo",() => send(item,null)));
  $("plans").hidden = item.id !== "stern";
  $("metrics").hidden = !lighting;
  $("links").hidden = false;
  $("annotate").textContent = item.note ? "Edit note" : "Add a note";
  if (noteDrafts.has(item.id)) openNote(false);
}
function openNote(focus=true) {
  if (!current) return;
  const value = noteDrafts.get(current.id) ?? current.note;
  noteDrafts.set(current.id,value);
  $("comment").hidden = false;
  $("links").hidden = true;
  textarea.value = value;
  if (focus) textarea.focus();
}
function update(data) {
  if (data.version<=version) return;
  const prior = current;
  version = data.version;
  items = data.items;
  const same = prior && items.find(i => i.id === prior.id && i.revision === prior.revision);
  if (same && !$("comment").hidden) {
    $("badge").textContent = items.filter(i=>!isStudy(i) && !answered(i)).length || "";
    return;
  }
  render();
}
async function poll() {
  if (busy || polling || !hosted) return;
  polling=true;
  try {
    const res=await fetch("/inbox",{headers:etag ? {"If-None-Match":etag} : {},cache:"no-store",signal:AbortSignal.timeout(4000)});
    if (res.status!==304) {
      if (!res.ok) throw Error(res.status);
      const data = await res.json();
      if (!busy && data.version>=version) {
        etag=res.headers.get("ETag");
        update(data);
      }
    }
    connection(true);
  } catch { connection(false); }
  finally { polling=false; }
}
async function send(item, option) {
  if (busy || item !== current) return;
  busy=true;
  banner();
  const note = noteDrafts.get(item.id);
  const revision = item.revision;
  const previousPage = route();
  const fields = {id:item.id,revision,option,note};
  document.querySelectorAll(".pick,button[type=submit]").forEach(b=>b.disabled=true);
  try {
    const res = await fetch("/decide",{method:"POST",headers:{"Content-Type":"application/json"},
      body:JSON.stringify(fields),signal:AbortSignal.timeout(5000)});
    if (!res.ok && res.status!==409) throw Error(res.status);
    const data=await res.json();
    const conflict=res.status===409;
    if (!conflict) noteDrafts.delete(item.id);
    if (route()===previousPage && !isStudy(item) && option && !conflict) history.replaceState(null,"","#inbox");
    if (route()===previousPage) $("comment").hidden=true;
    update(data);
    render();
    if (conflict) banner("This item changed. Check the new version before choosing.");
    else if (note!==undefined) banner(note ? "Note saved." : "Note removed.");
    connection(true);
  } catch {
    banner("Couldn’t confirm the save. Check the live status and try again.");
    connection(false);
  } finally {
    busy=false;
    document.querySelectorAll(".pick,button[type=submit]").forEach(b=>b.disabled=false);
  }
}
$("close").onclick=()=>dialog.close();
$("annotate").onclick=()=>openNote();
$("cancel").onclick=()=>{noteDrafts.delete(current.id);render()};
textarea.oninput=()=>noteDrafts.set(current.id,textarea.value);
textarea.onkeydown=event=>{
  if (event.key==="Enter" && !event.shiftKey && !event.isComposing) {
    event.preventDefault();
    $("comment").requestSubmit();
  }
};
$("comment").onsubmit=event=>{event.preventDefault();send(current,current.choice)};
window.onhashchange=()=>{banner();render()};
document.addEventListener("visibilitychange",()=>{if (!document.hidden) poll()});
const players = [...document.querySelectorAll("#listening audio")];
async function preview() {
  const paths = ["media/storm-before.wav", "media/storm-after.wav"];
  const files = await Promise.all(paths.map(path => fetch(path,{method:"HEAD"})));
  if (!files.every(f => f.ok)) return;
  $("sound").hidden = false;
  const mixes = [...$("mixes").children];
  const cues = [...$("cues").children];
  let active = players[1];
  function mark() {
    const cue = cues.filter(b => active.currentTime >= Number(b.dataset.time)).pop();
    cues.forEach(b => b.setAttribute("aria-current",b === cue));
  }
  function play() {
    active.play().catch(err => {
      if (err.name !== "AbortError") banner("Can’t play this recording. Try the play button again.");
    });
  }
  players.forEach((p,i) => {
    p.src = paths[i];
    p.ontimeupdate = mark;
    mixes[i].onclick = () => {
      if (p === active) return;
      const resume = !active.paused;
      active.pause();
      active.hidden = true;
      p.volume = active.volume;
      p.muted = active.muted;
      p.playbackRate = active.playbackRate;
      p.currentTime = active.currentTime;
      active = p;
      p.hidden = false;
      mixes.forEach((b,j) => b.setAttribute("aria-pressed",i === j));
      if (resume) play();
      mark();
    };
  });
  for (const b of cues) b.onclick = () => {
    active.currentTime = Number(b.dataset.time);
    play();
  };
  mark();
  if (route() === "sound") render();
}
if (hosted) {
  preview().catch(()=>{ if (route() === "sound") banner("Unable to load the storm recordings.") });
  window.addEventListener("heliosphere-inbox",event=>{
    update(event.detail);
    connection(true);
  });
  window.addEventListener("heliosphere-reloading",event=>{
    if (busy || noteDrafts.size || dialog.open || players.some(p => !p.paused)) event.preventDefault();
  });
  window.addEventListener("heliosphere-offline",()=>connection(false));
  // Keep serving choices if a browser blocks the event stream.
  setInterval(()=>{if (!$("connection").classList.contains("live") || !window.liveConnected) poll()},2000);
  poll();
} else {
  connection(false);
  $("focus").append(text("h1","Open Heliosphere on this Mac"));
  const link=text("a","Go to the live inbox ↗");
  link.href="http://127.0.0.1:18765/";
  $("focus").append(link);
  $("decisions").href=link.href;
  $("lighting").href="lighting.html";
  $("history").href="gallery.html#tidewillow";
}
