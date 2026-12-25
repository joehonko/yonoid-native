using YoNoid.Core.Game;
using YoNoid.Render;

namespace YoNoid.Core.Tests;

/// <summary>N8 step 6: the options menu's model (moving, changing values, rebinding, reset).</summary>
public class MenuTests
{
    private sealed class FakeHost : IMenuHost
    {
        public GameOptions Options { get; } = new();
        public ControlTable Controls { get; } = ControlTable.Defaults();
        public List<MenuSetting> Changed { get; } = [];
        public void ChangeOption(MenuSetting setting, Action change) { change(); Changed.Add(setting); }
        public bool? NativePicture { get; set; } = true;
        public int ShownPictureScale => 3;
        public bool HasSound { get; set; } = true;
        public float Volume { get; set; } = 0.7f;
        public bool Muted { get; set; }
        public void TogglePicture() => NativePicture = !NativePicture;
        public void ChangeVolume(int steps) => Volume = Math.Clamp(Volume + steps * 0.1f, 0, 1);
        public void ToggleMute() => Muted = !Muted;
        public int Slot { get; set; } = 1;
        public string DescribeSlot(int slot) => "EMPTY";
        public int Saves, Loads, ControlWrites;
        public bool Quitted;
        public string? SaveState() { Saves++; return $"SAVED SLOT {Slot}"; }
        public string? LoadState() { Loads++; return $"LOADED SLOT {Slot}"; }
        public bool ControlsChanged() { ControlWrites++; return true; }
        public int NewGames;
        public List<int> StartLevels { get; } = [];
        public void NewGame(int startLevel) { NewGames++; StartLevels.Add(startLevel); }
        public int FurthestLevel { get; set; } = 1;
        public void Quit() => Quitted = true;
    }

    /// <summary>
    /// N13 step 4 (decisions 0010, 0012): the Gameplay page changes waiting values (marked *); nothing happens until APPLY,
    /// which writes them, starts a new game and closes the menu; leaving the page puts them back.
    /// </summary>
    [Fact]
    public void Gameplay_changes_wait_for_apply_and_start_a_new_game()
    {
        var (host, menu) = Open();
        EnterPage(menu, "GAMEPLAY");
        Assert.Equal(["WIDE GAMEPLAY", "TIMER", "LIVES", "CHECKPOINTS", "START AT LEVEL", "APPLY: NEW GAME", "BACK"], menu.Rows.Select(r => r.Label));
        Assert.False(menu.Rows[5].Enabled);   // nothing to apply yet
        Choose(menu, "TIMER");
        Assert.Equal("ORIGINAL", menu.Rows[menu.Selected].Value);
        menu.Press(MenuKey.Right);
        Assert.Equal("SLOW *", menu.Rows[menu.Selected].Value);
        menu.Press(MenuKey.Right);
        Assert.Equal("OFF *", menu.Rows[menu.Selected].Value);
        menu.Press(MenuKey.Right);
        Assert.Equal("ORIGINAL", menu.Rows[menu.Selected].Value);   // round, and back to the current value: no mark
        menu.Press(MenuKey.Left);
        Assert.Equal("OFF *", menu.Rows[menu.Selected].Value);
        Assert.Equal(TimerRule.Original, host.Options.Timer);   // waiting, not changed
        Assert.True(menu.Rows[5].Enabled);
        Assert.Contains("WAITS FOR APPLY", menu.Help);

        // Leaving the page puts the waiting values back.
        menu.Press(MenuKey.Back);
        Assert.Equal("GAMEPLAY NOT CHANGED", menu.Message);
        Assert.Empty(host.Changed);
        EnterPage(menu, "GAMEPLAY");
        Choose(menu, "TIMER");
        Assert.Equal("ORIGINAL", menu.Rows[menu.Selected].Value);

        // Apply: the options change together, then one new game.
        menu.Press(MenuKey.Right);
        Choose(menu, "WIDE GAMEPLAY");
        menu.Press(MenuKey.Confirm);
        Assert.Equal("ON *", menu.Rows[menu.Selected].Value);
        Choose(menu, "CHECKPOINTS");
        menu.Press(MenuKey.Right);
        Assert.Equal("ON *", menu.Rows[menu.Selected].Value);
        Choose(menu, "LIVES");
        Assert.Equal("ORIGINAL", menu.Rows[menu.Selected].Value);
        menu.Press(MenuKey.Right);
        Assert.Equal("5 *", menu.Rows[menu.Selected].Value);
        menu.Press(MenuKey.Left);
        menu.Press(MenuKey.Left);
        Assert.Equal("INFINITE *", menu.Rows[menu.Selected].Value);
        Choose(menu, "APPLY: NEW GAME");
        menu.Press(MenuKey.Confirm);
        Assert.Equal((true, TimerRule.Slow, true), (host.Options.WideGameplay, host.Options.Timer, host.Options.Checkpoints));
        Assert.Equal(new GameRules(true, Checkpoints: true, Timer: TimerRule.Slow, Lives: LivesRule.Infinite), host.Options.Rules);
        Assert.Equal([MenuSetting.Rules], host.Changed);
        Assert.Equal(1, host.NewGames);
        Assert.False(menu.IsOpen);

        // Reopened, the page shows the applied values without marks; Esc with waiting values changes nothing either.
        menu.Open();
        EnterPage(menu, "GAMEPLAY");
        Assert.Equal(["ON", "SLOW", "INFINITE", "ON"], menu.Rows.Take(4).Select(r => r.Value));
        menu.Press(MenuKey.Right);
        menu.Close();
        menu.Open();
        EnterPage(menu, "GAMEPLAY");
        Assert.Equal("ON", menu.Rows[0].Value);
        Assert.True(host.Options.WideGameplay);
        Assert.Equal(1, host.NewGames);
    }

