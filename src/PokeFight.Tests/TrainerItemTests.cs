using PokeFight.Core.Combat;
using PokeFight.Core.Combat.Switching;
using PokeFight.Core.Formulas;
using Xunit;
using static PokeFight.Tests.SkillFixture;
using static PokeFight.Core.Combat.TrainerItem;

namespace PokeFight.Tests;

public class TrainerItemTests
{
    private static readonly HitRequest Knockout = new(1, 0, "tackle", new(100, false, PowerOverride: 4000));
    private static BattleWorld Preview(bool enabled = true)
    {
        var w = new BattleWorld(Data, trainerItemsEnabled: enabled);
        var roster = Enumerable.Range(0, 6).Select(_ => new TeamMember(Build(), "tackle")).ToArray();
        w.BeginPreview(roster, roster, 3);
        return w;
    }
    private static void Start(BattleWorld w)
    {
        Assert.True(w.ConfirmTeam(0, [0, 1, 2]));
        Assert.True(w.ConfirmTeam(1, [0, 1, 2]));
    }
    private static BattleWorld Fight(params TrainerItem[] items)
    {
        var w = Preview();
        Assert.True(w.ConfigureBag(0, items));
        Start(w);
        return w;
    }

    [Fact]
    public void BagRejectsOversizeUnknownAndMidBattleChangesWithoutReplacingLoadout()
    {
        var w = Preview();
        TrainerItem[] choices = [FullRestore, FullRestore, Revive];
        Assert.True(w.ConfigureBag(0, choices));
        choices[0] = FullHeal;
        Assert.False(w.ConfigureBag(0, FullHeal, FullHeal, Revive, FullRestore));
        Assert.False(w.ConfigureBag(0, (TrainerItem)999));
        Assert.False(w.ConfigureBag(2, Revive));
        Start(w);
        Assert.False(w.ConfigureBag(0, FullHeal));
        Assert.Equal([FullRestore, FullRestore, Revive], w.Teams[0].Bag.Slots);
        w.TryInflict(0, MajorStatus.Burn);
        w.Step(new FrameInput(ItemSlot: 3)); w.Run(80);
        Assert.True(w.Units[0].Build.Burned);
    }

    [Fact]
    public void DisabledRoomCannotPackOrUseItems()
    {
        var w = Preview(false);
        Assert.False(w.ConfigureBag(0, FullHeal));
        Start(w); w.TryInflict(0, MajorStatus.Sleep);
        w.Step(new FrameInput(ItemSlot: 0)); w.Run(50);
        Assert.Equal(MajorStatus.Sleep, w.Units[0].Build.Status);
    }

    [Fact]
    public void ChannelSlowsMovementBlocksCastingAndSwitchingThenConsumesExactlyOneSlot()
    {
        var w = Fight(FullRestore, FullRestore, Revive); var bag = w.Teams[0].Bag;
        var u = w.Units[0];
        w.Step([], [new(1, 0, "tackle"), new(1, 0, "willowisp"), new(1, 0, "confuseray")]);
        int hp = u.Hp, x = u.Position.X;
        w.Step(new FrameInput(X: 1000, Skill: 0, ItemSlot: 0));
        Assert.InRange(u.Position.X - x, 1, 50);
        Assert.False(w.CanRecall(0));
        w.Step(new FrameInput(Skill: 0, SwitchTo: 1)); w.Run(69);
        Assert.Same(u, w.Units[0]); Assert.Null(u.Skills.Cast);
        Assert.Equal(hp, u.Hp); Assert.Equal(1, bag.Remaining);
        w.Step();
        Assert.Equal(u.MaxHp, u.Hp); Assert.Equal(MajorStatus.None, u.Build.Status);
        Assert.Equal(0, u.Conditions.Confusion);
        Assert.Equal([None, FullRestore, Revive], bag.Slots); Assert.Equal(900, bag.Cooldown);
        Assert.Equal(0, w.Teams[1].Bag.Cooldown);
    }

    [Fact]
    public void FullHealWorksWhileFrozenAndCooldownPersistsAcrossSwitchAndPause()
    {
        var w = Fight(FullHeal, FullRestore); var bag = w.Teams[0].Bag;
        w.TryInflict(0, MajorStatus.Freeze);
        w.Step(new FrameInput(ItemSlot: 0)); w.Run(35);
        Assert.Equal(MajorStatus.None, w.Units[0].Build.Status); Assert.Equal(600, bag.Cooldown);
        w.Step([], [Knockout]); w.Run(240);
        Assert.Equal(599, bag.Cooldown);
        w.TryInflict(0, MajorStatus.Burn);
        w.Run(597); w.Step(new FrameInput(ItemSlot: 1));
        Assert.Equal(0, bag.Remaining); Assert.Equal(1, bag.Cooldown);
        w.Step(new FrameInput(ItemSlot: 1)); Assert.Equal(71, bag.Remaining);
    }

    [Fact]
    public void DodgeAndLethalHitOnLastFrameCancelWithoutSpending()
    {
        var w = Fight(FullRestore); var bag = w.Teams[0].Bag;
        w.Step(new FrameInput(ItemSlot: 0)); Assert.Equal(0, bag.Remaining);
        w.TryInflict(0, MajorStatus.Burn);
        w.Step(new FrameInput(ItemSlot: 0)); w.Step(new FrameInput(Dodge: true));
        Assert.Equal(0, bag.Remaining); Assert.True(w.Units[0].IsDodging);
        w.Run(16); w.Step(new FrameInput(ItemSlot: 0)); w.Run(70);
        Assert.Equal(1, bag.Remaining);
        w.Step([], [Knockout]);
        Assert.Equal(0, bag.Remaining); Assert.Equal(0, bag.Cooldown); Assert.Equal(FullRestore, bag.Slots[0]);
    }

