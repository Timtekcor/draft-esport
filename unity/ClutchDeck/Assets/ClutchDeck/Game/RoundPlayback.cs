// Pulls a v3 round lazily (a few seconds ahead of the playback clock) and buffers frames, events and caster lines.
using System.Collections.Generic;
using ClutchDeck.Sim.V3;

namespace ClutchDeck.Game
{
    public sealed class RoundPlayback
    {
        public readonly Round3 Round; readonly IEnumerator<object> it; readonly Caster caster;
        public readonly List<float> FrameT = new List<float>(); public readonly List<double[]> Frames = new List<double[]>();
        public readonly List<Ev3> Events = new List<Ev3>(); int nextEvent;
        public readonly List<CastLine> Lines = new List<CastLine>();
        public Decision3 Decision; public bool Done; public float LastT; public float EndT = -1; public Ev3 End;

        public RoundPlayback(Round3 round, Caster c)
        {
            Round = round; caster = c; it = round.Run();
            Lines.AddRange(c.Intro());
        }

        public void Pull(float horizon)
        {
            while (!Done && Decision == null && LastT <= horizon)
            {
                if (!it.MoveNext()) { Done = true; break; }
                if (it.Current is Decision3 d) { Decision = d; break; }
                var e = (Ev3)it.Current;
                LastT = (float)e.T;
                Lines.AddRange(caster.Feed(e));
                if (e.Type == EvType.frame) { FrameT.Add(LastT); Frames.Add(e.Frame); }
                else { Events.Add(e); if (e.Type == EvType.end) { EndT = LastT; End = e; } }
            }
        }

        public void Answer(string a) { Round.Answer = a; Decision = null; }

        /** Events due at time t, in order. */
        public IEnumerable<Ev3> Due(float t)
        {
            while (nextEvent < Events.Count && Events[nextEvent].T <= t) yield return Events[nextEvent++];
        }
        public IEnumerable<Ev3> Upcoming(float t, float ahead)
        {
            for (int i = nextEvent; i < Events.Count && Events[i].T <= t + ahead; i++) yield return Events[i];
        }

        /** Index k such that FrameT[k] <= t < FrameT[k+1] (clamped). */
        public int FrameAt(float t)
        {
            int lo = 0, hi = FrameT.Count - 1;
            if (hi < 0) return -1;
            if (t <= FrameT[0]) return 0;
            if (t >= FrameT[hi]) return hi;
            while (hi - lo > 1) { int m = (lo + hi) / 2; if (FrameT[m] <= t) lo = m; else hi = m; }
            return lo;
        }
    }
}
