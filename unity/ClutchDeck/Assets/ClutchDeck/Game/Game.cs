// ClutchDeck slice 0.3: a broadcast-style CS match played by the v3 engine, with the French caster and in-round calls.
// The whole game is built at launch (no scene objects needed). "-autoplay" on the command line runs a short spectator
// match at x4, saves screenshots next to the exe (autoplay/), logs "AUTOPLAY DONE" and quits.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ClutchDeck.Sim;
using ClutchDeck.Sim.V3;
using EvType = ClutchDeck.Sim.V3.EvType;
using Site = ClutchDeck.Sim.V3.Site;
using UnityEngine;

namespace ClutchDeck.Game
{
    public enum Phase { Menu, PreRound, Live, PostRound, End }

    public sealed partial class Game : MonoBehaviour
    {
        public static Game I;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (I != null) return;
            var go = new GameObject("ClutchDeck"); DontDestroyOnLoad(go); go.AddComponent<Game>();
        }

        // ---- world
        WorldMap map; Fx fx; BroadcastCam cam; Light sun; Transform actorsRoot;
        readonly Actor[] actors = new Actor[10];

        // ---- match
        public MatchFlow Flow; public Phase Phase = Phase.Menu;
        RoundPlayback pb; Loadout[][] loadouts; string tStratId, ctSetupId; TStrat tStrat; CtSetupDef ctSetup; Buy[] buys = new Buy[2];
        public float SimT; public float Speed = 1f; public bool Paused; public bool Spectator;
        float phaseTimer; bool planted; Vector3 bombPos; int defuser = -1;
        readonly HashSet<Ev3> plantAnimStarted = new HashSet<Ev3>();
        Vector3 eventFocus; float eventFocusUntil = -1;

        // ---- autoplay test
        bool autoplay; string shotDir; int shots; float nextShotT;

