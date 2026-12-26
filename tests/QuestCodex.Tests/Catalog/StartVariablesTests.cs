using QuestCodex.Catalog;
using QuestCodex.Catalog.Models;
using QuestCodex.Catalog.Requirements;
using QuestCodex.Progress;
using QuestCodex.Progress.Models;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Utils.Json;
using static QuestCodex.Tests.Fixtures;

namespace QuestCodex.Tests.Catalog;

/// <summary>시작 조건 GlobalVariableValue(SPT 5.0): 상인 단계 묶음 · 상인과 대화 · 알 수 없는 변수.</summary>
public class StartVariablesTests
{
    private static readonly MongoId Group = Id(900);
    private static readonly MongoId Talk = Id(950);

    // 묶음 900 = Prapor LL3 퀘스트 1·2·3·4. 2 와 3 은 같은 변수(912)를 쓰고, 919 는 어떤 퀘스트와도 이어지지 않은 변수다.
    private static readonly StartVariables Vars = new(
        new Dictionary<string, IReadOnlyList<string>> { [Group] = [Id(911), Id(912), Id(914), Id(919)] },
        new Dictionary<string, IReadOnlyDictionary<string, string>>
        {
            [Group] = new Dictionary<string, string> { [Id(1)] = Id(911), [Id(2)] = Id(912), [Id(3)] = Id(912), [Id(4)] = Id(914) },
        },
        new HashSet<string> { Talk });

    private static QuestCondition VarCond(MongoId target, double value = 2, string compare = ">=") => new()
    {
        Id = Id(100), ConditionType = "GlobalVariableValue", DynamicLocale = false,
        Target = new ListOrT<string>(null, target), Value = value, CompareMethod = compare,
    };

    private static Quest Tier(int id, int? tier, params QuestCondition[] start)
    {
        var q = Quest(Id(id), start: [.. start]);
        q.TierAccessory = tier;
        return q;
    }

    private static QuestCodex.Catalog.Models.Catalog Build(params Quest[] quests)
        => CatalogBuilder.Build(new CatalogInput("en", "5.0.0", "t", quests.ToDictionary(q => q.Id),
            new Dictionary<MongoId, TraderBase> { [Prapor] = Trader(Prapor, "Prapor") },
            new Dictionary<MongoId, TemplateItem>(), new Dictionary<string, string>(), new Dictionary<string, string>(),
            new HashSet<MongoId>(), new HashSet<MongoId>(), null, null, StartVariables: Vars), DateTimeOffset.UnixEpoch);

    private static QuestCodex.Catalog.Models.Catalog GroupCatalog()
        => Build(Tier(1, 3), Tier(2, 3), Tier(3, 3), Tier(4, 3, VarCond(Group)));

    [Fact]
    public void Group_condition_lists_the_other_quests_of_the_tier_by_shared_variable()
    {
        var g = GroupCatalog().Quests[Id(4)].Requirements.OfType<QuestGroupRequirement>().Single();

        Assert.Equal((Prapor.ToString(), 3, 2d, ">="), (g.TraderId, g.Tier, g.Value, g.Compare));
        // 자기 자신(4)은 빠지고, 변수를 같이 쓰는 2·3 은 한 칸이다
        Assert.Equal([Id(1).ToString(), $"{Id(2)},{Id(3)}"], g.Quests.Select(s => string.Join(",", s)));
    }

    [Fact]
    public void Group_quests_do_not_become_prerequisites()
    {
        var q = GroupCatalog().Quests[Id(4)];
        Assert.Empty(q.Prerequisites);
    }

    [Fact]
    public void Dialogue_variable_becomes_trader_talk()
        => Assert.Equal(Prapor.ToString(),
            Assert.IsType<TraderTalkRequirement>(Assert.Single(Build(Tier(5, 1, VarCond(Talk, 1))).Quests[Id(5)].Requirements)).TraderId);

