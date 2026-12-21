using PokeFight.Core.Combat.Switching;
using PokeFight.Core.Formulas;
using static PokeFight.Core.Combat.TrainerItem;

namespace PokeFight.Core.Combat;

public enum TrainerItem
{
    None, FullRestore, FullHeal, Revive, MaxPotion, HyperPotion, SuperPotion, MaxRevive,
    XAttack, XSpAtk, XDefense, XSpDef, XSpeed, XAccuracy, DireHit,
    ParalyzeHeal, BurnHeal, IceHeal, Antidote, Awakening
}

public static class TrainerItems
{
    // Channel and shared cooldown, in 60 Hz simulation ticks (00-trainer-items.md).
    public static (int Channel, int Cooldown) Timing(this TrainerItem item) => item switch
    {
        FullRestore => (72, 900),
        MaxPotion => (66, 840),
        HyperPotion => (54, 720),
        SuperPotion => (42, 600),
        FullHeal => (36, 600),
        Revive => (90, 1080),
        MaxRevive => (108, 1200),
        ParalyzeHeal or BurnHeal or IceHeal or Antidote or Awakening => (30, 480),
        XAttack or XSpAtk or XDefense or XSpDef or XSpeed or XAccuracy or DireHit => (48, 720),
        _ => (0, 0)
    };
    public static bool Revives(this TrainerItem item) => item is Revive or MaxRevive;
    internal static StatStages Boost(this TrainerItem item, StatStages s) => item switch
    {
        XAttack => s with { Atk = Math.Min(6, s.Atk + 2) },
        XSpAtk => s with { Spa = Math.Min(6, s.Spa + 2) },
        XDefense => s with { Def = Math.Min(6, s.Def + 2) },
        XSpDef => s with { Spd = Math.Min(6, s.Spd + 2) },
        XSpeed => s with { Spe = Math.Min(6, s.Spe + 2) },
        XAccuracy => s with { Accuracy = Math.Min(6, s.Accuracy + 2) },
        _ => s
    };
    internal static bool CanApply(this TrainerItem item, PokemonEntity u)
    {
        if (item.Revives()) return u.Hp == 0;
        if (u.Hp == 0) return false;
        bool heal = u.Hp < u.MaxHp && u.Conditions.HealBlock == 0;
        var status = u.Build.Status;
        bool cure = status != MajorStatus.None || u.Conditions.Confusion > 0;
        return item switch
        {
            FullRestore => heal || cure,
            SuperPotion or HyperPotion or MaxPotion => heal,
            FullHeal => cure,
            ParalyzeHeal => status == MajorStatus.Paralysis,
            BurnHeal => status == MajorStatus.Burn,
            IceHeal => status == MajorStatus.Freeze,
            Antidote => status is MajorStatus.Poison or MajorStatus.Toxic,
            Awakening => status == MajorStatus.Sleep,
            DireHit => !u.DireHitActive,
            _ => item.Boost(u.Build.Stages) != u.Build.Stages
        };
    }
}

public sealed class TrainerBag
{
    public const int Capacity = 3;
    private readonly TrainerItem[] _slots = new TrainerItem[Capacity];
    public IReadOnlyList<TrainerItem> Slots { get; }
    public int Cooldown { get; internal set; }
    public int Remaining { get; internal set; }
    public int ActiveSlot { get; internal set; } = -1;
    public int User { get; internal set; }
    public int Target { get; internal set; }
    public TrainerItem ActiveItem => ActiveSlot < 0 ? None : _slots[ActiveSlot];
    internal TrainerBag() => Slots = Array.AsReadOnly(_slots);
    internal bool Pack(TrainerItem[] items)
    {
        if (items is null || items.Length > Capacity || items.Any(i => !Enum.IsDefined(i))) return false;
        Array.Clear(_slots);
        items.CopyTo(_slots, 0);
        return true;
    }
    internal void Cancel()
    {
        ActiveSlot = -1;
        Remaining = Target = 0;
    }
    internal void Consume()
    {
        Cooldown = ActiveItem.Timing().Cooldown;
        _slots[ActiveSlot] = None;
        Cancel();
    }
}

