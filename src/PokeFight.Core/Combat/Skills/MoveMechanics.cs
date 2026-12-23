using PokeFight.Core.Combat.Skills;
using PokeFight.Core.Data;
using PokeFight.Core.Formulas;

namespace PokeFight.Core.Combat;

public readonly record struct HitDetail(bool Critical, double Effectiveness, string Type, int Strike, int Count);

public sealed partial class BattleWorld
{
    internal void GuardContact(HitEvent hit, string shield)
    {
        int slot = hit.Request.Source;
        var attacker = _units[slot];
        if (!hit.Move.Base.Flags.Contains("contact") || attacker.Build.Ability == "longreach" ||
            attacker.Build.Item == "protectivepads" ||
            attacker.Build.Item == "punchingglove" && hit.Move.Base.Flags.Contains("punch")) return;
        switch (shield)
        {
            case "spikyshield": Residual(slot, shield, attacker.MaxHp / 8); break;
            case "kingsshield": Shift(attacker, new(Atk: -1)); break;
            case "obstruct": Shift(attacker, new(Def: -2)); break;
            case "silktrap": Shift(attacker, new(Spe: -1)); break;
            case "burningbulwark": TryInflict(slot, MajorStatus.Burn); break;
            case "banefulbunker": TryInflict(slot, MajorStatus.Poison); break;
        }
    }

    private int Hits(PokemonEntity source, string id) => id switch
    {
        "doublekick" or "dualchop" or "doublehit" or "dualwingbeat" or "twineedle" or "geargrind" or
        "bonemerang" or "twinbeam" or "doubleironbash" or "dragondarts" or "tachyoncutter" => 2,
        "surgingstrikes" or "tripleaxel" or "tripledive" or "triplekick" => 3,
        "populationbomb" => 10,
        "beatup" => _teams.Length == 0 ? 1 : _teams[_units.IndexOf(source)].Alive,
        "armthrust" or "barrage" or "bonerush" or "bulletseed" or "cometpunch" or "doubleslap" or
        "furyattack" or "furyswipes" or "iciclespear" or "pinmissile" or "rockblast" or "scaleshot" or
        "spikecannon" or "tailslap" or "watershuriken" => source.Build.Ability == "skilllink" ? 5 :
            source.Build.Item == "loadeddice" ? 4 + NextRandom(2) : NextRandom(20) switch { < 7 => 2, < 14 => 3, < 17 => 4, _ => 5 },
        _ => 1
    };

    private bool Removable(PokemonEntity unit) => unit.Build.Item != "" && unit.Build.Ability != "stickyhold" &&
        (!_data.Items.TryGetValue(unit.Build.Item, out var item) || item.MegaStone == null && item.ZMove == null && item.ZType == null);

    private int? VariablePower(PokemonEntity a, PokemonEntity b, CompiledMoveDef move, int strike)
    {
        var source = a.Build;
        var target = b.Build;
        int power = move.Base.BasePower;
        return move.Id switch
        {
            "lowkick" or "grassknot" => target.Species.WeightKg switch
                { < 10 => 20, < 25 => 40, < 50 => 60, < 100 => 80, < 200 => 100, _ => 120 },
            "heavyslam" or "heatcrash" => (source.Species.WeightKg / Math.Max(.1, target.Species.WeightKg)) switch
                { >= 5 => 120, >= 4 => 100, >= 3 => 80, >= 2 => 60, _ => 40 },
            "electroball" => (a.EffectiveSpeed / Math.Max(1, b.EffectiveSpeed)) switch
                { >= 4 => 150, 3 => 120, 2 => 80, 1 => 60, _ => 40 },
            "gyroball" => Math.Min(150, 1 + 25 * b.EffectiveSpeed / Math.Max(1, a.EffectiveSpeed)),
            "crushgrip" or "wringout" => Math.Max(1, 120 * b.Hp / b.MaxHp),
            "hardpress" => Math.Max(1, 100 * b.Hp / b.MaxHp),
            "waterspout" or "eruption" or "dragonenergy" => Math.Max(1, 150 * a.Hp / a.MaxHp),
            "flail" or "reversal" => (48 * a.Hp / a.MaxHp) switch
                { <= 1 => 200, <= 4 => 150, <= 9 => 100, <= 16 => 80, <= 32 => 40, _ => 20 },
            "magnitude" => NextRandom(20) switch { 0 => 10, < 3 => 30, < 7 => 50, < 13 => 70, < 17 => 90, < 19 => 110, _ => 150 },
            "tripleaxel" or "triplekick" => power * (strike + 1),
            "knockoff" when Removable(b) => power * 3 / 2,
            "hex" or "infernalparade" when target.Status != MajorStatus.None => power * 2,
            "facade" when source.Status is MajorStatus.Burn or MajorStatus.Paralysis or MajorStatus.Poison or MajorStatus.Toxic => power * 2,
            "acrobatics" when source.Item == "" => power * 2,
            "brine" when b.Hp * 2 <= b.MaxHp => power * 2,
            "venoshock" when target.Status is MajorStatus.Poison or MajorStatus.Toxic => power * 2,
            "fling" => Removable(a) ? source.Item == "ironball" ? 130 : 30 : 0,
            "naturalgift" => _data.Items.TryGetValue(source.Item, out var item) && item.IsBerry ? 80 : 0,
            "beatup" => 5 + source.Species.BaseStats.Atk / 10,
            "return" or "pikapapow" or "veeveevolley" => Math.Max(1, source.Friendship * 10 / 25),
            "frustration" => Math.Max(1, (255 - source.Friendship) * 10 / 25),
            "present" => NextRandom(4) switch { 0 => 120, 1 => 80, _ => 40 },
            "punishment" => Math.Min(200, 60 + 20 * PositiveStages(target.Stages)),
            "storedpower" or "powertrip" => 20 + 20 * PositiveStages(source.Stages),
            "spitup" => a.Conditions.Stockpile * 100,
            "trumpcard" => 40,
            // Use a non-zero probe for immunities before fixed-damage resolution.
            _ when power == 0 => 1,
            _ => null
        };
    }