    /// <summary>대화가 정하는 값은 대화가 어디까지 갔는지이지 횟수가 아니다("케르만과 대화하기 ×2"). 세는 변수는 개수를 남긴다.</summary>
    [Fact]
    public void Objective_set_by_dialogue_has_no_count()
    {
        QuestCondition Finish(int id, MongoId target, double value) => new()
        {
            Id = Id(id), ConditionType = "GlobalVariableValue", DynamicLocale = false,
            Target = new SPTarkov.Server.Core.Utils.Json.ListOrT<string>(null, target), Value = value, CompareMethod = "==",
        };

        var quest = Quest(Id(8), finish: [Finish(801, Talk, 2), Finish(802, Id(999), 5)]);
        quest.Localization = new() { ["en"] = new() { [Id(801).ToString()] = "Talk to Kerman", [Id(802).ToString()] = "Unlock traders" } };
        var objectives = Build(quest).Quests[Id(8)].Objectives;

        Assert.Equal([null, 5d], objectives.Select(o => o.TargetCount));
    }

    [Fact]
    public void Variable_nobody_is_known_to_set_stays_other()
        => Assert.Equal("GlobalVariableValue",
            Assert.IsType<OtherRequirement>(Assert.Single(Build(Tier(6, 0, VarCond(Id(999), 1, "=="))).Quests[Id(6)].Requirements)).ConditionType);

    [Theory]
    [InlineData(3, 0, 3)]    // 시작 조건에 없으면 등급 조건을 채운다
    [InlineData(3, 3, 3)]    // 이미 있으면 그대로 하나
    [InlineData(3, 2, 3)]    // 더 낮은 조건만 있으면 등급 쪽이 더 엄격하다
    [InlineData(1, 0, 0)]    // 1 등급은 누구나 충족
    [InlineData(null, 0, 0)]
    public void Trader_tier_is_reported_as_loyalty(int? tier, int explicitLoyalty, int strictest)
    {
        QuestCondition[] start = explicitLoyalty == 0 ? [] : [TraderCond(Id(101), "TraderLoyalty", Prapor, explicitLoyalty)];

        var loyalty = Build(Tier(7, tier, start)).Quests[Id(7)].Requirements.OfType<TraderLoyaltyRequirement>().Select(r => r.Value).ToList();

        Assert.Equal(strictest == 0 ? [] : [(double)strictest], loyalty);
    }

    [Fact]
    public void Group_progress_sums_the_profile_variables_like_spt()
    {
        var pmc = Pmc();
        pmc.TradersInfo![Prapor] = new TraderInfo { LoyaltyLevel = 3 };
        // 퀘스트 2·3 을 둘 다 끝내도 변수는 하나 → 1개
        pmc.Quests!.Add(ProfileQuest(Id(2), QuestStatusEnum.Success));
        pmc.Quests.Add(ProfileQuest(Id(3), QuestStatusEnum.Success));
        pmc.Variables = new() { [Id(912)] = 1 };

        var reason = Assert.Single(ProgressBuilder.Build(GroupCatalog(), pmc, "p", false).Quests[Id(4)].LockReasons);
        Assert.Equal(new QuestGroupLockReason(Prapor, 3, 2, ">=", 1), reason);

        // 퀘스트와 이어지지 않은 변수도 SPT 는 합계에 넣는다
        pmc.Variables[Id(919)] = 1;
        Assert.Empty(ProgressBuilder.Build(GroupCatalog(), pmc, "p", false).Quests[Id(4)].LockReasons);
    }

    [Fact]
    public void Profile_without_variables_counts_as_zero()
        => Assert.Equal(0, ProgressBuilder.Build(GroupCatalog(), Pmc(), "p", false).Quests[Id(4)].LockReasons.OfType<QuestGroupLockReason>().Single().Current);

    [Fact]
    public void Trader_talk_and_unknown_variables_unlock_when_set()
    {
        var cat = Build(Tier(5, 1, VarCond(Talk, 1)), Tier(6, 0, VarCond(Id(999), 1, "==")));
        var pmc = Pmc();

        var before = ProgressBuilder.Build(cat, pmc, "p", false).Quests;
        Assert.Equal(new TraderTalkLockReason(Prapor), Assert.Single(before[Id(5)].LockReasons));
        Assert.Equal(new OtherLockReason("GlobalVariableValue"), Assert.Single(before[Id(6)].LockReasons));

        pmc.Variables = new() { [Talk] = 3, [Id(999)] = 1 };
        var after = ProgressBuilder.Build(cat, pmc, "p", false).Quests;
        Assert.Empty(after[Id(5)].LockReasons);
        Assert.Empty(after[Id(6)].LockReasons);
    }
}
