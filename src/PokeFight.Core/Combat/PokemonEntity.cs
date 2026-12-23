using PokeFight.Core.Combat.Switching;
using PokeFight.Core.Combat.Skills;
using PokeFight.Core.Combat.Movement;
using PokeFight.Core.Data;
using PokeFight.Core.Formulas;

namespace PokeFight.Core.Combat;

// Axes use -1000..1000. Jump and Dodge are sampled as held buttons and fire on the rising edge.
public readonly record struct FrameInput(int X = 0, int Z = 0, bool Sprint = false, bool Jump = false, bool Dodge = false,
    int? Skill = null, AimPoint? Aim = null, bool Hold = false, int? SwitchTo = null, int? PivotTo = null,
    int? ItemSlot = null, int ItemTarget = 0, Gimmick GimmickTrigger = Gimmick.None, bool PartnerLead = false, int? PartnerSkill = null, PartnerStance Stance = PartnerStance.Balanced);

public sealed class PokemonEntity
{
    public const int MaxStamina = 6000;
    public const int DodgeCost = 1800;
    public const int DodgeCooldown = 72;
    public const int InvulnerableTicks = 15;
    private const int SprintCost = 25;
    private const int Gravity = 10;
    private int Hover => Build.Gravity ? 0 : Build.HasType("Flying") ? 600 : Build.Floats ? 400 : 0;
    private int JumpTicksToPeak => Build.Floats ? 22 : Build.Species.WeightKg >= 300 ? 14 : 18;
    private FrameInput _previous;
    private int _verticalVelocity;
    private bool _extraJump;
    private bool _exhausted;
    private int _dashTicks;
    private (int X, int Z) _facing = (1000, 0);
    private (int X, int Z) _dash;

    public Combatant Build { get; internal set; }
    internal Combatant? BeforeMega { get; set; }
    public bool IsMega => BeforeMega != null;
    public string PlannedTera => Build.PlannedTera ?? (BeforeMega ?? Build).Species.Types[0];
    public int Team { get; }
    public long EnteredAt { get; internal set; }
    public int HelpingTicks { get; internal set; }
    public SkillState Skills { get; private set; }
    internal PokemonEntity MovementCopy()
    {
        var copy = (PokemonEntity)MemberwiseClone();
        copy.Skills = Skills.MovementCopy();
        return copy;
    }
    public (int X, int Z) Facing => _facing;
    internal void Face(CastWheel wheel) => _facing = ((int)(wheel.X * 1000), (int)(wheel.Z * 1000));
    public int BoundTicks { get; internal set; }
    public int SubstituteHp { get; internal set; }
    public PoisonKind Poison => Build.Status switch
    {
        MajorStatus.Poison => PoisonKind.Regular,
        MajorStatus.Toxic => PoisonKind.Toxic,
        _ => PoisonKind.None
    };
    public ConditionState Conditions { get; } = new();
    public bool DisguiseBroken { get; internal set; }
    public bool AffectionEndured { get; internal set; }
    public int EffectiveSpeed { get; internal set; }
    internal bool SolarCharge { get; set; }
    public bool DireHitActive { get; internal set; }
    internal void ReviveFromBench(bool full)
    {
        if (Hp != 0) throw new InvalidOperationException("Expected a fainted reserve.");
        Hp = full ? MaxHp : Math.Max(1, MaxHp / 2);
        Build = Build with { Status = MajorStatus.None };
        Conditions.ResetMajor(MajorStatus.None);
    }
    internal void Heal(int amount) { if (Hp > 0 && Conditions.HealBlock == 0) Hp = Math.Min(MaxHp, Hp + amount); }
    private readonly int _baseHp;
    public int MaxHp => IsDynamaxed ? _baseHp * 2 : _baseHp;
    public int DynamaxTicks { get; private set; }
    public bool IsDynamaxed => DynamaxTicks > 0;
    public bool IsGigantamax => IsDynamaxed && Build.Gigantamax && Build.Species.GmaxForm != null;
    public int Radius => IsDynamaxed ? Arena.Radius * 26 / 10 : Arena.Radius;
    public bool ZReady { get; internal set; }
    internal void Grow(CompiledMoveDef[] moves, Arena arena)
    {
        DynamaxTicks = BattleWorld.DynamaxDuration;
        Hp *= 2;
        Skills.StartMax(moves);
        Position = new(arena.Clamp(Position.X, Radius), Position.Y, arena.Clamp(Position.Z, Radius));
    }
    internal void EndMax()
    {
        if (!IsDynamaxed) return;
        Hp = (Hp + 1) / 2;
        DynamaxTicks = 0;
        Skills.EndMax();
    }
    internal void TickMax()
    {
        if (DynamaxTicks == 1) EndMax();
        else if (DynamaxTicks > 1) DynamaxTicks--;
    }
    internal void ClearZ()
    {
        if (!ZReady) return;
        if (Skills.Cast is { Released: false, Move.ZPowered: true }) Skills.Cast = null;
        Skills.RestoreMoves();
        ZReady = false;
    }
    public int Hp { get; private set; }
    public Position Position { get; private set; }
    public int Stamina { get; private set; } = MaxStamina;
    public int CooldownRemaining { get; private set; }
    public int InvulnerabilityRemaining { get; private set; }
    internal int SashTicks { get; set; }
    internal string? ConsumedBerry { get; set; }
    internal int HeldTicks { get; set; }
    public int? ChoiceSlot { get; internal set; }
    public bool ItemLocks(int slot) => !IsDynamaxed && ChoiceSlot is int locked && locked != slot ||
        Build.Item == "assaultvest" && Skills.Moves[slot].Base.Category == "Status";
    public bool IsInvulnerable => InvulnerabilityRemaining > 0 || SashTicks > 0;
    public bool IsJumping { get; private set; }
    public bool IsAirborne => Build.Floats || IsJumping || Skills.HighAir || Conditions.MagnetTicks > 0 && !Build.Gravity;
    public bool IsSprinting { get; private set; }
    public bool IsDodging => _dashTicks > 0;

