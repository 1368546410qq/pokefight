using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using PokeFight.Core.Combat;
using PokeFight.Core.Formulas;

namespace PokeFight.Client;

internal partial class BattleHud
{
    internal bool ReleasedEffect => _cues.Exists(c => c.Phase == "release" && c.Started);
    internal bool ContactEffect => _cues.Exists(c => c.Phase == "impact" && c.Started);
}

public partial class Main
{
    private Queue<string>? _testMoves, _auditForms;
    private int _seenMoves, _seenForms, _holdFrames, _impacts;
    private readonly HashSet<string> _seenLooks = [];
    private bool _captureLooks, _requireImages;

    private void InitEffectsCheck(string[] args)
    {
        if (args.Contains("--asset-audit")) _auditForms = new(_data.Species.Keys);
        if (!args.Contains("--effects-test")) return;
        OpenSandbox();
        _testMoves = new(_data.Moves.Values.OrderBy(m => _hud.Look(m).Rank).Select(m => m.Id));
        _captureLooks = args.Contains("--capture");
        _requireImages = args.Contains("--require-fx");
    }

    private void AuditForms()
    {
        for (int i = 0; i < 5 && _auditForms!.TryDequeue(out var id); i++)
        {
            using var cry = _assets.AudioFor("cries", id);
            if (cry == null || cry.GetLength() <= 0 || _assets.ImageFor("icons", id) == null ||
                !_assets.GetSpriteFrames(id, id, false, false, AnimState.Idle).External)
                throw new InvalidOperationException("missing or invalid pack entry " + id);
            _seenForms++;
        }
        if (_auditForms!.Count > 0) return;
        GD.Print($"ASSET PASS · {_seenForms} forms · front idle / icon / Vorbis");
        _auditForms = null;
        if (_testMoves == null) GetTree().Quit();
    }

    // Fast-forward only the wind-up, then let the renderer see each real release.
    private void TestMoveEffects(double delta)
    {
        try
        {
            if (_auditForms != null) { AuditForms(); return; }
            if (_holdFrames > 0)
            {
                _hud.Update((float)delta);
                if (--_holdFrames == 2) _labShot = Lab!.Slots[0];
                return;
            }
            if (!_testMoves!.TryDequeue(out string? id))
            {
                if (_seenMoves != _data.Moves.Count || _seenLooks.Count < 32 || _impacts != _data.Moves.Values.Count(m => m.Base.Category != "Status"))
                    throw new InvalidOperationException("incomplete coverage");
                GD.Print($"EFFECTS PASS · {_seenMoves} moves · {_seenLooks.Count} presets · {_impacts} damaging moves");
                GetTree().Quit();
                return;
            }
            var lab = Lab!;
            int duplicate = Array.IndexOf(lab.Slots, id);
            if (duplicate > 0) lab.Slots[duplicate] = lab.Slots[0];
            lab.Slots[0] = id;
            if (id == "spitup") lab.Slots[1] = "stockpile";
            RestartLab(heldItem: id is "naturalgift" or "fling" ? "oranberry" : "");
            bool attack = lab.Data.Moves[id].Base.Category != "Status";
            bool impacted = false;
            var look = _hud.Look(lab.Data.Moves[id]);
            if (_requireImages && look.Image == null) throw new InvalidOperationException("missing effect image");
            if (id is "snore" or "sleeptalk") World.TryInflict(0, MajorStatus.Sleep);
            else if (lab.Data.Moves[id].Targeting is { Range: > 0 and < 6 } or { Mode: "self_ring", Radius: < 6 })
                for (int j = 0; j < 60 && World.Units[0].Position.X < 1300; j++) lab.Session.Step(new(X: 1000, Sprint: true));
            if (id == "dreameater") World.TryInflict(1, MajorStatus.Sleep);
            if (id == "endeavor") World.Step(hits: [new(1, 0, "ruination")]);
            if (id == "spitup")
            {
                lab.Session.Step(new(Skill: 1));
                for (int j = 0; j < 75; j++) lab.Session.Step();
            }
            var before = Point(World.Units[0]);
            for (int j = 0; j < 360; j++)
            {
                if (j == 12 && id is "counter" or "bide" or "mirrorcoat" or "comeuppance" or "metalburst" or "suckerpunch")
                    World.Step(hits: [new(1, 0, id == "mirrorcoat" ? "watergun" : "tackle")]);
                else lab.Session.Step(new(Skill: j == 0 ? 0 : null, Aim: new(3000, 0)));
                lab.Observe();
                if (World.Events.Count == 0) continue;
                RenderStep(delta, before);
                if (World.Events.Any(e => e.Action == "hit") && !_hud.ContactEffect)
                    throw new InvalidOperationException("missing impact");
                impacted |= World.Events.Any(e => e.Action == "hit" && e.MoveId == id && e.Slot == 0);
                if (_hud.ReleasedEffect && (!attack || impacted)) break;
            }
            if (attack && !impacted) throw new InvalidOperationException("no damaging contact");
            if (attack) _impacts++;
            if (!_hud.ReleasedEffect) throw new InvalidOperationException("missing release");
            if (id == "surgingstrikes" && World.Events.Count(e => e.Action == "hit") != 3)
                throw new InvalidOperationException("missing triple strike");
            bool first = _seenLooks.Add(look.Kind);
            if (_captureLooks && (first || id is "flamethrower" or "thunderbolt" or "surgingstrikes" or "icebeam" or "dracometeor" or "surf" or "heatwave" or "populationbomb"))
                _holdFrames = 10;
            _seenMoves++;
        }
        catch (Exception error)
        {
            GD.PushError($"EFFECTS FAIL {Lab?.Slots[0]} {error}");
            GetTree().Quit(1);
        }
    }
}
