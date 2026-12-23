using HeavyModManager.Core.Storage;

namespace HeavyModManager.Core.Tests.Storage;

public class PortablePathTests
{
    [Theory]
    [InlineData("sys/main.dol")]
    [InlineData("files/B1/b101.HIP")]
    [InlineData("files/.hidden")]
    [InlineData("files/a..b")]
    [InlineData("files/name with spaces.txt")]
    [InlineData("files/スポンジ.HIP")]
    [InlineData("files/🧽.png")]
    [InlineData("files/console.txt")]
    [InlineData("files/COM10")]
    public void IsValid_PortablePath_ReturnsTrue(string path) => Assert.True(PortablePath.IsValid(path));

    [Theory]
    [InlineData("")]
    [InlineData("/files/boot.HIP")]
    [InlineData("files/")]
    [InlineData("files//boot.HIP")]
    [InlineData("..")]
    [InlineData("../boot.HIP")]
    [InlineData("files/../../boot.HIP")]
    [InlineData("files/./boot.HIP")]
    [InlineData("files\\boot.HIP")]
    [InlineData("C:/files/boot.HIP")]
    [InlineData("C:boot.HIP")]
    [InlineData("files/boot.HIP:stream")]
    public void IsValid_OutsideTheFolder_ReturnsFalse(string path) => Assert.False(PortablePath.IsValid(path));

    [Theory]
    [InlineData("files/boot.")]
    [InlineData("files/boot ")]
    [InlineData("files /boot.HIP")]
    [InlineData("files/what?.HIP")]
    [InlineData("files/a\tb")]
    [InlineData("files/a\0b")]
    [InlineData("CON")]
    [InlineData("files/nul.txt")]
    [InlineData("aux/boot.HIP")]
    [InlineData("files/con .txt")]
    [InlineData("files/com1.tar.gz")]
    [InlineData("files/LPT²")]
    public void IsValid_NotStorableOnWindows_ReturnsFalse(string path) => Assert.False(PortablePath.IsValid(path));

    [Fact]
    public void IsValid_UnpairedSurrogate_ReturnsFalse() => Assert.False(PortablePath.IsValid("files/" + '\uD800'));

    [Theory]
    [InlineData('a', 255, true)]
    [InlineData('a', 256, false)]
    [InlineData('é', 127, true)]
    [InlineData('é', 128, false)]
    public void IsValid_LongName_AllowsUpTo255Utf8Bytes(char character, int length, bool expected) =>
        Assert.Equal(expected, PortablePath.IsValid($"files/{new string(character, length)}"));

    [Theory]
    [InlineData(512, true)]
    [InlineData(513, false)]
    public void IsValid_LongPath_AllowsUpTo512Bytes(int length, bool expected) =>
        Assert.Equal(expected, PortablePath.IsValid($"{new string('a', 250)}/{new string('b', 250)}/{new string('c', length - 502)}"));
}
