using PokeFight.Core.Data;

namespace PokeFight.Core.Formulas;

public readonly record struct StatStages(int Atk = 0, int Def = 0, int Spa = 0, int Spd = 0,
    int Spe = 0, int Accuracy = 0, int Evasion = 0)
{
    public static int Apply(int stat, int stage)
    {
        stage = Math.Clamp(stage, -6, 6);
        return Math.Max(1, stage >= 0 ? stat * (2 + stage) / 2 : stat * 2 / (2 - stage));
    }

    public static double AccuracyMultiplier(int stage)
    {
        stage = Math.Clamp(stage, -6, 6);
        return stage >= 0 ? (3 + stage) / 3d : 3d / (3 - stage);
    }

    public double AimScaleAgainst(StatStages target) => AccuracyMultiplier(Accuracy) / AccuracyMultiplier(target.Evasion);
}

public sealed record Combatant
{
    public Species Species { get; }
    public int Level { get; }
    public BaseStats Stats { get; }
    public string Ability { get; init; } = "";
    public string Item { get; init; } = "";
    public string? TeraType { get; init; }
    public StatStages Stages { get; init; }
    public bool Burned { get; init; }
    public bool Paralyzed { get; init; }

    public bool HasType(string type) => TeraType != null ? TeraType == type : Species.Types.Contains(type);
    public bool Floats => HasType("Flying") || Ability == "levitate";

    public Combatant(Species species, Nature nature, int level = 50, BaseStats? ivs = null, BaseStats? evs = null)
    {
        if (level is < 1 or > 100) throw new ArgumentOutOfRangeException(nameof(level));
        Species = species;
        Level = level;
        ivs ??= new(31, 31, 31, 31, 31, 31);
        evs ??= new(0, 0, 0, 0, 0, 0);
        int[] effort = [evs.Hp, evs.Atk, evs.Def, evs.Spa, evs.Spd, evs.Spe];
        if (effort.Any(v => v is < 0 or > 252) || effort.Sum() > 510)
            throw new ArgumentOutOfRangeException(nameof(evs));

        int Stat(string key, int value, int iv, int ev)
        {
            if (iv is < 0 or > 31) throw new ArgumentOutOfRangeException(nameof(ivs));
            int scaled = (2 * value + iv + ev / 4) * level / 100;
            if (key == "hp") return species.Id == "shedinja" ? 1 : scaled + level + 10;
            int naturePercent = nature.Plus == key ? 110 : nature.Minus == key ? 90 : 100;
            return unchecked((ushort)((scaled + 5) * naturePercent)) / 100;
        }

        var b = species.BaseStats;
        Stats = new(Stat("hp", b.Hp, ivs.Hp, evs.Hp), Stat("atk", b.Atk, ivs.Atk, evs.Atk),
            Stat("def", b.Def, ivs.Def, evs.Def), Stat("spa", b.Spa, ivs.Spa, evs.Spa),
            Stat("spd", b.Spd, ivs.Spd, evs.Spd), Stat("spe", b.Spe, ivs.Spe, evs.Spe));
    }
}
