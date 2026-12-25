using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Spt.Mod;
using SPTarkov.Server.Core.Models.Spt.Tables;

namespace QuestCodex.OpenMaps;

public record ModMetadata : IModMetadata
{
    public string ModGuid { get; init; } = "com.viper.questcodex.openmaps";
    public string Name { get; init; } = "QuestCodex.OpenMaps";
    public string Author { get; init; } = "Viper-9";
    public List<string>? Contributors { get; init; }
    public SemanticVersioning.Version Version { get; init; } = new("0.0.3");
    public SemanticVersioning.Range SptVersion { get; init; } = new("~5.0.0");
    public List<string>? Incompatibilities { get; init; }
    public Dictionary<string, SemanticVersioning.Range>? ModDependencies { get; init; }
    public string? Url { get; init; }
    public string License { get; init; } = "All Rights Reserved";
    public bool HasPrepatcher { get; init; } = false;
}

/// <summary>
/// 존 덤프용: 모든 맵을 맵 선택 화면에서 조건 없이 고를 수 있게 한다.
/// 서버가 시작할 때 SPT_Data/database 의 해시를 검사하므로 JSON 대신 읽어 들인 값을 바꾼다.
/// </summary>
[Injectable(TypePriority = OnLoadOrder.PostLoad + 1)]
public class OpenMapsMod(ISptLogger<OpenMapsMod> logger, LocationTable locations) : IOnLoad
{
    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        // 퀘스트로 여는 맵(세관·공장·쇄빙선 등)의 잠금과 입장 열쇠(연구소 키카드, 쇄빙선 수리 키트 등)를 모든 맵에서 없앤다.
        foreach (var location in locations.GetDictionary().Values)
        {
            if (location.Base is not { } map) continue;
            map.LockedByQuest = false;
            map.HiddenWhenLockedByQuest = false;
            map.AccessKeys = [];
            map.AccessKeysPvE = [];
            map.Access = null;
        }

        // 연구소는 같은 이름의 맵이 둘(laboratory, laboratory_dark)인데 메뉴 아이콘은 하나뿐이라 다크 쪽으로만 들어가진다.
        // 다크 연구소는 이미 덤프했으니 메뉴에서 빼서 보통 연구소로 들어가게 한다.
        if (locations.LaboratoryDark?.Base is { } darkLab) darkLab.Enabled = false;
        if (locations.Laboratory?.Base is { } lab) lab.HighLevelLocationId = "";

        // 미궁은 해안선 환승으로만 들어가는 맵이라 메뉴에 나오지 않는다.
        if (locations.Labyrinth?.Base is { } labyrinth) labyrinth.Enabled = true;

        // 터미널: 메뉴에는 고를 수 없는 표시용 맵(Terminal_ui)이 대신 떠 있고, 본래 맵은 해안선 환승으로만 들어간다.
        var terminal = locations.Terminal?.Base;
        if (terminal is null)
        {
            logger.Warning("[QuestCodex.OpenMaps] Terminal is missing from the database");
        }
        else
        {
            terminal.Enabled = true;
            if (locations.TerminalUi?.Base is { } placeholder)
                placeholder.Enabled = false;
            // 그냥 두면 들어갈 때 프로필에서 메인 스토리 아이템이 지워진다.
            if (terminal.ProfileProgressOptions is { } progress)
                progress.RemoveItemListBeforeRaidStart = [];
        }

        logger.Success("[QuestCodex.OpenMaps] All maps are open from the map screen");
        return Task.CompletedTask;
    }
}
