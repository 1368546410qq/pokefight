using PokeFight.Core.Data;

namespace PokeFight.Core.Formulas;

public enum Weather { Clear, Sun, Rain, Sandstorm, Snow, HarshSun, HeavyRain, StrongWinds }
public enum Terrain { None, Electric, Grassy, Misty, Psychic }

// Standalone calculations default to the maximum non-critical roll. The world samples unset values.
public sealed record DamageContext(int? Roll = null, bool? Critical = null, int TargetsHit = 1,
    Weather Weather = Weather.Clear, Terrain Terrain = Terrain.None, bool SourceAirborne = false,
    bool TargetAirborne = false, int? PowerOverride = null, int FinalModifier4096 = 4096, bool WonderRoom = false);

public sealed class DamageFormula(DataRegistry data)
{
    private static readonly DamageContext Default = new();

    public double Effectiveness(string type, string first, string? second = null)
    {
        var row = data.TypeChart[type];
        return row[first] * (second == null || first == second ? 1 : row[second]);
    }

    public double Effectiveness(string type, Combatant target, Weather weather)
    {
        var types = target.Species.Types;
        var effectiveness = target.SingleType is string tera ? Effectiveness(type, tera)
            : Effectiveness(type, types[0], types.Length == 2 ? types[1] : null);
        if (type == "Ground" && target.Gravity && target.HasType("Flying"))
            effectiveness = target.SingleType == null && types.Length == 2 ? Effectiveness(type, types[0] == "Flying" ? types[1] : types[0]) : 1;
        if (weather == Weather.StrongWinds && target.HasType("Flying") && Effectiveness(type, "Flying") > 1)
            effectiveness /= 2;
        return effectiveness;
    }

    public double Effectiveness(MoveDef move, Combatant target, Weather weather)
    {
        var chart = Effectiveness(move.Type, target, weather);
        return move.Id switch
        {
            "freezedry" when target.HasType("Water") => chart * 4,
            "flyingpress" => chart * Effectiveness("Flying", target, weather),
            _ => chart
        };
    }

    public static double Stab(Combatant source, string type)
    {
        bool original = (source.ChangedType == null || source.TeraType != null) && source.Species.Types.Contains(type);
        bool current = source.HasType(type);
        if (!original && !current) return 1;
        bool sameTera = original && source.TeraType == type;
        if (source.Ability == "adaptability" && current) return sameTera ? 2.25 : 2;
        return sameTera ? 2 : 1.5;
    }

    // Showdown's 12-bit fixed-point modifier rounds exact halves down.
    private static int Modify(int value, int modifier) => (int)(((long)value * modifier + 2047) / 4096);

    // Resolve a per-hit copy so ability hooks, berries, screens and damage all see the same move.
    public static CompiledMoveDef ResolveMove(Combatant source, CompiledMoveDef move)
    {
        if (move.Id != "terablast" || source.TeraType is not string type) return move;
        int attack = StatStages.Apply(source.Stats.Atk, source.Stages.Atk);
        int special = StatStages.Apply(source.Stats.Spa, source.Stages.Spa);
        string category = attack > special ? "Physical" : "Special";
        if (move.Base.Type == type && move.Base.Category == category) return move;
        return move with { Base = move.Base with { Type = type, Category = category } };
    }

