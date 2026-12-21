using PokeFight.Core.Combat.Switching;
using PokeFight.Core.Combat.Skills;
using PokeFight.Core.Combat.Movement;
using PokeFight.Core.Data;
using PokeFight.Core.Formulas;

namespace PokeFight.Core.Combat;

// Axes use -1000..1000. Jump and Dodge are sampled as held buttons and fire on the rising edge.
public readonly record struct FrameInput(int X = 0, int Z = 0, bool Sprint = false, bool Jump = false, bool Dodge = false,
    int? Skill = null, AimPoint? Aim = null, bool Hold = false, int? SwitchTo = null, int? PivotTo = null);

public sealed class PokemonEntity
{
    public const int MaxStamina = 6000;
    public const int DodgeCost = 1800;
    public const int DodgeCooldown = 72;
    public const int InvulnerableTicks = 15;
    private const int SprintCost = 25;
    private const int Gravity = 10;
    private readonly int _hover;
    private readonly int _jumpTicksToPeak;
    private FrameInput _previous;
    private int _verticalVelocity;
    private bool _extraJump;
    private bool _exhausted;
    private int _dashTicks;
    private (int X, int Z) _facing = (1000, 0);
    private (int X, int Z) _dash;

    public Combatant Build { get; internal set; }
    public int Team { get; }
    public SkillState Skills { get; }
    public (int X, int Z) Facing => _facing;
    internal void Face(CastWheel wheel) => _facing = ((int)(wheel.X * 1000), (int)(wheel.Z * 1000));
    public int BoundTicks { get; internal set; }
    public int SubstituteHp { get; internal set; }
    public PoisonKind Poison { get; internal set; }
    private int _poisonTicks, _toxicStage;
    internal int TickPoison()
    {
        if (Poison == PoisonKind.None || Hp == 0 || ++_poisonTicks < 120) return 0;
        _poisonTicks = 0;
        _toxicStage = Math.Min(15, _toxicStage + 1);
        if (Build.Ability == "magicguard") return 0;
        int before = Hp;
        TakeDamage(Math.Max(1, MaxHp * (Poison == PoisonKind.Regular ? 2 : _toxicStage) / 16));
        return before - Hp;
    }
    public int MaxHp { get; }
    public int Hp { get; private set; }
    public Position Position { get; private set; }
    public int Stamina { get; private set; } = MaxStamina;
    public int CooldownRemaining { get; private set; }
    public int InvulnerabilityRemaining { get; private set; }
    public bool IsInvulnerable => InvulnerabilityRemaining > 0;
    public bool IsJumping { get; private set; }
    public bool IsAirborne => Build.Floats || IsJumping || Skills.HighAir;
    public bool IsSprinting { get; private set; }
    public bool IsDodging => _dashTicks > 0;

    internal PokemonEntity(Combatant build, Arena arena, int x, int z, int durabilityPercent, int team, CompiledMoveDef[] moves)
    {
        Build = build;
        Team = team;
        Skills = new(moves);
        MaxHp = Hp = build.Stats.Hp == 1 ? 1 : Math.Max(1, build.Stats.Hp * durabilityPercent / 100);
        _hover = build.HasType("Flying") ? 600 : build.Floats ? 400 : 0;
        _jumpTicksToPeak = build.Floats ? 22 : build.Species.WeightKg >= 300 ? 14 : 18;
        Position = arena.Spawn(x, z, _hover);
    }

    public bool CanBeHit(Verticality verticality) => !IsInvulnerable && Reachable(verticality);

    internal bool Reachable(CompiledMoveDef move) => Reachable(move.Realtime.Verticality, move.Id is "hurricane" or "smackdown");

    private bool Reachable(Verticality verticality, bool antiAir = false) => Hp > 0 &&
        (!Skills.HighAir || verticality.HitLayer == "anti_air" || antiAir) &&
        (!Skills.Burrowed || verticality.HitLayer == "anti_burrow" ||
            verticality.BonusAgainstStates.Any(b => b.GetProperty("state").GetString() == "burrowed")) &&
        (verticality.HitLayer != "ground_only" || !IsAirborne);

