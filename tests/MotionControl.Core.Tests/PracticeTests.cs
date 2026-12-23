using MotionControl.Core.Contracts;
using MotionControl.Core.Services;
using Xunit;

namespace MotionControl.Core.Tests;

public sealed class PracticeTests
{
    [Theory]
    [InlineData(HandPose.Open, DetectedPose.NeutralOpenPalm)]
    [InlineData(HandPose.Fist, DetectedPose.Fist)]
    [InlineData(HandPose.Point, DetectedPose.Point)]
    [InlineData(HandPose.Pinch, DetectedPose.Pinch)]
    [InlineData(HandPose.TwoFingers, DetectedPose.TwoFingers)]
    [InlineData(HandPose.Victory, DetectedPose.TwoFingers)]
    [InlineData(HandPose.FourFingers, DetectedPose.PalmFourFingersThumbFolded)]
    [InlineData(HandPose.ThumbUp, DetectedPose.ThumbUp)]
    [InlineData(HandPose.ThumbDown, DetectedPose.ThumbDown)]
    public void DrawnHands_AreReadAsTheRealPose_ForBothHandsAndBothMirrorModes(HandPose pose, DetectedPose expected)
    {
        foreach (var mirror in new[] { true, false })
        foreach (var left in new[] { true, false })
        foreach (var turn in new[] { -8.0, 0.0, 8.0 })
        {
            var points = HandPoses.Place(pose, 0.5, 0.55, 0.22, mirror, left, turn);
            Assert.True(LandmarkGeometry.TryExtractFeatures(points, mirror, null, "right", out var f, out var why), why);
            Assert.Equal(expected, f.Pose);
        }
    }

    [Fact]
    public void EveryLesson_CanBeFinished_WithDrawnHands()
    {
        foreach (var lesson in Lessons.All)
        {
            var fsm = new GestureFsm();
            var profile = lesson.PracticeProfile == Lessons.VictoryProfile
                ? BuiltInProfileCatalog.CreateVictoryPracticeProfile()
                : BuiltInProfileCatalog.CreateAllGestureCoachSandboxProfile();
            var settings = new AppSettings();
            var done = false;
            for (var t = 0; t < 2400 && !done; t += 50)
            {
                var ready = t < 600;
                var pose = ready ? HandPose.Open : lesson.Id == "pinch" && t < 1300 ? HandPose.Point : lesson.Pose;
                var x = lesson.Id == "swipe" && !ready ? Math.Min(0.78, 0.35 + (t - 600) / 300.0 * 0.4) : lesson.Id == "swipe" ? 0.35 : 0.5;
                var y = lesson.Id == "scroll" && !ready ? 0.55 - (t - 600) / 1000.0 * 0.2 : 0.55;
                var d = fsm.Step(HandPoses.Place(pose, x, y, 0.22), null, 1000 + t, settings, profile);
                done = Lessons.IsDone(lesson.Id, d);
            }
            Assert.True(done, lesson.Id);
        }
    }

    [Fact]
    public void Fireflies_AreCaughtOnlyByAHandThatCloses_AndTheRoundEnds()
    {
        var game = new FireflyGame(seed: 7);
        for (var i = 0; i < 20; i++)
            game.Step(0.05, null);

        var target = game.Flies[0];
        Assert.Null(game.Step(0, new Grip(target.X, target.Y, Closed: true)));   // already closed: a held fist catches nothing
        Assert.Null(game.Step(0, new Grip(target.X, target.Y, Closed: false)));
        Assert.Same(target, game.Step(0, new Grip(target.X, target.Y, Closed: true)));
        Assert.Equal(1, game.Caught);
        Assert.Equal(FireflyGame.InTheAir, game.Flies.Count);
        Assert.InRange(game.Glow, 0.05, 0.2);

        Assert.Null(game.Step(0, new Grip(2, 2, Closed: false)));
        Assert.Null(game.Step(0, new Grip(2, 2, Closed: true)));                 // far away
        for (var i = 0; i < 1000; i++)
            game.Step(0.1, null);
        Assert.True(game.IsOver);
        Assert.Equal(1, game.Caught);
    }

    [Fact]
    public void Fireflies_StayInsideTheLight()
    {
        var game = new FireflyGame(seed: 3);
        for (var i = 0; i < 290; i++)
        {
            game.Step(0.1, null);
            Assert.All(game.Flies, f => { Assert.InRange(f.X, 0.12, 0.88); Assert.InRange(f.Y, 0.12, 0.88); });
        }
    }

    [Theory]
    [InlineData(HandPose.Open, false)]
    [InlineData(HandPose.Point, false)]
    [InlineData(HandPose.Pinch, true)]
    [InlineData(HandPose.Fist, true)]
    public void Grip_ReadsOpenAndClosedHands(HandPose pose, bool closed)
    {
        Assert.True(Grip.TryRead(HandPoses.Place(pose, 0.4, 0.5, 0.25), true, out var grip));
        Assert.Equal(closed, grip.Closed);
        Assert.InRange(grip.X, 0.2, 0.55);
        Assert.False(Grip.TryRead([], true, out _));
    }

    [Fact]
    public void TurningOnAnUntouchedGroup_UsesTheFullPreset_ButKeepsTheUsersOwnEdits()
    {
        var doc = new ProfilesDocument();
        BuiltInProfileCatalog.SetEnabled(doc, "media", true);
        BuiltInProfileCatalog.SetEnabled(doc, "sofa-video", true);
        var media = doc.Profiles.Single(p => p.Id == "media");
        Assert.True(media.Enabled);
        Assert.Contains("AIMP.exe", media.ProcessNames);
        Assert.True(doc.Profiles.Single(p => p.Id == "sofa-video").Enabled);

        media.ProcessNames = ["winamp.exe"];
        BuiltInProfileCatalog.SetEnabled(doc, "media", false);
        BuiltInProfileCatalog.SetEnabled(doc, "media", true);
        Assert.Equal(["winamp.exe"], doc.Profiles.Single(p => p.Id == "media").ProcessNames);
        Assert.True(SettingsValidator.ValidateProfiles(doc).IsValid);
    }

    [Fact]
    public void NamesAndMessages_FollowTheLanguage_ButATypedNameStays()
    {
        try
        {
            var mine = new AppProfile { Id = "media", Name = "Loa phòng khách" };
            var old = new AppProfile { Id = "media", Name = "Nhạc" };
            Assert.Equal("Nghe nhạc", BuiltInProfileCatalog.DisplayName(old));
            Say.English = true;
            Assert.Equal("Music", BuiltInProfileCatalog.DisplayName(old));
            Assert.Equal("Loa phòng khách", BuiltInProfileCatalog.DisplayName(mine));
            Assert.Equal("Play or pause", MasterController.FormatActionNameVi(ActionType.MediaPlayPause));
        }
        finally
        {
            Say.English = false;
        }
    }
}
