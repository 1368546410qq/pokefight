using PokeFight.Core.Combat.Skills;
using PokeFight.Core.Formulas;

namespace PokeFight.Core.Combat;

public enum PartnerStance : byte { Balanced, DefensiveDodge, FocusLeaderTarget }
public readonly record struct ForcedSkillCommand(int Slot, AimPoint? Aim);

public interface IUnitController
{
    FrameInput Decide(BattleWorld world, int slot, FrameInput input);
}

public sealed class HumanInputController : IUnitController
{
    public FrameInput Decide(BattleWorld world, int slot, FrameInput input) => input;
}

public sealed class NetworkPlayerInputController : IUnitController
{
    // A network seat owns exactly one lane and can never issue orders to its teammate.
    public FrameInput Decide(BattleWorld world, int slot, FrameInput input) => input with { PartnerLead = false, PartnerSkill = null, Stance = default };
}

public sealed class TacticalPartnerAIController : IUnitController
{
    private PokemonEntity? _owner;
    private long _next;
    private int _rotation;
    public ForcedSkillCommand? Pending { get; private set; }
    public PartnerStance Stance { get; private set; }
    public FrameInput Decide(BattleWorld world, int slot, FrameInput input)
    {
        var u = world.Units[slot];
        if (_owner != u) { _owner = u; Pending = null; _next = world.ActiveTicks + 55 + slot * 6; _rotation = 0; }
        Stance = input.Stance;
        var skills = u.Skills;
        bool Expired(int i) => skills.Moves[i].Id == "fakeout" && world.ActiveTicks - u.EnteredAt >= 300;
        if (input.PartnerSkill is int order && (uint)order < skills.Moves.Count) Pending = new(order, input.Aim);
        if (Pending is { } old && (Expired(old.Slot) || u.Hp == 0)) Pending = null;
        if (u.Hp == 0 || world.Phase != BattlePhase.Active) return default;
        var leader = world.Units[slot ^ 2];
        var enemies = world.Units.Where(t => t.Team != u.Team && t.Hp > 0);
        double Distance(PokemonEntity t) => CastWheel.Distance(t.Position, u.Position);
        var target = Stance == PartnerStance.FocusLeaderTarget && input.Aim is { } goal
            ? enemies.MinBy(t => CastWheel.Distance(t.Position, new(goal.X, 0, goal.Z))) : enemies.MinBy(Distance);
        if (target == null) return default;
        var aim = new AimPoint(target.Position.X, target.Position.Z);
        if (u.IsDodging || skills.StunTicks > 0 || world.Teams[slot].Phase != Switching.SwitchPhase.Ready) return default;
        if (Pending is { } command)
        {
            var ordered = skills.Moves[command.Slot];
            if (!skills.CanStart(command.Slot)) return default;
            if (world.Teams[slot].Bag is { Remaining: > 0 } bag && bag.User == slot || skills.Cooldown(command.Slot) > 1 || u.ItemLocks(command.Slot) || u.Build.Status is MajorStatus.Freeze or MajorStatus.Sleep ||
                u.Conditions.Disable > 0 && u.Conditions.DisabledSlot == command.Slot || u.Conditions.Taunt > 0 && ordered.Base.Category == "Status" ||
                u.Conditions.Torment > 0 && u.Conditions.LastSlot == command.Slot || u.Conditions.Encore > 0 && u.Conditions.EncoreSlot != command.Slot) return default;
            Pending = null; _next = world.ActiveTicks + 65;
            return new(Skill: command.Slot, Aim: command.Aim ?? aim);
        }
        if (skills.Cast != null && (Stance != PartnerStance.DefensiveDodge || !skills.CanDodge)) return default;
        // Jump late enough that the expanding friendly wave passes before landing.
        if (skills.Cast == null && !u.IsAirborne && leader.Hp > 0 && leader.Skills.Cast is { Move.Id: "earthquake", Released: false } quake &&
            quake.ChargeTicks - quake.Elapsed is >= 1 and <= 9 && Distance(leader) <= 9000) return new(Jump: true);
        foreach (var enemy in enemies)
        {
            if (enemy.Skills.Cast is not { Released: false } cast || cast.Move.Base.Category == "Status" ||
                cast.ChargeTicks - cast.Elapsed > (Stance == PartnerStance.DefensiveDodge ? 12 : 6) || !cast.Wheel.Contains(u.Position)) continue;
            if (cast.Move.Id == "earthquake")
            {
                if (u.IsAirborne) continue;
                if (skills.Cast == null) return new(Jump: true);
            }
            if (u.CooldownRemaining == 0 && u.Stamina >= PokemonEntity.DodgeCost)
                return new(Z: u.Position.Z > 0 ? -1000 : 1000, Dodge: true, Aim: aim);
        }
        if (skills.Cast != null) return default;
        double distance = Distance(target);
        if (world.ActiveTicks >= _next && distance <= 10000)
        {
            for (int n = 0; n < skills.Moves.Count; n++)
            {
                int i = (_rotation + n) % skills.Moves.Count;
                var m = skills.Moves[i];
                if (m.Base.Category == "Status" || skills.Cooldown(i) > 0 || u.ItemLocks(i) || Expired(i) ||
                    m.Realtime.Doubles.FriendlyFire && leader.Hp > 0 && Distance(leader) < m.Targeting.Range * 1000 && !(leader.IsAirborne && m.Id == "earthquake")) continue;
                if (distance > m.Targeting.Range * 1000) continue;
                _rotation = i + 1; _next = world.ActiveTicks + (Stance == PartnerStance.DefensiveDodge ? 115 : 78);
                return new(Skill: i, Aim: aim);
            }
        }
        int desired = Stance switch { PartnerStance.DefensiveDodge => 7700, PartnerStance.FocusLeaderTarget => 3900, _ => 5600 };
        if (Stance != PartnerStance.DefensiveDodge)
        {
            var range = skills.Moves.Where(m => m.Base.Category != "Status" && !m.Realtime.Doubles.FriendlyFire).Select(m => m.Targeting.Range).DefaultIfEmpty(10).Max();
            desired = Math.Min(desired, Math.Max(600, (int)(range * 850)));
        }
        var dx = target.Position.X - u.Position.X; var dz = target.Position.Z - u.Position.Z;
        double factor = Math.Clamp((distance - desired) / 2, -750, 900) / Math.Max(1, distance);
        int separate = leader.Hp > 0 && Distance(leader) < 2200 ? (slot < 2 ? 550 : -550) : 0;
        return new((int)(dx * factor), Math.Clamp((int)(dz * factor) + separate, -1000, 1000), Aim: aim);
    }
}

