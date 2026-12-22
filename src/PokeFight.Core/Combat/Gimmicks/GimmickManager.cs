using PokeFight.Core.Combat.Switching;
using PokeFight.Core.Data;
using PokeFight.Core.Formulas;

namespace PokeFight.Core.Combat;

[Flags]
public enum Gimmick : byte { None = 0, Mega = 1, Terastallize = 2, ZMove = 4, Dynamax = 8 }

public sealed record GimmickRuleSet(int MaxGimmicksPerPlayer = 2, Gimmick AllowedGimmicks = GimmickRuleSet.All)
{
    public const Gimmick All = Gimmick.Mega | Gimmick.Terastallize | Gimmick.ZMove | Gimmick.Dynamax;
    public static GimmickRuleSet FreeForAll { get; } = new(4);
    public bool Valid() => MaxGimmicksPerPlayer is 1 or 2 or 4 && (AllowedGimmicks & ~All) == 0;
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
    public bool Available(int team, Gimmick kind) => kind != Gimmick.None && Enum.IsDefined(kind) &&
        (Rules.AllowedGimmicks & kind) != 0 && (Used(team) & kind) == 0 &&
        System.Numerics.BitOperations.PopCount((uint)Used(team)) < Rules.MaxGimmicksPerPlayer;
    internal void Spend(int team, Gimmick kind) => _used[team] = Used(team) | kind;
}

public sealed partial class BattleWorld
{
    public const int DynamaxDuration = 18 * TickRate;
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

    public bool MatchesZ(PokemonEntity unit) => ZMoveHandler.Eligible(_data, unit);
    public bool CanActivate(int slot, Gimmick kind)
    {
        if (Phase != BattlePhase.Active || (uint)slot >= _units.Count) return false;
        var unit = _units[slot];
        if (!Gimmicks.Available(Trainer(slot), kind) || unit.Hp == 0 || unit.IsDodging || unit.Skills.Cast != null ||
            unit.Skills.StunTicks > 0 || unit.Skills.PivotTicks > 0 || unit.Build.Status is MajorStatus.Freeze or MajorStatus.Sleep ||
            _teams.Length > 0 && (_teams[slot].Phase != SwitchPhase.Ready || _teams[slot].Bag.Remaining > 0)) return false;
        return kind switch
        {
            Gimmick.Mega => !unit.IsDynamaxed && !unit.ZReady && MegaForm(unit) != null,
            Gimmick.Terastallize => TeraHandler.CanActivate(_data, unit),
            Gimmick.ZMove => !unit.IsMega && !unit.IsDynamaxed && (unit.ZReady || (FourPlayers || !_units.Any(ally => ally.Team == unit.Team && ally.ZReady)) && ZMoveHandler.Eligible(_data, unit)),
            Gimmick.Dynamax => !unit.IsMega && !unit.IsDynamaxed && !unit.ZReady && !unit.Build.Species.CannotDynamax,
            _ => false
        };
    }

    private void ActivateGimmick(int slot, FrameInput input)
    {
        var kind = input.GimmickTrigger;
        if (input.SwitchTo != null || input.ItemSlot != null || !CanActivate(slot, kind)) return;
        var u = _units[slot];
        if (kind == Gimmick.ZMove)
        {
            ZMoveHandler.Toggle(_data, u);
            _events.Add(new(slot, u.Build.Item, u.ZReady ? "z_ready" : "z_cancel", new(u.Position.X, u.Position.Z)));
            return;
        }
        Gimmicks.Spend(Trainer(slot), kind);
        if (!Gimmicks.Available(Trainer(slot), Gimmick.ZMove))
            foreach (var ally in _units) if (FourPlayers ? ally == u : ally.Team == u.Team) ally.ClearZ();
        if (kind == Gimmick.Dynamax)
        {
            u.Grow(DynamaxHandler.Map(_data, u), _arena);
            _events.Add(new(slot, u.IsGigantamax ? u.Build.Species.GmaxForm! : u.Build.Species.Id, "dynamax", new(u.Position.X, u.Position.Z)));
            return;
        }
        if (kind == Gimmick.Mega && u.Conditions.OriginalAbility is { } ability)
        {
            u.Build = u.Build with { Ability = ability };
            u.Conditions.OriginalAbility = null;
        }
        var change = kind == Gimmick.Mega ? MegaHandler.Apply(slot, u, MegaForm(u)!) : TeraHandler.Apply(slot, u);
        // Losing a hover changes the hit layer immediately, without cancelling a real jump.
        if (u.ZReady)
        {
            u.ClearZ();
            if (ZMoveHandler.Eligible(_data, u)) ZMoveHandler.Toggle(_data, u);
        }
        if (u.IsDynamaxed) u.Skills.ReplaceMoves(DynamaxHandler.Map(_data, u));
        if (!u.IsJumping && !u.Skills.HighAir) u.Place(_arena, new(u.Position.X, u.Position.Z));
        _events.Add(change);
        // New ability takes effect immediately without reapplying entry hazards.
        if (kind == Gimmick.Mega) ApplyEntryAbility(u);
    }

    private static void EndTransformations(PokemonEntity unit)
    {
        unit.ClearZ();
        unit.EndMax();
        MegaHandler.End(unit);
        TeraHandler.End(unit);
    }
}
