using System.Text.Json;
using System.Text.Json.Nodes;
using PokeFight.Core.Data;

namespace PokeFight.Tools;

internal static class MoveBatch
{
    private sealed record Change(string Path, string? Before, string After);
    private static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true };

    private static JsonNode Parse(string text) =>
        JsonNode.Parse(text, documentOptions: new() { AllowDuplicateProperties = false })
        ?? throw new InvalidDataException("Expected JSON");

    private static IEnumerable<JsonObject> Rows(JsonNode root, bool design)
    {
        if (root is JsonArray list)
        {
            foreach (var row in list) yield return row as JsonObject ?? throw new InvalidDataException("Expected move object");
        }
        else if (design && root is JsonObject map && !map.ContainsKey("id"))
        {
            foreach (var (id, value) in map)
            {
                var row = value?.DeepClone().AsObject() ?? throw new InvalidDataException(id);
                row.Add("id", id);
                yield return row;
            }
        }
        else yield return root.AsObject();
    }

    // Convert the design generator's flat overrides. Prose is never executable.
    private static JsonObject Project(JsonObject row, TextWriter log)
    {
        var result = new JsonObject();
        foreach (var (key, value) in row)
        {
            if (key == "note") { log.WriteLine($"NOTE {row["id"]}: note skipped"); continue; }
            string? group = key switch
            {
                "mode" or "autoLock" or "range" or "radius" or "accuracyScaleFactor" or "scatterRadius" => "targeting",
                "moveMode" or "interruptible" or "dodgeCancelBeforeRatio" => "chargeRule",
                "hitLayer" or "bonusAgainstStates" or "evadableByJumpPeak" => "verticality",
                "targetScope" or "friendlyFire" or "spreadMultiplier" => "doubles",
                _ => null
            };
            if (group != null && !result.ContainsKey(group)) result[group] = new JsonObject();
            var target = group == null ? result : result[group]!.AsObject();
            target.Add(key, value?.DeepClone());
        }
        return result;
    }

    private static void Normalize(JsonObject row)
    {
        foreach (string name in new[] { "effectivePP", "cooldownSec", "priority", "chargeTimeSec" })
        {
            if (!row.Remove(name, out var value)) continue;
            if (value == null) throw new InvalidDataException($"Unexpected null {name}");
            if (!row.ContainsKey("overrides")) row["overrides"] = new JsonObject();
            if (row["overrides"] is not JsonObject fields) throw new InvalidDataException("Expected overrides object");
            fields.Add(name, value);
        }
    }

    private static void Overlay(JsonObject original, JsonObject update)
    {
        foreach (var (key, value) in update)
        {
            if (original[key] is JsonObject nested && value is JsonObject fields) Overlay(nested, fields);
            else original[key] = value?.DeepClone();
        }
    }

    public static void Run(string input, string data, bool apply, bool merge, bool design, TextWriter log)
    {
        var fallback = DataRegistry.Load(Path.Combine(data, "generated"), null);
        string output = Path.GetFullPath(Path.Combine(data, "custom_moves"));
        var files = new Dictionary<string, (string Path, string Text)>();
        if (Directory.Exists(output))
            foreach (string path in Directory.EnumerateFiles(output, "*.json"))
            {
                string text = File.ReadAllText(path);
                string id = Parse(text)["id"]?.GetValue<string>() ?? throw new InvalidDataException($"Missing id in {path}");
                if (!files.TryAdd(id, (path, text))) throw new InvalidDataException($"Duplicate id in {path}");
            }
        string[] sources = Directory.Exists(input)
            ? Directory.GetFiles(input, "*.json").Order(StringComparer.Ordinal).ToArray() : [input];
        var seen = new HashSet<string>();
        var changes = new List<Change>();
        var errors = new List<string>();
        foreach (string file in sources)
        {
            int index = 0;
            try
            {
                foreach (var raw in Rows(Parse(File.ReadAllText(file)), design))
                {
                    index++;
                    try
                    {
                        var row = design ? Project(raw, log) : raw;
                        string id = row["id"]?.GetValue<string>() ?? throw new InvalidDataException("Missing id");
                        if (!fallback.Moves.TryGetValue(id, out var move) || !id.All(char.IsAsciiLetterOrDigit))
                            throw new InvalidDataException($"Unknown id '{id}'");
                        if (!seen.Add(id)) throw new InvalidDataException($"Duplicate id '{id}'");
                        if (row.All(p => p.Key is "id" or "showdownId" or "$schema"))
                            throw new InvalidDataException($"Empty patch '{id}'");
                        Normalize(row);
                        bool exists = files.TryGetValue(id, out var old);
                        string path = old.Path ?? Path.Combine(output, id + ".json");
                        if (!exists && File.Exists(path)) throw new InvalidDataException($"Filename collision: {path}");
                        var original = exists ? Parse(old.Text!).AsObject() : new JsonObject();
                        Normalize(original);
                        var patch = original.DeepClone().AsObject();
                        Overlay(patch, row);
                        var compiled = MoveOverrides.Compile(move.Realtime, patch);
                        MoveDiagnostics.ValidateForBattle(compiled);
                        if (JsonNode.DeepEquals(original, patch)) { log.WriteLine($"SAME {id}"); continue; }
                        if (exists && !merge) throw new InvalidDataException($"{id} already edited, use --merge");
                        changes.Add(new(path, old.Text, patch.ToJsonString(Pretty) + "\n"));
                        log.WriteLine($"{(exists ? "MERGE" : "ADD")} {id}  {compiled.Archetype}  {compiled.Targeting.Mode}  {compiled.ChargeTimeSec:G}s / CD {compiled.CooldownSec:G}s");
                    }
                    catch (Exception e) when (e is InvalidDataException or JsonException or InvalidOperationException or ArgumentException or FormatException)
                    {
                        errors.Add($"{file} #{index} ({raw["id"]}): {e.Message}");
                    }
                }
            }
            catch (Exception e) { errors.Add($"{file} #{index + 1}: {e.Message}"); }
        }
        if (errors.Count > 0) throw new InvalidDataException(string.Join(Environment.NewLine, errors));
        if (seen.Count == 0) throw new InvalidDataException("Empty batch");
        if (apply && changes.Count > 0) Publish(data, output, changes);
        log.WriteLine($"{(apply ? "APPLIED" : "PREVIEW")} {changes.Count}/{seen.Count} changed");
    }

    private static void Publish(string data, string output, List<Change> changes)
    {
        using var gate = new FileStream(Path.Combine(data, ".move-import.lock"), FileMode.CreateNew,
            FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
        var stage = Directory.CreateTempSubdirectory("moves-");
        try
        {
            if (Directory.Exists(output))
                foreach (string file in Directory.EnumerateFiles(output, "*.json"))
                    File.Copy(file, Path.Combine(stage.FullName, Path.GetFileName(file)));
            foreach (var change in changes)
                File.WriteAllText(Path.Combine(stage.FullName, Path.GetFileName(change.Path)), change.After);
            var snapshot = DataRegistry.Load(Path.Combine(data, "generated"), stage.FullName);
            foreach (string id in snapshot.CustomMoves) MoveDiagnostics.ValidateForBattle(snapshot.Moves[id].Realtime);

            Directory.CreateDirectory(output);
            var written = new Stack<Change>();
            try
            {
                foreach (var change in changes)
                {
                    if (change.Before != null && File.ReadAllText(change.Path) != change.Before)
                        throw new IOException($"File changed during import: {change.Path}");
                    Write(change.Path, change.After, change.Before != null);
                    written.Push(change);
                }
            }
            catch
            {
                foreach (var change in written)
                    if (change.Before == null) File.Delete(change.Path);
                    else Write(change.Path, change.Before, true);
                throw;
            }
        }
        finally { stage.Delete(true); }
    }

    private static void Write(string path, string text, bool overwrite)
    {
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { File.WriteAllText(temp, text); File.Move(temp, path, overwrite); }
        finally { File.Delete(temp); }
    }
}