    internal void LeaveField()
    {
        Skills.ResetOnExit();
        Build = Build with { Stages = default };
        if (Build.Ability == "regenerator" && Hp > 0) Hp = Math.Min(MaxHp, Hp + MaxHp / 3);
        if (Build.Ability == "naturalcure")
        {
            Build = Build with { Paralyzed = false, Burned = false };
            Poison = PoisonKind.None;
        }
        BoundTicks = SubstituteHp = _poisonTicks = _toxicStage = 0;
        InvulnerabilityRemaining = _dashTicks = 0;
        IsSprinting = false;
        _previous = default;
    }

    internal void GrantImmunity(int ticks) => InvulnerabilityRemaining = Math.Max(InvulnerabilityRemaining, ticks);

    internal void Place(Arena arena, AimPoint point, int height = 0)
    {
        Position = arena.Spawn(arena.Clamp(point.X), arena.Clamp(point.Z), Math.Max(_hover, height));
        _verticalVelocity = 0;
        IsJumping = false;
        Skills.HighAir = height > 0;
    }

    internal void Dash(Arena arena, AimPoint point) => Move(arena, point.X - Position.X, point.Z - Position.Z);

    internal void TakeDamage(int damage) => Hp = Math.Max(0, Hp - damage);

    internal void Advance(FrameInput input, Arena arena)
    {
        if (Hp == 0) return;
        if (BoundTicks > 0) BoundTicks--;
        if (CooldownRemaining > 0) CooldownRemaining--;
        if (InvulnerabilityRemaining > 0) InvulnerabilityRemaining--;
        if (_dashTicks > 0) _dashTicks--;

        int x = Math.Clamp(input.X, -1000, 1000), z = Math.Clamp(input.Z, -1000, 1000);
        int length = (int)Math.Ceiling(Math.Sqrt(x * x + z * z));
        if (length > 0 && !IsDodging) _facing = (x * 1000 / length, z * 1000 / length);
        if (Skills.CanDodge && input.Dodge && !_previous.Dodge && CooldownRemaining == 0 && Stamina >= DodgeCost)
        {
            Skills.Cast = null;
            Stamina -= DodgeCost;
            int evasion = Math.Clamp(Build.Stages.Evasion, -6, 6);
            CooldownRemaining = DodgeCooldown - evasion;
            GrantImmunity(InvulnerableTicks + evasion / 2);
            _dashTicks = 10;
            _dash = _facing;
        }

        if (Skills.MovementPercent == 100 && input.Jump && !_previous.Jump && !IsDodging && (!IsJumping || _extraJump))
        {
            _extraJump = !IsJumping && Build.Floats;
            _verticalVelocity = Gravity * _jumpTicksToPeak;
            IsJumping = true;
        }
        _previous = input;
        if (Stamina < SprintCost) _exhausted = true;
        if (Stamina >= MaxStamina / 5) _exhausted = false;
        IsSprinting = Skills.MovementPercent == 100 && !IsDodging && input.Sprint && length > 0 && !_exhausted;
        if (IsSprinting) Stamina -= SprintCost;
        else if (!IsDodging) Stamina = Math.Min(MaxStamina, Stamina + 15);

        int speed = StatStages.Apply(Build.Stats.Spe, Build.Stages.Spe);
        int distance = 60 + Math.Min(140, speed * 2 / 5);
        if (IsSprinting) distance = distance * 3 / 2;
        if (Build.Paralyzed) distance /= 2;
        if (Skills.HighAir) return;
        distance = distance * Skills.MovementPercent / 100;
        int scale = Math.Max(1000, length);
        int dx = IsDodging ? _dash.X * 300 / 1000 : x * distance / scale;
        int dz = IsDodging ? _dash.Z * 300 / 1000 : z * distance / scale;
        Move(arena, dx, dz);
    }

    private void Move(Arena arena, int dx, int dz)
    {
        int y = Position.Y;
        if (IsJumping)
        {
            y += _verticalVelocity - Gravity / 2;
            _verticalVelocity -= Gravity;
        }
        int feet = Math.Max(y, arena.Floor(Position.X, Position.Z));
        int x = arena.Sweep(Position.X, Position.Z, dx, feet, true);
        int z = arena.Sweep(Position.Z, x, dz, feet, false);
        int floor = arena.Floor(x, z);
        // Hover above the ground, but never gain altitude merely by crossing a low obstacle.
        int rest = Math.Max(_hover, floor);
        if (y <= rest)
        {
            y = rest;
            _verticalVelocity = 0;
            IsJumping = false;
        }
        else IsJumping = true;
        Position = new(x, y, z);
    }
}
