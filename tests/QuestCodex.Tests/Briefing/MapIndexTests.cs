using QuestCodex.Briefing;

namespace QuestCodex.Tests.Briefing;

public class MapIndexTests
{
    private static MapIndex Real() => MapIndex.Parse(File.ReadAllText(TestPaths.MapIndexJson));

    [Fact]
    public void FolderFor_matches_internal_names_ignoring_case()
    {
        var index = Real();
        Assert.Equal("sandbox", index.FolderFor("sandbox"));
        Assert.Equal("sandbox", index.FolderFor("sandbox_high"));
        Assert.Equal("factory4_day", index.FolderFor("factory4_day"));
        Assert.Equal("rezervbase", index.FolderFor("rezervbase"));
        Assert.Equal("interchange", index.FolderFor("interchange"));
        Assert.Equal("icebreaker", index.FolderFor("Icebreaker"));   // SPT 5.0 의 로케이션 Id 는 대문자로 시작한다
        Assert.Null(index.FolderFor("modmap"));
    }

    [Fact]
    public void Empty_index_has_no_folders() => Assert.Null(MapIndex.Empty.FolderFor("bigmap"));
}
