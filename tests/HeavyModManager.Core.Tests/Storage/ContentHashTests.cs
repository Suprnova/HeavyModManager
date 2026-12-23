using HeavyModManager.Core.Storage;
using System.Security.Cryptography;

namespace HeavyModManager.Core.Tests.Storage;

public class ContentHashTests
{
    private const string EmptyFileHash = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";
    private const string LeadingZerosHash = "000000000000000000000000000000010000000000000000000000000000000a";

    [Fact]
    public void Constructor_HashBytes_FormatsAsLowerCaseHex() =>
        Assert.Equal(EmptyFileHash, new ContentHash(SHA256.HashData([])).ToString());

    [Theory]
    [InlineData(0)]
    [InlineData(31)]
    [InlineData(33)]
    public void Constructor_WrongLength_ThrowsArgumentException(int length) =>
        Assert.Throws<ArgumentException>(() => new ContentHash(new byte[length]));

    [Theory]
    [InlineData(EmptyFileHash)]
    [InlineData(LeadingZerosHash)]
    public void TryParse_EitherCase_ReturnsTheSameHash(string text)
    {
        bool parsedLower = ContentHash.TryParse(text, out ContentHash lower);
        bool parsedUpper = ContentHash.TryParse(text.ToUpperInvariant(), out ContentHash upper);

        Assert.True(parsedLower);
        Assert.True(parsedUpper);
        Assert.Equal(lower, upper);
        Assert.Equal(text, lower.ToString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("e3b0c442")]
    [InlineData(EmptyFileHash + "0")]
    [InlineData(" 3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855")]
    [InlineData("e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b85g")]
    public void TryParse_NotAHash_ReturnsFalse(string? text) => Assert.False(ContentHash.TryParse(text, out _));
}
