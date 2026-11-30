using System.Buffers.Binary;
using DeskDuck.Core.Features.Characters;

namespace DeskDuck.Infrastructure.UnitTests.Characters;

/// <summary>Checks the real pictures that are shipped with the app.</summary>
public sealed class IncludedCharacterTests
{
    private const int MaxBytes = 500_000;

    public static TheoryData<string, string> Pictures()
    {
        TheoryData<string, string> data = [];
        foreach (string id in Character.IncludedIds)
        {
            foreach (string picture in (string[])["idle", "walk-left", "walk-right", "held"])
                data.Add(id, picture);
        }

        return data;
    }

    // Previously one picture had 2000 × 2000 pixels and 88 MB. It made the whole app slow to load.
    [Theory]
    [MemberData(nameof(Pictures))]
    public void EveryPicture_ExistsAndIsSmall(string id, string picture)
    {
        byte[] content = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Characters", id, $"{picture}.gif"));

        Assert.Equal("GIF89a"u8, content.AsSpan(0, 6));
        Assert.InRange(content.Length, 1, MaxBytes);
        Assert.InRange(BinaryPrimitives.ReadUInt16LittleEndian(content.AsSpan(6)), 1, 400);
        Assert.InRange(BinaryPrimitives.ReadUInt16LittleEndian(content.AsSpan(8)), 1, 400);
    }

    [Fact]
    public void EveryFolder_IsAnIncludedCharacter() => Assert.Equal(
        Character.IncludedIds.Order(StringComparer.Ordinal),
        Directory.GetDirectories(Path.Combine(AppContext.BaseDirectory, "Characters"))
            .Select(Path.GetFileName)
            .Order(StringComparer.Ordinal));
}
