using System.Globalization;
using System.Text.RegularExpressions;
using QuestCodex.Catalog.Locations;
using QuestCodex.Catalog.Models;
using QuestCodex.Catalog.Prep;
using QuestCodex.Catalog.Requirements;
using QuestCodex.Catalog.Rewards;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;

namespace QuestCodex.Catalog;

/// <summary>
/// CatalogInput → Catalog. 순수 함수. 퀘스트 하나가 실패해도 그 퀘스트만 빼고 계속한다.
/// </summary>
public static class CatalogBuilder
{
    /// <summary>
    /// SPT 5.0 동봉 상인. Prapor, Therapist, Fence, Skier, Peacekeeper, Mechanic, Ragman, Jaeger, Lightkeeper, BTR, Ref, Storyteller,
    /// 그리고 5.0 의 스토리용 trader_player, Mr. Kerman, Voevoda, Taran, Radio station, Survivor.
    /// </summary>
    public static readonly IReadOnlySet<string> VanillaTraderIds = new HashSet<string>(StringComparer.Ordinal)
    {
        "54cb50c76803fa8b248b4571", "54cb57776803fa99248b456e", "579dc571d53a0658a154fbec", "58330581ace78e27b8b10cee",
        "5935c25fb3acc3127c3d8cd9", "5a7c2eca46aef81a7ca2145d", "5ac3b934156ae10c4430e83c", "5c0647fdd443bc2504c2d371",
        "638f541a29ffd1183d187f57", "656f0f98d80a697f855d34b1", "6617beeaa9cfa777ca915b7c", "6864e812f9fe664cb8b8e152",
        "67f7af56c117b6140af2a607", "688246518448b05efd61d461", "688246958448b05efd61d462", "68fe15910f29ba3fdbba9d54",
        "68fe15990f29ba3fdbba9d55", "69e0d6cc77b63940375b9173",
    };

    /// <summary>LocaleResolver 의 폴백 언어. CatalogInput.FallbackLocale 과 같은 언어다.</summary>
    private const string FallbackLang = "en";

    public static readonly string[] RewardIndexKeys =
        ["weapon", "armor", "headwear", "rig", "backpack", "key", "ammo", "assortUnlock", "production", "traderUnlock"];

