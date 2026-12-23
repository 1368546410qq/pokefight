using System.Collections.Frozen;
using System.Text.Json;

namespace PokeFight.Core.Data;

public sealed record LocalizedEntry(string Name, string Desc = "", string Vfx = "");
public sealed record LocalizedNature(string Name, string Summary = "");

public sealed class Localization
{
    public static Localization Empty { get; } = new(
        FrozenDictionary<string, string>.Empty,
        FrozenDictionary<string, LocalizedEntry>.Empty,
        FrozenDictionary<string, LocalizedEntry>.Empty,
        FrozenDictionary<string, LocalizedEntry>.Empty,
        FrozenDictionary<string, LocalizedNature>.Empty,
        FrozenDictionary<string, string>.Empty);

    public IReadOnlyDictionary<string, string> Species { get; }
    public IReadOnlyDictionary<string, LocalizedEntry> Moves { get; }
    public IReadOnlyDictionary<string, LocalizedEntry> Abilities { get; }
    public IReadOnlyDictionary<string, LocalizedEntry> Items { get; }
    public IReadOnlyDictionary<string, LocalizedNature> Natures { get; }
    public IReadOnlyDictionary<string, string> Types { get; }

    private readonly FrozenDictionary<string, string> _speciesByZh;
    private readonly FrozenDictionary<string, string> _movesByZh;
    private readonly FrozenDictionary<string, string> _abilitiesByZh;
    private readonly FrozenDictionary<string, string> _itemsByZh;
    private readonly FrozenDictionary<string, string> _naturesByZh;
    private readonly FrozenDictionary<string, string> _typesByZh;

    private Localization(
        IReadOnlyDictionary<string, string> species,
        IReadOnlyDictionary<string, LocalizedEntry> moves,
        IReadOnlyDictionary<string, LocalizedEntry> abilities,
        IReadOnlyDictionary<string, LocalizedEntry> items,
        IReadOnlyDictionary<string, LocalizedNature> natures,
        IReadOnlyDictionary<string, string> types)
    {
        Species = species;
        Moves = moves;
        Abilities = abilities;
        Items = items;
        Natures = natures;
        Types = types;
        _speciesByZh = Invert(species.Select(p => (p.Key, p.Value)));
        _movesByZh = Invert(moves.Select(p => (p.Key, p.Value.Name)));
        _abilitiesByZh = Invert(abilities.Select(p => (p.Key, p.Value.Name)));
        _itemsByZh = Invert(items.Select(p => (p.Key, p.Value.Name)));
        _naturesByZh = Invert(natures.Select(p => (p.Key, p.Value.Name)));
        _typesByZh = Invert(types.Select(p => (p.Key, p.Value)));
    }

