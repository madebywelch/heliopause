"use client";
import { useEffect, useRef, useState } from "react";

type Props = { name: string; alt: string; priority?: boolean };

/** A still picture. The clip loads when it comes into view, and never for people who asked for less motion or less data. */
export default function Clip({ name, alt, priority }: Props) {
  const poster = useRef<HTMLImageElement>(null);
  const video = useRef<HTMLVideoElement>(null);
  const [ready, setReady] = useState(!priority);
  const [allowed, setAllowed] = useState(false);
  const [playing, setPlaying] = useState(false);
  const stopped = useRef(false);

  useEffect(() => {
    if (priority)
      poster.current
        ?.decode()
        .finally(() => setReady(true))
        .catch(() => {});
  }, [priority]);

  useEffect(() => {
    const still = matchMedia("(prefers-reduced-motion: reduce)");
    const saves = (navigator as { connection?: { saveData?: boolean } }).connection?.saveData;
    const read = () => setAllowed(!still.matches && !saves);
    read();
    still.addEventListener("change", read);
    return () => still.removeEventListener("change", read);
  }, []);

  useEffect(() => {
    const clip = video.current;
    if (!ready || !allowed || !clip) return;
    // The strip below orbit can show a third of the launch clip on tall phones.
    const threshold = 0.5;
    const watch = new IntersectionObserver(
      ([seen]) => {
        if (seen.intersectionRatio < threshold) clip.pause();
        else if (!stopped.current && !clip.ended) clip.play().catch(() => {});
      },
      { threshold },
    );
    watch.observe(clip);
    return () => watch.disconnect();
  }, [ready, allowed]);

  function toggle() {
    const clip = video.current;
    if (!clip) return;
    stopped.current = playing;
    if (playing) clip.pause();
    else clip.play().catch(() => {});
  }

  const src = `/front/${name}`;
  return (
    <div
      className="clip"
      data-clip={`${src}.mp4`}
      data-clip-small={priority ? `${src}-small.mp4` : undefined}
    >
      <img
        src={`${src}.webp`}
        alt={alt}
        ref={poster}
        width="1920"
        height="1080"
        loading={priority ? "eager" : "lazy"}
        fetchPriority={priority ? "high" : "auto"}
      />
      {ready && allowed && (
        <>
          <video
            ref={video}
            muted
            playsInline
            loop
            preload="none"
            aria-hidden="true"
            tabIndex={-1}
            onPlay={() => setPlaying(true)}
            onPause={() => setPlaying(false)}
          >
            {priority && <source media="(max-width: 767px)" src={`${src}-small.mp4`} />}
            <source src={`${src}.mp4`} />
          </video>
          <button type="button" onClick={toggle} aria-label={playing ? "Pause clip" : "Play clip"}>
            <svg viewBox="0 0 24 24" width="18" height="18" fill="currentColor" aria-hidden="true">
              <path d={playing ? "M6 4h4v16H6zM14 4h4v16h-4z" : "M7 4l13 8-13 8z"} />
            </svg>
          </button>
        </>
      )}
    </div>
  );
}
