using System.Collections.Immutable;
using System.Text.Json;

namespace PokeFight.Core.Data;

public sealed record BaseStats(int Hp, int Atk, int Def, int Spa, int Spd, int Spe);

public sealed record Species(string Id, int Num, string Name, string BaseSpecies, string Forme,
    ImmutableArray<string> Types, BaseStats BaseStats, double WeightKg, string Prevo,
    ImmutableDictionary<string, string> Abilities, ImmutableArray<string> Learnset,
    string? GmaxMove = null, string? GmaxForm = null, bool CannotDynamax = false, string? Tier = null, string? DoublesTier = null)
{
    public bool IsGmax => Forme.EndsWith("Gmax", StringComparison.Ordinal);
    public bool IsMega => Forme.Split('-').Contains("Mega");
}

public sealed record Nature(string Id, string Name, string? Plus, string? Minus);
public sealed record Ability(string Id, int Num, string Name, string Description);
public sealed record Item(string Id, int Num, string Name, string Description, bool IsBerry,
    ImmutableDictionary<string, string>? MegaStone = null, string? ZMove = null, string? ZType = null,
    string? ZFrom = null, ImmutableArray<string> ZUsers = default);

public sealed record MoveUpgrade(string Id, int? ZPower = null, int? MaxPower = null,
    JsonElement ZBoost = default, string? ZEffect = null);

public sealed record MoveDef(string Id, int Num, string Name, string Description, string Type,
    string Category, int BasePower, int BasePP, JsonElement Accuracy, int Priority,
    string Target, ImmutableArray<string> Flags, JsonElement Effects);

public sealed record TargetingDef(string Mode, bool AutoLock, double Range, double Radius,
    double AccuracyScaleFactor, double ScatterRadius);
public sealed record ChargeRule(string MoveMode, string Interruptible, double DodgeCancelBeforeRatio);
public sealed record Verticality(string HitLayer, ImmutableArray<JsonElement> BonusAgainstStates, bool EvadableByJumpPeak);
public sealed record DoublesRule(string TargetScope, bool FriendlyFire, double SpreadMultiplier);

public sealed record RealtimeMoveDef(string Id, string ShowdownId, int EffectivePP, double CooldownSec,
    int Priority, double ChargeTimeSec, string Archetype, TargetingDef Targeting,
    ChargeRule ChargeRule, Verticality Verticality, DoublesRule Doubles,
    ImmutableArray<JsonElement> Timeline, ImmutableArray<JsonElement> EnvironmentModifiers, JsonElement Vfx);

public sealed record CompiledMoveDef(MoveDef Base, RealtimeMoveDef Realtime)
{
    public bool ZPowered { get; init; }
    public string Id => Base.Id;
    public int EffectivePP => Realtime.EffectivePP;
    public double CooldownSec => Realtime.CooldownSec;
    public int Priority => Realtime.Priority;
    public double ChargeTimeSec => Realtime.ChargeTimeSec;
    public TargetingDef Targeting => Realtime.Targeting;
}