    /// <summary>
    /// N13 step 7: START AT LEVEL steps through the levels reached on this PC (1 to the furthest, round); APPLY starts a
    /// new game there, with the rules unchanged when only the level was chosen; leaving the page forgets the choice.
    /// </summary>
    [Fact]
    public void Start_at_level_offers_the_levels_reached_and_starts_a_new_game_there()
    {
        var (host, menu) = Open();
        EnterPage(menu, "GAMEPLAY");
        Choose(menu, "START AT LEVEL");
        Assert.Equal("1", menu.Rows[menu.Selected].Value);
        menu.Press(MenuKey.Right);
        Assert.Equal("1", menu.Rows[menu.Selected].Value);   // only level 1 reached: nothing else to offer
        Assert.False(menu.Rows[5].Enabled);

        host.FurthestLevel = 5;
        menu.Press(MenuKey.Right);
        Assert.Equal("2 OF 5 *", menu.Rows[menu.Selected].Value);
        menu.Press(MenuKey.Left);
        menu.Press(MenuKey.Left);
        Assert.Equal("5 OF 5 *", menu.Rows[menu.Selected].Value);   // round to the furthest
        Assert.True(menu.Rows[5].Enabled);
        Assert.Contains("WAITS FOR APPLY", menu.Help);

        // Leaving the page forgets it.
        menu.Press(MenuKey.Back);
        Assert.Equal("GAMEPLAY NOT CHANGED", menu.Message);
        EnterPage(menu, "GAMEPLAY");
        Choose(menu, "START AT LEVEL");
        Assert.Equal("1 OF 5", menu.Rows[menu.Selected].Value);

        // Apply with only a level: a new game there, the rules untouched.
        menu.Press(MenuKey.Right);
        menu.Press(MenuKey.Right);
        Choose(menu, "APPLY: NEW GAME");
        menu.Press(MenuKey.Confirm);
        Assert.Equal([3], host.StartLevels);
        Assert.Empty(host.Changed);
        Assert.Equal(GameRules.Original, host.Options.Rules);
        Assert.False(menu.IsOpen);

        // Rules alone start on level 1.
        menu.Open();
        EnterPage(menu, "GAMEPLAY");
        Choose(menu, "START AT LEVEL");
        Assert.Equal("1 OF 5", menu.Rows[menu.Selected].Value);
        Choose(menu, "CHECKPOINTS");
        menu.Press(MenuKey.Right);
        Choose(menu, "APPLY: NEW GAME");
        menu.Press(MenuKey.Confirm);
        Assert.Equal([3, 1], host.StartLevels);
        Assert.True(host.Options.Checkpoints);
    }

