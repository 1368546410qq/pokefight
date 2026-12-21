using System.Text.Json;

namespace PokeFight.Core.Combat.Movement;

public enum ArenaId { League, Creek, Caldera, Glacier, Ruins, Harbor }
public enum DayPhase { Noon, Night, Dawn, Dusk, Cycle }

// A single immutable layout per venue, embedded in every process that simulates a match.
public static class ArenaMaps
{
    public const int HalfSize = 10000;
    private static readonly Dictionary<ArenaId, Arena> Layouts = Load();
    public static Arena Get(ArenaId id) => Layouts.TryGetValue(id, out var map) ? map : throw new ArgumentOutOfRangeException(nameof(id));

    private static Dictionary<ArenaId, Arena> Load()
    {
        using var file = typeof(ArenaMaps).Assembly.GetManifestResourceStream("arenas.layouts.json")!;
        var blocks = JsonSerializer.Deserialize<Dictionary<string, Obstacle[]>>(file)!;
        return Enum.GetValues<ArenaId>().ToDictionary(id => id, id => new Arena(HalfSize, blocks[id.ToString()]));
    }
}
