using SteadyWindow.Profiles;

namespace SteadyWindow.Tests;

public class GameDetectorTests
{
    [Theory]
    [InlineData(@"C:\Program Files (x86)\Steam\steamapps\common\PUBG\TslGame\Binaries\Win64\TslGame.exe", "Steam 게임 폴더")]
    [InlineData(@"D:\Epic Games\Fortnite\FortniteGame\Binaries\Win64\FortniteClient-Win64-Shipping.exe", "Epic Games 폴더")]
    [InlineData(@"C:\Riot Games\VALORANT\live\VALORANT.exe", "Riot Games 폴더")]
    [InlineData(@"C:\XboxGames\Starfield\Content\Starfield.exe", "Xbox 게임 폴더")]
    public void RecognizesLauncherFolders(string path, string expected) =>
        Assert.Equal(expected, GameDetector.MatchLauncherPath(path));

    [Theory]
    [InlineData(@"C:\Program Files\Google\Chrome\Application\chrome.exe")]
    [InlineData(@"C:\Windows\explorer.exe")]
    [InlineData(null)]
    public void OrdinaryPathsAreNotLauncherFolders(string? path) => Assert.Null(GameDetector.MatchLauncherPath(path));

    [Theory]
    [InlineData("chrome")]
    [InlineData("OBS64")]
    [InlineData("Discord")]
    [InlineData("PotPlayerMini64")]
    [InlineData("steam")]
    [InlineData("Aseprite")]
    public void ExcludesNonGames(string name) => Assert.True(GameDetector.IsExcluded(name));

    [Fact]
    public void UserExclusionsApplyCaseInsensitively()
    {
        Assert.False(GameDetector.IsExcluded("MyTool"));
        Assert.True(GameDetector.IsExcluded("MyTool", new[] { "mytool" }));
    }

    [Theory]
    [InlineData("FortniteClient-Win64-Shipping", true)]
    [InlineData("Palworld-Win64-Shipping", true)]
    [InlineData("notepad", false)]
    public void RecognizesUnrealShippingNames(string name, bool expected) =>
        Assert.Equal(expected, GameDetector.IsUnrealShippingName(name));

    [Fact]
    public void EngineModuleIsStrongSignal()
    {
        Assert.Equal("unityplayer.dll", GameDetector.MatchEngineModule(new[] { "kernel32.dll", "unityplayer.dll" }));
        Assert.Equal("steam_api64.dll", GameDetector.MatchEngineModule(new[] { "STEAM_API64.DLL" }) is { } m ? m.ToLowerInvariant() : null);
        Assert.Null(GameDetector.MatchEngineModule(new[] { "kernel32.dll", "d3d11.dll" }));
    }

    [Fact]
    public void GraphicsModuleDetection()
    {
        Assert.True(GameDetector.HasGraphicsModule(new[] { "ntdll.dll", "d3d12.dll" }));
        Assert.False(GameDetector.HasGraphicsModule(new[] { "ntdll.dll", "user32.dll" }));
    }
}
