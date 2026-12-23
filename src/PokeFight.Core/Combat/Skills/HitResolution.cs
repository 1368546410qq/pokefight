using PokeFight.Core.Combat.Skills;
using PokeFight.Core.Combat.Movement;
using PokeFight.Core.Formulas;

namespace PokeFight.Core.Combat;

public sealed partial class BattleWorld
{
    private void Resolve(HitRequest request, int strike = 0, int count = 1)
    {
        var source = _units[request.Source];
        var target = _units[request.Target];
        var move = DamageFormula.ResolveMove(source.Build, request.Cast?.Move ?? _data.Moves[request.MoveId]);
        if (source.Conditions.Electrify > 0 && move.Base.Category != "Status")
        {
            move = move with { Base = move.Base with { Type = "Electric" } };
            source.Conditions.Electrify = 0;
        }
        if (_ionDelugeUntil > ActiveTicks && move.Base.Type == "Normal" && move.Base.Category != "Status")
            move = move with { Base = move.Base with { Type = "Electric" } };
        if (source.Hp == 0 || !target.Reachable(move) || target.InvulnerabilityRemaining > 0 || strike == 0 && target.SashTicks > 0) return;
        if (move.Base.Type == "Ground" && target.Conditions.MagnetTicks > 0 && !target.Build.Gravity && move.Id != "thousandarrows") return;
        if (move.Id == "fakeout" && request.Cast == null && ActiveTicks - source.EnteredAt > 5 * TickRate) return;
        var settings = request.Context ?? new DamageContext();
        var hit = new HitEvent(request, move, settings with
        {
            Weather = settings.Weather == Weather.Clear ? Weather : settings.Weather,
            Terrain = settings.Terrain == Terrain.None ? Terrain : settings.Terrain
        });
        if (hit.Context.Terrain == Terrain.Psychic && move.Priority > 0 && !target.IsAirborne)
        {
            if (source.Team != target.Team) return;
            // Standalone damage calculations assume opposing sides. Friendly hits have no priority shield.
            hit.Context = hit.Context with { Terrain = Terrain.None };
        }
        foreach (var hook in _hooks)
        {
            hook.OnBeforeHit(this, hit);
            if (hit.Cancelled) return;
        }
        if (move.Base.Category == "Status")
        {
            if (target.SubstituteHp > 0 && !move.Base.Flags.Contains("sound") && move.Id != "defog" ||
                move.Id == "thunderwave" && target.Build.HasType("Ground") ||
                move.Base.Flags.Contains("powder") && (target.Build.HasType("Grass") || target.Build.Ability == "overcoat")) return;
            if (target.Conditions.MagicCoat > 0 && source.Team != target.Team && move.Base.Flags.Contains("reflectable"))
            {
                target.Conditions.MagicCoat = 0;
                Resolve(new(request.Target, request.Source, move.Id, hit.Context));
                return;
            }
            var protection = Side(target.Team);
            if (protection.Safeguard == 0 || source.Team == target.Team)
                ApplyCondition(target, move.Base.Effects, hit.Context);
            if (protection.Mist == 0 && move.Base.Target is "normal" or "allAdjacentFoes" && move.Base.Effects.TryGetProperty("boosts", out var boosts))
                ApplyBoosts(target, boosts);
            if (request.Cast != null && move.Realtime.Doubles.TargetScope == "single_enemy") request.Cast.LockedTarget = target;
            StatusMove(request.Source, target, move.Id);
            CheckHeld(target);
            return;
        }
        var context = hit.Context;
        if (move.Id == "dreameater" && target.Build.Status != MajorStatus.Sleep) return;
        if (context.PowerOverride == null)
            context = context with { PowerOverride = VariablePower(source, target, move, strike) };
        bool helped = request.Cast?.Helped == true || source.HelpingTicks > 0;
        if (helped) context = context with { PowerOverride = Math.Min(65535, (context.PowerOverride ?? move.Base.BasePower) * 3 / 2) };
        string? state = target.Skills.HighAir ? "high_air" : target.Skills.Burrowed ? "burrowed" : target.Skills.Diving ? "diving" : null;
        double multiplier = state == "high_air" && move.Id is "hurricane" or "smackdown" ? 2 : 1;
        if (move.Base.Type == "Fire" && _waterSportUntil > ActiveTicks || move.Base.Type == "Electric" && _mudSportUntil > ActiveTicks)
            multiplier /= 3;
        if (target.Conditions.Tarred && move.Base.Type == "Fire") multiplier *= 2;
        if (source.Conditions.Charged && move.Base.Type == "Electric")
        {
            multiplier *= 2;
            source.Conditions.Charged = false;
        }
        foreach (var bonus in move.Realtime.Verticality.BonusAgainstStates)
            if (bonus.GetProperty("state").GetString() == state) multiplier = bonus.GetProperty("damageMultiplier").GetDouble();
        if (target.Skills.Cast is { Released: false } charging &&
            charging.Move.Realtime.ChargeRule.Interruptible == "super_armor") multiplier *= .75;
        bool critical = context.Critical ?? (move.Id is "surgingstrikes" or "wickedblow" or "flowertrick" or "frostbreath" or "stormthrow" || (source.DireHitActive
            ? HighCritMove(move.Id) || NextRandom(2) == 0
            : NextRandom(24) == 0));
        var barriers = Side(target.Team);
        if (barriers.LuckyChant > 0) critical = false;
        if (move.Id is "brickbreak" or "psychicfangs" or "ragingbull") barriers.ClearScreens();
        if (!critical && source.Team != target.Team && source.Build.Ability != "infiltrator" &&
            (barriers.AuroraVeil > 0 || (move.Base.Category == "Physical" ? barriers.Reflect : barriers.LightScreen) > 0)) multiplier *= .5;
        if (source.Hp * 3 <= source.MaxHp && (source.Build.Ability, move.Base.Type) is
            ("blaze", "Fire") or ("torrent", "Water") or ("overgrow", "Grass") or ("swarm", "Bug")) multiplier *= 1.5;
        var attackingBuild = SuppressItem(source) ? source.Build with { Item = "" } : source.Build;
        var defendingBuild = SuppressItem(target) ? target.Build with { Item = "" } : target.Build;
        hit.Damage = _formula.Calculate(attackingBuild, defendingBuild, move, context with
        {
            Critical = critical,
            WonderRoom = _wonderRoomUntil > ActiveTicks,
            Roll = context.Roll ?? 85 + NextRandom(16),
            SourceAirborne = source.IsAirborne,
            TargetAirborne = target.IsAirborne,
            FinalModifier4096 = (int)Math.Min(65535, context.FinalModifier4096 * multiplier)
        });
        double effectiveness = _formula.Effectiveness(move.Base, target.Build, context.Weather);
        if (hit.Damage > 0 && FixedDamage(source, target, move.Id, request.Cast) is int fixedDamage)
        {
            hit.Damage = fixedDamage <= 0 ? 0 : Math.Max(1, (int)((long)fixedDamage * context.FinalModifier4096 / 4096));
            critical = false;
            effectiveness = 1;
        }
        if (hit.Damage <= 0) return;
        if (helped && request.Cast?.Helped != true)
        {
            source.HelpingTicks = 0;
            if (request.Cast != null) request.Cast.Helped = true;
        }
        if (request.Cast is { } released && (move.ZPowered || source.IsDynamaxed)) ApplyUpgradeHit(source, target, released);
        if (strike == 0 && request.Cast != null) count = Hits(source, move.Id);
        bool secondStrike = strike + 1 < count;
        if (target.SubstituteHp > 0)
        {
            target.SubstituteHp = Math.Max(0, target.SubstituteHp - hit.Damage);
            LifeOrb(hit);
            if (secondStrike) Resolve(request, strike + 1, count);
            if (move.Id is "uturn" or "voltswitch" or "flipturn") Pivot(request.Source, move.Id);
            return;
        }
        if (target.Skills.ShieldTicks > 0 && !target.Skills.MaxGuard && target.Skills.ShieldMove == "endure")
            hit.Damage = Math.Min(hit.Damage, target.Hp - 1);
        BeforeItemDamage(target, hit);
        if (AllowAffection && !target.AffectionEndured && target.Hp > 1 && hit.Damage >= target.Hp &&
            target.Build.Friendship >= Profiles.FriendshipRules.SoulPartnerThreshold && NextRandom(100) < 5)
        {
            target.AffectionEndured = true;
            hit.Damage = target.Hp - 1;
            _events.Add(new(request.Target, move.Id, "affection_endure", new(target.Position.X, target.Position.Z)));
        }
        int dealt = Math.Min(target.Hp, hit.Damage);
        if (dealt <= 0) return;
        target.TakeDamage(hit.Damage);
        if (target.Skills.Cast is { Released: false } waiting && waiting.Move.Id switch
        {
            "counter" => move.Base.Category == "Physical",
            "mirrorcoat" => move.Base.Category == "Special",
            "bide" or "metalburst" or "comeuppance" => true,
            _ => false
        })
        {
            waiting.StoredDamage += dealt;
            waiting.LastAttacker = source;
        }
        if (target.Skills.HighAir)
        {
            target.Place(_arena, new(target.Position.X, target.Position.Z));
            target.Skills.Cast = null;
        }
        if (target.Skills.Cast is { Released: false } cast && cast.Move.Realtime.ChargeRule.Interruptible == "cancel_on_hit")
            Interrupt(request.Target);
        if (target.Build.Status == MajorStatus.Freeze && (move.Base.Type == "Fire" || move.Base.Flags.Contains("defrost")) ||
            target.Build.Status == MajorStatus.Sleep && hit.Damage * 4 >= target.MaxHp) Cure(target);
        if (move.Id == "extremespeed" && target.Hp > 0 && !target.IsDynamaxed)
            target.Push(_arena, request.Cast?.Wheel ?? new CastWheel(move.Targeting, source.Position, new(target.Position.X, target.Position.Z)));
        Secondary(target, move, context);
        if (move.Id == "fakeout" && target.Hp > 0 && !target.IsDynamaxed && target.Build.Ability is not ("innerfocus" or "shielddust"))
        {
            if (target.Skills.Cast is { Released: false }) target.Skills.Cast = null;
            target.Skills.StunTicks = Math.Max(48, target.Skills.StunTicks);
        }
        _hitDetails[_events.Count] = new(critical, effectiveness, move.Base.Type, strike, count);
        _events.Add(new(request.Source, move.Id, "hit", new(target.Position.X, target.Position.Z), request.Target, dealt));
        if (target.Hp == 0 && target.Team != source.Team)
        {
            if (target.Conditions.DestinyTicks > 0 && !source.IsDynamaxed) source.TakeDamage(source.Hp);
            if (target.Conditions.GrudgeTicks > 0 && request.Cast is { } used) source.Skills.DelaySlot(used.Slot);
        }
        AfterStrike(source, target, move.Id, dealt);
        foreach (var hook in _hooks) hook.OnAfterHit(this, hit);
        if (move.Id is "dragontail" or "circlethrow") Eject(target, move.Id);
        if (secondStrike && _units[request.Source] == source && _units[request.Target] == target) Resolve(request, strike + 1, count);
    }

