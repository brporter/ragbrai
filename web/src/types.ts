// Mirrors the schema emitted by SiteBuilder → web/public/data/ragbrai.json

export type TownType = "overnight" | "meeting" | "passthrough";

export interface PhotoRef {
  id: string;
  thumb: string;
  large: string;
  time?: string;
}

export interface TownMarker {
  id: string;
  name: string;
  type: TownType;
  lat: number;
  lng: number;
  day: number;
  photos: PhotoRef[];
}

export interface ClusterMarker {
  id: string;
  lat: number;
  lng: number;
  count: number;
  photos: PhotoRef[];
}

export interface YearStats {
  photos: number;
  placed: number;
  inTowns: number;
  inClusters: number;
  noGps: number;
  noDate: number;
}

export interface YearData {
  year: number;
  name: string;
  color: string;
  ridden: boolean;
  towns: TownMarker[];
  clusters: ClusterMarker[];
  stats: YearStats;
}

export interface SiteData {
  generatedAt: string;
  bounds: [[number, number], [number, number]]; // [[minLat,minLng],[maxLat,maxLng]]
  years: YearData[];
}

// A unified "something clickable that has photos" passed to the gallery.
export interface PhotoGroup {
  title: string;
  subtitle?: string;
  color: string;
  photos: PhotoRef[];
}
