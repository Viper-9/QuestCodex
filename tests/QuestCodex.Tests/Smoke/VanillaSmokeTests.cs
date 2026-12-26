using System.Text.Json;
using QuestCodex.Catalog;
using QuestCodex.Catalog.Locations;
using QuestCodex.Catalog.Models;
using QuestCodex.Services;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Eft.Quests;
using SPTarkov.Server.Core.Utils;
using SPTarkov.Server.Core.Utils.Json;
using Path = System.IO.Path;

namespace QuestCodex.Tests.Smoke;

/// <summary>
/// 실제 SPT_Data 로 전체 바닐라 카탈로그를 빌드한다. QUESTCODEX_SPT_DATA(기본 F:\SPT5.0\SPT_Runtime\SPT_Data\database)가 없으면 건너뛴다.
///
/// 역직렬화 노트(스펙 §6.2): System.Text.Json 기본 옵션으로는 SPTarkov.Server.Core.Models.Common.MongoId 를
/// 역직렬화할 수 없다 — MongoId 구조체 자체에는 [JsonConverter] 어트리뷰트가 없고(ilspycmd 확인 완료),
/// 대신 컨버터(StringToMongoIdConverter 등 9종)는 SptJsonConverterRegistrator.GetJsonConverters() 가 생산해
/// SPTarkov.Server.Core.Utils.JsonUtil 생성자에 주입되는 방식이다. SptJsonConverterRegistrator 는 (DI 컨테이너 없이도)
/// 매개변수 없는 public 생성자를 가지므로, DI 없이 `new JsonUtil([new SptJsonConverterRegistrator()])` 로
/// 동일한 JsonSerializerOptions 를 손으로 구성할 수 있다 — 브리프 폴백 절차의 2단계에 해당.
/// </summary>
public class VanillaSmokeTests
{
    private static readonly string DataDir =
        Environment.GetEnvironmentVariable("QUESTCODEX_SPT_DATA") ?? @"F:\SPT5.0\SPT_Runtime\SPT_Data\database";

    private static readonly JsonUtil SptJson = new([new SptJsonConverterRegistrator()]);

