import * as G from "../packages/sim/src/v3/geo.js";
const chk: [string, G.Vec, G.Vec][] = [["longAWP->doorsT", [17, 30], [20, 69]], ["midAWP->midDoorsT", [50, 21], [50, 49]], ["midAWP->topmid", [50, 21], [50, 81]], ["ramp->short", [37, 24], [37, 41]], ["bDoors->doorsT", [86, 30], [85, 42]], ["pit->longmid", [8, 38], [17, 55]]];
for (const [n, a, b] of chk) console.log(n, G.losStatic(a, b), G.isOpen(...a), G.isOpen(...b));
let seen = 0, tot = 0;
for (let tx = 39; tx < 61; tx += 1) for (let ty = 86.5; ty < 95; ty += 1.5) for (let cx = 39; cx < 65; cx += 1) for (let cy = 4.5; cy < 15; cy += 1.5) { tot++; if (G.losStatic([tx, ty], [cx, cy])) seen++; }
console.log("spawn-spawn LOS pairs", seen, "/", tot);
const pairs: [string, G.Vec, G.Vec][] = [["bDoorsClose->upperTun",[86,30],[85,80]],["bDoorsClose->lowerTun",[86,30],[85,62]],["court->siteB",[41,38],[81,31]],["midCT->bConn",[52,33],[74,29]]];
for (const [n,a,b] of pairs) console.log(n, G.losStatic(a,b), G.isOpen(...a), G.isOpen(...b), G.walkDist?.(a,b));
