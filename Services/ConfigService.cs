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
            bool hasSnippetKey = false;
            try
            {
                using var doc = JsonDocument.Parse(json);
                hasSnippetKey = doc.RootElement.ValueKind == JsonValueKind.Object &&
                                doc.RootElement.TryGetProperty("snippetTemplates", out _);
            }
            catch
            {
                hasSnippetKey = false;
            }

            var config = JsonSerializer.Deserialize<DashboardConfig>(json, JsonOptions);
            if (config is null)
            {
                config = CreateDefaultConfig();
                Save(config);
                hasSnippetKey = true;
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
            if (!hasSnippetKey)
            {
                config.SnippetTemplates = CreateDefaultSnippetTemplates();
            }
            else
            {
                config.SnippetTemplates ??= new List<SnippetTemplate>();
            }
            NormalizeSnippetTemplates(config.SnippetTemplates);
            config.SavedUuids ??= new List<UuidEntry>();
            NormalizeUuidEntries(config.SavedUuids);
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
            if (config.Settings.LinkSnippetWindowTopmost)
            {
                config.Settings.SnippetWindowTopmost = alwaysOnTop;
            }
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

    public SnippetTemplate AddSnippetTemplate(DashboardConfig config, string name, bool isFavorite = false)
    {
        lock (_lock)
        {
            var cleaned = (name ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(cleaned))
            {
                throw new ArgumentException("A sablon neve nem lehet üres.");
            }

            config.SnippetTemplates ??= new List<SnippetTemplate>();
            var template = new SnippetTemplate
            {
                Id = $"tpl-{Guid.NewGuid().ToString("N")[..8]}",
                Name = cleaned,
                IsFavorite = isFavorite,
                Steps = new List<SnippetStep>(),
            };
            config.SnippetTemplates.Add(template);
            config.Settings.SnippetActiveTemplateId = template.Id;
            Save(config);
            return template;
        }
    }

    public void RenameSnippetTemplate(DashboardConfig config, string templateId, string newName)
    {
        lock (_lock)
        {
            var cleaned = (newName ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(cleaned))
            {
                throw new ArgumentException("A sablon neve nem lehet üres.");
            }

            var tpl = FindSnippetTemplate(config, templateId);
            tpl.Name = cleaned;
            Save(config);
        }
    }

    public void SetSnippetTemplateFavorite(DashboardConfig config, string templateId, bool isFavorite)
    {
        lock (_lock)
        {
            var tpl = FindSnippetTemplate(config, templateId);
            tpl.IsFavorite = isFavorite;
            Save(config);
        }
    }

    public void DeleteSnippetTemplate(DashboardConfig config, string templateId)
    {
        lock (_lock)
        {
            config.SnippetTemplates ??= new List<SnippetTemplate>();
            var removed = config.SnippetTemplates.RemoveAll(t => t.Id == templateId);
            if (removed == 0)
            {
                throw new KeyNotFoundException($"A megadott sablon nem található: {templateId}");
            }
            if (config.Settings.SnippetActiveTemplateId == templateId)
            {
                config.Settings.SnippetActiveTemplateId = config.SnippetTemplates.FirstOrDefault()?.Id;
            }
            Save(config);
        }
    }

    public SnippetStep AddSnippetStep(DashboardConfig config, string templateId, string? note, string command)
    {
        lock (_lock)
        {
            var cleanedCmd = (command ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(cleanedCmd))
            {
                throw new ArgumentException("A parancs / útvonal nem lehet üres.");
            }

            var tpl = FindSnippetTemplate(config, templateId);
            tpl.Steps ??= new List<SnippetStep>();
            var step = new SnippetStep
            {
                Id = $"step-{Guid.NewGuid().ToString("N")[..8]}",
                Note = (note ?? string.Empty).Trim(),
                Command = cleanedCmd,
            };
            tpl.Steps.Add(step);
            Save(config);
            return step;
        }
    }

    public void UpdateSnippetStep(DashboardConfig config, string templateId, string stepId, string? note, string command)
    {
        lock (_lock)
        {
            var cleanedCmd = (command ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(cleanedCmd))
            {
                throw new ArgumentException("A parancs / útvonal nem lehet üres.");
            }

            var tpl = FindSnippetTemplate(config, templateId);
            var step = tpl.Steps.FirstOrDefault(s => s.Id == stepId)
                ?? throw new KeyNotFoundException($"A megadott lépés nem található: {stepId}");
            step.Note = (note ?? string.Empty).Trim();
            step.Command = cleanedCmd;
            Save(config);
        }
    }

    public void DeleteSnippetStep(DashboardConfig config, string templateId, string stepId)
    {
        lock (_lock)
        {
            var tpl = FindSnippetTemplate(config, templateId);
            var removed = tpl.Steps.RemoveAll(s => s.Id == stepId);
            if (removed == 0)
            {
                throw new KeyNotFoundException($"A megadott lépés nem található: {stepId}");
            }
            Save(config);
        }
    }

    public bool MoveSnippetStep(DashboardConfig config, string templateId, string stepId, int delta)
    {
        lock (_lock)
        {
            var tpl = FindSnippetTemplate(config, templateId);
            var index = tpl.Steps.FindIndex(s => s.Id == stepId);
            var swapIndex = index + delta;
            if (index < 0 || swapIndex < 0 || swapIndex >= tpl.Steps.Count)
            {
                return false;
            }

            (tpl.Steps[index], tpl.Steps[swapIndex]) = (tpl.Steps[swapIndex], tpl.Steps[index]);
            Save(config);
            return true;
        }
    }

    public void UpdateSnippetWindowBounds(DashboardConfig config, double left, double top, double width, double height)
    {
        lock (_lock)
        {
            if (!double.IsNaN(left) && !double.IsInfinity(left)) config.Settings.SnippetWindowLeft = Math.Round(left, 1);
            if (!double.IsNaN(top) && !double.IsInfinity(top)) config.Settings.SnippetWindowTop = Math.Round(top, 1);
            if (!double.IsNaN(width) && width > 120) config.Settings.SnippetWindowWidth = Math.Round(width, 1);
            if (!double.IsNaN(height) && height > 120) config.Settings.SnippetWindowHeight = Math.Round(height, 1);
            Save(config);
        }
    }

    public void UpdateSnippetWindowTopmost(DashboardConfig config, bool topmost)
    {
        lock (_lock)
        {
            config.Settings.SnippetWindowTopmost = topmost;
            if (config.Settings.LinkSnippetWindowTopmost)
            {
                config.Settings.AlwaysOnTop = topmost;
            }
            Save(config);
        }
    }

    public void UpdateLinkSnippetWindowTopmost(DashboardConfig config, bool linked)
    {
        lock (_lock)
        {
            config.Settings.LinkSnippetWindowTopmost = linked;
            if (linked)
            {
                config.Settings.SnippetWindowTopmost = config.Settings.AlwaysOnTop;
            }
            Save(config);
        }
    }

    public void UpdateSnippetActiveTemplate(DashboardConfig config, string? templateId)
    {
        lock (_lock)
        {
            config.Settings.SnippetActiveTemplateId = string.IsNullOrWhiteSpace(templateId) ? null : templateId.Trim();
            Save(config);
        }
    }

    public UuidEntry AddUuidEntry(DashboardConfig config, string name, string uuid)
    {
        lock (_lock)
        {
            var cleanedName = (name ?? string.Empty).Trim();
            var cleanedUuid = (uuid ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(cleanedName))
            {
                throw new ArgumentException("A UUID neve nem lehet üres.");
            }
            if (string.IsNullOrEmpty(cleanedUuid))
            {
                throw new ArgumentException("A UUID érték nem lehet üres.");
            }

            config.SavedUuids ??= new List<UuidEntry>();
            var entry = new UuidEntry
            {
                Id = $"uuid-{Guid.NewGuid().ToString("N")[..8]}",
                Name = cleanedName,
                Uuid = cleanedUuid,
            };
            config.SavedUuids.Add(entry);
            config.Settings.SnippetActiveUuidId = entry.Id;
            Save(config);
            return entry;
        }
    }

    public void UpdateUuidEntry(DashboardConfig config, string entryId, string name, string uuid)
    {
        lock (_lock)
        {
            var cleanedName = (name ?? string.Empty).Trim();
            var cleanedUuid = (uuid ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(cleanedName))
            {
                throw new ArgumentException("A UUID neve nem lehet üres.");
            }
            if (string.IsNullOrEmpty(cleanedUuid))
            {
                throw new ArgumentException("A UUID érték nem lehet üres.");
            }

            config.SavedUuids ??= new List<UuidEntry>();
            var entry = config.SavedUuids.FirstOrDefault(u => u.Id == entryId)
                ?? throw new KeyNotFoundException($"A megadott UUID nem található: {entryId}");
            entry.Name = cleanedName;
            entry.Uuid = cleanedUuid;
            Save(config);
        }
    }

    public void DeleteUuidEntry(DashboardConfig config, string entryId)
    {
        lock (_lock)
        {
            config.SavedUuids ??= new List<UuidEntry>();
            var removed = config.SavedUuids.RemoveAll(u => u.Id == entryId);
            if (removed == 0)
            {
                throw new KeyNotFoundException($"A megadott UUID nem található: {entryId}");
            }
            if (config.Settings.SnippetActiveUuidId == entryId)
            {
                config.Settings.SnippetActiveUuidId = null;
            }
            Save(config);
        }
    }

    public void UpdateSnippetActiveUuid(DashboardConfig config, string? entryId)
    {
        lock (_lock)
        {
            config.Settings.SnippetActiveUuidId = string.IsNullOrWhiteSpace(entryId) ? null : entryId.Trim();
            Save(config);
        }
    }

    private static void NormalizeUuidEntries(List<UuidEntry> entries)
    {
        foreach (var entry in entries)
        {
            entry.Id = string.IsNullOrWhiteSpace(entry.Id) ? $"uuid-{Guid.NewGuid().ToString("N")[..8]}" : entry.Id.Trim();
            entry.Name = string.IsNullOrWhiteSpace(entry.Name) ? "Névtelen UUID" : entry.Name.Trim();
            entry.Uuid = (entry.Uuid ?? string.Empty).Trim();
        }
    }

    private static SnippetTemplate FindSnippetTemplate(DashboardConfig config, string templateId)
    {
        config.SnippetTemplates ??= new List<SnippetTemplate>();
        return config.SnippetTemplates.FirstOrDefault(t => t.Id == templateId)
            ?? throw new KeyNotFoundException($"A megadott sablon nem található: {templateId}");
    }

    private static void NormalizeSnippetTemplates(List<SnippetTemplate> templates)
    {
        foreach (var tpl in templates)
        {
            tpl.Id = string.IsNullOrWhiteSpace(tpl.Id) ? $"tpl-{Guid.NewGuid().ToString("N")[..8]}" : tpl.Id.Trim();
            tpl.Name = string.IsNullOrWhiteSpace(tpl.Name) ? "Névtelen sablon" : tpl.Name.Trim();
            tpl.Steps ??= new List<SnippetStep>();
            foreach (var step in tpl.Steps)
            {
                step.Id = string.IsNullOrWhiteSpace(step.Id) ? $"step-{Guid.NewGuid().ToString("N")[..8]}" : step.Id.Trim();
                step.Note ??= string.Empty;
                step.Command ??= string.Empty;
            }
        }
    }

    public static List<SnippetTemplate> CreateDefaultSnippetTemplates() => new()
    {
        new SnippetTemplate
        {
            Id = "tpl-se-spawn",
            Name = "SE — Tárgy spawnolás",
            IsFavorite = true,
            Steps = new List<SnippetStep>
            {
                new()
                {
                    Id = "step-se-1",
                    Note = "Tárgy hozzáadása a kiválasztott karakter inventory-jához (UUID cserélendő)",
                    Command = "Osi.TemplateAddTo(\"ITEM_ROOT_TEMPLATE_UUID\", Osi.GetHostCharacter(), 1, 1)",
                },
                new()
                {
                    Id = "step-se-2",
                    Note = "Tárgy lerakása közvetlenül a karakter lábához a világban",
                    Command = "local x,y,z = Osi.GetPosition(Osi.GetHostCharacter()); Osi.CreateAt(\"ITEM_ROOT_TEMPLATE_UUID\", x, y, z, 1, 0, \"\")",
                },
            },
        },
        new SnippetTemplate
        {
            Id = "tpl-toolkit-icons",
            Name = "Toolkit — Ikon útvonalak",
            IsFavorite = true,
            Steps = new List<SnippetStep>
            {
                new()
                {
                    Id = "step-tk-1",
                    Note = "Ikon atlasz forrásmappa (DDS)",
                    Command = @"Public\<ModName>\Assets\Textures\Icons",
                },
                new()
                {
                    Id = "step-tk-2",
                    Note = "Controller UI ikonok (144x144 DDS)",
                    Command = @"Public\<ModName>\GUI\Assets\ControllerUIIcons\items_png",
                },
            },
        },
    };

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
            SnippetTemplates = CreateDefaultSnippetTemplates(),
        };
    }
}
