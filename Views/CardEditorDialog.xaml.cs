using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using BG3ModdingDashboard.Models;
using BG3ModdingDashboard.Services;
using Microsoft.Win32;
using IOPath = System.IO.Path;

namespace BG3ModdingDashboard.Views;

public partial class CardEditorDialog : Window
{
    private static readonly string[] AccentPresets =
    {
        "#d4a853", "#e05263", "#9b72f2", "#4b90f5",
        "#2cb8b8", "#38b87c", "#e8873c", "#e56b9d",
    };

    private readonly CardConfig? _editingCard;
    private readonly Dictionary<string, Button> _iconButtons = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Button> _colorButtons = new(StringComparer.OrdinalIgnoreCase);

    private string _selectedType = CardTypes.Folder;
    private string _selectedIcon = "folder";
    private string _selectedIconMode = IconModes.Vector;
    private string _selectedColor = "#d4a853";
    private bool _suppressHexChange;

    public CardConfig? ResultCard { get; private set; }

    public CardEditorDialog(
        IReadOnlyList<SectionConfig> sections,
        CardConfig? editingCard = null,
        string? defaultSectionId = null)
    {
        InitializeComponent();
        NativeWindowHelper.EnableDarkTitleBar(this);

        _editingCard = editingCard;
        SectionComboBox.ItemsSource = sections;

        BuildIconPicker();
        BuildColorSwatches();

        if (editingCard is not null)
        {
            Title = "Gomb szerkesztése";
            DialogHeading.Text = "Gomb szerkesztése";
            TitleTextBox.Text = editingCard.Title;
            SubtitleTextBox.Text = editingCard.Subtitle;
            SectionComboBox.SelectedValue = editingCard.SectionId;
            PathTextBox.Text = editingCard.Path ?? string.Empty;
            ArgsTextBox.Text = InputValidator.FormatArguments(editingCard.Args);
            UrlTextBox.Text = editingCard.Url ?? string.Empty;
            LeftLabelTextBox.Text = editingCard.Left?.Label ?? string.Empty;
            LeftPathTextBox.Text = editingCard.Left?.Path ?? string.Empty;
            RightLabelTextBox.Text = editingCard.Right?.Label ?? string.Empty;
            RightPathTextBox.Text = editingCard.Right?.Path ?? string.Empty;
            CustomIconPathTextBox.Text = editingCard.CustomIconPath ?? string.Empty;
            IncludeLaunchAllCheckBox.IsChecked = editingCard.IncludeInLaunchAll;

            SelectIcon(editingCard.Icon);
            SelectColor(editingCard.AccentColor);
            SelectType(editingCard.Type, preserveUserIcon: true);
            SelectIconMode(editingCard.IconMode);
        }
        else
        {
            Title = "Új gomb hozzáadása";
            DialogHeading.Text = "Új gomb hozzáadása";
            SectionComboBox.SelectedValue =
                !string.IsNullOrEmpty(defaultSectionId) ? defaultSectionId : sections.FirstOrDefault()?.Id;
            LeftLabelTextBox.Text = "Vulkan / Main";
            RightLabelTextBox.Text = "DX11";
            SelectIcon("folder");
            SelectColor("#d4a853");
            SelectType(CardTypes.Folder, preserveUserIcon: true);
            SelectIconMode(IconModes.Vector);
        }

        Loaded += (_, _) =>
        {
            RefreshIconPreview();
            TitleTextBox.Focus();
        };
    }

    private void BuildIconPicker()
    {
        IconPickerPanel.Children.Clear();
        _iconButtons.Clear();

        foreach (var def in IconLibrary.All)
        {
            var path = new System.Windows.Shapes.Path
            {
                Data = IconLibrary.GetGeometry(def.Id),
                Width = 18,
                Height = 18,
                Stretch = Stretch.Uniform,
                Stroke = FindResource("TextSecondaryBrush") as Brush,
                StrokeThickness = 1.7,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
            };

            var btn = new Button
            {
                Width = 38,
                Height = 38,
                Margin = new Thickness(0, 0, 6, 6),
                ToolTip = def.Label,
                Tag = def.Id,
                Content = path,
                Cursor = System.Windows.Input.Cursors.Hand,
                Template = CreateOptionButtonTemplate(9),
            };
            btn.Click += (_, _) => SelectIcon(def.Id);
            _iconButtons[def.Id] = btn;
            IconPickerPanel.Children.Add(btn);
        }
    }

