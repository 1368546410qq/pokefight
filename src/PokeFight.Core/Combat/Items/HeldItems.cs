using System.Text.Json;
using PokeFight.Core.Combat.Skills;
using PokeFight.Core.Formulas;

namespace PokeFight.Core.Combat;

// After guard, counters and absorption. Before pivoting, while the attacker still owns the slot.
internal sealed class HeldItemHook : IBattleEventHook
{
    public int Priority => 75;
    public void OnTick(BattleWorld world) => world.TickHeldItems();
    public void OnAfterHit(BattleWorld world, HitEvent hit) => world.AfterItemHit(hit);
}

public sealed partial class BattleWorld
{
    public bool ConfigureHeldItem(int side, int candidate, string id)
    {
        if (Phase != BattlePhase.TeamPreview || (uint)side >= _teams.Length || _teams[side].Confirmed ||
            (uint)candidate >= _teams[side].Roster.Count || id == null || id != "" && !_data.Items.ContainsKey(id)) return false;
        var u = _teams[side].Roster[candidate];
        u.Build = u.Build with { Item = id };
        return true;
    }

    private static string? ResistType(string item) => item switch
    {
        "occaberry" => "Fire",
        "passhoberry" => "Water",
        "wacanberry" => "Electric",
        "rindoberry" => "Grass",
        "yacheberry" => "Ice",
        "chopleberry" => "Fighting",
        "kebiaberry" => "Poison",
        "shucaberry" => "Ground",
        "cobaberry" => "Flying",
        "payapaberry" => "Psychic",
        "tangaberry" => "Bug",
        "chartiberry" => "Rock",
        "kasibberry" => "Ghost",
        "habanberry" => "Dragon",
        "colburberry" => "Dark",
        "babiriberry" => "Steel",
        "roseliberry" => "Fairy",
        "chilanberry" => "Normal",
        _ => null
    };

    private void ItemEvent(PokemonEntity u, string id, int healed = 0) =>
        _events.Add(new(_units.IndexOf(u), id, "held", new(u.Position.X, u.Position.Z), Damage: healed));

    private void Consume(PokemonEntity u, int heal = 0)
    {
        string id = u.Build.Item;
        if (_data.Items.TryGetValue(id, out var item) && item.IsBerry) u.ConsumedBerry = id;
        u.Build = u.Build with { Item = "" };
        int hp = u.Hp;
        if (heal > 0) u.Heal(heal);
        ItemEvent(u, id, u.Hp - hp);
    }

    private bool SuppressItem(PokemonEntity u) => _magicRoomUntil > ActiveTicks || u.Conditions.Embargo > 0;

    private void CheckHeld(PokemonEntity u)
    {
        if (u.Hp <= 0 || SuppressItem(u)) return;
        var b = u.Build;
        switch (b.Item)
        {
            case "sitrusberry" when u.Hp * 2 <= u.MaxHp && u.Conditions.HealBlock == 0:
                Consume(u, Math.Max(1, u.MaxHp / 4)); break;
            case "oranberry" when u.Hp * 2 <= u.MaxHp && u.Conditions.HealBlock == 0:
                Consume(u, Math.Max(1, 10 * _durabilityPercent / 100)); break;
            case "lumberry" when b.Status != MajorStatus.None || u.Conditions.Confusion > 0:
            case "persimberry" when u.Conditions.Confusion > 0:
                u.Conditions.Confusion = 0;
                if (b.Item == "lumberry") Cure(u);
                Consume(u); break;
            case "cheriberry" when b.Paralyzed:
            case "chestoberry" when b.Status == MajorStatus.Sleep:
            case "pechaberry" when b.Status is MajorStatus.Poison or MajorStatus.Toxic:
            case "rawstberry" when b.Burned:
            case "aspearberry" when b.Status == MajorStatus.Freeze:
                Cure(u); Consume(u); break;
            case "whiteherb":
                var s = b.Stages;
                var clean = new StatStages(Math.Max(0, s.Atk), Math.Max(0, s.Def), Math.Max(0, s.Spa),
                    Math.Max(0, s.Spd), Math.Max(0, s.Spe), Math.Max(0, s.Accuracy), Math.Max(0, s.Evasion));
                if (clean == s) break;
                u.Build = b with { Stages = clean };
                Consume(u); break;
        }
    }