public sealed partial class BattleWorld
{
    public bool TrainerItemsEnabled { get; }
    public bool ConfigureBag(int side, params TrainerItem[] items) => TrainerItemsEnabled && Phase == BattlePhase.TeamPreview &&
        (uint)side < _teams.Length && !_teams[side].Confirmed && _teams[side].Bag.Pack(items);

    public bool CanUseItem(int side, int slot, int target = 0)
    {
        if (!TrainerItemsEnabled || Phase != BattlePhase.Active || (uint)side >= _teams.Length || (uint)slot >= TrainerBag.Capacity) return false;
        var team = _teams[side];
        var bag = team.Bag;
        var u = _units[side];
        if (team.Phase != SwitchPhase.Ready || bag.Remaining > 0 || bag.Cooldown > 0 || u.Hp == 0 ||
            u.IsDodging || u.Skills.Cast != null || u.Skills.PivotTicks > 0 || (uint)target >= team.Members.Count) return false;
        var item = bag.Slots[slot];
        return item.Revives() == (target > 0) && item.CanApply(team.Members[target]);
    }

    private FrameInput TrainerInput(int side, FrameInput input)
    {
        var bag = _teams[side].Bag;
        if (bag.Cooldown > 0 && side == Trainer(side)) bag.Cooldown--;
        if (bag.Remaining > 0 && bag.User != side) return input;
        if (input.Dodge)
        {
            bag.Cancel();
            return input;
        }
        if (input.ItemSlot is int slot && CanUseItem(side, slot, input.ItemTarget))
        {
            bag.User = side;
            bag.ActiveSlot = slot;
            bag.Target = input.ItemTarget;
            bag.Remaining = bag.ActiveItem.Timing().Channel;
        }
        if (bag.Remaining == 0) return input;
        int x = Math.Clamp(input.X, -1000, 1000), z = Math.Clamp(input.Z, -1000, 1000);
        int length = Math.Max(1000, (int)Math.Ceiling(Math.Sqrt(x * x + z * z)));
        return new(X: x * 400 / length, Z: z * 400 / length);
    }

    // Resolve after all hits and residuals so a knockout on the last frame interrupts the throw.
    private void FinishTrainerItems()
    {
        for (int side = 0; side < _teams.Length; side++)
        {
            var team = _teams[side];
            var bag = team.Bag;
            if (bag.Remaining == 0 || bag.User != side) continue;
            if (_units[side].Hp == 0) { bag.Cancel(); continue; }
            if (--bag.Remaining > 0) continue;
            var item = bag.ActiveItem;
            var u = team.Members[bag.Target];
            if (!item.CanApply(u)) { bag.Cancel(); continue; }
            var hp = u.Hp;
            switch (item)
            {
                case Revive or MaxRevive:
                    u.ReviveFromBench(item == MaxRevive);
                    break;
                case SuperPotion or HyperPotion:
                    u.Heal(Math.Max(1, (item == SuperPotion ? 60 : 120) * _durabilityPercent / 100));
                    break;
                case MaxPotion: u.Heal(u.MaxHp); break;
                case FullRestore:
                    u.Heal(u.MaxHp);
                    goto case FullHeal;
                case FullHeal:
                    u.Conditions.Confusion = 0;
                    Cure(u);
                    break;
                case ParalyzeHeal or BurnHeal or IceHeal or Antidote or Awakening: Cure(u); break;
                case DireHit: u.DireHitActive = true; break;
                default: u.Build = u.Build with { Stages = item.Boost(u.Build.Stages) }; break;
            }
            var p = _units[side].Position;
            _events.Add(new(side, item.ToString(), "trainer", new(p.X, p.Z), bag.Target, u.Hp - hp));
            bag.Consume();
        }
    }
}
