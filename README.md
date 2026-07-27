# RAGBRAI Photo Story

An interactive map of my RAGBRAI rides across Iowa, with photographs placed on
the map where they were taken. Each year has its own color derived from that
year's RAGBRAI logo; towns are marked (★ overnight, ⚑ meeting, ● pass-through),
and clicking a marker opens a gallery of the photos taken there.

The site is **fully static**: a .NET preprocessor bakes all the photo/town data
into a single JSON file plus resized web images, and a React + Leaflet frontend
reads that JSON at runtime. Nothing is computed on a server.

```
┌────────────┐   sitebuilder (.NET)   ┌──────────────────────┐   Vite build   ┌──────────┐
│ your photos │ ────────────────────▶ │ web/public/           │ ─────────────▶ │ dist/    │
│ (HEIC/JPG)  │  EXIF+GPS, vips,      │   data/ragbrai.json   │  React+Leaflet │ (static  │
│             │  cluster, JSON        │   photos/<year>/*.jpg  │                │  hosting)│
└────────────┘                        └──────────────────────┘                └──────────┘
```

## Repository layout

| Path | What it is |
|---|---|
| `RagbraiCore/` | Shared .NET library: config models, EXIF/GPS metadata reader, file helpers, progress bar. |
| `RagbraiSorter/` | The `ragbrai-sort` CLI — copies photos into `RAGBRAI_<year>/` folders by EXIF date (NativeAOT). See its section below. |
| `SiteBuilder/` | The `sitebuilder` CLI — turns a photo library into `ragbrai.json` + web images. |
| `web/` | React + TypeScript + Leaflet frontend (Vite). |
| `data/site-config.json` | Per-year colors, clustering radii, image sizes, EXIF-strip flag. |
| `data/towns.json` | Overnight/meeting/pass-through towns per year, with coordinates. |

## Prerequisites

- **.NET 10 SDK** (`dotnet`).
- **libvips** — SiteBuilder shells out to the `vips` CLI for HEIC/JPEG→web-JPEG
  conversion (auto-orients portrait photos, resizes, converts to sRGB, strips
  metadata). Install with `brew install vips` (macOS) or `apt install libvips-tools`
  with HEIF support (Linux). This is cross-platform — nothing here is macOS-only.
- **Node 18+** for the frontend.

## Build the site

Run everything from the repository root.

### 1. Preprocess the photo library

```sh
dotnet run -c Release --project SiteBuilder -- "<your-photos-dir>"
# e.g. "~/Library/CloudStorage/OneDrive-Personal/RAGBRAI"
```

This reads (never modifies) every photo, extracts GPS + capture date, converts
HEIC/etc. to web JPEGs under `web/public/photos/<year>/`, assigns each photo to a
town or a consolidated cluster, and writes `web/public/data/ragbrai.json`. It is
**parallel, idempotent** (re-runs skip existing derivatives) and prints a
per-year summary.

Useful flags: `--limit <n>` (process a subset), `--no-images` (rebuild JSON
only), `-j <n>` (worker count), `--out`/`--data`/`--windows` (path overrides),
`--help`.

> First run over a cloud-synced library (OneDrive/iCloud): make sure the files
> are downloaded locally ("Always keep on this device") so metadata reads don't
> stall on dataless placeholders.

### 2. Run / build the frontend

```sh
cd web
npm install
npm run dev       # http://localhost:5173  (development)
npm run build     # → web/dist  (static, deploy anywhere)
```

## How photos are placed

For each photo: read EXIF `DateTimeOriginal` (→ which year) and GPS
latitude/longitude. Then:

- Within `townRadiusMiles` of a town → attached to that **town** marker (no own marker).
- Otherwise → greedy-clustered with other nearby photos within
  `clusterRadiusMiles` into one **camera** marker at the group's center.

Off-route photos are placed by the same rules. Photos without GPS can't be
placed and are counted in the summary. Identical photos (same bytes) dedupe to a
single entry. Web JPEGs have EXIF (incl. GPS) stripped by default — coordinates
live only in `ragbrai.json`, which you control.

Per-year colors (from each year's logo): 2019 barn-red `#C0392B`, 2022 teal
`#17A2B8`, 2023 gold `#D4AF37`, 2025 royal-blue `#1F6FEB`, 2026 green `#2E9E44`.
Adjust any of this in `data/site-config.json`.

## Why static (and when it wouldn't be)

Everything is pre-computed, so a static host is ideal. A dynamic backend would
only be worth it for: browser photo uploads processed server-side; private /
authenticated galleries; on-the-fly image resizing/tiling for a much larger
library; live features (tracking during an active ride, comments, view counts);
or on-demand reverse-geocoding. None are needed here.

---

## `ragbrai-sort` (the original sorter)

A separate NativeAOT CLI that copies photos into per-year folders by EXIF date —
this is what organized the source library `SiteBuilder` consumes.

```sh
dotnet run -c Release --project RagbraiSorter -- <source-dir> <output-dir>
# NativeAOT single binary:
dotnet publish -c Release -r osx-arm64 --project RagbraiSorter
```

Read-only on sources, copies (never moves), idempotent, parallel. RAGBRAI date
windows live in `RagbraiSorter/ragbrai-config.json`.
