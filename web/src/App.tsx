import { useEffect, useMemo, useState } from "react";
import type { SiteData, PhotoGroup } from "./types";
import MapView from "./components/MapView";
import Legend from "./components/Legend";
import Gallery from "./components/Gallery";

export default function App() {
  const [data, setData] = useState<SiteData | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [visible, setVisible] = useState<Set<number>>(new Set());
  const [group, setGroup] = useState<PhotoGroup | null>(null);

  useEffect(() => {
    fetch(`${import.meta.env.BASE_URL}data/ragbrai.json`)
      .then((r) => {
        if (!r.ok) throw new Error(`HTTP ${r.status}`);
        return r.json();
      })
      .then((d: SiteData) => {
        setData(d);
        setVisible(new Set(d.years.map((y) => y.year)));
      })
      .catch((e) => setError(String(e)));
  }, []);

  const totalPhotos = useMemo(
    () => (data ? data.years.reduce((n, y) => n + y.stats.placed, 0) : 0),
    [data]
  );

  if (error)
    return (
      <div className="splash">
        <h1>RAGBRAI Photo Map</h1>
        <p className="err">Could not load data: {error}</p>
        <p>Run the SiteBuilder pipeline to generate <code>public/data/ragbrai.json</code>.</p>
      </div>
    );

  if (!data) return <div className="splash"><h1>RAGBRAI Photo Map</h1><p>Loading…</p></div>;

  const toggle = (year: number) =>
    setVisible((prev) => {
      const next = new Set(prev);
      next.has(year) ? next.delete(year) : next.add(year);
      return next;
    });
  const only = (year: number) => setVisible(new Set([year]));
  const all = () => setVisible(new Set(data.years.map((y) => y.year)));

  return (
    <div className="app">
      <MapView data={data} visible={visible} onOpen={setGroup} />
      <Legend years={data.years} visible={visible} onToggle={toggle} onOnly={only} onAll={all} />
      <div className="attribution-badge">
        {totalPhotos.toLocaleString()} photos across {data.years.length} rides
      </div>
      {group && <Gallery group={group} onClose={() => setGroup(null)} />}
    </div>
  );
}
