using System.Text.Json.Serialization;
using QuestCodex.Catalog.Models;

namespace QuestCodex.Briefing.Models;

// 브리핑 응답 형식(schemaVersion 1). Briefing 모드가 이 JSON 을 그대로 읽는다.
// 필드를 추가하는 건 괜찮지만 이름이나 뜻을 바꾸면 BriefingBuilder.SchemaVersion 을 올린다.

// KappaQuests, LightkeeperQuests 는 Collector, Getting Acquainted 의 선행 퀘스트 전체(완료 여부와 상관없이, ordinal 정렬).
// 응답에 없는 퀘스트(Briefing 이 게임에서 직접 만드는 제출·완료 가능 묶음)에도 배지를 붙이려고 따로 싣는다.
// 응답 안 퀘스트의 Kappa, Lightkeeper 와 같은 집합이다.
public sealed record BriefingResponse(
    int SchemaVersion,
    string QuestCodexVersion,
    DateTimeOffset GeneratedAt,
    string Lang,
    SortedDictionary<string, BriefingTrader> Traders,
    IReadOnlyList<BriefingMap> Maps,
    BriefingAnywhere Anywhere,
    IReadOnlyList<string> KappaQuests,
    IReadOnlyList<string> LightkeeperQuests);

public sealed record BriefingTrader(string Name);

// 맵 탭 하나. Key 는 변종을 묶은 맵 키, LocationIds 는 이 탭에 묶이는 로케이션 ID(소문자),
// Count 는 이 맵에서만 하는 남은 목표 수.
// MapFolder 는 /questcodex/maps/{MapFolder}/map.json 의 폴더 이름(맵 변형 반영). 지도가 없으면 null.
public sealed record BriefingMap(
    string Key,
    IReadOnlyList<string> LocationIds,
    string Name,
    int Count,
    bool HasMap,
    string? MapFolder,
    IReadOnlyList<BriefingQuest> Quests,
    IReadOnlyList<BriefingItemRow> Bring,
    IReadOnlyList<BriefingFindRow> Find,
    IReadOnlyList<BriefingGear> Gear,
    IReadOnlyList<BriefingSpecial> Special,
    IReadOnlyList<MapExit> Exits,
    IReadOnlyList<LockedDoor> LockedDoors,
    BriefingBosses Bosses);

// 탭의 보스 출현(카탈로그 Bosses 를 탭 단위로 합친 것, BriefingBosses.ForTab 참고). 구역 몫 확률(Chance)은 싣지 않는다.
// OnlyOn 은 짝 맵 중 한쪽에만 있거나 값이 다를 때 그 서버 맵 키(factory4_night 등). 모든 짝 맵에서 같으면 null.
public sealed record BriefingBoss(string Key, string Kind, int MapChance, bool Conditional, bool Rotating, string? OnlyOn);

public sealed record BriefingBossZone(string Zone, MapPoint Position, IReadOnlyList<BriefingBoss> Bosses);

// Unplaced 는 정해진 구역이 없거나 좌표를 모르는 보스(지도 마커 없이 목록으로).
public sealed record BriefingBosses(IReadOnlyList<BriefingBossZone> Zones, IReadOnlyList<BriefingBoss> Unplaced);

// Marker 는 지도 번호. 좌표가 있는 퀘스트에만 1부터 붙고 나머지는 null. Current, Target 은 QuestLines 에서 계산한다.
// Kappa 는 Collector 의 선행 퀘스트, Lightkeeper 는 Getting Acquainted(등대지기를 처음 만나는 퀘스트)의 선행 퀘스트라는 뜻(QuestChains 참고).
public sealed record BriefingQuest(
    string QuestId, string TraderId, string Name, int? Marker, string Summary, double? Current, double? Target,
    IReadOnlyList<BriefingObjective> Objectives, bool Kappa, bool Lightkeeper);

// Locations 는 월드 좌표 그대로. 맵 탭 안에서는 그 탭 것만 하나로 합치고 Map 을 탭 키로 둔다.
// Enemies 는 처치·명중 목표가 인정하는 적(하위 조건마다 하나). 그 밖의 목표는 빈 목록.
// GameQuestId 는 스토리 챕터의 목표가 게임에서 실제로 속한 하위 퀘스트(단계) ID. 일반 퀘스트는 QuestId 와 같으니 필드째 뺀다.
public sealed record BriefingObjective(
    string ConditionId, string Text, double Current, double? Target, bool InferredMap, IReadOnlyList<ObjectiveLocation> Locations,
    IReadOnlyList<BriefingEnemy> Enemies,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? GameQuestId);

// 처치(Kind "kills")·명중("shots") 목표 하나가 인정하는 적. 게임 판정 규칙은 카탈로그 EnemyRule 주석 참고.
// Target 은 Savage, AnyPmc, Usec, Bear, Any 중 하나(모드는 다른 값도 가능). AnyPmc = USEC·BEAR, Any = 아군이 아닌 누구나.
// Roles 는 봇 역할 키(WildSpawnType 이름) 그대로. 비어 있으면 Target 진영 전부 — Savage 면 보스·경호원·레이더·로그·광신도도 포함이다.
// TargetName 은 응답 언어의 진영 이름(EnemyText, 표에 없으면 키). Names 는 역할 이름(카탈로그 EnemyNames): Roles 순서대로
// 같은 이름은 한 번만(감염자 역할 5개 → "감염자" 하나), 개발용 역할(followerTest 등)은 빠지고, 이름을 못 찾은 역할은 키 그대로.
public sealed record BriefingEnemy(string Kind, string Target, string TargetName, IReadOnlyList<string> Roles, IReadOnlyList<string> Names);

public sealed record BriefingSource(string QuestId, double Count);

// Fir 는 FIR 이어야 하는 수가 있다는 뜻. 그럴 때 Have 는 FIR 로 가진 수만 센다(웹 표시와 같다).
// Missing 은 RaidNeeds.Missing 으로 계산한 부족한 수.
public record BriefingItemRow(
    IReadOnlyList<ItemRef> Items, double Need, double Have, bool Fir, double Missing, IReadOnlyList<BriefingSource> Sources);

// Place 는 "here", "unknown", "elsewhere" 중 하나.
public sealed record BriefingFindRow(
    IReadOnlyList<ItemRef> Items, double Need, double Have, bool Fir, double Missing, IReadOnlyList<BriefingSource> Sources, string Place)
    : BriefingItemRow(Items, Need, Have, Fir, Missing, Sources);

// Rows 의 Label 은 build, weapon, caliber, weaponMod, equipment, forbidden 중 하나.
// build 줄은 무기와 필수 부착물을 한 총에 묶은 것이라 같은 목표의 weapon·caliber·weaponMod 줄을 대신한다(RaidRules.GearRow 참고).
public sealed record BriefingGear(string QuestId, IReadOnlyList<GearRow> Rows);

public sealed record BriefingSpecial(string QuestId, IReadOnlyList<SpecialRow> Rows);

// 아무 맵에서나 되거나 맵을 모르는 것. 맵마다 넣지 않고 응답에 한 번만 들어간다. 여기 퀘스트는 Marker 가 항상 null.
public sealed record BriefingAnywhere(
    IReadOnlyList<BriefingQuest> Quests, IReadOnlyList<BriefingItemRow> Bring, IReadOnlyList<BriefingGear> Gear, IReadOnlyList<BriefingSpecial> Special);
