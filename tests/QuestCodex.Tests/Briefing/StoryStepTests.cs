using System.Text.Json;
using QuestCodex.Briefing;
using QuestCodex.Catalog.Models;
using QuestCodex.Progress.Models;
using QuestCodex.Web;
using static QuestCodex.Tests.Briefing.B;

namespace QuestCodex.Tests.Briefing;

// 웹 derive.test.ts 의 "스토리 챕터" 묶음과 같은 사례
public class StoryStepTests
{
    private static readonly ObjectiveStep S1 = new("s1", 1, "shoreline");
    private static readonly ObjectiveStep S2 = new("s2", 2, null);
    private static readonly ObjectiveStep S3 = new("s3", 3, "woods");

    private static readonly CatalogQuest Tour = Quest("tour", [
        Obj("door", "CounterCreator") with { Step = S1 },
        Obj("give", "HandoverItem", Prep(Item(items: [Jammer]))) with { Step = S2 },
        Obj("find2", "FindItem", text: "Find it on Customs") with { Step = S2 },
        Obj("later", "CounterCreator") with { Step = S3 },
        Obj("give3", "HandoverItem", Prep(Item(items: [Marker]))) with { Step = S3 },
        Obj("find3", "FindItem", text: "Find it on Woods") with { Step = S3 },
    ], locationKey: "lighthouse");

    private static ProfileProgress P(string s1, string s2, string s3) => B.Progress(new()
    {
        ["tour"] = Qp("Started") with { Steps = new(StringComparer.Ordinal) { ["s1"] = s1, ["s2"] = s2, ["s3"] = s3 } },
    });

    [Fact]
    public void Raid_entries_use_only_started_steps_and_the_steps_map()
    {
        var e = Assert.Single(RaidPlan.RaidEntries(B.Catalog([Tour]), P("Started", "Started", "Locked")));
        Assert.Equal("door", e.Objective.ConditionId);
        Assert.Equal(new[] { "shoreline" }, e.Maps);   // 챕터의 맵(lighthouse)이 아니라 단계의 맵
    }

    [Fact]
    public void Coordinates_decide_the_map_when_they_are_not_on_the_steps_map()
    {
        static Objective O(string id, string text, string map, string? home, ObjectivePrep? prep = null)
            => Obj(id, "CounterCreator", prep, text: text, locations: At(map)) with { Step = new("s1", 1, home) };
        var ticket = Quest("ticket", [
            O("gate", "Reach the entrance", "shoreline", "shoreline"),
            O("armory", "Find the armory", "terminal", "shoreline"),
            O("escape", "Escape", "terminal", "shoreline", Prep(mapKeys: ["woods"])),
            O("hover", "Board the hovercraft on Shoreline", "icebreaker", null),
            O("engine", "Reach the engine room", "icebreaker", null),
        ]);
        var plain = Quest("plain", [Obj("n1", "CounterCreator", locations: At("laboratory"))], locationKey: "factory4_day");
        var plainAny = Quest("plainAny", [Obj("n2", "CounterCreator", locations: At("woods"))]);

        var entries = RaidPlan.RaidEntries(B.Catalog([ticket, plain, plainAny]), B.Progress(new()
        {
            ["ticket"] = Qp("Started") with { Steps = new(StringComparer.Ordinal) { ["s1"] = "Started" } },
            ["plain"] = Qp("Started"),
            ["plainAny"] = Qp("Started"),
        }));

        Assert.Equal(new[]
        {
            "gate shoreline False", "armory terminal False", "escape woods False", "hover shoreline True", "engine icebreaker False",
            "n1 factory4_day False", "n2  False",   // 일반 퀘스트는 그대로
        }, entries.OrderBy(e => e.Quest.Id == "ticket" ? 0 : 1).Select(e => $"{e.Objective.ConditionId} {string.Join(',', e.Maps)} {e.Inferred}"));
    }

    [Fact]
    public void Item_needs_use_only_started_steps()
        => Assert.Equal(new[] { "give" }, RaidNeeds.ItemNeeds(B.Catalog([Tour]), P("Success", "Started", "Locked"), _ => true).Select(n => n.Objective.ConditionId));

    [Fact]
    public void Find_maps_read_only_the_same_step()
    {
        var catalog = B.Catalog([Tour]);
        var row = Assert.Single(RaidFinds.Rows(catalog, P("Success", "Started", "Locked"), Inv()));
        Assert.Equal(new[] { "bigmap" }, RaidFinds.FindMaps(row, catalog));
    }

    [Fact]
    public void Without_step_status_nothing_is_active()
        => Assert.Empty(RaidPlan.RaidEntries(B.Catalog([Tour]), B.Progress(new() { ["tour"] = Qp("Started") })));

    // 게임에서 단계의 목표는 챕터가 아니라 하위 퀘스트에 들어 있어, Briefing 이 실시간 진행을 찾을 ID 를 따로 받는다.
    [Fact]
    public void Briefing_objectives_carry_the_game_quest_of_their_step()
    {
        var catalog = B.Catalog([
            Quest("tour", [Obj("door", "CounterCreator") with { Step = S1 }], name: "Tour"),
            Quest("plain", [Obj("kill", "CounterCreator", Prep(mapKeys: ["shoreline"]))], name: "Plain"),
        ]);
        var progress = B.Progress(new()
        {
            ["tour"] = Qp("Started") with { Steps = new(StringComparer.Ordinal) { ["s1"] = "Started" } },
            ["plain"] = Qp("Started"),
        });
        var response = BriefingBuilder.Build(catalog, progress, MapIndex.Parse("""{ "maps": [] }"""), "9.9.9", DateTimeOffset.UnixEpoch);
        var quests = response.Maps.Single(m => m.Key == "shoreline").Quests;

        Assert.Equal("s1", quests.Single(q => q.QuestId == "tour").Objectives.Single().GameQuestId);
        var plain = quests.Single(q => q.QuestId == "plain").Objectives.Single();
        Assert.Null(plain.GameQuestId);
        Assert.DoesNotContain("gameQuestId", JsonSerializer.Serialize(plain, QuestCodexJson.Options)); // 일반 퀘스트는 필드째 빠진다
    }
}
