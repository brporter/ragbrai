import L from "leaflet";
import type { TownType } from "./types";

// Choose readable text/stroke against a fill color.
function contrast(hex: string): string {
  const c = hex.replace("#", "");
  const r = parseInt(c.slice(0, 2), 16);
  const g = parseInt(c.slice(2, 4), 16);
  const b = parseInt(c.slice(4, 6), 16);
  const luminance = (0.299 * r + 0.587 * g + 0.114 * b) / 255;
  return luminance > 0.6 ? "#1a1a1a" : "#ffffff";
}

const STAR_PATH =
  "M12 1.6l3.09 6.26 6.91 1-5 4.87 1.18 6.88L12 17.27l-6.18 3.25L7 13.64l-5-4.87 6.91-1z";

/** Overnight town → star. */
export function overnightIcon(color: string): L.DivIcon {
  const stroke = contrast(color);
  return L.divIcon({
    className: "ragbrai-icon",
    html: `<svg width="30" height="30" viewBox="0 0 24 24" class="mk-star">
      <path d="${STAR_PATH}" fill="${color}" stroke="${stroke === "#ffffff" ? "#00000055" : "#ffffffcc"}" stroke-width="1"/>
    </svg>`,
    iconSize: [30, 30],
    iconAnchor: [15, 15],
  });
}

/** Meeting town → flag. */
export function meetingIcon(color: string): L.DivIcon {
  return L.divIcon({
    className: "ragbrai-icon",
    html: `<svg width="26" height="30" viewBox="0 0 26 30" class="mk-flag">
      <line x1="4" y1="2" x2="4" y2="28" stroke="#333" stroke-width="2"/>
      <path d="M4 3 L22 3 L18 9 L22 15 L4 15 Z" fill="${color}" stroke="#00000055" stroke-width="1"/>
    </svg>`,
    iconSize: [26, 30],
    iconAnchor: [4, 28],
  });
}

/** Pass-through town → dot. */
export function passthroughIcon(color: string): L.DivIcon {
  return L.divIcon({
    className: "ragbrai-icon",
    html: `<span class="mk-dot" style="background:${color}"></span>`,
    iconSize: [12, 12],
    iconAnchor: [6, 6],
  });
}

export function townIcon(type: TownType, color: string): L.DivIcon {
  if (type === "overnight") return overnightIcon(color);
  if (type === "meeting") return meetingIcon(color);
  return passthroughIcon(color);
}

/** Photo cluster → camera pin with a count badge. */
export function photoIcon(color: string, count: number): L.DivIcon {
  const text = contrast(color);
  const badge =
    count > 1
      ? `<span class="mk-badge">${count > 99 ? "99+" : count}</span>`
      : "";
  return L.divIcon({
    className: "ragbrai-icon",
    html: `<span class="mk-photo" style="background:${color};color:${text}">
        <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="${text}" stroke-width="2" stroke-linecap="round" stroke-linejoin="round">
          <path d="M23 19a2 2 0 0 1-2 2H3a2 2 0 0 1-2-2V8a2 2 0 0 1 2-2h4l2-3h6l2 3h4a2 2 0 0 1 2 2z"/>
          <circle cx="12" cy="13" r="4"/>
        </svg>${badge}
      </span>`,
    iconSize: [34, 34],
    iconAnchor: [17, 17],
    popupAnchor: [0, -17],
  });
}