    [Fact]
    public void Full_vanilla_catalog_builds_without_failures()
    {
        var questsPath = Path.Combine(DataDir, "templates", "quests.json");
        if (!File.Exists(questsPath))
        {
            return; // skip: no local SPT install
        }

        var quests = Deserialize<Dictionary<MongoId, Quest>>(questsPath);
        var items = Deserialize<Dictionary<MongoId, TemplateItem>>(Path.Combine(DataDir, "templates", "items.json"));
        var en = Deserialize<Dictionary<string, string>>(Path.Combine(DataDir, "locales", "global", "en.json"));
        var traders = Directory.GetDirectories(Path.Combine(DataDir, "traders"))
            .Select(dir => Deserialize<TraderBase>(Path.Combine(dir, "base.json")))
            .ToDictionary(t => t.Id);

        var input = new CatalogInput("en", "5.0.0", "test", quests, traders, items, en, en,
            new HashSet<MongoId>(), new HashSet<MongoId>(), quests.Keys.Select(k => k.ToString()).ToHashSet(), "5.0.0",
            StoryChapterIds: StoryChapterIds(), StartVariables: StartVariables());

        var catalog = CatalogBuilder.Build(input, DateTimeOffset.UtcNow);

        Assert.True(catalog.Quests.Count > 300, $"only {catalog.Quests.Count} quests");
        Assert.DoesNotContain(catalog.Warnings, w => w.Code == WarningCodes.BuildFailed);

        // Friend from Norvinsk - Part 5 의 선행 퀘스트 하나가 5.0.0 데이터에 없다(SPT 데이터 자체의 누락)
        Assert.Equal(["686404d348e7bb4146002cac: prerequisite 686403eeb4aaef121c0f0f06 not in quest table"],
            catalog.Warnings.Where(w => w.Code == WarningCodes.DanglingPrereq).Select(w => $"{w.QuestId}: {w.Detail}"));

        // 이름 없는 내부 퀘스트는 빠지고, 이름 있는 퀘스트는 전부 남는다. 문구가 없는 목표는 스토리 챕터(하위 퀘스트를 가리키는 목표)와
        // 5.0.0 데이터에 번역이 없는 하나뿐이다(Last Spurt - Pioneer).
        Assert.Equal(quests.Count, catalog.Quests.Count + catalog.HiddenQuestIds.Count);
        Assert.Equal(290, catalog.HiddenQuestIds.Count);
        Assert.All(catalog.Quests.Values, q => Assert.NotEqual(q.Id, q.Name));
        Assert.Equal(["686531bc87eb213a8e078e99"],
            catalog.Warnings.Where(w => w.Code == WarningCodes.MissingLocale && quests[new MongoId(w.QuestId!)].IsStoryQuest != true)
                .Select(w => w.QuestId));
        Assert.All(catalog.Quests.Values, q => Assert.True(q.IsVanilla));
        Assert.All(catalog.Traders.Values, t => Assert.True(t.IsVanilla, $"{t.Id} {t.Name} counted as a mod trader"));
        Assert.Contains(catalog.RewardIndex["weapon"], _ => true);

        var others = catalog.Quests.Values.SelectMany(q => q.Rewards.Started.Concat(q.Rewards.Success).Concat(q.Rewards.Fail)).OfType<OtherReward>().ToList();

        // 챕터 단계가 아니면서 보이는 퀘스트가 요구하는 숨긴 퀘스트
        Assert.Equal(["689610e431dc963a7205a121", "68973efb9e616ec3130d2c69", "69fe13048588099d740c1a7d", "6a11ba5a87da0c62ff0778ea"], catalog.HiddenQuests);

        // 화면이 문구를 가진 보상 유형만 남는다(web wiki/format.ts otherReward)
        Assert.Equal(["CustomizationDirect", "Pockets", "TraderDialogueUnlock", "WebPromoCode"],
            others.Select(r => r.RewardType).Distinct().Order(StringComparer.Ordinal));
        Assert.All(others.Where(r => r.RewardType is "CustomizationDirect" or "TraderDialogueUnlock"), r => Assert.NotNull(r.Name));

        // 준비물: 퍼니셔 파트 4 는 저격소총 2정과 등대 제한을, Stirrup 은 권총 29정 목록을 가진다
        var punisher4 = catalog.Quests["59ca264786f77445a80ed044"];
        Assert.Equal("Lighthouse", punisher4.Location);
        Assert.Equal(2, punisher4.Objectives[0].Prep?.Weapons.Count);
        Assert.True(catalog.Quests["596b455186f77457cb50eccb"].Objectives[0].Prep?.Weapons.Count >= 10);
        Assert.Contains(punisher4.Objectives, o => o.Prep?.Item is { Action: "handover", FoundInRaid: true });

        // 시작 조건 변수: 상인 단계 묶음 168, 상인과 대화 12, 켜는 곳이 없는 것 1(Network Provider - Part 1)
        var starts = catalog.Quests.Values.SelectMany(q => q.Requirements.Select(r => (Quest: q, Requirement: r))).ToList();
        var groups = starts.Select(x => x.Requirement).OfType<QuestGroupRequirement>().ToList();
        Assert.Equal(168, groups.Count);
        Assert.Equal(27, groups.Select(g => (g.TraderId, g.Tier)).Distinct().Count());
        Assert.All(groups, g => Assert.True(g.Quests.Count >= g.Value, $"{g.TraderId} LL{g.Tier}: {g.Quests.Count} quests for {g.Value}"));
        Assert.Equal(12, starts.Count(x => x.Requirement is TraderTalkRequirement));
        Assert.Equal(["625d6ff5ddc94657c21a1625"],
            starts.Where(x => x.Requirement is OtherRequirement { ConditionType: "GlobalVariableValue" }).Select(x => x.Quest.Id));

        // 대화로 끝나는 목표 84개는 횟수가 없고, 변수로 세는 나머지 8개(증거 36개·상인 11명 등)는 남는다
        var variableObjectives = catalog.Quests.Values.SelectMany(q => q.Objectives).Where(o => o.ConditionType == "GlobalVariableValue").ToList();
        Assert.Equal((84, 8), (variableObjectives.Count(o => o.TargetCount is null), variableObjectives.Count(o => o.TargetCount is not null)));

        // 티켓의 엔딩 루트: 시작 단계마다 엔딩이 붙고, 그 엔딩의 마지막 단계(endings.json)는 다음 루트가 시작하기 전에 있다
        var ticket = catalog.Quests["68da33fe00868edcb6025ac4"].Objectives.Select(o => o.Step!).DistinctBy(s => s.QuestId).ToList();
        var routes = ticket.Where(s => s.Ending is not null).ToList();
        Assert.Equal([30, 38, 43, 48], routes.Select(s => s.Number));
        using var endings = JsonDocument.Parse(File.ReadAllText(Path.Combine(DataDir, "templates", "endings.json")));
        var finals = endings.RootElement.GetProperty("elements").EnumerateArray().ToDictionary(
            e => e.GetProperty("systemName").GetString()!,
            e => ticket.Single(s => s.QuestId == e.GetProperty("conditions")[0].GetProperty("target").GetString()).Number);
        Assert.Equal([37, 41, 47, 50], routes.Select(s => finals[s.Ending!]));
        Assert.Equal(finals.Count, routes.Count);

        // 스토리 챕터: 단계(하위 퀘스트)의 목표를 펼친다. 문구가 없는 목표는 남지 않는다
        var chapters = catalog.Quests.Values.Where(q => q.TraderId == StoryChapters.TraderId).ToList();
        Assert.Equal(10, chapters.Count);
        Assert.Equal("Story Chapters", catalog.Traders[StoryChapters.TraderId].Name);
        Assert.All(chapters.SelectMany(q => q.Objectives), o => Assert.True(o.Step is not null && o.Text.Length > 0));
        Assert.Equal(572, chapters.Sum(q => q.Objectives.Count));
        Assert.Equal(191, chapters.Sum(q => q.Objectives.Max(o => o.Step!.Number)));
    }