    private static int PositiveStages(StatStages s) => Math.Max(0,s.Atk) + Math.Max(0,s.Def) + Math.Max(0,s.Spa) +
        Math.Max(0,s.Spd) + Math.Max(0,s.Spe) + Math.Max(0,s.Accuracy) + Math.Max(0,s.Evasion);

    private int? FixedDamage(PokemonEntity a, PokemonEntity b, string id, MoveTimeline? cast) => id switch
    {
        "counter" or "mirrorcoat" or "bide" => cast?.LastAttacker == b ? cast.StoredDamage * 2 : 0,
        "metalburst" or "comeuppance" => cast?.LastAttacker == b ? cast.StoredDamage * 3 / 2 : 0,
        "guardianofalola" => Math.Max(1, b.Hp * 3 / 4),
        "naturesmadness" or "ruination" or "superfang" => Math.Max(1, b.Hp / 2),
        "seismictoss" or "nightshade" => a.Build.Level,
        "dragonrage" => 40, "sonicboom" => 20,
        "psywave" => a.Build.Level * (50 + NextRandom(101)) / 100,
        "endeavor" => Math.Max(0, b.Hp - a.Hp),
        "finalgambit" => a.Hp,
        "fissure" or "guillotine" or "horndrill" or "sheercold" =>
            b.IsDynamaxed || b.Build.Ability == "sturdy" || b.Build.Level > a.Build.Level ||
            id == "sheercold" && b.Build.HasType("Ice") ? 0 : b.Hp,
        _ => null
    };

    private void Recover(PokemonEntity unit, string id, int amount)
    {
        int before = unit.Hp;
        unit.Heal(Math.Max(1, amount));
        if (unit.Hp > before) _events.Add(new(_units.IndexOf(unit), id, "heal", new(unit.Position.X, unit.Position.Z), Damage: unit.Hp - before));
    }

    private void RestoreHealth(PokemonEntity unit, string id, double fraction)
    {
        if (id is "synthesis" or "moonlight" or "morningsun")
            fraction = Weather switch { Weather.Sun or Weather.HarshSun => 2d/3, Weather.Clear => .5, _ => .25 };
        if (id == "shoreup" && Weather == Weather.Sandstorm) fraction = 2d/3;
        foreach (var ally in _units)
        {
            if (ally.Team != unit.Team || ally.Hp == 0 || ally != unit && id is not ("lifedew" or "junglehealing" or "lunarblessing")) continue;
            if (id is "junglehealing" or "lunarblessing") Cure(ally);
            Recover(ally, id, (int)(ally.MaxHp * fraction));
        }
    }

