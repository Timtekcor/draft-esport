import { useEffect, useRef } from "react";
import { v2 } from "@draft/sim";

type Ev = v2.RoundEvent;
export const CT_COLOR = "#4a9cf0", T_COLOR = "#e8b040";

const SMOKE_S = 18, MOLLY_S = 7, FLASH_S = 0.6;

/** Where a player is at time t, from his move events (piecewise linear along the path). */
function posAt(moves: Extract<Ev, { type: "move" }>[], t: number, start: v2.Pt): v2.Pt {
  let cur = start;
  for (const m of moves) {
    if (m.t > t) break;
    const k = m.t1 <= m.t ? 1 : Math.min(1, (t - m.t) / (m.t1 - m.t));
    const segs = m.path.slice(1).map((p, i) => v2.dist(m.path[i]!, p));
    const total = segs.reduce((a, b) => a + b, 0);
    let d = total * k, i = 0;
    while (i < segs.length - 1 && d > segs[i]!) { d -= segs[i]!; i++; }
    const a = m.path[i]!, b = m.path[i + 1] ?? a, f = segs[i] ? d / segs[i]! : 1;
    cur = [a[0] + (b[0] - a[0]) * f, a[1] + (b[1] - a[1]) * f];
  }
  return cur;
}

export interface PlayerDot { team: v2.Side; idx: number; label: string }