    public static Models.Catalog Build(CatalogInput input, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(input);

        var warnings = new List<CatalogWarning>();
        var locale = new LocaleResolver(input.Locale, input.FallbackLocale);
        var categorizer = new ItemCategorizer(input.Items);
        var rewardParser = new RewardParser(categorizer, locale, input.Items);
        var prepParser = new PrepParser(locale, rewardParser.NameOf, tpl =>
            MongoId.IsValidMongoId(tpl) && input.Items.TryGetValue(new MongoId(tpl), out var t) && t.Parent != default ? t.Parent.ToString() : null);
        var empty = new PointTableBuilder().Build();
        var locationResolver = new LocationResolver(
            input.QuestZones ?? empty, input.QuestItemSpawns ?? empty, input.LocationKeys ?? new Dictionary<string, string>(), input.Items,
            input.QuestZoneAreas);

        if (input.VanillaQuestIds is null)
        {
            warnings.Add(new CatalogWarning(null, WarningCodes.VanillaSnapshotMissing, "Data/vanilla-quest-ids.json not loaded; isVanilla is false for all quests"));
        }
        else if (input.VanillaSnapshotSptVersion is not null && input.VanillaSnapshotSptVersion != input.SptVersion)
        {
            warnings.Add(new CatalogWarning(null, WarningCodes.VanillaSnapshotMismatch, $"snapshot {input.VanillaSnapshotSptVersion} vs server {input.SptVersion}"));
        }

        if (input.QuestZoneSnapshotMissing)
        {
            warnings.Add(new CatalogWarning(null, WarningCodes.QuestZoneSnapshotMissing, "Data/quest-zones.json not loaded; only mod zones and quest items have locations"));
        }

        warnings.AddRange(input.ModQuestScanWarnings ?? []);

        var traders = new SortedDictionary<string, CatalogTrader>(StringComparer.Ordinal);
        foreach (var kv in input.Traders)
        {
            traders[kv.Key] = BuildTrader(kv.Key, kv.Value, locale, input.AvatarIsServable);
        }

        var hidden = HiddenQuestIds(input);
        var quests = new SortedDictionary<string, CatalogQuest>(StringComparer.Ordinal);
        foreach (var kv in input.Quests)
        {
            var questId = kv.Key.ToString();
            if (hidden.Contains(questId)) continue;
            try
            {
                quests[questId] = BuildQuest(questId, kv.Value, input, locale.ForQuest(kv.Value.Localization, input.Lang, FallbackLang), hidden, rewardParser, prepParser, locationResolver, traders, warnings);
            }
            catch (Exception ex)
            {
                warnings.Add(new CatalogWarning(questId, WarningCodes.BuildFailed, $"{ex.GetType().Name}: {ex.Message}"));
            }
        }

        LinkUnlocksAndTags(quests);

        var rewardIndex = BuildRewardIndex(quests);

        var (itemCategories, itemCategoryOf) = BuildItemCategories(quests, input);
        var lockedDoors = BuildLockedDoors(input.LockedDoors, rewardParser.NameOf);
        var exits = ExitBuilder.Build(input.ExitPositions, input.LocationExits, locale, rewardParser.NameOf, warnings);

        var lootSources = BuildLootSources(quests, input.LootSources, rewardParser.NameOf);

        return new Models.Catalog(input.SptVersion, input.ModVersion, now, input.Lang, traders, quests, rewardIndex, warnings, itemCategories, itemCategoryOf, lockedDoors,
            exits, lootSources, BossSpawnBuilder.Build(input.LocationBosses)) 
        {
            HiddenQuestIds = hidden,
            HiddenQuests = HiddenReferences(quests, hidden),
        };
    }

