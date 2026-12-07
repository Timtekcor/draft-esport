import { useEffect, useRef, useState } from "react";
import type { MatchResult, SimTeam, RoundEvent, Side } from "@draft/sim";

type P = [number, number];
// Citadelle: original map. T spawn south, CT spawn north, sites A (west) and B (east).
const WALLS: [number, number, number, number][] = [[0, 0, 100, 3], [0, 97, 100, 3], [0, 0, 3, 100], [97, 0, 3, 100], [36, 14, 10, 26], [56, 14, 10, 22], [10, 46, 22, 8], [68, 50, 22, 8], [40, 58, 20, 10], [14, 70, 14, 8], [74, 72, 12, 8]];
const T_PATH: Record<"A" | "B", P[]> = { A: [[50, 90], [34, 80], [30, 62], [24, 40], [22, 26]], B: [[50, 90], [66, 82], [72, 66], [78, 44], [78, 28]] };
const CT_HOLD: P[] = [[16, 20], [28, 30], [50, 44], [84, 20], [70, 30]];
const CT_SPAWN: P = [50, 8];

const lerp = (a: P, b: P, t: number): P => [a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t];
function along(path: P[], t: number): P {
  const seg = Math.min(path.length - 2, Math.floor(t * (path.length - 1)));
  return lerp(path[seg]!, path[seg + 1]!, t * (path.length - 1) - seg);
}

function positions(r: RoundEvent, side: Side, t: number): P[] {
  const isCT = r.ctSide === side;
  const site: "A" | "B" = r.n % 3 === 0 ? "A" : r.n % 3 === 1 ? "B" : r.kills.length % 2 ? "A" : "B";
  return [0, 1, 2, 3, 4].map((i) => {
    if (isCT) return lerp(CT_SPAWN, CT_HOLD[i]!, Math.min(1, t * 3));
    const off = (i - 2) * 2.2;
    const p = along(T_PATH[site], Math.min(1, t * 1.25));
    return [p[0] + off, p[1] + Math.abs(off)];
  });
}

const BUY: Record<string, string> = { pistol: "Pistol", full: "Achat complet", force: "Force-buy", eco: "Eco" };

