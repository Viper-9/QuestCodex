using QuestCodex.Catalog;
using QuestCodex.Catalog.Models;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using static QuestCodex.Tests.Fixtures;

namespace QuestCodex.Tests.Catalog;

public class StoryChaptersTests
{
    private static readonly MongoId StoryTrader = new(StoryChapters.TraderId);

    // 챕터 1 → 단계 2(목표 21·22, 세관), 없는 퀘스트 9, 문구 없는 단계 3, 이름 있는 단계 4(목표 41). 일반 퀘스트 5 는 단계 4 를 요구한다.
    private static QuestCodex.Catalog.Models.Catalog Build(IReadOnlySet<string>? chapters)
    {
        var chapter = Quest(Id(1), StoryTrader, finish: [QuestCond(Id(11), Id(2)), QuestCond(Id(12), Id(9)), QuestCond(Id(13), Id(3)), QuestCond(Id(14), Id(4))]);
        var step2 = Quest(Id(2), finish: [FinishCond(Id(21), value: 3), FinishCond(Id(22), "HandoverItem", 1, Id(700)), FinishCond(Id(23))]);
        step2.Location = "56f40101d2720b2a4d8b45d6";
        step2.Localization = new() { ["kr"] = new() { [Id(21).ToString()] = "세관 방문하기" }, ["en"] = new() { [Id(22).ToString()] = "Hand it over" } };
        var step3 = Quest(Id(3), finish: [FinishCond(Id(31))]);
        var step4 = Quest(Id(4), StoryTrader, finish: [FinishCond(Id(41))]);
        step4.Localization = new() { ["en"] = new() { [$"{Id(4)} name"] = "Named step", [Id(41).ToString()] = "Unlock the case" } };
        var next = Quest(Id(5), start: [QuestCond(Id(51), Id(4))]);
        var en = new Dictionary<string, string>
        {
            [$"{Id(1)} name"] = "Tour", [$"{Id(5)} name"] = "Fog of War", ["ECharacterSelectionSeasonStat/StoryChapters"] = "Story Chapters",
        };
        var quests = new[] { chapter, step2, step3, step4, next };
        return CatalogBuilder.Build(new CatalogInput("kr", "5.0.0", "t", quests.ToDictionary(q => q.Id),
            new Dictionary<MongoId, TraderBase> { [Prapor] = Trader(Prapor, "Prapor"), [StoryTrader] = Trader(StoryTrader, "trader_player") },
            new Dictionary<MongoId, TemplateItem>(), new Dictionary<string, string>(), en,
            new HashSet<MongoId>(), new HashSet<MongoId>(), quests.Select(q => q.Id.ToString()).ToHashSet(), "5.0.0",
            LocationKeys: new Dictionary<string, string> { ["56f40101d2720b2a4d8b45d6"] = "bigmap" },
            StoryChapterIds: chapters), DateTimeOffset.UnixEpoch);
    }

    private static readonly QuestCodex.Catalog.Models.Catalog Cat = Build(new HashSet<string> { Id(1) });

    [Fact]
    public void Chapter_lists_the_objectives_of_its_steps()
    {
        var objectives = Cat.Quests[Id(1)].Objectives;

        Assert.Equal(["세관 방문하기", "Hand it over", "Unlock the case"], objectives.Select(o => o.Text));
        Assert.Equal([new(Id(2), 1, "bigmap"), new(Id(2), 1, "bigmap"), new ObjectiveStep(Id(4), 2, null)], objectives.Select(o => o.Step!));
        Assert.Equal(3, objectives[0].TargetCount);
    }

    [Fact]
    public void Steps_are_hidden_even_when_they_have_a_name()
    {
        Assert.Equal([Id(1).ToString(), Id(5).ToString()], Cat.Quests.Keys);
        Assert.Equal(new HashSet<string> { Id(2), Id(3), Id(4) }, Cat.HiddenQuestIds);
        Assert.False(Assert.IsType<QuestRequirement>(Assert.Single(Cat.Quests[Id(5)].Requirements)).Resolved);
    }

    [Fact]
    public void Objectives_without_a_text_do_not_warn()
        => Assert.DoesNotContain(Cat.Warnings, w => w.Detail.StartsWith("condition ", StringComparison.Ordinal));

    [Fact]
    public void Story_trader_uses_the_games_name_for_story_chapters()
        => Assert.Equal("Story Chapters", Cat.Traders[StoryTrader].Name);

    [Fact]
    public void Without_chapter_ids_quest_conditions_stay_as_they_are()
    {
        var objectives = Build(null).Quests[Id(1)].Objectives;
        Assert.Equal(4, objectives.Count);
        Assert.All(objectives, o => Assert.Null(o.Step));
    }
}
