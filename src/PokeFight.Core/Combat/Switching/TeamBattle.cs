using PokeFight.Core.Combat.Skills;
using PokeFight.Core.Combat.Switching;
using PokeFight.Core.Formulas;

namespace PokeFight.Core.Combat;

public sealed partial class BattleWorld
{
    private SwitchManager[] _teams = [];
    public IReadOnlyList<SwitchManager> Teams => _teams;
    public int TeamSize { get; private set; }
    public int? Winner { get; private set; }
    public long ActiveTicks { get; private set; }
    public const int PreviewTicks = 45 * TickRate;
    public const int FaintTicks = 210, ReadyTicks = 30;

    public void BeginPreview(TeamMember[] left, TeamMember[] right, int count, int remainingTicks = PreviewTicks)
    {
        if (remainingTicks is <= 0 or > PreviewTicks) throw new ArgumentOutOfRangeException(nameof(remainingTicks));
        if (_units.Count != 0 || _teams.Length != 0) throw new InvalidOperationException("Use a new world for team preview.");
        if (count is not (3 or 6) || left.Length != 6 || right.Length != 6) throw new ArgumentException("Singles requires six candidates per side and three or six picks.");
        SwitchManager Make(TeamMember[] roster, int side) => new(roster.Select(m => new PokemonEntity(m.Build, _arena,
            _arena.Clamp(side == 0 ? -3600 : 3600), _arena.Clamp(side == 0 ? 1250 : -550), _durabilityPercent, side,
            m.Moves.Select(id => _data.Moves[id]).ToArray())).ToArray());
        _teams = [Make(left, 0), Make(right, 1)];
        TeamSize = count;
        Phase = BattlePhase.TeamPreview;
        PauseTicks = remainingTicks;
    }

    public bool ConfirmTeam(int side, int[] picks, bool confirm = true)
    {
        if (Phase != BattlePhase.TeamPreview || (uint)side >= _teams.Length || !_teams[side].Select(picks, TeamSize, confirm)) return false;
        if (_teams.All(t => t.Confirmed)) StartTeams();
        return true;
    }

    private void StartTeams()
    {
        foreach (var team in _teams)
        {
            team.Start(TeamSize);
            _units.Add(team.Members[0]);
        }
        Phase = BattlePhase.Active;
        PauseTicks = 0;
        for (int i = 0; i < 2; i++) Enter(i);
    }

    private void Enter(int side)
    {
        var unit = _units[side];
        foreach (var hook in _hooks) hook.OnSwitchIn(this, unit);
    }

    private void AdvancePause(ReadOnlySpan<FrameInput> inputs)
    {
        if (Phase == BattlePhase.FaintSwitchPause)
            for (int i = 0; i < inputs.Length && i < _teams.Length; i++)
                if (_units[i].Hp == 0 && inputs[i].SwitchTo is int index && _teams[i].Available(index)) _teams[i].Selected = index;
        if (--PauseTicks > 0) return;
        if (_teams.Length == 0 || Phase == BattlePhase.SwitchReady) { Phase = BattlePhase.Active; return; }
        if (Phase == BattlePhase.TeamPreview) { StartTeams(); return; }
        // Replace both fainted units before running either team's entry hooks.
        for (int i = 0; i < 2; i++)
        {
            if (_units[i].Hp > 0) continue;
            var team = _teams[i];
            Replace(i, team.Available(team.Selected) ? team.Selected : team.FirstReserve, "faint");
        }
        foreach (var ev in _events.ToArray()) if (ev.Action == "switch") Enter(ev.Slot);
        Phase = BattlePhase.SwitchReady;
        PauseTicks = ReadyTicks;
        CheckFaints();
    }

    private void CheckFaints()
    {
        foreach (var unit in _units) if (unit.Hp == 0) EndTransformations(unit);
        if (_teams.Length == 0 || _units.All(u => u.Hp > 0)) return;
        if (_teams[0].Alive == 0 || _teams[1].Alive == 0)
        {
            Phase = BattlePhase.Finished;
            PauseTicks = 0;
            Winner = _teams[0].Alive == 0 ? (_teams[1].Alive == 0 ? null : 1) : 0;
            return;
        }
        Phase = BattlePhase.FaintSwitchPause;
        PauseTicks = FaintTicks;
        for (int i = 0; i < 2; i++) if (_units[i].Hp == 0)
        {
            var team = _teams[i];
            team.Selected = team.FirstReserve;
            team.Phase = SwitchPhase.Ready;
            team.Remaining = 0;
        }
    }

