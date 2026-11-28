using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Windows.Media;
using WpfApplication = System.Windows.Application;
using WPMOverlay.Models;
using WPMOverlay.Services;
using Xunit;

namespace WPMOverlay.Tests
{
    public class AuditRegressionTests
    {
        private sealed class ManualTimeProvider : TimeProvider
        {
            private DateTimeOffset _utcNow = new(2026, 6, 15, 12, 0, 0, TimeSpan.Zero);
            private long _ticks;

            public override long TimestampFrequency => TimeSpan.TicksPerSecond;
            public override DateTimeOffset GetUtcNow() => _utcNow;
            public override long GetTimestamp() => _ticks;

            public void Advance(TimeSpan delta)
            {
                _utcNow = _utcNow.Add(delta);
                _ticks += delta.Ticks;
            }
        }

        [Fact]
        public void KeyboardHook_StickyModifierSelfHeal_RecoversWhenKeyUpMissed()
        {
            var pressed = new HashSet<int> { 0x5B }; // LWin initially down
            using var hook = new KeyboardHook(vk => pressed.Contains(vk));
            int receivedCount = 0;
            hook.KeyPressed += (_, _) => receivedCount++;

            // Simulate Win down (without matching Win up, e.g. Win+L lock screen)
            hook.ProcessHookKey(0x5B, 0x5B, isKeyDown: true, isInjected: false);

            // While physically down, 'L' (0x4C) is suppressed as shortcut chord
            hook.ProcessHookKey(0x4C, 0x26, isKeyDown: true, isInjected: false);
            Assert.Equal(0, receivedCount);

            // Simulate user unlocking desktop (LWin physically released, WM_KEYUP never arrived)
            pressed.Clear();
            hook.ProcessHookKey(0x41, 0x1E, isKeyDown: true, isInjected: false);
            Assert.Equal(1, receivedCount);
        }

        [Fact]
        public void KeyboardHook_AltGrAndGlobalHotkeys_BehaveCorrectly()
        {
            var pressed = new HashSet<int>();
            using var hook = new KeyboardHook(vk => pressed.Contains(vk))
            {
                GlobalHotkeysEnabled = true
            };

            int typedKeys = 0;
            var hotkeys = new List<GlobalHotkeyAction>();
            hook.KeyPressed += (_, _) => typedKeys++;
            hook.HotkeyPressed += a => hotkeys.Add(a);

            // AltGr = LCtrl (0xA2) + RAlt (0xA5): must NOT suppress typing or trigger hotkeys
            pressed.Add(0xA2);
            pressed.Add(0xA5);
            hook.ProcessHookKey(0xA2, 0x1D, isKeyDown: true, isInjected: false);
            hook.ProcessHookKey(0xA5, 0x38, isKeyDown: true, isInjected: false);
            hook.ProcessHookKey(0x57, 0x11, isKeyDown: true, isInjected: false); // AltGr + W
            Assert.Equal(1, typedKeys);
            Assert.Empty(hotkeys);

            // Release AltGr
            pressed.Clear();
            hook.ProcessHookKey(0xA2, 0x1D, isKeyDown: false, isInjected: false);
            hook.ProcessHookKey(0xA5, 0x38, isKeyDown: false, isInjected: false);

            // True Ctrl + Left Alt + W / P / T hotkeys
            pressed.Add(0xA2);
            pressed.Add(0xA4);
            hook.ProcessHookKey(0xA2, 0x1D, isKeyDown: true, isInjected: false);
            hook.ProcessHookKey(0xA4, 0x38, isKeyDown: true, isInjected: false);
            hook.ProcessHookKey(0x57, 0x11, isKeyDown: true, isInjected: false);
            hook.ProcessHookKey(0x50, 0x19, isKeyDown: true, isInjected: false);
            hook.ProcessHookKey(0x54, 0x14, isKeyDown: true, isInjected: false);

            Assert.Equal(1, typedKeys); // Still 1; hotkeys were not counted as typing
            Assert.Equal(new[]
            {
                GlobalHotkeyAction.ToggleOverlay,
                GlobalHotkeyAction.TogglePause,
                GlobalHotkeyAction.ToggleClickThrough
            }, hotkeys);
        }

