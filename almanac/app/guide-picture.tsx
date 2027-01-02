import type { Entry } from "../lib/catalog";

export default function GuidePicture({ picture }: { picture: Entry["hero"] }) {
  const src = `/almanac${picture.src}`;
  return (
    <a
      href={src}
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
  );
}
