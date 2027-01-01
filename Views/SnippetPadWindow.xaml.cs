using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using BG3ModdingDashboard.Models;
using BG3ModdingDashboard.Services;

namespace BG3ModdingDashboard.Views;

public partial class SnippetPadWindow : Window
{
    private readonly DashboardConfig _config;
    private readonly ConfigService _configService;
    private readonly Action? _onConfigMutated;
    private readonly DispatcherTimer _boundsSaveTimer;
    private readonly DispatcherTimer _statusResetTimer;

    private readonly List<TemplateOptionViewModel> _templateOptions = new();
    private string? _activeTemplateId;
    private string? _activeUuidId;
    private string? _editingUuidEntryId;
    private string? _editingStepId;
    private bool _isCreatingTemplate;
    private bool _suppressSelectionChanged;
    private bool _suppressBoundsPersistence;

    private sealed class TemplateOptionViewModel : INotifyPropertyChanged
    {
        private readonly SnippetTemplate _template;

        public TemplateOptionViewModel(SnippetTemplate template)
        {
            _template = template;
        }

        public string Id => _template.Id;
        public string Name => _template.Name;
        public bool IsFavorite => _template.IsFavorite;
        public string StarGlyph => _template.IsFavorite ? "★" : "☆";
        public Brush StarBrush => _template.IsFavorite
            ? new SolidColorBrush(Color.FromRgb(0xE7, 0xC2, 0x75))
            : new SolidColorBrush(Color.FromRgb(0x88, 0x92, 0xAA));

        public event PropertyChangedEventHandler? PropertyChanged;