export function Radar({ me, opp, result, onDone }: { me: SimTeam; opp: SimTeam; result: MatchResult; onDone: () => void }) {
  const ref = useRef<HTMLCanvasElement>(null);
  const [round, setRound] = useState(0);
  const [speed, setSpeed] = useState(1);
  const [feed, setFeed] = useState<string[]>([]);
  const r = result.rounds[round]!;
  const finished = round >= result.rounds.length - 1;

  useEffect(() => {
    const cv = ref.current; if (!cv) return;
    const ctx = cv.getContext("2d")!;
    const dur = 2600 / speed;
    let start = 0, raf = 0, shown = 0;
    const killAt = (k: number) => 0.3 + (0.62 * (k + 1)) / r.kills.length;
    setFeed([]);
    const resolve = (v: string) => { const d = document.createElement("i"); d.style.color = `var(${v})`; cv.parentElement!.appendChild(d); const c = getComputedStyle(d).color; d.remove(); return c; };
    const col = { floor: resolve("--radar-floor"), wall: resolve("--radar-wall"), A: "#2f7de1", B: "#e0a030", text: resolve("--ink") };
    const draw = (now: number) => {
      if (!start) start = now;
      const t = Math.min(1, (now - start) / dur);
      const W = cv.clientWidth, H = cv.clientHeight, dpr = window.devicePixelRatio || 1;
      if (cv.width !== W * dpr) { cv.width = W * dpr; cv.height = H * dpr; }
      ctx.setTransform((W * dpr) / 100, 0, 0, (H * dpr) / 100, 0, 0);
      ctx.fillStyle = col.floor; ctx.fillRect(0, 0, 100, 100);
      ctx.fillStyle = col.wall; for (const [x, y, w, h] of WALLS) ctx.fillRect(x, y, w, h);
      ctx.font = "bold 6px Rajdhani, sans-serif"; ctx.fillStyle = col.text; ctx.globalAlpha = 0.35;
      ctx.fillText("A", 19, 25); ctx.fillText("B", 82, 25); ctx.globalAlpha = 1;
      const dead = new Map<string, P>();
      const pos = { A: positions(r, "A", t), B: positions(r, "B", t) };
      r.kills.forEach((k, idx) => {
        const at = killAt(idx);
        if (t >= at) {
          const key = `${k.victim.side}${k.victim.idx}`;
          dead.set(key, pos[k.victim.side][k.victim.idx]!);
          if (t - at < 0.08) { // tracer
            const a = pos[k.killer.side][k.killer.idx]!, b = pos[k.victim.side][k.victim.idx]!;
            ctx.strokeStyle = col.text; ctx.lineWidth = 0.4; ctx.beginPath(); ctx.moveTo(a[0], a[1]); ctx.lineTo(b[0], b[1]); ctx.stroke();
          }
        }
      });
      for (const side of ["A", "B"] as Side[]) {
        const color = r.ctSide === side ? col.A : col.B;
        pos[side].forEach((p, i) => {
          const d = dead.get(`${side}${i}`);
          if (d) { ctx.strokeStyle = color; ctx.lineWidth = 0.6; ctx.beginPath(); ctx.moveTo(d[0] - 1.4, d[1] - 1.4); ctx.lineTo(d[0] + 1.4, d[1] + 1.4); ctx.moveTo(d[0] + 1.4, d[1] - 1.4); ctx.lineTo(d[0] - 1.4, d[1] + 1.4); ctx.stroke(); return; }
          ctx.fillStyle = color; ctx.beginPath(); ctx.arc(p[0], p[1], 1.9, 0, Math.PI * 2); ctx.fill();
          ctx.fillStyle = "#fff"; ctx.font = "bold 2.4px Inter, sans-serif"; ctx.textAlign = "center"; ctx.fillText(String(i + 1), p[0], p[1] + 0.9); ctx.textAlign = "start";
        });
      }
      const n = r.kills.filter((_, i) => t >= killAt(i)).length;
      if (n !== shown) {
        shown = n;
        setFeed(r.kills.slice(0, n).map((k) => {
          const kt = k.killer.side === "A" ? me : opp, vt = k.victim.side === "A" ? me : opp;
          return `${kt.players[k.killer.idx]!.pseudo} ▸ ${vt.players[k.victim.idx]!.pseudo}${k.clutch ? " · clutch" : ""}`;
        }).slice(-5));
      }
      if (t < 1) raf = requestAnimationFrame(draw);
      else if (round < result.rounds.length - 1) setTimeout(() => setRound((x) => x + 1), 500 / speed);
    };
    raf = requestAnimationFrame(draw);
    return () => cancelAnimationFrame(raf);
  }, [round, speed]); // eslint-disable-line react-hooks/exhaustive-deps

  const prev = result.rounds[round - 1];
  return (
    <section className="match">
      <header className="scorebar">
        <div className="sb-team"><span className={`side ${r.ctSide === "A" ? "ct" : "t"}`}>{r.ctSide === "A" ? "CT" : "T"}</span><b>{me.name}</b><small>{BUY[r.buyA]} · {r.moneyA.toLocaleString("fr-FR")} $</small></div>
        <div className="sb-score"><b>{prev?.scoreA ?? 0}</b><span>Round {r.n}{r.overtime ? " · prolongation" : ""}</span><b>{prev?.scoreB ?? 0}</b></div>
        <div className="sb-team right"><span className={`side ${r.ctSide === "B" ? "ct" : "t"}`}>{r.ctSide === "B" ? "CT" : "T"}</span><b>{opp.name}</b><small>{BUY[r.buyB]} · {r.moneyB.toLocaleString("fr-FR")} $</small></div>
      </header>
      <div className="radar-wrap">
        <canvas ref={ref} className="radar" aria-label={`Radar de Citadelle, round ${r.n}`} />
        <ol className="feed" aria-live="polite">{feed.map((f, i) => <li key={i}>{f}</li>)}</ol>
      </div>
      <div className="controls">
        {[1, 2, 4].map((s) => <button key={s} className={speed === s ? "on" : ""} onClick={() => setSpeed(s)}>×{s}</button>)}
        <button onClick={onDone}>{finished ? "Voir le résultat" : "Passer au résultat"}</button>
      </div>
    </section>
  );
}
