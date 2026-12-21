using PokeFight.Core.Combat.Switching;
using PokeFight.Core.Data;
using PokeFight.Core.Formulas;

namespace PokeFight.Core.Combat;

[Flags]
public enum Gimmick : byte { None = 0, Mega = 1, Terastallize = 2 }

public sealed record GimmickRuleSet(int MaxGimmicksPerPlayer = 2, Gimmick AllowedGimmicks = Gimmick.Mega | Gimmick.Terastallize)
{
    public bool Valid() => MaxGimmicksPerPlayer is 1 or 2 && (AllowedGimmicks & ~(Gimmick.Mega | Gimmick.Terastallize)) == 0;
}

public sealed class GimmickManager
{
    private readonly Dictionary<int, Gimmick> _used = [];
    public GimmickRuleSet Rules { get; }
    internal GimmickManager(GimmickRuleSet rules)
    {
        if (!rules.Valid()) throw new ArgumentException("Invalid transformation rules", nameof(rules));
        Rules = rules;
    }
    public Gimmick Used(int team) => _used.GetValueOrDefault(team);
    public bool Available(int team, Gimmick kind) => kind is Gimmick.Mega or Gimmick.Terastallize &&
        (Rules.AllowedGimmicks & kind) != 0 && (Used(team) & kind) == 0 &&
        (Rules.MaxGimmicksPerPlayer == 2 || Used(team) == Gimmick.None);
    internal void Spend(int team, Gimmick kind) => _used[team] = Used(team) | kind;
}

public sealed partial class BattleWorld
{
    public GimmickManager Gimmicks { get; }

    public bool ConfigureTera(int side, int candidate, string type)
    {
        if (Phase != BattlePhase.TeamPreview || (uint)side >= _teams.Length || _teams[side].Confirmed ||
            (uint)candidate >= _teams[side].Roster.Count || !_data.TypeChart.ContainsKey(type)) return false;
        var unit = _teams[side].Roster[candidate];
        unit.Build = unit.Build with { PlannedTera = type };
        return true;
    }

    public Species? MegaForm(PokemonEntity unit) => MegaHandler.Resolve(_data, unit);

    public bool CanActivate(int slot, Gimmick kind)
    {
        if (Phase != BattlePhase.Active || (uint)slot >= _units.Count) return false;
        var unit = _units[slot];
        if (!Gimmicks.Available(unit.Team, kind) || unit.Hp == 0 || unit.IsDodging || unit.Skills.Cast != null ||
            unit.Skills.StunTicks > 0 || unit.Skills.PivotTicks > 0 || unit.Build.Status is MajorStatus.Freeze or MajorStatus.Sleep ||
            _teams.Length > 0 && (_teams[slot].Phase != SwitchPhase.Ready || _teams[slot].Bag.Remaining > 0)) return false;
        return kind == Gimmick.Mega ? MegaForm(unit) != null : TeraHandler.CanActivate(_data, unit);
    }

    private void ActivateGimmick(int slot, FrameInput input)
    {
        var kind = input.GimmickTrigger;
        if (input.SwitchTo != null || input.ItemSlot != null || !CanActivate(slot, kind)) return;
        var u = _units[slot];
        var change = kind == Gimmick.Mega ? MegaHandler.Apply(slot, u, MegaForm(u)!) : TeraHandler.Apply(slot, u);
        // Losing a hover changes the hit layer immediately, without cancelling a real jump.
        if (!u.IsJumping && !u.Skills.HighAir) u.Place(_arena, new(u.Position.X, u.Position.Z));
        Gimmicks.Spend(u.Team, kind);
        _events.Add(change);
        // New ability takes effect immediately without reapplying entry hazards.
        if (kind == Gimmick.Mega) ApplyEntryAbility(u);
    }

    private static void EndTransformations(PokemonEntity unit)
    {
        MegaHandler.End(unit);
        TeraHandler.End(unit);
    }
}
