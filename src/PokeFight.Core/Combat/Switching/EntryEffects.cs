using PokeFight.Core.Combat.Skills;
using PokeFight.Core.Combat.Switching;
using PokeFight.Core.Formulas;

namespace PokeFight.Core.Combat;

public sealed partial class BattleWorld
{
    internal void ApplyEntry(PokemonEntity unit)
    {
        if (Side(unit.Team).HealReplacement)
        {
            unit.Heal(unit.MaxHp);
            Side(unit.Team).HealReplacement = false;
        }
        int hp = unit.Hp;
        if (_teams.Length != 0) _teams[unit.Team].Hazards.Apply(unit, _formula, Terrain, Weather);
        if (unit.Hp < hp) { int slot = _units.IndexOf(unit); _events.Add(new(slot, "hazards", "hazard", new(unit.Position.X, unit.Position.Z), slot, hp - unit.Hp)); }
        if (unit.Hp == 0) return;
        CheckHeld(unit);
        ApplyEntryAbility(unit);
    }
    private void ApplyEntryAbility(PokemonEntity unit)
    {
        ApplyField(unit, unit.Build.Ability);
        if (unit.Build.Ability != "intimidate") return;
        foreach (var enemy in _units)
        {
            var foe = enemy.Build;
            if (enemy.Team == unit.Team || foe.Item == "clearamulet" || foe.Ability is
                "clearbody" or "innerfocus" or "scrappy" or "oblivious" or "owntempo" or "hypercutter" or "whitesmoke") continue;
            enemy.Build = foe with { Stages = foe.Stages with { Atk = Math.Max(-6, foe.Stages.Atk - 1) } };
            CheckHeld(enemy);
        }
    }
    private void Eject(PokemonEntity target, string id)
    {
        int slot = _units.IndexOf(target);
        if (_teams.Length == 0 || slot < 0 || target.Hp <= 0 || target.IsDynamaxed ||
            target.Build.Ability == "suctioncups" || target.Conditions.Ingrain ||
            _teams[slot].Phase != SwitchPhase.Ready || _teams[slot].FirstReserve < 1) return;
        Replace(slot, _teams[slot].FirstReserve, id);
        _units[slot].GrantImmunity(12);
        Enter(slot);
    }

