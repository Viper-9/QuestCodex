using System.Text.Json.Serialization;

namespace QuestCodex.Catalog.Models;

[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(QuestRequirement), "quest")]
[JsonDerivedType(typeof(LevelRequirement), "level")]
[JsonDerivedType(typeof(TraderLoyaltyRequirement), "traderLoyalty")]
[JsonDerivedType(typeof(TraderStandingRequirement), "traderStanding")]
[JsonDerivedType(typeof(QuestGroupRequirement), "questGroup")]
[JsonDerivedType(typeof(TraderTalkRequirement), "traderTalk")]
[JsonDerivedType(typeof(PrestigeRequirement), "prestige")]
[JsonDerivedType(typeof(OtherRequirement), "other")]
public abstract record Requirement;

public sealed record QuestRequirement(
    string QuestId, IReadOnlyList<string> NeedStatuses, int AvailableAfterSec, bool Resolved) : Requirement;

public sealed record LevelRequirement(double Value, string Compare) : Requirement;

public sealed record PrestigeRequirement(double Value, string Compare) : Requirement;

public sealed record TraderLoyaltyRequirement(string TraderId, double Value, string Compare) : Requirement;

public sealed record TraderStandingRequirement(string TraderId, double Value, string Compare) : Requirement;

/// <summary>프로필 변수(PmcData.Variables) 조건. 값은 Ids 의 합이다(SPT MainStoryChapterHelper.GetVariableValue 와 같은 계산).</summary>
public sealed record VariableCondition(IReadOnlyList<string> Ids, double Value, string Compare)
{
    /// <summary>JSON 에서 되읽은 카탈로그(변수가 실리지 않는다)의 기본값.</summary>
    public static readonly VariableCondition None = new([], 0, ">=");
}

/// <summary>
/// 같은 상인·같은 등급의 퀘스트를 Value 개 완료(SPT 5.0 GlobalVariableValue). Quests 는 이 개수에 들어가는 퀘스트 칸이고,
/// 한 칸의 퀘스트들은 몇 개를 끝내도 1개로 센다. "그중 N개"라 선행 퀘스트(Prerequisites)에는 넣지 않는다.
/// </summary>
public sealed record QuestGroupRequirement(
    string TraderId, int Tier, double Value, string Compare, IReadOnlyList<IReadOnlyList<string>> Quests) : Requirement
{
    [JsonIgnore]
    public VariableCondition Variable { get; init; } = VariableCondition.None;
}

/// <summary>상인과의 대화가 켜는 변수를 기다리는 조건.</summary>
public sealed record TraderTalkRequirement(string TraderId) : Requirement
{
    [JsonIgnore]
    public VariableCondition Variable { get; init; } = VariableCondition.None;
}

/// <summary>
/// 해석하지 않는 시작 조건(FindItem 등). Text 는 조건 로케일, 없으면 빈 문자열 — 문구 조립은 프론트(i18n) 몫이라
/// 목표(Objective)와 같은 규칙으로 대상 아이템 이름만 TargetName 에 실어 보낸다.
/// </summary>
public sealed record OtherRequirement(string ConditionType, string Text, string? TargetName = null) : Requirement
{
    /// <summary>무엇이 켜는지 모르는 변수 조건. 충족 여부는 프로필로 알 수 있다.</summary>
    [JsonIgnore]
    public VariableCondition? Variable { get; init; }
}