    [Theory]
    [InlineData(Revive, 90, 1080)]
    [InlineData(MaxRevive, 108, 1200)]
    public void RevivalTargetsOnlyFaintedBenchAndDoesNotSwap(TrainerItem item, int ticks, int cooldown)
    {
        var w = Fight(item); var bag = w.Teams[0].Bag; var fainted = w.Units[0];
        w.TryInflict(0, MajorStatus.Poison);
        w.Step(new FrameInput(ItemSlot: 0, ItemTarget: 1)); Assert.Equal(0, bag.Remaining);
        w.Step([], [Knockout]); w.Run(240);
        var active = w.Units[0];
        w.Step(new FrameInput(ItemSlot: 0, ItemTarget: 2)); Assert.Equal(0, bag.Remaining);
        w.Step(new FrameInput(ItemSlot: 0, ItemTarget: 1)); w.Run(ticks - 2);
        Assert.Equal(0, fainted.Hp); w.Step();
        Assert.Same(active, w.Units[0]); Assert.Equal(3, w.Teams[0].Alive);
        Assert.Equal(item == Revive ? fainted.MaxHp / 2 : fainted.MaxHp, fainted.Hp);
        Assert.Equal(MajorStatus.None, fainted.Build.Status); Assert.Equal(cooldown, bag.Cooldown);
    }

    [Fact]
    public void EmptySlotsCannotBeReusedEvenAfterThreeSuccessfulThrowsAndCooldowns()
    {
        var w = Fight(XSpeed, XSpeed, XSpeed);
        for (int i = 0; i < 3; i++)
        {
            w.Step(new FrameInput(ItemSlot: i)); w.Run(47);
            Assert.Equal(720, w.Teams[0].Bag.Cooldown);
            Assert.Equal(2 * (i + 1), w.Units[0].Build.Stages.Spe);
            w.Run(720);
        }
        w.Step(new FrameInput(SwitchTo: 1)); w.Run(41);
        Assert.Equal(0, w.Units[0].Build.Stages.Spe);
        for (int i = -1; i < 5; i++) w.Step(new FrameInput(ItemSlot: i));
        Assert.Equal(0, w.Teams[0].Bag.Remaining);
        Assert.All(w.Teams[0].Bag.Slots, i => Assert.Equal(None, i));
    }

    [Fact]
    public void BothTrainersCanChannelAndHealBlockOnlySuppressesRecovery()
    {
        var w = Preview();
        w.ConfigureBag(0, FullRestore); w.ConfigureBag(1, XDefense); Start(w);
        w.Step([], [new(1, 0, "tackle"), new(1, 0, "healblock"), new(1, 0, "willowisp")]);
        var hp = w.Units[0].Hp;
        w.Step([new(ItemSlot: 0), new(ItemSlot: 0)]); w.Run(71);
        Assert.Equal(hp, w.Units[0].Hp); Assert.False(w.Units[0].Build.Burned);
        Assert.Equal(2, w.Units[1].Build.Stages.Def);
        Assert.Equal(900, w.Teams[0].Bag.Cooldown); Assert.Equal(696, w.Teams[1].Bag.Cooldown);
    }

    [Theory]
    [InlineData(ParalyzeHeal, MajorStatus.Paralysis)]
    [InlineData(BurnHeal, MajorStatus.Burn)]
    [InlineData(Antidote, MajorStatus.Toxic)]
    [InlineData(IceHeal, MajorStatus.Freeze)]
    [InlineData(Awakening, MajorStatus.Sleep)]
    public void SpecificCuresCanBeUsedWhileIncapacitated(TrainerItem item, MajorStatus status)
    {
        var w = Fight(item);
        Assert.True(w.TryInflict(0, status)); w.Step(new FrameInput(ItemSlot: 0)); w.Run(29);
        Assert.Equal(MajorStatus.None, w.Units[0].Build.Status); Assert.Equal(480, w.Teams[0].Bag.Cooldown);
    }

    [Theory]
    [InlineData(MaxPotion, 66, 840, 999)]
    [InlineData(HyperPotion, 54, 720, 360)]
    [InlineData(SuperPotion, 42, 600, 180)]
    public void PotionsScaleWithDurabilityAndPreserveStatus(TrainerItem item, int frames, int cd, int heal)
    {
        var w = Fight(item);
        w.Step([], [new(1, 0, "tackle", new(100, false, PowerOverride: 500))]);
        int hp = w.Units[0].Hp;
        w.TryInflict(0, MajorStatus.Poison);
        w.Step(new FrameInput(ItemSlot: 0)); w.Run(frames - 1);
        Assert.Equal(Math.Min(hp + heal, w.Units[0].MaxHp), w.Units[0].Hp);
        Assert.Equal(MajorStatus.Poison, w.Units[0].Build.Status);
        Assert.Equal(cd, w.Teams[0].Bag.Cooldown);
    }

    [Fact]
    public void KnockoutDuringRevivalLeavesBagAndReserveUntouched()
    {
        var w = Fight(Revive);
        w.Step([], [Knockout]); w.Run(240);
        w.Step(new FrameInput(ItemSlot: 0, ItemTarget: 1)); w.Run(88);
        Assert.Equal(1, w.Teams[0].Bag.Remaining);
        w.Step([], [Knockout]);
        Assert.Equal(1, w.Teams[0].Alive); Assert.Equal(Revive, w.Teams[0].Bag.Slots[0]);
        Assert.Equal(0, w.Teams[0].Bag.Cooldown);
    }
}
