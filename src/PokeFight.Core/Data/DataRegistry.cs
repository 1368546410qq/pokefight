using System.Collections.Frozen;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PokeFight.Core.Data;

public sealed class DataRegistry
{
    internal static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        AllowDuplicateProperties = false
    };

    public IReadOnlyDictionary<string, Species> Species { get; }
    internal FrozenSet<string> Evolvable { get; }
    public IReadOnlyDictionary<string, Nature> Natures { get; }
    public IReadOnlyDictionary<string, Ability> Abilities { get; }
    public IReadOnlyDictionary<string, Item> Items { get; }
    public IReadOnlyDictionary<string, FrozenDictionary<string, double>> TypeChart { get; }
    public IReadOnlyDictionary<string, MoveUpgrade> Upgrades { get; }
    public IReadOnlyDictionary<string, CompiledMoveDef> MaxMoves { get; }
    public IReadOnlySet<string> CustomMoves { get; }
    public IReadOnlyDictionary<string, CompiledMoveDef> Moves { get; }
    public Localization Zh { get; }

    public static DataRegistry Load(string dataDirectory) =>
        new(Path.Combine(dataDirectory, "generated"), Path.Combine(dataDirectory, "custom_moves"));

    public static DataRegistry Load(string generatedDirectory, string? customDirectory) =>
        new(generatedDirectory, customDirectory);

    private DataRegistry(string generated, string? custom)
    {
        T Read<T>(string file)
        {
            var path = Path.Combine(generated, file + ".json");
            using var stream = File.OpenRead(path);
            try
            {
                return JsonSerializer.Deserialize<T>(stream, Json) ?? throw new InvalidDataException(path);
            }
            catch (JsonException e)
            {
                throw new InvalidDataException($"{path}: {e.Message}", e);
            }
        }

        Dictionary<string, T> Index<T>(string file, Func<T, string> key)
        {
            var result = new Dictionary<string, T>(StringComparer.Ordinal);
            foreach (var entry in Read<T[]>(file))
            {
                if (entry is null || string.IsNullOrWhiteSpace(key(entry)) || !result.TryAdd(key(entry), entry))
                    throw new InvalidDataException($"{file}: missing or duplicate ID");
            }
            return result;
        }

        Species = Index<Species>("pokedex", s => s.Id).ToFrozenDictionary();
        Evolvable = Species.Values.Select(s => s.Prevo).Where(id => id.Length > 0).ToFrozenSet();
        Abilities = Index<Ability>("abilities", a => a.Id).ToFrozenDictionary();
        Items = Index<Item>("items", i => i.Id).ToFrozenDictionary();
        foreach (var stone in Items.Values.Where(i => i.MegaStone != null))
            foreach (var (from, to) in stone.MegaStone!)
                if (!Species.TryGetValue(from, out var original) || !Species.TryGetValue(to, out var mega) ||
                    original.IsMega || !mega.IsMega || original.BaseSpecies != mega.BaseSpecies || original.BaseStats.Hp != mega.BaseStats.Hp || !mega.Abilities.ContainsKey("0"))
                    throw new InvalidDataException($"{stone.Id}: invalid Mega evolution {from} -> {to}");
        Natures = Index<Nature>("natures", n => n.Id).ToFrozenDictionary();
        var chart = Read<Dictionary<string, Dictionary<string, double>>>("type_chart");
        if (Natures.Count != 25 || chart.Count != 18 || chart.Values.Any(row => row.Count != 18 ||
            row.Any(pair => !chart.ContainsKey(pair.Key) || pair.Value is not (0 or 0.5 or 1 or 2))))
            throw new InvalidDataException("Expected 25 natures and an 18 by 18 type chart.");
        TypeChart = chart.ToFrozenDictionary(x => x.Key, x => x.Value.ToFrozenDictionary());

        var moves = Index<MoveDef>("moves_base", m => m.Id);
        var realtime = Index<RealtimeMoveDef>("moves_realtime_fallback", m => m.Id);
        if (moves.Count == 0 || moves.Count != realtime.Count)
            throw new InvalidDataException("Base and fallback move counts must match and be nonzero.");
        foreach (var (id, move) in moves)
        {
            if (!realtime.TryGetValue(id, out var rt) || rt.ShowdownId != id || !chart.ContainsKey(move.Type))
                throw new InvalidDataException($"{id}: invalid move type or missing fallback");
            MoveOverrides.Validate(rt);
        }
        CustomMoves = custom != null && Directory.Exists(custom)
            ? MoveOverrides.Apply(custom, realtime).ToFrozenSet(StringComparer.Ordinal)
            : FrozenSet<string>.Empty;
        Moves = moves.ToFrozenDictionary(p => p.Key, p => new CompiledMoveDef(p.Value, realtime[p.Key]));
        Upgrades = Index<MoveUpgrade>("move_upgrades", m => m.Id).ToFrozenDictionary();
        Zh = Localization.LoadIfPresent(generated);
        MaxMoves = Moves.Values.Where(m => m.Base.Effects.GetProperty("isMax").ValueKind == JsonValueKind.True && m.Id != "maxguard")
            .ToFrozenDictionary(m => m.Base.Type);
        if (MaxMoves.Count != TypeChart.Count || Upgrades.Keys.Any(id => !Moves.ContainsKey(id)) || Moves.Values.Any(m =>
            !Upgrades.ContainsKey(m.Id) && m.Base.Effects.GetProperty("isMax").ValueKind == JsonValueKind.False &&
            m.Base.Effects.GetProperty("isZ").ValueKind == JsonValueKind.False)) throw new InvalidDataException("Incomplete move upgrades");
        foreach (var item in Items.Values.Where(i => i.ZMove != null))
            if (!Moves.TryGetValue(item.ZMove!, out var z) || z.Base.Effects.GetProperty("isZ").GetString() != item.Id ||
                (item.ZType != null ? item.ZType != z.Base.Type : item.ZUsers.IsDefaultOrEmpty || item.ZUsers.Any(id => !Species.ContainsKey(id)) || item.ZFrom == null || !Upgrades.ContainsKey(item.ZFrom)))
                throw new InvalidDataException($"{item.Id}: invalid Z crystal");
        foreach (var species in Species.Values)
        {
            if ((species.GmaxMove == null) != (species.GmaxForm == null) || species.GmaxMove != null &&
                (!Moves.TryGetValue(species.GmaxMove, out var max) || max.Base.Effects.GetProperty("isMax").ValueKind != JsonValueKind.String ||
                !Species.TryGetValue(species.GmaxForm!, out var form) || !form.IsGmax))
                throw new InvalidDataException($"{species.Id}: invalid Gigantamax form");
            if (!Species.ContainsKey(species.BaseSpecies) || species.Types.Any(t => !chart.ContainsKey(t)) ||
                species.Abilities.Values.Any(a => !Abilities.ContainsKey(a)) || species.Learnset.Any(m => !Moves.ContainsKey(m)))
                throw new InvalidDataException($"{species.Id}: unknown species, type, ability or move reference");
        }
    }
}
