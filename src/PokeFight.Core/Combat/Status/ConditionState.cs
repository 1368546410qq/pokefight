using System.Text.Json;
using PokeFight.Core.Data;
using PokeFight.Core.Formulas;

namespace PokeFight.Core.Combat;

// Major conditions travel with a reserve. Temporary restrictions end on leaving the field.
public sealed class ConditionState
{
    public int Remaining { get; internal set; }
    public int Confusion { get; internal set; }
    public int Torment { get; internal set; }
    public int Drowsy { get; internal set; }
    public bool Trapped { get; internal set; }
    public bool Infatuated { get; internal set; }
    public int Taunt { get; internal set; }
    public int Encore { get; internal set; }
    public int HealBlock { get; internal set; }
    public int Disable { get; internal set; }
    public int LastSlot { get; internal set; } = -1;
    public int EncoreSlot { get; internal set; } = -1;
    public int DisabledSlot { get; internal set; } = -1;
    internal int Stockpile, SeedAge, WishTicks, PerishTicks;
    internal int SeedSlot = -1;
    internal bool AquaRing, Ingrain, Charged, Cursed, Nightmare, Tarred;
    internal int DestinyTicks, GrudgeTicks, MagnetTicks, PowderTicks;
    internal int Embargo, Electrify, MagicCoat, Snatch, AimTicks, Imprison;
    internal string? OriginalAbility;
    internal void ChangeAbility(PokemonEntity unit, string ability)
    {
        OriginalAbility ??= unit.Build.Ability;
        unit.Build = unit.Build with { Ability = ability };
    }
    internal int Pulse, ToxicStage, BindAge, SpeedAge, ShadowAge;
    internal int LastX, LastZ;
    internal bool Jump;
    internal void ResetMajor(MajorStatus kind)
    {
        Pulse = ToxicStage = LastX = LastZ = 0;
        Jump = false;
        Remaining = kind switch { MajorStatus.Sleep => 240, MajorStatus.Freeze => 180, _ => 0 };
    }
    internal void Leave()
    {
        Stockpile = SeedAge = WishTicks = PerishTicks = 0;
        SeedSlot = -1;
        AquaRing = Ingrain = Charged = Cursed = Nightmare = Tarred = false;
        DestinyTicks = GrudgeTicks = MagnetTicks = PowderTicks = 0;
        Embargo = Electrify = MagicCoat = Snatch = AimTicks = Imprison = 0;
        OriginalAbility = null;
        Trapped = Infatuated = false;
        Torment = Drowsy = 0;
        Confusion = Taunt = Encore = HealBlock = Disable = Pulse = ToxicStage = BindAge = SpeedAge = ShadowAge = 0;
        LastSlot = EncoreSlot = DisabledSlot = -1;
        LastX = LastZ = 0;
        Jump = false;
    }
}

public sealed partial class BattleWorld
{
    private static bool CanInflict(PokemonEntity u, MajorStatus kind, Terrain terrain, Weather weather)
    {
        var b = u.Build;
        if (u.Hp == 0 || !u.IsAirborne && terrain == Terrain.Misty || b.Ability == "purifyingsalt" ||
            b.Ability == "leafguard" && weather is Weather.Sun or Weather.HarshSun) return false;
        return kind switch
        {
            MajorStatus.Burn => !b.HasType("Fire") && b.Ability is not ("waterveil" or "waterbubble"),
            MajorStatus.Poison or MajorStatus.Toxic => !b.HasType("Steel") && !b.HasType("Poison") && b.Ability is not ("immunity" or "pastelveil"),
            MajorStatus.Paralysis => !b.HasType("Electric") && b.Ability != "limber",
            MajorStatus.Freeze => !b.HasType("Ice") && b.Ability != "magmaarmor" && weather is not (Weather.Sun or Weather.HarshSun),
            MajorStatus.Sleep => (u.IsAirborne || terrain != Terrain.Electric) && b.Ability is not ("insomnia" or "vitalspirit" or "sweetveil"),
            _ => false
        };
    }

    private static void Cure(PokemonEntity u)
    {
        u.Build = u.Build with { Status = MajorStatus.None };
        u.Conditions.ResetMajor(MajorStatus.None);
    }

