import { useCallback, useEffect, useState } from "react";
import type { PhotoGroup } from "../types";

interface Props {
  group: PhotoGroup;
  onClose: () => void;
}

function formatTime(iso?: string): string {
  if (!iso) return "";
  const d = new Date(iso);
  if (isNaN(d.getTime())) return iso;
  return d.toLocaleString(undefined, {
    weekday: "short",
    year: "numeric",
    month: "short",
    day: "numeric",
    hour: "numeric",
    minute: "2-digit",
  });
}

export default function Gallery({ group, onClose }: Props) {
  const [index, setIndex] = useState(0);
  const photos = group.photos;
  const count = photos.length;

  const go = useCallback(
    (delta: number) => setIndex((i) => (i + delta + count) % count),
    [count]
  );

  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if (e.key === "Escape") onClose();
      else if (e.key === "ArrowRight") go(1);
      else if (e.key === "ArrowLeft") go(-1);
    };
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, [go, onClose]);

  if (count === 0) return null;
  const current = photos[index];

  return (
    <div className="gallery-backdrop" onClick={onClose} role="dialog" aria-modal="true">
      <div className="gallery" onClick={(e) => e.stopPropagation()}>
        <header className="gallery-head" style={{ borderColor: group.color }}>
          <div>
            <span className="gallery-swatch" style={{ background: group.color }} />
            <span className="gallery-title">{group.title}</span>
            {group.subtitle && <span className="gallery-sub">{group.subtitle}</span>}
          </div>
          <div className="gallery-count">
            {index + 1} / {count}
            <button className="gallery-close" onClick={onClose} aria-label="Close">✕</button>
          </div>
        </header>

        <div className="gallery-stage">
          {count > 1 && (
            <button className="nav prev" onClick={() => go(-1)} aria-label="Previous">‹</button>
          )}
          <figure className="gallery-figure">
            <img key={current.id} src={current.large} alt="" loading="eager" />
            {current.time && <figcaption>{formatTime(current.time)}</figcaption>}
          </figure>
          {count > 1 && (
            <button className="nav next" onClick={() => go(1)} aria-label="Next">›</button>
          )}
        </div>

        {count > 1 && (
          <div className="gallery-strip">
            {photos.map((p, i) => (
              <button
                key={p.id}
                className={"thumb" + (i === index ? " active" : "")}
                onClick={() => setIndex(i)}
                style={i === index ? { outlineColor: group.color } : undefined}
              >
                <img src={p.thumb} alt="" loading="lazy" />
              </button>
            ))}
          </div>
        )}
      </div>
    </div>
  );
}