    /// <summary>Catalog.HiddenQuests. 목표가 보이는 챕터 단계는 챕터 이름과 번호로 부를 수 있어 뺀다.</summary>
    private static List<string> HiddenReferences(SortedDictionary<string, CatalogQuest> quests, HashSet<string> hidden)
    {
        var shownSteps = quests.Values.SelectMany(q => q.Objectives).Select(o => o.Step?.QuestId).OfType<string>().ToHashSet(StringComparer.Ordinal);
        return quests.Values.SelectMany(q => q.Prerequisites.Concat(q.FailsWhen.Select(f => f.QuestId)))
            .Where(id => hidden.Contains(id) && !shownSteps.Contains(id))
            .Distinct().Order(StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// 이름이 비어 있는 바닐라 퀘스트. SPT 5.0 에는 스토리 진행을 계산하는 내부 퀘스트가 이런 모양으로 들어 있고 게임에도 이름으로 나오지 않는다.
    /// notDisplayedQuest 로는 가를 수 없다(내부 퀘스트 다수가 false, Knock-Knock 은 true). 언어마다 목록이 달라지지 않게 en 이름으로 판단한다.
    /// 모드 퀘스트는 번역을 빼먹은 것일 수 있어 숨기지 않는다.
    /// 스토리 챕터의 단계는 이름이 있어도(티켓 2개) 챕터 안에서 보이므로 숨긴다.
    /// </summary>
    private static HashSet<string> HiddenQuestIds(CatalogInput input)
    {
        var hidden = new HashSet<string>(StoryChapters.StepIds(input), StringComparer.Ordinal);
        if (input.VanillaQuestIds is not { } vanilla) return hidden;

        var en = new LocaleResolver(input.FallbackLocale, input.FallbackLocale);
        foreach (var (id, quest) in input.Quests)
        {
            var questId = id.ToString();
            if (!vanilla.Contains(questId)) continue;
            en.ForQuest(quest.Localization, FallbackLang, FallbackLang).Resolve([quest.Name, $"{questId} name"], "", out var unnamed);
            if (unnamed) hidden.Add(questId);
        }

        return hidden;
    }

    /// <summary>카파 트래커의 Collector — 제출 아이템 출처를 이 퀘스트의 것만 싣는다</summary>
    public const string CollectorId = "5c51aac186f77432ea65c552";

    /// <summary>Collector 제출 아이템(대체 tpl 포함)의 출처에 컨테이너 이름을 붙인다. 이름은 보상 아이템과 같은 규칙.</summary>
    private static SortedDictionary<string, LootSource> BuildLootSources(
        IReadOnlyDictionary<string, CatalogQuest> quests, IReadOnlyDictionary<string, Loot.RawLootSource>? raw, Func<string, string> nameOf)
    {
        var result = new SortedDictionary<string, LootSource>(StringComparer.Ordinal);
        if (raw is null || !quests.TryGetValue(CollectorId, out var collector)) return result;
        var tpls = collector.Objectives
            .Where(o => o.Prep?.Item is { Action: "handover" })
            .SelectMany(o => o.Prep!.Item!.Items.Select(i => i.Tpl));
        foreach (var tpl in tpls)
        {
            if (result.ContainsKey(tpl) || !raw.TryGetValue(tpl, out var source)) continue;
            // 게임에서 이름이 같은 컨테이너 종류(재킷·땅에 묻힌 통 등 tpl 여러 개)는 한 줄로 — 확률이 큰 쪽을 남긴다
            var containers = source.Containers
                .Select(c => new LootContainer(c.ContainerTpl, nameOf(c.ContainerTpl), Math.Round(c.Chance, 5)))
                .GroupBy(c => c.Name, StringComparer.Ordinal)
                .Select(g => g.MaxBy(c => c.Chance)!)
                .OrderByDescending(c => c.Chance).ThenBy(c => c.Name, StringComparer.Ordinal)
                .ToList();
            result[tpl] = new LootSource(containers, source.Bots);
        }

        return result;
    }

    /// <summary>스냅샷 문에 열쇠 이름을 붙인다. 이름은 보상 아이템과 같은 규칙(로케일 → 템플릿 이름 → tpl).</summary>
    private static SortedDictionary<string, List<LockedDoor>> BuildLockedDoors(
        IReadOnlyDictionary<string, IReadOnlyList<SnapshotDoor>>? doors, Func<string, string> nameOf)
    {
        var result = new SortedDictionary<string, List<LockedDoor>>(StringComparer.Ordinal);
        foreach (var (map, list) in doors ?? new Dictionary<string, IReadOnlyList<SnapshotDoor>>())
        {
            result[map] = list
                .Select(d => new LockedDoor(d.KeyTpl, d.KeyTpl.Length == 0 ? "" : nameOf(d.KeyTpl), KindOf(d.Type), d.Position, d.Code))
                .ToList();
        }

        return result;
    }

    private static string KindOf(string type) => type switch
    {
        "KeycardDoor" => "keycard",
        "Keypad" => "keypad",
        "Explosive" => "explosive",
        "Hatch" => "hatch",
        _ => "door",
    };

    /// <summary>
    /// 핸드북 최상위 카테고리의 표시 순서. 무기, 무기 부품, 탄약, 장비, 방탄판, 의료품, 식량, 물물교환, 정보, 열쇠, 지도, 특수 장비, 퀘스트 아이템, 화폐.
    /// 여기 없는 카테고리(모드)는 뒤에 Id 순으로 붙는다.
    /// </summary>
    public static readonly string[] ItemCategoryOrder =
    [
        "5b5f78dc86f77409407a7f8e", "5b5f71a686f77447ed5636ab", "5b47574386f77428ca22b346", "5b47574386f77428ca22b33f",
        "6564b96a189fe36f356d177c", "5b47574386f77428ca22b344", "5b47574386f77428ca22b340", "5b47574386f77428ca22b33e",
        "5b47574386f77428ca22b341", "5b47574386f77428ca22b342", "5b47574386f77428ca22b343", "5b47574386f77428ca22b345",
        "5b619f1a86f77450a702a6f3", "5b5f78b786f77447ed5636af",
    ];

    /// <summary>제출·설치 아이템과 해금 보상(판매 해금·제작법) tpl 마다 핸드북 부모를 끝까지 따라 올라가 최상위 카테고리를 찾는다.</summary>
    private static (IReadOnlyList<CatalogItemCategory>, SortedDictionary<string, string>) BuildItemCategories(
        SortedDictionary<string, CatalogQuest> quests, CatalogInput input)
    {
        var categoryOf = new SortedDictionary<string, string>(StringComparer.Ordinal);
        if (input.HandbookCategories is not { } cats || input.HandbookItemParents is not { } parents) return ([], categoryOf);

        string? TopOf(string categoryId)
        {
            // 부모 고리가 꼬여 있어도 멈추도록 깊이를 제한한다.
            for (var depth = 0; depth < 32 && cats.TryGetValue(categoryId, out var c); depth++)
            {
                if (string.IsNullOrEmpty(c.ParentId)) return categoryId;
                categoryId = c.ParentId;
            }

            return null;
        }

        var unlockTpls = quests.Values
            .SelectMany(q => q.Rewards.Started.Concat(q.Rewards.Success).Concat(q.Rewards.Fail))
            .Select(r => r switch { AssortUnlockReward a => a.Tpl, ProductionReward p => p.Tpl, _ => null })
            .OfType<string>();
        var tpls = quests.Values
            .SelectMany(q => q.Objectives)
            .SelectMany(o => o.Prep?.Item?.Items ?? [])
            .Select(i => i.Tpl)
            .Concat(unlockTpls);
        foreach (var tpl in tpls)
        {
            if (categoryOf.ContainsKey(tpl) || !parents.TryGetValue(tpl, out var parent)) continue;
            if (TopOf(parent) is { } top) categoryOf[tpl] = top;
        }

        var order = ItemCategoryOrder.Select((id, i) => (id, i)).ToDictionary(x => x.id, x => x.i, StringComparer.Ordinal);
        var list = categoryOf.Values
            .Distinct(StringComparer.Ordinal)
            .OrderBy(id => order.GetValueOrDefault(id, int.MaxValue))
            .ThenBy(id => id, StringComparer.Ordinal)
            .Select(id => new CatalogItemCategory(id, cats[id].Icon is { Length: > 0 } icon && IsIconServable(icon, input) ? icon : null))
            .ToList();
        return (list, categoryOf);
    }

    private static bool IsIconServable(string url, CatalogInput input) =>
        !url.StartsWith("/files/", StringComparison.OrdinalIgnoreCase) || input.AvatarIsServable is not { } servable || servable(url);

    private static CatalogTrader BuildTrader(MongoId id, TraderBase tb, LocaleResolver locale, Func<string, bool>? avatarIsServable)
    {
        var name = locale.TryResolve($"{id} Nickname")
                   ?? (id.ToString() == StoryChapters.TraderId ? locale.TryResolve(StoryChapters.TraderNameKey) : null)
                   ?? (string.IsNullOrWhiteSpace(tb.Nickname) ? id.ToString() : tb.Nickname);
        var avatar = string.IsNullOrWhiteSpace(tb.Avatar) ? null : tb.Avatar;

        // SPT 4.1.5 Storyteller 처럼 base.json 이 존재하지 않는 이미지를 가리키는 경우가 있다. 그대로 내보내면
        // 프론트가 로드 실패 후에야 이니셜로 폴백하고, 그 사이 요청마다 서버에 "처리되지 않은 응답" 에러가 남는다.
        // 라우트 판정은 SPT 이미지 라우터가 하므로 "/files/" 로 시작하는 URL 에만 적용한다(모드의 외부 URL 은 그대로 둔다).
        if (avatar is not null && avatarIsServable is not null
            && avatar.StartsWith("/files/", StringComparison.OrdinalIgnoreCase) && !avatarIsServable(avatar))
        {
            avatar = null;
        }

        return new CatalogTrader(id, name, avatar, VanillaTraderIds.Contains(id)) { MetInRaid = tb.AvailableInRaid == true };
    }

    private static CatalogQuest BuildQuest(
        string questId,
        Quest quest,
        CatalogInput input,
        LocaleResolver locale,
        IReadOnlySet<string> hidden,
        RewardParser rewardParser,
        PrepParser prepParser,
        LocationResolver locationResolver,
        SortedDictionary<string, CatalogTrader> traders,
        List<CatalogWarning> warnings)
    {
        // 템플릿의 name/description 필드가 로케일 키다(게임 클라이언트와 같은 규칙). 바닐라는 "<id> name" 이라 같지만
        // Painter 모드는 "painter_1 name" 처럼 자기 키를 쓴다. 로케일 어디에도 없으면 모드가 적어 둔 QuestName, 그다음 ID.
        var name = locale.Resolve([quest.Name, $"{questId} name"], NonBlank(LegacyQuestName(quest)) ?? questId, out var nameFellBack);
        // 설명은 없으면 빈 문자열 — 스토리 챕터 10개는 게임 로케일에 설명이 없다. 화면은 설명 버튼을 끈다.
        var description = locale.Resolve([quest.Description, $"{questId} description"], "", out var descFellBack);
        if (nameFellBack || descFellBack)
        {
            warnings.Add(new CatalogWarning(questId, WarningCodes.MissingLocale, $"name/description missing in '{input.Lang}'"));
        }

        var traderId = quest.TraderId.ToString();
        if (!traders.ContainsKey(traderId))
        {
            traders[traderId] = new CatalogTrader(traderId, $"Unknown ({traderId})", null, false);
            warnings.Add(new CatalogWarning(questId, WarningCodes.UnknownTrader, $"trader {traderId} not in trader table"));
        }

        var factionOnly = input.BearOnly.Contains(quest.Id) ? "bear"
            : input.UsecOnly.Contains(quest.Id) ? "usec"
            : null;

        var requirements = (quest.Conditions.AvailableForStart ?? [])
            .Select(c => (c.ConditionType == StartVariables.ConditionType ? input.StartVariables?.Parse(c, quest, input.Quests, hidden) : null)
                         ?? RequirementParser.Parse(c, locale, input.Quests, warnings, questId))
            // 숨긴 퀘스트는 카탈로그에 없으니 화면이 이름을 찾지 못한다. 없는 퀘스트처럼 표시하되 데이터 오류는 아니므로 경고하지 않는다.
            .Select(r => r is QuestRequirement q && hidden.Contains(q.QuestId) ? q with { Resolved = false } : r)
            .ToList();
        AddTierLoyalty(requirements, traderId, quest.TierAccessory ?? 0);

        var prerequisites = requirements.OfType<QuestRequirement>().Select(r => r.QuestId).Distinct().ToList();
        var minLevel = requirements.OfType<LevelRequirement>().Select(r => (int?)Math.Round(r.Value)).Min();

        List<Objective> ObjectivesOf(IEnumerable<QuestCondition> conditions, string? location, LocaleResolver texts)
        {
            var questMap = locationResolver.QuestMap(location);
            var enemyNames = new EnemyNames(texts, input.Lang);
            return conditions
                .Select(c => BuildObjective(c, input.StartVariables, texts, warnings, questId) with
                {
                    Prep = prepParser.Parse(c),
                    Locations = locationResolver.Resolve(c, questMap, warnings, questId),
                    VisibleAfter = VisibleAfterOf(c),
                    Enemies = EnemyParser.Parse(c, enemyNames),
                })
                .ToList();
        }

        var finish = quest.Conditions.AvailableForFinish ?? [];
        var objectives = input.StoryChapterIds?.Contains(questId) == true
            ? ChapterObjectives(finish, input, locale, ObjectivesOf)
            // 문구 없는 내부 변수는 게임에도 안 보이는 계산용 목표다
            : ObjectivesOf(finish.Where(c => c.ConditionType != StartVariables.ConditionType || locale.TryResolve(c.Id.ToString()) is not null), quest.Location, locale);

        var rewards = new QuestRewards(
            ParseRewards(quest, "Started", rewardParser, warnings, questId),
            ParseRewards(quest, "Success", rewardParser, warnings, questId),
            ParseRewards(quest, "Fail", rewardParser, warnings, questId));

        var isVanilla = input.VanillaQuestIds?.Contains(questId) ?? false;
        return new CatalogQuest
        {
            Id = questId,
            Name = name,
            Description = description,
            TraderId = traderId,
            Side = quest.Side,
            FactionOnly = factionOnly,
            IsVanilla = isVanilla,
            ModName = isVanilla ? null : input.ModQuestOrigins?.GetValueOrDefault(questId),
            OverriddenBy = isVanilla ? input.ModQuestOrigins?.GetValueOrDefault(questId) : null,
            ImageUrl = string.IsNullOrWhiteSpace(quest.Image) ? null : quest.Image,
            MinLevel = minLevel,
            Location = ResolveLocation(quest.Location, locale),
            LocationKey = LocationKeyOf(quest.Location, input.LocationKeys),
            Requirements = requirements,
            Prerequisites = prerequisites,
            FailsWhen = ParseFailTriggers(quest),
            Objectives = objectives,
            Rewards = rewards,
        };
    }

    /// <summary>
    /// SPT 5.0 은 tierAccessory 가 2 이상이면 시작 조건에 없어도 상인 등급을 검사한다(QuestHelper). 빠져 있는 퀘스트가 많아
    /// 맨 앞에 채운다 — 등급이 모자라면 다른 조건보다 먼저 풀어야 한다.
    /// </summary>
    private static void AddTierLoyalty(List<Requirement> requirements, string traderId, int tier)
    {
        if (tier <= 1) return;
        var own = requirements.OfType<TraderLoyaltyRequirement>().Where(r => r.TraderId == traderId && r.Compare is ">=" or ">").ToList();
        if (own.Any(r => r.Value >= tier)) return;
        requirements.RemoveAll(own.Contains);
        requirements.Insert(0, new TraderLoyaltyRequirement(traderId, tier, ">="));
    }

    /// <summary>
    /// 스토리 챕터의 목표 = 단계(하위 퀘스트)들의 목표. 문구가 없는 목표는 게임에도 안 보이는 계산용이라 빼고, 남는 목표가 없는 단계는 번호를 쓰지 않는다.
    /// </summary>
    private static List<Objective> ChapterObjectives(
        IEnumerable<QuestCondition> finish, CatalogInput input, LocaleResolver locale,
        Func<IEnumerable<QuestCondition>, string?, LocaleResolver, List<Objective>> objectivesOf)
    {
        var objectives = new List<Objective>();
        var number = 0;
        foreach (var step in finish.Select(c => StoryChapters.StepOf(c, input.Quests)).OfType<Quest>())
        {
            var texts = locale.ForQuest(step.Localization, input.Lang, FallbackLang);
            var shown = (step.Conditions.AvailableForFinish ?? []).Where(c => texts.TryResolve(c.Id.ToString()) is not null).ToList();
            if (shown.Count == 0) continue;
            var info = new ObjectiveStep(step.Id.ToString(), ++number, LocationKeyOf(step.Location, input.LocationKeys))
            {
                Ending = StoryChapters.EndingRouteStarts.GetValueOrDefault(step.Id.ToString()),
            };
            objectives.AddRange(objectivesOf(shown, step.Location, texts).Select(o => o with { Step = info }));
        }

        return objectives;
    }

    /// <summary>
    /// 조건 로케일이 없으면 Text 를 비우고 대상 아이템 이름만 실어 보낸다. 표시 문구 조립은 프론트(i18n) 몫이라
    /// 여기서 ConditionType 을 Text 에 넣지 않는다. 모드가 조건만 추가하고 로케일을 빼먹는 경우를 잡아낸다.
    /// </summary>
    private static Objective BuildObjective(QuestCondition c, StartVariables? variables, LocaleResolver locale, List<CatalogWarning> warnings, string questId)
    {
        var condId = c.Id.ToString();
        var text = locale.TryResolve(condId);
        var count = variables?.IsSetByTalk(c) == true || IsLevelInText(c, text) ? null : c.Value;
        if (text is not null) return new Objective(condId, c.ConditionType, text, count, null);

        warnings.Add(new CatalogWarning(questId, WarningCodes.MissingLocale, $"condition {condId} ({c.ConditionType}) has no locale"));
        var tpl = RequirementParser.TargetOf(c);
        var targetName = tpl is null ? null : locale.TryResolve($"{tpl} Name");
        return new Objective(condId, c.ConditionType, "", count, targetName);
    }

    private static readonly HashSet<string> LevelConditions = new(StringComparer.Ordinal) { "HideoutArea", "TraderLoyalty", "TraderStanding", "Skill" };

    /// <summary>
    /// 값이 횟수가 아니라 도달할 레벨·평판이고, 문장만으로 알 수 있는가(같은 수가 있거나, 0 이거나, 시설을 짓는 1레벨).
    /// "[주의력] 스킬 레벨 올리기" 처럼 문장에 수가 없으면 값이 유일한 정보라 남긴다.
    /// </summary>
    private static bool IsLevelInText(QuestCondition c, string? text)
    {
        if (c.Value is not { } value || text is null || !LevelConditions.Contains(c.ConditionType)) return false;
        if (value == 0 || (value == 1 && c.ConditionType == "HideoutArea")) return true;
        var number = Regex.Escape(value.ToString("0.###", CultureInfo.InvariantCulture));
        return Regex.IsMatch(text, $@"(?<![\d.]){number}(\.0+)?(?!\.?\d)");
    }

    /// <summary>게임은 CompleteCondition 의 대상 조건이 끝나기 전까지 이 목표를 임무 탭에 보이지 않는다.</summary>
    private static IReadOnlyList<string> VisibleAfterOf(QuestCondition c)
    {
        var ids = (c.VisibilityConditions ?? [])
            .Where(v => v.ConditionType == "CompleteCondition" && !string.IsNullOrEmpty(v.Target))
            .Select(v => v.Target!)
            .Distinct()
            .ToList();
        return ids.Count == 0 ? Array.Empty<string>() : ids;
    }

    /// <summary>
    /// conditions.Fail 중 Quest 조건만. SPT 데이터에 같은 대상이 중복으로 들어 있는 경우가 있어(Ref 분기) 대상별로 상태를 합친다.
    /// 나머지 Fail 조건(CounterCreator 등)은 레이드 중 실패 조건이라 분기 정보가 아니다.
    /// </summary>
    private static List<FailTrigger> ParseFailTriggers(Quest quest)
        => (quest.Conditions.Fail ?? [])
            .Where(c => c.ConditionType == "Quest")
            .Select(c => (Target: RequirementParser.TargetOf(c), Statuses: c.Status is { Count: > 0 }
                ? c.Status.Select(s => s.ToString())
                : [QuestStatusEnum.Success.ToString()]))
            .Where(x => x.Target is not null)
            .GroupBy(x => x.Target!, StringComparer.Ordinal)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => new FailTrigger(g.Key, g.SelectMany(x => x.Statuses).Distinct().ToList()))
            .ToList();

    /// <summary>quest.location 은 맵 MongoId(로케일 "<id> Name") 또는 "any"/"marathon" 같은 비지도 값이다.</summary>
    private static string? ResolveLocation(string? location, LocaleResolver locale)
        => string.IsNullOrWhiteSpace(location) || location == "any" ? null : locale.TryResolve($"{location} Name");

    /// <summary>
    /// quest.location → 맵 키. 로케이션 표에 있는 ID 면 그 키, 표에 없는 ID(Transition 같은 가상 로케이션)는 null,
    /// 그 밖의 문자열(모드가 맵 키를 직접 넣은 경우)은 소문자. any·marathon·빈 값은 null.
    /// </summary>
    private static string? LocationKeyOf(string? location, IReadOnlyDictionary<string, string>? locationKeys)
    {
        if (string.IsNullOrWhiteSpace(location)) return null;
        if (location.Equals("any", StringComparison.OrdinalIgnoreCase) || location.Equals("marathon", StringComparison.OrdinalIgnoreCase)) return null;
        if (locationKeys is not null && locationKeys.TryGetValue(location, out var key)) return key;
        return IsObjectId(location) ? null : location.ToLowerInvariant();
    }

    /// <summary>SPT 5.0 의 Quest 에는 QuestName 이 없다. 모드 JSON 에 적혀 있으면 ExtensionData 로 들어온다.</summary>
    private static string? LegacyQuestName(Quest quest)
        => quest.ExtensionData.TryGetValue("QuestName", out var name) ? name?.ToString() : null;

    private static string? NonBlank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;

    private static bool IsObjectId(string s) => s.Length == 24 && s.All(Uri.IsHexDigit);

    private static List<CatalogReward> ParseRewards(Quest quest, string phase, RewardParser parser, List<CatalogWarning> warnings, string questId)
    {
        if (quest.Rewards is null || !quest.Rewards.TryGetValue(phase, out var list) || list is null) return [];
        // 내부 변수를 켜는 GlobalVariable, 알림 창을 띄우는 NotificationPopup 은 유저가 받는 것이 없다.
        return list.Where(r => r.Type is not (RewardType.GlobalVariable or RewardType.NotificationPopup)).Select(r => parser.Parse(r, warnings, questId)).ToList();
    }

    private static void LinkUnlocksAndTags(SortedDictionary<string, CatalogQuest> quests)
    {
        foreach (var q in quests.Values)
        {
            foreach (var prereq in q.Prerequisites)
            {
                if (quests.TryGetValue(prereq, out var parent)) parent.Unlocks.Add(q.Id);
            }
        }

        foreach (var q in quests.Values)
        {
            q.Unlocks.Sort(StringComparer.Ordinal);

            if (q.Prerequisites.Count == 0 && q.Unlocks.Count == 0)
            {
                q.Tags.Add("isolated");
                continue;
            }

            var neighbours = q.Prerequisites.Concat(q.Unlocks)
                .Select(id => quests.TryGetValue(id, out var n) ? n.TraderId : null)
                .ToList();
            if (neighbours.All(t => t == q.TraderId))
            {
                q.Tags.Add("traderInternal");
            }
        }
    }

    private static SortedDictionary<string, List<string>> BuildRewardIndex(SortedDictionary<string, CatalogQuest> quests)
    {
        var index = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var key in RewardIndexKeys) index[key] = [];

        foreach (var q in quests.Values)
        {
            var buckets = new HashSet<string>();
            foreach (var reward in q.Rewards.Success)
            {
                switch (reward)
                {
                    case ItemReward item: buckets.Add(item.Categories[0]); break;
                    case AssortUnlockReward au:
                        buckets.Add("assortUnlock");
                        if (au.Categories.Count > 0) buckets.Add(au.Categories[0]);
                        break;
                    case ProductionReward: buckets.Add("production"); break;
                    case TraderUnlockReward: buckets.Add("traderUnlock"); break;
                }
            }

            foreach (var b in buckets)
            {
                if (index.TryGetValue(b, out var list)) list.Add(q.Id);
            }
        }

        return index;
    }
}