    /// <summary>
    /// 위치정보(스펙 §6·§7): 동봉 존 스냅샷 + 실제 looseLoot + 로케이션 base.json 으로 빌드해서 대표 퀘스트의 좌표를 확인한다.
    /// 존이 덤프에 없는 11개(스냅샷 README 의 남은 존)는 questZoneNotFound 로 남으므로 경고 수는 검사하지 않는다.
    /// </summary>
    [Fact]
    public void Vanilla_catalog_has_quest_locations()
    {
        var questsPath = Path.Combine(DataDir, "templates", "quests.json");
        if (!File.Exists(questsPath))
        {
            return; // skip: no local SPT install
        }

        var quests = Deserialize<Dictionary<MongoId, Quest>>(questsPath);
        var items = Deserialize<Dictionary<MongoId, TemplateItem>>(Path.Combine(DataDir, "templates", "items.json"));
        var en = Deserialize<Dictionary<string, string>>(Path.Combine(DataDir, "locales", "global", "en.json"));

        var keys = new Dictionary<string, string>(StringComparer.Ordinal);
        var lootPaths = new List<(string Map, string Path)>();
        foreach (var dir in Directory.GetDirectories(Path.Combine(DataDir, "locations")))
        {
            var basePath = Path.Combine(dir, "base.json");
            if (!File.Exists(basePath)) continue;
            using var doc = JsonDocument.Parse(File.ReadAllText(basePath));
            if (!doc.RootElement.TryGetProperty("Id", out var id) || !doc.RootElement.TryGetProperty("_Id", out var mongoId)) continue;
            var map = id.GetString()!.ToLowerInvariant();
            keys[mongoId.GetString()!] = map;
            var lootPath = Path.Combine(dir, "looseLoot.json");
            if (File.Exists(lootPath)) lootPaths.Add((map, lootPath));
        }

        var loots = lootPaths.AsParallel().AsOrdered().WithDegreeOfParallelism(4).Select(x => (x.Map, (LooseLoot?)Deserialize<LooseLoot>(x.Path))).ToList();

        var snapshot = QuestZoneSnapshot.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Data", "quest-zones.json")));
        var input = new CatalogInput("en", "5.0.0", "test", quests, new Dictionary<MongoId, TraderBase>(), items, en, en,
            new HashSet<MongoId>(), new HashSet<MongoId>(), quests.Keys.Select(k => k.ToString()).ToHashSet(), "5.0.0",
            QuestZones: snapshot.Zones, QuestItemSpawns: LooseLootSpawns.Forced(loots), LocationKeys: keys, LockedDoors: snapshot.Doors,
            QuestZoneAreas: snapshot.Areas, StoryChapterIds: StoryChapterIds());

        var catalog = CatalogBuilder.Build(input, DateTimeOffset.UtcNow);

        // Oil Run(Customs, 옛 BP Depot): 목표 하나가 연료 4곳을 모두 가진다(zoneIds). Reserve 의 fuel4 복사본은 규칙 1 로 빠진다
        var bpDepot = catalog.Quests["59c124d686f774189b3c843f"].Objectives;
        var fuel = Assert.Single(Assert.Single(bpDepot).Locations);
        Assert.Equal("bigmap", fuel.Map);
        Assert.Equal(4, fuel.Points.Count);

        // Weapons Circulation(any): 규칙 2 로 목표마다 존이 있는 맵(삼림 두 곳, 해안선 한 곳)
        var cult2Maps = catalog.Quests["5a27ba1c86f77461ea5a3c56"].Objectives.SelectMany(o => o.Locations).Select(l => l.Map).ToHashSet();
        Assert.Equal(new HashSet<string> { "woods", "shoreline" }, cult2Maps);

        // Beneath The Streets(marathon): Labs
        var beneath = catalog.Quests["66aba85403e0ee3101042877"].Objectives.SelectMany(o => o.Locations).ToList();
        Assert.Contains(beneath, l => l.Map == "laboratory");

        // 보급 계획: FindItem 퀘스트 아이템 → looseLoot 강제 스폰
        var supplyPlans = catalog.Quests["596a0e1686f7741ddf17dbee"].Objectives.First(o => o.ConditionType == "FindItem");
        Assert.NotEmpty(supplyPlans.Locations);

        // Wiring the Vessel(쇄빙선): 수리 목표 3개(LocationTrigger)가 모두 쇄빙선 좌표를 가진다
        var fixes = catalog.Quests["69e5583240c3e6c8ba0edbd5"].Objectives.Where(o => o.ConditionType == "LocationTrigger").ToList();
        Assert.Equal(3, fixes.Count);
        Assert.All(fixes, o => Assert.Equal("icebreaker", Assert.Single(o.Locations).Map));

        // 스토리 목표도 좌표를 가진다(터미널은 스토리 단계에만 퀘스트 존이 있다)
        var story = catalog.Quests.Values.SelectMany(q => q.Objectives).Where(o => o.Step is not null).ToList();
        Assert.Contains(story, o => o.Locations.Any(l => l.Map == "terminal"));

        // 못 찾은 존은 Smoke/missing-zones.txt 와 같아야 한다. 5.0 전 맵 덤프에도 없는 존 목록이다.
        // 새로 빠지는 존이 생기면(스냅샷 누락, SPT 업데이트로 ID 변경) 여기서 드러난다. 재덤프로 확보하면 파일에서 지운다.
        var notFound = catalog.Warnings.Where(w => w.Code == WarningCodes.QuestZoneNotFound)
            .Select(w => w.Detail.Split('\'')[1]).ToHashSet();
        AssertMatchesList("missing-zones.txt", notFound);

        // 잠긴 문(06 스펙): 모든 문의 열쇠가 실제 아이템 이름으로 풀린다(tpl 그대로 남은 것 0개).
        var doors = catalog.LockedDoors.SelectMany(kv => kv.Value).Where(d => d.KeyTpl.Length > 0).ToList();
        Assert.Equal(34, catalog.LockedDoors["bigmap"].Count);
        Assert.All(doors, d => Assert.NotEqual(d.KeyTpl, d.KeyName));
        Assert.Contains(catalog.LockedDoors["laboratory"], d => d.Kind == "keycard");

        // 구역 영역(08 스펙): 구역 처치와 신호탄 목표는 영역을, 설치 목표(BP 연료 확보)는 영역 없이 점만
        var favor = catalog.Quests["63966fe7ea74a47c2d3fc0e6"].Objectives.SelectMany(o => o.Locations).ToList();
        Assert.Contains(favor, l => l.Map == "woods" && l.Areas.Any(a => a.SizeX == 420.6 && a.SizeZ == 440));
        var payback = catalog.Quests["63966fd9ea19ac7ed845db30"].Objectives.SelectMany(o => o.Locations).ToList();
        Assert.Contains(payback, l => l.Areas.Count > 0);
        Assert.All(bpDepot.SelectMany(o => o.Locations), l => Assert.Empty(l.Areas));

        // Payback 신호탄: 감지 상자(9.3~30.5m)의 중심이 아니라 바닥 + 1m 로 층을 정한다
        var flare = payback.SelectMany(l => l.Areas).Single(a => Math.Abs(a.SizeX - 76.69) < 0.01);
        Assert.Equal(10.32, flare.MinY, 2);
        Assert.Equal(flare.MinY, flare.MaxY);
    }