    private void BuildColorSwatches()
    {
        ColorSwatchesPanel.Children.Clear();
        _colorButtons.Clear();

        foreach (var hex in AccentPresets)
        {
            var color = (Color)ColorConverter.ConvertFromString(hex);
            var btn = new Button
            {
                Width = 22,
                Height = 22,
                Margin = new Thickness(0, 0, 5, 0),
                Background = new SolidColorBrush(color),
                ToolTip = hex,
                Tag = hex,
                Cursor = System.Windows.Input.Cursors.Hand,
                Template = CreateColorSwatchTemplate(),
            };
            btn.Click += (_, _) => SelectColor(hex);
            _colorButtons[hex] = btn;
            ColorSwatchesPanel.Children.Add(btn);
        }
    }

    private static ControlTemplate CreateOptionButtonTemplate(double radius)
    {
        var borderFactory = new FrameworkElementFactory(typeof(Border));
        borderFactory.Name = "Bd";
        borderFactory.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(BackgroundProperty));
        borderFactory.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(BorderBrushProperty));
        borderFactory.SetValue(Border.BorderThicknessProperty, new Thickness(1.2));
        borderFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
        borderFactory.SetValue(Border.PaddingProperty, new TemplateBindingExtension(PaddingProperty));

        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        presenter.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        borderFactory.AppendChild(presenter);

        return new ControlTemplate(typeof(Button)) { VisualTree = borderFactory };
    }

    private static ControlTemplate CreateColorSwatchTemplate()
    {
        var borderFactory = new FrameworkElementFactory(typeof(Border));
        borderFactory.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(BackgroundProperty));
        borderFactory.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(BorderBrushProperty));
        borderFactory.SetValue(Border.BorderThicknessProperty, new Thickness(2));
        borderFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(11));
        return new ControlTemplate(typeof(Button)) { VisualTree = borderFactory };
    }

    private void OnTypeButtonClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string type)
        {
            SelectType(type, preserveUserIcon: _editingCard is not null);
        }
    }

    private void SelectType(string type, bool preserveUserIcon)
    {
        _selectedType = type;

        var typeButtons = new[] { TypeBtnFolder, TypeBtnApp, TypeBtnLink, TypeBtnSplit };
        foreach (var btn in typeButtons)
        {
            btn.Template = CreateOptionButtonTemplate(10);
            var isSelected = (btn.Tag as string) == type;
            btn.Background = isSelected
                ? (Brush)FindResource("GoldSoftBrush")
                : (Brush)FindResource("BgInputBrush");
            btn.BorderBrush = isSelected
                ? (Brush)FindResource("GoldAccentBrush")
                : (Brush)FindResource("BorderSubtleBrush");
        }

        SinglePathPanel.Visibility = type is CardTypes.Folder or CardTypes.App
            ? Visibility.Visible
            : Visibility.Collapsed;
        AppArgsPanel.Visibility = type == CardTypes.App ? Visibility.Visible : Visibility.Collapsed;
        LinkUrlPanel.Visibility = type == CardTypes.Link ? Visibility.Visible : Visibility.Collapsed;
        SplitAppPanel.Visibility = type == CardTypes.SplitApp ? Visibility.Visible : Visibility.Collapsed;

        SinglePathLabel.Text = type == CardTypes.Folder
            ? "Mappa elérési útja *"
            : "Alkalmazás (.exe) elérési útja *";

        if (!preserveUserIcon)
        {
            var defaultIcon = type switch
            {
                CardTypes.Folder => "folder",
                CardTypes.App => "app",
                CardTypes.Link => "globe",
                CardTypes.SplitApp => "dragon",
                _ => "app",
            };
            SelectIcon(defaultIcon);
        }

        UpdateUrlHint();
        RefreshIconPreview();
    }

    private void OnIconModeButtonClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string mode)
        {
            SelectIconMode(mode);
        }
    }

    private void SelectIconMode(string mode)
    {
        _selectedIconMode = IconModes.Normalize(mode);
        var modeButtons = new[] { IconModeVectorBtn, IconModeOriginalBtn, IconModeThemedBtn };
        foreach (var btn in modeButtons)
        {
            btn.Template = CreateOptionButtonTemplate(9);
            var isSelected = (btn.Tag as string) == _selectedIconMode;
            btn.Background = isSelected
                ? (Brush)FindResource("GoldSoftBrush")
                : (Brush)FindResource("BgInputBrush");
            btn.BorderBrush = isSelected
                ? (Brush)FindResource("GoldAccentBrush")
                : (Brush)FindResource("BorderSubtleBrush");
        }

        VectorPickerHeading.Text = _selectedIconMode == IconModes.Vector
            ? "Ikon választása"
            : "Tartalék vektoros ikon (ha az app ikon nem található)";

        RefreshIconPreview();
    }

    private void OnIconSourceTextChanged(object sender, TextChangedEventArgs e)
    {
        RefreshIconPreview();
    }

    private void RefreshIconPreview()
    {
        if (IconPreviewBorder is null) return;

        Color accentColor;
        try
        {
            accentColor = (Color)ColorConverter.ConvertFromString(_selectedColor);
        }
        catch
        {
            accentColor = Color.FromRgb(0xD4, 0xA8, 0x53);
        }

        var accentBrush = new SolidColorBrush(accentColor);
        var accentSoftBrush = new SolidColorBrush(Color.FromArgb(38, accentColor.R, accentColor.G, accentColor.B));

        string? sourcePath = !string.IsNullOrWhiteSpace(CustomIconPathTextBox.Text)
            ? CustomIconPathTextBox.Text
            : _selectedType switch
            {
                CardTypes.App or CardTypes.Folder => PathTextBox.Text,
                CardTypes.SplitApp => !string.IsNullOrWhiteSpace(LeftPathTextBox.Text)
                    ? LeftPathTextBox.Text
                    : RightPathTextBox.Text,
                _ => null,
            };

        var bmp = AppIconService.ResolveIconForPreview(sourcePath, _selectedIconMode, _selectedColor);
        if (bmp is not null)
        {
            IconPreviewImage.Source = bmp;
            IconPreviewImage.Visibility = Visibility.Visible;
            IconPreviewVector.Visibility = Visibility.Collapsed;
            IconPreviewBorder.Background = _selectedIconMode == IconModes.AppThemed
                ? accentSoftBrush
                : new SolidColorBrush(Color.FromArgb(24, 255, 255, 255));
        }
        else
        {
            IconPreviewImage.Source = null;
            IconPreviewImage.Visibility = Visibility.Collapsed;
            IconPreviewVector.Data = IconLibrary.GetGeometry(_selectedIcon);
            IconPreviewVector.Stroke = accentBrush;
            IconPreviewVector.Visibility = Visibility.Visible;
            IconPreviewBorder.Background = accentSoftBrush;
        }
    }

    private void SelectIcon(string iconId)
    {
        _selectedIcon = string.IsNullOrWhiteSpace(iconId) ? "app" : iconId;

        foreach (var (id, btn) in _iconButtons)
        {
            var isSelected = string.Equals(id, _selectedIcon, StringComparison.OrdinalIgnoreCase);
            btn.Background = isSelected
                ? (Brush)FindResource("GoldSoftBrush")
                : (Brush)FindResource("BgInputBrush");
            btn.BorderBrush = isSelected
                ? (Brush)FindResource("GoldAccentBrush")
                : (Brush)FindResource("BorderSubtleBrush");

            if (btn.Content is System.Windows.Shapes.Path p)
            {
                p.Stroke = isSelected
                    ? (Brush)FindResource("GoldBrightBrush")
                    : (Brush)FindResource("TextSecondaryBrush");
            }
        }

        RefreshIconPreview();
    }

    private void SelectColor(string hex)
    {
        var normalized = hex.Trim().ToLowerInvariant();
        _selectedColor = normalized;

        _suppressHexChange = true;
        ColorHexTextBox.Text = normalized;
        _suppressHexChange = false;

        try
        {
            var color = (Color)ColorConverter.ConvertFromString(normalized);
            ColorPreviewSwatch.Background = new SolidColorBrush(color);
        }
        catch
        {
            // Keep existing swatch color until valid hex is entered.
        }

        foreach (var (preset, btn) in _colorButtons)
        {
            var isSelected = string.Equals(preset, normalized, StringComparison.OrdinalIgnoreCase);
            btn.BorderBrush = isSelected ? Brushes.White : Brushes.Transparent;
        }

        RefreshIconPreview();
    }

    private void OnColorHexChanged(object sender, TextChangedEventArgs e)
    {
        if (_suppressHexChange) return;
        var text = ColorHexTextBox.Text.Trim();
        if (text.Length == 7 && text.StartsWith('#'))
        {
            try
            {
                var color = (Color)ColorConverter.ConvertFromString(text);
                _selectedColor = text.ToLowerInvariant();
                ColorPreviewSwatch.Background = new SolidColorBrush(color);
                foreach (var (preset, btn) in _colorButtons)
                {
                    btn.BorderBrush = string.Equals(preset, _selectedColor, StringComparison.OrdinalIgnoreCase)
                        ? Brushes.White
                        : Brushes.Transparent;
                }
                RefreshIconPreview();
            }
            catch
            {
                // Ignore invalid intermediate hex text.
            }
        }
    }

    private void OnUrlTextChanged(object sender, TextChangedEventArgs e)
    {
        UpdateUrlHint();
    }

    private void UpdateUrlHint()
    {
        if (_selectedType != CardTypes.Link) return;

        var raw = UrlTextBox.Text.Trim();
        if (string.IsNullOrEmpty(raw))
        {
            UrlValidationHint.Text = "Példa: https://drive.google.com/drive/my-drive";
            UrlValidationHint.Foreground = (Brush)FindResource("TextMutedBrush");
            return;
        }

        if (InputValidator.TryValidateHttpUrl(raw, out _, out _))
        {
            UrlValidationHint.Text = "Érvényes webcím formátum ✓";
            UrlValidationHint.Foreground = (Brush)FindResource("SuccessBrush");
        }
        else
        {
            UrlValidationHint.Text = "Érvénytelen URL! A webcímnek http:// vagy https:// előtaggal kell kezdődnie.";
            UrlValidationHint.Foreground = (Brush)FindResource("DangerBrush");
        }
    }

    private void OnBrowseSingleClick(object sender, RoutedEventArgs e)
    {
        if (_selectedType == CardTypes.Folder)
        {
            BrowseFolderInto(PathTextBox);
        }
        else
        {
            BrowseExecutableInto(PathTextBox);
        }
    }

    private void OnBrowseLeftClick(object sender, RoutedEventArgs e) => BrowseExecutableInto(LeftPathTextBox);

    private void OnBrowseRightClick(object sender, RoutedEventArgs e) => BrowseExecutableInto(RightPathTextBox);

    private void OnBrowseCustomIconClick(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Válassz ikon fájlt (.exe, .ico, .png)",
            Filter = "Ikon források (*.exe;*.ico;*.png;*.jpg;*.bmp;*.dll)|*.exe;*.ico;*.png;*.jpg;*.bmp;*.dll|Minden fájl (*.*)|*.*",
            InitialDirectory = ResolveInitialDir(CustomIconPathTextBox.Text) ?? string.Empty,
        };
        if (dlg.ShowDialog(this) == true && !string.IsNullOrWhiteSpace(dlg.FileName))
        {
            CustomIconPathTextBox.Text = dlg.FileName;
            if (_selectedIconMode == IconModes.Vector)
            {
                SelectIconMode(IconModes.AppOriginal);
            }
        }
    }

    private void OnClearCustomIconClick(object sender, RoutedEventArgs e)
    {
        CustomIconPathTextBox.Text = string.Empty;
        RefreshIconPreview();
    }

    private static string? ResolveInitialDir(string? currentPath)
    {
        var expanded = LauncherService.ResolveLocalPath(currentPath);
        if (string.IsNullOrEmpty(expanded)) return null;
        if (Directory.Exists(expanded)) return expanded;
        var parent = IOPath.GetDirectoryName(expanded);
        return !string.IsNullOrEmpty(parent) && Directory.Exists(parent) ? parent : null;
    }

    private void BrowseFolderInto(TextBox target)
    {
        var dlg = new OpenFolderDialog
        {
            Title = "Válassz mappát",
            InitialDirectory = ResolveInitialDir(target.Text) ?? string.Empty,
        };
        if (dlg.ShowDialog(this) == true && !string.IsNullOrWhiteSpace(dlg.FolderName))
        {
            target.Text = dlg.FolderName;
        }
    }

    private void BrowseExecutableInto(TextBox target)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Válassz alkalmazást (.exe)",
            Filter = "Alkalmazások (*.exe;*.bat;*.cmd;*.lnk)|*.exe;*.bat;*.cmd;*.lnk|Minden fájl (*.*)|*.*",
            InitialDirectory = ResolveInitialDir(target.Text) ?? string.Empty,
        };
        if (dlg.ShowDialog(this) == true && !string.IsNullOrWhiteSpace(dlg.FileName))
        {
            target.Text = dlg.FileName;
        }
    }

    private void OnSaveClick(object sender, RoutedEventArgs e)
    {
        ErrorBanner.Visibility = Visibility.Collapsed;

        var sectionId = SectionComboBox.SelectedValue as string ?? string.Empty;
        var colorInput = ColorHexTextBox.Text.Trim();
        var accent = string.IsNullOrEmpty(colorInput) ? _selectedColor : colorInput;

        var candidate = new CardConfig
        {
            Id = _editingCard?.Id ?? string.Empty,
            SectionId = sectionId,
            Type = _selectedType,
            Title = TitleTextBox.Text,
            Subtitle = SubtitleTextBox.Text,
            Icon = _selectedIcon,
            IconMode = _selectedIconMode,
            CustomIconPath = CustomIconPathTextBox.Text,
            AccentColor = accent,
            IncludeInLaunchAll = IncludeLaunchAllCheckBox.IsChecked == true,
        };

        if (_selectedType == CardTypes.Folder)
        {
            candidate.Path = PathTextBox.Text;
        }
        else if (_selectedType == CardTypes.App)
        {
            candidate.Path = PathTextBox.Text;
            candidate.Args = InputValidator.ParseArguments(ArgsTextBox.Text);
        }
        else if (_selectedType == CardTypes.Link)
        {
            candidate.Url = UrlTextBox.Text;
        }
        else if (_selectedType == CardTypes.SplitApp)
        {
            candidate.Left = new SplitSideConfig
            {
                Label = LeftLabelTextBox.Text,
                Path = LeftPathTextBox.Text,
                Args = _editingCard?.Left?.Args?.ToList() ?? new List<string>(),
            };
            candidate.Right = new SplitSideConfig
            {
                Label = RightLabelTextBox.Text,
                Path = RightPathTextBox.Text,
                Args = _editingCard?.Right?.Args?.ToList() ?? new List<string>(),
            };
        }

        try
        {
            InputValidator.ValidateAndNormalizeCard(candidate);
        }
        catch (ArgumentException ex)
        {
            ErrorTextBlock.Text = ex.Message;
            ErrorBanner.Visibility = Visibility.Visible;
            return;
        }

        ResultCard = candidate;
        DialogResult = true;
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}
