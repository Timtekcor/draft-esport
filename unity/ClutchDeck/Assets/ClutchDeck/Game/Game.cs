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
using Util = ClutchDeck.Sim.V3.Util;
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
        bool autoplay; string shotDir; int shots;
        string pendShot; float pendAt = -1; bool pendFollow; readonly Dictionary<string, int> shotCount = new Dictionary<string, int>();
        readonly List<(float t, Util kind, Vector3 at)> lands = new List<(float, Util, Vector3)>(); bool closeupDone;

        void Awake()
        {
            I = this;
            autoplay = Environment.GetCommandLineArgs().Any(a => a == "-autoplay");
            Application.targetFrameRate = 120;
            Application.runInBackground = true;   // a broadcast keeps playing when the window loses focus (and the autoplay test must not pause)
            QualitySettings.vSyncCount = 1;
            BuildWorld();
            if (autoplay)
            {
                shotDir = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "autoplay");
                Directory.CreateDirectory(shotDir);
                Spectator = true; Speed = 4f; Highlights = false;   // club screens first, then a short match (see AutoplayRun)
            }
            Ui.Init(this);
            var meta = gameObject.AddComponent<Meta>(); meta.NoSave = autoplay;
            StartCoroutine(BootMeta());
        }

        public bool Autoplay => autoplay;
        public void AutoShotNow(string name) => Shot(name);
        /** ScreenCapture grabs the frame at its end: keep the screen unchanged until then. */
        public System.Collections.IEnumerator ShotDone() { yield return new WaitForEndOfFrame(); yield return null; }
        public void MenuCamera(bool on) { if (on && Phase != Phase.Menu) Phase = Phase.Menu; }

        System.Collections.IEnumerator BootMeta()
        {
            yield return Portraits.Build(transform);
            if (autoplay) { yield return AutoplayRun(); yield break; }
            if (Environment.GetCommandLineArgs().Contains("-uitest"))
            {   // TEMP mouse test: throwaway club, straight to the hub, never saved
                Meta.I.NoSave = true; Meta.I.AutoCreate("Test souris"); Meta.I.Club.AutoFill(); Meta.I.Show();
                yield return UiMouseTest.Run(); yield break;
            }
            Meta.I.Show();
        }

        /** Test run: club creation + starter pack, team, hub, a gold pack with walkout, store, collection, then a short match. */
        System.Collections.IEnumerator AutoplayRun()
        {
            var m = Meta.I;
            m.Show(); yield return Ui.Wait(1.2f); Shot("accueil"); yield return ShotDone();
            m.AutoCreate("Autoplay FC");
            bool done = false;
            m.OpenPack(PackKind.Starter, () => done = true);
            while (!done) yield return null;
            m.Club.AutoFill(); m.Team(true); yield return Ui.Wait(1.0f); Shot("equipe"); yield return ShotDone();
            m.Club.Credits += 7500; done = false;
            m.OpenPack(PackKind.Or, () => done = true);
            while (!done) yield return null;
            m.Hub(); yield return Ui.Wait(1.2f); Shot("hub"); yield return ShotDone();
            m.Hide();
            StartClubMatch(m.Club, 12345u, 2);
        }

        bool clubMatch;
        public void StartClubMatch(MyClub c, uint seed, int half = 6)
        {
            Flow = new MatchFlow(c.Name, c.Starters, c.StaffCards, c.NextOpponent, half, seed);
            Flow.Human = Side.A; clubMatch = true;
            if (!autoplay) { Spectator = false; Highlights = true; Speed = 1f; }
            killFeed.Clear(); castShown.Clear(); timeoutsLeft = 1; boostNext = false;
            EnterPreRound();
        }

        /** Back to the club after the final screen. */
        public void FinishMatch()
        {
            foreach (var a in actors) if (a != null) Destroy(a.gameObject);
            fx.Clear(); pb = null; Phase = Phase.Menu;
            if (clubMatch) { clubMatch = false; Meta.I.AfterMatch(Flow.Score[0], Flow.Score[1]); }
            else Meta.I.Show();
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
            // realism pass: stronger, lower sun (longer, crisper shadows), darker shadow fill so the volumes read
            sun.type = LightType.Directional; sun.color = new Color(1f, 0.9f, 0.76f); sun.intensity = 1.9f;
            sun.shadows = LightShadows.Soft; sun.shadowStrength = 0.95f; sun.shadowBias = 0.03f; sun.shadowNormalBias = 0.3f;
            sun.transform.rotation = Quaternion.Euler(40f, cam.BaseYaw + 35f, 0);
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.6f, 0.68f, 0.84f);
            RenderSettings.ambientEquatorColor = new Color(0.52f, 0.5f, 0.47f);
            RenderSettings.ambientGroundColor = new Color(0.33f, 0.3f, 0.26f);
            var skyMat = Resources.Load<Material>("ClutchDeck/Sky");
            if (skyMat != null)
            {   // CC0 HDRI sky (Poly Haven kloofendal_48d): sky, ambient light and reflections; the sun sits where the photo's sun is (47.9 deg up)
                const float hdriSunPhi = -34.19f, hdriSunElev = 47.9f;
                float yaw = cam.BaseYaw + 35f;
                sun.transform.rotation = Quaternion.Euler(hdriSunElev, yaw, 0);
                var toSun = -sun.transform.forward; float phiW = Mathf.Atan2(toSun.z, toSun.x) * Mathf.Rad2Deg;
                skyMat = new Material(skyMat); skyMat.SetFloat("_Rotation", Mathf.Repeat(hdriSunPhi - phiW, 360f));
                RenderSettings.skybox = skyMat;
                RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Skybox; RenderSettings.ambientIntensity = 1f;
                RenderSettings.defaultReflectionMode = UnityEngine.Rendering.DefaultReflectionMode.Skybox;
                var pgo = new GameObject("ReflectionProbe"); pgo.transform.SetParent(transform, false); pgo.transform.position = map.Center + Vector3.up * 6f;
                var probe = pgo.AddComponent<ReflectionProbe>(); probe.mode = UnityEngine.Rendering.ReflectionProbeMode.Realtime;
                probe.refreshMode = UnityEngine.Rendering.ReflectionProbeRefreshMode.ViaScripting; probe.timeSlicingMode = UnityEngine.Rendering.ReflectionProbeTimeSlicingMode.NoTimeSlicing;
                probe.size = new Vector3(320, 80, 320); probe.resolution = 256; probe.hdr = true; probe.boxProjection = false;
                probe.RenderProbe();   // rendered once: the map is static
            }
            DynamicGI.UpdateEnvironment();   // the empty boot scene has no baked ambient probe: rebuild it from the trilight colours
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Linear; RenderSettings.fogColor = new Color(0.68f, 0.74f, 0.82f);
            RenderSettings.fogStartDistance = 120; RenderSettings.fogEndDistance = 420;
            QualitySettings.shadowDistance = 160;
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
            Phase = Phase.PreRound; phaseTimer = 0; lands.Clear(); closeupDone = false; Skipping = false;
            if (Flow.Round == Flow.Half) timeoutsLeft = 1;
            fx.Clear(); planted = false; defuser = -1; plantAnimStarted.Clear();
            Side T = Flow.TSide, C = Flow.CtSide;
            if (autoplay && !Flow.IsPistol)   // test only: full buys so rifles, AWPs and all utility show up in the captures
                foreach (var t in Flow.Teams) for (int i = 0; i < 5; i++) t.Money[i] = Math.Max(t.Money[i], 5000);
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
                Form = new[] { 0.0, 0.0 }, Tilt = new[] { boostNext && Flow.Human == Side.A ? 0 : Math.Min(1.5, Flow.Teams[0].LossStreak * 0.3), boostNext && Flow.Human == Side.B ? 0 : Math.Min(1.5, Flow.Teams[1].LossStreak * 0.3) },
                Boost = new[] { boostNext && Flow.Human == Side.A ? 1.0 : 0.0, boostNext && Flow.Human == Side.B ? 1.0 : 0.0 },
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
            if (boostNext) { boostNext = false; calls.Add((0f, Flow.Human, "Temps mort : l'Ã©quipe se remobilise", "timeout")); }
            var caster = new Caster(new CastContext
            {
                TeamNames = new[] { Flow.Teams[0].Name, Flow.Teams[1].Name }, Players = new[] { Flow.Teams[0].Players, Flow.Teams[1].Players },
                CtSide = C, Round = Flow.Round + 1, Score = (int[])Flow.Score.Clone(), TStrat = tStrat.Id, CtSetup = ctSetup.Id,
                EcoT = buys[(int)T] == Buy.Eco, EcoCT = buys[(int)C] == Buy.Eco,
                MatchPoint = Flow.MatchPointFor(Side.A) ? Side.A : Flow.MatchPointFor(Side.B) ? Side.B : (Side?)null, Seed = (int)seed,
            });
            pb = new RoundPlayback(round, caster);
            SimT = 0; Phase = Phase.Live; calls.Clear(); castShown.Clear(); killFeed.Clear();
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
                case Phase.Menu:
                    break;
                case Phase.PreRound:
                    phaseTimer += dt;
                    if (autoplay && Flow.Round < 2 && phaseTimer > 1.2f && Count("achats") <= Flow.Round) Shot("achats");
                    if ((Spectator || autoplay) && phaseTimer > (autoplay ? (Flow.Round < 2 ? 1.6f : 0.5f) : 2.5f)) LaunchRound();
                    break;
                case Phase.Live: TickLive(dt); break;
                case Phase.PostRound:
                    phaseTimer += dt;
                    SimT += dt * Speed; fx.Tick(SimT); ApplyFrame(SimT, dt);
                    if (phaseTimer > (autoplay ? 1.2f : 4.5f)) { if (Flow.Over) EnterEnd(); else EnterPreRound(); }
                    break;
                case Phase.End:
                    phaseTimer += dt;
                    if (autoplay && phaseTimer > 1.5f && Count("fin") == 0) { Shot("fin"); StartCoroutine(AutoplayEnd()); }
                    break;
            }
            DriveCamera();
            if (Phase == Phase.Live || Phase == Phase.PostRound) map.UpdateOcclusion(cam.transform.position, cam.Focus);
            else if (Phase == Phase.Menu || Phase == Phase.PreRound) map.UpdateOcclusion(cam.transform.position, cam.transform.position);
            if (autoplay) Watchdog();
        }

        float nextWatch = 15f;
        void Watchdog()
        {   // the autoplay test must never hang: log the state regularly and give up after 7 minutes
            if (Time.realtimeSinceStartup < nextWatch) return;
            nextWatch = Time.realtimeSinceStartup + 5f;
            string st = $"[ClutchDeck] watch {Phase} round {Flow?.Round + 1} simT {SimT:0.0} speed {Speed} pend {pendShot ?? "-"} cam {cam.Mode} frame {Time.frameCount} dt {Time.unscaledDeltaTime:0.000} fx {fx.Count}" +
                (pb != null ? $" pb done {pb.Done} endT {pb.EndT:0.0} lastT {pb.LastT:0.0} decision {(pb.Decision != null ? pb.Decision.T.ToString("0.0") : "-")}" : "");
            Debug.Log(st);
            if (Time.realtimeSinceStartup > 420f) { Debug.LogError("AUTOPLAY TIMEOUT " + st); Application.Quit(1); }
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
                float next = SimT + dt * EffectiveSpeed(dt);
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
            if (autoplay) AutoShots();
            if (pb.Done && pb.EndT >= 0 && SimT >= pb.EndT) { Skipping = false; EndRound(); }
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
                        Focus(Vector3.Lerp(v.transform.position, k.transform.position, 0.35f), 2.5f);
                        if (autoplay) QueueShot("combat", 0.7f, 4);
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
                    if (e.Util != Util.flash) lands.Add(((float)e.Land, e.Util, map.W(e.At)));
                    break;
                }
                case EvType.plant:
                    planted = true; bombPos = map.W(e.At);
                    fx.Plant(bombPos, SimT); Focus(bombPos, 3f);
                    if (autoplay) QueueShot("bombe", 1.1f, 3);
                    feedNote = $"Bombe posÃ©e sur {e.Site}";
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

        float eventDist = 15f;
        void Focus(Vector3 p, float seconds, float dist = 15f) { eventFocus = p; eventFocusUntil = SimT + seconds; eventDist = dist; }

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
            if (autoplay) Shot("finround");
        }

        void EnterEnd() { Phase = Phase.End; phaseTimer = 0; }

        System.Collections.IEnumerator AutoplayEnd()
        {
            var score = $"{Flow.Teams[0].Name} {Flow.Score[0]}-{Flow.Score[1]} {Flow.Teams[1].Name}";
            yield return Ui.Wait(0.5f);
            FinishMatch();
            yield return Ui.Wait(1.5f); Shot("recompense");
            Debug.Log($"AUTOPLAY DONE {score} credits {Meta.I.Club.Credits} rank {Meta.I.Club.Rank}");
            Application.Quit();
        }

        // ======================= highlights ("temps forts"): fast when nothing happens, slow-motion on kills
        public bool Highlights = true; public bool Skipping; float autoSpeed = 1f, contactDist = 99f;
        public int timeoutsLeft; bool boostNext;
        float EffectiveSpeed(float dt)
        {
            if (Skipping) return 40f;
            if (!Highlights) return Speed;
            float want = 1.2f;
            if (pb != null)
            {
                contactDist = 99f;
                for (int i = 0; i < 5; i++) for (int j = 0; j < 5; j++)
                {
                    var a = actors[i]; var b = actors[5 + j];
                    if (a != null && b != null && a.Alive && b.Alive) contactDist = Mathf.Min(contactDist, Vector3.Distance(a.transform.position, b.transform.position));
                }
                bool killSoon = false, killNow = false;
                foreach (var e in pb.Upcoming(SimT, 1.4f)) if (e.Type == EvType.kill) { killSoon = true; if (e.T - SimT < 0.35f) killNow = true; }
                bool killJust = killFeed.Count > 0 && Time.time - killFeed[killFeed.Count - 1].time < 0.5f;
                if (killNow || killJust) want = 0.55f;
                else if (killSoon) want = 1f;
                else if (planted) want = 1.3f;
                else if (contactDist > 42f) want = 4f;
                else if (contactDist > 26f) want = 2.2f;
            }
            autoSpeed = Mathf.MoveTowards(autoSpeed, want, dt * (want < autoSpeed ? 12f : 3f));
            return autoSpeed;
        }
        public void UseTimeout() { if (timeoutsLeft > 0 && Phase == Phase.PreRound) { timeoutsLeft--; boostNext = true; } }
        public bool BoostNext => boostNext;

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
            if (SimT < eventFocusUntil) { cam.WantFocus = eventFocus; cam.WantDist = eventDist; return; }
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
            contactDist = best;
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

        int Count(string name) => shotCount.TryGetValue(name, out var n) ? n : 0;

        void Shot(string name)
        {
            if (!autoplay || shots > 40) return;
            shots++; shotCount[name] = Count(name) + 1;
            ScreenCapture.CaptureScreenshot(Path.Combine(shotDir, $"{shots:00}_{name}_r{Flow?.Round + 1:00}.png"));
        }

        /** Event shots: the game drops to x1 while the camera settles, takes the picture, then goes back to x4. */
        void QueueShot(string name, float delay, int max)
        {
            if (pendShot != null || Count(name) >= max) return;
            pendShot = name; pendAt = Time.time + delay; Speed = 1f;
        }

        void AutoShots()
        {
            if (pendShot != null)
            {
                if (Time.time < pendAt) return;
                Shot(pendShot); pendShot = null; Speed = 4f;
                if (pendFollow) { pendFollow = false; cam.Mode = CamMode.Auto; }
                return;
            }
            foreach (var l in lands)
                if (SimT >= l.t + 0.8f && SimT < l.t + 3f)
                {
                    string n = l.kind == Util.smoke ? "fumee" : "molotov";
                    if (Count(n) >= 2) continue;
                    Focus(l.at, 3f, 26f); QueueShot(n, 1.4f, 2); return;
                }
            if (!closeupDone && Flow.Round < 3 && SimT >= 9f)
            {   // close third-person look at one player (checks weapon grip, scale, materials)
                closeupDone = true;
                for (int k = 0; k < 10; k++) { int j = (Flow.Round * 3 + k) % 10; if (actors[j] != null && actors[j].Alive) { followIdx = j; break; } }
                cam.Mode = CamMode.Follow; pendFollow = true; QueueShot("joueur", 1.6f, 3);
            }
        }
    }
}
