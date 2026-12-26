using QuestCodex.Catalog.Models;
using QuestCodex.Progress.Models;
using SPTarkov.Server.Core.Extensions;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Enums;

namespace QuestCodex.Progress;

/// <summary>
/// 캐시된 카탈로그 + 메모리 프로필 → 프로필 진행 상태. 순수 함수, 캐시 없음.
/// </summary>
public static class ProgressBuilder
{
    private const string Locked = nameof(QuestStatusEnum.Locked);

    public static ProfileProgress Build(QuestCodex.Catalog.Models.Catalog catalog, PmcData pmc, string profileId, bool isActive)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(pmc);

        var warnings = new List<CatalogWarning>();
        var statusById = new Dictionary<string, SPTarkov.Server.Core.Models.Eft.Common.Tables.QuestStatus>(StringComparer.Ordinal);
        foreach (var entry in pmc.Quests ?? [])
        {
            var qid = entry.QId.ToString();
            // 숨긴 퀘스트도 보이는 퀘스트의 선행 조건으로 쓰이므로 상태는 기억한다.
            if (catalog.Quests.ContainsKey(qid) || catalog.HiddenQuestIds.Contains(qid)) statusById[qid] = entry;
            else warnings.Add(new CatalogWarning(qid, WarningCodes.OrphanQuest, "profile has a quest that is not in the catalog"));
        }