    private void AfterStrike(PokemonEntity a, PokemonEntity b, string id, int dealt)
    {
        if (dealt <= 0) return;
        switch (id)
        {
            case "absorb" or "bitterblade" or "bouncybubble" or "drainpunch" or "dreameater" or "gigadrain" or
                "hornleech" or "leechlife" or "matchagotcha" or "megadrain" or "paraboliccharge":
                Recover(a, id, dealt / 2); break;
            case "drainingkiss" or "oblivionwing": Recover(a, id, dealt * 3 / 4); break;
            case "knockoff" when Removable(b): b.Build = b.Build with { Item = "" }; b.ChoiceSlot = null; break;
            case "fling" or "naturalgift": a.Build = a.Build with { Item = "" }; a.ChoiceSlot = null; break;
            case "finalgambit": a.TakeDamage(a.Hp); break;
            case "icespinner" or "steelroller": Terrain = Terrain.None; break;
            case "spitup": a.Conditions.Stockpile = 0; break;
        }
        int divisor = id switch
        {
            "headsmash" or "lightofruin" => 2,
            "bravebird" or "doubleedge" or "flareblitz" or "volttackle" or "wavecrash" or "woodhammer" => 3,
            "headcharge" or "submission" or "takedown" or "wildcharge" => 4,
            _ => 0
        };
        if (divisor > 0 && a.Build.Ability != "rockhead") Residual(_units.IndexOf(a), "recoil", dealt / divisor);
    }

