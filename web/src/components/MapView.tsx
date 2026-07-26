import { useEffect } from "react";
import { MapContainer, TileLayer, Marker, Tooltip, useMap } from "react-leaflet";
import L from "leaflet";
import type { SiteData, YearData, PhotoGroup } from "../types";
import { townIcon, photoIcon } from "../icons";

interface Props {
  data: SiteData;
  visible: Set<number>;
  onOpen: (group: PhotoGroup) => void;
}

function FitBounds({ bounds }: { bounds: SiteData["bounds"] }) {
  const map = useMap();
  useEffect(() => {
    const b = L.latLngBounds(bounds[0], bounds[1]);
    if (b.isValid()) map.fitBounds(b, { padding: [40, 40] });
  }, [map, bounds]);
  return null;
}

function YearLayer({ year, onOpen }: { year: YearData; onOpen: (g: PhotoGroup) => void }) {
  return (
    <>
      {/* Town markers */}
      {year.towns.map((t) => (
        <Marker
          key={t.id}
          position={[t.lat, t.lng]}
          icon={townIcon(t.type, year.color)}
          zIndexOffset={t.type === "overnight" ? 500 : t.type === "meeting" ? 300 : 100}
          eventHandlers={{
            click: () => {
              if (t.photos.length > 0)
                onOpen({
                  title: t.name,
                  subtitle: `${year.year} · ${t.type}`,
                  color: year.color,
                  photos: t.photos,
                });
            },
          }}
        >
          <Tooltip direction="top" offset={[0, -10]}>
            <strong>{t.name}</strong> <span className="tt-type">{t.type}</span>
            {t.photos.length > 0 && <span className="tt-count"> · {t.photos.length} 📷</span>}
          </Tooltip>
        </Marker>
      ))}

      {/* Photo cluster markers */}
      {year.clusters.map((c) => (
        <Marker
          key={c.id}
          position={[c.lat, c.lng]}
          icon={photoIcon(year.color, c.count)}
          zIndexOffset={700}
          eventHandlers={{
            click: () =>
              onOpen({
                title: `${c.count} photo${c.count === 1 ? "" : "s"}`,
                subtitle: `${year.year} · along the ride`,
                color: year.color,
                photos: c.photos,
              }),
          }}
        >
          <Tooltip direction="top" offset={[0, -14]}>
            {c.count} photo{c.count === 1 ? "" : "s"}
          </Tooltip>
        </Marker>
      ))}
    </>
  );
}

export default function MapView({ data, visible, onOpen }: Props) {
  return (
    <MapContainer
      className="map"
      center={[42.0, -93.5]}
      zoom={7}
      scrollWheelZoom
      preferCanvas
    >
      <TileLayer
        attribution='&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a> contributors'
        url="https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png"
        maxZoom={19}
      />
      <FitBounds bounds={data.bounds} />
      {data.years
        .filter((y) => visible.has(y.year))
        .map((y) => (
          <YearLayer key={y.year} year={y} onOpen={onOpen} />
        ))}
    </MapContainer>
  );
}
