# 퀘스트 존 덤프 원본

`QuestCodex.ZoneDump` 플러그인으로 남긴 덤프를 그대로 보관한 것이다. 2026-09-25 원본은 당시 버전(0.0.1)이 레이드 진입 15초 뒤 자동으로 남긴 것이고, 0.0.2부터는 자동 덤프 없이 키를 눌러야 덤프한다(0.0.3부터 기본 키 `F10`, 수식 키 무시 — `F9`는 FieldKit 과 겹치고 BepInEx 단축키 판정이 Shift 등을 누른 상태에서 실패했다).
정식 기능에 쓸 스냅샷은 이 원본을 가공해서 따로 만든다.

- 수집일: **2026-12-25** 전 맵 재덤프(플러그인 0.0.8). 4.1 원본은 git 기록에 남아 있다
- 클라이언트: EFT `1.3.5.1.48982` (SPT 5.0.0 서버)
- 좌표: Unity 월드 좌표 그대로 (`X`, `Y` = 높이, `Z`). 서버 `looseLoot.json`과 같은 좌표계
- `Zones`: `TriggerWithId`(비활성 포함) + `FlareShootDetectorZone`(신호탄 존)
- `Doors`: `KeyId`가 있는 `WorldInteractiveObject` 전부. 문뿐 아니라 잠긴 컨테이너와 트렁크도 들어 있다
- `Colliders`(0.0.2부터): 존 오브젝트의 콜라이더마다 종류와 월드 `Min`/`Max`. `BoxCollider`면 실제 상자 `Center`(월드), `Size`(로컬 크기 × lossyScale), `Rotation`(사원수), `Yaw`(도)도 기록한다. `Bounds`는 이 콜라이더들의 축 정렬 외곽이라 회전된 상자를 크게 보이게 한다(08 스펙 §6). 5.0 덤프도 **모든 존이 `BoxCollider`** 다
- **모드 존도 함께 잡힌다.** `build-snapshot.js`가 WTT `CustomQuestZones` 파일과 **맵·ID·위치(1m 이내)가 같은 존**을 걸러 낸다. 이번에는 `CustomQuestZones` 를 가진 모드가 없어 0개였다. 모드 존은 서버가 실행 시 WTT 파일에서 따로 읽는다

| 파일 | 맵 | 덤프 존 | 스냅샷 존 ID | 신호탄 | 회전된 상자 | 잠긴 오브젝트 | 스냅샷 문 | 탈출구 |
|---|---|---|---|---|---|---|---|---|
| `bigmap.json` | Customs | 172 | 97 | 3 | 165 | 37 | 34 | 30 |
| `factory4_day.json` | Factory 주간 | 82 | 75 | 0 | 32 | 4 | 4 | 9 |
| `factory4_night.json` | Factory 야간 | 86 | 72 | 0 | 30 | 4 | 4 | 9 |
| `sandbox.json` | Ground Zero 저레벨 | 29 | 27 | 0 | 6 | 6 | 4 | 9 |
| `rezervbase.json` | Reserve | 92 | 85 | 5 | 87 | 34 | 34 | 11 |
| `tarkovstreets.json` | Streets | 127 | 110 | 3 | 64 | 70 | 51 | 19 |
| `woods.json` | Woods | 109 | 88 | 2 | 85 | 5 | 4 | 18 |
| `shoreline.json` | Shoreline | 132 | 99 | 1 | 76 | 38 | 32 | 19 |
| `interchange.json` | Interchange | 64 | 61 | 2 | 32 | 87 | 14 | 10 |
| `lighthouse.json` | Lighthouse | 140 | 109 | 4 | 87 | 26 | 14 | 13 |
| `laboratory.json` | Labs | 29 | 23 | 0 | 1 | 18 | 17 | 7 |
| `labyrinth.json` | Labyrinth | 11 | 11 | 0 | 1 | 18 | 8 | 2 |
| `icebreaker.json` | Icebreaker | 22 | 20 | 0 | 7 | 22 | 22 | 1 |
| `terminal.json` | Terminal | 9 | 9 | 0 | 3 | 5 | 3 | 0 |