    /// <summary>N13 step 7: the progress file keeps the furthest level (1-14); a missing or unreadable file means 1.</summary>
    [Fact]
    public void Progress_keeps_the_furthest_level()
    {
        string dir = Path.Combine(Path.GetTempPath(), "yonoid-progress-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(dir, "progress.txt");
        try
        {
            var p = GameProgress.Load(path);
            Assert.Equal(1, p.Furthest);
            Assert.True(p.Reach(4));
            Assert.False(p.Reach(3));
            Assert.False(p.Reach(4));
            Assert.False(p.Reach(15));   // the ending is no level to start on
            Assert.False(p.Reach(0));
            Assert.True(p.Save(path));
            Assert.Equal(4, GameProgress.Load(path).Furthest);
            File.WriteAllText(path, "furthest=99\n");
            Assert.Equal(GameProgress.LastLevel, GameProgress.Load(path).Furthest);
            File.WriteAllText(path, "furthest=x\n");
            Assert.Equal(1, GameProgress.Load(path).Furthest);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    private static (FakeHost Host, MenuModel Menu) Open()
    {
        var host = new FakeHost();
        var menu = new MenuModel(host);
        menu.Open();
        return (host, menu);
    }

    private static void Choose(MenuModel menu, string label)
    {
        int i = menu.Rows.ToList().FindIndex(r => r.Label == label);
        Assert.True(i >= 0, label);
        while (menu.Selected != i) menu.Press(MenuKey.Down);
    }

    private static void EnterPage(MenuModel menu, string page)
    {
        Choose(menu, page);
        menu.Press(MenuKey.Confirm);
    }

    [Fact]
    public void Opens_on_the_main_page_and_moves_round()
    {
        var (_, menu) = Open();
        Assert.True(menu.IsOpen);
        Assert.Equal(MenuPage.Main, menu.Page);
        Assert.Equal(["RESUME", MenuModel.ModernLabel, MenuModel.ClassicLabel, "PICTURE", "SOUND", "CONTROLS", "GAMEPLAY", "SAVES", "ADVANCED", "QUIT"], menu.Rows.Select(r => r.Label));
        menu.Press(MenuKey.Up);   // wraps to the last entry
        Assert.Equal(9, menu.Selected);
        menu.Press(MenuKey.Down);
        Assert.Equal(0, menu.Selected);
        EnterPage(menu, "SAVES");
        Assert.Equal(MenuPage.Saves, menu.Page);
        Assert.Equal(0, menu.Selected);
        menu.Press(MenuKey.Back);   // back to the main page, on the page left
        Assert.Equal(MenuPage.Main, menu.Page);
        Assert.Equal("SAVES", menu.Rows[menu.Selected].Label);
        menu.Press(MenuKey.Back);   // back on the main page closes
        Assert.False(menu.IsOpen);
    }

    [Fact]
    public void Resume_closes_and_quit_quits()
    {
        var (host, menu) = Open();
        menu.Press(MenuKey.Confirm);
        Assert.False(menu.IsOpen);
        menu.Open();
        Choose(menu, "QUIT");
        menu.Press(MenuKey.Confirm);
        Assert.True(host.Quitted);
    }

    [Fact]
    public void Changing_values_changes_the_options()
    {
        var (host, menu) = Open();
        EnterPage(menu, "PICTURE");
        Choose(menu, "WIDESCREEN");
        Assert.Equal("OFF", menu.Rows[menu.Selected].Value);
        menu.Press(MenuKey.Right);
        Assert.True(host.Options.Widescreen);
        Assert.Equal("ON", menu.Rows[menu.Selected].Value);
        menu.Press(MenuKey.Confirm);
        Assert.False(host.Options.Widescreen);
        Choose(menu, "NO FLICKER");
        menu.Press(MenuKey.Confirm);
        Assert.True(host.Options.NoFlicker);
        Assert.Equal([MenuSetting.Widescreen, MenuSetting.Widescreen, MenuSetting.NoFlicker], host.Changed);

        // Picture scale steps through AUTO, 1, 2, 3, 4, 6, 8 and round.
        Choose(menu, "PICTURE SCALE");
        Assert.Equal("AUTO 3X", menu.Rows[menu.Selected].Value);
        menu.Press(MenuKey.Right);
        Assert.Equal(1, host.Options.PictureScale);
        menu.Press(MenuKey.Left);
        menu.Press(MenuKey.Left);
        Assert.Equal(8, host.Options.PictureScale);
        Assert.Equal("8X", menu.Rows[menu.Selected].Value);

        // Sprite colours (step 7d): ORIGINAL, NATURAL, SHADED and round; while on, whole-frame sprites (ADVANCED page)
        // show ON and are fixed.
        Choose(menu, "SPRITE COLOURS");
        Assert.Equal("ORIGINAL", menu.Rows[menu.Selected].Value);
        menu.Press(MenuKey.Right);
        Assert.Equal(SpriteColours.Natural, host.Options.SpriteColours);
        Assert.Equal("NATURAL", menu.Rows[menu.Selected].Value);
        menu.Press(MenuKey.Confirm);
        Assert.Equal(SpriteColours.Shaded, host.Options.SpriteColours);
        Assert.Contains(MenuSetting.SpriteColours, host.Changed);
        Assert.True(host.Options.DrawWholeFrames);
        menu.Press(MenuKey.Back);
        EnterPage(menu, "ADVANCED");
        var whole = menu.Rows.First(r => r.Label == "WHOLE-FRAME SPRITES");
        Assert.Equal(("ON", false), (whole.Value, whole.Enabled));
        Choose(menu, "WHOLE-FRAME SPRITES");
        menu.Press(MenuKey.Right);
        Assert.False(host.Options.WholeFrameSprites);
        menu.Press(MenuKey.Back);
        EnterPage(menu, "PICTURE");
        Choose(menu, "SPRITE COLOURS");
        menu.Press(MenuKey.Left);
        menu.Press(MenuKey.Left);
        Assert.Equal(SpriteColours.Original, host.Options.SpriteColours);
        Assert.False(host.Options.DrawWholeFrames);
        menu.Press(MenuKey.Left);
        Assert.Equal(SpriteColours.Shaded, host.Options.SpriteColours);

#if YONOID_LABS
        // Smooth art (N10; labs only since N16): a toggle; it needs whole-frame sprites too.
        menu.Press(MenuKey.Right);
        Assert.Equal(SpriteColours.Original, host.Options.SpriteColours);
        Choose(menu, "SMOOTH ART");
        Assert.Equal("OFF", menu.Rows[menu.Selected].Value);
        menu.Press(MenuKey.Confirm);
        Assert.True(host.Options.SmoothArt);
        Assert.Contains(MenuSetting.SmoothArt, host.Changed);
        Assert.True(host.Options.DrawWholeFrames);
#else
        // Without labs (public builds) there is no SMOOTH ART row; Shaded colours keep whole-frame sprites on.
        Assert.DoesNotContain(menu.Rows, r => r.Label == "SMOOTH ART");
        Assert.True(host.Options.DrawWholeFrames);
#endif
        menu.Press(MenuKey.Back);
        EnterPage(menu, "ADVANCED");
        Assert.False(menu.Rows.First(r => r.Label == "WHOLE-FRAME SPRITES").Enabled);
        Choose(menu, "WHOLE-FRAME SPRITES");
        Assert.Equal(MenuModel.WholeFramesFixed, menu.Explain);   // the line says why it is fixed
    }

    /// <summary>
    /// N16 step 3: the Main page's presets (they replace N13's STYLE). MODERN turns on the widescreen picture, no flicker
    /// and the clean stereo sound, plus (since 2026-12-10) the Natural sprite colours, nothing else (no beta feature, no rule). RESET TO CLASSIC needs a second press and puts
    /// the picture, sound and rules back to the original's; personal settings stay; rules going off start a new game.
    /// </summary>
    [Fact]
    public void Modern_and_reset_to_classic()
    {
        var (host, menu) = Open();
        var o = host.Options;
        (o.PictureScale, o.TvPixels, o.FillWindow, o.Rewind) = (4, true, true, false);
        Assert.Equal(["RESUME", MenuModel.ModernLabel, MenuModel.ClassicLabel], menu.Rows.Take(3).Select(r => r.Label));
        Assert.Equal("ON", menu.Rows[2].Value);   // the defaults are the original game
        Assert.DoesNotContain(menu.AllEntries, e => e.Label == "STYLE");

        Choose(menu, MenuModel.ModernLabel);
        menu.Press(MenuKey.Confirm);
        Assert.Equal((true, true, SoundStyle.Clean, SpriteColours.Natural), (o.Widescreen, o.NoFlicker, o.Sound, o.SpriteColours));
        Assert.Equal((false, false, false), (o.SmoothArt, o.WideGameplay, o.Checkpoints));   // no beta, no rule
        Assert.Equal([MenuSetting.Style], host.Changed);
        Assert.Equal(("ON", ""), (menu.Rows[1].Value, menu.Rows[2].Value));

        // Classic without rules on: two presses, no new game; personal settings stay.
        Choose(menu, MenuModel.ClassicLabel);
        menu.Press(MenuKey.Confirm);
        Assert.True(o.Widescreen);   // the first press only asks
        Assert.StartsWith("PRESS AGAIN", menu.Message);
        menu.Press(MenuKey.Confirm);
        Assert.True(o.IsClassic);
        Assert.Equal((4, true, true, false, true), (o.PictureScale, o.TvPixels, o.FillWindow, o.Rewind, o.DisplayLock));
        Assert.Equal(0, host.NewGames);
        Assert.True(menu.IsOpen);

        // Moving away between the presses cancels it.
        o.NoFlicker = true;
        menu.Press(MenuKey.Confirm);
        menu.Press(MenuKey.Up);
        menu.Press(MenuKey.Down);
        menu.Press(MenuKey.Confirm);
        Assert.True(o.NoFlicker);
        menu.Press(MenuKey.Up);   // (the last press asked again: move away to start over)
        menu.Press(MenuKey.Down);

        // With rules on, the reset turns them off with a new game and closes the menu.
        (o.Checkpoints, o.Timer, o.Lives) = (true, Core.Game.TimerRule.Slow, LivesRule.Nine);
        menu.Press(MenuKey.Confirm);
        Assert.Contains("NEW GAME", menu.Message);
        host.Changed.Clear();
        menu.Press(MenuKey.Confirm);
        Assert.True(o.IsClassic);
        Assert.Equal([MenuSetting.Style, MenuSetting.Rules], host.Changed);
        Assert.Equal(1, host.NewGames);
        Assert.False(menu.IsOpen);
    }

    /// <summary>N16 step 4: the beta features are marked on their rows and their explanations say so; nothing else is.</summary>
    [Fact]
    public void Beta_features_are_marked()
    {
        var (_, menu) = Open();
        var beta = new List<string>();
        foreach (var page in new[] { "PICTURE", "SOUND", "GAMEPLAY", "SAVES", "ADVANCED" })
        {
            EnterPage(menu, page);
            beta.AddRange(menu.Rows.Where(r => r.Beta).Select(r => r.Label));
            foreach (var row in menu.Rows)
            {
                string text = MenuModel.Explanations.GetValueOrDefault((menu.Page, row.Label)) ?? "";
                Assert.Equal(row.Beta, text.StartsWith("BETA: ", StringComparison.Ordinal));
            }
            menu.Press(MenuKey.Back);
        }
        Assert.Equal(["WIDE GAMEPLAY", "CHECKPOINTS"], beta);   // sprite colours out of beta 2026-12-10
    }

    /// <summary>N13 step 2: the technical entries live on the ADVANCED page.</summary>
    [Fact]
    public void Advanced_page_picture_overscan_cut_sprites_display_lock()
    {
        var (host, menu) = Open();
        EnterPage(menu, "ADVANCED");
        Assert.Equal(["PICTURE", "WHOLE-FRAME SPRITES", "OVERSCAN", "CUT SPRITES", "DISPLAY LOCK", "BACK"], menu.Rows.Select(r => r.Label));
        Choose(menu, "PICTURE");
        menu.Press(MenuKey.Right);
        Assert.Equal(false, host.NativePicture);
        Assert.Equal("CLASSIC", menu.Rows[menu.Selected].Value);
        Choose(menu, "OVERSCAN");
        menu.Press(MenuKey.Left);
        Assert.True(host.Options.ShowOverscan);
        Choose(menu, "CUT SPRITES");
        menu.Press(MenuKey.Confirm);
        Assert.True(host.Options.DrawCutSprites);
        Choose(menu, "DISPLAY LOCK");
        menu.Press(MenuKey.Confirm);
        Assert.False(host.Options.DisplayLock);
        Assert.Equal([MenuSetting.Overscan, MenuSetting.CutSprites, MenuSetting.DisplayLock], host.Changed);
        Choose(menu, "BACK");
        menu.Press(MenuKey.Confirm);
        Assert.Equal("ADVANCED", menu.Rows[menu.Selected].Label);
    }

    /// <summary>N13 step 2: every entry of every page explains itself in one line the menu font can draw.</summary>
    [Fact]
    public void Every_entry_has_a_plain_explanation_that_fits()
    {
        var (_, menu) = Open();
        const string Font = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789%:-./<>+()?!, ";
        foreach (var (page, label, isAction) in menu.AllEntries)
        {
            if (label == "BACK") continue;
            string text = isAction ? MenuModel.RebindExplanation : MenuModel.Explanations.GetValueOrDefault((page, label)) ?? "";
            Assert.False(string.IsNullOrEmpty(text), $"{page} {label} has no explanation");
            Assert.True(text.Length <= MenuModel.ExplanationLength, $"{page} {label}: {text.Length} characters");
            Assert.True(text.All(Font.Contains), $"{page} {label}: a character the menu font lacks in \"{text}\"");
        }
        Assert.All(MenuModel.Explanations.Keys, k => Assert.Contains(menu.AllEntries, e => e.Page == k.Page && e.Label == k.Label));

        // The line follows the chosen entry; BACK says where it goes.
        Assert.Equal("BACK TO THE GAME", menu.Explain);
        EnterPage(menu, "PICTURE");
        Assert.Equal(MenuModel.Explanations[(MenuPage.Picture, "WIDESCREEN")], menu.Explain);
        Choose(menu, "BACK");
        Assert.Equal("BACK TO THE OPTIONS", menu.Explain);
        menu.Press(MenuKey.Confirm);
        EnterPage(menu, "CONTROLS");
        Assert.Equal(MenuModel.RebindExplanation, menu.Explain);
    }

    /// <summary>N13 step 2: each page is reached from the main page, and BACK returns to its row there.</summary>
    [Theory]
    [InlineData("PICTURE", MenuPage.Picture)]
    [InlineData("SOUND", MenuPage.Sound)]
    [InlineData("CONTROLS", MenuPage.Controls)]
    [InlineData("GAMEPLAY", MenuPage.Gameplay)]
    [InlineData("SAVES", MenuPage.Saves)]
    [InlineData("ADVANCED", MenuPage.Advanced)]
    public void Each_page_is_reached_and_left(string label, MenuPage page)
    {
        var (_, menu) = Open();
        EnterPage(menu, label);
        Assert.Equal(page, menu.Page);
        Assert.Equal(label, menu.Title);
        Choose(menu, "BACK");
        menu.Press(MenuKey.Confirm);
        Assert.Equal(MenuPage.Main, menu.Page);
        Assert.Equal(label, menu.Rows[menu.Selected].Label);
    }

    [Fact]
    public void Saves_page_options_slots_save_and_load()
    {
        var (host, menu) = Open();
        EnterPage(menu, "SAVES");
        Choose(menu, "SLOT");
        menu.Press(MenuKey.Left);
        Assert.Equal(3, host.Slot);
        menu.Press(MenuKey.Right);
        menu.Press(MenuKey.Right);
        Assert.Equal(2, host.Slot);
        Choose(menu, "SAVE");
        menu.Press(MenuKey.Confirm);
        Assert.Equal(1, host.Saves);
        Assert.Equal("SAVED SLOT 2", menu.Message);
        Assert.True(menu.IsOpen);
        Choose(menu, "REWIND");
        menu.Press(MenuKey.Confirm);
        Assert.False(host.Options.Rewind);
        Choose(menu, "PAUSE ON FOCUS LOSS");
        menu.Press(MenuKey.Confirm);
        Assert.True(host.Options.PauseOnFocusLoss);
        Choose(menu, "LOAD");
        menu.Press(MenuKey.Confirm);
        Assert.Equal(1, host.Loads);
        Assert.False(menu.IsOpen);   // the loaded game shows at once
    }

    [Fact]
    public void Sound_page_changes_volume_and_mute()
    {
        var (host, menu) = Open();
        EnterPage(menu, "SOUND");
        menu.Press(MenuKey.Left);
        Assert.Equal(0.6f, host.Volume, 3);
        Assert.Equal("60%", menu.Rows[0].Value);
        Choose(menu, "SOUND");
        menu.Press(MenuKey.Confirm);
        Assert.True(host.Muted);
        Assert.Equal("OFF", menu.Rows[1].Value);
        host.HasSound = false;   // --no-audio: shown, not changeable
        menu.Press(MenuKey.Confirm);
        Assert.True(host.Muted);
        Assert.False(menu.Rows[1].Enabled);
    }

    /// <summary>N21 (decision 0015): music and effects have their own volume, 0-100% in tens; RESET TO CLASSIC puts them back, MODERN leaves them.</summary>
    [Fact]
    public void Sound_page_sets_music_and_effects_volume()
    {
        var (host, menu) = Open();
        var o = host.Options;
        EnterPage(menu, "SOUND");
        Assert.Equal(["VOLUME", "SOUND", "MUSIC", "EFFECTS", "SYNTH", "BACK"], menu.Rows.Select(r => r.Label));
        Choose(menu, "MUSIC");
        menu.Press(MenuKey.Right);
        Assert.Equal((100, "100%"), (o.MusicVolume, menu.Rows[menu.Selected].Value));
        for (int i = 0; i < 12; i++) menu.Press(MenuKey.Left);
        Assert.Equal((0, "0%"), (o.MusicVolume, menu.Rows[menu.Selected].Value));
        menu.Press(MenuKey.Right);
        Choose(menu, "EFFECTS");
        menu.Press(MenuKey.Left);
        Assert.Equal((10, 90), (o.MusicVolume, o.EffectsVolume));
        Assert.Contains(MenuSetting.SoundVolumes, host.Changed);
        Assert.False(o.IsClassic);
        o.SetModern();
        Assert.Equal((10, 90), (o.MusicVolume, o.EffectsVolume));
        o.ResetClassic();
        Assert.Equal((100, 100, true), (o.MusicVolume, o.EffectsVolume, o.IsClassic));
        host.HasSound = false;
        menu.Press(MenuKey.Left);
        Assert.Equal(100, o.EffectsVolume);
    }

    [Fact]
    public void Options_file_keeps_the_volumes_and_the_rest()
    {
        var o = new GameOptions { MusicVolume = 30, EffectsVolume = 0, Sound = SoundStyle.Clean, Widescreen = true, PictureScale = 4, Rewind = false };
        var back = new GameOptions();
        back.Read(o.Lines());
        Assert.Equal(o.Lines(), back.Lines());
        Assert.Equal((30, 0, SoundStyle.Clean, true, 4, false), (back.MusicVolume, back.EffectsVolume, back.Sound, back.Widescreen, back.PictureScale, back.Rewind));
        back = new GameOptions();
        back.Read(["musicvolume=250", "effectsvolume=loud"]);   // nonsense: the default
        Assert.Equal((100, 100), (back.MusicVolume, back.EffectsVolume));
    }

    [Fact]
    public void Sound_page_switches_the_synth()
    {
        // N10c (decision 0011): Original by default, Clean stereo by choice, back again.
        var (host, menu) = Open();
        EnterPage(menu, "SOUND");
        Choose(menu, "SYNTH");
        Assert.Equal("ORIGINAL", menu.Rows[menu.Selected].Value);
        menu.Press(MenuKey.Confirm);
        Assert.Equal(SoundStyle.Clean, host.Options.Sound);
        Assert.Equal("CLEAN STEREO", menu.Rows[menu.Selected].Value);
        Assert.Contains(MenuSetting.Sound, host.Changed);
        menu.Press(MenuKey.Right);
        Assert.Equal(SoundStyle.Original, host.Options.Sound);
    }

    [Fact]
    public void Rebinding_a_key_and_a_pad_button()
    {
        var (host, menu) = Open();
        EnterPage(menu, "CONTROLS");
        Assert.Equal(11, menu.Rows.Count);   // 9 actions, reset, back
        Assert.Equal("RSHIFT", menu.Rows[(int)ControlAction.Select].Keys);
        Assert.Equal("D/LS-UP", menu.Rows[(int)ControlAction.Up].Pad);
        Choose(menu, "A JUMP");
        menu.Press(MenuKey.Confirm);
        Assert.Equal(ControlAction.A, menu.Capturing);
        menu.Press(MenuKey.Down);   // ignored while waiting
        Assert.Equal((int)ControlAction.A, menu.Selected);
        menu.CapturePad(PadButton.RightShoulder);   // the keyboard column is chosen: a pad button does nothing
        Assert.Equal(ControlAction.A, menu.Capturing);
        menu.CaptureKey("Space");
        Assert.Null(menu.Capturing);
        Assert.Equal(["Space"], host.Controls.Keys(ControlAction.A));
        Assert.Equal(1, host.ControlWrites);

        // A key another action has moves over (one key, one action).
        menu.Press(MenuKey.Confirm);
        menu.CaptureKey("Z");
        Assert.Equal(["Z"], host.Controls.Keys(ControlAction.A));
        Assert.Empty(host.Controls.Keys(ControlAction.B));
        Assert.Equal("A JUMP: Z (TAKEN FROM B YO-YO)", menu.Message);
        Assert.Equal("NONE", menu.Rows[(int)ControlAction.B].Keys);

        // The pad column.
        menu.Press(MenuKey.Right);
        Assert.Equal(ControlColumn.Pad, menu.Column);
        menu.Press(MenuKey.Confirm);
        menu.CaptureKey("Q");   // a key does nothing in the pad column
        Assert.Equal(ControlAction.A, menu.Capturing);
        menu.CapturePad(PadButton.RightTrigger);
        Assert.Equal([PadButton.RightTrigger], host.Controls.Pad(ControlAction.A));
        menu.Press(MenuKey.Confirm);
        menu.CapturePad(PadButton.X);   // B had X and B: X moves to A
        Assert.Equal([PadButton.X], host.Controls.Pad(ControlAction.A));
        Assert.Equal([PadButton.B], host.Controls.Pad(ControlAction.B));
    }

    [Fact]
    public void Reserved_keys_are_refused_and_cancel_keeps_the_binding()
    {
        var (host, menu) = Open();
        EnterPage(menu, "CONTROLS");
        Choose(menu, "START");
        menu.Press(MenuKey.Confirm);
        menu.CaptureKey("F1");
        Assert.Equal(ControlAction.Start, menu.Capturing);   // still waiting
        Assert.Equal("F1 IS KEPT FOR THE WINDOW - TRY ANOTHER", menu.Message);
        menu.CaptureKey("LeftControl");
        menu.CaptureKey("D2");
        Assert.Equal(ControlAction.Start, menu.Capturing);
        Assert.Equal(["Enter"], host.Controls.Keys(ControlAction.Start));
        menu.CancelCapture();
        Assert.Null(menu.Capturing);
        Assert.Equal(["Enter"], host.Controls.Keys(ControlAction.Start));
        Assert.Equal(0, host.ControlWrites);

        // The pad's Y (the menu button) cancels instead of binding.
        menu.Press(MenuKey.Right);
        menu.Press(MenuKey.Confirm);
        menu.CapturePad(PadButton.Y);
        Assert.Null(menu.Capturing);
        Assert.Equal([PadButton.Start], host.Controls.Pad(ControlAction.Start));
        Assert.Equal(0, host.ControlWrites);
    }

    [Fact]
    public void Reset_to_defaults()
    {
        var (host, menu) = Open();
        host.Controls.SetKeys(ControlAction.A, ["Space"]);
        host.Controls.SetPad(ControlAction.Up, []);
        EnterPage(menu, "CONTROLS");
        Choose(menu, "RESET TO DEFAULTS");
        menu.Press(MenuKey.Confirm);
        Assert.Equal(ControlTable.Defaults().ToLines(), host.Controls.ToLines());
        Assert.Equal(1, host.ControlWrites);
        Assert.Equal("CONTROLS RESET TO DEFAULTS", menu.Message);
    }

    [Fact]
    public void Short_names()
    {
        Assert.Equal("BKSP", MenuModel.KeyName("Back"));
        Assert.Equal("5", MenuModel.KeyName("D5"));
        Assert.Equal("NUM4", MenuModel.KeyName("NumPad4"));
        Assert.Equal("SPACE", MenuModel.KeyName("Space"));
        Assert.Equal("LT", MenuModel.PadName(PadButton.LeftTrigger));
        Assert.Equal("RS-LEFT", MenuModel.PadName(PadButton.RightStickLeft));
        Assert.Equal("A", MenuModel.PadName(PadButton.A));
        Assert.Equal("D/LS-LEFT", MenuModel.PadText([PadButton.DPadLeft, PadButton.LeftStickLeft]));
        Assert.Equal("LS-LEFT/D-UP", MenuModel.PadText([PadButton.LeftStickLeft, PadButton.DPadUp]));
        Assert.Equal("NONE", MenuModel.PadText([]));
    }
}
