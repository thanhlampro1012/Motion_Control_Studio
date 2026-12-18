using System.Text.Json;
using MotionControl.Core.Contracts;
using MotionControl.Core.Services;
using Xunit;

namespace MotionControl.Core.Tests;

public sealed class ContractsAndValidatorTests
{
    private static string RepoRoot =>
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    [Fact]
    public void SeedContractJsonFiles_DeserializeAndPassStrictValidation()
    {
        var settingsJson = File.ReadAllText(Path.Combine(RepoRoot, "contracts", "default-settings.json"));
        var profilesJson = File.ReadAllText(Path.Combine(RepoRoot, "contracts", "default-profiles.json"));

        var settings = JsonSerializer.Deserialize<AppSettings>(settingsJson, SettingsJsonContext.DefaultOptions);
        var profiles = JsonSerializer.Deserialize<ProfilesDocument>(profilesJson, SettingsJsonContext.DefaultOptions);

        Assert.NotNull(settings);
        Assert.NotNull(profiles);
        Assert.False(settings!.StartWithWindows);
        Assert.Equal("Ctrl + Alt + M", settings.Hotkey.ToDisplayString());

        var sValid = SettingsValidator.ValidateSettings(settings);
        Assert.True(sValid.IsValid, string.Join("; ", sValid.Errors));

        var pValid = SettingsValidator.ValidateProfiles(profiles);
        Assert.True(pValid.IsValid, string.Join("; ", pValid.Errors));

        // Ensure all non-safe seed profiles start disabled until explicit onboarding approval
        Assert.All(profiles!.Profiles.Where(p => p.Id != "safe"), p => Assert.False(p.Enabled));
    }

    [Fact]
    public void Validator_RejectsSmallRoi_InvalidSensitivity_AndMissingHotkeyModifiers()
    {
        var s = new AppSettings();
        s.Calibration.Roi = new RoiBounds { XMin = 0.4, YMin = 0.4, XMax = 0.5, YMax = 0.5 }; // < 0.25
        s.Calibration.Sensitivity = 2.5;
        s.Hotkey.Modifiers = [];

        var res = SettingsValidator.ValidateSettings(s);
        Assert.False(res.IsValid);
        Assert.True(res.Errors.Count >= 3);
    }

    [Fact]
    public void Validator_RejectsReservedNeutralFist_TwoFingerConflict_AndPathTraversalProcess()
    {
        var doc = new ProfilesDocument();
        var browser = doc.Profiles.First(p => p.Id == "browser");
        browser.Actions["neutral"] = ProfileActionBinding.Single(ActionType.LeftClick);
        browser.Actions["victoryHold"] = ProfileActionBinding.Single(ActionType.MediaPlayPause); // conflicts with twoFingerScroll
        browser.ProcessNames.Add(@"..\cmd.exe");

        var res = SettingsValidator.ValidateProfiles(doc);
        Assert.False(res.IsValid);
        Assert.Contains(res.Errors, e => e.Contains("neutral"));
        Assert.Contains(res.Errors, e => e.Contains("victoryHold"));
        Assert.Contains(res.Errors, e => e.Contains("cmd.exe"));
    }

    [Fact]
    public void BrowserMediaOptIn_AppliesDisjointBindings_AndRejectsPalmHoldWhenDisabled()
    {
        var doc = new ProfilesDocument();
        var browser = doc.Profiles.First(p => p.Id == "browser");

        browser.Actions["palmHoldMedia"] = ProfileActionBinding.Single(ActionType.MediaPlayPause);
        Assert.False(SettingsValidator.ValidateProfiles(doc).IsValid);

        browser.SetBrowserMediaOptIn(true);
        Assert.True(SettingsValidator.ValidateProfiles(doc).IsValid);
        Assert.False(browser.Actions.ContainsKey("victoryHold"));
        Assert.Equal(ActionType.MediaPlayPause, browser.Actions["palmHoldMedia"].Primary);
        Assert.Equal(ActionType.MediaNext, browser.Actions["swipeRight"].Primary);

        browser.SetBrowserMediaOptIn(false);
        Assert.True(SettingsValidator.ValidateProfiles(doc).IsValid);
        Assert.False(browser.Actions.ContainsKey("palmHoldMedia"));
    }
}
