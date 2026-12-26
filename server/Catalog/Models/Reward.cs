using System.Text.Json.Serialization;

namespace QuestCodex.Catalog.Models;

[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(ItemReward), "item")]
[JsonDerivedType(typeof(AssortUnlockReward), "assortUnlock")]
[JsonDerivedType(typeof(ProductionReward), "production")]
[JsonDerivedType(typeof(TraderUnlockReward), "traderUnlock")]
[JsonDerivedType(typeof(TraderStandingReward), "traderStanding")]
[JsonDerivedType(typeof(ExperienceReward), "experience")]
[JsonDerivedType(typeof(SkillReward), "skill")]
[JsonDerivedType(typeof(AchievementReward), "achievement")]
[JsonDerivedType(typeof(OtherReward), "other")]
public abstract record CatalogReward;

public sealed record ItemReward(
    string Tpl, string Name, string? IconUrl, double Count, IReadOnlyList<string> Categories) : CatalogReward;

public sealed record AssortUnlockReward(
    string TraderId, string? Tpl, string? Name, string? IconUrl, int LoyaltyLevel, IReadOnlyList<string> Categories) : CatalogReward;

public sealed record ProductionReward(int AreaType, string? Tpl, string? Name, string? IconUrl) : CatalogReward;

public sealed record TraderUnlockReward(string TraderId) : CatalogReward;

public sealed record TraderStandingReward(string TraderId, double Value) : CatalogReward;

public sealed record ExperienceReward(double Value) : CatalogReward;

public sealed record SkillReward(string Skill, double Value) : CatalogReward;

/// <summary>Name 은 로케일의 업적 이름. 없으면 null 이고 화면은 ID 를 쓴다.</summary>
public sealed record AchievementReward(string AchievementId, string? Name = null) : CatalogReward;

/// <summary>Name 은 주는 것의 이름(은신처 꾸미기 이름, 대화가 열리는 상인). 모르면 null.</summary>
public sealed record OtherReward(string RewardType, string? Name = null) : CatalogReward;