        [Fact]
        public void KeyboardHook_ImeProcessKey_DistinguishesScanCodes()
        {
            using var hook = new KeyboardHook(_ => false);
            var forwardedVks = new List<int>();
            hook.KeyPressed += (vk, _) => forwardedVks.Add(vk);

            // Three distinct IME keys arrive as VK_PROCESSKEY (0xE5) with different scan codes
            hook.ProcessHookKey(0xE5, 0x1E, isKeyDown: true, isInjected: false);
            hook.ProcessHookKey(0xE5, 0x30, isKeyDown: true, isInjected: false);
            hook.ProcessHookKey(0xE5, 0x2E, isKeyDown: true, isInjected: false);
            hook.ProcessHookKey(0xE5, 0x20, isKeyDown: true, isInjected: false);

            Assert.Equal(4, forwardedVks.Count);
            Assert.Equal(4, new HashSet<int>(forwardedVks).Count);

            // Anti-spam accepts all 4 distinct IME keys without false 3-repeat rejection
            string dbPath = TempDb();
            string cfgPath = TempJson();
            try
            {
                var db = new DatabaseService(dbPath);
                var cfg = new SettingsService(cfgPath);
                using var engine = new TypingEngine(hook, db, cfg);
                var now = DateTime.UtcNow;
                foreach (int vk in forwardedVks)
                {
                    now = now.AddMilliseconds(60);
                    Assert.True(engine.IsValidTypingKeystroke(vk, false, now));
                }
            }
            finally
            {
                CleanupDb(dbPath);
                CleanupJson(cfgPath);
            }
        }

        [Fact]
        public void SettingsService_CorruptJsonCreatesBackup_AndLockedFileIsNotOverwritten()
        {
            string path = TempJson();
            try
            {
                // 1. Corrupt JSON creates .corrupt.*.bak backup
                File.WriteAllText(path, "{ broken json !!!");
                var svc = new SettingsService(path);
                Assert.Equal("CyberDark", svc.CurrentSettings.ThemePreset);
                string[] backups = Directory.GetFiles(Path.GetDirectoryName(path)!, Path.GetFileName(path) + ".corrupt.*.bak");
                Assert.NotEmpty(backups);

                // 2. Transient IO lock does NOT overwrite user file
                string validCustom = "{ \"ThemePreset\": \"LightBlue\", \"WindowOpacity\": 0.77 }";
                File.WriteAllText(path, validCustom);
                using (var exclusiveLock = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    var lockedSvc = new SettingsService(path);
                    Assert.Equal("CyberDark", lockedSvc.CurrentSettings.ThemePreset);
                }
                Assert.Equal(validCustom, File.ReadAllText(path));
            }
            finally
            {
                CleanupJson(path);
            }
        }

        [Fact]
        public void ThemeManager_AllNinePresets_MeetWcagAaContrast()
        {
            string[] presets =
            {
                "CyberDark", "LightBlue", "Glassmorphism", "Obsidian",
                "Material3Cyan", "CyberpunkNeon", "EmeraldTerminal", "MidnightBlue", "OLEDMinimal"
            };

            foreach (string preset in presets)
            {
                var s = new AppSettings();
                s.ApplyThemePreset(preset);
                ThemeTokens tokens = ThemeManager.ComputeTokens(s);

                Assert.True(ThemeManager.ComputeContrastRatio(tokens.TextPrimary, tokens.WindowBackground) >= 4.5, $"{preset} textPrimary/winBg");
                Assert.True(ThemeManager.ComputeContrastRatio(tokens.TextPrimary, tokens.SurfaceElevated) >= 4.5, $"{preset} textPrimary/elev");
                Assert.True(ThemeManager.ComputeContrastRatio(tokens.TextSecondary, tokens.WindowBackground) >= 4.5, $"{preset} textSecondary/winBg");
                Assert.True(ThemeManager.ComputeContrastRatio(tokens.TextSecondary, tokens.SurfaceElevated) >= 4.5, $"{preset} textSecondary/elev");
                Assert.True(ThemeManager.ComputeContrastRatio(tokens.TextOnAccent, tokens.Accent) >= 4.5, $"{preset} onAccent/accent");
                Assert.True(ThemeManager.ComputeContrastRatio(tokens.TextOnHighlight, tokens.Highlight) >= 4.5, $"{preset} onHighlight/highlight");
                Assert.True(ThemeManager.ComputeContrastRatio(tokens.Danger, tokens.SurfaceElevated) >= 4.5, $"{preset} danger/elev");
            }
        }

        [Fact]
        public void TypingEngine_LastFinishedAccuracy_SyncedOnStartupAndPauseWorks()
        {
            string dbPath = TempDb();
            string cfgPath = TempJson();
            try
            {
                var db = new DatabaseService(dbPath);
                db.SaveSession(new TypingSession
                {
                    StartedAt = DateTime.UtcNow.AddMinutes(-2),
                    EndedAt = DateTime.UtcNow.AddMinutes(-1),
                    DurationSeconds = 30.0,
                    GrossKeystrokes = 150,
                    Backspaces = 15,
                    NetWords = 24.0,
                    AvgWpm = 48.0,
                    Peak15sWpm = 55.0,
                    Peak30sWpm = 50.0,
                    Peak60sWpm = 48.0,
                    AccuracyPercent = 80.0
                });

                var time = new ManualTimeProvider();
                using var hook = new KeyboardHook();
                var cfg = new SettingsService(cfgPath);
                using var engine = new TypingEngine(hook, db, cfg, time);

                Assert.Equal(80.0, engine.LastFinishedAccuracy, 1);

                // Pausing drops incoming keystrokes without starting a session
                engine.SetPaused(true);
                engine.ProcessKeystroke(65, false);
                engine.FlushAndRecalculate();
                Assert.False(engine.IsTypingActive);

                // Restart cycle Start -> Stop -> Start must not throw
                engine.Start();
                engine.Stop();
                engine.Start();
                engine.Stop();
            }
            finally
            {
                CleanupDb(dbPath);
                CleanupJson(cfgPath);
            }
        }

