import type { PlayerCard, StaffCard } from "@draft/data";

const TEAM_HUE: Record<string, number> = { Nordwind: 205, "Volga Wolves": 0, Solaris: 38, Kitsune: 330, "Southern Cross": 160, Arcadia: 265, "Iron Bears": 20, Condor: 110 };
const FLAG: Record<string, string> = { France: "FR", Allemagne: "DE", Danemark: "DK", Suède: "SE", Russie: "RU", Ukraine: "UA", Kazakhstan: "KZ", Brésil: "BR", USA: "US", Canada: "CA", Chine: "CN", Mongolie: "MN", Australie: "AU" };
const ROLE_SHORT: Record<string, string> = { Entry: "ENT", AWPer: "AWP", Support: "SUP", Lurker: "LRK", IGL: "IGL" };

/** Original portrait: headset silhouette tinted by team colour, seeded by the card id. */
function Portrait({ id, team }: { id: string; team: string }) {
  const h = TEAM_HUE[team] ?? 200, n = Number(id.slice(1));
  const hair = n % 3;
  return (
    <svg viewBox="0 0 100 80" className="portrait" aria-hidden="true">
      <defs><linearGradient id={`g${id}`} x1="0" y1="0" x2="0" y2="1"><stop offset="0" stopColor={`hsl(${h} 60% 55%)`} /><stop offset="1" stopColor={`hsl(${h} 55% 28%)`} /></linearGradient></defs>
      <path d="M18 80c2-20 14-28 32-28s30 8 32 28z" fill={`url(#g${id})`} />
      <circle cx="50" cy="34" r="17" fill="var(--skin)" />
      {hair === 0 && <path d="M33 30c0-12 8-18 17-18s17 6 17 18c-5-6-11-8-17-8s-12 2-17 8z" fill="#2a2a2a" />}
      {hair === 1 && <path d="M33 32c-1-14 7-21 17-21s19 7 17 21l-4-6-13 2-13-2z" fill="#6b4a2b" />}
      {hair === 2 && <path d="M34 27c3-9 9-13 16-13s13 4 16 13c-10-3-22-3-32 0z" fill="#c9b27a" />}
      <path d="M30 36a20 20 0 0 1 40 0" fill="none" stroke="#111" strokeWidth="4" />
      <rect x="26" y="32" width="8" height="13" rx="3" fill="#111" /><rect x="66" y="32" width="8" height="13" rx="3" fill="#111" />
      <path d="M70 44q-4 9-14 9" fill="none" stroke="#111" strokeWidth="2" />
    </svg>
  );
}

export function Card({ card, size = "m", note, onClick, dim }: { card: PlayerCard; size?: "s" | "m" | "l"; note?: string; onClick?: () => void; dim?: boolean }) {
  const stats: [string, number][] = [["AIM", card.AIM], ["REF", card.REFLEX], ["UTL", card.UTILITY], ["SNS", card.GAMESENSE], ["CLU", card.CLUTCH], ["LEA", card.LEADERSHIP]];
  const Tag = onClick ? "button" : "div";
  const face = (
    <Tag className={`card r-${card.rarity} s-${size}${dim ? " dim" : ""}`} onClick={onClick} aria-label={`${card.pseudo}, ${card.role}, note ${card.ovr}`}>
      <div className="c-top"><b className="ovr">{card.ovr}</b><span className="role">{ROLE_SHORT[card.role]}</span><span className="flag">{FLAG[card.nation] ?? card.nation.slice(0, 2)}</span></div>
      <Portrait id={card.id} team={card.team} />
      <div className="c-name">{card.pseudo}</div>
      {size !== "s" && <div className="c-stats">{stats.map(([k, v]) => <span key={k}><b>{v}</b> {k}</span>)}</div>}
      <div className="c-team">{card.team}</div>
    </Tag>
  );
  return note ? <div className="card-wrap">{face}<div className="c-note">{note}</div></div> : face;
}

export function StaffChip({ s, onClick, empty }: { s?: StaffCard; onClick?: () => void; empty?: string }) {
  return (
    <button className={`staff ${s ? `r-${s.rarity}` : "empty"}`} onClick={onClick}>
      <small>{s ? s.type : empty}</small>
      <b>{s ? s.nom : "Emplacement libre"}</b>
      {s && <span>+{s.bonus}{s.type === "Coach" ? ` · ${s.style}` : ""}</span>}
    </button>
  );
}
