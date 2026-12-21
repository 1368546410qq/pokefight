using PokeFight.Core.Formulas;

namespace PokeFight.Core.Combat.Switching;

public sealed record TeamMember(Combatant Build, params string[] Moves);
public enum SwitchPhase { Ready, Recalling, Deploying }
public enum PoisonKind { None, Regular, Toxic }

// In singles, 0 is always the active position. F1..F5 map to the other positions.
public sealed class SwitchManager
{
    public const int TransitionTicks = 21, CooldownTicks = 330;
    private readonly List<PokemonEntity> _members = [];
    private readonly List<int> _order = [];
    public IReadOnlyList<PokemonEntity> Roster { get; }
    public IReadOnlyList<PokemonEntity> Members { get; }
    public IReadOnlyList<int> Order { get; }
    public bool Confirmed { get; private set; }
    public TrainerBag Bag { get; internal set; } = new();
    public IReadOnlyList<int> ActiveSlots { get; internal set; } = [];
    public EntryHazards Hazards { get; internal set; } = new();
    public SwitchPhase Phase { get; internal set; }
    public int Remaining { get; internal set; }
    public int Cooldown { get; internal set; }
    public int Selected { get; internal set; }
    public int PivotChoice { get; internal set; }
    internal string PivotMove = "";
    public int Alive => _members.Count(u => u.Hp > 0);
    public bool Available(int index) => index > 0 && index < _members.Count && _members[index].Hp > 0;
    internal int FirstReserve => _members.FindIndex(1, u => u.Hp > 0);
    internal SwitchManager(PokemonEntity[] roster)
    {
        Roster = Array.AsReadOnly(roster);
        Members = _members.AsReadOnly();
        Order = _order.AsReadOnly();
    }
    internal bool Select(int[] picks, int count, bool confirm)
    {
        if (Confirmed || picks.Length > count || confirm && picks.Length != count || picks.Any(i => (uint)i >= Roster.Count) ||
           picks.Distinct().Count() != picks.Length) return false;
        _order.Clear();
        _order.AddRange(picks);
        Confirmed = confirm;
        return true;
    }
    internal void Start(int count)
    {
        for (int i = 0; _order.Count < count; i++) if (!_order.Contains(i)) _order.Add(i);
        Confirmed = true;
        foreach (int i in _order) _members.Add(Roster[i]);
    }
    // Pick order is lead A, lead B, reserve A, reserve B. Preserve Order for replay headers.
    internal SwitchManager SplitPartner()
    {
        var partner = new SwitchManager([_members[1], _members[3]]) { Bag = Bag, Confirmed = true };
        partner.Start(2);
        _members.RemoveAt(3); _members.RemoveAt(1);
        return partner;
    }
    internal PokemonEntity Swap(int index)
    {
        (_members[0], _members[index]) = (_members[index], _members[0]);
        Selected = PivotChoice = 0;
        PivotMove = "";
        return _members[0];
    }
}
