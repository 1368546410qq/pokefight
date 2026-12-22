using PokeFight.Core.Combat.Skills;
using PokeFight.Core.Formulas;

namespace PokeFight.Core.Combat;

public sealed partial class BattleWorld
{
    private void PeriodicStatus(int slot)
    {
        var u = _units[slot];
        var c = u.Conditions;
        if (c.Embargo > 0) c.Embargo--;
        if (c.Electrify > 0) c.Electrify--;
        if (c.MagicCoat > 0) c.MagicCoat--;
        if (c.Snatch > 0) c.Snatch--;
        if (c.AimTicks > 0) c.AimTicks--;
        if (c.Imprison > 0) c.Imprison--;
        if (c.DestinyTicks > 0) c.DestinyTicks--;
        if (c.GrudgeTicks > 0) c.GrudgeTicks--;
        if (c.MagnetTicks > 0) c.MagnetTicks--;
        if (c.PowderTicks > 0) c.PowderTicks--;
        if (u.Build.Status != MajorStatus.Sleep) c.Nightmare = false;
        if (c.WishTicks > 0 && --c.WishTicks == 0) Recover(u, "wish", u.MaxHp / 2);
        if (c.PerishTicks > 0 && --c.PerishTicks == 0) u.TakeDamage(u.Hp);
        if (c.SeedSlot >= 0 && ++c.SeedAge % 120 == 0 && u.Build.Ability != "magicguard")
        {
            int amount = Math.Min(u.Hp, Math.Max(1, u.MaxHp / 8));
            Residual(slot, "leechseed", amount);
            if (u.Build.Ability == "liquidooze") Residual(c.SeedSlot, "liquidooze", amount);
            else Recover(_units[c.SeedSlot], "leechseed", amount);
        }
        if (ActiveTicks % 120 == 0)
        {
            if (c.Cursed) Residual(slot, "curse", u.MaxHp / 4);
            if (c.Nightmare) Residual(slot, "nightmare", u.MaxHp / 4);
            if (c.AquaRing) Recover(u, "aquaring", u.MaxHp / 16);
            if (c.Ingrain) Recover(u, "ingrain", u.MaxHp / 16);
        }
        if (c.Drowsy > 0 && --c.Drowsy == 0) TryInflict(slot, MajorStatus.Sleep);
        if (u.BoundTicks > 0)
        {
            u.BoundTicks--;
            if (++c.BindAge % 120 == 0) Residual(slot, "bind", u.MaxHp / 8);
        }
        if (_teams.Length == 0 || !ShadowTrapped(slot)) c.ShadowAge = 0;
        else if (++c.ShadowAge % 120 == 0) Residual(slot, "shadowtag", u.MaxHp / 16);
        if (u.Build.Ability == "speedboost" && ++c.SpeedAge % 300 == 0 && u.Build.Stages.Spe < 6)
            u.Build = u.Build with { Stages = u.Build.Stages with { Spe = u.Build.Stages.Spe + 1 } };
        if (u.Build.Status == MajorStatus.None) return;
        c.Pulse++;
        if (u.Build.Paralyzed && c.Pulse % 210 == 0 && NextRandom(4) == 0)
        {
            if (u.Skills.Cast is { Released: false } cast && cast.Move.Realtime.ChargeRule.Interruptible == "cancel_on_hit")
                u.Skills.Cast = null;
            u.Skills.StunTicks = Math.Max(u.Skills.StunTicks, 15);
        }
        if (c.Pulse % 120 != 0) return;
        switch (u.Build.Status)
        {
            case MajorStatus.Burn: Residual(slot, "burn", u.MaxHp / 16); break;
            case MajorStatus.Poison: Residual(slot, "poison", u.MaxHp / 8); break;
            case MajorStatus.Toxic:
                c.ToxicStage = Math.Min(15, c.ToxicStage + 1);
                Residual(slot, "toxic", u.MaxHp * c.ToxicStage / 16);
                break;
        }
    }