        [Fact]
        public void DatabaseService_BackupAndFilteredQuery_WorkCorrectly()
        {
            string dbPath = TempDb();
            string backupPath = TempDb();
            try
            {
                var db = new DatabaseService(dbPath);
                db.SaveSession(new TypingSession
                {
                    StartedAt = DateTime.UtcNow.AddDays(-10),
                    EndedAt = DateTime.UtcNow.AddDays(-10).AddSeconds(30),
                    DurationSeconds = 30.0,
                    GrossKeystrokes = 100,
                    Backspaces = 0,
                    NetWords = 20.0,
                    AvgWpm = 40.0,
                    Peak15sWpm = 45.0,
                    Peak30sWpm = 40.0,
                    Peak60sWpm = 0.0,
                    AccuracyPercent = 100.0
                });
                db.SaveSession(new TypingSession
                {
                    StartedAt = DateTime.UtcNow.AddMinutes(-1),
                    EndedAt = DateTime.UtcNow,
                    DurationSeconds = 30.0,
                    GrossKeystrokes = 225,
                    Backspaces = 0,
                    NetWords = 45.0,
                    AvgWpm = 90.0,
                    Peak15sWpm = 95.0,
                    Peak30sWpm = 90.0,
                    Peak60sWpm = 0.0,
                    AccuracyPercent = 100.0
                });

                var fastRecent = db.GetRecentSessions(limit: 50, startedAfterUtc: DateTime.UtcNow.AddDays(-2), minAvgWpm: 60.0);
                Assert.Single(fastRecent);
                Assert.Equal(90.0, fastRecent[0].AvgWpm, 1);

                db.BackupDatabase(backupPath);
                Assert.True(File.Exists(backupPath));
                var backupDb = new DatabaseService(backupPath);
                Assert.Equal(2, backupDb.GetStatsSummary().TotalSessions);
            }
            finally
            {
                CleanupDb(dbPath);
                CleanupDb(backupPath);
            }
        }

        [Fact]
        public void HistoryWindow_Instantiation_SucceedsStandalone()
        {
            string dbPath = TempDb();
            try
            {
                Exception? caught = null;
                var thread = new Thread(() =>
                {
                    try
                    {
                        var db = new DatabaseService(dbPath);
                        var win = new WPMOverlay.Views.HistoryWindow(db);
                        Assert.NotNull(win);
                    }
                    catch (Exception ex)
                    {
                        caught = ex;
                    }
                });
                thread.SetApartmentState(ApartmentState.STA);
                thread.Start();
                thread.Join();
                Assert.Null(caught);
            }
            finally
            {
                CleanupDb(dbPath);
            }
        }

        [Fact]
        public void MainWindow_Instantiation_SucceedsStandaloneWithoutTouchingAppData()
        {
            string dbPath = TempDb();
            string cfgPath = TempJson();
            try
            {
                Exception? caught = null;
                var thread = new Thread(() =>
                {
                    try
                    {
                        var settings = new SettingsService(cfgPath);
                        var db = new DatabaseService(dbPath);
                        var win = new WPMOverlay.Views.MainWindow(settings, db);
                        Assert.NotNull(win);
                        win.CleanupResources();
                    }
                    catch (Exception ex)
                    {
                        caught = ex;
                    }
                });
                thread.SetApartmentState(ApartmentState.STA);
                thread.Start();
                thread.Join();
                Assert.Null(caught);
            }
            finally
            {
                CleanupDb(dbPath);
                CleanupJson(cfgPath);
            }
        }

        private static string TempDb() => Path.Combine(Path.GetTempPath(), $"wpm_audit_{Guid.NewGuid():N}.db");
        private static string TempJson() => Path.Combine(Path.GetTempPath(), $"wpm_audit_{Guid.NewGuid():N}.json");

        private static void CleanupDb(string path)
        {
            foreach (string f in new[] { path, path + "-wal", path + "-shm" })
            {
                try { if (File.Exists(f)) File.Delete(f); } catch (IOException) { }
            }
        }

        private static void CleanupJson(string path)
        {
            string dir = Path.GetDirectoryName(path)!;
            string prefix = Path.GetFileName(path);
            foreach (string f in Directory.GetFiles(dir, prefix + "*"))
            {
                try { File.Delete(f); } catch (IOException) { }
            }
        }
    }
}
