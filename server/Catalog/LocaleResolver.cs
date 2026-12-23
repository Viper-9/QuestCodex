namespace QuestCodex.Catalog;

/// <summary>
/// 요청 언어 → en → 원문 순서로 텍스트를 찾는다. 폴백 여부를 호출자에게 알린다.
/// own·ownFallback 은 퀘스트가 직접 들고 있는 문구(quest.localization)로, 같은 언어의 전역 로케일보다 먼저 본다(게임과 같은 순서).
/// </summary>
public sealed class LocaleResolver(
    IReadOnlyDictionary<string, string> locale,
    IReadOnlyDictionary<string, string> fallback,
    IReadOnlyDictionary<string, string>? own = null,
    IReadOnlyDictionary<string, string>? ownFallback = null)
{
    /// <summary>퀘스트 자체 문구를 얹은 해석기. SPT 5.0 바닐라의 목표 문구·설명은 여기에만 있고, 모드 퀘스트는 대개 전역 로케일을 쓴다.</summary>
    public LocaleResolver ForQuest(Dictionary<string, Dictionary<string, string>>? localization, string lang, string fallbackLang)
        => localization is null
            ? this
            : new(locale, fallback, localization.GetValueOrDefault(lang), localization.GetValueOrDefault(fallbackLang));

    private string? Requested(string key) => Find(own, key) ?? Find(locale, key);

    private string? Fallback(string key) => Find(ownFallback, key) ?? Find(fallback, key);

    private static string? Find(IReadOnlyDictionary<string, string>? table, string key)
        => table is not null && table.TryGetValue(key, out var text) && !string.IsNullOrWhiteSpace(text) ? text : null;

    public string Resolve(string key, string fallbackText, out bool fellBack)
    {
        var text = Requested(key);
        fellBack = text is null;
        return text ?? Fallback(key) ?? fallbackText;
    }

    /// <summary>
    /// 후보 키를 순서대로 — 요청 언어에서 전부 먼저 찾고, 없으면 en 에서 같은 순서로. 빈 키·중복은 건너뛴다.
    /// fellBack 은 요청 언어에 어느 키도 없었다는 뜻이다.
    /// </summary>
    public string Resolve(IEnumerable<string?> keys, string fallbackText, out bool fellBack)
    {
        var candidates = keys.Where(k => !string.IsNullOrWhiteSpace(k)).Select(k => k!).Distinct(StringComparer.Ordinal).ToList();
        foreach (var key in candidates)
        {
            if (Requested(key) is not { } text) continue;
            fellBack = false;
            return text;
        }

        fellBack = true;
        foreach (var key in candidates)
        {
            if (Fallback(key) is { } text) return text;
        }

        return fallbackText;
    }

    /// <summary>키가 어느 로케일에도 없을 때 null. 폴백 텍스트가 없는 선택 필드용.</summary>
    public string? TryResolve(string key) => Requested(key) ?? Fallback(key);
}
