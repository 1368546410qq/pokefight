using PokeFight.Core.Combat.Switching;
using PokeFight.Core.Data;
using PokeFight.Core.Formulas;

namespace PokeFight.Core.Teams;

public sealed record TeamSet(string Species, string Ability, string Item, string Nature, string Tera,
    BaseStats Ivs, BaseStats Evs, string[] Moves, int Level, string Nickname, string Gender, bool Shiny, bool Gigantamax = false, int Friendship = 255)
{
    // Singles normalizes levels. Tera is a loadout choice, not an active type override.
    public TeamMember ToMember(DataRegistry data) => new(new Combatant(data.Species[Species], data.Natures[Nature], 50, Ivs, Evs)
    { Ability = Ability, Item = Item, PlannedTera = Tera, Gigantamax = Gigantamax, Gender = Gender, Friendship = Math.Clamp(Friendship, 0, 255) }, Moves);
}

public sealed class Showdown(DataRegistry data)
{
    public const string Starter = """
        Absol @ Life Orb
        Ability: Pressure
        - Thunderbolt
        - Sucker Punch
        - Ice Beam
        - Protect

        Scizor @ Leftovers
        Ability: Swarm
        - Bullet Punch
        - U-turn
        - Close Combat
        - Protect

        Greninja
        Ability: Torrent
        - Surf
        - Ice Beam
        - U-turn
        - Protect

        Galvantula
        Ability: Compound Eyes
        - Thunderbolt
        - Volt Switch
        - Sticky Web
        - Protect

        Tentacruel
        Ability: Clear Body
        - Surf
        - Rapid Spin
        - Toxic
        - Protect

        Charizard @ Heavy-Duty Boots
        Ability: Blaze
        - Flamethrower
        - Air Slash
        - Earthquake
        - Protect
        """;

    public static string Id(string text) => new(text.ToLowerInvariant().Where(char.IsAsciiLetterOrDigit).ToArray());
    private static readonly string[] Stats = ["HP", "Atk", "Def", "SpA", "SpD", "Spe"];
    private static BaseStats Spread(string text, int fallback)
    {
        var values = Enumerable.Repeat(fallback, 6).ToArray();
        HashSet<int> seen = [];
        foreach (string part in text.Split('/', StringSplitOptions.TrimEntries))
        {
            var pair = part.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            int index = Array.FindIndex(Stats, x => x.Equals(pair.LastOrDefault(), StringComparison.OrdinalIgnoreCase));
            if (index < 0 || !seen.Add(index) || pair.Length != 2 || !int.TryParse(pair[0], out values[index]))
                throw new FormatException($"能力值格式错误 {part}");
        }
        return new(values[0], values[1], values[2], values[3], values[4], values[5]);
    }

    public TeamSet[] Import(string text)
    {
        if (text.Length > 12000) throw new FormatException("队伍文本过长");
        List<TeamSet> result = [];
        List<string> lines = [];
        foreach (var line in text.ReplaceLineEndings("\n").Split('\n', StringSplitOptions.TrimEntries).Append(""))
        {
            if (line.Length > 200) throw new FormatException("单行过长");
            if (line.Length > 0) { lines.Add(line); continue; }
            if (lines.Count == 0) continue;
            if (result.Count == 6) throw new FormatException("最多六名成员");
            try { result.Add(Parse(lines)); }
            catch (FormatException e) { throw new FormatException($"第 {result.Count + 1} 位 · {e.Message}", e); }
            lines.Clear();
        }
        if (result.Count != 6) throw new FormatException("请用空行分隔六名成员");
        return result.ToArray();
    }