        void Awake()
        {
            I = this;
            autoplay = Environment.GetCommandLineArgs().Any(a => a == "-autoplay");
            Application.targetFrameRate = 120;
            QualitySettings.vSyncCount = 1;
            BuildWorld();
            if (autoplay)
            {
                shotDir = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "autoplay");
                Directory.CreateDirectory(shotDir);
                Spectator = true; Speed = 4f;
                var names = MatchFlow.TeamNames;
                StartMatch(names[0], names[1], 2);
            }
        }

        void BuildWorld()
        {
            map = WorldMap.Build(transform);
            fx = new Fx(transform);
            actorsRoot = new GameObject("Players").transform; actorsRoot.SetParent(transform, false);
            cam = BroadcastCam.Create(transform);
            var north = (map.W(0, 0) - map.W(0, 1)); north.y = 0; north.Normalize();
            cam.BaseYaw = Mathf.Atan2(north.x, north.z) * Mathf.Rad2Deg;
            cam.WantYaw = cam.BaseYaw; cam.WantFocus = map.Center; cam.WantDist = 110; cam.WantPitch = 68;
            // light: warm late-afternoon sun, cool sky ambient
            sun = new GameObject("Sun").AddComponent<Light>(); sun.transform.SetParent(transform, false);
            sun.type = LightType.Directional; sun.color = new Color(1f, 0.93f, 0.82f); sun.intensity = 1.35f;
            sun.shadows = LightShadows.Soft; sun.shadowStrength = 0.8f;
            sun.transform.rotation = Quaternion.Euler(48f, cam.BaseYaw + 35f, 0);
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.62f, 0.7f, 0.82f);
            RenderSettings.ambientEquatorColor = new Color(0.55f, 0.53f, 0.5f);
            RenderSettings.ambientGroundColor = new Color(0.32f, 0.29f, 0.26f);
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Linear; RenderSettings.fogColor = new Color(0.68f, 0.74f, 0.82f);
            RenderSettings.fogStartDistance = 120; RenderSettings.fogEndDistance = 420;
            QualitySettings.shadowDistance = 140;
            PostFx.Setup(cam.Cam, transform);
        }

        // ======================= match flow
        public void StartMatch(string teamA, string teamB, int half)
        {
            Flow = new MatchFlow(teamA, teamB, half, (uint)(Environment.TickCount & 0x7fffffff));
            Flow.Human = Side.A;
            killFeed.Clear(); castShown.Clear();
            EnterPreRound();
        }

        void EnterPreRound()
        {
            Phase = Phase.PreRound; phaseTimer = 0;
            fx.Clear(); planted = false; defuser = -1; plantAnimStarted.Clear();
            Side T = Flow.TSide, C = Flow.CtSide;
            buys[(int)T] = Flow.Recommend(T); buys[(int)C] = Flow.Recommend(C);
            var ai = Spectator ? new[] { Side.A, Side.B } : new[] { Flow.Human == Side.A ? Side.B : Side.A };
            tStrat = Flow.AiStrat(buys[(int)T]); ctSetup = Flow.AiSetup();
            tStratId = tStrat.Id; ctSetupId = ctSetup.Id;
            // show the round's players at their spawns while the staff picks
            SpawnActors(null);
            var tSpawn = map.W(Data.S["tSpawn"]); cam.Mode = CamMode.Auto;
            cam.WantFocus = Vector3.Lerp(map.Center, tSpawn, 0.2f); cam.WantDist = 105; cam.WantPitch = 66; cam.WantYaw = cam.BaseYaw;
        }

        public bool HumanPlays => !Spectator && Phase == Phase.PreRound;

        public void LaunchRound()
        {
            Side T = Flow.TSide, C = Flow.CtSide;
            tStrat = Data.TStrats.First(s => s.Id == tStratId); ctSetup = Data.CtSetups.First(s => s.Id == ctSetupId);
            if (!Spectator && Flow.Human == T && tStrat.Eco && buys[(int)T] == Buy.Full) { /* allowed: eco strat with full buy */ }
            loadouts = new Loadout[2][];
            loadouts[(int)T] = Flow.ApplyBuy(T, buys[(int)T]);
            loadouts[(int)C] = Flow.ApplyBuy(C, buys[(int)C]);
            uint seed = Flow.Seed + (uint)Flow.Round * 7919u;
            var inp = new RoundInput3
            {
                CtSide = C, TStrat = tStrat.Id, CtSetup = ctSetup.Id, Rng = new Rng(seed),
                Form = new[] { 0.0, 0.0 }, Tilt = new[] { Math.Min(1.5, Flow.Teams[0].LossStreak * 0.3), Math.Min(1.5, Flow.Teams[1].LossStreak * 0.3) },
                Boost = new[] { 0.0, 0.0 },
                Interactive = new[] { !Spectator && Flow.Human == Side.A, !Spectator && Flow.Human == Side.B },
                Policy = MatchFlow.AiPolicy, P = P3.Default,
            };
            for (int s = 0; s < 2; s++)
            {
                var t = Flow.Teams[s];
                inp.Teams[s] = new Team3 { Name = t.Name, Players = t.Players, BaseR = t.BaseR, CtPos = t.CtPos, Mental = 0 };
                inp.Loadout[s] = loadouts[s];
            }
            var round = new Round3(inp);
            var caster = new Caster(new CastContext
            {
                TeamNames = new[] { Flow.Teams[0].Name, Flow.Teams[1].Name }, Players = new[] { Flow.Teams[0].Players, Flow.Teams[1].Players },
                CtSide = C, Round = Flow.Round + 1, Score = (int[])Flow.Score.Clone(), TStrat = tStrat.Id, CtSetup = ctSetup.Id,
                EcoT = buys[(int)T] == Buy.Eco, EcoCT = buys[(int)C] == Buy.Eco,
                MatchPoint = Flow.MatchPointFor(Side.A) ? Side.A : Flow.MatchPointFor(Side.B) ? Side.B : (Side?)null, Seed = (int)seed,
            });
            pb = new RoundPlayback(round, caster);
            SimT = 0; Phase = Phase.Live; nextShotT = 20f;
            SpawnActors(loadouts);
            pb.Pull(4f);
            ApplyFrame(0, 1f);
            cam.Snap();
        }

        void SpawnActors(Loadout[][] lo)
        {
            foreach (var a in actors) if (a != null) Destroy(a.gameObject);
            Side T = Flow.TSide;
            for (int s = 0; s < 2; s++)
                for (int i = 0; i < 5; i++)
                {
                    bool att = (Side)s == T;
                    var w = lo != null ? lo[s][i].Weapon : Weapon.rifle;
                    var col = att ? Look.TeamCorsaires : Look.TeamSentinelles;
                    var a = Actor.Spawn(actorsRoot, att, (Side)s, i, Flow.Teams[s].Players[i].Pseudo, w, col);
                    var spot = att ? Data.S["tSpawn"] : Data.S["ctSpawn"];
                    a.transform.position = map.W(spot.X + (i - 2) * 1.6, spot.Y + (att ? 2 : -2));
                    var face = att ? map.W(spot.X, spot.Y - 5) - map.W(spot) : map.W(spot.X, spot.Y + 5) - map.W(spot);
                    a.transform.rotation = Quaternion.LookRotation(face.normalized, Vector3.up);
                    actors[s * 5 + i] = a;
                }
        }

        void Update()
        {
            float dt = Time.deltaTime;
            switch (Phase)
            {
                case Phase.PreRound:
                    phaseTimer += dt;
                    if ((Spectator || autoplay) && phaseTimer > (autoplay ? 0.5f : 2.5f)) LaunchRound();
                    break;
                case Phase.Live: TickLive(dt); break;
                case Phase.PostRound:
                    phaseTimer += dt;
                    SimT += dt * Speed; fx.Tick(SimT); ApplyFrame(SimT, dt);
                    if (phaseTimer > (autoplay ? 1.2f : 4.5f)) { if (Flow.Over) EnterEnd(); else EnterPreRound(); }
                    break;
                case Phase.End:
                    phaseTimer += dt;
                    if (autoplay && phaseTimer > 1.5f) { Shot("end"); Debug.Log($"AUTOPLAY DONE {Flow.Teams[0].Name} {Flow.Score[0]}-{Flow.Score[1]} {Flow.Teams[1].Name}"); Application.Quit(); }
                    break;
            }
            DriveCamera();
        }

        void TickLive(float dt)
        {
            pb.Pull(SimT + 4f);
            if (pb.Decision != null && SimT >= (float)pb.Decision.T)
            {
                SimT = (float)pb.Decision.T;
                if (autoplay || Spectator) pb.Answer(MatchFlow.AiPolicy(pb.Decision, Flow.Rng));
                // otherwise wait for the HUD buttons
            }
            else if (!Paused)
            {
                float next = SimT + dt * Speed;
                if (!pb.Done && pb.Decision == null) next = Mathf.Min(next, pb.LastT);
                if (pb.Decision != null) next = Mathf.Min(next, (float)pb.Decision.T);
                SimT = next;
            }
            // anticipate plant animations (the event fires when the 3.2 s plant ends)
            foreach (var e in pb.Upcoming(SimT, (float)Round3.PLANT_TIME))
                if (e.Type == EvType.plant && !plantAnimStarted.Contains(e)) { plantAnimStarted.Add(e); Act(Flow.TSide, e.By)?.Play(Anim.Plant, (float)(e.T - SimT)); }
            foreach (var e in pb.Due(SimT)) OnEvent(e);
            ApplyFrame(SimT, dt);
            fx.Tick(SimT);
            if (autoplay && SimT >= nextShotT) { Shot($"r{Flow.Round + 1:00}_{(int)SimT:000}"); nextShotT += 35f; }
            if (pb.Done && pb.EndT >= 0 && SimT >= pb.EndT) EndRound();
        }

        Actor Act(Side s, int i) => i >= 0 && i < 5 ? actors[(int)s * 5 + i] : null;

        void OnEvent(Ev3 e)
        {
            switch (e.Type)
            {
                case EvType.kill:
                {
                    var k = Act(e.KillerTeam, e.KillerIdx); var v = Act(e.VictimTeam, e.VictimIdx);
                    if (k != null && v != null)
                    {
                        k.Play(Anim.Fire);
                        fx.Shot(k.MuzzlePos, v.Chest, SimT, e.Weapon == Weapon.awp);
                        v.Die();
                        if (defuser == e.VictimIdx && e.VictimTeam == Flow.CtSide) defuser = -1;
                        Focus(v.transform.position, 2.5f);
                    }
                    AddKill(e);
                    break;
                }
                case EvType.util:
                {
                    var a = Act(e.Team, e.By);
                    a?.Play(Anim.Throw);
                    var from = a != null ? a.transform.position + Vector3.up * 1.7f : map.W(e.From) + Vector3.up * 1.7f;
                    fx.Throw(e.Util, from, map.W(e.At), SimT, (float)e.Land, P3.Default, WorldMap.Cell);
                    break;
                }
                case EvType.plant:
                    planted = true; bombPos = map.W(e.At);
                    fx.Plant(bombPos, SimT); Focus(bombPos, 3f);
                    feedNote = $"Bombe posée sur {e.Site}";
                    break;
                case EvType.call:
                    if (e.Tag == "defusing" && planted)
                    {
                        float best = 1e9f; defuser = -1;
                        for (int i = 0; i < 5; i++) { var a = Act(Flow.CtSide, i); if (a == null || !a.Alive) continue; float d = Vector3.Distance(a.transform.position, bombPos); if (d < best) { best = d; defuser = i; } }
                        if (defuser >= 0) Act(Flow.CtSide, defuser).Hold(Anim.Defuse, 10f);
                        Focus(bombPos, 3f);
                    }
                    calls.Add((SimT, e.Team, e.Text, e.Tag));
                    break;
                case EvType.defuse:
                    fx.Defused(); if (defuser >= 0) Act(Flow.CtSide, defuser)?.StopHold();
                    break;
                case EvType.end:
                    if (e.Reason == Reason3.bombe) fx.Explode(SimT);
                    break;
            }
        }

        void Focus(Vector3 p, float seconds) { eventFocus = p; eventFocusUntil = SimT + seconds; }

        void ApplyFrame(float t, float dt)
        {
            if (pb == null || pb.FrameT.Count == 0) return;
            int k = pb.FrameAt(t);
            var f0 = pb.Frames[k]; var f1 = k + 1 < pb.Frames.Count ? pb.Frames[k + 1] : f0;
            float t0 = pb.FrameT[k], t1 = k + 1 < pb.FrameT.Count ? pb.FrameT[k + 1] : t0 + 0.125f;
            float u = Mathf.Clamp01((t - t0) / Mathf.Max(0.001f, t1 - t0));
            for (int j = 0; j < 10; j++)
            {
                var a = actors[j]; if (a == null) continue;
                int o = j * 5;
                if (o + 4 >= f0.Length) continue;
                double x = f0[o] + (f1[o] - f0[o]) * u, y = f0[o + 1] + (f1[o + 1] - f0[o + 1]) * u;
                var pos = map.W(x, y);
                float spd = (map.W(f1[o], f1[o + 1]) - map.W(f0[o], f0[o + 1])).magnitude / Mathf.Max(0.05f, t1 - t0);
                if (!a.Alive) continue;
                var face = map.W(x + f1[o + 2], y + f1[o + 3]) - pos;
                a.Pose(pos, face, Paused ? 0 : spd, dt * Mathf.Max(1, Speed));
            }
        }

        void EndRound()
        {
            var o = pb.Round.Outcome;
            lastOutcome = o; lastWinnerName = Flow.Teams[(int)o.Winner].Name; lastWasCt = o.Winner == Flow.CtSide;
            Flow.ApplyOutcome(o, loadouts);
            Phase = Phase.PostRound; phaseTimer = 0;
            if (autoplay) Shot($"r{Flow.Round:00}_end");
        }

        void EnterEnd() { Phase = Phase.End; phaseTimer = 0; }

        // ======================= camera direction
        void DriveCamera()
        {
            if (Phase == Phase.Menu || Phase == Phase.End)
            {   // slow orbit over the map
                cam.Mode = CamMode.Overview;
                cam.WantFocus = map.Center; cam.WantDist = 95; cam.WantPitch = 50; cam.WantYaw = cam.BaseYaw + Time.time * 4f;
                return;
            }
            if (Phase == Phase.PreRound) return;
            if (cam.Mode == CamMode.Overview) { cam.WantFocus = map.Center; cam.WantDist = 112; cam.WantPitch = 72; cam.WantYaw = cam.BaseYaw; return; }
            if (cam.Mode == CamMode.Follow)
            {
                var a = actors[Mathf.Clamp(followIdx, 0, 9)];
                if (a == null || !a.Alive) { followIdx = NextAlive(followIdx); a = actors[followIdx]; }
                if (a != null) { cam.WantFocus = a.transform.position + Vector3.up * 1.2f; cam.WantDist = 9; cam.WantPitch = 38; cam.WantYaw = Mathf.Atan2(a.Face.x, a.Face.z) * Mathf.Rad2Deg; }
                return;
            }
            // Auto director
            cam.WantPitch = 54; cam.WantYaw = cam.BaseYaw;
            if (SimT < eventFocusUntil) { cam.WantFocus = eventFocus; cam.WantDist = 20; return; }
            Side T = Flow.TSide, C = Flow.CtSide;
            if (planted)
            {
                var c = Closest(C, bombPos, out float d);
                cam.WantFocus = c != null && d < 40 ? Vector3.Lerp(bombPos, c.transform.position, 0.4f) : bombPos;
                cam.WantDist = Mathf.Clamp(d * 0.8f + 16, 18, 34); return;
            }
            // closest T/CT pair = where the next fight happens
            float best = 1e9f; Actor bt = null, bc = null;
            for (int i = 0; i < 5; i++)
            {
                var t = Act(T, i); if (t == null || !t.Alive) continue;
                for (int j = 0; j < 5; j++) { var c = Act(C, j); if (c == null || !c.Alive) continue; float d = Vector3.Distance(t.transform.position, c.transform.position); if (d < best) { best = d; bt = t; bc = c; } }
            }
            if (bt == null) { cam.WantFocus = map.Center; cam.WantDist = 60; return; }
            if (best > 45)
            {   // nobody close yet: follow the attacking pack
                Vector3 sum = Vector3.zero; int n = 0;
                for (int i = 0; i < 5; i++) { var t = Act(T, i); if (t != null && t.Alive) { sum += t.transform.position; n++; } }
                cam.WantFocus = sum / Mathf.Max(1, n); cam.WantDist = 38; return;
            }
            cam.WantFocus = Vector3.Lerp(bt.transform.position, bc.transform.position, 0.4f);
            cam.WantDist = Mathf.Clamp(best * 0.9f + 14, 18, 40);
        }

        Actor Closest(Side s, Vector3 p, out float dist)
        {
            dist = 1e9f; Actor best = null;
            for (int i = 0; i < 5; i++) { var a = Act(s, i); if (a == null || !a.Alive) continue; float d = Vector3.Distance(a.transform.position, p); if (d < dist) { dist = d; best = a; } }
            return best;
        }

        int followIdx;
        int NextAlive(int from) { for (int k = 1; k <= 10; k++) { int j = (from + k) % 10; if (actors[j] != null && actors[j].Alive) return j; } return from; }

        void Shot(string name)
        {
            if (!autoplay || shots > 40) return;
            shots++;
            ScreenCapture.CaptureScreenshot(Path.Combine(shotDir, $"{shots:00}_{name}.png"));
        }
    }
}