    private bool SupportMove(PokemonEntity unit, MoveTimeline cast)
    {
        string id = cast.Move.Id;
        switch (id)
        {
            case "snatch": unit.Conditions.Snatch = 120; break;
            case "magiccoat": unit.Conditions.MagicCoat = 90; break;
            case "imprison": unit.Conditions.Imprison = 360; break;
            case "metronome" or "naturepower" or "assist" or "copycat" or "mirrormove" or "mimic" or "sketch" or "mefirst":
                CallAttack(unit, cast); break;
            case "acupressure":
                Shift(unit, NextRandom(7) switch
                {
                    0 => new(Atk: 2), 1 => new(Def: 2), 2 => new(Spa: 2), 3 => new(Spd: 2),
                    4 => new(Spe: 2), 5 => new(Accuracy: 2), _ => new(Evasion: 2)
                });
                break;
            case "powertrick" or "powershift":
                var stages = unit.Build.Stages;
                unit.Build = unit.Build with { Stages = stages with { Atk = stages.Def, Def = stages.Atk } };
                break;
            case "destinybond": unit.Conditions.DestinyTicks = 90; break;
            case "grudge": unit.Conditions.GrudgeTicks = 120; break;
            case "magnetrise": unit.Conditions.MagnetTicks = 300; break;
            case "charge": unit.Conditions.Charged = true; Shift(unit, new(Spd: 1)); break;
            case "growth" when Weather is Weather.Sun or Weather.HarshSun: Shift(unit, new(Atk: 2, Spa: 2)); break;
            case "conversion" when unit.Build.TeraType == null:
                unit.Build = unit.Build with { ChangedType = unit.Skills.Moves[0].Base.Type };
                break;
            case "camouflage" when unit.Build.TeraType == null:
                unit.Build = unit.Build with { ChangedType = Terrain switch
                {
                    Terrain.Grassy => "Grass", Terrain.Psychic => "Psychic",
                    Terrain.Electric => "Electric", Terrain.Misty => "Fairy", _ => "Normal"
                } };
                break;
            case "recycle" when unit.Build.Item == "" && unit.ConsumedBerry is { } berry:
                unit.Build = unit.Build with { Item = berry };
                unit.ConsumedBerry = null;
                CheckHeld(unit);
                break;
            case "stuffcheeks" or "teatime":
                foreach (var eater in _units)
                {
                    if (eater.Hp == 0 || id == "stuffcheeks" && eater != unit ||
                        !_data.Items.TryGetValue(eater.Build.Item, out var snack) || !snack.IsBerry) continue;
                    Consume(eater, snack.Id == "sitrusberry" ? eater.MaxHp / 4 : 0);
                    if (id == "stuffcheeks") Shift(unit, new(Def: 2));
                }
                break;
            case "filletaway" or "clangoroussoul":
                int cost = unit.MaxHp / (id == "filletaway" ? 2 : 3);
                if (unit.Hp <= cost) break;
                unit.TakeDamage(cost);
                Shift(unit, id == "filletaway" ? new(Atk: 2, Spa: 2, Spe: 2) : new(1, 1, 1, 1, 1));
                break;
            case "noretreat":
                if (!unit.Conditions.Trapped) { unit.Conditions.Trapped = true; Shift(unit, new(1, 1, 1, 1, 1)); }
                break;
            case "courtchange" when _teams.Length > 0:
                var left = _teams[0].Hazards;
                var right = _teams[1].Hazards;
                for (int i = 0; i < _teams.Length; i++) _teams[i].Hazards = i % 2 == 0 ? right : left;
                break;
            case "allyswitch":
                var partner = _units.FirstOrDefault(t => t != unit && t.Team == unit.Team && t.Hp > 0 && !t.Skills.HighAir && !t.Skills.Vanished);
                if (partner == null) break;
                var old = unit.Position;
                unit.Place(_arena, new(partner.Position.X, partner.Position.Z));
                partner.Place(_arena, new(old.X, old.Z));
                break;
            case "aromaticmist" or "dragoncheer" or "afteryou" or "spotlight" or "instruct":
                var ally = _units.FirstOrDefault(t => t != unit && t.Team == unit.Team && t.Hp > 0);
                if (ally == null) break;
                cast.LockedTarget = ally;
                if (id == "aromaticmist") Shift(ally, new(Spd: 1));
                if (id == "dragoncheer") ally.DireHitActive = true;
                if (id == "spotlight") { ally.Skills.FollowMeTicks = 120; ally.Skills.Powder = false; }
                if (id == "afteryou") ally.HelpingTicks = 180;
                if (id == "instruct" && ally.Conditions.LastSlot >= 0 && ally.Skills.Cast == null)
                    ally.Skills.RefreshSlot(ally.Conditions.LastSlot);
                break;
            case "rototiller" or "flowershield" or "gearup" or "magneticflux":
                foreach (var recipient in _units.Where(t => t.Hp > 0))
                {
                    if (id is "rototiller" or "flowershield")
                    {
                        if (recipient.Build.HasType("Grass") && (id != "rototiller" || !recipient.IsAirborne))
                            Shift(recipient, id == "rototiller" ? new(Atk: 1, Spa: 1) : new(Def: 1));
                    }
                    else if (recipient.Team == unit.Team && recipient.Build.Ability is "plus" or "minus")
                        Shift(recipient, id == "gearup" ? new(Atk: 1, Spa: 1) : new(Def: 1, Spd: 1));
                }
                break;
            case "wish": unit.Conditions.WishTicks = 120; break;
            case "aquaring": unit.Conditions.AquaRing = true; break;
            case "ingrain": unit.Conditions.Ingrain = true; break;
            case "healingwish" or "lunardance":
                if (_teams.Length > 0 && _teams[_units.IndexOf(unit)].FirstReserve > 0)
                {
                    Side(unit.Team).HealReplacement = true;
                    unit.TakeDamage(unit.Hp);
                }
                break;
            case "perishsong":
                foreach (var u in _units)
                    if (u.Build.Ability != "soundproof" && u.Conditions.PerishTicks == 0) u.Conditions.PerishTicks = 9 * TickRate;
                break;
            case "tidyup":
                foreach (var team in _teams) team.Hazards.Clear();
                foreach (var u in _units) u.SubstituteHp = 0;
                Shift(unit, new(Atk: 1, Spe: 1));
                break;
            case "takeheart": Cure(unit); Shift(unit, new(Spa: 1, Spd: 1)); break;
            case "stockpile":
                if (unit.Conditions.Stockpile < 3) { unit.Conditions.Stockpile++; Shift(unit, new(Def:1, Spd:1)); }
                break;
            case "swallow":
                int n = unit.Conditions.Stockpile;
                if (n > 0) { Recover(unit, id, unit.MaxHp >> (3-n)); unit.Conditions.Stockpile = 0; }
                break;
            case "healbell" or "aromatherapy":
                if (_teams.Length == 0)
                {
                    foreach (var member in _units.Where(u => u.Team == unit.Team)) Cure(member);
                }
                else
                    for (int i = 0; i < _teams.Length; i++)
                        if ((i & 1) == unit.Team) foreach (var member in _teams[i].Members) Cure(member);
                break;
            case "focusenergy" or "laserfocus": unit.DireHitActive = true; break;
            case "refresh": Cure(unit); break;
            case "teleport": Pivot(_units.IndexOf(unit), id); break;
            case "revivalblessing":
                if (_teams.Length > 0) _teams[_units.IndexOf(unit)].Members.FirstOrDefault(u => u.Hp == 0)?.ReviveFromBench(false);
                break;
            case "shedtail":
                if (unit.Hp > unit.MaxHp/2) { unit.TakeDamage(unit.MaxHp/2); unit.SubstituteHp = unit.MaxHp/4; Pivot(_units.IndexOf(unit), "batonpass"); }
                break;
            case "healpulse" or "floralhealing" or "coaching" or "decorate":
                var allyTarget = _units.FirstOrDefault(u => u != unit && u.Team == unit.Team && u.Hp > 0);
                if (allyTarget == null) break;
                cast.LockedTarget = allyTarget;
                if (id == "coaching") Shift(allyTarget, new(Atk:1, Def:1));
                else if (id == "decorate") Shift(allyTarget, new(Atk:2, Spa:2));
                else Recover(allyTarget, id, allyTarget.MaxHp / 2);
                break;
            default: return false;
        }
        return true;
    }
}
