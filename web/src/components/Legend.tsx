import type { YearData } from "../types";

interface Props {
  years: YearData[];
  visible: Set<number>;
  onToggle: (year: number) => void;
  onOnly: (year: number) => void;
  onAll: () => void;
}

export default function Legend({ years, visible, onToggle, onOnly, onAll }: Props) {
  return (
    <div className="legend">
      <div className="legend-head">
        <strong>RAGBRAI</strong>
        <button className="legend-all" onClick={onAll} title="Show all years">all</button>
      </div>

      <ul className="legend-years">
        {years.map((y) => {
          const on = visible.has(y.year);
          const total = y.stats.placed;
          return (
            <li key={y.year} className={on ? "" : "off"}>
              <label>
                <input type="checkbox" checked={on} onChange={() => onToggle(y.year)} />
                <span className="legend-swatch" style={{ background: y.color }} />
                <span className="legend-year">{y.year}</span>
                <span className="legend-name">{y.name}</span>
              </label>
              <button className="legend-only" onClick={() => onOnly(y.year)} title="Show only this year">
                {total} 📷
              </button>
            </li>
          );
        })}
      </ul>

      <div className="legend-key">
        <span className="key-item"><svg width="16" height="16" viewBox="0 0 24 24"><path d="M12 1.6l3.09 6.26 6.91 1-5 4.87 1.18 6.88L12 17.27l-6.18 3.25L7 13.64l-5-4.87 6.91-1z" fill="#666"/></svg> overnight</span>
        <span className="key-item"><svg width="14" height="16" viewBox="0 0 26 30"><line x1="4" y1="2" x2="4" y2="28" stroke="#333" strokeWidth="2"/><path d="M4 3 L22 3 L18 9 L22 15 L4 15 Z" fill="#666"/></svg> meeting</span>
        <span className="key-item"><span className="key-dot" /> pass-through</span>
        <span className="key-item"><span className="key-cam">📷</span> photos</span>
      </div>
    </div>
  );
}
