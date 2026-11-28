using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using BG3ModdingDashboard.Models;

namespace BG3ModdingDashboard.Services;

public sealed class ConfigService
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly object _lock = new();

    public string ConfigPath { get; }

    public ConfigService(string? configPath = null)
    {
        ConfigPath = string.IsNullOrWhiteSpace(configPath)
            ? Path.Combine(AppContext.BaseDirectory, "dashboard_config.json")
            : Path.GetFullPath(configPath);
    }

    public DashboardConfig Load()
    {
        lock (_lock)
        {
            if (!File.Exists(ConfigPath))
            {
                var seed = CreateDefaultConfig();
                Save(seed);
                return seed;
            }

            var json = File.ReadAllText(ConfigPath, Utf8NoBom);
            var config = JsonSerializer.Deserialize<DashboardConfig>(json, JsonOptions);
            if (config is null)
            {
                config = CreateDefaultConfig();
                Save(config);
            }
            config.Settings ??= new AppSettings();
            config.Settings.AppIconStyle = GlobalIconStyles.Normalize(config.Settings.AppIconStyle);
            config.Settings.DockEdge = DockEdges.Normalize(config.Settings.DockEdge);
            config.Settings.GlassOpacity = Math.Clamp(
                config.Settings.GlassOpacity is <= 0 or double.NaN ? 0.72 : config.Settings.GlassOpacity,
                0.25,
                0.95);
            if (string.IsNullOrWhiteSpace(config.Settings.UpdateRepo))
            {
                config.Settings.UpdateRepo = "kobalint/BG3ModdingDashboard";
            }
            config.Sections ??= new List<SectionConfig>();
            config.Cards ??= new List<CardConfig>();
            foreach (var card in config.Cards)
            {
                card.IconMode = IconModes.Normalize(card.IconMode);
            }
            config.Todos ??= new List<TodoItem>();
            config.Notes ??= string.Empty;
            return config;
        }
    }

    public void Save(DashboardConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        lock (_lock)
        {
            var dir = Path.GetDirectoryName(ConfigPath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var tmpPath = ConfigPath + ".tmp";
            var json = JsonSerializer.Serialize(config, JsonOptions) + "\n";
            File.WriteAllText(tmpPath, json, Utf8NoBom);
            File.Move(tmpPath, ConfigPath, overwrite: true);
        }
    }

    public CardConfig AddCard(DashboardConfig config, CardConfig newCard)
    {
        lock (_lock)
        {
            EnsureSectionExists(config, newCard.SectionId);
            var copy = newCard.Clone();
            copy.Id = $"card-{Guid.NewGuid().ToString("N")[..8]}";
            InputValidator.ValidateAndNormalizeCard(copy);
            config.Cards.Add(copy);
            Save(config);
            return copy;
        }
    }

    public CardConfig UpdateCard(DashboardConfig config, string cardId, CardConfig updatedCard)
    {
        lock (_lock)
        {
            EnsureSectionExists(config, updatedCard.SectionId);
            var index = config.Cards.FindIndex(c => c.Id == cardId);
            if (index < 0)
            {
                throw new KeyNotFoundException($"A megadott gomb nem található: {cardId}");
            }

            var copy = updatedCard.Clone();
            copy.Id = cardId;
            InputValidator.ValidateAndNormalizeCard(copy);
            config.Cards[index] = copy;
            Save(config);
            return copy;
        }
    }

    public void DeleteCard(DashboardConfig config, string cardId)
    {
        lock (_lock)
        {
            var removed = config.Cards.RemoveAll(c => c.Id == cardId);
            if (removed == 0)
            {
                throw new KeyNotFoundException($"A megadott gomb nem található: {cardId}");
            }
            Save(config);
        }
    }

    public bool MoveCardWithinSection(DashboardConfig config, string cardId, int delta)
    {
        lock (_lock)
        {
            var card = config.Cards.FirstOrDefault(c => c.Id == cardId);
            if (card is null) return false;

            var sectionIndices = new List<int>();
            for (var i = 0; i < config.Cards.Count; i++)
            {
                if (config.Cards[i].SectionId == card.SectionId)
                {
                    sectionIndices.Add(i);
                }
            }

            var pos = sectionIndices.FindIndex(idx => config.Cards[idx].Id == cardId);
            var swapPos = pos + delta;
            if (pos < 0 || swapPos < 0 || swapPos >= sectionIndices.Count)
            {
                return false;
            }

            var idxA = sectionIndices[pos];
            var idxB = sectionIndices[swapPos];
            (config.Cards[idxA], config.Cards[idxB]) = (config.Cards[idxB], config.Cards[idxA]);
            Save(config);
            return true;
        }
    }

    public void MoveCardRelativeToTarget(
        DashboardConfig config,
        string draggedCardId,
        string targetCardId,
        string targetSectionId,
        bool insertAfter)
    {
        lock (_lock)
        {
            EnsureSectionExists(config, targetSectionId);
            var draggedIdx = config.Cards.FindIndex(c => c.Id == draggedCardId);
            if (draggedIdx < 0 || draggedCardId == targetCardId) return;

            var dragged = config.Cards[draggedIdx];
            config.Cards.RemoveAt(draggedIdx);
            dragged.SectionId = targetSectionId;

            var targetIdx = config.Cards.FindIndex(c => c.Id == targetCardId);
            if (targetIdx < 0)
            {
                config.Cards.Add(dragged);
            }
            else
            {
                config.Cards.Insert(insertAfter ? targetIdx + 1 : targetIdx, dragged);
            }

            Save(config);
        }
    }

    public void MoveCardToSectionEnd(DashboardConfig config, string draggedCardId, string targetSectionId)
    {
        lock (_lock)
        {
            EnsureSectionExists(config, targetSectionId);
            var draggedIdx = config.Cards.FindIndex(c => c.Id == draggedCardId);
            if (draggedIdx < 0) return;

            var dragged = config.Cards[draggedIdx];
            config.Cards.RemoveAt(draggedIdx);
            dragged.SectionId = targetSectionId;

            var lastInSection = -1;
            for (var i = 0; i < config.Cards.Count; i++)
            {
                if (config.Cards[i].SectionId == targetSectionId)
                {
                    lastInSection = i;
                }
            }

            if (lastInSection < 0)
            {
                config.Cards.Add(dragged);
            }
            else
            {
                config.Cards.Insert(lastInSection + 1, dragged);
            }

            Save(config);
        }
    }

    public TodoItem AddTodo(DashboardConfig config, string text)
    {
        lock (_lock)
        {
            var cleaned = (text ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(cleaned))
            {
                throw new ArgumentException("A teendő szövege nem lehet üres.");
            }

            var item = new TodoItem
            {
                Id = $"todo-{Guid.NewGuid().ToString("N")[..8]}",
                Text = cleaned,
                Done = false,
                CreatedAt = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ"),
            };
            config.Todos.Add(item);
            Save(config);
            return item;
        }
    }

    public void UpdateTodo(DashboardConfig config, string todoId, string? text = null, bool? done = null)
    {
        lock (_lock)
        {
            var item = config.Todos.FirstOrDefault(t => t.Id == todoId)
                ?? throw new KeyNotFoundException($"A megadott teendő nem található: {todoId}");

            if (text is not null)
            {
                var cleaned = text.Trim();
                if (string.IsNullOrEmpty(cleaned))
                {
                    throw new ArgumentException("A teendő szövege nem lehet üres.");
                }
                item.Text = cleaned;
            }
            if (done.HasValue)
            {
                item.Done = done.Value;
            }
            Save(config);
        }
    }

    public void DeleteTodo(DashboardConfig config, string todoId)
    {
        lock (_lock)
        {
            var removed = config.Todos.RemoveAll(t => t.Id == todoId);
            if (removed == 0)
            {
                throw new KeyNotFoundException($"A megadott teendő nem található: {todoId}");
            }
            Save(config);
        }
    }

    public int ClearCompletedTodos(DashboardConfig config)
    {
        lock (_lock)
        {
            var removed = config.Todos.RemoveAll(t => t.Done);
            if (removed > 0)
            {
                Save(config);
            }
            return removed;
        }
    }

    public void UpdateNotes(DashboardConfig config, string notes)
    {
        lock (_lock)
        {
            config.Notes = notes ?? string.Empty;
            Save(config);
        }
    }

    public void UpdateNotesPanelOpen(DashboardConfig config, bool isOpen)
    {
        lock (_lock)
        {
            config.Settings.NotesPanelOpen = isOpen;
            Save(config);
        }
    }

    public void UpdateCompactMode(DashboardConfig config, bool compactMode)
    {
        lock (_lock)
        {
            config.Settings.CompactMode = compactMode;
            Save(config);
        }
    }

    public void UpdateAppIconStyle(DashboardConfig config, string appIconStyle)
    {
        lock (_lock)
        {
            config.Settings.AppIconStyle = GlobalIconStyles.Normalize(appIconStyle);
            Save(config);
        }
    }

    public void UpdateCardIconMode(DashboardConfig config, string cardId, string iconMode)
    {
        lock (_lock)
        {
            var card = config.Cards.FirstOrDefault(c => c.Id == cardId)
                ?? throw new KeyNotFoundException($"A megadott gomb nem található: {cardId}");
            card.IconMode = IconModes.Normalize(iconMode);
            Save(config);
        }
    }

    public void UpdateWindowBounds(
        DashboardConfig config,
        double left,
        double top,
        double width,
        double height,
        bool maximized)
    {
        lock (_lock)
        {
            if (!double.IsNaN(left) && !double.IsInfinity(left)) config.Settings.WindowLeft = Math.Round(left, 1);
            if (!double.IsNaN(top) && !double.IsInfinity(top)) config.Settings.WindowTop = Math.Round(top, 1);
            if (!double.IsNaN(width) && width > 100) config.Settings.WindowWidth = Math.Round(width, 1);
            if (!double.IsNaN(height) && height > 100) config.Settings.WindowHeight = Math.Round(height, 1);
            config.Settings.WindowMaximized = maximized;
            Save(config);
        }
    }

    public void UpdateDockState(
        DashboardConfig config,
        bool dockMode,
        string dockEdge,
        double? dockLeft,
        double? dockTop)
    {
        lock (_lock)
        {
            config.Settings.DockMode = dockMode;
            config.Settings.DockEdge = DockEdges.Normalize(dockEdge);
            if (dockLeft.HasValue && !double.IsNaN(dockLeft.Value) && !double.IsInfinity(dockLeft.Value))
            {
                config.Settings.DockLeft = Math.Round(dockLeft.Value, 1);
            }
            if (dockTop.HasValue && !double.IsNaN(dockTop.Value) && !double.IsInfinity(dockTop.Value))
            {
                config.Settings.DockTop = Math.Round(dockTop.Value, 1);
            }
            Save(config);
        }
    }

    public void UpdateAlwaysOnTop(DashboardConfig config, bool alwaysOnTop)
    {
        lock (_lock)
        {
            config.Settings.AlwaysOnTop = alwaysOnTop;
            Save(config);
        }
    }

    public void UpdateGlassTheme(DashboardConfig config, bool glassTheme, double? opacity = null)
    {
        lock (_lock)
        {
            config.Settings.GlassTheme = glassTheme;
            if (opacity.HasValue)
            {
                config.Settings.GlassOpacity = Math.Clamp(opacity.Value, 0.25, 0.95);
            }
            Save(config);
        }
    }

    public void UpdateAutoUpdateOnStartup(DashboardConfig config, bool enabled)
    {
        lock (_lock)
        {
            config.Settings.AutoUpdateOnStartup = enabled;
            Save(config);
        }
    }

    public void SetSectionCollapsed(DashboardConfig config, string sectionId, bool collapsed)
    {
        lock (_lock)
        {
            var section = config.Sections.FirstOrDefault(s => s.Id == sectionId)
                ?? throw new KeyNotFoundException($"A megadott szekció nem található: {sectionId}");
            section.Collapsed = collapsed;
            Save(config);
        }
    }

    private static void EnsureSectionExists(DashboardConfig config, string sectionId)
    {
        if (!config.Sections.Any(s => s.Id == sectionId))
        {
            throw new KeyNotFoundException($"A megadott szekció nem található: {sectionId}");
        }
    }

    public static DashboardConfig CreateDefaultConfig()
    {
        var now = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");
        return new DashboardConfig
        {
            Version = 1,
            Settings = new AppSettings { NotesPanelOpen = true },
            Sections = new List<SectionConfig>
            {
                new() { Id = "game_tools", Title = "Játék & Eszközök", Icon = "swords" },
                new() { Id = "mod_projects", Title = "Modprojektek", Icon = "package" },
                new() { Id = "art_3d", Title = "3D & Art Mappák", Icon = "palette" },
                new() { Id = "custom", Title = "Egyéb / Egyedi gombok", Icon = "compass" },
            },
            Cards = new List<CardConfig>
            {
                new()
                {
                    Id = "bg3-game",
                    SectionId = "game_tools",
                    Type = CardTypes.SplitApp,
                    Title = "Baldur's Gate 3",
                    Subtitle = "Két indítási mód egy kártyán",
                    Icon = "dragon",
                    AccentColor = "#d4a853",
                    IncludeInLaunchAll = false,
                    Left = new SplitSideConfig
                    {
                        Label = "Vulkan / Main",
                        Path = @"C:\Program Files (x86)\Steam\steamapps\common\Baldurs Gate 3\bin\bg3.exe",
                    },
                    Right = new SplitSideConfig
                    {
                        Label = "DX11",
                        Path = @"C:\Program Files (x86)\Steam\steamapps\common\Baldurs Gate 3\bin\bg3_dx11.exe",
                    },
                },
                new()
                {
                    Id = "bg3-toolkit",
                    SectionId = "game_tools",
                    Type = CardTypes.App,
                    Title = "BG3 Toolkit",
                    Subtitle = "Hivatalos Larian mod szerkesztő",
                    Icon = "wrench",
                    AccentColor = "#e05263",
                    IncludeInLaunchAll = true,
                    Path = @"C:\Program Files (x86)\Steam\steamapps\common\Baldurs Gate 3 Toolkit\BG3Toolkit.exe",
                    Args = new List<string>(),
                },
                new()
                {
                    Id = "bg3-mm",
                    SectionId = "game_tools",
                    Type = CardTypes.App,
                    Title = "BG3 Mod Manager (BG3MM)",
                    Subtitle = "Load order és .pak kezelés",
                    Icon = "layers",
                    AccentColor = "#9b72f2",
                    IncludeInLaunchAll = true,
                    Path = @"C:\Tools\BG3ModManager\BG3ModManager.exe",
                    Args = new List<string>(),
                },
                new()
                {
                    Id = "bg3-modpack-tools",
                    SectionId = "game_tools",
                    Type = CardTypes.App,
                    Title = "BG3ModpackTools",
                    Subtitle = "Csomagolás és LSX/LSF eszközök",
                    Icon = "box",
                    AccentColor = "#4b90f5",
                    IncludeInLaunchAll = true,
                    Path = @"C:\Tools\BG3ModpackTools\BG3ModpackTools.exe",
                    Args = new List<string>(),
                },
                new()
                {
                    Id = "blender-36",
                    SectionId = "game_tools",
                    Type = CardTypes.App,
                    Title = "Blender 3.6",
                    Subtitle = "3D modellek és GR2 export",
                    Icon = "cube",
                    AccentColor = "#e8873c",
                    IncludeInLaunchAll = false,
                    Path = @"C:\Program Files\Blender Foundation\Blender 3.6\blender.exe",
                    Args = new List<string>(),
                },
                new()
                {
                    Id = "image-editor",
                    SectionId = "game_tools",
                    Type = CardTypes.App,
                    Title = "Képszerkesztő",
                    Subtitle = "Photoshop / GIMP / Paint.NET",
                    Icon = "brush",
                    AccentColor = "#2cb8b8",
                    IncludeInLaunchAll = false,
                    Path = @"C:\Program Files\GIMP 2\bin\gimp-2.10.exe",
                    Args = new List<string>(),
                },
                new()
                {
                    Id = "folder-mymods",
                    SectionId = "mod_projects",
                    Type = CardTypes.Folder,
                    Title = "Modprojektek (MyMods)",
                    Subtitle = "Aktív mod forrásfájlok és projektek",
                    Icon = "folder_code",
                    AccentColor = "#d4a853",
                    Path = @"C:\Modding\BG3 Modding\MyMods",
                },
                new()
                {
                    Id = "folder-appdata-mods",
                    SectionId = "mod_projects",
                    Type = CardTypes.Folder,
                    Title = "BG3 Mods (AppData)",
                    Subtitle = "Helyi telepített .pak fájlok",
                    Icon = "folder",
                    AccentColor = "#38b87c",
                    Path = @"%LOCALAPPDATA%\Larian Studios\Baldur's Gate 3\Mods",
                },
                new()
                {
                    Id = "folder-3d-models",
                    SectionId = "art_3d",
                    Type = CardTypes.Folder,
                    Title = "3D Modellek",
                    Subtitle = "FBX, GR2 és Blender assetek",
                    Icon = "cube",
                    AccentColor = "#e8873c",
                    Path = @"C:\Modding\BG3 Modding\Assets\3D_Models",
                },
                new()
                {
                    Id = "folder-spell-icons",
                    SectionId = "art_3d",
                    Type = CardTypes.Folder,
                    Title = "Spell Ikonok",
                    Subtitle = "DDS / PNG ikon atlaszok",
                    Icon = "sparkles",
                    AccentColor = "#9b72f2",
                    Path = @"C:\Modding\BG3 Modding\Assets\Spell_Icons",
                },
                new()
                {
                    Id = "folder-textures",
                    SectionId = "art_3d",
                    Type = CardTypes.Folder,
                    Title = "Textúrák",
                    Subtitle = "BaseColor, Normal, PM / MSK",
                    Icon = "image",
                    AccentColor = "#2cb8b8",
                    Path = @"C:\Modding\BG3 Modding\Assets\Textures",
                },
                new()
                {
                    Id = "link-gdrive",
                    SectionId = "custom",
                    Type = CardTypes.Link,
                    Title = "Google Drive – Modding",
                    Subtitle = "Megosztott mappák és biztonsági mentések",
                    Icon = "cloud",
                    AccentColor = "#4b90f5",
                    Url = "https://drive.google.com/drive/my-drive",
                },
                new()
                {
                    Id = "link-bg3-wiki",
                    SectionId = "custom",
                    Type = CardTypes.Link,
                    Title = "BG3 Modding Wiki",
                    Subtitle = "Referencia és dokumentáció",
                    Icon = "globe",
                    AccentColor = "#38b87c",
                    Url = "https://bg3.wiki/wiki/Modding:Modding_resources",
                },
            },
            Todos = new List<TodoItem>
            {
                new()
                {
                    Id = "todo-seed-1",
                    Text = "BG3.exe, Toolkit és mappák útvonalának ellenőrzése / testreszabása",
                    Done = false,
                    CreatedAt = now,
                },
                new()
                {
                    Id = "todo-seed-2",
                    Text = "Alap eszközök kijelölése a „Minden eszköz indítása” gombhoz",
                    Done = false,
                    CreatedAt = now,
                },
            },
            Notes =
                "# Gyorsjegyzetek\n" +
                "- Mod UUID / Handle:\n" +
                "- Spell / Status nevek:\n" +
                "- Következő tesztelési lépés:\n",
        };
    }
}
