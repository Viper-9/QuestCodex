using QuestCodex.Catalog;
using QuestCodex.Progress;
using QuestCodex.Progress.Models;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using static QuestCodex.Tests.Fixtures;

namespace QuestCodex.Tests.Progress;

public class StoryProgressTests
{
    // 챕터 1 → 단계 2(목표 21·22), 단계 3(목표 31), 단계 4(목표 41). 6 은 일반 퀘스트.
    private static QuestProgress Chapter(params QuestStatus[] profile)
    {
        var quests = new[]
        {
            Quest(Id(1), finish: [QuestCond(Id(11), Id(2)), QuestCond(Id(12), Id(3)), QuestCond(Id(13), Id(4))]),
            Quest(Id(2), finish: [FinishCond(Id(21)), FinishCond(Id(22), value: 2)]),
            Quest(Id(3), finish: [FinishCond(Id(31))]),
            Quest(Id(4), finish: [FinishCond(Id(41))]),
            Quest(Id(6), finish: [FinishCond(Id(61))]),
        };
        var en = new[] { 21, 22, 31, 41, 61 }.ToDictionary(n => Id(n).ToString(), n => $"text {n}");
        var catalog = CatalogBuilder.Build(new CatalogInput("en", "5.0.0", "t", quests.ToDictionary(q => q.Id),
            new Dictionary<MongoId, TraderBase> { [Prapor] = Trader(Prapor, "Prapor") }, new Dictionary<MongoId, TemplateItem>(), en, en,
            new HashSet<MongoId>(), new HashSet<MongoId>(), null, null, StoryChapterIds: new HashSet<string> { Id(1) }), DateTimeOffset.UnixEpoch);
        var pmc = Pmc();
        pmc.Quests!.AddRange(profile);
        var progress = ProgressBuilder.Build(catalog, pmc, "p", false);
        Assert.Empty(progress.Warnings);
        Assert.Null(progress.Quests[Id(6)].Steps);
        return progress.Quests[Id(1)];
    }

    [Fact]
    public void Steps_carry_their_own_status()
    {
        var qp = Chapter(ProfileQuest(Id(1), QuestStatusEnum.Started), ProfileQuest(Id(2), QuestStatusEnum.Success), ProfileQuest(Id(3), QuestStatusEnum.Started));

        Assert.Equal(new Dictionary<string, string> { [Id(2)] = "Success", [Id(3)] = "Started", [Id(4)] = "Locked" }, qp.Steps);
    }

    [Fact]
    public void Objective_is_done_by_its_step_not_by_the_chapter()
    {
        var step3 = ProfileQuest(Id(3), QuestStatusEnum.Started);
        var step2 = ProfileQuest(Id(2), QuestStatusEnum.Started);
        step2.CompletedConditions = [Id(21).ToString()];
        var qp = Chapter(ProfileQuest(Id(1), QuestStatusEnum.Success), step2, step3, ProfileQuest(Id(4), QuestStatusEnum.Fail));

        Assert.True(qp.Objectives[Id(21)].Done);
        Assert.False(qp.Objectives[Id(22)].Done);
        Assert.False(qp.Objectives[Id(31)].Done);
        Assert.False(qp.Objectives[Id(41)].Done);   // 실패한 갈래는 완료가 아니다
    }

    [Fact]
    public void Finished_step_marks_all_its_objectives_done()
    {
        var qp = Chapter(ProfileQuest(Id(1), QuestStatusEnum.Started), ProfileQuest(Id(2), QuestStatusEnum.Success));

        Assert.True(qp.Objectives[Id(21)].Done);
        Assert.True(qp.Objectives[Id(22)].Done);
    }
}