    // The generated base table does not currently carry Showdown's critRatio field.
    private static bool HighCritMove(string id) => id is "10000000voltthunderbolt" or "aeroblast" or "aircutter" or
        "aquacutter" or "attackorder" or "blazekick" or "crabhammer" or "crosschop" or "crosspoison" or "drillrun" or
        "ivycudgel" or "karatechop" or "leafblade" or "nightslash" or "poisontail" or "psychocut" or "razorleaf" or
        "shadowclaw" or "slash" or "snipeshot" or "spacialrend" or "stoneedge" or "flowertrick" or "frostbreath" or
        "stormthrow" or "surgingstrikes" or "wickedblow";

    public void Interrupt(int slot)
    {
        var state = _units[slot].Skills;
        if (state.Cast is { Released: false } cast && cast.Move.Realtime.ChargeRule.Interruptible != "super_armor")
            state.Cast = null;
    }

    internal void Counter(HitRequest incoming, DamageContext context)
    {
        var attacker = _units[incoming.Source];
        var unit = _units[incoming.Target];
        var rule = unit.Skills.CounterRule;
        if (unit.Skills.CounterTicks > 0) unit.Skills.EndCounter();
        else unit.Skills.ExpiredCounter = null;
        unit.GrantImmunity(MoveTimeline.Ticks(rule.GetProperty("invulnerableSec").GetDouble()));
        // Prefer the back, then test adjacent directions if a wall or another unit occupies it.
        double angle = Math.Atan2(-attacker.Facing.Z, -attacker.Facing.X);
        double distance = rule.GetProperty("behind").GetDouble() * 1000;
        foreach (int offset in new[] { 0, 1, -1, 2, -2, 3, -3, 4 })
        {
            double a = angle + offset * Math.PI / 4;
            int x = attacker.Position.X + (int)Math.Round(distance * Math.Cos(a));
            int z = attacker.Position.Z + (int)Math.Round(distance * Math.Sin(a));
            if (_arena.Clamp(x) != x || _arena.Clamp(z) != z || _arena.Floor(x, z) > 0 ||
                _units.Any(u => u != unit && u.Hp > 0 && CastWheel.Distance(u.Position, new(x, 0, z)) < u.Radius + unit.Radius)) continue;
            unit.Place(_arena, new(x, z));
            break;
        }
        _events.Add(new(incoming.Target, "suckerpunch", "blink", new(unit.Position.X, unit.Position.Z), incoming.Source));
        Resolve(new(incoming.Target, incoming.Source, "suckerpunch", new(Weather: context.Weather, Terrain: context.Terrain)));
    }

    public void PreselectPivot(int slot, Combatant reserve, params string[] moves)
    {
        if (_teams.Length > 0) throw new InvalidOperationException("Use FrameInput.PivotTo for team battles.");
        var unit = _units[slot];
        unit.Skills.Reserve = new(reserve, _arena, 0, 0, _durabilityPercent, unit.Team,
            moves.Select(id => _data.Moves[id]).ToArray());
        if (unit.Skills.PivotTicks > 0) Pivot(slot);
    }

    internal void Pivot(int slot, string move = "uturn")
    {
        if (_teams.Length > 0) { TeamPivot(slot, move); return; }
        var unit = _units[slot];
        if (unit.Skills.Reserve is not { Hp: > 0 } next)
        {
            unit.Skills.PivotTicks = TickRate;
            return;
        }
        var point = new AimPoint(unit.Position.X, unit.Position.Z);
        unit.LeaveField();
        next.Place(_arena, point);
        next.GrantImmunity(12);
        next.Skills.Reserve = unit;
        _units[slot] = next;
        _events.Add(new(slot, move, "switch", point));
        foreach (var hook in _hooks) hook.OnSwitchIn(this, next);
    }
}
