using AtlasControl.Windows;

public class DiscordClientTests
{
    [Theory]
    [InlineData("ws://127.0.0.1:45123/devtools/page/a", true)]
    [InlineData("ws://127.0.0.1:45124/devtools/page/a", false)]
    [InlineData("ws://example.com:45123/devtools/page/a", false)]
    [InlineData("ws://127.0.0.1.example.com:45123/devtools/page/a", false)]
    [InlineData("https://127.0.0.1:45123/devtools/page/a", false)]
    public void DebugConnectionStaysOnPrivateClient(string uri, bool expected) =>
        Assert.Equal(expected, DiscordClient.IsLocalSocket(uri, 45123));

    [Fact]
    public void LatestWindowsReleaseUsesVersionedZipAndDigest()
    {
        const string json = """
            {"tag_name":"v1.7.3","assets":[
              {"name":"latest.yml","browser_download_url":"https://example/latest.yml","digest":"sha256:aaaa"},
              {"name":"Vesktop-1.7.3-win.zip","browser_download_url":"https://example/Vesktop-1.7.3-win.zip","digest":"sha256:d1113378b0788b383afb1b213982f0e7ff8b866c47651d34f6e235a9046e3223"}
            ]}
            """;
        var release = DiscordClient.WindowsRelease(json);
        Assert.NotNull(release);
        Assert.Equal("1.7.3", release.Value.Version);
        Assert.Equal("https://example/Vesktop-1.7.3-win.zip", release.Value.Url);
        Assert.Equal("D1113378B0788B383AFB1B213982F0E7FF8B866C47651D34F6E235A9046E3223", release.Value.Sha256);
        Assert.Null(DiscordClient.WindowsRelease("""{"tag_name":"v1.7.3","assets":[{"name":"Vesktop-1.7.3-win.zip","browser_download_url":"https://example/x"}]}"""));
    }

    [Fact]
    public void PasskeyGuardIsEmbedded()
    {
        using var stream = typeof(DiscordClient).Assembly.GetManifestResourceStream("AtlasControl.DiscordPasskeyGuard.js");
        Assert.NotNull(stream);
        using var reader = new StreamReader(stream!);
        Assert.Contains("__atlasPasskeyGuard", reader.ReadToEnd());
    }
}
