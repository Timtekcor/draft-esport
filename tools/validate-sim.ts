import { runCriteria } from "@draft/sim";
const N = Number(process.argv[2] ?? 10000);
const t0 = performance.now();
const res = runCriteria(N);
const ms = performance.now() - t0;
for (const c of res) console.log(`${c.ok ? "OK " : "KO "} ${c.id.padEnd(4)} ${c.label.padEnd(40)} ${c.value.toFixed(3)}  [${c.min} - ${c.max}]`);
console.log(`${res.length * N} matchs en ${(ms / 1000).toFixed(1)} s (${(ms / (res.length * N)).toFixed(3)} ms/match)`);
if (res.some((c) => !c.ok)) process.exit(1);
