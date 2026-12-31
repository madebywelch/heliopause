"use client";
import { useEffect, useRef, useState } from "react";

type Props = { name: string; alt: string; once?: boolean };

/** A still picture. The clip loads when it comes into view, and never for people who asked for less motion or less data. */
export default function Clip({ name, alt, once }: Props) {
  const video = useRef<HTMLVideoElement>(null);
  const [allowed, setAllowed] = useState(false);
  const [playing, setPlaying] = useState(false);
  const stopped = useRef(false);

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
    if (!allowed || !clip) return;
    const watch = new IntersectionObserver(
      ([seen]) => {
        if (!seen.isIntersecting) clip.pause();
        else if (!stopped.current && !clip.ended) clip.play().catch(() => {});
      },
      { threshold: 0.25 },
    );
    watch.observe(clip);
    return () => watch.disconnect();
  }, [allowed]);

  function toggle() {
    const clip = video.current;
    if (!clip) return;
    stopped.current = playing;
    if (playing) clip.pause();
    else clip.play().catch(() => {});
  }

  const src = `/front/${name}`;
  return (
    <div className="clip" data-clip={`${src}.mp4`}>
      <img
        src={`${src}.webp`}
        alt={alt}
        width="1920"
        height="1080"
        loading={once ? "eager" : "lazy"}
        fetchPriority={once ? "high" : "auto"}
      />
      {allowed && (
        <>
          <video
            ref={video}
            src={`${src}.mp4`}
            muted
            playsInline
            loop={!once}
            preload="none"
            aria-hidden="true"
            tabIndex={-1}
            onPlay={() => setPlaying(true)}
            onPause={() => setPlaying(false)}
          />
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