- 신호탄 수는 ID가 있는 것만 셌다(ID가 빈 감지 존은 퀘스트와 무관). 아이스브레이커 스냅샷 존에는 차단기 스위치로 대신한 3개(`fix_element_*`)가 들어 있다.
- **Ground Zero 고레벨(`sandbox_high`)은 덤프하지 않는다.** 서버의 짝 맵 규칙이 고레벨 퀘스트에서 저레벨 좌표를 같은 맵으로 본다. 탈출구만 tarkov.dev 좌표를 쓴다.
- **`laboratory_dark`·`sandbox_start`(튜토리얼) 덤프는 이 폴더에 넣지 않는다.** `build-snapshot.js` 는 폴더의 모든 json 을 맵으로 만드는데, 다크에만 있는 존 6개(`q_dark_*`)는 퀘스트에 안 쓰이고 시작 맵에만 있는 존은 없다. 두 맵은 지도 탭도 따로 없다.
- 공장은 주간·야간의 존 배치가 달라서 둘 다 덤프한다.
- **같은 이름의 탈출구가 두 번 나올 수 있다.** 시내 `E1`·`E4`·`E6` 은 86~147m 떨어진 곳에 안 쓰는 복제본이 있다. `build-snapshot.js` 가 tarkov.dev 좌표에 가장 가까운 쪽을 고르고, 거기에 없는 키면 활성인 쪽을 고른다.
- 탈출구 영어 이름은 tarkov.dev, 없으면 SPT en 로케일에서 가져온다(5.0 에서 이름이 바뀐 세관·인터체인지).

대조: `node tools/zone-dump/check-coverage.js tools/zone-dump/dumps`

## 아이스브레이커 문

문·스위치 ID 는 4.1 모드 맵과 5.0 이 같다. 문마다 필요한 코드·도구(`build-snapshot.js` 의 `KEYLESS_DOORS`, `NAMED_DOORS`)는 5.0 게임 안에서 아직 확인하지 않았다.

## 남은 존 (2026-12-25 기준)

퀘스트가 쓰는 존 ID 546개 중 536개를 확보했다(내부 퀘스트 포함, `check-coverage.js`. `LocationTrigger` 목표는 세지 않는다). 카탈로그에 보이는 퀘스트(스토리 챕터 포함)의 남은 존은 `tests/QuestCodex.Tests/Smoke/missing-zones.txt` 의 23개다.

| 퀘스트 | 빠진 존 ID | 메모 |
|---|---|---|
| 아이스크림 콘 | `bunker2` | 세 번 덤프(9/25, 10/1, 12/25)해도 없음. ZB-014 벙커 근처에서 덤프해 봤는지는 미확인 |
| New Paths | `Check_cinema` | 4.1 때도 없었음 |
| Beneath The Streets(도시의 지하에서) | `Labs_transits` | 4.1 때도 없었음. 이름상 환승 지점 |
| Friend from Norvinsk - Part 5 | `1` (2건) | 자리표시자로 추정 |
| 할로윈 퀘스트 3개 | `Infected_factory_visit_place`, `infected_bots_visit_place`, `infected_labs_visit_place`, `exstract_blood` | 이벤트 맵. `exstract_blood` 는 `LocationTrigger` 목표 |
| 그들은 이미 우리 곁에 와 있다(인터체인지 스토리 챕터) | `Enable_Panel_Switch_01`, `Enable_Switch_Light_01`, `Error_Button_01` | 스위치 조작으로 보임. 덤프는 아이스브레이커 스위치만 기록한다 |
| 우연스런 목격자(세관 스토리 챕터) | `Witness_1_2_visit` | |
| 여정(해안선 스토리 챕터) | `first_domofon_interaction` | `LocationTrigger`. 터미널 인터콤 |
| 티켓(터미널 스토리 챕터) | `open_door`, `use_pump_station`, `terminal_and_survived`, `terminal_didnt_escape`, `terminal_fall_darkness`, `terminal_for_hum`, `terminal_not_read_card` | `terminal_*` 은 `LocationTrigger` |
| 보레아스(스토리 챕터) | `bomb_has_been_planted`, `code_use`, `fire_enter` | `LocationTrigger`. 단계의 맵이 `any` |

