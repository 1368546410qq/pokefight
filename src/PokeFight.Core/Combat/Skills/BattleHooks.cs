using System.Text.Json;
using PokeFight.Core.Data;
using PokeFight.Core.Formulas;

namespace PokeFight.Core.Combat.Skills;

public sealed class HitEvent(HitRequest request, CompiledMoveDef move, DamageContext context)
{
    public HitRequest Request { get; } = request;
    public CompiledMoveDef Move { get; } = move;
    public DamageContext Context { get; set; } = context;
    public bool Cancelled { get; set; }
    public int Damage { get; internal set; }
}

public interface IBattleEventHook
{
    int Priority { get; }
    void OnBeforeHit(BattleWorld world, HitEvent hit) { }
    void OnAfterHit(BattleWorld world, HitEvent hit) { }
    void OnSwitchIn(BattleWorld world, PokemonEntity unit) { }
    void OnTick(BattleWorld world) { }
}

internal sealed class GuardHook : IBattleEventHook
{
    public int Priority => 300;
    public void OnBeforeHit(BattleWorld world, HitEvent hit)
    {
        var state = world.Units[hit.Request.Target].Skills;
        if (state.ShieldTicks == 0 || hit.Request.Target == hit.Request.Source) return;
        if (hit.Move.Id == "feint")
        {
            state.ShieldTicks = 0;
            state.StunTicks = 24;
            world.Interrupt(hit.Request.Target);
            return;
        }
        var effects = hit.Move.Base.Effects;
        if (effects.GetProperty("isZ").ValueKind != JsonValueKind.False ||
            effects.GetProperty("isMax").ValueKind != JsonValueKind.False)
            hit.Context = hit.Context with { FinalModifier4096 = hit.Context.FinalModifier4096 / 4 };
        else hit.Cancelled = true;
    }
}

internal sealed class CounterHook : IBattleEventHook
{
    public int Priority => 200;
    public void OnBeforeHit(BattleWorld world, HitEvent hit)
    {
        var attacker = world.Units[hit.Request.Source];
        var defender = world.Units[hit.Request.Target];
        if (attacker.Team == defender.Team || defender.Skills.CounterTicks == 0 ||
            hit.Move.Base.Category is not ("Physical" or "Special")) return;
        hit.Cancelled = true;
        world.Counter(hit.Request, hit.Context);
    }
}

internal sealed class AbsorbHook : IBattleEventHook
{
    public int Priority => 100;
    public void OnBeforeHit(BattleWorld world, HitEvent hit)
    {
        var unit = world.Units[hit.Request.Target];
        if (unit.Build.Ability != "lightningrod" || hit.Move.Base.Type != "Electric") return;
        var stages = unit.Build.Stages;
        unit.Build = unit.Build with { Stages = stages with { Spa = Math.Min(6, stages.Spa + 1) } };
        hit.Cancelled = true;
    }
}

internal sealed class PivotHook : IBattleEventHook
{
    public int Priority => 0;
    public void OnAfterHit(BattleWorld world, HitEvent hit)
    {
        if (hit.Move.Id is "uturn" or "voltswitch" or "flipturn" && hit.Damage > 0) world.Pivot(hit.Request.Source, hit.Move.Id);
    }
}