    private TeamSet Parse(List<string> lines)
    {
        var header = lines[0].Split(" @ ", 2, StringSplitOptions.TrimEntries);
        string name = header[0], gender = "", nick = "", item = "";
        if (header.Length == 2)
        {
            string rawItem = header[1];
            item = Id(rawItem);
            if (!data.Items.ContainsKey(item))
            {
                string resolvedItem = data.Zh.ResolveItemId(rawItem);
                if (resolvedItem.Length > 0 && data.Items.ContainsKey(resolvedItem)) item = resolvedItem;
                else throw new FormatException("未知携带物");
            }
        }
        if (name.EndsWith(" (F)") || name.EndsWith(" (M)")) { gender = name[^2..^1]; name = name[..^4]; }
        int start = name.LastIndexOf(" (", StringComparison.Ordinal);
        if (start > 0 && name.EndsWith(')')) { nick = name[..start]; name = name[(start + 2)..^1]; }
        string speciesKey = Id(name);
        if (!data.Species.TryGetValue(speciesKey, out var species))
        {
            string resolvedSpecies = data.Zh.ResolveSpeciesId(name);
            if (resolvedSpecies.Length == 0 || !data.Species.TryGetValue(resolvedSpecies, out species))
                throw new FormatException($"未知物种 {name}");
        }
        if (species.Id == "eternatuseternamax") throw new FormatException("无极巨化形态不可直接出战");
        if (species.IsGmax) throw new FormatException("请用原形态并设置 Gigantamax: Yes");
        if (species.IsMega) throw new FormatException("请使用进化前形态，在战斗中激活 Mega");
        var set = new TeamSet(species.Id, species.Abilities.GetValueOrDefault("0", ""), item, "hardy", species.Types[0],
            new(31, 31, 31, 31, 31, 31), new(0, 0, 0, 0, 0, 0), [], 50, nick, gender, false);
        List<string> moves = [];
        foreach (var line in lines.Skip(1))
        {
            if (line.StartsWith('-'))
            {
                string rawMove = line[1..].Trim();
                string moveId = Id(rawMove);
                if (!data.Upgrades.ContainsKey(moveId))
                {
                    string zhMove = data.Zh.ResolveMoveId(rawMove);
                    if (zhMove.Length > 0) moveId = zhMove;
                }
                moves.Add(moveId);
                continue;
            }
            if (line.EndsWith(" Nature", StringComparison.OrdinalIgnoreCase)) { set = set with { Nature = Id(line[..^7]) }; continue; }
            if (line.EndsWith("性格", StringComparison.Ordinal))
            {
                string zhNat = data.Zh.ResolveNatureId(line[..^2]);
                if (zhNat.Length > 0) { set = set with { Nature = zhNat }; continue; }
            }
            string[] pair = line.Split([':', '：'], 2, StringSplitOptions.TrimEntries);
            if (pair.Length != 2) throw new FormatException($"无法识别 {line}");
            string value = pair[1];
            string key = pair[0].ToLowerInvariant();
            string ResolveAbility(string v) => data.Abilities.ContainsKey(Id(v)) ? Id(v) : (data.Zh.ResolveAbilityId(v) is { Length: > 0 } r ? r : Id(v));
            string ResolveTera(string v) => data.TypeChart.Keys.Append("Stellar").FirstOrDefault(t => Id(t) == Id(v))
                ?? (data.Zh.ResolveType(v) is { Length: > 0 } rt ? rt : throw new FormatException("太晶属性无效"));
            set = key switch
            {
                "ability" or "特性" => set with { Ability = ResolveAbility(value) },
                "level" or "等级" when int.TryParse(value, out int level) && level is >= 1 and <= 100 => set with { Level = level },
                "tera type" or "太晶属性" => set with { Tera = ResolveTera(value) },
                "evs" or "努力值" => set with { Evs = Spread(value, 0) },
                "ivs" or "个体值" => set with { Ivs = Spread(value, 31) },
                "shiny" when value is "Yes" or "No" => set with { Shiny = value == "Yes" },
                "gigantamax" when value is "Yes" or "No" => set with { Gigantamax = value == "Yes" },
                "happiness" or "friendship" or "亲密度" when int.TryParse(value, out int h) && h is >= 0 and <= 255 => set with { Friendship = h },
                "ball" or "pokeball" or "dynamax level" => set,
                _ => throw new FormatException($"无法识别 {line}")
            };
        }
        if (!data.Abilities.ContainsKey(set.Ability) || !species.Abilities.Values.Contains(set.Ability)) throw new FormatException("特性与物种不匹配");
        if (set.Gigantamax && species.GmaxMove == null) throw new FormatException("该形态无法超极巨化");
        if (!data.Natures.ContainsKey(set.Nature)) throw new FormatException("未知性格");
        if (moves.Count is < 1 or > 4 || moves.Distinct().Count() != moves.Count) throw new FormatException("需要 1 至 4 个不同招式");
        foreach (string move in moves)
            if (!data.Upgrades.ContainsKey(move) || !species.Learnset.Contains(move)) throw new FormatException($"{name} 无法学习 {move}");
        try { set.ToMember(data); }
        catch (ArgumentOutOfRangeException) { throw new FormatException("IV 需为 0–31，EV 需为 0–252 且合计不超过 510"); }
        return set with { Moves = moves.ToArray() };
    }

    public static string FormatStats(BaseStats s) => $"{s.Hp} HP / {s.Atk} Atk / {s.Def} Def / {s.Spa} SpA / {s.Spd} SpD / {s.Spe} Spe";
    public string Export(IEnumerable<TeamSet> team) => string.Join("\n\n", team.Select(set =>
    {
        string name = data.Species[set.Species].Name;
        if (set.Nickname != "") name = $"{set.Nickname} ({name})";
        if (set.Gender != "") name += $" ({set.Gender})";
        if (set.Item != "") name += " @ " + data.Items[set.Item].Name;
        if (set.Gigantamax) name += "\nGigantamax: Yes";
        if (set.Shiny) name += "\nShiny: Yes";
        return $"{name}\nAbility: {data.Abilities[set.Ability].Name}\nLevel: {set.Level}\nTera Type: {set.Tera}\n" +
            $"EVs: {FormatStats(set.Evs)}\n{data.Natures[set.Nature].Name} Nature\nIVs: {FormatStats(set.Ivs)}\n" +
            string.Join("\n", set.Moves.Select(m => "- " + data.Moves[m].Base.Name));
    }));
}
