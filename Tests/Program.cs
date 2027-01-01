using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using BG3ModdingDashboard.Models;
using BG3ModdingDashboard.Services;
using BG3ModdingDashboard.Views;

namespace BG3ModdingDashboard.Tests;

internal sealed class MockProcessStarter : IProcessStarter
{
    public List<ProcessStartInfo> Started { get; } = new();

    public void Start(ProcessStartInfo startInfo)
    {
        Started.Add(startInfo);
    }
}

internal static class Program
{
    private static void Assert(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException("ASSERTION FAILED: " + message);
        }
    }

    private static void AssertThrows<TEx>(Action action, string message) where TEx : Exception
    {
        try
        {
            action();
        }
        catch (TEx)
        {
            return;
        }
        throw new InvalidOperationException($"Expected {typeof(TEx).Name}: {message}");
    }

    [STAThread]
    private static int Main()
    {
        Console.OutputEncoding = Encoding.UTF8;
        var tempDir = Directory.CreateTempSubdirectory("bg3_dash_test_");

        try
        {
            TestDefaultSeedAndUtf8Persistence(tempDir.FullName);
            TestValidatorsAndCardCrud(tempDir.FullName);
            TestLauncherServiceWithMocks(tempDir.FullName);
            TestTodosNotesSettingsAndSections(tempDir.FullName);
            TestIconLibraryGeometries();
            TestShellDropHelper(tempDir.FullName);
            TestAppIconExtractionAndTheming(tempDir.FullName);
            TestCompactModeAndIconSettingsPersistence(tempDir.FullName);
            TestUpdateServiceParsingAndVersions();
            TestScreenBoundsAndEdgeSnapping();
            TestDockAndGlassSettingsPersistence(tempDir.FullName);
            TestDockHoverLabelPlacement();
            TestSnippetTemplatesAndStepsPersistence(tempDir.FullName);
            TestWpfXamlInstantiation(tempDir.FullName);
            TestClipboardHelperAndCodeBlockEditing(tempDir.FullName);
            TestUuidStoreAndSubstitution(tempDir.FullName);

            Console.WriteLine("ALL 16 TEST SUITES PASSED.");
            return 0;
        }
        finally
        {
            tempDir.Delete(recursive: true);
        }
    }

    private static void TestDefaultSeedAndUtf8Persistence(string root)
    {
        var cfgPath = Path.Combine(root, "seed_config.json");
        var store = new ConfigService(cfgPath);
        var cfg = store.Load();

        Assert(File.Exists(cfgPath), "dashboard_config.json should be created on first load");
        Assert(cfg.Sections.Count == 4, "Should have 4 default sections");
        Assert(cfg.Sections[0].Title == "Játék & Eszközök", "Hungarian section title preserved");
        Assert(cfg.Cards.Count == 13, "Should have 13 default cards");

        var bg3 = cfg.Cards.FirstOrDefault(c => c.Id == "bg3-game");
        Assert(bg3 is not null && bg3.Type == CardTypes.SplitApp, "BG3 split card missing");
        Assert(bg3!.Left?.Label == "Vulkan / Main", "Left split label mismatch");
        Assert(bg3.Right?.Label == "DX11", "Right split label mismatch");

        var rawJson = File.ReadAllText(cfgPath, Encoding.UTF8);
        Assert(rawJson.Contains("Játék & Eszközök", StringComparison.Ordinal), "UTF-8 Hungarian characters must not be escaped");
        Console.WriteLine("PASS: TestDefaultSeedAndUtf8Persistence");
    }

    private static void TestValidatorsAndCardCrud(string root)
    {
        Assert(InputValidator.SanitizePath("  \"C:\\Modding\\Test Dir\"  ") == @"C:\Modding\Test Dir", "Quote stripping failed");

        Assert(InputValidator.TryValidateHttpUrl("https://drive.google.com/drive/my-drive", out _, out _), "Valid https URL failed");
        Assert(!InputValidator.TryValidateHttpUrl("ftp://bad.example", out _, out _), "ftp URL should fail");
        Assert(!InputValidator.TryValidateHttpUrl("javascript:alert(1)", out _, out _), "javascript URL should fail");
        Assert(!InputValidator.TryValidateHttpUrl("not a url", out _, out _), "invalid URL should fail");

        var cfgPath = Path.Combine(root, "crud_config.json");
        var store = new ConfigService(cfgPath);
        var cfg = store.Load();

        var folder = store.AddCard(cfg, new CardConfig
        {
            SectionId = "art_3d",
            Type = CardTypes.Folder,
            Title = "Teszt Mappa",
            Path = " \"C:\\Modding\\Assets\" ",
            Icon = "folder",
            AccentColor = "#38B87C",
        });
        Assert(folder.Path == @"C:\Modding\Assets", "Sanitized path not saved");
        Assert(folder.AccentColor == "#38b87c", "Accent color normalized");

        var split = store.AddCard(cfg, new CardConfig
        {
            SectionId = "game_tools",
            Type = CardTypes.SplitApp,
            Title = "Split Teszt",
            Icon = "dragon",
            AccentColor = "#d4a853",
            Left = new SplitSideConfig { Label = "Bal", Path = @"C:\A\left.exe" },
            Right = new SplitSideConfig { Label = "Jobb", Path = @"C:\B\right.exe" },
        });

        var updated = store.UpdateCard(cfg, split.Id, new CardConfig
        {
            SectionId = "game_tools",
            Type = CardTypes.SplitApp,
            Title = "Split Frissítve",
            Icon = "swords",
            AccentColor = "#e05263",
            Left = new SplitSideConfig { Label = "Vulkan Új", Path = @"C:\A\v.exe" },
            Right = new SplitSideConfig { Label = "DX11 Új", Path = @"C:\B\dx.exe" },
        });
        Assert(updated.Left?.Label == "Vulkan Új" && updated.Right?.Label == "DX11 Új", "Split update failed");

        // Reorder across sections
        store.MoveCardToSectionEnd(cfg, folder.Id, "custom");
        var reloaded = store.Load();
        var reloadedFolder = reloaded.Cards.First(c => c.Id == folder.Id);
        Assert(reloadedFolder.SectionId == "custom", "Cross-section move did not persist");

        // Move within section
        var moved = store.MoveCardWithinSection(reloaded, folder.Id, -1);
        Assert(moved, "Move within section should succeed");

        store.DeleteCard(reloaded, folder.Id);
        store.DeleteCard(reloaded, split.Id);
        AssertThrows<KeyNotFoundException>(() => store.DeleteCard(reloaded, split.Id), "Deleting missing card should throw");

        Console.WriteLine("PASS: TestValidatorsAndCardCrud");
    }

    private static void TestLauncherServiceWithMocks(string root)
    {
        var realFolder = Path.Combine(root, "MyModFolder");
        Directory.CreateDirectory(realFolder);

        var appDirA = Path.Combine(root, "AppA");
        var appDirB = Path.Combine(root, "AppB");
        Directory.CreateDirectory(appDirA);
        Directory.CreateDirectory(appDirB);
        var exeA = Path.Combine(appDirA, "tool_a.exe");
        var exeB = Path.Combine(appDirB, "tool_b.exe");
        File.WriteAllText(exeA, "stub");
        File.WriteAllText(exeB, "stub");

        var starter = new MockProcessStarter();
        var launcher = new LauncherService(starter);

        // Folder launch
        launcher.LaunchCard(new CardConfig { Id = "f1", Type = CardTypes.Folder, Title = "Mappa", Path = realFolder });
        Assert(starter.Started.Last().FileName == realFolder && starter.Started.Last().UseShellExecute, "Folder launch mismatch");

        // Missing folder error
        AssertThrows<LaunchException>(() =>
            launcher.LaunchCard(new CardConfig { Id = "f2", Type = CardTypes.Folder, Title = "Missing", Path = Path.Combine(root, "MissingDir") }),
            "Missing folder must throw LaunchException");

        // App launch with WorkingDirectory
        launcher.LaunchCard(new CardConfig
        {
            Id = "a1",
            Type = CardTypes.App,
            Title = "App A",
            Path = exeA,
            Args = new List<string> { "-fast" },
        });
        var appPsi = starter.Started.Last();
        Assert(appPsi.FileName == exeA && appPsi.WorkingDirectory == appDirA && !appPsi.UseShellExecute, "App WorkingDirectory mismatch");
        Assert(appPsi.ArgumentList.Count == 1 && appPsi.ArgumentList[0] == "-fast", "App args mismatch");

        // Missing exe error
        AssertThrows<LaunchException>(() =>
            launcher.LaunchCard(new CardConfig { Id = "a2", Type = CardTypes.App, Title = "MissingExe", Path = Path.Combine(root, "none.exe") }),
            "Missing exe must throw LaunchException");

        // Split app left & right
        var split = new CardConfig
        {
            Id = "s1",
            Type = CardTypes.SplitApp,
            Title = "BG3",
            Left = new SplitSideConfig { Label = "Vulkan", Path = exeA },
            Right = new SplitSideConfig { Label = "DX11", Path = exeB },
        };
        launcher.LaunchCard(split, "left");
        Assert(starter.Started.Last().FileName == exeA && starter.Started.Last().WorkingDirectory == appDirA, "Split left mismatch");
        launcher.LaunchCard(split, "right");
        Assert(starter.Started.Last().FileName == exeB && starter.Started.Last().WorkingDirectory == appDirB, "Split right mismatch");

        // Link launch
        launcher.LaunchCard(new CardConfig { Id = "l1", Type = CardTypes.Link, Title = "Drive", Url = "https://drive.google.com/drive/my-drive" });
        Assert(starter.Started.Last().FileName == "https://drive.google.com/drive/my-drive" && starter.Started.Last().UseShellExecute, "Link launch mismatch");

        // LaunchAll partial success + failure
        var cfg = new DashboardConfig
        {
            Cards = new List<CardConfig>
            {
                new() { Id = "ok1", Type = CardTypes.App, Title = "OK App", Path = exeA, IncludeInLaunchAll = true },
                new() { Id = "bad1", Type = CardTypes.App, Title = "Bad App", Path = @"C:\Missing\bad.exe", IncludeInLaunchAll = true },
                new() { Id = "skip1", Type = CardTypes.App, Title = "Skip App", Path = exeB, IncludeInLaunchAll = false },
            },
        };
        var summary = launcher.LaunchAll(cfg);
        Assert(summary.Launched.Count == 1 && summary.Launched[0].CardId == "ok1", "LaunchAll launched count mismatch");
        Assert(summary.Failed.Count == 1 && summary.Failed[0].CardId == "bad1", "LaunchAll failed count mismatch");

        Console.WriteLine("PASS: TestLauncherServiceWithMocks");
    }

    private static void TestTodosNotesSettingsAndSections(string root)
    {
        var cfgPath = Path.Combine(root, "notes_config.json");
        var store = new ConfigService(cfgPath);
        var cfg = store.Load();

        var t1 = store.AddTodo(cfg, "DDS ikon export");
        var t2 = store.AddTodo(cfg, "Pak tesztelés");
        store.UpdateTodo(cfg, t1.Id, text: "DDS ikon export kész", done: true);
        var cleared = store.ClearCompletedTodos(cfg);
        Assert(cleared >= 1, "Should clear completed TODO");
        Assert(cfg.Todos.All(t => t.Id != t1.Id) && cfg.Todos.Any(t => t.Id == t2.Id), "Remaining TODO mismatch");

        store.DeleteTodo(cfg, t2.Id);
        store.UpdateNotes(cfg, "Árvíztűrő tükörfúrógép\nMod ID: 12345");
        store.UpdateNotesPanelOpen(cfg, false);
        store.SetSectionCollapsed(cfg, "art_3d", true);

        var reloaded = store.Load();
        Assert(reloaded.Notes.Contains("Árvíztűrő", StringComparison.Ordinal), "Notes UTF-8 persistence failed");
        Assert(!reloaded.Settings.NotesPanelOpen, "Settings persistence failed");
        Assert(reloaded.Sections.First(s => s.Id == "art_3d").Collapsed, "Section collapsed persistence failed");

        Console.WriteLine("PASS: TestTodosNotesSettingsAndSections");
    }

    private static void TestIconLibraryGeometries()
    {
        Assert(IconLibrary.All.Count == 19, "Expected 19 icons");
        foreach (var icon in IconLibrary.All)
        {
            var geom = IconLibrary.GetGeometry(icon.Id);
            Assert(geom is not null && !geom.IsEmpty(), $"Icon geometry empty for {icon.Id}");
        }
        Console.WriteLine("PASS: TestIconLibraryGeometries");
    }

    private static void TestShellDropHelper(string root)
    {
        var dropDir = Path.Combine(root, "DroppedFolder");
        Directory.CreateDirectory(dropDir);
        var folderCard = ShellDropHelper.CreateCardFromDroppedPath(dropDir, null, IconModes.AppOriginal);
        Assert(folderCard is not null && folderCard.Type == CardTypes.Folder && folderCard.Title == "DroppedFolder", "Dropped folder card mismatch");
        Assert(folderCard!.SectionId == "mod_projects", "Default dropped folder section mismatch");

        var fakeExe = Path.Combine(root, "CoolModTool.exe");
        File.WriteAllText(fakeExe, "stub");
        var exeCard = ShellDropHelper.CreateCardFromDroppedPath(fakeExe, null, IconModes.AppThemed);
        Assert(exeCard is not null && exeCard.Type == CardTypes.App && exeCard.Title == "CoolModTool", "Dropped exe card mismatch");
        Assert(exeCard!.SectionId == "game_tools" && exeCard.IconMode == IconModes.AppThemed, "Dropped exe section/iconMode mismatch");

        var urlFile = Path.Combine(root, "NexusMods.url");
        File.WriteAllText(urlFile, "[InternetShortcut]\r\nURL=https://www.nexusmods.com/baldursgate3\r\n");
        var urlCard = ShellDropHelper.CreateCardFromDroppedPath(urlFile, "custom", IconModes.AppOriginal);
        Assert(urlCard is not null && urlCard.Type == CardTypes.Link && urlCard.Url == "https://www.nexusmods.com/baldursgate3", "Dropped .url mismatch");

        var genericFile = Path.Combine(root, "ReadmeNotes.txt");
        File.WriteAllText(genericFile, "notes");
        var fileCard = ShellDropHelper.CreateCardFromDroppedPath(genericFile, null, IconModes.AppOriginal);
        Assert(fileCard is not null && fileCard.Type == CardTypes.App && fileCard.SectionId == "custom", "Dropped generic file mismatch");

        var textLink = ShellDropHelper.TryCreateCardFromDroppedText("https://bg3.wiki/wiki/Modding", null);
        Assert(textLink is not null && textLink.Type == CardTypes.Link && textLink.Title == "bg3.wiki", "Dropped URL text mismatch");
        Assert(ShellDropHelper.TryCreateCardFromDroppedText("not a url", null) is null, "Invalid dropped text should return null");

        Console.WriteLine("PASS: TestShellDropHelper");
    }

    private static void TestAppIconExtractionAndTheming(string root)
    {
        var missing = AppIconService.ResolveIconForPreview(Path.Combine(root, "no_such_app.exe"), IconModes.AppOriginal, "#d4a853");
        Assert(missing is null, "Missing file should return null icon");

        var icoPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Assets", "app.ico"));
        if (!File.Exists(icoPath))
        {
            // Fallback to Windows notepad.exe if running from another directory.
            icoPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "notepad.exe");
        }

        var orig = AppIconService.ResolveIconForPreview(icoPath, IconModes.AppOriginal, "#d4a853");
        Assert(orig is not null && orig.PixelWidth > 0 && orig.PixelHeight > 0, $"Original icon extraction failed for {icoPath}");

        var themed = AppIconService.ResolveIconForPreview(icoPath, IconModes.AppThemed, "#4b90f5");
        Assert(themed is not null && themed.PixelWidth == orig!.PixelWidth && themed.PixelHeight == orig.PixelHeight, "Themed icon dimensions mismatch");

        var notepadPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "notepad.exe");
        if (File.Exists(notepadPath))
        {
            var npBmp = AppIconService.ResolveIconForPreview(notepadPath, IconModes.AppThemed, "#e05263");
            Assert(npBmp is not null && npBmp.PixelWidth > 0, "notepad.exe themed icon extraction failed");
        }

        Console.WriteLine("PASS: TestAppIconExtractionAndTheming");
    }

    private static void TestCompactModeAndIconSettingsPersistence(string root)
    {
        var cfgPath = Path.Combine(root, "legacy_and_new.json");
        // Write a minimal legacy config without compactMode / appIconStyle / iconMode fields
        File.WriteAllText(cfgPath, """
        {
          "version": 1,
          "settings": { "notesPanelOpen": true },
          "sections": [ { "id": "game_tools", "title": "Játék & Eszközök", "icon": "swords", "collapsed": false } ],
          "cards": [
            { "id": "c1", "sectionId": "game_tools", "type": "app", "title": "Legacy App", "path": "C:\\Tools\\a.exe" }
          ],
          "todos": [],
          "notes": ""
        }
        """, Encoding.UTF8);

        var store = new ConfigService(cfgPath);
        var loaded = store.Load();
        Assert(!loaded.Settings.CompactMode, "Legacy CompactMode should default to false");
        Assert(loaded.Settings.AppIconStyle == GlobalIconStyles.PerCard, "Legacy AppIconStyle should default to per_card");
        Assert(loaded.Cards[0].IconMode == IconModes.Vector, "Legacy Card IconMode should default to vector");

        store.UpdateCompactMode(loaded, true);
        store.UpdateAppIconStyle(loaded, GlobalIconStyles.Themed);
        store.UpdateCardIconMode(loaded, "c1", IconModes.AppOriginal);
        loaded.Cards[0].CustomIconPath = @"C:\Tools\icon.png";
        store.Save(loaded);

        var reloaded = store.Load();
        Assert(reloaded.Settings.CompactMode, "CompactMode should persist as true");
        Assert(reloaded.Settings.AppIconStyle == GlobalIconStyles.Themed, "AppIconStyle should persist as themed");
        Assert(reloaded.Cards[0].IconMode == IconModes.AppOriginal, "Card IconMode should persist as app_original");
        Assert(reloaded.Cards[0].CustomIconPath == @"C:\Tools\icon.png", "CustomIconPath should persist");

        Console.WriteLine("PASS: TestCompactModeAndIconSettingsPersistence");
    }

    private static void TestUpdateServiceParsingAndVersions()
    {
        Assert(UpdateService.TryParseSemVer("v1.2.3", out var v123) && v123 == new Version(1, 2, 3), "SemVer v1.2.3 parse failed");
        Assert(UpdateService.TryParseSemVer("V2.0-beta.1", out var v200) && v200 == new Version(2, 0, 0), "SemVer prerelease parse failed");
        Assert(!UpdateService.TryParseSemVer("not-a-version", out _), "Invalid SemVer should fail");

        var newerJson = """
        {
          "tag_name": "v9.9.0",
          "html_url": "https://github.com/kobalint/BG3ModdingDashboard/releases/tag/v9.9.0",
          "body": "Test release",
          "assets": [
            {
              "name": "BG3ModdingDashboard.exe",
              "browser_download_url": "https://github.com/kobalint/BG3ModdingDashboard/releases/download/v9.9.0/BG3ModdingDashboard.exe"
            }
          ]
        }
        """;
        var resNewer = UpdateService.ParseLatestReleaseJson(newerJson, new Version(1, 1, 0));
        Assert(resNewer.IsUpdateAvailable, "Newer v9.9.0 release should mark update available");
        Assert(resNewer.LatestVersion == new Version(9, 9, 0), "LatestVersion mismatch");
        Assert(resNewer.DownloadUrl is not null && resNewer.DownloadUrl.EndsWith("BG3ModdingDashboard.exe", StringComparison.Ordinal), "DownloadUrl mismatch");

        var sameJson = newerJson.Replace("v9.9.0", "v1.1.0");
        var resSame = UpdateService.ParseLatestReleaseJson(sameJson, new Version(1, 1, 0));
        Assert(!resSame.IsUpdateAvailable, "Same version should not trigger update");

        Console.WriteLine("PASS: TestUpdateServiceParsingAndVersions");
    }

    private static void TestScreenBoundsAndEdgeSnapping()
    {
        var workArea = new Rect(0, 0, 1920, 1040);

        var leftSnap = ScreenBoundsHelper.DetectEdgeSnap(new Rect(10, 300, 70, 500), workArea, threshold: 24);
        Assert(leftSnap.Edge == DockEdges.Left && Math.Abs(leftSnap.Left - 6) < 0.1, "Left edge snap failed");

        var rightSnap = ScreenBoundsHelper.DetectEdgeSnap(new Rect(1840, 300, 70, 500), workArea, threshold: 24);
        Assert(rightSnap.Edge == DockEdges.Right, "Right edge snap failed");

        var topSnap = ScreenBoundsHelper.DetectEdgeSnap(new Rect(500, 12, 600, 68), workArea, threshold: 24);
        Assert(topSnap.Edge == DockEdges.Top && Math.Abs(topSnap.Top - 6) < 0.1, "Top edge snap failed");

        var bottomSnap = ScreenBoundsHelper.DetectEdgeSnap(new Rect(500, 962, 600, 68), workArea, threshold: 24);
        Assert(bottomSnap.Edge == DockEdges.Bottom, "Bottom edge snap failed");

        var free = ScreenBoundsHelper.DetectEdgeSnap(new Rect(500, 350, 600, 68), workArea, threshold: 24);
        Assert(free.Edge == DockEdges.None && Math.Abs(free.Left - 500) < 0.1 && Math.Abs(free.Top - 350) < 0.1, "Free position should not snap");

        // Overhanging horizontal dock dragged to right or left edge using cursor position
        var overhangRight = ScreenBoundsHelper.DetectEdgeSnap(
            new Rect(1500, 300, 800, 68),
            workArea,
            threshold: 28,
            cursorPos: new Point(1910, 334));
        Assert(overhangRight.Edge == DockEdges.Right, "Overhanging horizontal dock should snap to Right edge via cursor");

        var overhangLeft = ScreenBoundsHelper.DetectEdgeSnap(
            new Rect(-380, 300, 800, 68),
            workArea,
            threshold: 28,
            cursorPos: new Point(8, 334));
        Assert(overhangLeft.Edge == DockEdges.Left, "Overhanging horizontal dock should snap to Left edge via cursor");

        var clamped = ScreenBoundsHelper.ClampPositionToVisibleArea(5000, -400, 800, 600, workArea, workArea);
        Assert(clamped.X <= workArea.Right && clamped.Y >= workArea.Top, "Off-screen coordinates must clamp back into visible screen");

        Console.WriteLine("PASS: TestScreenBoundsAndEdgeSnapping");
    }

    private static void TestDockAndGlassSettingsPersistence(string root)
    {
        var cfgPath = Path.Combine(root, "dock_glass_config.json");
        var store = new ConfigService(cfgPath);
        var cfg = store.Load();

        Assert(!cfg.Settings.DockMode && cfg.Settings.DockEdge == DockEdges.None, "Default dock settings mismatch");
        Assert(!cfg.Settings.GlassTheme && cfg.Settings.AutoUpdateOnStartup, "Default glass/autoupdate settings mismatch");

        store.UpdateWindowBounds(cfg, 140, 95, 1180, 760, false);
        store.UpdateDockState(cfg, true, DockEdges.Right, 1842, 220);
        store.UpdateAlwaysOnTop(cfg, true);
        store.UpdateGlassTheme(cfg, true, 0.55);
        store.UpdateAutoUpdateOnStartup(cfg, false);

        var reloaded = store.Load();
        Assert(reloaded.Settings.WindowLeft == 140 && reloaded.Settings.WindowTop == 95, "Window position did not persist");
        Assert(reloaded.Settings.WindowWidth == 1180 && reloaded.Settings.WindowHeight == 760, "Window size did not persist");
        Assert(reloaded.Settings.DockMode && reloaded.Settings.DockEdge == DockEdges.Right, "Dock state did not persist");
        Assert(reloaded.Settings.DockLeft == 1842 && reloaded.Settings.DockTop == 220, "Dock coordinates did not persist");
        Assert(reloaded.Settings.AlwaysOnTop, "AlwaysOnTop did not persist");
        Assert(reloaded.Settings.GlassTheme && Math.Abs(reloaded.Settings.GlassOpacity - 0.55) < 0.01, "GlassTheme/Opacity did not persist");
        Assert(!reloaded.Settings.AutoUpdateOnStartup, "AutoUpdateOnStartup did not persist");

        Console.WriteLine("PASS: TestDockAndGlassSettingsPersistence");
    }

    private static void TestWpfXamlInstantiation(string root)
    {
        var cfgPath = Path.Combine(root, "wpf_smoke_config.json");
        var app = Application.Current ?? new Application();
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        app.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri(
                "pack://application:,,,/BG3ModdingDashboard;component/Theme/DarkRpgTheme.xaml",
                UriKind.Absolute),
        });

        var store = new ConfigService(cfgPath);
        var cfg = store.Load();

        // 1. Normal mode
        cfg.Settings.CompactMode = false;
        cfg.Settings.DockMode = false;
        cfg.Settings.GlassTheme = false;
        cfg.Settings.AppIconStyle = GlobalIconStyles.PerCard;
        store.Save(cfg);
        var normalWin = new MainWindow(cfgPath, enableUpdateCheck: false);
        normalWin.Close();

        // 2. Compact + Glass + Themed mode
        cfg.Settings.CompactMode = true;
        cfg.Settings.DockMode = false;
        cfg.Settings.GlassTheme = true;
        cfg.Settings.GlassOpacity = 0.65;
        cfg.Settings.AppIconStyle = GlobalIconStyles.Themed;
        store.Save(cfg);
        var compactGlassWin = new MainWindow(cfgPath, enableUpdateCheck: false);
        compactGlassWin.Close();

        // 3. RocketDock Horizontal (Top) + Glass mode
        cfg.Settings.DockMode = true;
        cfg.Settings.DockEdge = DockEdges.Top;
        cfg.Settings.GlassTheme = true;
        store.Save(cfg);
        var dockHorizWin = new MainWindow(cfgPath, enableUpdateCheck: false);
        Assert(dockHorizWin.DockHoverPopup != null, "DockHoverPopup must be instantiated");
        Assert(dockHorizWin.DockHoverPopup!.CustomPopupPlacementCallback != null, "DockHoverPopup placement callback must be wired");
        dockHorizWin.Close();

        // 4. RocketDock Vertical (Right) mode
        cfg.Settings.DockMode = true;
        cfg.Settings.DockEdge = DockEdges.Right;
        cfg.Settings.AlwaysOnTop = true;
        store.Save(cfg);
        var dockVertWin = new MainWindow(cfgPath, enableUpdateCheck: false);
        dockVertWin.Close();

        var seed = ConfigService.CreateDefaultConfig();
        var newDialog = new CardEditorDialog(seed.Sections);
        newDialog.Close();

        var bg3Split = seed.Cards.First(c => c.Type == CardTypes.SplitApp);
        bg3Split.IconMode = IconModes.AppThemed;
        var editDialog = new CardEditorDialog(seed.Sections, bg3Split);
        editDialog.Close();

        var settingsDialog = new SettingsDialog(cfg.Settings, cfgPath, () => { });
        settingsDialog.Close();

        Assert(!cfg.Settings.LinkSnippetWindowTopmost, "LinkSnippetWindowTopmost should default to false (independent toggles)");
        cfg.Settings.LinkSnippetWindowTopmost = false;
        cfg.Settings.AlwaysOnTop = true;
        cfg.Settings.SnippetWindowTopmost = false;
        var snippetPad = new SnippetPadWindow(cfg, store);
        Assert(snippetPad.FavoritesWrapPanel.Children.Count >= 2, "SnippetPadWindow should render default favorite pill buttons");
        Assert(snippetPad.StepsItemsHost.Children.Count >= 2, "SnippetPadWindow should render coding blocks for active template");
        Assert(!snippetPad.Topmost, "Independent mode should respect SnippetWindowTopmost even when AlwaysOnTop is true");
        cfg.Settings.LinkSnippetWindowTopmost = true;
        cfg.Settings.AlwaysOnTop = true;
        snippetPad.ApplyVisualTheme();
        Assert(snippetPad.Topmost, "Linked mode should enable SnippetPadWindow Topmost when AlwaysOnTop is true");
        cfg.Settings.AlwaysOnTop = false;
        snippetPad.ApplyVisualTheme();
        Assert(!snippetPad.Topmost, "Linked mode should disable SnippetPadWindow Topmost when AlwaysOnTop is false");
        cfg.Settings.LinkSnippetWindowTopmost = false;
        cfg.Settings.GlassTheme = false;
        snippetPad.ApplyVisualTheme();
        cfg.Settings.GlassTheme = true;
        cfg.Settings.GlassOpacity = 0.55;
        snippetPad.ApplyVisualTheme();
        snippetPad.Close();

        Console.WriteLine("PASS: TestWpfXamlInstantiation");
    }

    private static void TestSnippetTemplatesAndStepsPersistence(string root)
    {
        var defaultSeed = ConfigService.CreateDefaultConfig();
        Assert(defaultSeed.SnippetTemplates.Count == 2, "Default config should seed 2 starter snippet templates");
        Assert(defaultSeed.SnippetTemplates.All(t => t.IsFavorite && t.Steps.Count >= 2), "Starter templates should be favorited and contain steps");

        // Legacy config JSON missing "snippetTemplates" key should load starter templates gracefully
        var legacyPath = Path.Combine(root, "legacy_no_snippets.json");
        File.WriteAllText(legacyPath, "{\"version\":1,\"settings\":{},\"sections\":[],\"cards\":[],\"todos\":[],\"notes\":\"\"}", Encoding.UTF8);
        var legacyStore = new ConfigService(legacyPath);
        var legacyCfg = legacyStore.Load();
        Assert(legacyCfg.SnippetTemplates.Count == 2, "Legacy config without snippetTemplates key should populate default templates");

        // Explicit empty "snippetTemplates": [] must be preserved
        var emptyPath = Path.Combine(root, "explicit_empty_snippets.json");
        File.WriteAllText(emptyPath, "{\"version\":1,\"snippetTemplates\":[]}", Encoding.UTF8);
        var emptyStore = new ConfigService(emptyPath);
        var emptyCfg = emptyStore.Load();
        Assert(emptyCfg.SnippetTemplates.Count == 0, "Explicit empty snippetTemplates array must be preserved");

        // Full CRUD + Hungarian UTF-8 round-trip
        var tpl = emptyStore.AddSnippetTemplate(emptyCfg, "Konzol parancsok — Árvíztűrő", isFavorite: false);
        Assert(emptyCfg.SnippetTemplates.Count == 1 && !tpl.IsFavorite, "Added snippet template should persist");

        emptyStore.RenameSnippetTemplate(emptyCfg, tpl.Id, "SE Konzol Lépések");
        emptyStore.SetSnippetTemplateFavorite(emptyCfg, tpl.Id, true);

        var s1 = emptyStore.AddSnippetStep(emptyCfg, tpl.Id, "Első lépés magyarázata", "Osi.AddGold(Osi.GetHostCharacter(), 1000)");
        var s2 = emptyStore.AddSnippetStep(emptyCfg, tpl.Id, "Második útvonal", @"Public\MyMod\GUI\Assets");
        Assert(emptyStore.MoveSnippetStep(emptyCfg, tpl.Id, s2.Id, -1), "Moving second step up should succeed");
        emptyStore.UpdateSnippetStep(emptyCfg, tpl.Id, s2.Id, "Frissített útvonal", @"Public\MyMod\Textures\Icons");
        emptyStore.UpdateSnippetWindowBounds(emptyCfg, 120.5, 84.2, 360.0, 610.0);
        emptyStore.UpdateSnippetWindowTopmost(emptyCfg, false);
        emptyStore.UpdateSnippetActiveTemplate(emptyCfg, tpl.Id);

        var reloaded = emptyStore.Load();
        Assert(reloaded.SnippetTemplates.Count == 1, "Reloaded template count mismatch");
        var rTpl = reloaded.SnippetTemplates[0];
        Assert(rTpl.Name == "SE Konzol Lépések" && rTpl.IsFavorite, "Reloaded template name/favorite mismatch");
        Assert(rTpl.Steps.Count == 2 && rTpl.Steps[0].Id == s2.Id, "Reordered steps mismatch after reload");
        Assert(rTpl.Steps[0].Note == "Frissített útvonal" && rTpl.Steps[0].Command == @"Public\MyMod\Textures\Icons", "Updated step content mismatch");
        Assert(reloaded.Settings.SnippetWindowWidth == 360.0 && reloaded.Settings.SnippetWindowHeight == 610.0, "Snippet window bounds mismatch");
        Assert(!reloaded.Settings.SnippetWindowTopmost && reloaded.Settings.SnippetActiveTemplateId == tpl.Id, "Snippet settings mismatch");
        Assert(!reloaded.Settings.LinkSnippetWindowTopmost, "LinkSnippetWindowTopmost should default to false");

        // Independent mode: changing AlwaysOnTop does not affect SnippetWindowTopmost
        emptyStore.UpdateAlwaysOnTop(reloaded, true);
        Assert(reloaded.Settings.AlwaysOnTop && !reloaded.Settings.SnippetWindowTopmost, "Independent AlwaysOnTop should not overwrite SnippetWindowTopmost");

        // Linked mode: enabling link aligns and couples both toggles
        emptyStore.UpdateLinkSnippetWindowTopmost(reloaded, true);
        var linkedReload = emptyStore.Load();
        Assert(linkedReload.Settings.LinkSnippetWindowTopmost && linkedReload.Settings.SnippetWindowTopmost, "Enabling link should persist and align SnippetWindowTopmost with AlwaysOnTop");
        emptyStore.UpdateSnippetWindowTopmost(linkedReload, false);
        Assert(!linkedReload.Settings.AlwaysOnTop && !linkedReload.Settings.SnippetWindowTopmost, "Linked mode should sync SnippetWindowTopmost back to AlwaysOnTop");
        emptyStore.UpdateLinkSnippetWindowTopmost(linkedReload, false);
        emptyStore.UpdateAlwaysOnTop(linkedReload, true);
        Assert(linkedReload.Settings.AlwaysOnTop && !linkedReload.Settings.SnippetWindowTopmost, "Unlinking should restore independent toggles");
        reloaded = linkedReload;

        emptyStore.DeleteSnippetStep(reloaded, rTpl.Id, s1.Id);
        Assert(reloaded.SnippetTemplates[0].Steps.Count == 1, "DeleteSnippetStep failed");
        emptyStore.DeleteSnippetTemplate(reloaded, rTpl.Id);
        Assert(reloaded.SnippetTemplates.Count == 0 && reloaded.Settings.SnippetActiveTemplateId is null, "DeleteSnippetTemplate should clear active template");

        Console.WriteLine("PASS: TestSnippetTemplatesAndStepsPersistence");
    }

    private static void TestDockHoverLabelPlacement()
    {
        var popupSize = new Size(140, 44);
        var targetSize = new Size(48, 48);
        var expectedCenterX = (48.0 - 140.0) / 2.0;
        var expectedCenterY = (48.0 - 44.0) / 2.0;

        var topPlacements = MainWindow.ComputeDockHoverPopupPlacements(DockEdges.Top, popupSize, targetSize);
        Assert(topPlacements.Length >= 2, "Top edge should return primary and fallback placements");
        Assert(Math.Abs(topPlacements[0].Point.X - expectedCenterX) < 0.01, "Top hover label should be horizontally centered");
        Assert(Math.Abs(topPlacements[0].Point.Y - 52.0) < 0.01, "Top hover label should appear below icon");
        Assert(Math.Abs(topPlacements[1].Point.Y - (-48.0)) < 0.01, "Top hover label fallback should flip above icon");

        var floatPlacements = MainWindow.ComputeDockHoverPopupPlacements(DockEdges.None, popupSize, targetSize);
        Assert(Math.Abs(floatPlacements[0].Point.Y - 52.0) < 0.01, "Floating dock hover label should appear below icon");

        var bottomPlacements = MainWindow.ComputeDockHoverPopupPlacements(DockEdges.Bottom, popupSize, targetSize);
        Assert(Math.Abs(bottomPlacements[0].Point.X - expectedCenterX) < 0.01, "Bottom hover label should be horizontally centered");
        Assert(Math.Abs(bottomPlacements[0].Point.Y - (-48.0)) < 0.01, "Bottom hover label should appear above icon");
        Assert(Math.Abs(bottomPlacements[1].Point.Y - 52.0) < 0.01, "Bottom hover label fallback should flip below icon");

        var leftPlacements = MainWindow.ComputeDockHoverPopupPlacements(DockEdges.Left, popupSize, targetSize);
        Assert(Math.Abs(leftPlacements[0].Point.X - 52.0) < 0.01, "Left vertical dock hover label should appear to the right of icon");
        Assert(Math.Abs(leftPlacements[0].Point.Y - expectedCenterY) < 0.01, "Left vertical dock hover label should be vertically centered");

        var rightPlacements = MainWindow.ComputeDockHoverPopupPlacements(DockEdges.Right, popupSize, targetSize);
        Assert(Math.Abs(rightPlacements[0].Point.X - (-144.0)) < 0.01, "Right vertical dock hover label should appear to the left of icon");
        Assert(Math.Abs(rightPlacements[0].Point.Y - expectedCenterY) < 0.01, "Right vertical dock hover label should be vertically centered");

        Console.WriteLine("PASS: TestDockHoverLabelPlacement");
    }

    private static void TestClipboardHelperAndCodeBlockEditing(string root)
    {
        const string unicodeSample = "Osi.TemplateAddTo(\"uuid-árvíztűrő\", Osi.GetHostCharacter(), 1, 1)";
        var encoded = ClipboardHelper.EncodeUtf16ClipboardBytes(unicodeSample);
        Assert(encoded.Length >= 4 && encoded[^2] == 0 && encoded[^1] == 0, "Encoded clipboard buffer must end with UTF-16 null terminator");
        var decoded = Encoding.Unicode.GetString(encoded, 0, encoded.Length - 2);
        Assert(decoded == unicodeSample, "Encoded UTF-16 clipboard bytes should round-trip cleanly");

        var previous = ClipboardHelper.TryGetText();
        try
        {
            if (ClipboardHelper.TrySetText(unicodeSample, IntPtr.Zero, out var win32Err))
            {
                Assert(ClipboardHelper.TryGetText() == unicodeSample, "ClipboardHelper.TryGetText should read back exact UTF-16 text");

                const string multiLineSample = "Public\\MyMod\\Textures\\Icons\r\nPublic\\MyMod\\GUI\\Assets";
                Assert(ClipboardHelper.TrySetText(multiLineSample), "ClipboardHelper.TrySetText should write multiline text");
                Assert(ClipboardHelper.TryGetText() == multiLineSample, "ClipboardHelper.TryGetText should read back multiline text");
            }
            else if (win32Err == 5)
            {
                Console.WriteLine("  (Sandbox UI limit ERROR_ACCESS_DENIED=5 blocked SetClipboardData; Win32 path & UTF-16 encoding verified)");
            }
            else
            {
                Assert(false, $"Unexpected Win32 clipboard error: {win32Err}");
            }
        }
        finally
        {
            if (previous is not null)
            {
                ClipboardHelper.TrySetText(previous);
            }
        }

        // Verify Run inside a CodeBlock Border is recognized as interactive (prevents DragMove click-stealing & VisualTreeHelper crash)
        var codeRun = new System.Windows.Documents.Run("Osi.CreateAt(...)");
        var codeTb = new System.Windows.Controls.TextBlock();
        codeTb.Inlines.Add(codeRun);
        var codeBorder = new System.Windows.Controls.Border
        {
            Tag = "CodeBlock",
            Child = codeTb,
        };
        Assert(SnippetPadWindow.IsInsideInteractiveControl(codeRun), "Run inside CodeBlock must be treated as interactive control");

        var plainTb = new System.Windows.Controls.TextBlock { Text = "Header" };
        var plainBorder = new System.Windows.Controls.Border { Child = plainTb };
        Assert(!SnippetPadWindow.IsInsideInteractiveControl(plainTb), "Plain header text should allow window dragging");

        var cfgPath = Path.Combine(root, "edit_block_test_config.json");
        var store = new ConfigService(cfgPath);
        var cfg = store.Load();
        var firstTemplate = cfg.SnippetTemplates.First();
        var firstStep = firstTemplate.Steps.First();
        cfg.Settings.SnippetActiveTemplateId = firstTemplate.Id;
        store.Save(cfg);

        var pad = new SnippetPadWindow(cfg, store);

        System.Windows.Controls.TextBox? FindNamedTextBox(DependencyObject parent, string name)
        {
            foreach (var child in LogicalTreeHelper.GetChildren(parent))
            {
                if (child is System.Windows.Controls.TextBox tb && tb.Name == name)
                {
                    return tb;
                }
                if (child is DependencyObject dep)
                {
                    var found = FindNamedTextBox(dep, name);
                    if (found is not null) return found;
                }
            }
            return null;
        }

        var codeBlockTb = FindNamedTextBox(pad.StepsItemsHost, "CodeBlockTextBox");
        Assert(codeBlockTb is not null, "Coding block should render a selectable CodeBlockTextBox");
        Assert(codeBlockTb!.IsReadOnly, "CodeBlockTextBox should be read-only for safe mouse selection and Ctrl+C");
        Assert(codeBlockTb.Text == firstStep.Command, "CodeBlockTextBox should contain the step command");
        Assert(SnippetPadWindow.IsInsideInteractiveControl(codeBlockTb), "CodeBlockTextBox must be treated as interactive so mouse selection does not drag the window");

        pad.BeginEditStep(firstStep.Id);

        var editBox = FindNamedTextBox(pad.StepsItemsHost, "InlineCodeEditBox");
        Assert(editBox is not null, "BeginEditStep should render InlineCodeEditBox inside StepsItemsHost");
        Assert(!editBox!.IsReadOnly, "InlineCodeEditBox should be editable");
        Assert(editBox.Text == firstStep.Command, "InlineCodeEditBox should be prefilled with the step command");
        pad.Close();

        Console.WriteLine("PASS: TestClipboardHelperAndCodeBlockEditing");
    }

    private static void TestUuidStoreAndSubstitution(string root)
    {
        // 1. Clipboard extraction
        Assert(UuidSubstitutionHelper.ExtractUuidFromClipboard("3a6bf1fb-2785-406a-85d4-6bd247714591") == "3a6bf1fb-2785-406a-85d4-6bd247714591", "Raw UUID extraction failed");
        Assert(UuidSubstitutionHelper.ExtractUuidFromClipboard("  \"3a6bf1fb-2785-406a-85d4-6bd247714591\"  ") == "3a6bf1fb-2785-406a-85d4-6bd247714591", "Quoted UUID extraction failed");
        Assert(UuidSubstitutionHelper.ExtractUuidFromClipboard("WPN_Wildmajack_3a6bf1fb-2785-406a-85d4-6bd247714591") == "3a6bf1fb-2785-406a-85d4-6bd247714591", "Prefixed handle UUID extraction failed");
        Assert(UuidSubstitutionHelper.ExtractUuidFromClipboard("<attribute id=\"MapKey\" type=\"FixedString\" value=\"3a6bf1fb-2785-406a-85d4-6bd247714591\"/>") == "3a6bf1fb-2785-406a-85d4-6bd247714591", "XML MapKey UUID extraction failed");
        Assert(UuidSubstitutionHelper.ExtractUuidFromClipboard("not-a-uuid-at-all") == string.Empty, "Non-UUID clipboard text should return empty");

        // 2. Substitution across real BG3 commands & placeholders
        const string newUuid = "11111111-2222-3333-4444-555555555555";
        Assert(
            UuidSubstitutionHelper.ApplyUuid("newbox = Osi.CreateAt(\"3a6bf1fb-2785-406a-85d4-6bd247714591\", -661.3, 0.5, -199.6, 0, 1, \"\")", newUuid)
                == $"newbox = Osi.CreateAt(\"{newUuid}\", -661.3, 0.5, -199.6, 0, 1, \"\")",
            "Existing UUID replacement failed");

        Assert(
            UuidSubstitutionHelper.ApplyUuid("Osi.TemplateAddTo(\"TemplateId\", \"InventoryHolderId\", 1, 1)", newUuid)
                == $"Osi.TemplateAddTo(\"{newUuid}\", \"InventoryHolderId\", 1, 1)",
            "TemplateId placeholder should be replaced while InventoryHolderId stays untouched");

        Assert(
            UuidSubstitutionHelper.ApplyUuid("Osi.TemplateAddTo(\"ITEM_ROOT_TEMPLATE_UUID\", Osi.GetHostCharacter(), 1, 1)", newUuid)
                == $"Osi.TemplateAddTo(\"{newUuid}\", Osi.GetHostCharacter(), 1, 1)",
            "ITEM_ROOT_TEMPLATE_UUID placeholder replacement failed");

        Assert(UuidSubstitutionHelper.ApplyUuid("Osi.Test(\"{UUID}\")", newUuid) == $"Osi.Test(\"{newUuid}\")", "{UUID} placeholder failed");
        Assert(UuidSubstitutionHelper.ApplyUuid("Osi.Test(\"{{UUID}}\")", newUuid) == $"Osi.Test(\"{newUuid}\")", "{{UUID}} placeholder failed");
        Assert(UuidSubstitutionHelper.ApplyUuid("Osi.Test(\"<UUID>\")", newUuid) == $"Osi.Test(\"{newUuid}\")", "<UUID> placeholder failed");
        Assert(UuidSubstitutionHelper.ApplyUuid("Tooltips/Icons", newUuid) == "Tooltips/Icons", "Non-UUID path must remain unchanged");
        Assert(UuidSubstitutionHelper.ApplyUuid("Osi.TemplateAddTo(\"TemplateId\", \"InventoryHolderId\", 1, 1)", null) == "Osi.TemplateAddTo(\"TemplateId\", \"InventoryHolderId\", 1, 1)", "Null active UUID must leave command untouched");

        // 3. ConfigService CRUD & persistence round-trip
        var cfgPath = Path.Combine(root, "uuid_store_test_config.json");
        var store = new ConfigService(cfgPath);
        var cfg = store.Load();
        var added = store.AddUuidEntry(cfg, "Wildmajack", newUuid);
        Assert(cfg.SavedUuids.Count == 1 && cfg.Settings.SnippetActiveUuidId == added.Id, "AddUuidEntry should persist and activate entry");

        var reloaded = store.Load();
        Assert(reloaded.SavedUuids.Count == 1 && reloaded.SavedUuids[0].Name == "Wildmajack" && reloaded.SavedUuids[0].Uuid == newUuid, "Reloaded UUID entry mismatch");

        const string updatedUuid = "aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee";
        store.UpdateUuidEntry(reloaded, added.Id, "Wildmajack", updatedUuid);
        var reloadedAfterEdit = store.Load();
        Assert(reloadedAfterEdit.SavedUuids[0].Uuid == updatedUuid, "Updated UUID should persist");

        // 4. SnippetPadWindow UI integration: substitution, dropdown inline edit, auto-fill add bar
        var firstTemplate = reloadedAfterEdit.SnippetTemplates.First();
        reloadedAfterEdit.Settings.SnippetActiveTemplateId = firstTemplate.Id;
        store.Save(reloadedAfterEdit);
        var pad = new SnippetPadWindow(reloadedAfterEdit, store);

        System.Windows.Controls.TextBox? FindNamedTextBox(DependencyObject parent, string name)
        {
            foreach (var child in LogicalTreeHelper.GetChildren(parent))
            {
                if (child is System.Windows.Controls.TextBox tb && tb.Name == name)
                {
                    return tb;
                }
                if (child is DependencyObject dep)
                {
                    var found = FindNamedTextBox(dep, name);
                    if (found is not null) return found;
                }
            }
            return null;
        }

        var codeBox = FindNamedTextBox(pad.StepsItemsHost, "CodeBlockTextBox");
        Assert(codeBox is not null && codeBox.Text.Contains(updatedUuid, StringComparison.Ordinal), "Active UUID should automatically populate CodeBlockTextBox");

        pad.BeginEditUuidInDropdown(added.Id);
        var dropdownEdit = FindNamedTextBox(pad.UuidDropdownItemsHost, "DropdownUuidEditBox");
        Assert(dropdownEdit is not null && dropdownEdit.Text == updatedUuid, "Pencil edit in dropdown should swap row to editable UUID TextBox");

        pad.OpenAddUuidBarWithText("99999999-8888-7777-6666-555555555555");
        Assert(pad.UuidAddBar.Visibility == Visibility.Visible, "Add UUID bar should become visible");
        Assert(pad.NewUuidValueInput.Text == "99999999-8888-7777-6666-555555555555", "Add UUID bar should prefill extracted clipboard UUID");
        pad.Close();

        store.DeleteUuidEntry(reloadedAfterEdit, added.Id);
        Assert(reloadedAfterEdit.SavedUuids.Count == 0 && reloadedAfterEdit.Settings.SnippetActiveUuidId is null, "DeleteUuidEntry should clear active UUID");

        Console.WriteLine("PASS: TestUuidStoreAndSubstitution");
    }
}
