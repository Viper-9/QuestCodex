using QuestCodex.Catalog.Models;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Eft.Quests;

namespace QuestCodex.Catalog.Requirements;

/// <summary>
/// SPT 5.0 의 시작 조건 GlobalVariableValue 를 읽는 데 필요한 표. 조건의 target 은 변수 하나이거나 변수 묶음이고, 묶음의 값은 속한 변수의 합이다.
/// </summary>
/// <param name="Groups">변수 묶음 → 속한 변수(variableGroups.json)</param>
/// <param name="GroupQuests">변수 묶음 → 완료하면 변수를 켜는 퀘스트 → 그 변수(questVariables.json)</param>
/// <param name="TalkVariables">상인과의 대화가 프로필에 저장하는 변수(dialogue.json)</param>
public sealed record StartVariables(
    IReadOnlyDictionary<string, IReadOnlyList<string>> Groups,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> GroupQuests,
    IReadOnlySet<string> TalkVariables)
{
    public const string ConditionType = "GlobalVariableValue";

    public static StartVariables From(IEnumerable<VariableGroupData> groups, IEnumerable<QuestVariableGroup> questGroups, TraderDialogs dialogs)
        => new(
            groups.GroupBy(g => g.Id.ToString()).ToDictionary(
                g => g.Key, g => (IReadOnlyList<string>)g.First().Variables.Select(v => v.ToString()).ToList(), StringComparer.Ordinal),
            questGroups.GroupBy(g => g.Id.ToString()).ToDictionary(
                g => g.Key,
                g => (IReadOnlyDictionary<string, string>)g.First().Quests.ToDictionary(kv => kv.Key.ToString(), kv => kv.Value.ToString(), StringComparer.Ordinal),
                StringComparer.Ordinal),
            dialogs.Elements
                .SelectMany(e => e.Lines)
                .SelectMany(l => l.Actions)
                .Where(a => a is { Type: "SetVariable", SaveScope: "Profile", VariableId: not null })
                .Select(a => a.VariableId!.Value.ToString())
                .ToHashSet(StringComparer.Ordinal));

    /// <summary>대화가 값을 직접 정하는 변수를 보는 조건. 그 값은 대화가 어디까지 갔는지라 횟수로 보여 주면 안 된다.</summary>
    public bool IsSetByTalk(QuestCondition c)
        => c.ConditionType == ConditionType && RequirementParser.TargetOf(c) is { } target && TalkVariables.Contains(target);

    /// <summary>GlobalVariableValue 조건 → 묶음 · 상인과 대화 · (무엇이 켜는지 모르면) other. 대상이 없으면 null.</summary>
    public Requirement? Parse(QuestCondition c, Quest quest, IReadOnlyDictionary<MongoId, Quest> quests, IReadOnlySet<string> hidden)
    {
        if (RequirementParser.TargetOf(c) is not { } target) return null;
        var variable = new VariableCondition(Groups.GetValueOrDefault(target) ?? [target], c.Value ?? 0, c.CompareMethod ?? RequirementParser.DefaultCompare);

        if (GroupQuests.TryGetValue(target, out var members) && GroupOf(members, quest.Id.ToString(), quests, hidden) is { } group)
        {
            return new QuestGroupRequirement(group.TraderId, group.Tier, variable.Value, variable.Compare, group.Quests) { Variable = variable };
        }

        return TalkVariables.Contains(target)
            ? new TraderTalkRequirement(quest.TraderId.ToString()) { Variable = variable }
            : new OtherRequirement(ConditionType, "") { Variable = variable };
    }

    /// <summary>
    /// 묶음을 "이 상인의 이 등급 퀘스트" 로 말할 수 있을 때만 값을 준다. 변수를 같이 쓰는 퀘스트(진영별 짝 등)는 둘 다 끝내도 1개라 한 칸으로 묶고,
    /// 조건을 가진 퀘스트 자신이 든 칸은 뺀다.
    /// </summary>
    private static (string TraderId, int Tier, IReadOnlyList<IReadOnlyList<string>> Quests)? GroupOf(
        IReadOnlyDictionary<string, string> members, string self, IReadOnlyDictionary<MongoId, Quest> quests, IReadOnlySet<string> hidden)
    {
        var shown = members
            .Where(kv => !hidden.Contains(kv.Key) && quests.ContainsKey(new MongoId(kv.Key)))
            .Select(kv => (Id: kv.Key, Variable: kv.Value, Quest: quests[new MongoId(kv.Key)]))
            .OrderBy(x => x.Id, StringComparer.Ordinal)
            .ToList();
        var owners = shown.Select(x => (Trader: x.Quest.TraderId.ToString(), Tier: x.Quest.TierAccessory ?? 0)).Distinct().ToList();
        if (owners is not [{ Tier: > 0 } owner]) return null;

        var slots = shown
            .GroupBy(x => x.Variable, StringComparer.Ordinal)
            .Select(g => (IReadOnlyList<string>)g.Select(x => x.Id).ToList())
            .Where(slot => !slot.Contains(self))
            .ToList();
        return (owner.Trader, owner.Tier, slots);
    }
}