    private FrameInput ConditionInput(int slot, FrameInput input)
    {
        var u = _units[slot];
        var c = u.Conditions;
        PeriodicStatus(slot);
        int? index = input.Skill;
        if (index != null && c.Encore > 0) index = c.EncoreSlot;
        if (index is int k && ((uint)k >= u.Skills.Moves.Count || !SuppressItem(u) && u.ItemLocks(k) || c.Disable > 0 && c.DisabledSlot == k ||
            c.Taunt > 0 && u.Skills.Moves[k].Base.Category == "Status")) index = null;
        if (index is int pending && _units.Any(enemy => enemy.Team != u.Team && enemy.Hp > 0 && enemy.Conditions.Imprison > 0 &&
            enemy.Skills.Moves.Any(m => m.Id == u.Skills.Moves[pending].Id))) index = null;
        if (c.Torment > 0)
        {
            if (index == c.LastSlot) index = null;
            c.Torment--;
        }
        if (u.Build.Gravity && index is int air && u.Skills.Moves[air].Id is "fly" or "bounce" or "skydrop") index = null;
        if (c.Infatuated && index is int action && u.Skills.Cast == null && !u.IsDodging &&
            u.Skills.StunTicks == 0 && u.Skills.Cooldown(action) <= 1 && NextRandom(2) == 0) index = null;
        if (c.HealBlock > 0) c.HealBlock--;
        if (c.Encore > 0) c.Encore--;
        if (c.Taunt > 0) c.Taunt--;
        if (c.Disable > 0) c.Disable--;
        bool confused = c.Confusion > 0;
        if (confused) c.Confusion--;
        input = input with { Skill = index };
        var move = index is int i ? u.Skills.Moves[i] : null;
        if (u.Build.Status == MajorStatus.Freeze)
        {
            bool struggle = input.Jump && !c.Jump || input.X != 0 && Math.Sign(input.X) != c.LastX || input.Z != 0 && Math.Sign(input.Z) != c.LastZ;
            c.LastX = Math.Sign(input.X); c.LastZ = Math.Sign(input.Z); c.Jump = input.Jump;
            c.Remaining -= struggle ? 7 : 1;
            if (c.Remaining <= 0) Cure(u);
            else if (move == null || !move.Base.Flags.Contains("defrost") || u.Skills.Cooldown(index!.Value) > 1 ||
                     u.Skills.StunTicks > 0 || u.Skills.Cast != null || u.IsDodging) return default;
            else Cure(u);
        }
        if (u.Build.Status == MajorStatus.Sleep)
        {
            if (--c.Remaining <= 0) Cure(u);
            else return move?.Id is "snore" or "sleeptalk" ? new(Skill: index, Aim: input.Aim) : default;
        }
        if (move?.Id is "snore" or "sleeptalk") return input with { Skill = null };
        if (confused && index is int selected && u.Skills.Cast == null && u.Skills.StunTicks == 0 &&
            !u.IsDodging && u.Skills.Cooldown(selected) <= 1 && NextRandom(3) == 0)
        {
            Residual(slot, "confusion", u.MaxHp / 16);
            return input with { Skill = null };
        }
        return input;
    }

    private void SleepMove(PokemonEntity u, MoveTimeline cast)
    {
        if (cast.Move.Id == "rest")
        {
            if (u.Conditions.HealBlock > 0 || u.Hp >= u.MaxHp || !CanInflict(u, MajorStatus.Sleep, Terrain, Weather)) return;
            Cure(u);
            Inflict(u, MajorStatus.Sleep, Terrain, Weather);
            CheckHeld(u);
            Recover(u, "rest", u.MaxHp);
            return;
        }
        if (u.Build.Status != MajorStatus.Sleep) return;
        var candidates = Enumerable.Range(0, u.Skills.Moves.Count)
            .Where(i => u.Skills.Moves[i].Id is not ("sleeptalk" or "rest") && (u.Skills.Moves[i].Id != "fakeout" || ActiveTicks - u.EnteredAt <= 5 * TickRate) && u.Skills.Cooldown(i) == 0).ToArray();
        if (candidates.Length == 0) return;
        int slot = candidates[NextRandom((uint)candidates.Length)];
        u.Skills.Cast = new(u, slot, new(Skill: slot, Aim: cast.Aim));
        u.Skills.Cast.Wheel = Wheel(u.Skills.Cast.Move.Targeting, u.Position, cast.Aim);
    }
}
