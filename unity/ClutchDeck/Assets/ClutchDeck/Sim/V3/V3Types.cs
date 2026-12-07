// Engine v3 types (strategies, steps, CT setups, events, decisions). Port of packages/sim/src/v3/strats.ts and sim.ts types.
using System.Collections.Generic;

namespace ClutchDeck.Sim.V3
{
    public enum StepKind { Go, Hold, Throw, Plant }

    /// <summary>One line of a player's script. Spots are resolved to coordinates.</summary>
    public sealed class Step
    {
        public StepKind K; public Vec P; public bool Walk; public double? Until; public string Sig; public double Delay; public Util U;
        public static Step Go(Vec to, bool walk = false) => new Step { K = StepKind.Go, P = to, Walk = walk };
        public static Step Hold(Vec face, string sig, double delay = 0, double? until = null) => new Step { K = StepKind.Hold, P = face, Sig = sig, Delay = delay, Until = until };
        public static Step Throw(Util u, Vec at, string sig, double delay = 0) => new Step { K = StepKind.Throw, U = u, P = at, Sig = sig, Delay = delay };
        public static Step Plant() => new Step { K = StepKind.Plant };
        public Step Copy() => (Step)MemberwiseClone();
    }

    public sealed class TStrat
    {
        public readonly string Id, Label, Desc; public readonly Site Site; public readonly double? Exec, CallAt; public readonly bool Eco; public readonly Step[][] Plans;
        public TStrat(string id, string label, Site site, double? exec, double? callAt, bool eco, string desc, Step[][] plans)
        { Id = id; Label = label; Site = site; Exec = exec; CallAt = callAt; Eco = eco; Desc = desc; Plans = plans; }
    }
    public sealed class CtPosDef
    {
        public readonly string Id, SiteOf, Label; public readonly Vec Spot, Face, RotateA, RotateB;
        public CtPosDef(string id, Vec spot, Vec face, string site, string label, Vec rotateA, Vec rotateB) { Id = id; Spot = spot; Face = face; SiteOf = site; Label = label; RotateA = rotateA; RotateB = rotateB; }
    }
    public sealed class CtMove { public readonly Vec Spot, Face; public readonly string SiteOf; public CtMove(Vec s, Vec f, string site) { Spot = s; Face = f; SiteOf = site; } }
    public sealed class CtPush { public readonly Vec To; public readonly double Until; public readonly Vec? Util; public CtPush(Vec to, double until, Vec? util) { To = to; Until = until; Util = util; } }
    public sealed class CtSetupDef
    {
        public readonly string Id, Label, Desc; public readonly Dictionary<string, CtMove> Moves; public readonly Dictionary<string, CtPush> Push;
        public CtSetupDef(string id, string label, string desc, Dictionary<string, CtMove> moves, Dictionary<string, CtPush> push) { Id = id; Label = label; Desc = desc; Moves = moves; Push = push; }
    }

    public sealed class Loadout { public Weapon Weapon; public bool Armor, Kit; public int Smoke, Flash, Molly; public Loadout Copy() => (Loadout)MemberwiseClone(); }
    public sealed class Team3 { public string Name; public PlayerCard[] Players; public double[] BaseR; public string[] CtPos; public double Mental; }

    public enum EvType { frame, kill, util, plant, defuse, call, spot, end }
    public enum Reason3 { elimination, bombe, defuse, temps }
    public sealed class Ev3
    {
        public double T; public EvType Type;
        public double[] Frame;                                   // frame: x, y, fx, fy, alive per player (team A then B)
        public Side KillerTeam, VictimTeam; public int KillerIdx, VictimIdx; public Weapon Weapon; public Vec At, From; public bool Trade, Flashed; public string Through; // kill
        public Util Util; public double Land; public Side Team; public int By;   // util (+ At, From), plant (At, By, Site), defuse (By, Kit)
        public Site Site; public bool Kit;
        public string Text, Tag;                                 // call
        public int Idx; public string Area;                      // spot
        public Side Winner; public Reason3 Reason;               // end
    }
    public enum DecisionKind3 { site, rotate, save }
    public sealed class Decision3
    {
        public DecisionKind3 Kind; public Side Team; public double T; public string Prompt; public string[] Options;
        public int SeenA, SeenB; public Site Site; public int Seen;
    }
    public sealed class KillRec { public Side Killer; public int Idx; public Weapon Weapon; }
    public sealed class Outcome3 { public Side Winner; public Reason3 Reason; public bool Planted; public Site? Site; public double Duration; public List<int> AliveA, AliveB; public List<KillRec> Kills; }
}
