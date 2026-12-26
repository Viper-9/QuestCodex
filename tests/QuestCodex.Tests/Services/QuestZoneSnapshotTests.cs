using QuestCodex.Catalog.Models;
using QuestCodex.Services;

namespace QuestCodex.Tests.Services;

public class QuestZoneSnapshotTests
{
    [Fact]
    public void Parse_reads_points_per_map_and_zone()
    {
        const string json = """
            { "collectedWith": "EFT 0.16.9.40743",
              "zones": {
                "bigmap": { "fuel4": [{ "x": -334.93, "y": 2.22, "z": -163.46 }], "two": [{ "x": 1, "y": 2, "z": 3 }, { "x": 4, "y": 5, "z": 6 }] },
                "rezervbase": { "fuel4": [{ "x": -334.93, "y": -101.46, "z": -163.46 }] } } }
            """;

        var (collectedWith, zones, doors) = QuestZoneSnapshot.Parse(json);

        Assert.Equal("EFT 0.16.9.40743", collectedWith);
        Assert.Empty(doors); // doors 가 없는 구버전 스냅샷도 읽힌다
        Assert.Equal([new MapPoint(-334.93, 2.22, -163.46)], zones["bigmap"]["fuel4"]);
        Assert.Equal(2, zones["bigmap"]["two"].Count);
        Assert.Equal(-101.46, zones["rezervbase"]["fuel4"][0].Y);
    }

    [Fact]
    public void Parse_rejects_missing_zones()
        => Assert.ThrowsAny<Exception>(() => QuestZoneSnapshot.Parse("""{ "collectedWith": "x" }"""));