        public void NotifyChanged()
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Name)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsFavorite)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(StarGlyph)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(StarBrush)));
        }
    }

    public SnippetPadWindow(
        DashboardConfig config,
        ConfigService configService,
        Action? onConfigMutated = null)
    {
        InitializeComponent();

        _config = config ?? throw new ArgumentNullException(nameof(config));
        _configService = configService ?? throw new ArgumentNullException(nameof(configService));
        _onConfigMutated = onConfigMutated;

        _boundsSaveTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(350),
        };
        _boundsSaveTimer.Tick += (_, _) =>
        {
            _boundsSaveTimer.Stop();
            PersistBounds();
        };

        _statusResetTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(1500),
        };
        _statusResetTimer.Tick += (_, _) =>
        {
            _statusResetTimer.Stop();
            UpdateDefaultStatusText();
        };

        Closing += (_, _) =>
        {
            _boundsSaveTimer.Stop();
            _statusResetTimer.Stop();
            PersistBounds();
        };

        RestoreWindowBounds();
        Topmost = _config.Settings.LinkSnippetWindowTopmost
            ? _config.Settings.AlwaysOnTop
            : _config.Settings.SnippetWindowTopmost;

        ApplyVisualTheme();
        RefreshTemplateSelector();
        _activeUuidId = _config.Settings.SnippetActiveUuidId;
        UpdateUuidDropdownHeader();
        RenderFavoritesBar();
        RenderSteps();
    }

    public void ApplyVisualTheme()
    {
        Topmost = _config.Settings.LinkSnippetWindowTopmost
            ? _config.Settings.AlwaysOnTop
            : _config.Settings.SnippetWindowTopmost;
        var glass = _config.Settings.GlassTheme;
        var opacity = Math.Clamp(_config.Settings.GlassOpacity, 0.25, 0.95);
        var alpha = (byte)Math.Round(opacity * 255);

        if (glass)
        {
            PadShellBorder.Background = new SolidColorBrush(Color.FromArgb(alpha, 14, 18, 28));
            PadShellBorder.BorderBrush = new SolidColorBrush(Color.FromArgb(120, 255, 255, 255));
            PadHeaderBorder.Background = new SolidColorBrush(Color.FromArgb((byte)Math.Min(255, alpha + 20), 16, 20, 32));
            AddStepPanelBorder.Background = new SolidColorBrush(Color.FromArgb((byte)Math.Min(255, alpha + 24), 12, 16, 26));
        }
        else
        {
            PadShellBorder.Background = new SolidColorBrush(Color.FromArgb(0xEC, 0x12, 0x16, 0x22));
            PadShellBorder.BorderBrush = new SolidColorBrush(Color.FromArgb(0x68, 0xD4, 0xA8, 0x53));
            PadHeaderBorder.Background = new SolidColorBrush(Color.FromArgb(0xF2, 0x0E, 0x11, 0x1A));
            AddStepPanelBorder.Background = new SolidColorBrush(Color.FromArgb(0xF2, 0x0E, 0x11, 0x1A));
        }

        PinTopmostBtn.Foreground = Topmost
            ? (Brush)FindResource("GoldBrightBrush")
            : (Brush)FindResource("TextMutedBrush");
        PinTopmostBtn.Background = Topmost
            ? (Brush)FindResource("GoldSoftBrush")
            : Brushes.Transparent;
        PinTopmostBtn.ToolTip = _config.Settings.LinkSnippetWindowTopmost
            ? "Mindig felül (összekötve a dokkal)"
            : "Mindig felül (csak ez az ablak)";
    }

    private void RestoreWindowBounds()
    {
        _suppressBoundsPersistence = true;
        try
        {
            var virtualScreen = ScreenBoundsHelper.GetVirtualScreenDip();
            var workArea = SystemParameters.WorkArea;

            var targetW = _config.Settings.SnippetWindowWidth is > 270 ? _config.Settings.SnippetWindowWidth.Value : 350;
            var targetH = _config.Settings.SnippetWindowHeight is > 330 ? _config.Settings.SnippetWindowHeight.Value : 580;
            var targetLeft = _config.Settings.SnippetWindowLeft ?? (workArea.Right - targetW - 24);
            var targetTop = _config.Settings.SnippetWindowTop ?? (workArea.Top + Math.Max(16, (workArea.Height - targetH) / 2.0));

            var clamped = ScreenBoundsHelper.ClampPositionToVisibleArea(
                targetLeft,
                targetTop,
                targetW,
                targetH,
                virtualScreen,
                workArea);

            Width = Math.Max(MinWidth, targetW);
            Height = Math.Max(MinHeight, targetH);
            Left = clamped.X;
            Top = clamped.Y;
        }
        finally
        {
            _suppressBoundsPersistence = false;
        }
    }

    private void PersistBounds()
    {
        if (_suppressBoundsPersistence) return;
        if (ActualWidth > 120 && ActualHeight > 120)
        {
            _configService.UpdateSnippetWindowBounds(_config, Left, Top, ActualWidth, ActualHeight);
        }
        else if (Width > 120 && Height > 120)
        {
            _configService.UpdateSnippetWindowBounds(_config, Left, Top, Width, Height);
        }
    }

    private void OnWindowLocationChanged(object? sender, EventArgs e)
    {
        if (_suppressBoundsPersistence) return;
        _boundsSaveTimer.Stop();
        _boundsSaveTimer.Start();
    }

    private void OnWindowSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_suppressBoundsPersistence) return;
        _boundsSaveTimer.Stop();
        _boundsSaveTimer.Start();
    }

    private void OnHeaderMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (IsInsideInteractiveControl(e.OriginalSource as DependencyObject)) return;
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            TryDragWindow();
        }
    }

    private void OnPadBackgroundMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (IsInsideInteractiveControl(e.OriginalSource as DependencyObject)) return;
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            TryDragWindow();
        }
    }

    private void TryDragWindow()
    {
        try
        {
            DragMove();
            PersistBounds();
        }
        catch
        {
            // Ignore cancelled drag.
        }
    }

    private static DependencyObject? GetSafeParent(DependencyObject obj) =>
        obj is Visual or System.Windows.Media.Media3D.Visual3D
            ? VisualTreeHelper.GetParent(obj)
            : LogicalTreeHelper.GetParent(obj);

    internal static bool IsInsideInteractiveControl(DependencyObject? source)
    {
        while (source is not null)
        {
            if (source is Button or ToggleButton or TextBox or ComboBox or ComboBoxItem or ScrollBar or Thumb) return true;
            if (source is FrameworkElement { Tag: "CodeBlock" }) return true;
            source = GetSafeParent(source);
        }
        return false;
    }

    private void OnResizeThumbDragDelta(object sender, DragDeltaEventArgs e)
    {
        if (sender is not Thumb thumb) return;
        var edge = thumb.Tag as string ?? string.Empty;

        var newLeft = Left;
        var newTop = Top;
        var newWidth = Width;
        var newHeight = Height;

        if (edge.Contains("Right", StringComparison.Ordinal))
        {
            newWidth = Math.Max(MinWidth, Width + e.HorizontalChange);
        }
        if (edge.Contains("Bottom", StringComparison.Ordinal))
        {
            newHeight = Math.Max(MinHeight, Height + e.VerticalChange);
        }
        if (edge.Contains("Left", StringComparison.Ordinal))
        {
            var candidateWidth = Math.Max(MinWidth, Width - e.HorizontalChange);
            newLeft += Width - candidateWidth;
            newWidth = candidateWidth;
        }
        if (edge.Contains("Top", StringComparison.Ordinal))
        {
            var candidateHeight = Math.Max(MinHeight, Height - e.VerticalChange);
            newTop += Height - candidateHeight;
            newHeight = candidateHeight;
        }

        Left = newLeft;
        Top = newTop;
        Width = newWidth;
        Height = newHeight;
    }

    private void OnTogglePinClick(object sender, RoutedEventArgs e)
    {
        if (_config.Settings.LinkSnippetWindowTopmost)
        {
            var next = !_config.Settings.AlwaysOnTop;
            Topmost = next;
            _configService.UpdateAlwaysOnTop(_config, next);
        }
        else
        {
            var next = !_config.Settings.SnippetWindowTopmost;
            Topmost = next;
            _configService.UpdateSnippetWindowTopmost(_config, next);
        }
        ApplyVisualTheme();
        _onConfigMutated?.Invoke();
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    private SnippetTemplate? GetActiveTemplate()
    {
        _config.SnippetTemplates ??= new List<SnippetTemplate>();
        if (string.IsNullOrWhiteSpace(_activeTemplateId))
        {
            return _config.SnippetTemplates.FirstOrDefault();
        }
        return _config.SnippetTemplates.FirstOrDefault(t => t.Id == _activeTemplateId)
            ?? _config.SnippetTemplates.FirstOrDefault();
    }

    private void RefreshTemplateSelector()
    {
        _config.SnippetTemplates ??= new List<SnippetTemplate>();

        var targetId = _activeTemplateId ?? _config.Settings.SnippetActiveTemplateId;
        var active = _config.SnippetTemplates.FirstOrDefault(t => t.Id == targetId)
            ?? _config.SnippetTemplates.FirstOrDefault();
        _activeTemplateId = active?.Id;

        _suppressSelectionChanged = true;
        try
        {
            _templateOptions.Clear();
            foreach (var tpl in _config.SnippetTemplates)
            {
                _templateOptions.Add(new TemplateOptionViewModel(tpl));
            }

            TemplateComboBox.ItemsSource = null;
            TemplateComboBox.ItemsSource = _templateOptions;
            TemplateComboBox.SelectedItem = _templateOptions.FirstOrDefault(o => o.Id == _activeTemplateId);
        }
        finally
        {
            _suppressSelectionChanged = false;
        }

        UpdateTemplateActionButtonsState();
    }

    private void UpdateTemplateActionButtonsState()
    {
        var active = GetActiveTemplate();
        var hasActive = active is not null;

        TemplateComboBox.IsEnabled = _config.SnippetTemplates.Count > 0;
        FavoriteToggleButton.IsEnabled = hasActive;
        RenameTemplateButton.IsEnabled = hasActive;
        DeleteTemplateButton.IsEnabled = hasActive;
        CopyAllStepsButton.IsEnabled = hasActive && active!.Steps.Count > 0;
        AddStepButton.IsEnabled = hasActive;
        NewStepNoteBox.IsEnabled = hasActive;
        NewStepCommandBox.IsEnabled = hasActive;

        if (active is not null && active.IsFavorite)
        {
            FavoriteToggleGlyph.Text = "★";
            FavoriteToggleButton.Foreground = (Brush)FindResource("GoldBrightBrush");
            FavoriteToggleButton.Background = (Brush)FindResource("GoldSoftBrush");
            FavoriteToggleButton.BorderBrush = (Brush)FindResource("GoldAccentBrush");
        }
        else
        {
            FavoriteToggleGlyph.Text = "☆";
            FavoriteToggleButton.Foreground = (Brush)FindResource("TextMutedBrush");
            FavoriteToggleButton.Background = Brushes.Transparent;
            FavoriteToggleButton.BorderBrush = Brushes.Transparent;
        }
    }

    private void OnTemplateSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressSelectionChanged) return;
        if (TemplateComboBox.SelectedItem is not TemplateOptionViewModel opt) return;

        SelectTemplate(opt.Id);
    }

    private void SelectTemplate(string templateId)
    {
        _activeTemplateId = templateId;
        _editingStepId = null;
        _configService.UpdateSnippetActiveTemplate(_config, templateId);

        _suppressSelectionChanged = true;
        try
        {
            TemplateComboBox.SelectedItem = _templateOptions.FirstOrDefault(o => o.Id == templateId);
        }
        finally
        {
            _suppressSelectionChanged = false;
        }

        UpdateTemplateActionButtonsState();
        RenderFavoritesBar();
        RenderSteps();
        _onConfigMutated?.Invoke();
    }

    private void OnDropdownItemStarPreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (sender is not Button btn || btn.Tag is not string templateId) return;

        var tpl = _config.SnippetTemplates.FirstOrDefault(t => t.Id == templateId);
        if (tpl is null) return;

        _configService.SetSnippetTemplateFavorite(_config, tpl.Id, !tpl.IsFavorite);
        var opt = _templateOptions.FirstOrDefault(o => o.Id == tpl.Id);
        opt?.NotifyChanged();

        UpdateTemplateActionButtonsState();
        RenderFavoritesBar();
        _onConfigMutated?.Invoke();
    }

    private void OnToggleCurrentFavoriteClick(object sender, RoutedEventArgs e)
    {
        var active = GetActiveTemplate();
        if (active is null) return;

        _configService.SetSnippetTemplateFavorite(_config, active.Id, !active.IsFavorite);
        var opt = _templateOptions.FirstOrDefault(o => o.Id == active.Id);
        opt?.NotifyChanged();

        UpdateTemplateActionButtonsState();
        RenderFavoritesBar();
        ShowTransientStatus(active.IsFavorite ? "★ Kedvencekhez adva" : "Eltávolítva a kedvencekből");
        _onConfigMutated?.Invoke();
    }

    private void OnNewTemplateClick(object sender, RoutedEventArgs e)
    {
        _isCreatingTemplate = true;
        TemplateNameInput.Text = string.Empty;
        TemplateNameEditorBar.Visibility = Visibility.Visible;
        TemplateNameInput.Focus();
    }

    private void OnRenameTemplateClick(object sender, RoutedEventArgs e)
    {
        var active = GetActiveTemplate();
        if (active is null) return;

        _isCreatingTemplate = false;
        TemplateNameInput.Text = active.Name;
        TemplateNameEditorBar.Visibility = Visibility.Visible;
        TemplateNameInput.Focus();
        TemplateNameInput.SelectAll();
    }

    private void OnTemplateNameInputKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            SaveTemplateNameEditor();
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            TemplateNameEditorBar.Visibility = Visibility.Collapsed;
        }
    }

    private void OnSaveTemplateNameClick(object sender, RoutedEventArgs e) => SaveTemplateNameEditor();

    private void OnCancelTemplateNameClick(object sender, RoutedEventArgs e)
    {
        TemplateNameEditorBar.Visibility = Visibility.Collapsed;
    }

    private void SaveTemplateNameEditor()
    {
        var name = TemplateNameInput.Text?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(name))
        {
            ShowTransientStatus("Adj meg egy nevet a sablonnak!", isError: true);
            TemplateNameInput.Focus();
            return;
        }

        if (_isCreatingTemplate)
        {
            var created = _configService.AddSnippetTemplate(_config, name, isFavorite: true);
            _activeTemplateId = created.Id;
            ShowTransientStatus($"✓ Sablon létrehozva: {created.Name}");
        }
        else
        {
            var active = GetActiveTemplate();
            if (active is not null)
            {
                _configService.RenameSnippetTemplate(_config, active.Id, name);
                ShowTransientStatus("✓ Sablon átnevezve");
            }
        }

        TemplateNameEditorBar.Visibility = Visibility.Collapsed;
        RefreshTemplateSelector();
        RenderFavoritesBar();
        RenderSteps();
        _onConfigMutated?.Invoke();
    }

    private void OnDeleteTemplateClick(object sender, RoutedEventArgs e)
    {
        var active = GetActiveTemplate();
        if (active is null) return;

        var res = MessageBox.Show(
            this,
            $"Biztosan törlöd a(z) „{active.Name}” sablont ({active.Steps.Count} sor)?",
            "Sablon törlése",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (res != MessageBoxResult.Yes) return;

        _configService.DeleteSnippetTemplate(_config, active.Id);
        _activeTemplateId = _config.Settings.SnippetActiveTemplateId;
        _editingStepId = null;

        RefreshTemplateSelector();
        RenderFavoritesBar();
        RenderSteps();
        ShowTransientStatus("Sablon törölve");
        _onConfigMutated?.Invoke();
    }

    private void RenderFavoritesBar()
    {
        FavoritesWrapPanel.Children.Clear();
        var favorites = (_config.SnippetTemplates ?? new List<SnippetTemplate>())
            .Where(t => t.IsFavorite)
            .ToList();

        if (favorites.Count == 0)
        {
            FavoritesBarBorder.Visibility = Visibility.Collapsed;
            return;
        }

        FavoritesBarBorder.Visibility = Visibility.Visible;
        var activeId = GetActiveTemplate()?.Id;
        var goldAccent = (Brush)FindResource("GoldAccentBrush");
        var goldBright = (Brush)FindResource("GoldBrightBrush");
        var goldSoft = (Brush)FindResource("GoldSoftBrush");
        var textSecondary = (Brush)FindResource("TextSecondaryBrush");
        var borderSubtle = (Brush)FindResource("BorderSubtleBrush");

        foreach (var fav in favorites)
        {
            var isCurrent = fav.Id == activeId;
            var captured = fav;

            var pill = new Button
            {
                Margin = new Thickness(0, 0, 5, 5),
                Padding = new Thickness(8, 3, 8, 3),
                Cursor = Cursors.Hand,
                Foreground = isCurrent ? goldBright : textSecondary,
                Background = isCurrent ? goldSoft : new SolidColorBrush(Color.FromArgb(20, 255, 255, 255)),
                BorderBrush = isCurrent ? goldAccent : borderSubtle,
                BorderThickness = new Thickness(1),
                ToolTip = $"{captured.Name} ({captured.Steps.Count} sor)",
                Content = new TextBlock
                {
                    Text = $"★ {captured.Name}",
                    FontSize = 11,
                    FontWeight = isCurrent ? FontWeights.SemiBold : FontWeights.Normal,
                    MaxWidth = 150,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                },
                Template = CreatePillButtonTemplate(7),
            };

            pill.Click += (_, _) => SelectTemplate(captured.Id);

            var ctx = new ContextMenu { Style = (Style)FindResource("DarkContextMenuStyle") };
            var unfavItem = new MenuItem
            {
                Header = "Eltávolítás a kedvencekből",
                Style = (Style)FindResource("DarkMenuItemStyle"),
            };
            unfavItem.Click += (_, _) =>
            {
                _configService.SetSnippetTemplateFavorite(_config, captured.Id, false);
                _templateOptions.FirstOrDefault(o => o.Id == captured.Id)?.NotifyChanged();
                UpdateTemplateActionButtonsState();
                RenderFavoritesBar();
                _onConfigMutated?.Invoke();
            };
            ctx.Items.Add(unfavItem);
            pill.ContextMenu = ctx;

            FavoritesWrapPanel.Children.Add(pill);
        }
    }

    private static ControlTemplate CreatePillButtonTemplate(double radius)
    {
        var borderFactory = new FrameworkElementFactory(typeof(Border));
        borderFactory.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(BackgroundProperty));
        borderFactory.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(BorderBrushProperty));
        borderFactory.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(BorderThicknessProperty));
        borderFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
        borderFactory.SetValue(Border.PaddingProperty, new TemplateBindingExtension(PaddingProperty));

        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        presenter.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        borderFactory.AppendChild(presenter);

        return new ControlTemplate(typeof(Button)) { VisualTree = borderFactory };
    }

    internal void BeginEditStep(string stepId)
    {
        _editingStepId = stepId;
        RenderSteps();
    }

    private void RenderSteps()
    {
        StepsItemsHost.Children.Clear();
        var active = GetActiveTemplate();

        if (active is null)
        {
            var emptyPanel = new StackPanel
            {
                Margin = new Thickness(8, 28, 8, 20),
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            emptyPanel.Children.Add(new TextBlock
            {
                Text = "Még nincs sablon létrehozva.",
                FontSize = 13,
                Foreground = (Brush)FindResource("TextSecondaryBrush"),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 10),
            });
            var createBtn = new Button
            {
                Style = (Style)FindResource("PrimaryButtonStyle"),
                Content = "+ Új sablon létrehozása",
                MinHeight = 32,
                Padding = new Thickness(12, 5, 12, 5),
                FontSize = 12,
            };
            createBtn.Click += OnNewTemplateClick;
            emptyPanel.Children.Add(createBtn);
            StepsItemsHost.Children.Add(emptyPanel);
            UpdateDefaultStatusText();
            return;
        }

        if (active.Steps.Count == 0)
        {
            StepsItemsHost.Children.Add(new TextBlock
            {
                Text = "Ez a sablon még üres.\nAdj hozzá alul parancsokat vagy útvonalakat, és opcionális magyarázatot a sorok fölé.",
                FontSize = 12,
                Foreground = (Brush)FindResource("TextMutedBrush"),
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(12, 26, 12, 16),
            });
            UpdateTemplateActionButtonsState();
            UpdateDefaultStatusText();
            return;
        }

        for (var i = 0; i < active.Steps.Count; i++)
        {
            StepsItemsHost.Children.Add(BuildStepElement(active, active.Steps[i], i, active.Steps.Count));
        }

        UpdateTemplateActionButtonsState();
        UpdateDefaultStatusText();
    }

    private UIElement BuildStepElement(SnippetTemplate template, SnippetStep step, int index, int totalCount)
    {
        var templateId = template.Id;
        var stepId = step.Id;
        var activeUuid = GetActiveUuidEntry();
        var resolvedCommand = UuidSubstitutionHelper.ApplyUuid(step.Command, activeUuid?.Uuid);
        var hasAppliedUuid = activeUuid is not null && !string.Equals(resolvedCommand, step.Command, StringComparison.Ordinal);

        var container = new StackPanel
        {
            Margin = new Thickness(0, 2, 0, 10),
        };

        // Top row between commands: step index (+ optional active UUID badge) + inline editable note + reorder/delete mini actions
        var headerGrid = new Grid
        {
            Margin = new Thickness(2, 0, 2, 4),
        };
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var badgesHost = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 6, 0),
        };

        var indexBadge = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(36, 212, 168, 83)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(90, 212, 168, 83)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(5, 1, 5, 1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = (index + 1).ToString(),
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Foreground = (Brush)FindResource("GoldBrightBrush"),
            },
        };
        badgesHost.Children.Add(indexBadge);

        if (hasAppliedUuid && activeUuid is not null)
        {
            badgesHost.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(40, 56, 184, 124)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(110, 56, 184, 124)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(5, 1, 5, 1),
                Margin = new Thickness(4, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = $"Aktív UUID behelyettesítve: {activeUuid.Name}\n{activeUuid.Uuid}",
                Child = new TextBlock
                {
                    Text = activeUuid.Name,
                    FontSize = 9.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = (Brush)FindResource("SuccessBrush"),
                    MaxWidth = 84,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                },
            });
        }

        Grid.SetColumn(badgesHost, 0);
        headerGrid.Children.Add(badgesHost);

        var noteGrid = new Grid
        {
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 4, 0),
        };
        var notePlaceholder = new TextBlock
        {
            Text = "Magyarázat hozzáadása...",
            FontSize = 11.5,
            FontStyle = FontStyles.Italic,
            Foreground = new SolidColorBrush(Color.FromArgb(145, 130, 140, 165)),
            VerticalAlignment = VerticalAlignment.Center,
            Padding = new Thickness(4, 2, 4, 2),
            Visibility = string.IsNullOrWhiteSpace(step.Note) ? Visibility.Visible : Visibility.Collapsed,
            IsHitTestVisible = false,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var noteBox = new TextBox
        {
            Text = step.Note ?? string.Empty,
            FontSize = 11.5,
            Foreground = new SolidColorBrush(Color.FromRgb(0xC2, 0xC9, 0xDA)),
            CaretBrush = (Brush)FindResource("GoldBrightBrush"),
            SelectionBrush = new SolidColorBrush(Color.FromArgb(85, 212, 168, 83)),
            Background = Brushes.Transparent,
            BorderBrush = Brushes.Transparent,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(3, 1, 3, 1),
            TextWrapping = TextWrapping.Wrap,
            AcceptsReturn = false,
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = "Kattints a magyarázat szerkesztéséhez",
        };
        noteBox.TextChanged += (_, _) =>
        {
            notePlaceholder.Visibility = string.IsNullOrEmpty(noteBox.Text) ? Visibility.Visible : Visibility.Collapsed;
        };
        noteBox.GotKeyboardFocus += (_, _) =>
        {
            noteBox.Background = new SolidColorBrush(Color.FromArgb(200, 12, 16, 26));
            noteBox.BorderBrush = (Brush)FindResource("GoldAccentBrush");
        };
        void CommitInlineNote()
        {
            noteBox.Background = Brushes.Transparent;
            noteBox.BorderBrush = Brushes.Transparent;
            var latestNote = (noteBox.Text ?? string.Empty).Trim();
            if (latestNote != (step.Note ?? string.Empty))
            {
                _configService.UpdateSnippetStep(_config, templateId, stepId, latestNote, step.Command);
                _onConfigMutated?.Invoke();
            }
        }
        noteBox.LostKeyboardFocus += (_, _) => CommitInlineNote();
        noteBox.KeyDown += (_, ev) =>
        {
            if (ev.Key == Key.Enter)
            {
                ev.Handled = true;
                CommitInlineNote();
                Keyboard.ClearFocus();
            }
            else if (ev.Key == Key.Escape)
            {
                ev.Handled = true;
                noteBox.Text = step.Note ?? string.Empty;
                Keyboard.ClearFocus();
            }
        };
        noteGrid.Children.Add(notePlaceholder);
        noteGrid.Children.Add(noteBox);
        Grid.SetColumn(noteGrid, 1);
        headerGrid.Children.Add(noteGrid);

        var actionsPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
        };

        Button CreateMiniAction(string text, string tip, bool isDanger, Action onClick)
        {
            var b = new Button
            {
                Style = (Style)FindResource("IconSquareButtonStyle"),
                Width = 20,
                Height = 20,
                Margin = new Thickness(1, 0, 0, 0),
                ToolTip = tip,
                Content = new TextBlock
                {
                    Text = text,
                    FontSize = 10.5,
                    Margin = new Thickness(0, -1, 0, 0),
                    Foreground = isDanger
                        ? (Brush)FindResource("DangerBrush")
                        : (Brush)FindResource("TextMutedBrush"),
                },
            };
            b.Click += (_, ev) =>
            {
                ev.Handled = true;
                onClick();
            };
            return b;
        }

        if (index > 0)
        {
            actionsPanel.Children.Add(CreateMiniAction("↑", "Feljebb", false, () =>
            {
                _configService.MoveSnippetStep(_config, templateId, stepId, -1);
                RenderSteps();
                _onConfigMutated?.Invoke();
            }));
        }
        if (index < totalCount - 1)
        {
            actionsPanel.Children.Add(CreateMiniAction("↓", "Lejjebb", false, () =>
            {
                _configService.MoveSnippetStep(_config, templateId, stepId, 1);
                RenderSteps();
                _onConfigMutated?.Invoke();
            }));
        }
        actionsPanel.Children.Add(CreateMiniAction("×", "Sor törlése", true, () =>
        {
            _configService.DeleteSnippetStep(_config, templateId, stepId);
            if (_editingStepId == stepId) _editingStepId = null;
            RenderFavoritesBar();
            RenderSteps();
            _onConfigMutated?.Invoke();
        }));

        Grid.SetColumn(actionsPanel, 2);
        headerGrid.Children.Add(actionsPanel);
        container.Children.Add(headerGrid);

        // Coding block (or inline command editor)
        if (_editingStepId == stepId)
        {
            var editorCaptionRow = new Grid { Margin = new Thickness(0, 0, 0, 5) };
            editorCaptionRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            editorCaptionRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var captionLeft = new TextBlock
            {
                Text = "Kódblokk szerkesztése",
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)FindResource("GoldBrightBrush"),
                VerticalAlignment = VerticalAlignment.Center,
            };
            var captionHint = new TextBlock
            {
                Text = "Enter: mentés · Shift+Enter: új sor",
                FontSize = 10,
                Foreground = (Brush)FindResource("TextMutedBrush"),
                VerticalAlignment = VerticalAlignment.Center,
            };
            Grid.SetColumn(captionLeft, 0);
            Grid.SetColumn(captionHint, 1);
            editorCaptionRow.Children.Add(captionLeft);
            editorCaptionRow.Children.Add(captionHint);

            var editBox = new TextBox
            {
                Name = "InlineCodeEditBox",
                Style = (Style)FindResource("DarkTextBoxStyle"),
                FontFamily = (FontFamily)FindResource("MonoFont"),
                FontSize = 11.5,
                Text = step.Command,
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalContentAlignment = VerticalAlignment.Top,
                Padding = new Thickness(8, 6, 8, 6),
                MinHeight = 52,
                MaxHeight = 180,
            };

            var editFooter = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 6, 0, 0),
            };

            var cancelBtn = new Button
            {
                Style = (Style)FindResource("GhostButtonStyle"),
                Content = "Mégse",
                MinHeight = 26,
                Padding = new Thickness(9, 2, 9, 2),
                FontSize = 11,
                Margin = new Thickness(0, 0, 5, 0),
            };
            cancelBtn.Click += (_, _) =>
            {
                _editingStepId = null;
                RenderSteps();
            };

            var saveBtn = new Button
            {
                Style = (Style)FindResource("PrimaryButtonStyle"),
                Content = "Mentés",
                MinHeight = 26,
                Padding = new Thickness(10, 2, 10, 2),
                FontSize = 11,
            };
            void SaveCommandEdit()
            {
                var updated = editBox.Text?.Trim() ?? string.Empty;
                if (string.IsNullOrEmpty(updated))
                {
                    ShowTransientStatus("A parancs nem lehet üres!", isError: true);
                    return;
                }
                _configService.UpdateSnippetStep(_config, templateId, stepId, noteBox.Text?.Trim(), updated);
                _editingStepId = null;
                RenderSteps();
                ShowTransientStatus("✓ Parancs frissítve");
                _onConfigMutated?.Invoke();
            }
            saveBtn.Click += (_, _) => SaveCommandEdit();
            editBox.PreviewKeyDown += (_, ev) =>
            {
                if ((ev.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None) ||
                    (ev.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control))
                {
                    ev.Handled = true;
                    SaveCommandEdit();
                }
                else if (ev.Key == Key.Escape)
                {
                    ev.Handled = true;
                    _editingStepId = null;
                    RenderSteps();
                }
            };

            editFooter.Children.Add(cancelBtn);
            editFooter.Children.Add(saveBtn);

            var editorStack = new StackPanel();
            editorStack.Children.Add(editorCaptionRow);
            editorStack.Children.Add(editBox);
            editorStack.Children.Add(editFooter);

            var editorWrapper = new Border
            {
                Tag = "CodeBlock",
                Background = new SolidColorBrush(Color.FromArgb(0xEE, 0x0C, 0x11, 0x1E)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x90, 0xD4, 0xA8, 0x53)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(8),
                Child = editorStack,
            };

            container.Children.Add(editorWrapper);
            editBox.Loaded += (_, _) =>
            {
                editBox.Focus();
                editBox.CaretIndex = editBox.Text.Length;
            };
        }
        else
        {
            var codeDefaultBorder = new SolidColorBrush(Color.FromRgb(0x2A, 0x39, 0x54));
            var codeHoverBorder = new SolidColorBrush(Color.FromArgb(170, 212, 168, 83));
            var codeCopiedBorder = (Brush)FindResource("SuccessBrush");
            var stripDefault = (Brush)FindResource("GoldAccentBrush");
            var stripCopied = (Brush)FindResource("SuccessBrush");

            var accentStrip = new Border
            {
                Width = 3.5,
                Background = stripDefault,
            };

            var codeText = new TextBox
            {
                Name = "CodeBlockTextBox",
                Text = resolvedCommand,
                IsReadOnly = true,
                IsReadOnlyCaretVisible = false,
                FontFamily = (FontFamily)FindResource("MonoFont"),
                FontSize = 11.5,
                Foreground = new SolidColorBrush(Color.FromRgb(0xDC, 0xEA, 0xFF)),
                CaretBrush = (Brush)FindResource("GoldBrightBrush"),
                SelectionBrush = new SolidColorBrush(Color.FromArgb(120, 212, 168, 83)),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0),
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.IBeam,
                FocusVisualStyle = null,
                Template = CreateBorderlessTextBoxTemplate(),
                ToolTip = "Egérrel kijelölhető (Ctrl+C), vagy kattints a Másol gombra",
            };

            var editCodeBtn = new Button
            {
                Padding = new Thickness(6, 2, 6, 2),
                Margin = new Thickness(0, 0, 4, 0),
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Top,
                Background = new SolidColorBrush(Color.FromArgb(30, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(69, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Content = new TextBlock
                {
                    Text = "✎",
                    FontSize = 10.5,
                    Foreground = (Brush)FindResource("TextPrimaryBrush"),
                },
                Template = CreatePillButtonTemplate(6),
                ToolTip = "Kódblokk szerkesztése",
            };

            var copyLabel = new TextBlock
            {
                Text = "Másol",
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)FindResource("GoldBrightBrush"),
            };

            var copyBtn = new Button
            {
                Padding = new Thickness(7, 2, 7, 2),
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Top,
                Background = new SolidColorBrush(Color.FromArgb(26, 212, 168, 83)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(95, 212, 168, 83)),
                BorderThickness = new Thickness(1),
                Content = copyLabel,
                Template = CreatePillButtonTemplate(6),
                ToolTip = "Másolás vágólapra",
            };

            var codeActions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(6, 0, 0, 0),
            };
            codeActions.Children.Add(editCodeBtn);
            codeActions.Children.Add(copyBtn);

            var codeInnerGrid = new Grid { Margin = new Thickness(10, 8, 8, 8) };
            codeInnerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            codeInnerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(codeText, 0);
            Grid.SetColumn(codeActions, 1);
            codeInnerGrid.Children.Add(codeText);
            codeInnerGrid.Children.Add(codeActions);

            var blockGrid = new Grid();
            blockGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            blockGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(accentStrip, 0);
            Grid.SetColumn(codeInnerGrid, 1);
            blockGrid.Children.Add(accentStrip);
            blockGrid.Children.Add(codeInnerGrid);

            var codeBlockBorder = new Border
            {
                Tag = "CodeBlock",
                Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x08, 0x0C, 0x14)),
                BorderBrush = codeDefaultBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                ClipToBounds = true,
                Cursor = Cursors.Arrow,
                ToolTip = "Kijelölhető egérrel (Ctrl+C), vagy kattints a Másol / ✎ gombra",
                Child = blockGrid,
            };

            var isFlashing = false;
            var pressedInside = false;

            async void TriggerCopyText(string textToCopy)
            {
                if (!TryCopyToClipboard(textToCopy))
                {
                    ShowTransientStatus("Nem sikerült a vágólapra másolni.", isError: true);
                    return;
                }

                isFlashing = true;
                codeBlockBorder.BorderBrush = codeCopiedBorder;
                accentStrip.Background = stripCopied;
                copyLabel.Text = "✓";
                copyLabel.Foreground = (Brush)FindResource("SuccessBrush");
                copyBtn.Background = (Brush)FindResource("SuccessSoftBrush");
                copyBtn.BorderBrush = codeCopiedBorder;
                ShowTransientStatus("✓ Vágólapra másolva!");

                await Task.Delay(1100);
                isFlashing = false;
                codeBlockBorder.BorderBrush = codeBlockBorder.IsMouseOver ? codeHoverBorder : codeDefaultBorder;
                accentStrip.Background = stripDefault;
                copyLabel.Text = "Másol";
                copyLabel.Foreground = (Brush)FindResource("GoldBrightBrush");
                copyBtn.Background = new SolidColorBrush(Color.FromArgb(26, 212, 168, 83));
                copyBtn.BorderBrush = new SolidColorBrush(Color.FromArgb(95, 212, 168, 83));
            }

            void EnterCodeEdit()
            {
                CommitInlineNote();
                BeginEditStep(stepId);
            }

            codeText.PreviewKeyDown += (_, ev) =>
            {
                if (Keyboard.Modifiers == ModifierKeys.Control && ev.Key == Key.C)
                {
                    ev.Handled = true;
                    var textToCopy = codeText.SelectionLength > 0 ? codeText.SelectedText : resolvedCommand;
                    TriggerCopyText(textToCopy);
                }
            };

            var blockCtx = new ContextMenu { Style = (Style)FindResource("DarkContextMenuStyle") };
            var itemStyle = (Style)FindResource("DarkMenuItemStyle");
            var sepStyle = (Style)FindResource("DarkMenuSeparatorStyle");

            var copyMenu = new MenuItem { Header = "Másolás (kijelölés vagy egész sor)", Style = itemStyle };
            copyMenu.Click += (_, _) =>
            {
                var textToCopy = codeText.SelectionLength > 0 ? codeText.SelectedText : resolvedCommand;
                TriggerCopyText(textToCopy);
            };
            blockCtx.Items.Add(copyMenu);

            var selectAllMenu = new MenuItem { Header = "Összes kijelölése", Style = itemStyle };
            selectAllMenu.Click += (_, _) =>
            {
                codeText.Focus();
                codeText.SelectAll();
            };
            blockCtx.Items.Add(selectAllMenu);

            var editMenu = new MenuItem { Header = "Kódblokk szerkesztése", Style = itemStyle };
            editMenu.Click += (_, _) => EnterCodeEdit();
            blockCtx.Items.Add(editMenu);

            blockCtx.Items.Add(new Separator { Style = sepStyle });

            var delMenu = new MenuItem
            {
                Header = "Sor törlése",
                Style = itemStyle,
                Foreground = (Brush)FindResource("DangerBrush"),
            };
            delMenu.Click += (_, _) =>
            {
                _configService.DeleteSnippetStep(_config, templateId, stepId);
                if (_editingStepId == stepId) _editingStepId = null;
                RenderFavoritesBar();
                RenderSteps();
                _onConfigMutated?.Invoke();
            };
            blockCtx.Items.Add(delMenu);
            codeBlockBorder.ContextMenu = blockCtx;
            codeText.ContextMenu = blockCtx;

            codeBlockBorder.MouseEnter += (_, _) =>
            {
                if (!isFlashing)
                {
                    codeBlockBorder.BorderBrush = codeHoverBorder;
                }
            };
            codeBlockBorder.MouseLeave += (_, _) =>
            {
                pressedInside = false;
                if (!isFlashing)
                {
                    codeBlockBorder.BorderBrush = codeDefaultBorder;
                }
            };
            codeBlockBorder.MouseLeftButtonDown += (_, ev) =>
            {
                if (ev.OriginalSource is DependencyObject dep && (IsInsideButton(dep) || IsInsideTextBox(dep))) return;
                pressedInside = true;
                ev.Handled = true;
            };
            codeBlockBorder.MouseLeftButtonUp += (_, ev) =>
            {
                if (!pressedInside) return;
                pressedInside = false;
                if (ev.OriginalSource is DependencyObject dep && (IsInsideButton(dep) || IsInsideTextBox(dep))) return;
                ev.Handled = true;
                TriggerCopyText(resolvedCommand);
            };

            editCodeBtn.Click += (_, ev) =>
            {
                ev.Handled = true;
                EnterCodeEdit();
            };
            copyBtn.Click += (_, ev) =>
            {
                ev.Handled = true;
                TriggerCopyText(resolvedCommand);
            };

            container.Children.Add(codeBlockBorder);
        }

        return container;
    }

    private static ControlTemplate CreateBorderlessTextBoxTemplate()
    {
        var borderFactory = new FrameworkElementFactory(typeof(Border));
        borderFactory.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        borderFactory.SetValue(Border.BorderThicknessProperty, new Thickness(0));

        var viewer = new FrameworkElementFactory(typeof(ScrollViewer));
        viewer.Name = "PART_ContentHost";
        viewer.SetValue(FrameworkElement.MarginProperty, new Thickness(0));
        borderFactory.AppendChild(viewer);

        return new ControlTemplate(typeof(TextBox)) { VisualTree = borderFactory };
    }

    private static bool IsInsideButton(DependencyObject? source)
    {
        while (source is not null)
        {
            if (source is Button) return true;
            source = GetSafeParent(source);
        }
        return false;
    }

    private static bool IsInsideTextBox(DependencyObject? source)
    {
        while (source is not null)
        {
            if (source is TextBox) return true;
            source = GetSafeParent(source);
        }
        return false;
    }

    private bool TryCopyToClipboard(string text)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        return ClipboardHelper.TrySetText(text, hwnd);
    }

    private void OnNewStepInputChanged(object sender, TextChangedEventArgs e)
    {
        NewStepNotePlaceholder.Visibility = string.IsNullOrEmpty(NewStepNoteBox.Text)
            ? Visibility.Visible
            : Visibility.Collapsed;
        NewStepCommandPlaceholder.Visibility = string.IsNullOrEmpty(NewStepCommandBox.Text)
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void OnNewStepCommandPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None)
        {
            e.Handled = true;
            AddStepFromInputs();
        }
    }

    private void OnAddStepClick(object sender, RoutedEventArgs e) => AddStepFromInputs();

    private void AddStepFromInputs()
    {
        var active = GetActiveTemplate();
        if (active is null) return;

        var cmd = NewStepCommandBox.Text?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(cmd))
        {
            ShowTransientStatus("Írd be a parancsot vagy útvonalat!", isError: true);
            NewStepCommandBox.Focus();
            return;
        }

        var note = NewStepNoteBox.Text?.Trim() ?? string.Empty;
        _configService.AddSnippetStep(_config, active.Id, note, cmd);

        NewStepNoteBox.Text = string.Empty;
        NewStepCommandBox.Text = string.Empty;
        RenderFavoritesBar();
        RenderSteps();
        StepsScrollViewer.ScrollToBottom();
        ShowTransientStatus("✓ Sor hozzáadva");
        _onConfigMutated?.Invoke();
    }

    private UuidEntry? GetActiveUuidEntry()
    {
        _config.SavedUuids ??= new List<UuidEntry>();
        if (string.IsNullOrWhiteSpace(_activeUuidId))
        {
            return null;
        }
        return _config.SavedUuids.FirstOrDefault(u => u.Id == _activeUuidId);
    }

    private void UpdateUuidDropdownHeader()
    {
        var active = GetActiveUuidEntry();
        if (active is null)
        {
            _activeUuidId = null;
            UuidSelectedNameText.Text = "— Nincs aktív UUID —";
            UuidSelectedNameText.Foreground = (Brush)FindResource("TextMutedBrush");
            UuidSelectedNameText.FontWeight = FontWeights.Normal;
            UuidDropdownToggle.ToolTip = "Válassz mentett UUID-t a parancsokhoz";
            CopyActiveUuidButton.IsEnabled = false;
        }
        else
        {
            UuidSelectedNameText.Text = active.Name;
            UuidSelectedNameText.Foreground = (Brush)FindResource("GoldBrightBrush");
            UuidSelectedNameText.FontWeight = FontWeights.SemiBold;
            UuidDropdownToggle.ToolTip = $"{active.Name}\n{active.Uuid}";
            CopyActiveUuidButton.IsEnabled = true;
        }
    }

    private void OnUuidDropdownToggleClick(object sender, RoutedEventArgs e)
    {
        UuidDropdownPopup.IsOpen = !UuidDropdownPopup.IsOpen;
    }

    private void OnUuidDropdownOpened(object sender, EventArgs e)
    {
        UuidDropdownToggle.IsHitTestVisible = false;
        UuidDropdownToggle.IsChecked = true;
        _editingUuidEntryId = null;
        RenderUuidDropdownItems();
    }

    private void OnUuidDropdownClosed(object sender, EventArgs e)
    {
        UuidDropdownToggle.IsHitTestVisible = true;
        UuidDropdownToggle.IsChecked = false;
        _editingUuidEntryId = null;
    }

    internal void BeginEditUuidInDropdown(string entryId)
    {
        _editingUuidEntryId = entryId;
        RenderUuidDropdownItems();
    }

    private void RenderUuidDropdownItems()
    {
        UuidDropdownItemsHost.Children.Clear();
        _config.SavedUuids ??= new List<UuidEntry>();

        var goldSoft = (Brush)FindResource("GoldSoftBrush");
        var goldBright = (Brush)FindResource("GoldBrightBrush");
        var textPrimary = (Brush)FindResource("TextPrimaryBrush");
        var textMuted = (Brush)FindResource("TextMutedBrush");
        var successBrush = (Brush)FindResource("SuccessBrush");
        var dangerBrush = (Brush)FindResource("DangerBrush");

        // None option
        var noneSelected = _activeUuidId is null;
        var noneBorder = new Border
        {
            Background = noneSelected ? goldSoft : Brushes.Transparent,
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(9, 6, 9, 6),
            Margin = new Thickness(2, 1, 2, 2),
            Cursor = Cursors.Hand,
            Child = new TextBlock
            {
                Text = "— Nincs aktív UUID —",
                FontSize = 12,
                FontStyle = FontStyles.Italic,
                Foreground = noneSelected ? goldBright : textMuted,
            },
        };
        noneBorder.MouseEnter += (_, _) => { if (!noneSelected) noneBorder.Background = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255)); };
        noneBorder.MouseLeave += (_, _) => { if (!noneSelected) noneBorder.Background = Brushes.Transparent; };
        noneBorder.MouseLeftButtonUp += (_, ev) =>
        {
            ev.Handled = true;
            _activeUuidId = null;
            _configService.UpdateSnippetActiveUuid(_config, null);
            UuidDropdownPopup.IsOpen = false;
            UpdateUuidDropdownHeader();
            RenderSteps();
            _onConfigMutated?.Invoke();
        };
        UuidDropdownItemsHost.Children.Add(noneBorder);

        if (_config.SavedUuids.Count == 0)
        {
            UuidDropdownItemsHost.Children.Add(new TextBlock
            {
                Text = "Még nincs mentett UUID. Kattints a + gombra!",
                FontSize = 11,
                Foreground = textMuted,
                Margin = new Thickness(10, 6, 10, 6),
                TextWrapping = TextWrapping.Wrap,
            });
            return;
        }

        foreach (var entry in _config.SavedUuids)
        {
            var captured = entry;
            var isCurrent = captured.Id == _activeUuidId;

            if (_editingUuidEntryId == captured.Id)
            {
                var editRow = new Grid { Margin = new Thickness(2, 2, 2, 2) };
                editRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                editRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                editRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var editBox = new TextBox
                {
                    Name = "DropdownUuidEditBox",
                    Style = (Style)FindResource("DarkTextBoxStyle"),
                    FontFamily = (FontFamily)FindResource("MonoFont"),
                    FontSize = 11,
                    MinHeight = 26,
                    Padding = new Thickness(6, 2, 6, 2),
                    Text = captured.Uuid,
                    ToolTip = $"{captured.Name} UUID szerkesztése (Enter = mentés)",
                };

                void SaveInlineUuid()
                {
                    var updated = (editBox.Text ?? string.Empty).Trim();
                    if (string.IsNullOrEmpty(updated))
                    {
                        ShowTransientStatus("A UUID érték nem lehet üres!", isError: true);
                        editBox.Focus();
                        return;
                    }

                    _configService.UpdateUuidEntry(_config, captured.Id, captured.Name, updated);
                    _editingUuidEntryId = null;
                    RenderUuidDropdownItems();
                    UpdateUuidDropdownHeader();
                    RenderSteps();
                    ShowTransientStatus($"✓ UUID mentve ({captured.Name})");
                    _onConfigMutated?.Invoke();
                }

                editBox.PreviewKeyDown += (_, ev) =>
                {
                    if (ev.Key == Key.Enter)
                    {
                        ev.Handled = true;
                        SaveInlineUuid();
                    }
                    else if (ev.Key == Key.Escape)
                    {
                        ev.Handled = true;
                        _editingUuidEntryId = null;
                        RenderUuidDropdownItems();
                    }
                };
                editBox.Loaded += (_, _) =>
                {
                    editBox.Focus();
                    Keyboard.Focus(editBox);
                    editBox.SelectAll();
                };

                var saveBtn = new Button
                {
                    Style = (Style)FindResource("IconSquareButtonStyle"),
                    Width = 22,
                    Height = 26,
                    Margin = new Thickness(3, 0, 0, 0),
                    ToolTip = "Mentés (Enter)",
                    Content = new TextBlock { Text = "✓", FontSize = 11.5, FontWeight = FontWeights.Bold, Foreground = successBrush },
                };
                saveBtn.Click += (_, ev) =>
                {
                    ev.Handled = true;
                    SaveInlineUuid();
                };

                var cancelBtn = new Button
                {
                    Style = (Style)FindResource("IconSquareButtonStyle"),
                    Width = 20,
                    Height = 26,
                    Margin = new Thickness(1, 0, 0, 0),
                    ToolTip = "Mégse (Esc)",
                    Content = new TextBlock { Text = "×", FontSize = 12, Foreground = textMuted },
                };
                cancelBtn.Click += (_, ev) =>
                {
                    ev.Handled = true;
                    _editingUuidEntryId = null;
                    RenderUuidDropdownItems();
                };

                Grid.SetColumn(editBox, 0);
                Grid.SetColumn(saveBtn, 1);
                Grid.SetColumn(cancelBtn, 2);
                editRow.Children.Add(editBox);
                editRow.Children.Add(saveBtn);
                editRow.Children.Add(cancelBtn);

                UuidDropdownItemsHost.Children.Add(new Border
                {
                    Background = new SolidColorBrush(Color.FromArgb(0xEE, 0x0C, 0x11, 0x1E)),
                    BorderBrush = (Brush)FindResource("GoldAccentBrush"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(3),
                    Margin = new Thickness(2, 1, 2, 1),
                    Child = editRow,
                });
            }
            else
            {
                var rowGrid = new Grid();
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var nameText = new TextBlock
                {
                    Text = captured.Name,
                    FontSize = 12.5,
                    FontWeight = isCurrent ? FontWeights.SemiBold : FontWeights.Normal,
                    Foreground = isCurrent ? goldBright : textPrimary,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Margin = new Thickness(4, 0, 6, 0),
                    ToolTip = captured.Uuid,
                };

                var pencilBtn = new Button
                {
                    Style = (Style)FindResource("IconSquareButtonStyle"),
                    Width = 22,
                    Height = 22,
                    ToolTip = "UUID szerkesztése",
                    Content = new TextBlock { Text = "✎", FontSize = 10.5, Foreground = textMuted },
                };
                pencilBtn.Click += (_, ev) =>
                {
                    ev.Handled = true;
                    BeginEditUuidInDropdown(captured.Id);
                };

                var delBtn = new Button
                {
                    Style = (Style)FindResource("IconSquareButtonStyle"),
                    Width = 20,
                    Height = 22,
                    Margin = new Thickness(1, 0, 0, 0),
                    ToolTip = "UUID törlése",
                    Content = new TextBlock { Text = "×", FontSize = 11.5, Foreground = dangerBrush },
                };
                delBtn.Click += (_, ev) =>
                {
                    ev.Handled = true;
                    _configService.DeleteUuidEntry(_config, captured.Id);
                    if (_activeUuidId == captured.Id) _activeUuidId = null;
                    RenderUuidDropdownItems();
                    UpdateUuidDropdownHeader();
                    RenderSteps();
                    ShowTransientStatus("UUID törölve");
                    _onConfigMutated?.Invoke();
                };

                Grid.SetColumn(nameText, 0);
                Grid.SetColumn(pencilBtn, 1);
                Grid.SetColumn(delBtn, 2);
                rowGrid.Children.Add(nameText);
                rowGrid.Children.Add(pencilBtn);
                rowGrid.Children.Add(delBtn);

                var rowBorder = new Border
                {
                    Background = isCurrent ? goldSoft : Brushes.Transparent,
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(5, 4, 3, 4),
                    Margin = new Thickness(2, 1, 2, 1),
                    Cursor = Cursors.Hand,
                    Child = rowGrid,
                };
                rowBorder.MouseEnter += (_, _) => { if (!isCurrent) rowBorder.Background = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255)); };
                rowBorder.MouseLeave += (_, _) => { if (!isCurrent) rowBorder.Background = Brushes.Transparent; };
                rowBorder.MouseLeftButtonUp += (_, ev) =>
                {
                    if (ev.OriginalSource is DependencyObject dep && IsInsideButton(dep)) return;
                    ev.Handled = true;
                    _activeUuidId = captured.Id;
                    _configService.UpdateSnippetActiveUuid(_config, captured.Id);
                    UuidDropdownPopup.IsOpen = false;
                    UpdateUuidDropdownHeader();
                    RenderSteps();
                    _onConfigMutated?.Invoke();
                };

                UuidDropdownItemsHost.Children.Add(rowBorder);
            }
        }
    }

    private void OnAddUuidClick(object sender, RoutedEventArgs e)
    {
        var clipText = ClipboardHelper.TryGetText(new WindowInteropHelper(this).Handle);
        var extracted = UuidSubstitutionHelper.ExtractUuidFromClipboard(clipText);
        OpenAddUuidBarWithText(extracted);
    }

    internal void OpenAddUuidBarWithText(string? prefillUuid)
    {
        UuidDropdownPopup.IsOpen = false;
        NewUuidNameInput.Text = string.Empty;
        NewUuidValueInput.Text = prefillUuid ?? string.Empty;
        UpdateNewUuidPlaceholders();
        UuidAddBar.Visibility = Visibility.Visible;
        NewUuidNameInput.Focus();
        Dispatcher.BeginInvoke(
            DispatcherPriority.Input,
            new Action(() =>
            {
                NewUuidNameInput.Focus();
                Keyboard.Focus(NewUuidNameInput);
            }));
    }

    private void OnNewUuidInputChanged(object sender, TextChangedEventArgs e) => UpdateNewUuidPlaceholders();

    private void UpdateNewUuidPlaceholders()
    {
        NewUuidNamePlaceholder.Visibility = string.IsNullOrEmpty(NewUuidNameInput.Text)
            ? Visibility.Visible
            : Visibility.Collapsed;
        NewUuidValuePlaceholder.Visibility = string.IsNullOrEmpty(NewUuidValueInput.Text)
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void OnNewUuidInputKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            SaveNewUuidFromBar();
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            UuidAddBar.Visibility = Visibility.Collapsed;
        }
    }

    private void OnSaveNewUuidClick(object sender, RoutedEventArgs e) => SaveNewUuidFromBar();

    private void OnCancelNewUuidClick(object sender, RoutedEventArgs e)
    {
        UuidAddBar.Visibility = Visibility.Collapsed;
    }

    private void SaveNewUuidFromBar()
    {
        var name = (NewUuidNameInput.Text ?? string.Empty).Trim();
        var uuid = (NewUuidValueInput.Text ?? string.Empty).Trim();

        if (string.IsNullOrEmpty(name))
        {
            ShowTransientStatus("Adj meg egy nevet a UUID-nak!", isError: true);
            NewUuidNameInput.Focus();
            return;
        }
        if (string.IsNullOrEmpty(uuid))
        {
            ShowTransientStatus("Add meg a UUID értéket!", isError: true);
            NewUuidValueInput.Focus();
            return;
        }

        var added = _configService.AddUuidEntry(_config, name, uuid);
        _activeUuidId = added.Id;
        UuidAddBar.Visibility = Visibility.Collapsed;
        UpdateUuidDropdownHeader();
        RenderSteps();
        ShowTransientStatus($"✓ UUID hozzáadva: {added.Name}");
        _onConfigMutated?.Invoke();
    }

    private void OnCopyActiveUuidClick(object sender, RoutedEventArgs e)
    {
        var active = GetActiveUuidEntry();
        if (active is null) return;

        if (TryCopyToClipboard(active.Uuid))
        {
            ShowTransientStatus($"✓ UUID másolva ({active.Name})");
        }
        else
        {
            ShowTransientStatus("Nem sikerült a vágólapra másolni.", isError: true);
        }
    }

    private void OnCopyAllStepsClick(object sender, RoutedEventArgs e)
    {
        var active = GetActiveTemplate();
        if (active is null || active.Steps.Count == 0) return;

        var activeUuid = GetActiveUuidEntry();
        var combined = string.Join(
            Environment.NewLine,
            active.Steps.Select(s => UuidSubstitutionHelper.ApplyUuid(s.Command, activeUuid?.Uuid)));
        if (TryCopyToClipboard(combined))
        {
            ShowTransientStatus($"✓ Összes ({active.Steps.Count} sor) másolva!");
        }
        else
        {
            ShowTransientStatus("Nem sikerült a vágólapra másolni.", isError: true);
        }
    }

    private void UpdateDefaultStatusText()
    {
        var active = GetActiveTemplate();
        PadStatusText.Foreground = (Brush)FindResource("TextMutedBrush");
        PadStatusText.Text = active is null
            ? "Nincs aktív sablon"
            : $"{active.Steps.Count} parancs / sor";
    }

    private void ShowTransientStatus(string message, bool isError = false)
    {
        PadStatusText.Foreground = isError
            ? (Brush)FindResource("DangerBrush")
            : (Brush)FindResource("SuccessBrush");
        PadStatusText.Text = message;
        _statusResetTimer.Stop();
        _statusResetTimer.Start();
    }
}
