using System.Text.Json;
using PokeFight.Core.Combat.Skills;
using PokeFight.Core.Data;
using PokeFight.Core.Formulas;

namespace PokeFight.Core.Combat;

internal static class ZMoveHandler
{
    private static bool Matches(DataRegistry data, PokemonEntity unit, Item crystal, CompiledMoveDef move)
    {
        if (!data.Upgrades.TryGetValue(move.Id, out var upgrade)) return false;
        if (crystal.ZFrom != null) return crystal.ZFrom == move.Id && crystal.ZUsers.Contains(unit.Build.Species.Id);
        return crystal.ZType == DamageFormula.ResolveMove(unit.Build, move).Base.Type && (upgrade.ZPower != null || upgrade.ZEffect != null ||
            upgrade.ZBoost.ValueKind == JsonValueKind.Object);
    }

    internal static bool Eligible(DataRegistry data, PokemonEntity unit) =>
        data.Items.TryGetValue(unit.Build.Item, out var crystal) && crystal.ZMove != null &&
        unit.Skills.OriginalMoves.Any(move => Matches(data, unit, crystal, move));

    internal static void Toggle(DataRegistry data, PokemonEntity unit)
    {
        if (unit.ZReady) { unit.ClearZ(); return; }
        var crystal = data.Items[unit.Build.Item];
        var z = data.Moves[crystal.ZMove!];
        CompiledMoveDef Upgrade(CompiledMoveDef move)
        {
            if (!Matches(data, unit, crystal, move)) return move;
            if (move.Base.Category == "Status") return move with { ZPowered = true };
            var attack = crystal.ZFrom == null ? z.Base with
            {
                BasePower = data.Upgrades[move.Id].ZPower!.Value,
                Category = DamageFormula.ResolveMove(unit.Build, move).Base.Category
            } : z.Base;
            if (attack.Category == "Status") return z with { ZPowered = true };
            return z with
            {
                Base = attack,
                ZPowered = true,
                Realtime = z.Realtime with
                {
                    Targeting = z.Targeting with { Mode = "auto_lock_range", AutoLock = true, Range = 14 },
                    Doubles = z.Realtime.Doubles with { TargetScope = "all_enemies", FriendlyFire = false, SpreadMultiplier = .75 }
                }
            };
        }
        unit.Skills.ReplaceMoves(unit.Skills.OriginalMoves.Select(Upgrade).ToArray());
        unit.ZReady = true;
    }
}

internal static class DynamaxHandler
{
    // All four slots share a five-second clock. Original cooldowns continue in the background.
    internal static CompiledMoveDef[] Map(DataRegistry data, PokemonEntity unit)
    {
        var b = unit.Build;
        var special = b.Gigantamax && b.Species.GmaxMove != null ? data.Moves[b.Species.GmaxMove] : null;
        CompiledMoveDef Upgrade(CompiledMoveDef original)
        {
            var move = DamageFormula.ResolveMove(b, original);
            var max = data.Moves["maxguard"];
            if (move.Base.Category != "Status")
            {
                max = special?.Base.Type == move.Base.Type ? special : data.MaxMoves[move.Base.Type];
                int power = max.Base.BasePower == 160 ? 160 : data.Upgrades.GetValueOrDefault(move.Id)?.MaxPower ?? 100;
                max = max with { Base = max.Base with { Category = move.Base.Category, BasePower = power } };
            }
            return max with { Realtime = max.Realtime with { CooldownSec = 5 } };
        }
        return unit.Skills.OriginalMoves.Select(Upgrade).ToArray();
    }
}

public sealed partial class BattleWorld
{
    private void ReleaseZ(int slot, PokemonEntity unit, MoveTimeline cast)
    {
        unit.ClearZ();
        Gimmicks.Spend(Trainer(slot), Gimmick.ZMove);
        _events.Add(new(slot, cast.Move.Id, "z_release", new(unit.Position.X, unit.Position.Z)));
        if (cast.Move.Base.Category != "Status" || !_data.Upgrades.TryGetValue(cast.Move.Id, out var upgrade)) return;
        if (upgrade.ZBoost.ValueKind == JsonValueKind.Object) ApplyBoosts(unit, upgrade.ZBoost);
        var stages = unit.Build.Stages;
        switch (upgrade.ZEffect)
        {
            case "clearnegativeboost":
                unit.Build = unit.Build with
                {
                    Stages = new(Math.Max(0, stages.Atk), Math.Max(0, stages.Def),
                    Math.Max(0, stages.Spa), Math.Max(0, stages.Spd), Math.Max(0, stages.Spe),
                    Math.Max(0, stages.Accuracy), Math.Max(0, stages.Evasion))
                };
                break;
            case "crit2": unit.DireHitActive = true; break;
            case "curse" when !unit.Build.HasType("Ghost"): Shift(unit, new(Atk: 1)); break;
            case "curse" or "heal": unit.Heal(unit.MaxHp); break;
            case "redirect": unit.Skills.Powder = false; unit.Skills.FollowMeTicks = 3 * TickRate; break;
            case "healreplacement": Side(unit.Team).HealReplacement = true; break;
        }
    }

