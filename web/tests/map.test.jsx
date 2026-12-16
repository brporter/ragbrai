import { afterEach, expect, test, vi } from "vitest";
import { cleanup, fireEvent, render, screen } from "@testing-library/react";
import App from "../src/App";
import Gallery from "../src/components/Gallery";
import { photoIcon } from "../src/icons";

// Keep real Leaflet bounds and icons, but do not fetch tiles or require layout.
const map = vi.hoisted(() => ({ fitBounds: vi.fn() }));
vi.mock("react-leaflet", () => ({
  MapContainer: ({ children }) => <div>{children}</div>,
  Marker: ({ children, eventHandlers, icon }) => (
    <button onClick={eventHandlers.click}>
      <span dangerouslySetInnerHTML={{ __html: icon.options.html }} />
      {children}
    </button>
  ),
  TileLayer: () => null,
  Tooltip: ({ children }) => <span>{children}</span>,
  useMap: () => map,
}));

const photos = ["2024-07-21T12:00:00", "unknown"].map((time, id) => ({
  id, time, thumb: `thumb-${id}.jpg`, large: `large-${id}.jpg`,
}));
const data = {
  bounds: [[41, -96], [43, -91]],
  years: [
    {
      year: 2024, name: "West", color: "#111111", stats: { placed: 3 },
      towns: [
        { id: "a", name: "Start", type: "overnight", photos },
        { id: "b", name: "Lunch", type: "meeting", photos: [] },
        { id: "c", name: "Stop", type: "passthrough", photos: [] },
      ],
      clusters: [{ id: "d", count: 1, photos: [photos[0]] }],
    },
    {
      year: 2025, name: "East", color: "#ffffff", stats: { placed: 2 },
      towns: [],
      clusters: [{ id: "e", count: 2, photos }],
    },
  ],
};

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
});

test("the entry point shows a load failure with the HTTP status", async () => {
  const root = document.createElement("div");
  root.id = "root";
  document.body.appendChild(root);
  vi.stubGlobal("fetch", vi.fn().mockResolvedValue({ ok: false, status: 503 }));
  await import("../src/main");
  expect(await screen.findByText(/HTTP 503/)).toBeTruthy();
  root.remove();
});

test("fits the dataset and filters markers by year", async () => {
  vi.stubGlobal("fetch", vi.fn().mockResolvedValue({ ok: true, json: () => data }));
  const { container } = render(<App />);
  expect(screen.getByText("Loading…")).toBeTruthy();
  await screen.findByText("5 photos across 2 rides");
  expect(fetch).toHaveBeenCalledWith("/ragbrai/data/ragbrai.json");
  expect(map.fitBounds.mock.calls[0][0].toBBoxString()).toBe("-96,41,-91,43");
  for (const shape of ["star", "flag", "dot"]) {
    expect(container.querySelector(`.mk-${shape}`)).toBeTruthy();
  }
  expect(container.querySelector(".mk-badge").textContent).toBe("2");
  expect(photoIcon("#fffaaa", 102).options.html).toContain("99+");
  const [west, east] = screen.getAllByRole("checkbox");
  fireEvent.click(west);
  expect(screen.queryByText("Lunch")).toBeNull();
  fireEvent.click(west);
  fireEvent.click(screen.getAllByTitle("Show only this year")[0]);
  expect(east.checked).toBe(false);
  fireEvent.click(screen.getByTitle("Show all years"));
  expect(east.checked).toBe(true);
  fireEvent.click(screen.getByText("Lunch"));
  expect(screen.queryByRole("dialog")).toBeNull();
  fireEvent.click(screen.getByText("1 photo"));
  expect(screen.getByText("2024 · along the ride")).toBeTruthy();
  expect(screen.queryByLabelText("Next")).toBeNull();
  fireEvent.click(screen.getByRole("dialog"));
  fireEvent.click(screen.getByText("2 photos"));
  expect(screen.getByText("2025 · along the ride")).toBeTruthy();
  fireEvent.click(screen.getByLabelText("Close"));
  fireEvent.click(screen.getByText("Start"));
  expect(screen.getByText("2024 · overnight")).toBeTruthy();
  expect(container.querySelector("figcaption").textContent).toContain("2024");
  fireEvent.click(screen.getByLabelText("Previous"));
  expect(screen.getByText("unknown")).toBeTruthy();
  fireEvent.click(screen.getByLabelText("Next"));
  expect(container.querySelector("figure img").getAttribute("src")).toBe("large-0.jpg");
  fireEvent.click(container.querySelectorAll(".thumb")[1]);
  expect(screen.getByText("2 / 2")).toBeTruthy();
  fireEvent.keyDown(window, { key: "ArrowRight" });
  expect(screen.getByText("1 / 2")).toBeTruthy();
  fireEvent.keyDown(window, { key: "ArrowLeft" });
  expect(screen.getByText("2 / 2")).toBeTruthy();
  fireEvent.keyDown(window, { key: "Escape" });
  expect(screen.queryByRole("dialog")).toBeNull();
});

test("empty photo groups have no dialog", () => {
  render(<Gallery group={{ photos: [] }} onClose={vi.fn()} />);
  expect(screen.queryByRole("dialog")).toBeNull();
});