/** CS-style tactical radar of Citadelle, drawn on a canvas. */
export function MapView({ events, t, ctSide, labels, tactic }: { events: Ev[]; t: number; ctSide: v2.Side; labels: Record<v2.Side, string[]>; tactic?: { pos: v2.CtPos[]; names: string[] } }) {
  const ref = useRef<HTMLCanvasElement>(null);
  useEffect(() => {
    const cv = ref.current;
    if (!cv) return;
    const S = cv.clientWidth * devicePixelRatio;
    if (cv.width !== S) { cv.width = S; cv.height = S; }
    const g = cv.getContext("2d")!;
    const k = S / 100;
    const P = (p: v2.Pt): [number, number] => [p[0] * k, p[1] * k];
    g.fillStyle = "#0d0f12"; g.fillRect(0, 0, S, S);
    // floor: outline then fill
    const corridor = (w: number, color: string) => {
      g.strokeStyle = color; g.lineCap = "round"; g.lineJoin = "round";
      for (const c of v2.CORRIDORS) {
        g.lineWidth = (c.w + w) * k;
        g.beginPath();
        c.path.forEach((n, i) => { const [x, y] = P(v2.NODES[n].p); if (i) g.lineTo(x, y); else g.moveTo(x, y); });
        g.stroke();
      }
    };
    const rect = (r: readonly number[], fill: string, stroke?: string) => {
      g.fillStyle = fill; g.fillRect(r[0]! * k, r[1]! * k, r[2]! * k, r[3]! * k);
      if (stroke) { g.strokeStyle = stroke; g.lineWidth = 0.35 * k; g.strokeRect(r[0]! * k, r[1]! * k, r[2]! * k, r[3]! * k); }
    };
    corridor(1.6, "#2a2f36");
    for (const s of Object.values(v2.SITES)) rect([s.rect[0] - 0.8, s.rect[1] - 0.8, s.rect[2] + 1.6, s.rect[3] + 1.6], "#2a2f36");
    rect([40, 3, 24, 9], "#2a2f36"); rect([40, 86, 22, 11], "#2a2f36");
    corridor(0, "#6a7079");
    for (const s of Object.values(v2.SITES)) rect(s.rect, "#737a83");
    rect([41, 4, 22, 7], "#5b6f8a"); rect([41, 87, 20, 9], "#8a7552");
    for (const [name, s] of Object.entries(v2.SITES)) {
      g.save(); g.setLineDash([0.8 * k, 0.6 * k]); rect(s.plant, "rgba(220,70,60,.18)", "rgba(240,90,80,.85)"); g.restore();
      for (const b of s.boxes) rect(b, "#3b4048", "#262a30");
      g.fillStyle = "rgba(255,255,255,.85)"; g.font = `700 ${7 * k}px Rajdhani, sans-serif`; g.textAlign = "center"; g.textBaseline = "middle";
      g.fillText(name, (s.plant[0] + s.plant[2] / 2) * k, (s.plant[1] + s.plant[3] / 2) * k);
    }
    g.font = `600 ${2.3 * k}px Inter, sans-serif`; g.fillStyle = "rgba(235,238,242,.72)";
    for (const [id, n] of Object.entries(v2.NODES)) if (!["aSite", "bSite"].includes(id)) g.fillText(n.label.toUpperCase(), n.p[0] * k, (n.p[1] + 4.2) * k);

    // utility
    for (const e of events) {
      if (e.type !== "util" || e.t > t) continue;
      const age = t - e.t;
      const [x, y] = P(e.at);
      if (e.kind === "smoke" && age < SMOKE_S) {
        const r = Math.min(1, age / 1.2) * 5.2 * k;
        g.fillStyle = `rgba(200,205,212,${age > SMOKE_S - 2 ? 0.75 * (SMOKE_S - age) / 2 : 0.75})`;
        g.beginPath(); g.arc(x, y, r, 0, 7); g.fill();
      } else if (e.kind === "molly" && age < MOLLY_S) {
        g.fillStyle = "rgba(240,110,30,.55)"; g.beginPath(); g.arc(x, y, 3.6 * k, 0, 7); g.fill();
      } else if (e.kind === "flash" && age < FLASH_S) {
        g.fillStyle = `rgba(255,255,255,${1 - age / FLASH_S})`; g.beginPath(); g.arc(x, y, (2 + age * 10) * k, 0, 7); g.fill();
      }
    }

    // bomb
    const plant = events.find((e): e is Extract<Ev, { type: "plant" }> => e.type === "plant" && e.t <= t);
    const defused = events.some((e) => e.type === "defuse" && e.t <= t);
    if (plant) {
      const [x, y] = P(plant.at);
      const on = defused || Math.floor(t * 2) % 2 === 0;
      g.fillStyle = defused ? "#4ad07a" : on ? "#ff4040" : "#7a1d1d";
      g.fillRect(x - 1.4 * k, y - 1 * k, 2.8 * k, 2 * k);
    }

    // players
    const dead = new Map<string, number>();
    for (const e of events) if (e.type === "kill" && e.t <= t) dead.set(`${e.victim.team}${e.victim.idx}`, e.t);
    const lastShot = events.filter((e): e is Extract<Ev, { type: "kill" }> => e.type === "kill" && e.t <= t && t - e.t < 0.5);
    const spawn = (team: v2.Side, i: number): v2.Pt => (team === ctSide ? [44 + i * 4, 7] : [42 + i * 4, 91]);
    const pos: Record<string, v2.Pt> = {};
    for (const team of ["A", "B"] as v2.Side[]) for (let i = 0; i < 5; i++) {
      const moves = events.filter((e): e is Extract<Ev, { type: "move" }> => e.type === "move" && e.team === team && e.idx === i);
      const d = dead.get(`${team}${i}`);
      const p = posAt(moves, d ?? t, spawn(team, i));
      const off = (i - 2) * 1.3;
      pos[`${team}${i}`] = [p[0] + off, p[1] + (i % 2 ? 1 : -1) * 0.8];
    }
    for (const s of lastShot) {
      const a = pos[`${s.killer.team}${s.killer.idx}`]!, b = pos[`${s.victim.team}${s.victim.idx}`]!;
      g.strokeStyle = "rgba(255,240,180,.9)"; g.lineWidth = 0.35 * k; g.beginPath(); g.moveTo(...P(a)); g.lineTo(...P(b)); g.stroke();
    }
    if (events.length || !tactic) for (const team of ["A", "B"] as v2.Side[]) for (let i = 0; i < 5; i++) {
      const [x, y] = P(pos[`${team}${i}`]!);
      const col = team === ctSide ? CT_COLOR : T_COLOR;
      if (dead.has(`${team}${i}`)) {
        g.strokeStyle = col; g.lineWidth = 0.5 * k; const r = 1.2 * k;
        g.beginPath(); g.moveTo(x - r, y - r); g.lineTo(x + r, y + r); g.moveTo(x + r, y - r); g.lineTo(x - r, y + r); g.stroke();
        continue;
      }
      g.fillStyle = col; g.strokeStyle = team === "A" ? "#fff" : "#111"; g.lineWidth = 0.45 * k;
      g.beginPath(); g.arc(x, y, 1.9 * k, 0, 7); g.fill(); g.stroke();
      g.fillStyle = "#0d0f12"; g.font = `700 ${2.1 * k}px Inter, sans-serif`; g.fillText(String(i + 1), x, y + 0.1 * k);
      g.fillStyle = "#fff"; g.font = `600 ${1.9 * k}px Inter, sans-serif`; g.fillText(labels[team][i] ?? "", x, y - 3 * k);
    }
    if (tactic) tactic.pos.forEach((p, i) => {
      const [x, y] = P(v2.NODES[v2.CT_POS[p].node].p);
      g.fillStyle = CT_COLOR; g.strokeStyle = "#fff"; g.lineWidth = 0.45 * k;
      g.beginPath(); g.arc(x, y - 2, 2.2 * k, 0, 7); g.fill(); g.stroke();
      g.fillStyle = "#0d0f12"; g.font = `700 ${2.3 * k}px Inter, sans-serif`; g.fillText(String(i + 1), x, y - 2 + 0.1 * k);
      g.fillStyle = "#fff"; g.font = `600 ${2.1 * k}px Inter, sans-serif`; g.fillText(tactic.names[i] ?? "", x, y - 2 - 3.4 * k);
    });
  });
  return <canvas ref={ref} className="radar" role="img" aria-label="Radar tactique de la carte Citadelle" />;
}
