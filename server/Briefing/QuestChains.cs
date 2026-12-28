using QuestCodex.Catalog.Models;
using CatalogModel = QuestCodex.Catalog.Models.Catalog;

namespace QuestCodex.Briefing;

// 목표 퀘스트를 열려면 끝내야 하는 퀘스트를 모은다. 웹 카파 트래커 kappaGraph(web/src/progress/kappa.ts)의 ids 와 같은 규칙이다.
// Success 를 요구하는 퀘스트 조건만 거꾸로 끝까지 따라가고, 목표 자신과 카탈로그에 없는 퀘스트는 뺀다.
public static class QuestChains
{
    // 등대지기를 처음 만나는 퀘스트. 등대지기를 여는 퀘스트(4.1 은 Knock-Knock, 5.0 은 The Other Side)를 바로 앞에 요구한다.
    // 등대지기의 첫 퀘스트 Information Source 는 5.0 에서 시작 조건이 비어 기준으로 쓸 수 없다.
    public const string GettingAcquaintedId = "625d700cc48e6c62a440fab5";

    public static IReadOnlySet<string> PrerequisitesOf(CatalogModel catalog, string goalId)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        if (!catalog.Quests.TryGetValue(goalId, out var goal)) return ids;

        var stack = new Stack<string>(SuccessRequirements(goal));
        while (stack.TryPop(out var id))
        {
            if (id == goalId || ids.Contains(id) || !catalog.Quests.TryGetValue(id, out var q)) continue;
            ids.Add(id);
            foreach (var r in SuccessRequirements(q)) stack.Push(r);
        }
        return ids;
    }

    private static IEnumerable<string> SuccessRequirements(CatalogQuest q)
        => q.Requirements.OfType<QuestRequirement>().Where(r => r.NeedStatuses.Contains("Success")).Select(r => r.QuestId);
}