    internal PokemonEntity(Combatant build, Arena arena, int x, int z, int durabilityPercent, int team, CompiledMoveDef[] moves)
    {
        Build = build;
        Team = team;
        Skills = new(moves);
        _baseHp = Hp = build.Stats.Hp == 1 ? 1 : Math.Max(1, build.Stats.Hp * durabilityPercent / 100);
        EffectiveSpeed = build.Stats.Spe;
        Conditions.ResetMajor(build.Status);
        Position = arena.Spawn(x, z, Hover);
    }

    public bool CanBeHit(Verticality verticality) => !IsInvulnerable && Reachable(verticality);

    internal int Deployment { get; private set; }
    internal bool Reachable(CompiledMoveDef move) => LayerReachable(move, Skills.HighAir, Skills.Burrowed, IsAirborne, Skills.Vanished, Skills.Diving);
    internal bool LayerReachable(CompiledMoveDef move, bool high, bool buried, bool airborne, bool vanished, bool diving) =>
        LayerReachable(move.Realtime.Verticality, move.Id is "hurricane" or "smackdown", high, buried, airborne, vanished, diving);

    private bool Reachable(Verticality verticality) => LayerReachable(verticality, false, Skills.HighAir, Skills.Burrowed, IsAirborne, Skills.Vanished, Skills.Diving);
    private bool LayerReachable(Verticality verticality, bool antiAir, bool high, bool buried, bool airborne, bool vanished, bool diving) => Hp > 0 &&
        (!vanished || buried || diving && (verticality.HitLayer == "anti_dive" ||
            verticality.BonusAgainstStates.Any(b => b.GetProperty("state").GetString() == "diving"))) &&
        (!high || verticality.HitLayer == "anti_air" || antiAir) &&
        (!buried || verticality.HitLayer == "anti_burrow" ||
            verticality.BonusAgainstStates.Any(b => b.GetProperty("state").GetString() == "burrowed")) &&
        (verticality.HitLayer != "ground_only" || !airborne);

