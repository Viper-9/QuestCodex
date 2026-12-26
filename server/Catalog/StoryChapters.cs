using QuestCodex.Catalog.Requirements;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;

namespace QuestCodex.Catalog;

/// <summary>
/// SPT 5.0 메인 스토리. 챕터(mainQuests.json)의 완료 조건은 하위 퀘스트를 가리키기만 하고, 실제 목표는 하위 퀘스트(단계)에 있다.
/// </summary>
public static class StoryChapters
{
    /// <summary>챕터를 담는 내부용 상인. 로케일에 이름이 없어 그대로 두면 trader_player 로 나온다.</summary>
    public const string TraderId = "67f7af56c117b6140af2a607";

    /// <summary>게임이 쓰는 "스토리 챕터" 문구의 로케일 키.</summary>
    public const string TraderNameKey = "ECharacterSelectionSeasonStat/StoryChapters";

    /// <summary>
    /// "티켓"에서 엔딩별 루트가 시작되는 단계 → 엔딩. 갈림길은 대화 선택과 변수로 이어져 조건만 따라가서는 다 나오지 않아 직접 적는다
    /// (근거는 dev-docs/21-story-chapters 해설). 데이터가 바뀌면 VanillaSmokeTests 가 잡는다.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> EndingRouteStarts = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["68e90a73a3d110355b03e3a2"] = "EscapedFromTarkovForHumanity",           // 증거를 케르만에게 모두 넘긴 뒤
        ["67c1b1ce6ca792f90f09e4f3"] = "EscapedFromTarkovToFallInTheDarkness",   // 케르만의 조사 부탁을 거절
        ["67c87a7228d3adac2e09a16f"] = "YouDidntEscapeFromYourself",             // 케르만과의 협상 실패(성공하면 조사로 돌아간다)
        ["67bf0b433a42164a550e8635"] = "EscapedFromTarkovAndSurvived",           // 케르만의 첫 제안을 거절
    };

    /// <summary>챕터 완료 조건이 가리키는 하위 퀘스트. Quest 조건이 아니거나 DB 에 없으면 null(5.0.0 은 47개가 없다).</summary>
    public static Quest? StepOf(QuestCondition c, IReadOnlyDictionary<MongoId, Quest> quests)
        => c.ConditionType == "Quest" && RequirementParser.TargetOf(c) is { } target && MongoId.IsValidMongoId(target)
           && quests.TryGetValue(new MongoId(target), out var step) ? step : null;

    /// <summary>모든 챕터의 단계 퀘스트 ID.</summary>
    public static IEnumerable<string> StepIds(CatalogInput input)
        => (input.StoryChapterIds ?? new HashSet<string>())
            .Where(MongoId.IsValidMongoId)
            .Select(id => input.Quests.GetValueOrDefault(new MongoId(id)))
            .SelectMany(chapter => chapter?.Conditions.AvailableForFinish ?? [])
            .Select(c => StepOf(c, input.Quests))
            .OfType<Quest>()
            .Select(step => step.Id.ToString());
}
