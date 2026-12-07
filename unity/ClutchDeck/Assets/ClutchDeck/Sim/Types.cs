// Match types, ported from packages/sim/src/v2/types.ts.
using System.Collections.Generic;

namespace ClutchDeck.Sim
{
    public enum Side { A, B }
    public enum TCall { execA, execB, splitA, rushB, @default, fakeAtoB }
    public enum CtSetup { standard, stackA, stackB, aggressive }
    public enum BuyCall { full, force, eco }
    public enum Weapon { pistol, smg, rifle, awp }
    public enum Reason { elimination, bombe, defuse, temps }

    public static class Labels
    {
        public static readonly Dictionary<TCall, string> TCalls = new Dictionary<TCall, string> { [TCall.execA] = "Exécution A", [TCall.execB] = "Exécution B", [TCall.splitA] = "Split A (long + court)", [TCall.rushB] = "Rush B", [TCall.@default] = "Default, décision à 1:10", [TCall.fakeAtoB] = "Feinte A, frappe B" };
        public static readonly Dictionary<CtSetup, string> CtSetups = new Dictionary<CtSetup, string> { [CtSetup.standard] = "Standard 2-1-2", [CtSetup.stackA] = "Stack A (3 sur A)", [CtSetup.stackB] = "Stack B (3 sur B)", [CtSetup.aggressive] = "Agressif : prise d'info long et mid" };
        public static readonly Dictionary<BuyCall, string> Buys = new Dictionary<BuyCall, string> { [BuyCall.full] = "Achat complet", [BuyCall.force] = "Force-buy", [BuyCall.eco] = "Eco" };
        public static readonly Dictionary<Weapon, string> Weapons = new Dictionary<Weapon, string> { [Weapon.pistol] = "Pistolet", [Weapon.smg] = "SMG", [Weapon.rifle] = "Fusil", [Weapon.awp] = "AWP" };
        public static readonly Dictionary<Reason, string> Reasons = new Dictionary<Reason, string> { [Reason.elimination] = "élimination", [Reason.bombe] = "bombe", [Reason.defuse] = "défuse", [Reason.temps] = "temps" };
    }

    public sealed class PlayerState { public int Money; public Weapon Weapon = Weapon.pistol; public bool Armor, Kit, Alive = true; public int Kills, Deaths, Util; public Weapon? SavedWeapon; }

    public sealed class TeamSetup
    {
        public string Name;
        public PlayerCard[] Players; // ROLES order
        public double[] BaseR;
        public CtPos[] CtPos;
        public double Mental;
        public int TeamChem;
        public double Rating;
        public double TendencyA;
    }

    public sealed class HistoryEntry { public int Round; public TCall TCall; public CtSetup CtSetup; public Site? TSite; public Side Winner; public Reason Reason; public Side CtSide; }

    public sealed class MatchState
    {
        public uint Seed;
        public int Round = 1;
        public int[] Score = new int[2];
        public Side CtSide;
        public PlayerState[][] Players = new PlayerState[2][];
        public int[] LossStreak = { 1, 1 }, Timeouts = { 2, 2 }, Tilt = new int[2], Boost = new int[2];
        public Dictionary<TCall, int>[] Familiarity = { new Dictionary<TCall, int>(), new Dictionary<TCall, int>() };
        public List<HistoryEntry> History = new List<HistoryEntry>();
        public double[] Form = new double[2];
        public bool Over;
        public int Overtime;
    }

    public sealed class RoundPlan { public TCall TCall; public CtSetup CtSetup; public BuyCall[] Buy = new BuyCall[2]; }

    public enum EvType { move, util, kill, plant, defuse, info, end }
    public enum UtilKind { smoke, flash, molly }

    /** A timed round event (the client animates them). Fields unused by a type keep their default. */
    public sealed class RoundEvent
    {
        public double T, T1;
        public EvType Type;
        public Side Team;
        public int Idx;
        public Pt[] Path;
        public UtilKind Kind;
        public Pt At;
        public Side KillerTeam, VictimTeam;
        public int KillerIdx, VictimIdx;
        public Weapon Weapon;
        public NodeId AtNode;
        public bool Trade;
        public Site Site;
        public string Text;
        public Side Winner;
        public Reason Reason;
    }

    public enum DecisionKind { rotate, site, save }
    public sealed class Decision
    {
        public DecisionKind Kind;
        public Side Team;
        public double T;
        public Site Site;
        public int Seen;
        public string Prompt;
        public string[] Options;
    }

    public sealed class KillRecord { public Side Killer; public int Idx; public Weapon Weapon; }
    public sealed class RoundOutcome
    {
        public Side Winner; public Reason Reason; public bool Planted; public Site? Site; public double Duration;
        public List<int>[] Saved; public List<KillRecord> Kills;
    }
}
