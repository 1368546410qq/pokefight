using PokeFight.Core.Data;

namespace PokeFight.Core.Teams;

public sealed record MemberPointInfo(string SpeciesId, string EffectiveTier, int Points, bool MegaAdjusted);

public sealed record TeamPointSummary(MemberPointInfo[] Members, int TotalPoints, int Budget, bool IsLegal);

public static class TierPoints
{
    public const int DefaultRankedBudget = 20;

    public static int CostForTier(string? tier) => (tier ?? "").Trim() switch
    {
        "AG" => 7,
        "Uber" or "DUber" => 6,
        "OU" or "DOU" => 5,
        "UUBL" or "DUU" or "OUBL" => 4,
        "UU" or "RUBL" => 3,
        "RU" or "NUBL" or "NU" or "PUBL" => 2,
        _ => 1
    };

    public static MemberPointInfo EvaluateMember(DataRegistry data, TeamSet set, bool doubles = false)
    {
        if (!data.Species.TryGetValue(set.Species, out var species))
            return new(set.Species, "Untiered", 1, false);
        string? baseTier = doubles ? (species.DoublesTier ?? species.Tier) : species.Tier;
        int baseCost = CostForTier(baseTier);
        string effectiveTier = string.IsNullOrWhiteSpace(baseTier) ? "Untiered" : baseTier;
        bool megaAdjusted = false;

        if (!string.IsNullOrEmpty(set.Item) && data.Items.TryGetValue(set.Item, out var item) &&
            item.MegaStone != null && item.MegaStone.TryGetValue(species.Id, out var megaId) &&
            data.Species.TryGetValue(megaId, out var megaSpecies))
        {
            string? megaTier = doubles ? (megaSpecies.DoublesTier ?? megaSpecies.Tier) : megaSpecies.Tier;
            int megaCost = CostForTier(megaTier);
            if (megaCost > baseCost)
            {
                baseCost = megaCost;
                effectiveTier = string.IsNullOrWhiteSpace(megaTier) ? effectiveTier : megaTier;
                megaAdjusted = true;
            }
        }
        return new(species.Id, effectiveTier, baseCost, megaAdjusted);
    }

    public static TeamPointSummary EvaluateTeam(DataRegistry data, IReadOnlyList<TeamSet> team, bool doubles = false, int budget = DefaultRankedBudget)
    {
        var members = new MemberPointInfo[team.Count];
        int total = 0;
        for (int i = 0; i < team.Count; i++)
        {
            var info = EvaluateMember(data, team[i], doubles);
            members[i] = info;
            total += info.Points;
        }
        return new(members, total, budget, total <= budget);
    }
}
