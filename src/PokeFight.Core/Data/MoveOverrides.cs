using System.Text.Json;
using System.Text.Json.Nodes;

namespace PokeFight.Core.Data;

public static class MoveOverrides
{
    internal static HashSet<string> Apply(string directory, Dictionary<string, RealtimeMoveDef> moves)
    {
        var edited = new HashSet<string>(StringComparer.Ordinal);
        foreach (var path in Directory.EnumerateFiles(directory, "*.json").Order(StringComparer.Ordinal))
        {
            try
            {
                var patch = JsonSerializer.Deserialize<JsonObject>(File.ReadAllText(path), DataRegistry.Json)
                    ?? throw new InvalidDataException("Expected a JSON object");
                var id = patch["id"]?.GetValue<string>();
                if (id == null || !moves.TryGetValue(id, out var source) || !edited.Add(id))
                    throw new InvalidDataException($"Unknown or duplicate move ID '{id}'");
                moves[id] = Compile(source, patch);
            }
            catch (Exception e) when (e is JsonException or InvalidDataException or InvalidOperationException or ArgumentException)
            {
                throw new InvalidDataException($"{path}: {e.Message}", e);
            }
        }
        return edited;
    }

    public static RealtimeMoveDef Compile(RealtimeMoveDef source, JsonObject definition)
    {
        var patch = definition.DeepClone().AsObject();
        if (patch["id"]?.GetValue<string>() != source.Id) throw new InvalidDataException("Mismatched move id");
        if (patch.ContainsKey("$schema") && patch["$schema"]?.GetValueKind() != JsonValueKind.String)
            throw new InvalidDataException("Expected a schema string");
        patch.Remove("$schema");
        if (patch.Remove("overrides", out var overrides))
        {
            if (overrides is not JsonObject fields) throw new InvalidDataException("Expected an overrides object");
            foreach (var (field, value) in fields)
            {
                if (field is not ("effectivePP" or "cooldownSec" or "priority" or "chargeTimeSec"))
                    throw new InvalidDataException($"Unknown override '{field}'");
                if (patch.ContainsKey(field)) throw new InvalidDataException($"Duplicate override '{field}'");
                if (value != null) patch[field] = value.DeepClone();
            }
        }

        var result = JsonSerializer.SerializeToNode(source, DataRegistry.Json)!.AsObject();
        Merge(result, patch);
        if (patch.ContainsKey("effectivePP") && !patch.ContainsKey("cooldownSec"))
        {
            var pp = result["effectivePP"]!.GetValue<int>();
            if (pp < 1) throw new InvalidDataException("Effective PP must be positive");
            result["cooldownSec"] = pp == 1 ? 30d : 60d / pp;
        }
        // A custom timeline owns its timestamps. Otherwise shift the generated release and recovery together.
        if (patch.ContainsKey("chargeTimeSec") && !patch.ContainsKey("timeline"))
        {
            double release = result["chargeTimeSec"]!.GetValue<double>();
            foreach (var step in result["timeline"]!.AsArray().Skip(1))
                step!["atSec"] = (step["atSec"]!.GetValue<double>() - source.ChargeTimeSec) + release;
        }
        var compiled = result.Deserialize<RealtimeMoveDef>(DataRegistry.Json)!;
        Validate(compiled);
        return compiled;
    }

    private static void Merge(JsonObject target, JsonObject patch)
    {
        foreach (var (key, value) in patch)
        {
            if (value == null) throw new InvalidDataException($"Unexpected null field '{key}'");
            if (value is JsonObject fields && target[key] is JsonObject nested) Merge(nested, fields);
            else target[key] = value.DeepClone();
        }
    }

    internal static void Validate(RealtimeMoveDef move)
    {
        var t = move.Targeting;
        if (move.Id != move.ShowdownId || move.EffectivePP < 1 || move.CooldownSec <= 0 || move.ChargeTimeSec < 0 ||
            move.Priority is < -7 or > 5 || move.Timeline.IsDefaultOrEmpty || move.Vfx.ValueKind != JsonValueKind.Object ||
            move.Archetype is not ("melee_strike" or "dash_attack" or "projectile" or "aoe_ground" or "beam_channel" or
                "counter_stance" or "shield_guard" or "invuln_phase" or "buff_status" or "field_hazard" or "pivot_switch" or "custom_script") ||
            t.Mode is not ("auto_lock_range" or "line_skillshot" or "cone_sector" or "ground_circle" or "self_ring" or "self_instant") ||
            t.Range < 0 || t.Radius < 0 || t.AccuracyScaleFactor < 0 || t.ScatterRadius < 0 ||
            move.ChargeRule.MoveMode is not ("locked" or "slow_move" or "free_move") ||
            move.ChargeRule.Interruptible is not ("interruptible" or "super_armor" or "cancel_on_hit") ||
            move.Verticality.HitLayer is not ("ground_only" or "low_air" or "anti_air" or "anti_burrow" or "anti_dive") ||
            move.Doubles.TargetScope is not ("single_enemy" or "all_enemies" or "all_adjacent" or "ally_target" or "ally_side") ||
            move.ChargeRule.DodgeCancelBeforeRatio is < 0 or > 1 || move.Doubles.SpreadMultiplier < 0)
            throw new InvalidDataException($"{move.Id}: invalid realtime move fields");

        double previous = 0;
        foreach (var step in move.Timeline)
        {
            if (step.ValueKind != JsonValueKind.Object || !step.TryGetProperty("action", out var action) ||
                action.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(action.GetString()) ||
                !step.TryGetProperty("atSec", out var time) || time.ValueKind != JsonValueKind.Number ||
                !time.TryGetDouble(out double at) || at < previous || !double.IsFinite(at))
                throw new InvalidDataException($"{move.Id}: invalid or unordered timeline");
            previous = at;
        }
    }
}
