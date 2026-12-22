using PokeFight.Core.Combat.Skills;
using PokeFight.Core.Formulas;

namespace PokeFight.Core.Combat;

// Guard and counter resolve first. Absorption and contact reactions precede a pivot.
internal sealed class AbilityHook : IBattleEventHook
{
    public int Priority => 100;
    internal static bool Absorbs(PokemonEntity source, PokemonEntity target, string type) =>
        source.Build.Ability is not ("moldbreaker" or "teravolt" or "turboblaze") &&
        (target.Build.Ability, type) is ("lightningrod" or "voltabsorb", "Electric") or ("stormdrain" or "waterabsorb" or "dryskin", "Water");
    public void OnBeforeHit(BattleWorld world, HitEvent hit)
    {
        var attacker = world.Units[hit.Request.Source];
        var u = world.Units[hit.Request.Target];
        var m = hit.Move.Base;
        if (m.Id is "gmaxfireball" or "gmaxhydrosnipe" or "gmaxdrumsolo" or "searingsunrazesmash" or "menacingmoonrazemaelstrom" or "lightthatburnsthesky") return;
        if (attacker.Build.Ability is "moldbreaker" or "teravolt" or "turboblaze") return;
        switch (u.Build.Ability, m.Type)
        {
            case ("lightningrod", "Electric") or ("stormdrain", "Water"):
                var s = u.Build.Stages;
                u.Build = u.Build with { Stages = s with { Spa = Math.Min(6, s.Spa + 1) } };
                hit.Cancelled = true;
                break;
            case ("waterabsorb" or "dryskin", "Water") or ("voltabsorb", "Electric"):
                u.Heal(Math.Max(1, u.MaxHp / 4));
                hit.Cancelled = true;
                break;
            case ("disguise", _) when !u.DisguiseBroken && u.SubstituteHp == 0 && m.Category != "Status":
                if (!world.CanDamage(attacker, u, hit)) return;
                u.DisguiseBroken = true;
                u.GrantImmunity(15);
                world.BreakDisguise(hit.Request.Target);
                hit.Cancelled = true;
                break;
        }
    }
    public void OnAfterHit(BattleWorld world, HitEvent hit) => world.ContactReaction(hit);
}

public sealed partial class BattleWorld
{
    internal bool CanDamage(PokemonEntity source, PokemonEntity target, HitEvent hit) =>
        _formula.Calculate(source.Build, target.Build, hit.Move, hit.Context with
        {
            PowerOverride = hit.Context.PowerOverride ?? (hit.Move.Base.BasePower == 0 ? 1 : null),
            SourceAirborne = source.IsAirborne, TargetAirborne = target.IsAirborne
        }) > 0;

    internal void BreakDisguise(int slot)
    {
        var u = _units[slot];
        Residual(slot, "disguise", u.MaxHp / 8);
        _events.Add(new(slot, "disguise", "disguise", new(u.Position.X, u.Position.Z)));
    }

    internal void ContactReaction(HitEvent hit)
    {
        int slot = hit.Request.Source;
        var u = _units[slot];
        if (!hit.Move.Base.Flags.Contains("contact") || u.Build.Ability == "longreach" || u.Build.Item == "protectivepads" ||
            u.Build.Item == "punchingglove" && hit.Move.Base.Flags.Contains("punch")) return;
        var ability = _units[hit.Request.Target].Build.Ability;
        switch (ability)
        {
            case "roughskin" or "ironbarbs": Residual(slot, ability, u.MaxHp / 8); break;
            case "flamebody" or "static" or "poisonpoint" when NextRandom(100) < 30:
                TryInflict(slot, ability == "static" ? MajorStatus.Paralysis : ability == "flamebody" ? MajorStatus.Burn : MajorStatus.Poison);
                break;
            case "cursedbody" when NextRandom(100) < 30:
                for (int i = 0; i < u.Skills.Moves.Count; i++) if (u.Skills.Moves[i].Id == hit.Move.Id)
                {
                    u.Conditions.DisabledSlot = i;
                    u.Conditions.Disable = 360;
                }
                break;
        }
    }
}
