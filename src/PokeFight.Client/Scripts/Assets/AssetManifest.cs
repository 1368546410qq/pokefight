using Godot;
using PokeFight.Core.Data;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace PokeFight.Client;

public enum AnimState { Idle, Move, Cast, Hit }
public sealed record SpriteClip(Texture2D[] Frames, float Fps, bool External);

// All paths in the manifest are relative to a local pack. No Godot importer required.
public sealed class AssetManifest
{
    private readonly string _root;
    private readonly DataRegistry _data;
    private readonly Dictionary<string, JsonElement> _sprites = new();
    private readonly Dictionary<string, WeakReference<SpriteClip>> _decoded = new();
    private readonly Dictionary<string, SpriteClip> _cache = new();
    private readonly LinkedList<string> _recent = new();

    public AssetManifest(string root, DataRegistry data)
    {
        _root = Path.GetFullPath(root);
        _data = data;
        var manifest = Path.Combine(_root, "asset_manifest.json");
        if (!File.Exists(manifest)) return;
        try
        {
            using var json = JsonDocument.Parse(File.ReadAllText(manifest));
            if (json.RootElement.TryGetProperty("sprites", out var sprites))
                foreach (var entry in sprites.EnumerateObject()) _sprites[entry.Name] = entry.Value.Clone();
        }
        catch (Exception e) when (e is JsonException or IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            GD.PushWarning($"AssetManifest: {e.Message}");
        }
    }

    public SpriteClip GetSpriteFrames(string speciesId, string formId, bool isShiny, bool isBackView, AnimState state)
    {
        var form = string.IsNullOrEmpty(formId) ? speciesId : formId;
        string view = isBackView ? "back" : "front";
        string key = $"{speciesId}/{form}/{isShiny}/{view}/{state}";
        if (_cache.TryGetValue(key, out var cached))
        {
            _recent.Remove(key);
            _recent.AddFirst(key);
            return cached;
        }
        SpriteClip? still = null;
        foreach (var id in new[] { form, speciesId }.Distinct())
            foreach (var variant in isShiny ? new[] { id + ":shiny", id } : new[] { id })
                foreach (var side in new[] { view, "front" }.Distinct())
                    foreach (var action in new[] { state.ToString().ToLowerInvariant(), "idle" }.Distinct())
                    {
                        string slot = $"{variant}/{side}/{action}";
                        if (!_sprites.TryGetValue(slot, out var spec)) continue;
                        try
                        {
                            if (!_decoded.TryGetValue(slot, out var reference) || !reference.TryGetTarget(out var clip))
                            {
                                clip = Read(spec);
                                if (clip == null) continue;
                                _decoded[slot] = new(clip);
                            }
                            if (clip.Frames.Length > 1) return Remember(key, clip);
                            still ??= clip;
                        }
                        catch (Exception e) when (e is IOException or ArgumentException or InvalidOperationException or
                            UnauthorizedAccessException or FormatException or KeyNotFoundException)
                        {
                            GD.PushWarning($"Sprite {slot}: {e.Message}");
                        }
                    }
        string type = _data.Species.TryGetValue(form, out var species) || _data.Species.TryGetValue(speciesId, out species)
            ? species.Types[0] : "Normal";
        return Remember(key, still ?? PixelArt.Create(type));
    }

    private SpriteClip Remember(string key, SpriteClip clip)
    {
        _cache.Add(key, clip);
        _recent.AddFirst(key);
        if (_recent.Count > 48)
        {
            _cache.Remove(_recent.Last!.Value);
            _recent.RemoveLast();
        }
        return clip;
    }

    private SpriteClip? Read(JsonElement spec)
    {
        var frames = new List<Texture2D>();
        int columns = spec.TryGetProperty("columns", out var c) ? c.GetInt32() : 1;
        int rows = spec.TryGetProperty("rows", out var r) ? r.GetInt32() : 1;
        float fps = spec.TryGetProperty("fps", out var rate) ? rate.GetSingle() : 8;
        if (columns is < 1 or > 64 || rows is < 1 or > 64 || fps is <= 0 or > 60) return null;
        foreach (var item in spec.GetProperty("files").EnumerateArray())
        {
            string path = Path.GetFullPath(item.GetString()!, _root);
            var relative = Path.GetRelativePath(_root, path);
            if (Path.IsPathRooted(relative) || relative.StartsWith("..", StringComparison.Ordinal) ||
                !File.Exists(path) || frames.Count + rows * columns > 128) return null;
            using var img = new Image();
            if (img.Load(path) != Error.Ok || img.GetWidth() % columns != 0 || img.GetHeight() % rows != 0) return null;
            int w = img.GetWidth() / columns, h = img.GetHeight() / rows;
            for (int y = 0; y < rows; y++)
                for (int x = 0; x < columns; x++)
                {
                    using var frame = img.GetRegion(new Rect2I(x * w, y * h, w, h));
                    frames.Add(ImageTexture.CreateFromImage(frame));
                }
        }
        return frames.Count == 0 ? null : new(frames.ToArray(), fps, true);
    }
}