    private void StatusMove(int side, PokemonEntity target, string id)
    {
        var b = target.Build;
        var source = _units[side];
        switch (id)
        {
            case "lockon" or "mindreader": source.Conditions.AimTicks = 360; return;
            case "foresight" or "odorsleuth" or "miracleeye":
                target.Build = b with { Stages = b.Stages with { Evasion = Math.Min(0, b.Stages.Evasion) } };
                source.Conditions.AimTicks = 180;
                return;
            case "transform":
                source.Conditions.ChangeAbility(source, b.Ability);
                source.Build = source.Build with { Stages = b.Stages, ChangedType = b.SingleType ?? b.Species.Types[0] };
                return;
            case "conversion2" when source.Build.TeraType == null && target.Conditions.LastSlot >= 0:
                string type = target.Skills.Moves[target.Conditions.LastSlot].Base.Type;
                string? resist = _data.TypeChart[type].Where(pair => pair.Value < 1)
                    .OrderBy(pair => pair.Value).ThenBy(pair => pair.Key, StringComparer.Ordinal).FirstOrDefault().Key;
                if (resist != null) source.Build = source.Build with { ChangedType = resist };
                return;
            case "forestscurse" or "trickortreat" when b.TeraType == null:
                target.Build = b with { ChangedType = id == "forestscurse" ? "Grass" : "Ghost" };
                return;
            case "venomdrench" when b.Status is MajorStatus.Poison or MajorStatus.Toxic:
                Shift(target, new(Atk: -1, Spa: -1, Spe: -1)); return;
            case "psychoshift" when source.Build.Status != MajorStatus.None:
                if (TryInflict(_units.IndexOf(target), source.Build.Status)) Cure(source);
                return;
            case "curse" when !source.Build.HasType("Ghost"): Shift(source, new(Atk: 1, Def: 1, Spe: -1)); return;
            case "curse" when !target.Conditions.Cursed: source.TakeDamage(source.MaxHp / 2); target.Conditions.Cursed = true; return;
            case "memento": source.TakeDamage(source.Hp); return;
            case "bestow" when b.Item == "" && Removable(source):
                target.Build = b with { Item = source.Build.Item };
                source.Build = source.Build with { Item = "" };
                source.ChoiceSlot = null;
                return;
            case "reflecttype" when source.Build.TeraType == null:
                source.Build = source.Build with { ChangedType = b.SingleType ?? b.Species.Types[0] }; return;
            case "roleplay" or "doodle":
                foreach (var ally in _units.Where(u => u == source || id == "doodle" && u.Team == source.Team))
                    ally.Conditions.ChangeAbility(ally, b.Ability);
                return;
            case "skillswap":
                target.Conditions.ChangeAbility(target, source.Build.Ability);
                source.Conditions.ChangeAbility(source, b.Ability);
                return;
            case "entrainment": target.Conditions.ChangeAbility(target, source.Build.Ability); return;
            case "gastroacid": target.Conditions.ChangeAbility(target, ""); return;
            case "worryseed": target.Conditions.ChangeAbility(target, "insomnia"); if (b.Status == MajorStatus.Sleep) Cure(target); return;
            case "simplebeam": target.Conditions.ChangeAbility(target, "simple"); return;
            case "powerswap" or "guardswap" or "speedswap" or "powersplit" or "guardsplit":
                var a = source.Build.Stages;
                var t = b.Stages;
                StatStages Copy(StatStages own, StatStages other) => id switch
                {
                    "powerswap" => own with { Atk = other.Atk, Spa = other.Spa },
                    "guardswap" => own with { Def = other.Def, Spd = other.Spd },
                    "powersplit" => own with { Atk = (own.Atk + other.Atk) / 2, Spa = (own.Spa + other.Spa) / 2 },
                    "guardsplit" => own with { Def = (own.Def + other.Def) / 2, Spd = (own.Spd + other.Spd) / 2 },
                    _ => own with { Spe = other.Spe }
                };
                source.Build = source.Build with { Stages = Copy(a, t) };
                target.Build = b with { Stages = Copy(t, a) };
                return;
            case "roar" or "whirlwind": Eject(target, id); return;
            case "leechseed" when !b.HasType("Grass") && target.Conditions.SeedSlot < 0:
                target.Conditions.SeedSlot = side;
                target.Conditions.SeedAge = 0;
                return;
            case "trick" or "switcheroo" when (source.Build.Item == "" || Removable(source)) && (b.Item == "" || Removable(target)):
                target.Build = b with { Item = source.Build.Item };
                source.Build = source.Build with { Item = b.Item };
                source.ChoiceSlot = target.ChoiceSlot = null;
                CheckHeld(source);
                return;
            case "corrosivegas" when Removable(target):
                target.Build = b with { Item = "" };
                target.ChoiceSlot = null;
                return;
            case "meanlook" or "block" or "spiderweb" or "octolock": target.Conditions.Trapped = true; return;
            case "spite" when target.Conditions.LastSlot >= 0: target.Skills.DelaySlot(target.Conditions.LastSlot); return;
            case "quash" when !target.IsDynamaxed: Interrupt(_units.IndexOf(target)); target.Skills.StunTicks = 36; return;
            case "psychup": source.Build = source.Build with { Stages = b.Stages }; return;
            case "heartswap":
                target.Build = b with { Stages = source.Build.Stages };
                source.Build = source.Build with { Stages = b.Stages };
                return;
            case "topsyturvy":
                var s = b.Stages;
                target.Build = b with { Stages = new(-s.Atk, -s.Def, -s.Spa, -s.Spd, -s.Spe, -s.Accuracy, -s.Evasion) };
                return;
            case "soak" or "magicpowder" when b.TeraType == null:
                target.Build = b with { ChangedType = id == "soak" ? "Water" : "Psychic" };
                return;
            case "strengthsap":
                Recover(source, id, StatStages.Apply(b.Stats.Atk, b.Stages.Atk));
                Shift(target, new(Atk: -1));
                return;
            case "painsplit":
                int hp = (source.Hp + target.Hp) / 2;
                if (source.Hp < hp) Recover(source, id, hp - source.Hp); else source.TakeDamage(source.Hp - hp);
                if (target.Hp < hp) Recover(target, id, hp - target.Hp); else target.TakeDamage(target.Hp - hp);
                return;
            case "purify" when b.Status != MajorStatus.None: Cure(target); Recover(source, id, source.MaxHp / 2); return;
        }
        if (id == "partingshot")
        {
            var stages = b.Stages with { Atk = Math.Max(-6, b.Stages.Atk - 1), Spa = Math.Max(-6, b.Stages.Spa - 1) };
            if (stages == b.Stages || b.Ability == "clearbody" || b.Item == "clearamulet") return;
            target.Build = b with { Stages = stages };
            CheckHeld(target);
            Pivot(side, id);
        }
        else if (id == "defog")
        {
            foreach (var team in _teams) team.Hazards.Clear();
            Side(target.Team).ClearScreens();
            Terrain = Terrain.None;
            target.Build = b with { Stages = b.Stages with { Evasion = Math.Max(-6, b.Stages.Evasion - 1) } };
        }
    }
}