    public int Calculate(Combatant source, Combatant target, CompiledMoveDef move, DamageContext? context = null)
    {
        var c = context ?? Default;
        if (c.Roll is < 85 or > 100 || c.TargetsHit < 1 || c.PowerOverride is < 0 or > 65535 ||
            c.FinalModifier4096 is < 0 or > 65535) throw new ArgumentOutOfRangeException(nameof(context));
        var m = ResolveMove(source, move).Base;
        int power = c.PowerOverride ?? m.BasePower;
        if (m.Category == "Status" || power == 0 || c.FinalModifier4096 == 0) return 0;
        bool grounded = !target.Floats && !c.TargetAirborne;
        bool sourceGrounded = !source.Floats && !c.SourceAirborne;
        if (m.Type == "Ground" && !target.Gravity && target.Ability == "levitate" ||
            c.Terrain == Terrain.Psychic && grounded && move.Priority > 0 ||
            c.Weather == Weather.HarshSun && m.Type == "Water" ||
            c.Weather == Weather.HeavyRain && m.Type == "Fire") return 0;
        var effectiveness = Effectiveness(m, target, c.Weather);
        if (effectiveness == 0) return 0;
        if (target.Ability == "thickfat" && m.Type is "Fire" or "Ice" && m.Id != "gmaxfireball") power = Math.Max(1, Modify(power, 2048));

        if (sourceGrounded && (c.Terrain, m.Type) is (Terrain.Electric, "Electric") or
            (Terrain.Grassy, "Grass") or (Terrain.Psychic, "Psychic")) power = Modify(power, 5325);
        if (grounded && (c.Terrain == Terrain.Misty && m.Type == "Dragon" ||
            c.Terrain == Terrain.Grassy && m.Id is "earthquake" or "bulldoze" or "magnitude"))
            power = Math.Max(1, Modify(power, 2048));

        bool physical = m.Category == "Physical";
        bool useDef = physical || m.Id is "psyshock" or "psystrike" or "secretsword";
        if (c.WonderRoom) useDef = !useDef;
        var user = m.Id == "foulplay" ? target : source;
        int offense = m.Id == "bodypress" ? source.Stages.Def : physical ? user.Stages.Atk : user.Stages.Spa;
        int attack = m.Id == "bodypress" ? source.Stats.Def : physical ? user.Stats.Atk : user.Stats.Spa;
        int defense = useDef ? target.Stages.Def : target.Stages.Spd;
        bool critical = c.Critical == true;
        int atk = StatStages.Apply(attack, critical ? Math.Max(0, offense) : offense);
        int def = StatStages.Apply(useDef ? target.Stats.Def : target.Stats.Spd, critical ? Math.Min(0, defense) : defense);
        bool guts = physical && source.Ability == "guts" && source.Status != MajorStatus.None;
        bool choice = m.Effects.GetProperty("isMax").ValueKind == System.Text.Json.JsonValueKind.False && source.Item == (physical ? "choiceband" : "choicespecs");
        if (guts || choice) atk = Modify(atk, guts && choice ? 9216 : 6144);
        if (physical && source.Ability is "hugepower" or "purepower") atk *= 2;
        if (!useDef && target.Item == "assaultvest" || target.Item == "eviolite" && data.Evolvable.Contains(target.Species.Id))
            def = Modify(def, 6144);
        if (useDef && c.Weather == Weather.Snow && target.HasType("Ice") ||
            !useDef && c.Weather == Weather.Sandstorm && target.HasType("Rock")) def = Modify(def, 6144);

        // Gen 9 ordering matters. Never combine the modifiers into one floating-point product.
        int damage = (int)((2 * source.Level / 5 + 2) * (long)power * atk / def / 50) + 2;
        if (c.TargetsHit >= 2) damage = Modify(damage, (int)(4096 * move.Realtime.Doubles.SpreadMultiplier));
        if (m.Type is "Water" or "Fire")
        {
            bool sun = c.Weather is Weather.Sun or Weather.HarshSun;
            bool rain = c.Weather is Weather.Rain or Weather.HeavyRain;
            if (sun || rain) damage = Modify(damage, sun == (m.Type == "Fire") ? 6144 : 2048);
        }
        if (critical) damage = damage * 3 / 2;
        damage = (int)((long)damage * (c.Roll ?? 100) / 100);
        damage = Modify(damage, (int)(4096 * Stab(source, m.Type)));
        damage = (int)(damage * effectiveness);
        if (physical && source.Burned && !guts && m.Id != "facade") damage = Modify(damage, 2048);
        int final = c.FinalModifier4096;
        if (source.Item == "lifeorb") final = (final * 5324 + 2048) / 4096;
        damage = Modify(damage, final);
        return unchecked((ushort)Math.Max(1, damage));
    }
}
