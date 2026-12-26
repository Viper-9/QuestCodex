using System.Buffers.Binary;
using System.Reflection;

namespace QuestCodex.Tests;

public class ModMetadataTests
{
    private readonly ModMetadata _meta = new();

    [Fact]
    public void Guid_and_author_use_viper_slug()
    {
        Assert.Equal("com.viper.questcodex", _meta.ModGuid);
        Assert.Equal("Viper-9", _meta.Author);
        Assert.Equal("QuestCodex", _meta.Name);
    }

    [Fact]
    public void Version_comes_from_assembly_informational_version()
    {
        Assert.Equal(ModMetadata.AssemblyVersion, _meta.Version.ToString());
        Assert.NotEqual("0.0.0", ModMetadata.AssemblyVersion);
    }

    /// <summary>Forge 의 버전 검사(dll_version_match)는 DLL 을 실행하지 않고 생성자에 적힌 문자열만 읽는다.</summary>
    [Fact]
    public void Version_is_a_literal_in_the_constructor()
    {
        var type = typeof(ModMetadata);
        var il = type.GetConstructor(Type.EmptyTypes)!.GetMethodBody()!.GetILAsByteArray()!;
        const byte ldstr = 0x72;
        var literals = Enumerable.Range(0, il.Length - 4)
            .Where(i => il[i] == ldstr && il[i + 4] == 0x70)
            .Select(i => type.Module.ResolveString(BinaryPrimitives.ReadInt32LittleEndian(il.AsSpan(i + 1))));

        Assert.Contains(type.Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion, literals);
    }

    [Fact]
    public void SptVersion_range_accepts_5_0_x()
    {
        Assert.True(_meta.SptVersion.IsSatisfied(new SemanticVersioning.Version("5.0.0")));
        Assert.True(_meta.SptVersion.IsSatisfied(new SemanticVersioning.Version("5.0.3")));
        Assert.False(_meta.SptVersion.IsSatisfied(new SemanticVersioning.Version("4.1.5")));
        Assert.False(_meta.SptVersion.IsSatisfied(new SemanticVersioning.Version("5.1.0")));
    }

    [Fact]
    public void Web_metadata_uses_lowercase_questcodex_prefix()
    {
        Assert.Equal("questcodex", _meta.WWWRootUrl);
        Assert.Equal("/questcodex", _meta.HomePage);
        Assert.False(string.IsNullOrWhiteSpace(_meta.HomePageDescription));
    }
}