        var counters = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var kv in pmc.TaskConditionCounters ?? [])
        {
            counters[(kv.Value.Id ?? kv.Key).ToString()] = kv.Value.Value ?? 0;
        }

        var level = pmc.Info?.Level;
        var side = pmc.Info?.Side;

        var quests = new SortedDictionary<string, QuestProgress>(StringComparer.Ordinal);
        var stats = new SortedDictionary<string, TraderStats>(StringComparer.Ordinal);
        foreach (var traderId in catalog.Traders.Keys) stats[traderId] = new TraderStats();

        foreach (var cq in catalog.Quests.Values)
        {
            var status = StatusOf(cq.Id, statusById);
            statusById.TryGetValue(cq.Id, out var entry);

            // 게임은 상인이 잠겨 있어도 조건을 채운 퀘스트를 AvailableForStart 로 저장한다. 받으러 갈 수 없으니 잠김이다.
            var traderLocked = IsTraderLocked(catalog, pmc, cq.TraderId);
            if (traderLocked && status == nameof(QuestStatusEnum.AvailableForStart)) status = Locked;

            var lockReasons = status == Locked ? LockReasons(cq, statusById, pmc, level ?? 0, side, traderLocked) : [];
            var finished = status is nameof(QuestStatusEnum.Success) or nameof(QuestStatusEnum.Fail);
            var objectives = new SortedDictionary<string, ObjectiveProgress>(StringComparer.Ordinal);
            SortedDictionary<string, string>? steps = null;
            foreach (var o in cq.Objectives)
            {
                // 스토리 챕터의 목표는 그 목표가 속한 단계(하위 퀘스트)의 항목으로 판정한다. 실패한 단계는 고르지 않은 갈래라 완료가 아니다.
                var source = entry;
                var closed = finished;
                if (o.Step is { } step)
                {
                    source = statusById.GetValueOrDefault(step.QuestId);
                    closed = source?.Status == QuestStatusEnum.Success;
                    (steps ??= new(StringComparer.Ordinal))[step.QuestId] = StatusOf(step.QuestId, statusById);
                }

                var current = counters.GetValueOrDefault(o.ConditionId, 0);
                // 카운터가 없는 목표(설치·방문 등)는 완료가 퀘스트 항목의 completedConditions 에만 기록된다
                var marked = source?.CompletedConditions?.Contains(o.ConditionId) == true;
                if (marked && o.TargetCount is { } goal) current = Math.Max(current, goal);
                var done = closed || marked || (o.TargetCount is { } target && current >= target);
                objectives[o.ConditionId] = new ObjectiveProgress(current, o.TargetCount, done);
            }

            quests[cq.Id] = new QuestProgress(
                status,
                entry is { StartTime: > 0 } ? DateTimeOffset.FromUnixTimeSeconds((long)entry.StartTime) : null,
                FinishTimeOf(entry),
                lockReasons,
                objectives) { Steps = steps };

            if (!stats.TryGetValue(cq.TraderId, out var ts))
            {
                ts = new TraderStats();
                stats[cq.TraderId] = ts;
            }

            ts.Total++;
            switch (status)
            {
                case nameof(QuestStatusEnum.Success): ts.Success++; break;
                case nameof(QuestStatusEnum.Started): ts.Started++; break;
                case nameof(QuestStatusEnum.AvailableForStart): ts.AvailableForStart++; break;
                case Locked: ts.Locked++; break;
                default: ts.Other++; break;
            }
        }

        return new ProfileProgress(
            profileId,
            pmc.Info?.Nickname ?? profileId,
            level,
            side,
            isActive,
            quests,
            stats,
            InventoryCounter.Count(pmc.Inventory, QuestItemTpls(catalog)),
            warnings);
    }

    /// <summary>제출·설치 목표에 나오는 아이템(대체 아이템 포함). 퀘스트 상태와 무관하게 전부.</summary>
    private static HashSet<string> QuestItemTpls(QuestCodex.Catalog.Models.Catalog catalog)
        => catalog.Quests.Values
            .SelectMany(q => q.Objectives)
            .SelectMany(o => o.Prep?.Item?.Items ?? [])
            .Select(i => i.Tpl)
            .ToHashSet(StringComparer.Ordinal);

    /// <summary>CompareMethod 해석. 모르는 연산자는 >= 로 간주.</summary>
    public static bool Compare(double current, string op, double need) => op switch
    {
        ">" => current > need,
        "<=" => current <= need,
        "<" => current < need,
        "=" or "==" => Math.Abs(current - need) < 1e-9,
        _ => current >= need,
    };

    private static string StatusOf(string questId, Dictionary<string, SPTarkov.Server.Core.Models.Eft.Common.Tables.QuestStatus> statusById)
        => statusById.TryGetValue(questId, out var e) ? e.Status.ToString() : Locked;

    private static DateTimeOffset? FinishTimeOf(SPTarkov.Server.Core.Models.Eft.Common.Tables.QuestStatus? entry)
    {
        if (entry?.StatusTimers is null) return null;
        foreach (var s in new[] { QuestStatusEnum.Success, QuestStatusEnum.Fail })
        {
            if (entry.StatusTimers.TryGetValue(s, out var t) && t > 0) return DateTimeOffset.FromUnixTimeSeconds((long)t);
        }

        return null;
    }

    private static List<LockReason> LockReasons(
        CatalogQuest cq,
        Dictionary<string, SPTarkov.Server.Core.Models.Eft.Common.Tables.QuestStatus> statusById,
        PmcData pmc,
        int level,
        string? side,
        bool traderLocked)
    {
        if (cq.FactionOnly is not null && !string.Equals(cq.FactionOnly, side, StringComparison.OrdinalIgnoreCase))
        {
            return [new FactionLockReason(cq.FactionOnly)];
        }

        var reasons = new List<LockReason>();
        if (traderLocked) reasons.Add(new TraderLockedLockReason(cq.TraderId));
        foreach (var req in cq.Requirements)
        {
            switch (req)
            {
                case QuestRequirement q:
                {
                    var current = StatusOf(q.QuestId, statusById);
                    if (!q.NeedStatuses.Contains(current)) reasons.Add(new QuestLockReason(q.QuestId, q.NeedStatuses, current));
                    break;
                }
                case LevelRequirement l:
                    if (!Compare(level, l.Compare, l.Value)) reasons.Add(new LevelLockReason(l.Value, l.Compare, level));
                    break;
                case PrestigeRequirement p:
                {
                    var current = pmc.Info?.GetPrestigeLevel("pve") ?? 0;   // SPT 가 시작 조건을 볼 때 쓰는 값
                    if (!Compare(current, p.Compare, p.Value)) reasons.Add(new PrestigeLockReason(p.Value, p.Compare, current));
                    break;
                }
                case TraderLoyaltyRequirement tl:
                {
                    var current = TraderInfoOf(pmc, tl.TraderId)?.LoyaltyLevel ?? 0;
                    if (!Compare(current, tl.Compare, tl.Value)) reasons.Add(new TraderLoyaltyLockReason(tl.TraderId, tl.Value, tl.Compare, current));
                    break;
                }
                case TraderStandingRequirement tsr:
                {
                    var current = TraderInfoOf(pmc, tsr.TraderId)?.Standing ?? 0;
                    if (!Compare(current, tsr.Compare, tsr.Value)) reasons.Add(new TraderStandingLockReason(tsr.TraderId, tsr.Value, tsr.Compare, current));
                    break;
                }
                case QuestGroupRequirement g:
                {
                    var current = VariableValue(pmc, g.Variable);
                    if (!Compare(current, g.Compare, g.Value)) reasons.Add(new QuestGroupLockReason(g.TraderId, g.Tier, g.Value, g.Compare, current));
                    break;
                }
                case TraderTalkRequirement talk:
                    if (!Met(pmc, talk.Variable)) reasons.Add(new TraderTalkLockReason(talk.TraderId));
                    break;
                case OtherRequirement { Variable: { } variable } when Met(pmc, variable):
                    break;
                case OtherRequirement o:
                    reasons.Add(new OtherLockReason(o.ConditionType, o.Text, o.TargetName));
                    break;
            }
        }

        return reasons;
    }

    /// <summary>SPT 의 MainStoryChapterHelper.GetVariableValue 와 같은 계산. 퀘스트를 직접 세면 변수를 같이 쓰는 퀘스트에서 어긋난다.</summary>
    private static double VariableValue(PmcData pmc, VariableCondition v)
        => pmc.Variables is not { } values ? 0
            : v.Ids.Sum(id => MongoId.IsValidMongoId(id) ? values.GetValueOrDefault(new MongoId(id)) : 0);

    private static bool Met(PmcData pmc, VariableCondition v) => Compare(VariableValue(pmc, v), v.Compare, v.Value);

    private static bool IsTraderLocked(QuestCodex.Catalog.Models.Catalog catalog, PmcData pmc, string traderId)
        => TraderInfoOf(pmc, traderId)?.Unlocked == false
           && !(catalog.Traders.TryGetValue(traderId, out var trader) && trader.MetInRaid);

    private static SPTarkov.Server.Core.Models.Eft.Common.Tables.TraderInfo? TraderInfoOf(PmcData pmc, string traderId)
    {
        if (pmc.TradersInfo is null || !MongoId.IsValidMongoId(traderId)) return null;
        return pmc.TradersInfo.TryGetValue(new MongoId(traderId), out var info) ? info : null;
    }
}
