"use strict";
const cameras = new Map([["lighting-cabin","Cabin"],["lighting-helm","Helm"],
  ["lighting-quarter","Hull"],["lighting-landscape","Shore"]]);

// Both views receive a fresh snapshot on connection and after reconnecting.
// Delay page replacements until the user finishes editing or listening.
if (location.protocol !== "file:" && window.EventSource) {
  let page, feedback, timer;
  const send = (name,detail) => window.dispatchEvent(new CustomEvent("heliosphere-"+name,{detail}));
  const reload = () => {
    clearTimeout(timer);
    const allowed = window.dispatchEvent(new CustomEvent("heliosphere-reloading",{cancelable:true}));
    if (allowed) location.reload();
    else timer = setTimeout(reload,1000);
  };
  const stream = new EventSource("/events");
  stream.onmessage = ({data}) => {
    const event = JSON.parse(data);
    window.liveConnected = true;
    if (event.inbox) {
      const pending = event.inbox.items.filter(i=> !cameras.has(i.id) && !i.choice).length;
      send("inbox",{...event.inbox,pending});
    }
    if (feedback !== event.feedback) send("feedback");
    if (page && page !== event.page) {
      clearTimeout(timer);
      timer = setTimeout(reload,350);
    }
    page = event.page;
    feedback = event.feedback;
  };
  stream.onerror = () => {
    window.liveConnected = false;
    send("offline");
  };
}