    /// <summary>
    /// 탈출구(10 스펙 §4): 실제 DB(allExtracts·secretExits·base.transits) + 동봉 스냅샷(5.0 덤프). missing-exits.txt 말고는 모든 탈출구가
    /// 좌표를 가져야 한다. 경고가 생기면 SPT 업데이트로 키가 바뀌었거나 스냅샷 데이터가 빠진 것이다.
    /// </summary>
    [Fact]
    public void Vanilla_exits_have_positions()
    {
        var questsPath = Path.Combine(DataDir, "templates", "quests.json");
        if (!File.Exists(questsPath))
        {
            return; // skip: no local SPT install
        }

        var en = Deserialize<Dictionary<string, string>>(Path.Combine(DataDir, "locales", "global", "en.json"));
        var db = new Dictionary<string, LocationExits>(StringComparer.Ordinal);
        foreach (var dir in Directory.GetDirectories(Path.Combine(DataDir, "locations")))
        {
            var extractsPath = Path.Combine(dir, "allExtracts.json");
            if (!File.Exists(extractsPath)) continue;
            using var extracts = JsonDocument.Parse(File.ReadAllText(extractsPath));
            using var baseJson = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "base.json")));
            var rows = extracts.RootElement.EnumerateArray().Select(e => new LocationExitRow(
                e.GetProperty("Name").GetString()!, e.GetProperty("Side").GetString()!, e.GetProperty("PassageRequirement").GetString()!,
                e.GetProperty("Count").GetInt32(), e.GetProperty("Id").GetString(), e.GetProperty("RequirementTip").GetString(),
                e.GetProperty("Chance").GetDouble())).ToList();
            if (baseJson.RootElement.TryGetProperty("secretExits", out var secrets))
            {
                foreach (var s in secrets.EnumerateArray())
                {
                    rows.Add(new LocationExitRow(s.GetProperty("Name").GetString()!, "Pmc", "Secret", 0, null, null, null));
                    rows.Add(new LocationExitRow(s.GetProperty("Name").GetString()!, "Scav", "Secret", 0, null, null, null));
                }
            }

            var transits = baseJson.RootElement.TryGetProperty("transits", out var t)
                ? t.EnumerateArray().Select(x => new LocationTransitRow(
                    x.GetProperty("id").GetInt32().ToString(System.Globalization.CultureInfo.InvariantCulture),
                    x.GetProperty("active").GetBoolean(), x.GetProperty("location").GetString()!)).ToList()
                : [];
            db[baseJson.RootElement.GetProperty("Id").GetString()!.ToLowerInvariant()] = new LocationExits(rows, transits);
        }

        var snapshot = QuestZoneSnapshot.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Data", "quest-zones.json")));
        var warnings = new List<CatalogWarning>();
        var exits = ExitBuilder.Build(snapshot.Exits, db, new LocaleResolver(en, en), tpl => tpl, warnings);

        // 5.0 덤프에도 없는 것은 인터체인지의 퀘스트용 비밀 탈출구 하나뿐이다.
        AssertMatchesList("missing-exits.txt", warnings.Select(w => w.Detail).ToHashSet());
        // 등대는 덤프 좌표: 라이브에서 없어진 택시 V-Ex 가 있고, 이름은 build-snapshot.js 의 EXIT_NAMES
        Assert.Contains(exits["lighthouse"], e => e is { Key: " V-Ex_light", Name: "Road to Military Base V-Ex", Kind: "pmc", Chance: 50 });
        // 시내: PMC 전용 택시(5,000 RUB, 50%), 협동은 공용. 인터체인지: 환승 2개(세관·시내)
        Assert.Contains(exits["tarkovstreets"], e => e is { Key: "E7_car", Kind: "pmc", Requirement: "Bring 5,000 RUB", Chance: 50 });
        Assert.Contains(exits["tarkovstreets"], e => e is { Key: "Exit_E10_coop", Kind: "shared", RequirementKind: "coop" });
        Assert.Equal(["bigmap", "tarkovstreets"], exits["interchange"].Where(e => e.Kind == "transit").Select(e => e.Target));
        Assert.Contains(exits["tarkovstreets"], e => e.Kind == "scav");
        // 진영별로 키가 다른 같은 탈출구는 공용 하나로(해안선 Road to Customs)
        Assert.Single(exits["shoreline"], e => e.Name == "Road to Customs" && e.Kind == "shared");
        // 비밀 탈출구(base.secretExits): 삼림 "Railway Bridge to Tarkov"는 공용 + secret
        Assert.Contains(exits["woods"], e => e is { Key: "woods_secret_minefield", Kind: "shared", RequirementKind: "secret", Name: "Railway Bridge to Tarkov" });
    }

    /// <summary>Smoke 폴더의 목록 파일(한 줄에 하나, # 은 주석)과 정확히 같은지. 다르면 더해진 것과 빠진 것을 보여 준다.</summary>
    private static void AssertMatchesList(string file, IReadOnlySet<string> actual)
    {
        var expected = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Smoke", file))
            .Where(l => l.Trim().Length > 0 && !l.StartsWith('#')).ToHashSet();
        var added = actual.Except(expected).Order(StringComparer.Ordinal).ToList();
        var gone = expected.Except(actual).Order(StringComparer.Ordinal).ToList();
        Assert.True(added.Count == 0 && gone.Count == 0,
            $"{file}: {added.Count} new [{string.Join(" | ", added)}], {gone.Count} no longer missing [{string.Join(" | ", gone)}]");
    }

    private static HashSet<string> StoryChapterIds()
        => Deserialize<MainQuestsList>(Path.Combine(DataDir, "templates", "mainQuests.json")).Chapters.Select(c => c.ChapterId.ToString()).ToHashSet();

    private static QuestCodex.Catalog.Requirements.StartVariables StartVariables()
        => QuestCodex.Catalog.Requirements.StartVariables.From(
            Deserialize<List<VariableGroupData>>(Path.Combine(DataDir, "templates", "variableGroups.json")),
            Deserialize<Dictionary<MongoId, QuestVariableGroup>>(Path.Combine(DataDir, "templates", "questVariables.json")).Values,
            Deserialize<TraderDialogs>(Path.Combine(DataDir, "templates", "dialogue.json")));

    private static T Deserialize<T>(string path)
    {
        try
        {
            return SptJson.Deserialize<T>(File.ReadAllText(path))
                   ?? throw new InvalidOperationException($"null from {path}");
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException($"deserialize {Path.GetFileName(path)} failed: {ex.Message}", ex);
        }
    }
}