좌표 없는 탈출구는 인터체인지의 퀘스트용 비밀 탈출구 `interchange_secret_extraction_quest` 하나다(`missing-exits.txt`).

## SPT 업데이트 시 갱신 방법

> 자세한 절차(맵 목록, 덤프 직후 `node tools/zone-dump/check-dump.js <맵>` 확인 기준, 겪은 함정)는 `dev-docs/ops/zone-dump.runbook.md`에 있다. 아래는 요약이다.

존 좌표는 서버 데이터에 없고 클라이언트의 맵 씬 안에만 있어서, 스냅샷(`server/Data/quest-zones.json`)은 게임에 들어가서 뽑아야 한다. 매번 모든 맵을 돌 필요는 없고, **바뀐 맵만** 다시 덤프하면 된다.

모드 퀘스트 존(WTT `CustomQuestZones`)과 퀘스트 아이템 위치(looseLoot)는 서버가 실행 중에 직접 읽으므로 갱신할 필요가 없다.

1. **갱신이 필요한지 확인**: 새 SPT 데이터로 루트에서 `dotnet test`를 돌린다.
   - `VanillaSmokeTests.Vanilla_catalog_has_quest_locations`가 실패하면 못 찾는 존 목록이 `tests/QuestCodex.Tests/Smoke/missing-zones.txt` 와 달라졌다는 뜻이다. 탈출구는 같은 폴더의 `missing-exits.txt`.
   - 서버 로그의 `questZoneNotFound` 경고 수가 늘어난 것으로도 알 수 있다.
2. **어느 맵인지 확인**: `node tools/zone-dump/check-coverage.js tools/zone-dump/dumps`
   - 빠진 존마다 `퀘스트 이름 [퀘스트 맵]`이 나온다. 맵이 `아무 지역`·`Transition`이면 존 ID와 같은 퀘스트의 다른 목표로 맵을 짐작한다.
   - SPT 데이터 경로가 다르면 두 번째 인자로 `…/SPT_Data/database`를 넘긴다.
3. **그 맵만 덤프**
   - 게임 폴더의 `BepInEx/plugins/QuestCodex.ZoneDump/`에 플러그인이 있어야 한다. 없으면 `tools/zone-dump/`를 빌드해서 넣는다.
   - **퀘스트를 수락하지 않은 상태로** 해당 맵에 진입해 `F10`을 누른다(0.0.2부터 자동 덤프 없음). 누르면 `LogOutput.log`에 `Dump key F10 pressed`와 `Dumped …`가 남는다. 하위 씬이 늦게 로드되는 곳은 그 근처까지 가서 누른다.
   - 결과는 플러그인 폴더의 `dumps/<맵>.json`에 생긴다.
4. **스냅샷 재생성**
   - 새 덤프 파일로 `tools/zone-dump/dumps/`의 같은 이름 파일을 교체한다.
   - `node tools/zone-dump/build-snapshot.js tools/zone-dump/dumps server/Data/quest-zones.json "EFT <클라이언트 버전>"`을 실행한다(덤프 폴더 전체를 다시 읽는다). 네 번째 인자로 모드 폴더(`…/SPT_Runtime/user/mods`)를 넘기면 WTT 모드 존 복사본을 그 기준으로 거른다.
   - `check-coverage.js`를 다시 돌려 빠진 존이 줄었는지 확인한다.
5. **기대값과 문서 갱신**: 위 "남은 존" 표, `tests/QuestCodex.Tests/Smoke/`의 `missing-zones.txt`·`missing-exits.txt`, 이 README 상단의 수집일·클라이언트 버전·맵 표를 함께 고친다. 그다음 `dotnet test` → 배포.

주의: 맵이 개편되어 **존 위치만 옮겨지고 ID는 그대로**인 경우는 테스트로 잡히지 않는다. 패치 노트에 맵 개편이 있으면 그 맵은 테스트 결과와 상관없이 다시 덤프한다.

새 맵의 **지도 그림**은 이 절차와 별개다. DynamicMaps가 그 맵을 지원한 뒤 `node tools/maps/build-maps.js <DynamicMaps 클론>`을 다시 돌린다. 그 전까지 그 맵의 좌표는 카탈로그에는 들어가지만 팝업 탭은 만들어지지 않는다.
