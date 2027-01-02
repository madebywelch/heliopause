"use client";

import { useState } from "react";
import type { Entry } from "../lib/catalog";
import PictureViewer from "./picture-viewer";

export default function GuidePicture({ picture }: { picture: Entry["hero"] }) {
  const src = `/almanac${picture.src}`;
  const [origin, setOrigin] = useState<HTMLAnchorElement | null>(null);
  return (
    <>
      <a
        href={src}
        onClick={(event) => {
          if (
            event.button !== 0 ||
            event.metaKey ||
            event.ctrlKey ||
            event.shiftKey ||
            event.altKey ||
            typeof HTMLDialogElement === "undefined" ||
            !HTMLDialogElement.prototype.showModal
          )
            return;
          event.preventDefault();
          setOrigin(event.currentTarget);
        }}
        className="relative block cursor-zoom-in"
        aria-label={`Enlarge picture. ${picture.alt}`}
      >
        <img src={src} alt={picture.alt} width="1440" height="810" loading="lazy" />
        <svg
          aria-hidden="true"
          className="absolute right-1 bottom-1 rounded-full bg-black/70 p-1 text-white"
          width="28"
          height="28"
          viewBox="0 0 24 24"
          fill="none"
          stroke="currentColor"
          strokeWidth="2"
        >
          <circle cx="10" cy="10" r="7" />
          <path d="M15 15l6 6M6 10h8M10 6v8" />
        </svg>
      </a>
      {origin && (
        <PictureViewer
          src={src}
          alt={picture.alt}
          origin={origin}
          dismiss={() => setOrigin(null)}
        />
      )}
    </>
  );
}