    private static FrozenDictionary<string, string> Invert(IEnumerable<(string Key, string Value)> pairs)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in pairs)
        {
            string trimmed = value.Trim();
            if (trimmed.Length > 0 && !map.ContainsKey(trimmed)) map[trimmed] = key;
        }
        return map.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    public static Localization LoadIfPresent(string generatedDirectory)
    {
        var path = Path.Combine(generatedDirectory, "i18n_zh.json");
        if (!File.Exists(path)) return Empty;
        using var doc = JsonDocument.Parse(File.ReadAllBytes(path));
        var root = doc.RootElement;

        static FrozenDictionary<string, string> ReadStrings(JsonElement parent, string name)
        {
            var dict = new Dictionary<string, string>(StringComparer.Ordinal);
            if (parent.TryGetProperty(name, out var node))
                foreach (var prop in node.EnumerateObject())
                    if (prop.Value.ValueKind == JsonValueKind.String) dict[prop.Name] = prop.Value.GetString() ?? "";
            return dict.ToFrozenDictionary(StringComparer.Ordinal);
        }

        static FrozenDictionary<string, LocalizedEntry> ReadEntries(JsonElement parent, string name)
        {
            var dict = new Dictionary<string, LocalizedEntry>(StringComparer.Ordinal);
            if (parent.TryGetProperty(name, out var node))
                foreach (var prop in node.EnumerateObject())
                {
                    var obj = prop.Value;
                    string n = obj.TryGetProperty("name", out var nv) ? nv.GetString() ?? "" : "";
                    string d = obj.TryGetProperty("desc", out var dv) ? dv.GetString() ?? "" : "";
                    string v = obj.TryGetProperty("vfx", out var vv) ? vv.GetString() ?? "" : "";
                    dict[prop.Name] = new(n, d, v);
                }
            return dict.ToFrozenDictionary(StringComparer.Ordinal);
        }

        static FrozenDictionary<string, LocalizedNature> ReadNatures(JsonElement parent)
        {
            var dict = new Dictionary<string, LocalizedNature>(StringComparer.Ordinal);
            if (parent.TryGetProperty("natures", out var node))
                foreach (var prop in node.EnumerateObject())
                {
                    var obj = prop.Value;
                    string n = obj.TryGetProperty("name", out var nv) ? nv.GetString() ?? "" : "";
                    string s = obj.TryGetProperty("summary", out var sv) ? sv.GetString() ?? "" : "";
                    dict[prop.Name] = new(n, s);
                }
            return dict.ToFrozenDictionary(StringComparer.Ordinal);
        }

        return new(
            ReadStrings(root, "species"),
            ReadEntries(root, "moves"),
            ReadEntries(root, "abilities"),
            ReadEntries(root, "items"),
            ReadNatures(root),
            ReadStrings(root, "types"));
    }

    public string SpeciesName(string id, string fallback = "") => Species.TryGetValue(id, out var v) && v.Length > 0 ? v : fallback.Length > 0 ? fallback : id;
    public string MoveName(string id, string fallback = "") => Moves.TryGetValue(id, out var v) && v.Name.Length > 0 ? v.Name : fallback.Length > 0 ? fallback : id;
    public string MoveDesc(string id, string fallback = "") => Moves.TryGetValue(id, out var v) && v.Desc.Length > 0 ? v.Desc : fallback;
    public string MoveVfx(string id) => Moves.TryGetValue(id, out var v) ? v.Vfx : "";
    public string AbilityName(string id, string fallback = "") => Abilities.TryGetValue(id, out var v) && v.Name.Length > 0 ? v.Name : fallback.Length > 0 ? fallback : id;
    public string AbilityDesc(string id, string fallback = "") => Abilities.TryGetValue(id, out var v) && v.Desc.Length > 0 ? v.Desc : fallback;
    public string ItemName(string id, string fallback = "") => Items.TryGetValue(id, out var v) && v.Name.Length > 0 ? v.Name : fallback.Length > 0 ? fallback : id;
    public string ItemDesc(string id, string fallback = "") => Items.TryGetValue(id, out var v) && v.Desc.Length > 0 ? v.Desc : fallback;
    public string NatureName(string id, string fallback = "") => Natures.TryGetValue(id, out var v) && v.Name.Length > 0 ? v.Name : fallback.Length > 0 ? fallback : id;
    public string NatureSummary(string id, string fallback = "") => Natures.TryGetValue(id, out var v) && v.Summary.Length > 0 ? v.Summary : fallback.Length > 0 ? fallback : id;
    public string TypeName(string type) => Types.TryGetValue(type, out var v) && v.Length > 0 ? v : type;

    public string ResolveSpeciesId(string text) => _speciesByZh.TryGetValue(text.Trim(), out var id) ? id : "";
    public string ResolveMoveId(string text) => _movesByZh.TryGetValue(text.Trim(), out var id) ? id : "";
    public string ResolveAbilityId(string text) => _abilitiesByZh.TryGetValue(text.Trim(), out var id) ? id : "";
    public string ResolveItemId(string text) => _itemsByZh.TryGetValue(text.Trim(), out var id) ? id : "";
    public string ResolveNatureId(string text) => _naturesByZh.TryGetValue(text.Trim(), out var id) ? id : "";
    public string ResolveType(string text) => _typesByZh.TryGetValue(text.Trim(), out var t) ? t : "";

    public static bool MatchesQuery(string id, string englishName, string zhName, int dexNum, string rawQuery)
    {
        string q = rawQuery.Trim();
        if (q.Length == 0) return true;
        if (q.All(char.IsDigit) && dexNum.ToString() == q.TrimStart('0')) return true;
        if (dexNum > 0 && $"{dexNum:0000}".Contains(q, StringComparison.Ordinal)) return true;
        if (zhName.Contains(q, StringComparison.OrdinalIgnoreCase)) return true;
        if (englishName.Contains(q, StringComparison.OrdinalIgnoreCase)) return true;
        string normalized = new(q.ToLowerInvariant().Where(char.IsAsciiLetterOrDigit).ToArray());
        return normalized.Length > 0 && id.Contains(normalized, StringComparison.Ordinal);
    }
}