public sealed partial class BattleWorld
{
    private readonly HumanInputController _human = new();
    private readonly NetworkPlayerInputController _network = new();
    private readonly TacticalPartnerAIController[] _partners = [new(), new()];
    private readonly int[] _control = [0, 1];
    private readonly FrameInput[] _resolved = new FrameInput[4];
    public int Controlled(int player) => Doubles && !FourPlayers ? _control[player] : player;
    public TacticalPartnerAIController Partner(int side) => _partners[side & 1];
    private FrameInput[] ResolveControllers(ReadOnlySpan<FrameInput> commands)
    {
        if (commands.Length > Players) throw new ArgumentException("One input per trainer");
        for (int i = 0; i < Players; i++)
        {
            var f = i < commands.Length ? commands[i] : FourPlayers ? default : new FrameInput(PartnerLead: _control[i] != i, Stance: _partners[i].Stance);
            if (FourPlayers) { _resolved[i] = _network.Decide(this, i, f); continue; }
            int main = f.PartnerLead ? i + 2 : i;
            if (_teams[main].Alive == 0) main ^= 2;
            _control[i] = main;
            _resolved[main] = _human.Decide(this, main, f);
            _resolved[main ^ 2] = _partners[i].Decide(this, main ^ 2, f);
        }
        return _resolved;
    }
}
