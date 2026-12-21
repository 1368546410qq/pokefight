using System.Text.Json;
using System.Text.Json.Serialization;
using PokeFight.Core.Combat;
using PokeFight.Core.Combat.Movement;
using PokeFight.Core.Combat.Skills;
using PokeFight.Core.Data;
using PokeFight.Core.Formulas;
using PokeFight.Core.Teams;

namespace PokeFight.Core.Net;

public static class MatchProtocol
{
    public static readonly JsonSerializerOptions Json = new(DataRegistry.Json)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        MaxDepth = 12
    };
}

public sealed record RoomRules(int Count = 3, bool Items = true, bool Night = false,
    Weather Weather = Weather.Clear, Terrain Terrain = Terrain.None, int Durability = 300, GimmickRuleSet? Gimmicks = null)
{
    public bool Valid() => Count is 3 or 6 && Durability is 100 or 200 or 300 or 400 or 500 &&
        Enum.IsDefined(Weather) && Enum.IsDefined(Terrain) && Gimmicks?.Valid() != false;
}

public sealed record Command(string Kind, string? Team = null, TrainerItem[]? Bag = null, RoomRules? Rules = null,
    string? Code = null, int[]? Picks = null, bool Confirm = false, FrameInput? Input = null);

public sealed record Notice(string Kind, string? Message = null, string? Code = null, int Side = 0,
    RoomRules? Rules = null, string[]? Opponent = null, int Remaining = 0, bool Ready = false,
    MatchStart? Start = null, FrameInput[][]? Frames = null, SkillEvent[][]? Events = null, MatchState? State = null,
    int Ack = 0, Rewind[]? Delays = null, int Port = 0, string? Ticket = null);

public sealed record MatchSetup(RoomRules Rules, uint Seed, TeamSet[][] Teams, TrainerItem[][] Bags)
{
    public BattleWorld Preview(DataRegistry data)
    {
        var world = new BattleWorld(data, new Arena(10000), Rules.Durability, Seed, Rules.Items, Rules.Gimmicks)
        { Weather = Rules.Weather, Terrain = Rules.Terrain };
        world.BeginPreview(Teams[0].Select(x => x.ToMember(data)).ToArray(),
            Teams[1].Select(x => x.ToMember(data)).ToArray(), Rules.Count);
        if (Rules.Items) for (int i = 0; i < 2; i++) world.ConfigureBag(i, Bags[i]);
        return world;
    }
}

public sealed record MatchStart(MatchSetup Setup, int[][] Picks, int Elapsed)
{
    public BattleWorld Begin(DataRegistry data)
    {
        var world = Setup.Preview(data);
        for (int i = 0; i < Math.Min(Elapsed, BattleWorld.PreviewTicks - 1); i++) world.Step();
        world.ConfirmTeam(0, Picks[0]);
        world.ConfirmTeam(1, Picks[1], Elapsed != BattleWorld.PreviewTicks);
        if (Elapsed == BattleWorld.PreviewTicks) world.Step();
        return world;
    }
}

public sealed record UnitState(string Species, int X, int Y, int Z, int Hp, int Stamina, MajorStatus Status, int Alive, int SwitchCd, int BagCd, int Q, int E, int R, int F,
    Gimmick Used = Gimmick.None, string Tera = "", bool ZReady = false, int DynamaxTicks = 0, bool Gigantamax = false, int MaxHp = 0, bool MaxGuard = false)
{
    public static UnitState Read(BattleWorld w, int side)
    {
        var u = w.Units[side];
        int Cd(int i) => i < u.Skills.Moves.Count ? u.Skills.Cooldown(i) : 0;
        return new(u.Build.Species.Id, u.Position.X, u.Position.Y, u.Position.Z, u.Hp, u.Stamina, u.Build.Status,
            w.Teams[side].Alive, w.Teams[side].Cooldown, w.Teams[side].Bag.Cooldown, Cd(0), Cd(1), Cd(2), Cd(3), w.Gimmicks.Used(side), u.Build.TeraType ?? "", u.ZReady, u.DynamaxTicks, u.IsGigantamax, u.MaxHp, u.Skills.MaxGuard);
    }
}

public sealed record MatchState(long Tick, BattlePhase Phase, [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] int? Winner, Weather Weather, Terrain Terrain,
    UnitState Left, UnitState Right)
{
    public static MatchState Read(BattleWorld w) => new(w.Tick, w.Phase, w.Winner, w.Weather, w.Terrain,
        UnitState.Read(w, 0), UnitState.Read(w, 1));
}