    internal void LeaveField()
    {
        EndMax();
        ClearZ();
        HelpingTicks = 0;
        Deployment++;
        Skills.ResetOnExit();
        DireHitActive = false;
        ChoiceSlot = null;
        SashTicks = HeldTicks = 0;
        Build = Build with { Stages = default, ChangedType = null };
        if (Build.Ability == "regenerator" && Hp > 0) Hp = Math.Min(MaxHp, Hp + MaxHp / 3);
        if (Build.Ability == "naturalcure")
        {
            Build = Build with { Status = MajorStatus.None };
            Conditions.ResetMajor(MajorStatus.None);
        }
        if (Conditions.OriginalAbility is { } ability) Build = Build with { Ability = ability };
        Conditions.Leave();
        BoundTicks = SubstituteHp = 0;
        InvulnerabilityRemaining = _dashTicks = 0;
        IsSprinting = false;
        _previous = default;
    }

    internal void GrantImmunity(int ticks) => InvulnerabilityRemaining = Math.Max(InvulnerabilityRemaining, ticks);

    internal void Place(Arena arena, AimPoint point, int height = 0)
    {
        Position = arena.Spawn(arena.Clamp(point.X, Radius), arena.Clamp(point.Z, Radius), Math.Max(Hover, height));
        _verticalVelocity = 0;
        IsJumping = false;
        Skills.HighAir = height > 0;
    }

    internal void Push(Arena arena, CastWheel direction)
    {
        int distance = !IsAirborne && Build.Species.WeightKg >= 300 ? 300 : 600;
        int x = arena.Sweep(Position.X, Position.Z, (int)(direction.X * distance), Position.Y, true, Radius);
        int z = arena.Sweep(Position.Z, x, (int)(direction.Z * distance), Position.Y, false, Radius);
        Position = new(x, Position.Y, z);
    }

    internal void Dash(Arena arena, AimPoint point)
    {
        int dx = point.X - Position.X, dz = point.Z - Position.Z;
        double fraction = arena.DashFraction(Position, dx, dz, Radius);
        Move(arena, (int)Math.Round(dx * fraction), (int)Math.Round(dz * fraction));
    }

    internal void TakeDamage(int damage)
    {
        Hp = Math.Max(0, Hp - damage);
        if (Hp == 0) Skills.Cast = null;
    }

    internal void Advance(FrameInput input, Arena arena)
    {
        if (Hp == 0) return;
        if (CooldownRemaining > 0) CooldownRemaining--;
        if (SashTicks > 0) SashTicks--;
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

        if (!Build.Gravity && Skills.MovementPercent == 100 && input.Jump && !_previous.Jump && !IsDodging && (!IsJumping || Build.Floats && _extraJump))
        {
            _extraJump = !IsJumping && Build.Floats;
            _verticalVelocity = Gravity * JumpTicksToPeak;
            IsJumping = true;
        }
        _previous = input;
        if (Stamina < SprintCost) _exhausted = true;
        if (Stamina >= MaxStamina / 5) _exhausted = false;
        IsSprinting = Skills.MovementPercent == 100 && !IsDodging && input.Sprint && length > 0 && !_exhausted;
        if (IsSprinting) Stamina -= SprintCost;
        else if (!IsDodging) Stamina = Math.Min(MaxStamina, Stamina + 15);

        int speed = EffectiveSpeed;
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
        int feet = Math.Max(y, arena.Floor(Position.X, Position.Z, Radius));
        int x = arena.Sweep(Position.X, Position.Z, dx, feet, true, Radius);
        int z = arena.Sweep(Position.Z, x, dz, feet, false, Radius);
        int floor = arena.Floor(x, z, Radius);
        // Hover above the ground, but never gain altitude merely by crossing a low obstacle.
        int rest = Math.Max(Hover, floor);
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