    internal void TickHeldItems()
    {
        foreach (var u in _units)
        {
            if (SuppressItem(u)) continue;
            CheckHeld(u);
            if (u.Build.Item != "leftovers" || ++u.HeldTicks % 150 != 0) continue;
            int hp = u.Hp;
            u.Heal(Math.Max(1, u.MaxHp / 16));
            if (u.Hp > hp) ItemEvent(u, "leftovers", u.Hp - hp);
        }
    }

    // Only real, positive damage that reaches the holder can consume either defense.
    private void BeforeItemDamage(PokemonEntity u, HitEvent hit)
    {
        if (SuppressItem(u) || hit.Damage == 0) return;
        var type = hit.Move.Base.Type;
        var item = u.Build.Item;
        if (ResistType(item) == type && (type == "Normal" || _formula.Effectiveness(hit.Move.Base, u.Build, hit.Context.Weather) > 1))
        {
            hit.Damage = Math.Max(1, hit.Damage / 2);
            Consume(u);
        }
        if (item == "focussash" && u.Hp == u.MaxHp && hit.Damage >= u.Hp)
        {
            hit.Damage = u.Hp - 1;
            u.SashTicks = 15;
            Consume(u);
        }
    }

    private void ApplyBoosts(PokemonEntity u, JsonElement boosts)
    {
        var s = u.Build.Stages;
        int Adjust(string key, int value) => boosts.TryGetProperty(key, out var change)
            ? Math.Clamp(value + change.GetInt32(), -6, 6) : value;
        u.Build = u.Build with
        {
            Stages = new(Adjust("atk", s.Atk), Adjust("def", s.Def), Adjust("spa", s.Spa),
            Adjust("spd", s.Spd), Adjust("spe", s.Spe), Adjust("accuracy", s.Accuracy), Adjust("evasion", s.Evasion))
        };
        CheckHeld(u);
    }

    internal void AfterItemHit(HitEvent hit)
    {
        var target = _units[hit.Request.Target];
        if (target.Hp > 0 && !SuppressItem(target) && target.Build.Item == "weaknesspolicy" &&
            _formula.Effectiveness(hit.Move.Base, target.Build, hit.Context.Weather) > 1)
        {
            var s = target.Build.Stages;
            target.Build = target.Build with { Stages = s with { Atk = Math.Min(6, s.Atk + 2), Spa = Math.Min(6, s.Spa + 2) } };
            Consume(target);
        }
        CheckHeld(target);
        if (hit.Move.Base.Effects.TryGetProperty("self", out var self) && self.ValueKind == JsonValueKind.Object &&
            self.TryGetProperty("boosts", out var boosts) && hit.Request.Cast?.SelfBoosted != true)
        {
            ApplyBoosts(_units[hit.Request.Source], boosts);
            if (hit.Request.Cast is { } cast) cast.SelfBoosted = true;
        }
        LifeOrb(hit);
    }

    private void LifeOrb(HitEvent hit)
    {
        var source = _units[hit.Request.Source];
        if (SuppressItem(source) || source.Build.Item != "lifeorb" || hit.Request.Cast?.OrbPaid == true || hit.Damage <= 0) return;
        if (source.Build.Ability == "sheerforce" && hit.Move.Base.Effects.TryGetProperty("secondaries", out var effects) &&
            effects.ValueKind == JsonValueKind.Array && effects.GetArrayLength() > 0) return;
        if (hit.Request.Cast is { } cast) cast.OrbPaid = true;
        Residual(hit.Request.Source, "lifeorb", source.MaxHp / 10);
    }
}