    public bool TryInflict(int slot, MajorStatus kind)
    {
        var u = _units[slot];
        if (!Inflict(u, kind, Terrain, Weather)) return false;
        CheckHeld(u);
        return true;
    }
    internal static bool Inflict(PokemonEntity u, MajorStatus kind, Terrain terrain, Weather weather)
    {
        if (u.Build.Status != MajorStatus.None || !CanInflict(u, kind, terrain, weather)) return false;
        u.Build = u.Build with { Status = kind };
        u.Conditions.ResetMajor(kind);
        if (kind is MajorStatus.Freeze or MajorStatus.Sleep)
        {
            if (u.Skills.CounterTicks > 0) u.Skills.EndCounter();
            else if (u.Skills.Cast is { Released: false }) u.Skills.Cast = null;
        }
        return true;
    }

    private void ApplyCondition(PokemonEntity u, JsonElement effect, DamageContext context)
    {
        if (u.Hp <= 0) return;
        if (effect.TryGetProperty("status", out var status))
        {
            var kind = status.GetString() switch
            {
                "brn" => MajorStatus.Burn,
                "psn" => MajorStatus.Poison,
                "tox" => MajorStatus.Toxic,
                "frz" => MajorStatus.Freeze,
                "slp" => MajorStatus.Sleep,
                "par" => MajorStatus.Paralysis,
                _ => MajorStatus.None
            };
            Inflict(u, kind, context.Terrain, context.Weather);
        }
        if (!effect.TryGetProperty("volatileStatus", out var flag)) return;
        var c = u.Conditions;
        switch (flag.GetString())
        {
            case "embargo": c.Embargo = 300; break;
            case "electrify": c.Electrify = 120; break;
            case "nightmare" when u.Build.Status == MajorStatus.Sleep: c.Nightmare = true; break;
            case "tarshot": c.Tarred = true; break;
            case "powder": c.PowderTicks = 120; break;
            case "telekinesis": c.MagnetTicks = 180; break;
            case "yawn" when u.Build.Status == MajorStatus.None && c.Drowsy == 0: c.Drowsy = 180; break;
            case "torment": c.Torment = 18 * TickRate; break;
            case "attract" when u.Build.Ability != "oblivious": c.Infatuated = true; break;
            case "healblock": c.HealBlock = 360; break;
            case "partiallytrapped":
                u.BoundTicks = 480;
                c.BindAge = 0;
                break;
            case "flinch" when !u.IsDynamaxed && u.Build.Ability != "innerfocus":
                if (u.Skills.Cast is { Released: false } cast && cast.Move.Realtime.ChargeRule.Interruptible == "super_armor") break;
                if (u.Skills.Cast is { Released: false }) u.Skills.Cast = null;
                u.Skills.StunTicks = Math.Max(24, u.Skills.StunTicks);
                break;
            case "confusion" when u.Build.Ability != "owntempo" && (context.Terrain != Terrain.Misty || u.IsAirborne):
                c.Confusion = 360; break;
            case "taunt" when u.Build.Ability != "oblivious":
                c.Taunt = 360;
                if (u.Skills.Cast is { Released: false, Move.Base.Category: "Status" }) u.Skills.Cast = null;
                break;
            case "encore" when c.LastSlot >= 0 && c.Encore == 0:
                c.Encore = 360; c.EncoreSlot = c.LastSlot; break;
            case "disable" when c.LastSlot >= 0:
                c.Disable = 360; c.DisabledSlot = c.LastSlot; break;
        }
    }

    private void Secondary(PokemonEntity u, CompiledMoveDef move, DamageContext context)
    {
        ApplyCondition(u, move.Base.Effects, context);
        if (u.Build.Ability == "shielddust" || !move.Base.Effects.TryGetProperty("secondaries", out var effects) ||
            effects.ValueKind != JsonValueKind.Array) return;
        foreach (var e in effects.EnumerateArray())
        {
            bool changesStats = e.TryGetProperty("boosts", out var boosts);
            if (!changesStats && !e.TryGetProperty("status", out _) && !e.TryGetProperty("volatileStatus", out _)) continue;
            if (e.TryGetProperty("chance", out var chance) && NextRandom(100) >= chance.GetInt32()) continue;
            if (Side(u.Team).Safeguard == 0) ApplyCondition(u, e, context);
            if (changesStats && u.Hp > 0 && Side(u.Team).Mist == 0) ApplyBoosts(u, boosts);
        }
    }

    private void Residual(int slot, string cause, int amount)
    {
        var u = _units[slot];
        if (u.Hp <= 0 || u.Build.Ability == "magicguard") return;
        var damage = Math.Min(u.Hp, Math.Max(1, amount));
        u.TakeDamage(damage);
        CheckHeld(u);
        _events.Add(new(slot, cause, "hazard", new(u.Position.X, u.Position.Z), slot, damage));
    }
}
