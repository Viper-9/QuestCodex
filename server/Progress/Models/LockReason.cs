using System.Text.Json.Serialization;

namespace QuestCodex.Progress.Models;

[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(QuestLockReason), "quest")]
[JsonDerivedType(typeof(LevelLockReason), "level")]
[JsonDerivedType(typeof(TraderLoyaltyLockReason), "traderLoyalty")]
[JsonDerivedType(typeof(TraderStandingLockReason), "traderStanding")]
[JsonDerivedType(typeof(FactionLockReason), "faction")]
[JsonDerivedType(typeof(QuestGroupLockReason), "questGroup")]
[JsonDerivedType(typeof(TraderTalkLockReason), "traderTalk")]
[JsonDerivedType(typeof(TraderLockedLockReason), "traderLocked")]
[JsonDerivedType(typeof(PrestigeLockReason), "prestige")]
[JsonDerivedType(typeof(OtherLockReason), "other")]
public abstract record LockReason;

public sealed record QuestLockReason(string QuestId, IReadOnlyList<string> NeedStatuses, string CurrentStatus) : LockReason;
public sealed record LevelLockReason(double Need, string Compare, double Current) : LockReason;
public sealed record TraderLoyaltyLockReason(string TraderId, double Need, string Compare, double Current) : LockReason;
public sealed record TraderStandingLockReason(string TraderId, double Need, string Compare, double Current) : LockReason;
public sealed record FactionLockReason(string Need) : LockReason;
/// <summary>그 상인의 그 등급 퀘스트를 Need 개 완료해야 하는데 지금 Current 개.</summary>
public sealed record QuestGroupLockReason(string TraderId, int Tier, double Need, string Compare, double Current) : LockReason;
public sealed record TraderTalkLockReason(string TraderId) : LockReason;
/// <summary>퀘스트를 주는 상인이 아직 해금되지 않았다. 시작 조건이 아니라 프로필의 상인 상태에서 온다.</summary>
public sealed record TraderLockedLockReason(string TraderId) : LockReason;
public sealed record PrestigeLockReason(double Need, string Compare, double Current) : LockReason;
/// <summary>시작 조건의 Text·TargetName 을 그대로 옮긴다 — 행 요약에 잠김 사유만으로 문구를 만들 수 있게</summary>
public sealed record OtherLockReason(string ConditionType, string Text = "", string? TargetName = null) : LockReason;
