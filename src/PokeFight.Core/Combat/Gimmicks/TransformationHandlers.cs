using PokeFight.Core.Combat.Skills;
using PokeFight.Core.Data;

namespace PokeFight.Core.Combat;

internal static class MegaHandler
{
    internal static Species? Resolve(DataRegistry data, PokemonEntity unit)
    {
        var b = unit.Build;
        if (unit.IsMega || b.Species.IsMega) return null;
        if (b.Species.Id == "rayquaza" && data.Items.GetValueOrDefault(b.Item)?.ZMove == null && unit.Skills.Moves.Any(m => m.Id == "dragonascent"))
            return data.Species["rayquazamega"];
        return data.Items.TryGetValue(b.Item, out var item) && item.MegaStone?.TryGetValue(b.Species.Id, out var to) == true
            ? data.Species[to] : null;
    }

    internal static SkillEvent Apply(int slot, PokemonEntity unit, Species form)
    {
        unit.BeforeMega = unit.Build;
        unit.Build = unit.Build.ChangeForm(form, form.Abilities["0"]);
        return new(slot, form.Id, "SpriteFormChanged", new(unit.Position.X, unit.Position.Z));
    }

    internal static void End(PokemonEntity unit)
    {
        if (unit.BeforeMega is not { } original) return;
        unit.Build = unit.Build.ChangeForm(original.Species, original.Ability);
        unit.BeforeMega = null;
    }
}

internal static class TeraHandler
{
    internal static bool CanActivate(DataRegistry data, PokemonEntity unit) =>
        unit.Build.TeraType == null && data.TypeChart.ContainsKey(unit.PlannedTera);

    internal static SkillEvent Apply(int slot, PokemonEntity unit)
    {
        var type = unit.PlannedTera;
        unit.Build = unit.Build with { TeraType = type, ChangedType = null };
        return new(slot, type, "terastallize", new(unit.Position.X, unit.Position.Z));
    }

    internal static void End(PokemonEntity unit)
    {
        if (unit.Build.TeraType != null) unit.Build = unit.Build with { TeraType = null };
    }
}
