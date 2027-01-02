import { useLayoutEffect, useRef, useState } from "react";
import { createPortal } from "react-dom";
import styles from "./picture-viewer.module.css";

type Props = {
  src: string;
  alt: string;
  origin: HTMLAnchorElement;
  dismiss: () => void;
};

export default function PictureViewer({ src, alt, origin, dismiss }: Props) {
  const dialog = useRef<HTMLDialogElement>(null);
  const stage = useRef<HTMLDivElement>(null);
  const [zoom, setZoom] = useState(1);
  const [ratio, setRatio] = useState(16 / 9);
  const [position] = useState(() => ({ left: window.scrollX, top: window.scrollY }));

  useLayoutEffect(() => {
    dialog.current?.showModal();
  }, []);

  // Keep the same part of the picture in view through successive zooms.
  const center = useRef({ x: 0.5, y: 0.5 });
  function scale(next: number) {
    const view = stage.current;
    if (!view) return;
    center.current = {
      x: (view.scrollLeft + view.clientWidth / 2) / view.scrollWidth,
      y: (view.scrollTop + view.clientHeight / 2) / view.scrollHeight,
    };
    setZoom(Math.max(1, Math.min(8, next)));
  }
  useLayoutEffect(() => {
    const view = stage.current;
    if (!view || zoom === 1) return;
    view.scrollLeft = center.current.x * view.scrollWidth - view.clientWidth / 2;
    view.scrollTop = center.current.y * view.scrollHeight - view.clientHeight / 2;
  }, [zoom]);

  return createPortal(
    <dialog
      ref={dialog}
      className={styles.viewer}
      aria-label="Enlarged picture"
      onClose={() => {
        dismiss();
        origin.focus({ preventScroll: true });
        window.scrollTo({ ...position, behavior: "instant" });
      }}
      onKeyDown={(event) => {
        if (event.ctrlKey || event.metaKey || event.altKey) return;
        switch (event.key) {
          case "+":
          case "=":
            scale(zoom * 2);
            break;
          case "-":
            scale(zoom / 2);
            break;
          case "0":
            scale(1);
            break;
          case "ArrowLeft":
            stage.current?.scrollBy(-80, 0);
            break;
          case "ArrowRight":
            stage.current?.scrollBy(80, 0);
            break;
          case "ArrowUp":
            stage.current?.scrollBy(0, -80);
            break;
          case "ArrowDown":
            stage.current?.scrollBy(0, 80);
            break;
          default:
            return;
        }
        event.preventDefault();
      }}
    >
      <div className={styles.controls}>
        <button type="button" onClick={() => dialog.current?.close()}>
          Close
        </button>
        <button
          type="button"
          aria-label="Zoom out"
          disabled={zoom === 1}
          onClick={() => scale(zoom / 2)}
        >
          −
        </button>
        <button type="button" onClick={() => scale(1)}>
          Fit
        </button>
        <button
          type="button"
          aria-label="Zoom in"
          disabled={zoom === 8}
          onClick={() => scale(zoom * 2)}
        >
          +
        </button>
        <output>{zoom}×</output>
      </div>
      <div ref={stage} className={styles.stage}>
        <img
          src={src}
          alt={alt}
          onLoad={({ currentTarget: image }) => setRatio(image.naturalWidth / image.naturalHeight)}
          style={{ width: `min(${100 * zoom}cqw, ${100 * zoom * ratio}cqh)` }}
        />
      </div>
      <p>{alt}</p>
    </dialog>,
    document.body,
  );
}