    [Fact]
    public void Bundled_snapshot_file_exists_next_to_assembly_and_parses()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "quest-zones.json");
        Assert.True(File.Exists(path), $"missing {path}");

        var (_, zones, doors) = QuestZoneSnapshot.Parse(File.ReadAllText(path));

        Assert.True(zones.Count >= 12, $"only {zones.Count} maps");
        Assert.All(zones.Keys, map => Assert.Equal(map.ToLowerInvariant(), map));
        foreach (var fuel in new[] { "fuel1", "fuel2", "fuel3", "fuel4" }) Assert.True(zones["bigmap"].ContainsKey(fuel), fuel);
        Assert.Equal(34, doors["bigmap"].Count); // 10/1 재덤프에서 Military checkpoint 문 하나 추가
        Assert.All(doors.Values.SelectMany(d => d), d => Assert.Contains(d.Type, new[] { "Door", "KeycardDoor", "Keypad", "Explosive", "Hatch" }));
        Assert.Equal(22, doors["icebreaker"].Count); // 11 스펙: 키카드 11 + 키패드 9 + 폭파문 + 해치, 스위치 제외
    }

    [Fact]
    public void Parse_reads_bounds_size_as_areas()
    {
        const string json = """
            { "zones": { "woods": {
                "kill_zone": [{ "x": 410, "y": 13.6, "z": -329, "sx": 500, "sz": 1600, "y0": -36.4, "y1": 63.6 }],
                "offset": [{ "x": 1, "y": 2, "z": 3, "sx": 10, "sz": 20, "cx": 5, "cz": 6 }],
                "bare": [{ "x": 7, "y": 8, "z": 9 }] } } }
            """;

        var snapshot = QuestZoneSnapshot.Parse(json);

        Assert.Equal([new MapArea(new MapPoint(410, 13.6, -329), 500, 1600, 0, -36.4, 63.6)], snapshot.Areas["woods"]["kill_zone"]);
        // 영역 중심은 Bounds 중심(cx, cz), 높이는 존 위치 높이(층 판정용). 점은 여전히 Position
        // y0·y1 이 없는 구버전 스냅샷이면 높이 범위는 위치 높이 한 점
        Assert.Equal([new MapArea(new MapPoint(5, 2, 6), 10, 20, 0, 2, 2)], snapshot.Areas["woods"]["offset"]);
        Assert.Equal([new MapPoint(1, 2, 3)], snapshot.Zones["woods"]["offset"]);
        Assert.False(snapshot.Areas["woods"].ContainsKey("bare"));
    }

    /// <summary>
    /// 덤프 0.0.2+ 형식: 점마다 콜라이더 상자 목록(실제 중심·크기·회전·높이 범위). 헌병대 - 쇼핑몰 경비대 존은 외곽 사각형
    /// 238×139 가 아니라 224.6×104.7 을 9.15° 돌린 상자였다.
    /// </summary>
    [Fact]
    public void Parse_reads_collider_boxes_with_rotation()
    {
        const string json = """
            { "zones": { "tarkovstreets": {
                "quest_zone_kill_stilo": [{ "x": -102.9, "y": 8.6, "z": -25.6,
                  "boxes": [{ "cx": -102.9, "cz": -25.6, "sx": 224.6, "sz": 104.7, "r": 9.15, "y0": -6.4, "y1": 23.6 }] }],
                "two_boxes": [{ "x": 1, "y": 2, "z": 3,
                  "boxes": [{ "cx": 1, "cz": 3, "sx": 3, "sz": 4, "r": 30, "y0": 0, "y1": 4 },
                            { "cx": 5, "cz": 6, "sx": 2, "sz": 2, "r": 30, "y0": 0, "y1": 4 }] }] } } }
            """;

        var snapshot = QuestZoneSnapshot.Parse(json);

        Assert.Equal(
            [new MapArea(new MapPoint(-102.9, 8.6, -25.6), 224.6, 104.7, 9.15, -6.4, 23.6)],
            snapshot.Areas["tarkovstreets"]["quest_zone_kill_stilo"]);
        Assert.Equal(2, snapshot.Areas["tarkovstreets"]["two_boxes"].Count);
        Assert.Equal([new MapPoint(1, 2, 3)], snapshot.Zones["tarkovstreets"]["two_boxes"]);
    }

    private const string ExitsJson = """
        { "collectedWith": "x",
          "zones": {
            "interchange": { "moved": [{ "x": 274, "y": 22, "z": 14, "sx": 2, "sz": 2 }], "gone": [{ "x": 1, "y": 1, "z": 1 }] },
            "woods": { "w": [{ "x": 5, "y": 5, "z": 5 }] } },
          "doors": { "interchange": [{ "key": "k1", "type": "Door", "x": 1, "y": 2, "z": 3 }] },
          "exits": {
            "interchange": { "exits": [{ "key": "SE Exfil", "name": "Emercom Checkpoint", "x": -321.56, "y": 24.18, "z": 266.74 }],
                             "transits": [{ "id": "6", "x": 280.26, "y": 23.28, "z": 435.08 }] },
            "woods": { "exits": [{ "key": "Outskirts", "name": "Outskirts", "x": 1, "y": 1, "z": 1 }], "transits": [] } } }
        """;

    [Fact]
    public void Exits_and_transits_are_parsed()
    {
        var snapshot = QuestZoneSnapshot.Parse(ExitsJson);

        var interchange = snapshot.Exits["interchange"];
        Assert.Equal(new SnapshotExit("SE Exfil", "Emercom Checkpoint", new MapPoint(-321.56, 24.18, 266.74)), Assert.Single(interchange.Exits));
        Assert.Equal(new SnapshotTransit("6", new MapPoint(280.26, 23.28, 435.08)), Assert.Single(interchange.Transits));
    }

    [Fact]
    public void Snapshot_without_exits_has_none()
        => Assert.Empty(QuestZoneSnapshot.Parse("""{ "collectedWith": "x", "zones": {} }""").Exits);

    /// <summary>인터체인지는 라이브 1.x 확장 씬 하나뿐이다: 동쪽으로 190m 옮겨진 존과 확장 구역에만 있는 존·탈출구가 들어 있다.</summary>
    [Fact]
    public void Bundled_snapshot_has_the_live_interchange()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "quest-zones.json");
        var json = File.ReadAllText(path);
        var snapshot = QuestZoneSnapshot.Parse(json);

        Assert.True(snapshot.Zones["interchange"]["place_WARBLOOD_04_2"][0].X > 400);
        Assert.True(snapshot.Zones["interchange"].ContainsKey("shorl_exit_sniper_opt"));
        Assert.Contains(snapshot.Exits["interchange"].Exits, e => e.Key == "ex_interchange_pmc_sniper");
        Assert.DoesNotContain("\"variants\"", json);
    }

    /// <summary>탈출구 키는 씬 오브젝트 이름이 아니라 SPT 5.0 서버(base.exits)의 이름이어야 카탈로그와 이어진다.</summary>
    [Fact]
    public void Bundled_icebreaker_exit_uses_the_server_key()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "quest-zones.json");
        var exits = QuestZoneSnapshot.Parse(File.ReadAllText(path)).Exits["icebreaker"].Exits;

        Assert.Equal(["Heli"], exits.Select(e => e.Key));
    }

    /// <summary>
    /// 5.0 덤프: 세관·인터체인지의 새 탈출구 키는 tarkov.dev 에 없어 SPT 로케일의 영어 이름을 쓴다. 시내 씬에는 같은 이름의
    /// 안 쓰는 탈출구가 86~147m 떨어진 곳에 남아 있어, 그쪽 좌표를 고르면 안 된다.
    /// </summary>
    [Fact]
    public void Bundled_exits_have_english_names_and_skip_unused_copies()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "quest-zones.json");
        var exits = QuestZoneSnapshot.Parse(File.ReadAllText(path)).Exits;

        Assert.Equal("Dorms V-Ex", exits["bigmap"].Exits.Single(e => e.Key == "ex_customs_pmc_auto").Name);
        Assert.Equal("Saferoom Exfil", exits["interchange"].Exits.Single(e => e.Key == "ex_interchange_pmc_saferoom").Name);
        Assert.DoesNotContain(exits.Values.SelectMany(m => m.Exits), e => e.Name.StartsWith("ex_", StringComparison.Ordinal));

        // 터미널은 씬에 탈출구가 없다. 빈 항목이 있으면 SPT 가 복사해 둔 그라운드 제로 탈출구들이 좌표 없음 경고로 나온다.
        Assert.DoesNotContain("terminal", exits.Keys);

        MapPoint Street(string key) => exits["tarkovstreets"].Exits.Single(e => e.Key == key).Position;
        Assert.Equal(new MapPoint(-44.74, 11.04, -72.15), Street("E1"));
        Assert.Equal(new MapPoint(312.74, 6.8, 405.96), Street("E4"));
        Assert.Equal(new MapPoint(211.34, -8.16, 82.31), Street("E6"));
    }

    [Fact]
    public void Parse_reads_locked_doors_per_map()
    {
        const string json = """
            { "zones": {},
              "doors": { "laboratory": [
                { "key": "5c1d0efb86f7744baf2e7b7b", "type": "KeycardDoor", "x": -120.5, "y": 0.1, "z": -330.2 },
                { "key": "5c1e2a1e86f77431ea0ea84c", "type": "Door", "x": 1, "y": 2, "z": 3 } ] } }
            """;

        var (_, _, doors) = QuestZoneSnapshot.Parse(json);

        var labs = doors["laboratory"];
        Assert.Equal(2, labs.Count);
        Assert.Equal(new SnapshotDoor("5c1d0efb86f7744baf2e7b7b", "KeycardDoor", new MapPoint(-120.5, 0.1, -330.2)), labs[0]);
    }

    [Fact]
    public void Parse_reads_keypad_codes_of_keyless_doors()
    {
        const string json = """
            { "zones": {},
              "doors": { "icebreaker": [
                { "key": "", "type": "Keypad", "x": 5.9, "y": 32.95, "z": 21.46, "code": "312220" },
                { "key": "", "type": "Keypad", "x": 5.24, "y": 30.24, "z": 34.1 } ] } }
            """;

        var (_, _, doors) = QuestZoneSnapshot.Parse(json);

        Assert.Equal(
            [
                new SnapshotDoor("", "Keypad", new MapPoint(5.9, 32.95, 21.46), "312220"),
                new SnapshotDoor("", "Keypad", new MapPoint(5.24, 30.24, 34.1)),
            ],
            doors["icebreaker"]);
    }
}
