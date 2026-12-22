using PokeFight.Core.Combat.Skills;
using PokeFight.Core.Formulas;

namespace PokeFight.Core.Combat.Switching;

public sealed class EntryHazards
{
    public bool Steelsurge { get; private set; }
    public bool Rocks { get; private set; }
    public bool Web { get; private set; }
    public int Spikes { get; private set; }
    public int ToxicSpikes { get; private set; }
    public void Add(string id)
    {
        switch (id)
        {
            case "gmaxsteelsurge": Steelsurge = true; break;
            case "stealthrock": Rocks = true; break;
            case "spikes": Spikes = Math.Min(3, Spikes + 1); break;
            case "toxicspikes": ToxicSpikes = Math.Min(2, ToxicSpikes + 1); break;
            case "stickyweb": Web = true; break;
        }
    }
    public void Clear() { Steelsurge = Rocks = Web = false; Spikes = ToxicSpikes = 0; }
    internal void Apply(PokemonEntity unit, DamageFormula formula, Terrain terrain, Weather weather)
    {
        var b = unit.Build;
        if (b.Item == "heavydutyboots") return;
        if (Steelsurge && b.Ability != "magicguard") unit.TakeDamage(Math.Max(1, (int)(unit.MaxHp * formula.Effectiveness("Steel", b, weather) / 8)));
        if (Rocks && b.Ability != "magicguard")
        {
            var types = b.Species.Types;
            double factor = formula.Effectiveness("Rock", b.TeraType ?? types[0], b.TeraType == null && types.Length == 2 ? types[1] : null);
            unit.TakeDamage(Math.Max(1, (int)(unit.MaxHp * factor / 8)));
        }
        if (unit.IsAirborne || unit.Hp == 0) return;
        if (Spikes > 0 && b.Ability != "magicguard") unit.TakeDamage(Math.Max(1, unit.MaxHp / (Spikes switch { 1 => 8, 2 => 6, _ => 4 })));
        if (unit.Hp == 0) return;
        if (b.HasType("Poison")) ToxicSpikes = 0;
        else if (ToxicSpikes > 0)
            BattleWorld.Inflict(unit, ToxicSpikes == 2 ? MajorStatus.Toxic : MajorStatus.Poison, terrain, weather);
        if (Web && b.Ability is not ("clearbody" or "whitesmoke") && b.Item != "clearamulet")
            unit.Build = unit.Build with { Stages = b.Stages with { Spe = Math.Max(-6, b.Stages.Spe - 1) } };
    }
}

internal sealed class SwitchHook : IBattleEventHook
{
    public int Priority => 50;
    public void OnSwitchIn(BattleWorld world, PokemonEntity unit)
    {
        world.ApplyEntry(unit);
    }
    public void OnAfterHit(BattleWorld world, HitEvent hit)
    {
        var source = world.Units[hit.Request.Source];
        switch (hit.Move.Id)
        {
            case "rapidspin" or "mortalspin":
                if (world.Teams.Count != 0) world.Teams[source.Team].Hazards.Clear();
                source.BoundTicks = 0;
                source.Conditions.SeedSlot = -1;
                if (hit.Move.Id == "mortalspin") break;
                var stages = source.Build.Stages;
                source.Build = source.Build with { Stages = stages with { Spe = Math.Min(6, stages.Spe + 1) } };
                break;
        }
    }
}