    private bool ShadowTrapped(int side)
    {
        var rival = _units[1 - side];
        var b = _units[side].Build;
        return rival.Hp > 0 && rival.Build.Ability == "shadowtag" && b.Ability != "shadowtag" &&
            b.Item != "shedshell" && !b.HasType("Ghost");
    }

    public bool Trapped(int side)
    {
        var unit = _units[side];
        if (unit.Build.Item == "shedshell" || unit.Build.HasType("Ghost")) return false;
        var rival = _units[1 - side];
        return unit.Conditions.Trapped || unit.BoundTicks > 0 || rival.Hp > 0 && rival.Build.Ability switch
        {
            "shadowtag" => ShadowTrapped(side),
            "arenatrap" => !unit.IsAirborne,
            "magnetpull" => unit.Build.HasType("Steel"),
            _ => false
        };
    }

    public bool CanRecall(int side)
    {
        var team = _teams[side];
        var unit = _units[side];
        return Phase == BattlePhase.Active && team.Phase == SwitchPhase.Ready && team.Cooldown == 0 &&
            team.Bag.Remaining == 0 && team.Alive > 1 && !Trapped(side) && !unit.IsDodging && unit.Skills.CanDodge;
    }

    private FrameInput SwitchInput(int side, FrameInput input)
    {
        var team = _teams[side];
        var unit = _units[side];
        foreach (var member in team.Members) if (member != unit) member.Skills.TickCooldowns();
        if (team.Cooldown > 0) team.Cooldown--;
        if (team.Phase != SwitchPhase.Ready) return default;
        if (input.PivotTo is int pick && (pick == 0 || team.Available(pick))) team.PivotChoice = pick;
        int index = input.SwitchTo ?? 0;
        if (!team.Available(index) && unit.Skills.PivotTicks == 1) index = team.FirstReserve;
        if (!team.Available(index)) return input;
        if (unit.Skills.PivotTicks > 0)
        {
            team.PivotChoice = index;
            Pivot(side, team.PivotMove);
            return default;
        }
        if (!CanRecall(side)) return input;
        unit.Skills.Cast = null;
        team.Selected = index;
        team.Phase = SwitchPhase.Recalling;
        team.Remaining = SwitchManager.TransitionTicks;
        return default;
    }

    private void AdvanceSwitch(int side)
    {
        var team = _teams[side];
        if (team.Phase == SwitchPhase.Ready || --team.Remaining > 0 || _units[side].Hp == 0) return;
        if (team.Phase == SwitchPhase.Recalling)
        {
            Replace(side, team.Selected, "manual");
            team.Phase = SwitchPhase.Deploying;
            team.Remaining = SwitchManager.TransitionTicks;
        }
        else
        {
            team.Phase = SwitchPhase.Ready;
            team.Cooldown = SwitchManager.CooldownTicks;
            Enter(side);
        }
    }

    private void Replace(int side, int index, string reason)
    {
        _teams[side].Bag.Cancel();
        var old = _units[side];
        var next = _teams[side].Swap(index);
        var point = new AimPoint(old.Position.X, old.Position.Z);
        if (reason == "batonpass")
        {
            next.Build = next.Build with { Stages = old.Build.Stages };
            next.SubstituteHp = old.SubstituteHp;
        }
        if (reason == "manual")
        {
            // Intercept homing attacks with the incoming defender during deployment.
            foreach (var shot in _shots) shot.Retarget(old, next);
            var cast = _units[1 - side].Skills.Cast;
            if (cast?.LockedTarget == old) cast.LockedTarget = next;
        }
        old.LeaveField();
        _units[1 - side].BoundTicks = 0;
        _units[1 - side].Conditions.Trapped = _units[1 - side].Conditions.Infatuated = false;
        next.Build = next.Build with { Gravity = GravityTicks > 0 };
        next.Place(_arena, point);
        _units[side] = next;
        _events.Add(new(side, reason, "switch", point));
    }

    private void TeamPivot(int side, string move)
    {
        var team = _teams[side];
        if (team.FirstReserve < 1 || team.Phase != SwitchPhase.Ready || _units[side].Hp == 0) return;
        if (!team.Available(team.PivotChoice))
        {
            team.PivotMove = move;
            _units[side].Skills.PivotTicks = TickRate;
            return;
        }
        Replace(side, team.PivotChoice, move);
        _units[side].GrantImmunity(12);
        Enter(side);
    }
}
