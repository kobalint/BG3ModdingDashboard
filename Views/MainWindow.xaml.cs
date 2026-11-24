using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using BG3ModdingDashboard.Models;
using BG3ModdingDashboard.Services;

namespace BG3ModdingDashboard.Views;

public partial class MainWindow : Window
{
    private const double CardGap = 16;
    private const double CompactGap = 10;
    private const double CompactTileWidth = 102;
    private const double CompactTileHeight = 104;

    private readonly ConfigService _configService = new();
    private readonly LauncherService _launcherService = new();
    private readonly DispatcherTimer _notesSaveTimer;

    private DashboardConfig _config = new();
    private string _searchQuery = string.Empty;
    private string? _editingTodoId;
    private bool _notesDirty;
    private bool _suppressNotesEvent;

    private Point _dragStartPoint;
    private string? _dragCandidateCardId;

    public MainWindow()
    {
        InitializeComponent();
        NativeWindowHelper.EnableDarkTitleBar(this);

        _notesSaveTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(600),
        };
        _notesSaveTimer.Tick += (_, _) =>
        {
            _notesSaveTimer.Stop();
            FlushNotesSave();
        };

        PreviewKeyDown += OnWindowPreviewKeyDown;
        Closing += (_, _) => FlushNotesSave();

        LoadAndRender();
    }

    private void LoadAndRender()
    {
        _config = _configService.Load();
        ApplyNotesDrawerVisibility();
        ApplyCompactModeState();
        ApplyIconStyleButtonState();
        UpdateTopbarCounts();
        RenderSections();
        RenderTodos();

        _suppressNotesEvent = true;
        NotesTextBox.Text = _config.Notes ?? string.Empty;
        _suppressNotesEvent = false;
        _notesDirty = false;
        SetNotesStatus("Mentve ✓", "SuccessBrush", "SuccessSoftBrush");
    }

    private void ApplyNotesDrawerVisibility()
    {
        var isOpen = _config.Settings.NotesPanelOpen;
        NotesDrawer.Visibility = isOpen ? Visibility.Visible : Visibility.Collapsed;
        ToggleNotesButton.BorderBrush = isOpen
            ? (Brush)FindResource("GoldAccentBrush")
            : (Brush)FindResource("BorderSubtleBrush");
        ToggleNotesButton.Background = isOpen
            ? (Brush)FindResource("GoldSoftBrush")
            : new SolidColorBrush(Color.FromArgb(13, 255, 255, 255));
        ToggleNotesButton.Foreground = isOpen
            ? (Brush)FindResource("GoldBrightBrush")
            : (Brush)FindResource("TextSecondaryBrush");

        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(RenderSections));
    }

    private void ApplyCompactModeState()
    {
        var isCompact = _config.Settings.CompactMode;
        CompactModeButton.BorderBrush = isCompact
            ? (Brush)FindResource("GoldAccentBrush")
            : (Brush)FindResource("BorderSubtleBrush");
        CompactModeButton.Background = isCompact
            ? (Brush)FindResource("GoldSoftBrush")
            : new SolidColorBrush(Color.FromArgb(13, 255, 255, 255));
        CompactModeButton.Foreground = isCompact
            ? (Brush)FindResource("GoldBrightBrush")
            : (Brush)FindResource("TextSecondaryBrush");

        DashboardContentStack.Margin = isCompact
            ? new Thickness(14, 14, 14, 28)
            : new Thickness(26, 22, 26, 44);
    }

    private void ApplyIconStyleButtonState()
    {
        var style = GlobalIconStyles.Normalize(_config.Settings.AppIconStyle);
        IconStyleText.Text = style switch
        {
            GlobalIconStyles.Original => "Ikonok: Eredeti",
            GlobalIconStyles.Themed => "Ikonok: Témázott",
            _ => "Ikonok: Kártya",
        };

        var isOverridden = style != GlobalIconStyles.PerCard;
        IconStyleButton.BorderBrush = isOverridden
            ? (Brush)FindResource("GoldAccentBrush")
            : (Brush)FindResource("BorderSubtleBrush");
        IconStyleButton.Background = isOverridden
            ? (Brush)FindResource("GoldSoftBrush")
            : new SolidColorBrush(Color.FromArgb(13, 255, 255, 255));
        IconStyleButton.Foreground = isOverridden
            ? (Brush)FindResource("GoldBrightBrush")
            : (Brush)FindResource("TextSecondaryBrush");
    }

    private void UpdateTopbarCounts()
    {
        var launchAllCount = _config.Cards.Count(c => c.IncludeInLaunchAll);
        LaunchAllCountText.Text = launchAllCount.ToString();
        LaunchAllButton.IsEnabled = launchAllCount > 0;

        var openTodoCount = _config.Todos.Count(t => !t.Done);
        TodoOpenCountText.Text = openTodoCount.ToString();
    }

    private void OnWindowSizeChanged(object sender, SizeChangedEventArgs e)
    {
        var w = e.NewSize.Width;
        var narrow = w < 900;
        var veryNarrow = w < 620;

        BrandSubtitle.Visibility = narrow ? Visibility.Collapsed : Visibility.Visible;
        SearchBoxContainer.Width = veryNarrow ? Math.Max(150, w - 56) : narrow ? 210 : 280;
        LaunchAllLabelText.Text = narrow ? "Indítás" : "Minden eszköz indítása";
        ToggleNotesLabelText.Text = narrow ? "TODO" : "Jegyzetek & TODO";
        NotesDrawer.Width = w < 860 ? 290 : 370;
    }

    private (int Columns, double CardWidth) ComputeGridMetrics()
    {
        var viewport = MainScrollViewer.ViewportWidth;
        if (double.IsNaN(viewport) || viewport <= 0)
        {
            viewport = Math.Max(360, ActualWidth - (_config.Settings.NotesPanelOpen ? NotesDrawer.Width : 0));
        }

        var available = Math.Max(240, viewport - 54);
        var columns = Math.Max(1, (int)Math.Floor((available + CardGap) / (280 + CardGap)));
        var cardWidth = Math.Floor((available - (columns - 1) * CardGap) / columns);
        return (columns, Math.Max(220, cardWidth));
    }

    private void OnMainViewportSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (Math.Abs(e.NewSize.Width - e.PreviousSize.Width) > 1)
        {
            RenderSections();
        }
    }

    private static bool MatchesSearch(CardConfig card, string query)
    {
        if (string.IsNullOrWhiteSpace(query)) return true;

        var parts = new[]
        {
            card.Title,
            card.Subtitle,
            card.Path,
            card.Url,
            CardTypes.GetDisplayLabel(card.Type),
            card.Left?.Label,
            card.Left?.Path,
            card.Right?.Label,
            card.Right?.Path,
        };

        return parts.Any(p => !string.IsNullOrEmpty(p) &&
                              p.Contains(query, StringComparison.OrdinalIgnoreCase));
    }

    private void RenderSections()
    {
        SectionsHost.Children.Clear();
        var query = _searchQuery.Trim();
        var isCompact = _config.Settings.CompactMode;
        var gap = isCompact ? CompactGap : CardGap;
        var (columns, cardWidth) = ComputeGridMetrics();
        var splitWidth = columns >= 2 ? cardWidth * 2 + CardGap : cardWidth;

        var viewportWidth = MainScrollViewer.ViewportWidth;
        if (double.IsNaN(viewportWidth) || viewportWidth <= 0)
        {
            viewportWidth = Math.Max(320, ActualWidth - (_config.Settings.NotesPanelOpen ? NotesDrawer.Width : 0));
        }
        var compactAvail = Math.Max(220, viewportWidth - 30);

        var totalVisible = 0;

        foreach (var section in _config.Sections)
        {
            var sectionCards = _config.Cards.Where(c => c.SectionId == section.Id).ToList();
            var visibleCards = string.IsNullOrEmpty(query)
                ? sectionCards
                : sectionCards.Where(c => MatchesSearch(c, query)).ToList();

            if (!string.IsNullOrEmpty(query) && visibleCards.Count == 0)
            {
                continue;
            }

            totalVisible += visibleCards.Count;
            var isCollapsed = string.IsNullOrEmpty(query) && section.Collapsed;

            var sectionContainer = new StackPanel { Margin = new Thickness(0, 0, 0, isCompact ? 14 : 24) };

            // Section Header
            var headerBorder = new Border
            {
                BorderBrush = (Brush)FindResource("BorderSubtleBrush"),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(0, 0, 0, isCompact ? 5 : 8),
                Margin = new Thickness(0, 0, 0, isCompact ? 10 : 14),
            };
            var headerGrid = new Grid();

            var toggleBtn = new Button
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(4, 2, 8, 2),
                Cursor = Cursors.Hand,
                HorizontalAlignment = HorizontalAlignment.Left,
                Template = CreateFlatButtonTemplate(),
            };
            var toggleContent = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            toggleContent.Children.Add(new Path
            {
                Data = Geometry.Parse(isCollapsed ? "M9 6 L15 12 L9 18" : "M6 9 L12 15 L18 9"),
                Width = isCompact ? 10 : 12,
                Height = isCompact ? 10 : 12,
                Stretch = Stretch.Uniform,
                Stroke = (Brush)FindResource("TextMutedBrush"),
                StrokeThickness = 2,
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center,
            });
            toggleContent.Children.Add(new Path
            {
                Data = IconLibrary.GetGeometry(section.Icon),
                Width = isCompact ? 14 : 17,
                Height = isCompact ? 14 : 17,
                Stretch = Stretch.Uniform,
                Stroke = (Brush)FindResource("GoldAccentBrush"),
                StrokeThickness = 1.8,
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center,
            });
            toggleContent.Children.Add(new TextBlock
            {
                Text = section.Title,
                FontFamily = (FontFamily)FindResource("DisplayFont"),
                FontSize = isCompact ? 14 : 16,
                FontWeight = FontWeights.Bold,
                Foreground = (Brush)FindResource("TextPrimaryBrush"),
                VerticalAlignment = VerticalAlignment.Center,
            });
            toggleContent.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(18, 255, 255, 255)),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(7, 1, 7, 1),
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = visibleCards.Count.ToString(),
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = (Brush)FindResource("TextSecondaryBrush"),
                },
            });
            toggleBtn.Content = toggleContent;
            toggleBtn.Click += (_, _) => ToggleSectionCollapsed(section.Id);

            var addToSectionBtn = new Button
            {
                Content = "+ Új ide",
                Style = (Style)FindResource("GhostButtonStyle"),
                MinHeight = isCompact ? 24 : 28,
                Height = isCompact ? 24 : 28,
                Padding = new Thickness(9, 2, 9, 2),
                FontSize = isCompact ? 11.5 : 12,
                HorizontalAlignment = HorizontalAlignment.Right,
            };
            addToSectionBtn.Click += (_, _) => OpenAddCardDialog(section.Id);

            headerGrid.Children.Add(toggleBtn);
            headerGrid.Children.Add(addToSectionBtn);
            headerBorder.Child = headerGrid;
            sectionContainer.Children.Add(headerBorder);

            if (!isCollapsed)
            {
                var dropFrame = new Border
                {
                    CornerRadius = new CornerRadius(12),
                    BorderThickness = new Thickness(1),
                    BorderBrush = Brushes.Transparent,
                    Background = Brushes.Transparent,
                };

                var wrap = new WrapPanel
                {
                    AllowDrop = true,
                    Background = Brushes.Transparent,
                    Margin = new Thickness(0, 0, -gap, 0),
                };
                BindSectionDropEvents(wrap, dropFrame, section.Id);

                if (visibleCards.Count == 0)
                {
                    wrap.Children.Add(new Border
                    {
                        Width = isCompact ? compactAvail : Math.Max(240, columns * cardWidth + (columns - 1) * CardGap),
                        Padding = new Thickness(isCompact ? 12 : 18),
                        CornerRadius = new CornerRadius(12),
                        BorderBrush = (Brush)FindResource("BorderSubtleBrush"),
                        BorderThickness = new Thickness(1),
                        Background = new SolidColorBrush(Color.FromArgb(10, 255, 255, 255)),
                        Child = new TextBlock
                        {
                            Text = "Még nincs gomb ebben a szekcióban — kattints a „+ Új ide” gombra vagy húzz ide fájlokat / mappákat.",
                            Foreground = (Brush)FindResource("TextMutedBrush"),
                            FontSize = 12.5,
                            TextWrapping = TextWrapping.Wrap,
                            HorizontalAlignment = HorizontalAlignment.Center,
                        },
                    });
                }
                else
                {
                    foreach (var card in visibleCards)
                    {
                        if (isCompact)
                        {
                            var compactSplitW = Math.Min(CompactTileWidth * 2 + CompactGap, compactAvail);
                            wrap.Children.Add(BuildCompactTileElement(
                                card,
                                card.Type == CardTypes.SplitApp ? compactSplitW : CompactTileWidth));
                        }
                        else
                        {
                            var width = card.Type == CardTypes.SplitApp ? splitWidth : cardWidth;
                            wrap.Children.Add(BuildCardElement(card, width));
                        }
                    }
                }

                dropFrame.Child = wrap;
                sectionContainer.Children.Add(dropFrame);
            }

            SectionsHost.Children.Add(sectionContainer);
        }

        EmptySearchState.Visibility = !string.IsNullOrEmpty(query) && totalVisible == 0
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private static Color ParseAccentColor(string? hex)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(hex))
            {
                return (Color)ColorConverter.ConvertFromString(hex);
            }
        }
        catch
        {
            // Fall back to RPG gold.
        }
        return (Color)ColorConverter.ConvertFromString("#d4a853");
    }

    private Border BuildCardElement(CardConfig card, double width)
    {
        var accentColor = ParseAccentColor(card.AccentColor);
        var accentBrush = new SolidColorBrush(accentColor);
        var accentSoftBrush = new SolidColorBrush(Color.FromArgb(38, accentColor.R, accentColor.G, accentColor.B));
        var surfaceBrush = (Brush)FindResource("BgSurfaceBrush");
        var hoverBrush = (Brush)FindResource("BgSurfaceHoverBrush");
        var subtleBorder = (Brush)FindResource("BorderSubtleBrush");

        var isSplit = card.Type == CardTypes.SplitApp;

        var cardBorder = new Border
        {
            Width = width,
            MinHeight = isSplit ? 148 : 124,
            Margin = new Thickness(0, 0, CardGap, CardGap),
            Background = surfaceBrush,
            BorderBrush = subtleBorder,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(15),
            ClipToBounds = true,
            AllowDrop = true,
            Cursor = isSplit ? Cursors.Arrow : Cursors.Hand,
            Tag = card.Id,
            Effect = new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 16,
                ShadowDepth = 4,
                Opacity = 0.35,
            },
        };

        cardBorder.MouseEnter += (_, _) =>
        {
            cardBorder.Background = hoverBrush;
            cardBorder.BorderBrush = accentBrush;
        };
        cardBorder.MouseLeave += (_, _) =>
        {
            cardBorder.Background = surfaceBrush;
            cardBorder.BorderBrush = subtleBorder;
        };

        var rootGrid = new Grid();
        rootGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
        rootGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        // Left Accent Strip
        rootGrid.Children.Add(new Border
        {
            Background = accentBrush,
            CornerRadius = new CornerRadius(15, 0, 0, 15),
        });

        var contentGrid = new Grid { Margin = new Thickness(15, 14, 14, 12) };
        Grid.SetColumn(contentGrid, 1);

        // Top-right 3-dots Menu Button
        var menuBtn = CreateCardMenuButton(card);
        contentGrid.Children.Add(menuBtn);
        cardBorder.ContextMenu = BuildCardContextMenu(card);

        if (isSplit)
        {
            contentGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            contentGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(12) });
            contentGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Top Info Row
            var headerGrid = new Grid();
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            headerGrid.Children.Add(CreateCardIconVisual(card, accentBrush, accentSoftBrush, 44));

            var textStack = new StackPanel
            {
                Margin = new Thickness(13, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            Grid.SetColumn(textStack, 1);
            textStack.Children.Add(new TextBlock
            {
                Text = card.Title,
                FontSize = 15.5,
                FontWeight = FontWeights.Bold,
                Foreground = (Brush)FindResource("TextPrimaryBrush"),
                TextTrimming = TextTrimming.CharacterEllipsis,
            });
            textStack.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(card.Subtitle)
                    ? "Két indítási konfiguráció egymás mellett"
                    : card.Subtitle,
                FontSize = 12.5,
                Foreground = (Brush)FindResource("TextSecondaryBrush"),
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 2, 0, 0),
            });
            headerGrid.Children.Add(textStack);

            var typeBadge = CreateTypeBadge(card.Type);
            typeBadge.Margin = new Thickness(0, 2, 34, 0);
            typeBadge.VerticalAlignment = VerticalAlignment.Top;
            Grid.SetColumn(typeBadge, 2);
            headerGrid.Children.Add(typeBadge);

            contentGrid.Children.Add(headerGrid);

            // Bottom 50% - 50% Split Halves
            var halvesGrid = new Grid();
            Grid.SetRow(halvesGrid, 2);
            halvesGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            halvesGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            halvesGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var leftHalf = BuildSplitHalfButton(card, card.Left, "left", accentBrush, accentSoftBrush, compact: false);
            Grid.SetColumn(leftHalf, 0);
            halvesGrid.Children.Add(leftHalf);

            var rightHalf = BuildSplitHalfButton(card, card.Right, "right", accentBrush, accentSoftBrush, compact: false);
            Grid.SetColumn(rightHalf, 2);
            halvesGrid.Children.Add(rightHalf);

            contentGrid.Children.Add(halvesGrid);
        }
        else
        {
            contentGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            contentGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var mainRow = new Grid();
            mainRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            mainRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            mainRow.Children.Add(CreateCardIconVisual(card, accentBrush, accentSoftBrush, 48));

            var targetText = card.Type == CardTypes.Link ? (card.Url ?? string.Empty) : (card.Path ?? string.Empty);
            cardBorder.ToolTip = BuildCardTooltip(card, targetText);

            var textStack = new StackPanel
            {
                Margin = new Thickness(13, 0, 26, 0),
                VerticalAlignment = VerticalAlignment.Top,
            };
            Grid.SetColumn(textStack, 1);
            textStack.Children.Add(new TextBlock
            {
                Text = card.Title,
                FontSize = 15.5,
                FontWeight = FontWeights.Bold,
                Foreground = (Brush)FindResource("TextPrimaryBrush"),
                TextTrimming = TextTrimming.CharacterEllipsis,
            });
            if (!string.IsNullOrWhiteSpace(card.Subtitle))
            {
                textStack.Children.Add(new TextBlock
                {
                    Text = card.Subtitle,
                    FontSize = 12.5,
                    Foreground = (Brush)FindResource("TextSecondaryBrush"),
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Margin = new Thickness(0, 2, 0, 0),
                });
            }
            textStack.Children.Add(new TextBlock
            {
                Text = targetText,
                FontFamily = (FontFamily)FindResource("MonoFont"),
                FontSize = 11,
                Foreground = (Brush)FindResource("TextMutedBrush"),
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 4, 0, 0),
            });
            mainRow.Children.Add(textStack);
            contentGrid.Children.Add(mainRow);

            // Footer Row
            var footerGrid = new Grid { Margin = new Thickness(0, 12, 0, 0) };
            Grid.SetRow(footerGrid, 1);

            var badges = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            badges.Children.Add(CreateTypeBadge(card.Type));
            if (card.IncludeInLaunchAll)
            {
                badges.Children.Add(new Border
                {
                    Background = (Brush)FindResource("SuccessSoftBrush"),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(75, 56, 184, 124)),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(7, 2, 7, 2),
                    Margin = new Thickness(6, 0, 0, 0),
                    Child = new TextBlock
                    {
                        Text = "Alap eszköz",
                        FontSize = 10.5,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = (Brush)FindResource("SuccessBrush"),
                    },
                });
            }
            footerGrid.Children.Add(badges);

            if (card.Type is CardTypes.App or CardTypes.Folder)
            {
                var exists = LauncherService.CheckLocalPathExists(card.Path, expectDir: card.Type == CardTypes.Folder);
                if (exists == false)
                {
                    var missingPanel = new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        VerticalAlignment = VerticalAlignment.Center,
                        ToolTip = "A megadott helyi útvonal nem található — szerkesztéssel állítsd be",
                    };
                    missingPanel.Children.Add(new Ellipse
                    {
                        Width = 7,
                        Height = 7,
                        Fill = (Brush)FindResource("WarningBrush"),
                        Margin = new Thickness(0, 0, 5, 0),
                    });
                    missingPanel.Children.Add(new TextBlock
                    {
                        Text = "Útvonal beállítandó",
                        FontSize = 11,
                        Foreground = (Brush)FindResource("WarningBrush"),
                    });
                    footerGrid.Children.Add(missingPanel);
                }
            }

            contentGrid.Children.Add(footerGrid);

            cardBorder.MouseLeftButtonUp += (_, ev) =>
            {
                if (IsInsideButton(ev.OriginalSource as DependencyObject)) return;
                LaunchCardWithToast(card, null);
            };
        }

        rootGrid.Children.Add(contentGrid);
        cardBorder.Child = rootGrid;

        BindCardDragEvents(cardBorder, card);
        return cardBorder;
    }

    private Border BuildCompactTileElement(CardConfig card, double width)
    {
        var accentColor = ParseAccentColor(card.AccentColor);
        var accentBrush = new SolidColorBrush(accentColor);
        var accentSoftBrush = new SolidColorBrush(Color.FromArgb(38, accentColor.R, accentColor.G, accentColor.B));
        var surfaceBrush = (Brush)FindResource("BgSurfaceBrush");
        var hoverBrush = (Brush)FindResource("BgSurfaceHoverBrush");
        var subtleBorder = (Brush)FindResource("BorderSubtleBrush");

        var isSplit = card.Type == CardTypes.SplitApp;

        var tileBorder = new Border
        {
            Width = width,
            Height = CompactTileHeight,
            Margin = new Thickness(0, 0, CompactGap, CompactGap),
            Background = surfaceBrush,
            BorderBrush = subtleBorder,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(13),
            ClipToBounds = true,
            AllowDrop = true,
            Cursor = isSplit ? Cursors.Arrow : Cursors.Hand,
            Tag = card.Id,
        };

        var menuBtn = CreateCardMenuButton(card);
        menuBtn.Width = 22;
        menuBtn.Height = 22;
        menuBtn.Opacity = 0;

        tileBorder.MouseEnter += (_, _) =>
        {
            tileBorder.Background = hoverBrush;
            tileBorder.BorderBrush = accentBrush;
            menuBtn.Opacity = 1;
        };
        tileBorder.MouseLeave += (_, _) =>
        {
            tileBorder.Background = surfaceBrush;
            tileBorder.BorderBrush = subtleBorder;
            menuBtn.Opacity = 0;
        };

        tileBorder.ContextMenu = BuildCardContextMenu(card);

        var rootGrid = new Grid();
        rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(3) });
        rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        // Top 3px accent strip
        rootGrid.Children.Add(new Border
        {
            Background = accentBrush,
            CornerRadius = new CornerRadius(13, 13, 0, 0),
        });

        var innerGrid = new Grid { Margin = new Thickness(6, 5, 6, 6) };
        Grid.SetRow(innerGrid, 1);

        menuBtn.Margin = new Thickness(0, -1, -1, 0);
        innerGrid.Children.Add(menuBtn);

        if (isSplit)
        {
            innerGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            innerGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(6) });
            innerGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var headStack = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(2, 0, 22, 0),
            };
            headStack.Children.Add(CreateCardIconVisual(card, accentBrush, accentSoftBrush, 24));
            headStack.Children.Add(new TextBlock
            {
                Text = card.Title,
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                Foreground = (Brush)FindResource("TextPrimaryBrush"),
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(7, 0, 0, 0),
            });
            innerGrid.Children.Add(headStack);

            var halvesGrid = new Grid();
            Grid.SetRow(halvesGrid, 2);
            halvesGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            halvesGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            halvesGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var leftBtn = BuildSplitHalfButton(card, card.Left, "left", accentBrush, accentSoftBrush, compact: true);
            Grid.SetColumn(leftBtn, 0);
            halvesGrid.Children.Add(leftBtn);

            var rightBtn = BuildSplitHalfButton(card, card.Right, "right", accentBrush, accentSoftBrush, compact: true);
            Grid.SetColumn(rightBtn, 2);
            halvesGrid.Children.Add(rightBtn);

            innerGrid.Children.Add(halvesGrid);
            tileBorder.ToolTip = $"{card.Title}\nBal: {card.Left?.Path}\nJobb: {card.Right?.Path}";
        }
        else
        {
            var targetText = card.Type == CardTypes.Link ? (card.Url ?? string.Empty) : (card.Path ?? string.Empty);
            tileBorder.ToolTip = BuildCardTooltip(card, targetText);

            // Corner indicator dot (missing path or startup tool)
            if (card.Type is CardTypes.App or CardTypes.Folder)
            {
                var exists = LauncherService.CheckLocalPathExists(card.Path, expectDir: card.Type == CardTypes.Folder);
                if (exists == false)
                {
                    innerGrid.Children.Add(new Ellipse
                    {
                        Width = 7,
                        Height = 7,
                        Fill = (Brush)FindResource("WarningBrush"),
                        HorizontalAlignment = HorizontalAlignment.Left,
                        VerticalAlignment = VerticalAlignment.Top,
                        Margin = new Thickness(2, 2, 0, 0),
                        ToolTip = "Útvonal beállítandó",
                    });
                }
                else if (card.IncludeInLaunchAll)
                {
                    innerGrid.Children.Add(new Ellipse
                    {
                        Width = 6,
                        Height = 6,
                        Fill = (Brush)FindResource("SuccessBrush"),
                        HorizontalAlignment = HorizontalAlignment.Left,
                        VerticalAlignment = VerticalAlignment.Top,
                        Margin = new Thickness(2, 2, 0, 0),
                        ToolTip = "Alap eszköz (Minden indítása)",
                    });
                }
            }

            var centerStack = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };

            var iconVisual = CreateCardIconVisual(card, accentBrush, accentSoftBrush, 44);
            iconVisual.HorizontalAlignment = HorizontalAlignment.Center;
            centerStack.Children.Add(iconVisual);

            centerStack.Children.Add(new TextBlock
            {
                Text = card.Title,
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)FindResource("TextPrimaryBrush"),
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxHeight = 32,
                Width = width - 14,
                Margin = new Thickness(0, 6, 0, 0),
            });

            innerGrid.Children.Add(centerStack);

            tileBorder.MouseLeftButtonUp += (_, ev) =>
            {
                if (IsInsideButton(ev.OriginalSource as DependencyObject)) return;
                LaunchCardWithToast(card, null);
            };
        }

        rootGrid.Children.Add(innerGrid);
        tileBorder.Child = rootGrid;

        BindCardDragEvents(tileBorder, card);
        return tileBorder;
    }

    private Button CreateCardMenuButton(CardConfig card)
    {
        var menuBtn = new Button
        {
            Style = (Style)FindResource("IconSquareButtonStyle"),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            ToolTip = "Gomb műveletek",
            Tag = "MenuButton",
            Content = new TextBlock
            {
                Text = "⋮",
                FontSize = 15,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, -1, 0, 0),
            },
        };
        Panel.SetZIndex(menuBtn, 5);
        menuBtn.Click += (_, ev) =>
        {
            ev.Handled = true;
            var menu = BuildCardContextMenu(card);
            menu.PlacementTarget = menuBtn;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            menu.IsOpen = true;
        };
        return menuBtn;
    }

    private static string BuildCardTooltip(CardConfig card, string targetText)
    {
        var lines = new List<string> { card.Title };
        if (!string.IsNullOrWhiteSpace(card.Subtitle))
        {
            lines.Add(card.Subtitle);
        }
        if (!string.IsNullOrWhiteSpace(targetText))
        {
            lines.Add(targetText);
        }
        lines.Add($"[{CardTypes.GetDisplayLabel(card.Type)}]");
        return string.Join("\n", lines);
    }

    private Border CreateCardIconVisual(CardConfig card, Brush accentBrush, Brush accentSoftBrush, double size)
    {
        var bmp = AppIconService.ResolveCardIconBitmap(card, _config.Settings.AppIconStyle, out var effectiveMode);
        if (bmp is not null)
        {
            return new Border
            {
                Width = size,
                Height = size,
                CornerRadius = new CornerRadius(size * 0.25),
                Background = effectiveMode == IconModes.AppThemed
                    ? accentSoftBrush
                    : new SolidColorBrush(Color.FromArgb(20, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Child = CreateHighQualityImage(bmp, size * 0.68),
            };
        }

        return CreateVectorIconBadge(card.Icon, accentBrush, accentSoftBrush, size);
    }

    private static Image CreateHighQualityImage(System.Windows.Media.Imaging.BitmapSource source, double iconSize)
    {
        var img = new Image
        {
            Source = source,
            Width = iconSize,
            Height = iconSize,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
        return img;
    }

    private static Border CreateVectorIconBadge(string iconId, Brush accentBrush, Brush accentSoftBrush, double size)
    {
        return new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(size * 0.25),
            Background = accentSoftBrush,
            BorderBrush = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            Child = new Path
            {
                Data = IconLibrary.GetGeometry(iconId),
                Width = size * 0.5,
                Height = size * 0.5,
                Stretch = Stretch.Uniform,
                Stroke = accentBrush,
                StrokeThickness = 1.8,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };
    }

    private Border CreateTypeBadge(string type)
    {
        var (fgHex, bgColor, bdColor) = type switch
        {
            CardTypes.App => ("#F4A261", Color.FromArgb(30, 244, 162, 97), Color.FromArgb(68, 244, 162, 97)),
            CardTypes.Folder => ("#E9C46A", Color.FromArgb(30, 233, 196, 106), Color.FromArgb(68, 233, 196, 106)),
            CardTypes.Link => ("#60A5FA", Color.FromArgb(30, 96, 165, 250), Color.FromArgb(68, 96, 165, 250)),
            CardTypes.SplitApp => ("#E7C275", Color.FromArgb(38, 212, 168, 83), Color.FromArgb(85, 212, 168, 83)),
            _ => ("#A1A9BD", Color.FromArgb(20, 255, 255, 255), Color.FromArgb(40, 255, 255, 255)),
        };

        return new Border
        {
            Background = new SolidColorBrush(bgColor),
            BorderBrush = new SolidColorBrush(bdColor),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(8, 2, 8, 2),
            Child = new TextBlock
            {
                Text = CardTypes.GetDisplayLabel(type),
                FontSize = 11,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(fgHex)),
            },
        };
    }

    private Button BuildSplitHalfButton(
        CardConfig card,
        SplitSideConfig? sideCfg,
        string sideKey,
        Brush accentBrush,
        Brush accentSoftBrush,
        bool compact)
    {
        var label = sideCfg?.Label ?? (sideKey == "left" ? "Bal oldal" : "Jobb oldal");
        var rawPath = sideCfg?.Path ?? string.Empty;
        var exists = LauncherService.CheckLocalPathExists(rawPath, expectDir: false);

        var normalBg = new SolidColorBrush(Color.FromArgb(205, 11, 14, 22));
        var normalBorder = new SolidColorBrush(Color.FromArgb(28, 255, 255, 255));

        var btn = new Button
        {
            MinHeight = compact ? 42 : 62,
            Padding = compact ? new Thickness(7, 4, 7, 4) : new Thickness(12, 9, 12, 9),
            Cursor = Cursors.Hand,
            ToolTip = rawPath,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Tag = "SplitHalf",
            Background = normalBg,
            BorderBrush = normalBorder,
            Template = CreateSplitHalfTemplate(compact ? 8 : 11),
        };

        btn.MouseEnter += (_, _) =>
        {
            btn.Background = accentSoftBrush;
            btn.BorderBrush = accentBrush;
        };
        btn.MouseLeave += (_, _) =>
        {
            btn.Background = normalBg;
            btn.BorderBrush = normalBorder;
        };

        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var topGrid = new Grid();

        var labelPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        labelPanel.Children.Add(new Path
        {
            Data = Geometry.Parse("M6 4 L20 12 L6 20 Z"),
            Width = compact ? 9 : 11,
            Height = compact ? 9 : 11,
            Stretch = Stretch.Uniform,
            Fill = accentBrush,
            Margin = new Thickness(0, 0, compact ? 5 : 7, 0),
            VerticalAlignment = VerticalAlignment.Center,
        });
        labelPanel.Children.Add(new TextBlock
        {
            Text = label,
            FontSize = compact ? 11.5 : 14,
            FontWeight = FontWeights.Bold,
            Foreground = (Brush)FindResource("TextPrimaryBrush"),
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        topGrid.Children.Add(labelPanel);

        if (exists == false)
        {
            topGrid.Children.Add(new Ellipse
            {
                Width = compact ? 6 : 7,
                Height = compact ? 6 : 7,
                Fill = (Brush)FindResource("WarningBrush"),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = "Az .exe jelenleg nem található ezen az útvonalon",
            });
        }

        stack.Children.Add(topGrid);
        if (!compact)
        {
            stack.Children.Add(new TextBlock
            {
                Text = ShortenPath(rawPath),
                FontFamily = (FontFamily)FindResource("MonoFont"),
                FontSize = 11,
                Foreground = (Brush)FindResource("TextMutedBrush"),
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 4, 0, 0),
            });
        }

        btn.Content = stack;
        btn.Click += (_, ev) =>
        {
            ev.Handled = true;
            LaunchCardWithToast(card, sideKey);
        };

        return btn;
    }

    private static ControlTemplate CreateSplitHalfTemplate(double cornerRadius)
    {
        var borderFactory = new FrameworkElementFactory(typeof(Border));
        borderFactory.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(BackgroundProperty));
        borderFactory.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(BorderBrushProperty));
        borderFactory.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        borderFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(cornerRadius));
        borderFactory.SetValue(Border.PaddingProperty, new TemplateBindingExtension(PaddingProperty));

        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        borderFactory.AppendChild(presenter);

        return new ControlTemplate(typeof(Button)) { VisualTree = borderFactory };
    }

    private static ControlTemplate CreateFlatButtonTemplate()
    {
        var borderFactory = new FrameworkElementFactory(typeof(Border));
        borderFactory.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(BackgroundProperty));
        borderFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
        borderFactory.SetValue(Border.PaddingProperty, new TemplateBindingExtension(PaddingProperty));
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        borderFactory.AppendChild(presenter);
        return new ControlTemplate(typeof(Button)) { VisualTree = borderFactory };
    }

    private ContextMenu BuildCardContextMenu(CardConfig card)
    {
        var menu = new ContextMenu { Style = (Style)FindResource("DarkContextMenuStyle") };
        var itemStyle = (Style)FindResource("DarkMenuItemStyle");
        var sepStyle = (Style)FindResource("DarkMenuSeparatorStyle");

        var sectionCards = _config.Cards.Where(c => c.SectionId == card.SectionId).ToList();
        var pos = sectionCards.FindIndex(c => c.Id == card.Id);

        var editItem = new MenuItem { Header = "Szerkesztés", Style = itemStyle };
        editItem.Click += (_, _) => OpenEditCardDialog(card);
        menu.Items.Add(editItem);

        var movePrevItem = new MenuItem
        {
            Header = "Mozgatás előre (←)",
            Style = itemStyle,
            IsEnabled = pos > 0,
        };
        movePrevItem.Click += (_, _) =>
        {
            if (_configService.MoveCardWithinSection(_config, card.Id, -1))
            {
                RenderSections();
            }
        };
        menu.Items.Add(movePrevItem);

        var moveNextItem = new MenuItem
        {
            Header = "Mozgatás hátra (→)",
            Style = itemStyle,
            IsEnabled = pos >= 0 && pos < sectionCards.Count - 1,
        };
        moveNextItem.Click += (_, _) =>
        {
            if (_configService.MoveCardWithinSection(_config, card.Id, 1))
            {
                RenderSections();
            }
        };
        menu.Items.Add(moveNextItem);

        menu.Items.Add(new Separator { Style = sepStyle });

        // Quick Icon Mode Options
        var currentMode = IconModes.Normalize(card.IconMode);
        void AddIconModeMenuItem(string title, string mode)
        {
            var prefix = currentMode == mode ? "✓ " : "   ";
            var item = new MenuItem { Header = prefix + title, Style = itemStyle };
            item.Click += (_, _) =>
            {
                _configService.UpdateCardIconMode(_config, card.Id, mode);
                RenderSections();
            };
            menu.Items.Add(item);
        }

        AddIconModeMenuItem("Ikon: Eredeti app", IconModes.AppOriginal);
        AddIconModeMenuItem("Ikon: Témázott app", IconModes.AppThemed);
        AddIconModeMenuItem("Ikon: Vektoros", IconModes.Vector);

        menu.Items.Add(new Separator { Style = sepStyle });

        if (card.Type == CardTypes.SplitApp)
        {
            var copyLeft = new MenuItem { Header = "Bal oldali útvonal másolása", Style = itemStyle };
            copyLeft.Click += (_, _) => CopyTextToClipboard(card.Left?.Path, "Bal útvonal");
            menu.Items.Add(copyLeft);

            var copyRight = new MenuItem { Header = "Jobb oldali útvonal másolása", Style = itemStyle };
            copyRight.Click += (_, _) => CopyTextToClipboard(card.Right?.Path, "Jobb útvonal");
            menu.Items.Add(copyRight);
        }
        else
        {
            var label = card.Type == CardTypes.Link
                ? "URL másolása vágólapra"
                : "Elérési út másolása vágólapra";
            var copyValue = card.Type == CardTypes.Link ? card.Url : card.Path;
            var copyItem = new MenuItem { Header = label, Style = itemStyle };
            copyItem.Click += (_, _) => CopyTextToClipboard(copyValue, card.Type == CardTypes.Link ? "URL" : "Elérési út");
            menu.Items.Add(copyItem);
        }

        menu.Items.Add(new Separator { Style = sepStyle });

        var deleteItem = new MenuItem
        {
            Header = "Törlés",
            Style = itemStyle,
            Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F38794")),
        };
        deleteItem.Click += (_, _) => ConfirmAndDeleteCard(card);
        menu.Items.Add(deleteItem);

        return menu;
    }

    // Internal Reorder & External File/Folder/URL Drag-and-Drop
    private static bool IsExternalDrop(IDataObject data)
    {
        if (data.GetDataPresent("BG3CardId"))
        {
            return false;
        }
        if (data.GetDataPresent(DataFormats.FileDrop))
        {
            return true;
        }
        if (data.GetDataPresent(DataFormats.UnicodeText))
        {
            var text = data.GetData(DataFormats.UnicodeText) as string;
            return ShellDropHelper.TryCreateCardFromDroppedText(text, null) is not null;
        }
        return false;
    }

    private void OnWindowDragOver(object sender, DragEventArgs e)
    {
        if (!IsExternalDrop(e.Data)) return;
        e.Effects = DragDropEffects.Copy;
        ExternalDropOverlay.Visibility = Visibility.Visible;
        e.Handled = true;
    }

    private void OnWindowDragLeave(object sender, DragEventArgs e)
    {
        var pt = e.GetPosition(this);
        if (pt.X <= 0 || pt.Y <= 0 || pt.X >= ActualWidth || pt.Y >= ActualHeight)
        {
            ExternalDropOverlay.Visibility = Visibility.Collapsed;
        }
    }

    private void OnWindowDrop(object sender, DragEventArgs e)
    {
        ExternalDropOverlay.Visibility = Visibility.Collapsed;
        if (!IsExternalDrop(e.Data)) return;

        HandleExternalDrop(e.Data, targetSectionId: null);
        e.Handled = true;
    }

    private void BindCardDragEvents(Border cardBorder, CardConfig card)
    {
        cardBorder.PreviewMouseLeftButtonDown += (_, ev) =>
        {
            if (IsInsideButton(ev.OriginalSource as DependencyObject))
            {
                _dragCandidateCardId = null;
                return;
            }
            _dragStartPoint = ev.GetPosition(null);
            _dragCandidateCardId = card.Id;
        };

        cardBorder.PreviewMouseMove += (_, ev) =>
        {
            if (_dragCandidateCardId != card.Id || ev.LeftButton != MouseButtonState.Pressed)
            {
                return;
            }

            var current = ev.GetPosition(null);
            if (Math.Abs(current.X - _dragStartPoint.X) > SystemParameters.MinimumHorizontalDragDistance ||
                Math.Abs(current.Y - _dragStartPoint.Y) > SystemParameters.MinimumVerticalDragDistance)
            {
                _dragCandidateCardId = null;
                var data = new DataObject("BG3CardId", card.Id);
                DragDrop.DoDragDrop(cardBorder, data, DragDropEffects.Move);
            }
        };

        cardBorder.DragOver += (_, ev) =>
        {
            if (ev.Data.GetDataPresent("BG3CardId"))
            {
                var draggedId = ev.Data.GetData("BG3CardId") as string;
                if (string.IsNullOrEmpty(draggedId) || draggedId == card.Id) return;
                ev.Effects = DragDropEffects.Move;
                ev.Handled = true;
            }
            else if (IsExternalDrop(ev.Data))
            {
                ev.Effects = DragDropEffects.Copy;
                ExternalDropOverlay.Visibility = Visibility.Visible;
                ev.Handled = true;
            }
        };

        cardBorder.Drop += (_, ev) =>
        {
            ExternalDropOverlay.Visibility = Visibility.Collapsed;
            if (ev.Data.GetDataPresent("BG3CardId"))
            {
                var draggedId = ev.Data.GetData("BG3CardId") as string;
                if (string.IsNullOrEmpty(draggedId) || draggedId == card.Id) return;

                var pos = ev.GetPosition(cardBorder);
                var insertAfter = pos.X > cardBorder.ActualWidth / 2.0;
                _configService.MoveCardRelativeToTarget(_config, draggedId, card.Id, card.SectionId, insertAfter);
                RenderSections();
                ev.Handled = true;
            }
            else if (IsExternalDrop(ev.Data))
            {
                HandleExternalDrop(ev.Data, card.SectionId);
                ev.Handled = true;
            }
        };
    }

    private void BindSectionDropEvents(WrapPanel wrap, Border dropFrame, string sectionId)
    {
        wrap.DragOver += (_, ev) =>
        {
            if (ev.Data.GetDataPresent("BG3CardId"))
            {
                ev.Effects = DragDropEffects.Move;
                dropFrame.BorderBrush = (Brush)FindResource("GoldAccentBrush");
                ev.Handled = true;
            }
            else if (IsExternalDrop(ev.Data))
            {
                ev.Effects = DragDropEffects.Copy;
                dropFrame.BorderBrush = (Brush)FindResource("GoldAccentBrush");
                dropFrame.Background = (Brush)FindResource("GoldSoftBrush");
                ExternalDropOverlay.Visibility = Visibility.Visible;
                ev.Handled = true;
            }
        };

        wrap.DragLeave += (_, _) =>
        {
            dropFrame.BorderBrush = Brushes.Transparent;
            dropFrame.Background = Brushes.Transparent;
        };

        wrap.Drop += (_, ev) =>
        {
            dropFrame.BorderBrush = Brushes.Transparent;
            dropFrame.Background = Brushes.Transparent;
            ExternalDropOverlay.Visibility = Visibility.Collapsed;

            if (ev.Data.GetDataPresent("BG3CardId"))
            {
                var draggedId = ev.Data.GetData("BG3CardId") as string;
                if (string.IsNullOrEmpty(draggedId)) return;

                _configService.MoveCardToSectionEnd(_config, draggedId, sectionId);
                RenderSections();
                ev.Handled = true;
            }
            else if (IsExternalDrop(ev.Data))
            {
                HandleExternalDrop(ev.Data, sectionId);
                ev.Handled = true;
            }
        };
    }

    private void HandleExternalDrop(IDataObject data, string? targetSectionId)
    {
        var defaultAppIconMode = GlobalIconStyles.Normalize(_config.Settings.AppIconStyle) == GlobalIconStyles.Themed
            ? IconModes.AppThemed
            : IconModes.AppOriginal;

        var candidates = new List<CardConfig>();

        if (data.GetDataPresent(DataFormats.FileDrop) && data.GetData(DataFormats.FileDrop) is string[] files)
        {
            foreach (var rawPath in files)
            {
                var created = ShellDropHelper.CreateCardFromDroppedPath(rawPath, targetSectionId, defaultAppIconMode);
                if (created is not null)
                {
                    candidates.Add(created);
                }
            }
        }
        else if (data.GetDataPresent(DataFormats.UnicodeText))
        {
            var text = data.GetData(DataFormats.UnicodeText) as string;
            var linkCard = ShellDropHelper.TryCreateCardFromDroppedText(text, targetSectionId);
            if (linkCard is not null)
            {
                candidates.Add(linkCard);
            }
        }

        if (candidates.Count == 0)
        {
            ShowToast("A behúzott elem nem adható hozzá gombként.", ToastKind.Warning);
            return;
        }

        var fallbackSectionId = _config.Sections.FirstOrDefault()?.Id ?? "custom";
        var added = new List<CardConfig>();

        foreach (var candidate in candidates)
        {
            if (!_config.Sections.Any(s => s.Id == candidate.SectionId))
            {
                candidate.SectionId = fallbackSectionId;
            }
            added.Add(_configService.AddCard(_config, candidate));
        }

        UpdateTopbarCounts();
        RenderSections();

        if (added.Count == 1)
        {
            ShowToast($"Hozzáadva: {added[0].Title}", ToastKind.Success, 3000);
        }
        else
        {
            ShowToast($"{added.Count} új gomb hozzáadva a dashboardhoz.", ToastKind.Success, 3200);
        }
    }

    private static bool IsInsideButton(DependencyObject? source)
    {
        while (source is not null)
        {
            if (source is Button) return true;
            source = VisualTreeHelper.GetParent(source);
        }
        return false;
    }

    private static string ShortenPath(string rawPath)
    {
        if (string.IsNullOrWhiteSpace(rawPath)) return string.Empty;
        var normalized = rawPath.Replace('/', '\\');
        var parts = normalized.Split('\\', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length >= 2)
        {
            return $@"...\{parts[^2]}\{parts[^1]}";
        }
        return parts.Length == 1 ? parts[0] : normalized;
    }

    // Launch Actions
    private void LaunchCardWithToast(CardConfig card, string? side)
    {
        try
        {
            var result = _launcherService.LaunchCard(card, side);
            ShowToast(result.Message, ToastKind.Success, 3200);
        }
        catch (LaunchException ex)
        {
            ShowToast(ex.Message, ToastKind.Error, 6000);
        }
    }

    private void OnLaunchAllClick(object sender, RoutedEventArgs e)
    {
        var summary = _launcherService.LaunchAll(_config);
        if (summary.Launched.Count == 0 && summary.Failed.Count == 0)
        {
            ShowToast("Nincs kijelölt alap eszköz az indításhoz.", ToastKind.Info);
            return;
        }

        if (summary.Failed.Count == 0)
        {
            var names = string.Join(", ", summary.Launched.Select(x => x.Title));
            ShowToast($"{summary.Launched.Count} eszköz elindítva: {names}", ToastKind.Success, 4200);
        }
        else
        {
            if (summary.Launched.Count > 0)
            {
                ShowToast($"{summary.Launched.Count} eszköz elindítva.", ToastKind.Success, 3500);
            }
            var failDetails = string.Join(" | ", summary.Failed.Select(f => $"{f.Title}: {f.Message}"));
            ShowToast($"Hibás útvonalak ({summary.Failed.Count}): {failDetails}", ToastKind.Error, 6500);
        }
    }

    // Mode Toggles
    private void OnToggleCompactModeClick(object sender, RoutedEventArgs e)
    {
        _configService.UpdateCompactMode(_config, !_config.Settings.CompactMode);
        ApplyCompactModeState();
        RenderSections();
    }

    private void OnCycleIconStyleClick(object sender, RoutedEventArgs e)
    {
        var nextStyle = GlobalIconStyles.Normalize(_config.Settings.AppIconStyle) switch
        {
            GlobalIconStyles.PerCard => GlobalIconStyles.Original,
            GlobalIconStyles.Original => GlobalIconStyles.Themed,
            _ => GlobalIconStyles.PerCard,
        };
        _configService.UpdateAppIconStyle(_config, nextStyle);
        ApplyIconStyleButtonState();
        RenderSections();
    }

    // Card CRUD Dialogs
    private void OnNewCardClick(object sender, RoutedEventArgs e) => OpenAddCardDialog(null);

    private void OpenAddCardDialog(string? defaultSectionId)
    {
        var dlg = new CardEditorDialog(_config.Sections, null, defaultSectionId) { Owner = this };
        if (dlg.ShowDialog() == true && dlg.ResultCard is not null)
        {
            var created = _configService.AddCard(_config, dlg.ResultCard);
            UpdateTopbarCounts();
            RenderSections();
            ShowToast($"Új gomb létrehozva: {created.Title}", ToastKind.Success, 2800);
        }
    }

    private void OpenEditCardDialog(CardConfig card)
    {
        var dlg = new CardEditorDialog(_config.Sections, card) { Owner = this };
        if (dlg.ShowDialog() == true && dlg.ResultCard is not null)
        {
            _configService.UpdateCard(_config, card.Id, dlg.ResultCard);
            UpdateTopbarCounts();
            RenderSections();
            ShowToast("Gomb frissítve.", ToastKind.Success, 2800);
        }
    }

    private void ConfirmAndDeleteCard(CardConfig card)
    {
        var answer = MessageBox.Show(
            this,
            $"Biztosan törölni szeretnéd a(z) „{card.Title}” gombot?",
            "Gomb törlése",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (answer != MessageBoxResult.Yes) return;

        _configService.DeleteCard(_config, card.Id);
        UpdateTopbarCounts();
        RenderSections();
        ShowToast("Gomb törölve.", ToastKind.Info, 2600);
    }

    private void CopyTextToClipboard(string? value, string label)
    {
        if (string.IsNullOrEmpty(value)) return;
        try
        {
            Clipboard.SetText(value);
            ShowToast($"{label} a vágólapra másolva.", ToastKind.Success, 2600);
        }
        catch (Exception ex)
        {
            ShowToast($"Nem sikerült a vágólapra másolni: {ex.Message}", ToastKind.Error);
        }
    }

    // Section & Drawer Toggles
    private void ToggleSectionCollapsed(string sectionId)
    {
        var sec = _config.Sections.FirstOrDefault(s => s.Id == sectionId);
        if (sec is null) return;
        _configService.SetSectionCollapsed(_config, sectionId, !sec.Collapsed);
        RenderSections();
    }

    private void OnToggleNotesClick(object sender, RoutedEventArgs e)
    {
        _configService.UpdateNotesPanelOpen(_config, !_config.Settings.NotesPanelOpen);
        ApplyNotesDrawerVisibility();
    }

    private void OnCloseNotesClick(object sender, RoutedEventArgs e)
    {
        _configService.UpdateNotesPanelOpen(_config, false);
        ApplyNotesDrawerVisibility();
    }

    // Search
    private void OnSearchTextChanged(object sender, TextChangedEventArgs e)
    {
        _searchQuery = SearchTextBox.Text;
        var hasText = !string.IsNullOrEmpty(_searchQuery);
        SearchPlaceholder.Visibility = hasText ? Visibility.Collapsed : Visibility.Visible;
        SearchClearButton.Visibility = hasText ? Visibility.Visible : Visibility.Collapsed;
        RenderSections();
    }

    private void OnSearchClearClick(object sender, RoutedEventArgs e)
    {
        SearchTextBox.Text = string.Empty;
        SearchTextBox.Focus();
    }

    // TODO List
    private void RenderTodos()
    {
        TodoListHost.Children.Clear();
        var doneCount = _config.Todos.Count(t => t.Done);
        TodoSummaryText.Text = $"{doneCount} / {_config.Todos.Count} kész";
        ClearCompletedButton.IsEnabled = doneCount > 0;
        UpdateTopbarCounts();

        if (_config.Todos.Count == 0)
        {
            TodoListHost.Children.Add(new TextBlock
            {
                Text = "Nincs teendő. Adj hozzá egy újat fent!",
                Foreground = (Brush)FindResource("TextMutedBrush"),
                FontSize = 12.5,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 10, 0, 10),
            });
            return;
        }

        foreach (var item in _config.Todos)
        {
            var rowBorder = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(10, 255, 255, 255)),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(8, 6, 6, 6),
                Margin = new Thickness(0, 0, 0, 5),
            };

            var rowGrid = new Grid();
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var cb = new CheckBox
            {
                Style = (Style)FindResource("DarkCheckBoxStyle"),
                IsChecked = item.Done,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 2, 2, 0),
                ToolTip = item.Done ? "Jelölés aktívnak" : "Jelölés késznek",
            };
            cb.Checked += (_, _) =>
            {
                _configService.UpdateTodo(_config, item.Id, done: true);
                RenderTodos();
            };
            cb.Unchecked += (_, _) =>
            {
                _configService.UpdateTodo(_config, item.Id, done: false);
                RenderTodos();
            };
            rowGrid.Children.Add(cb);

            if (_editingTodoId == item.Id)
            {
                var editBox = new TextBox
                {
                    Style = (Style)FindResource("DarkTextBoxStyle"),
                    Text = item.Text,
                    FontSize = 12.5,
                    Padding = new Thickness(6, 3, 6, 3),
                    Margin = new Thickness(0, 0, 6, 0),
                };
                Grid.SetColumn(editBox, 1);

                void CommitEdit()
                {
                    if (_editingTodoId != item.Id) return;
                    _editingTodoId = null;
                    var next = editBox.Text.Trim();
                    if (!string.IsNullOrEmpty(next) && next != item.Text)
                    {
                        _configService.UpdateTodo(_config, item.Id, text: next);
                    }
                    RenderTodos();
                }

                editBox.KeyDown += (_, ev) =>
                {
                    if (ev.Key == Key.Enter)
                    {
                        ev.Handled = true;
                        CommitEdit();
                    }
                    else if (ev.Key == Key.Escape)
                    {
                        ev.Handled = true;
                        _editingTodoId = null;
                        RenderTodos();
                    }
                };
                editBox.LostFocus += (_, _) => CommitEdit();
                rowGrid.Children.Add(editBox);
                Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
                {
                    editBox.Focus();
                    editBox.SelectAll();
                }));
            }
            else
            {
                var textBlock = new TextBlock
                {
                    Text = item.Text,
                    FontSize = 12.8,
                    TextWrapping = TextWrapping.Wrap,
                    VerticalAlignment = VerticalAlignment.Center,
                    Foreground = item.Done
                        ? (Brush)FindResource("TextMutedBrush")
                        : (Brush)FindResource("TextPrimaryBrush"),
                    TextDecorations = item.Done ? TextDecorations.Strikethrough : null,
                    Margin = new Thickness(0, 0, 6, 0),
                    ToolTip = "Dupla kattintás a szerkesztéshez",
                };
                Grid.SetColumn(textBlock, 1);
                textBlock.MouseLeftButtonDown += (_, ev) =>
                {
                    if (ev.ClickCount == 2)
                    {
                        _editingTodoId = item.Id;
                        RenderTodos();
                    }
                };
                rowGrid.Children.Add(textBlock);
            }

            var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
            Grid.SetColumn(actions, 2);

            var editBtn = new Button
            {
                Style = (Style)FindResource("IconSquareButtonStyle"),
                Width = 24,
                Height = 24,
                ToolTip = "Szerkesztés",
                Content = new Path
                {
                    Data = Geometry.Parse("M12 20 H21 M16.5 3.5 A2.1 2.1 0 0 1 19.5 6.5 L7 19 L3 20 L4 16 Z"),
                    Width = 12,
                    Height = 12,
                    Stretch = Stretch.Uniform,
                    Stroke = (Brush)FindResource("TextMutedBrush"),
                    StrokeThickness = 1.8,
                },
            };
            editBtn.Click += (_, _) =>
            {
                _editingTodoId = item.Id;
                RenderTodos();
            };

            var delBtn = new Button
            {
                Style = (Style)FindResource("IconSquareButtonStyle"),
                Width = 24,
                Height = 24,
                ToolTip = "Törlés",
                Content = new Path
                {
                    Data = Geometry.Parse("M3 6 H21 M19 6 V20 A2 2 0 0 1 17 22 H7 A2 2 0 0 1 5 20 V6 M8 6 V4 A2 2 0 0 1 10 2 H14 A2 2 0 0 1 16 4 V6"),
                    Width = 12,
                    Height = 12,
                    Stretch = Stretch.Uniform,
                    Stroke = (Brush)FindResource("TextMutedBrush"),
                    StrokeThickness = 1.8,
                },
            };
            delBtn.Click += (_, _) =>
            {
                _configService.DeleteTodo(_config, item.Id);
                RenderTodos();
            };

            actions.Children.Add(editBtn);
            actions.Children.Add(delBtn);
            rowGrid.Children.Add(actions);

            rowBorder.Child = rowGrid;
            TodoListHost.Children.Add(rowBorder);
        }
    }

    private void OnTodoNewTextChanged(object sender, TextChangedEventArgs e)
    {
        TodoNewPlaceholder.Visibility = string.IsNullOrEmpty(TodoNewTextBox.Text)
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void OnTodoNewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            AddTodoFromInput();
        }
    }

    private void OnAddTodoClick(object sender, RoutedEventArgs e) => AddTodoFromInput();

    private void AddTodoFromInput()
    {
        var text = TodoNewTextBox.Text.Trim();
        if (string.IsNullOrEmpty(text)) return;

        _configService.AddTodo(_config, text);
        TodoNewTextBox.Text = string.Empty;
        RenderTodos();
    }

    private void OnClearCompletedClick(object sender, RoutedEventArgs e)
    {
        var removed = _configService.ClearCompletedTodos(_config);
        RenderTodos();
        if (removed > 0)
        {
            ShowToast($"{removed} kész teendő törölve.", ToastKind.Info, 2400);
        }
    }

    // Notes Auto-Save
    private void OnNotesTextChanged(object sender, TextChangedEventArgs e)
    {
        if (_suppressNotesEvent) return;
        _notesDirty = true;
        SetNotesStatus("Nem mentett", "GoldBrightBrush", "GoldSoftBrush");
        _notesSaveTimer.Stop();
        _notesSaveTimer.Start();
    }

    private void OnNotesLostFocus(object sender, RoutedEventArgs e) => FlushNotesSave();

    private void FlushNotesSave()
    {
        _notesSaveTimer.Stop();
        if (!_notesDirty) return;

        try
        {
            SetNotesStatus("Mentés...", "GoldBrightBrush", "GoldSoftBrush");
            _configService.UpdateNotes(_config, NotesTextBox.Text);
            _notesDirty = false;
            SetNotesStatus("Mentve ✓", "SuccessBrush", "SuccessSoftBrush");
        }
        catch (Exception ex)
        {
            SetNotesStatus("Mentési hiba", "DangerBrush", "DangerSoftBrush");
            ShowToast($"Jegyzet mentése sikertelen: {ex.Message}", ToastKind.Error);
        }
    }

    private void SetNotesStatus(string text, string fgKey, string bgKey)
    {
        NotesStatusText.Text = text;
        NotesStatusText.Foreground = (Brush)FindResource(fgKey);
        NotesStatusBadge.Background = (Brush)FindResource(bgKey);
    }

    // Keyboard Shortcuts
    private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.K)
        {
            e.Handled = true;
            SearchTextBox.Focus();
            SearchTextBox.SelectAll();
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.M)
        {
            e.Handled = true;
            OnToggleCompactModeClick(this, new RoutedEventArgs());
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.S)
        {
            if (_notesDirty)
            {
                e.Handled = true;
                FlushNotesSave();
            }
        }
        else if (e.Key == Key.Escape && SearchTextBox.IsKeyboardFocusWithin && !string.IsNullOrEmpty(SearchTextBox.Text))
        {
            e.Handled = true;
            SearchTextBox.Text = string.Empty;
        }
    }

    // Toast Stack
    private enum ToastKind { Success, Error, Warning, Info }

    private void ShowToast(string message, ToastKind kind, int durationMs = 4200)
    {
        var accentKey = kind switch
        {
            ToastKind.Success => "SuccessBrush",
            ToastKind.Error => "DangerBrush",
            ToastKind.Warning => "WarningBrush",
            _ => "InfoBrush",
        };
        var accentBrush = (Brush)FindResource(accentKey);

        var toast = new Border
        {
            Background = kind == ToastKind.Error
                ? new SolidColorBrush(Color.FromRgb(35, 22, 29))
                : new SolidColorBrush(Color.FromRgb(25, 31, 46)),
            BorderBrush = (Brush)FindResource("BorderStrongBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(11),
            Margin = new Thickness(0, 8, 0, 0),
            ClipToBounds = true,
            Effect = new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 18,
                ShadowDepth = 4,
                Opacity = 0.5,
            },
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        grid.Children.Add(new Border { Background = accentBrush });

        var textBlock = new TextBlock
        {
            Text = message,
            TextWrapping = TextWrapping.Wrap,
            FontSize = 13,
            Foreground = (Brush)FindResource("TextPrimaryBrush"),
            Margin = new Thickness(12, 10, 8, 10),
            VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetColumn(textBlock, 1);
        grid.Children.Add(textBlock);

        var closeBtn = new Button
        {
            Style = (Style)FindResource("IconSquareButtonStyle"),
            Width = 24,
            Height = 24,
            Margin = new Thickness(0, 6, 8, 6),
            VerticalAlignment = VerticalAlignment.Top,
            Content = new TextBlock { Text = "×", FontSize = 15, Margin = new Thickness(0, -2, 0, 0) },
        };
        Grid.SetColumn(closeBtn, 2);
        closeBtn.Click += (_, _) => ToastStack.Children.Remove(toast);
        grid.Children.Add(closeBtn);

        toast.Child = grid;
        ToastStack.Children.Add(toast);

        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(durationMs) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            ToastStack.Children.Remove(toast);
        };
        timer.Start();
    }
}