    private void Shift(PokemonEntity unit, StatStages delta)
    {
        var b = unit.Build;
        var s = b.Stages;
        bool immune = b.Ability is "clearbody" or "whitesmoke" || b.Item == "clearamulet";
        int Add(int n, int change) => Math.Clamp(n + (immune ? Math.Max(0, change) : change), -6, 6);
        unit.Build = b with
        {
            Stages = new(Add(s.Atk, delta.Atk), Add(s.Def, delta.Def), Add(s.Spa, delta.Spa),
            Add(s.Spd, delta.Spd), Add(s.Spe, delta.Spe), Add(s.Accuracy, delta.Accuracy), Add(s.Evasion, delta.Evasion))
        };
        CheckHeld(unit);
    }

    private void ApplyUpgradeHit(PokemonEntity source, PokemonEntity target, MoveTimeline cast)
    {
        var id = cast.Move.Id;
        switch (id)
        {
            case "maxflare": ApplyField(source, "sunnyday"); break;
            case "maxgeyser": ApplyField(source, "raindance"); break;
            case "maxhailstorm": ApplyField(source, "snowscape"); break;
            case "maxrockfall": ApplyField(source, "sandstorm"); break;
            case "maxlightning": ApplyField(source, "electricterrain"); break;
            case "maxovergrowth": ApplyField(source, "grassyterrain"); break;
            case "maxmindstorm" or "genesissupernova": ApplyField(source, "psychicterrain"); break;
            case "maxstarfall": ApplyField(source, "mistyterrain"); break;
            case "maxairstream": Shift(source, new(Spe: 1)); break;
            case "maxknuckle": Shift(source, new(Atk: 1)); break;
            case "maxooze": Shift(source, new(Spa: 1)); break;
            case "maxquake": Shift(source, new(Spd: 1)); break;
            case "maxsteelspike": Shift(source, new(Def: 1)); break;
            case "maxstrike": Shift(target, new(Spe: -1)); break;
            case "maxdarkness": Shift(target, new(Spd: -1)); break;
            case "maxflutterby": Shift(target, new(Spa: -1)); break;
            case "maxphantasm": Shift(target, new(Def: -1)); break;
            case "maxwyrmwind": Shift(target, new(Atk: -1)); break;
            case "clangoroussoulblaze" when !cast.SelfBoosted:
                Shift(source, new(1, 1, 1, 1, 1)); cast.SelfBoosted = true; break;
            case "splinteredstormshards": Terrain = Terrain.None; break;
            case "gmaxwildfire" or "gmaxcannonade" or "gmaxvinelash" or "gmaxvolcalith":
                var side = Side(target.Team);
                side.ResidualType = _data.Moves[id].Base.Type;
                side.ResidualStart = ActiveTicks;
                break;
            case "gmaxchistrike": source.DireHitActive = true; break;
            case "gmaxfinale": source.Heal(source.MaxHp / 6); break;
            case "gmaxfoamburst": Shift(target, new(Spe: -2)); break;
            case "gmaxtartness": Shift(target, new(Evasion: -1)); break;
            case "gmaxresonance": Side(source.Team).Start("auroraveil", FieldDuration, ActiveTicks); break;
            case "gmaxstonesurge": ApplyField(source, "stealthrock"); break;
            case "gmaxsweetness":
                if (Teams.Count == 0) Cure(source);
                else foreach (var lane in Teams[source.Team].ActiveSlots) foreach (var ally in Teams[lane].Members) Cure(ally);
                break;
            case "gmaxvoltcrash": Inflict(target, MajorStatus.Paralysis, Terrain, Weather); break;
            case "gmaxmalodor": Inflict(target, MajorStatus.Poison, Terrain, Weather); break;
            case "gmaxstunshock": Inflict(target, NextRandom(2) == 0 ? MajorStatus.Paralysis : MajorStatus.Poison, Terrain, Weather); break;
            case "gmaxbefuddle": Inflict(target, NextRandom(3) switch { 0 => MajorStatus.Paralysis, 1 => MajorStatus.Poison, _ => MajorStatus.Sleep }, Terrain, Weather); break;
            case "gmaxsmite" or "gmaxgoldrush" when target.Build.Ability != "owntempo": target.Conditions.Confusion = 360; break;
            case "gmaxcentiferno" or "gmaxsandblast": target.BoundTicks = 480; target.Conditions.BindAge = 0; break;
            case "gmaxsteelsurge" when Teams.Count != 0: Teams[target.Team].Hazards.Add(id); break;
            case "gmaxterror": target.Conditions.Trapped = true; break;
            case "gmaxdepletion" when target.Conditions.LastSlot >= 0:
                target.Skills.DelaySlot(target.Conditions.LastSlot); break;
            case "gmaxmeltdown": target.Conditions.Torment = 18 * TickRate; break;
            case "gmaxsnooze" when target.Build.Status == MajorStatus.None && NextRandom(2) == 0:
                target.Conditions.Drowsy = 6 * TickRate; break;
            case "gmaxcuddle" when source.Build.Gender != "" && target.Build.Gender != "" &&
                source.Build.Gender != target.Build.Gender && target.Build.Ability != "oblivious":
                target.Conditions.Infatuated = true; break;
            case "gmaxreplenish" when source.ConsumedBerry != null && source.Build.Item == "" && NextRandom(2) == 0:
                source.Build = source.Build with { Item = source.ConsumedBerry }; source.ConsumedBerry = null;
                CheckHeld(source); break;
            case "gmaxgravitas": SetGravity(FieldDuration); break;
            case "gmaxwindrage":
                Side(target.Team).ClearScreens(); Terrain = Terrain.None;
                foreach (var team in Teams) team.Hazards.Clear();
                break;
        }
    }
}
