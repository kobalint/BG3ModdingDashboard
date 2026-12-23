using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using BG3ModdingDashboard.Models;
using BG3ModdingDashboard.Services;

namespace BG3ModdingDashboard.Views;

public partial class SettingsDialog : Window
{
    private readonly AppSettings _settings;
    private readonly string _configPath;
    private readonly Action _onSettingsChanged;
    private readonly Action? _onCheckUpdateRequested;
    private bool _initializing = true;

    public SettingsDialog(
        AppSettings settings,
        string configPath,
        Action onSettingsChanged,
        Action? onCheckUpdateRequested = null)
    {
        InitializeComponent();
        NativeWindowHelper.EnableDarkTitleBar(this);

        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _configPath = configPath;
        _onSettingsChanged = onSettingsChanged ?? throw new ArgumentNullException(nameof(onSettingsChanged));
        _onCheckUpdateRequested = onCheckUpdateRequested;

        VersionLabelText.Text = UpdateService.GetCurrentVersionText();
        LoadFromSettings();
        _initializing = false;
    }

    private void LoadFromSettings()
    {
        GlassThemeCheckBox.IsChecked = _settings.GlassTheme;
        var pct = Math.Clamp((int)Math.Round(_settings.GlassOpacity * 100), 25, 95);
        OpacitySlider.Value = pct;
        OpacityPercentText.Text = $"{pct}%";

        AlwaysOnTopCheckBox.IsChecked = _settings.AlwaysOnTop;
        LinkSnippetTopmostCheckBox.IsChecked = _settings.LinkSnippetWindowTopmost;
        CompactModeCheckBox.IsChecked = _settings.CompactMode;
        DockModeCheckBox.IsChecked = _settings.DockMode;
        AutoUpdateCheckBox.IsChecked = _settings.AutoUpdateOnStartup;

        HighlightIconStyleButtons();
        HighlightDockEdgeButtons();
    }

    private static ControlTemplate CreateOptionTemplate(double radius)
    {
        var borderFactory = new FrameworkElementFactory(typeof(Border));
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

    private void HighlightIconStyleButtons()
    {
        var current = GlobalIconStyles.Normalize(_settings.AppIconStyle);
        foreach (var btn in new[] { IconStylePerCardBtn, IconStyleOriginalBtn, IconStyleThemedBtn })
        {
            btn.Template = CreateOptionTemplate(8);
            var active = (btn.Tag as string) == current;
            btn.Background = active ? (Brush)FindResource("GoldSoftBrush") : (Brush)FindResource("BgInputBrush");
            btn.BorderBrush = active ? (Brush)FindResource("GoldAccentBrush") : (Brush)FindResource("BorderSubtleBrush");
            btn.Foreground = active ? (Brush)FindResource("GoldBrightBrush") : (Brush)FindResource("TextPrimaryBrush");
        }
    }

    private void HighlightDockEdgeButtons()
    {
        var current = DockEdges.Normalize(_settings.DockEdge);
        foreach (var btn in new[] { EdgeNoneBtn, EdgeTopBtn, EdgeBottomBtn, EdgeLeftBtn, EdgeRightBtn })
        {
            btn.Template = CreateOptionTemplate(8);
            var active = (btn.Tag as string) == current;
            btn.Background = active ? (Brush)FindResource("GoldSoftBrush") : (Brush)FindResource("BgInputBrush");
            btn.BorderBrush = active ? (Brush)FindResource("GoldAccentBrush") : (Brush)FindResource("BorderSubtleBrush");
            btn.Foreground = active ? (Brush)FindResource("GoldBrightBrush") : (Brush)FindResource("TextPrimaryBrush");
        }
    }

    private void OnGlassToggleChanged(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        _settings.GlassTheme = GlassThemeCheckBox.IsChecked == true;
        _onSettingsChanged();
    }

    private void OnOpacitySliderValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        var pct = Math.Clamp((int)Math.Round(e.NewValue), 25, 95);
        if (OpacityPercentText is not null)
        {
            OpacityPercentText.Text = $"{pct}%";
        }
        if (_initializing) return;

        _settings.GlassOpacity = pct / 100.0;
        if (!_settings.GlassTheme)
        {
            _initializing = true;
            _settings.GlassTheme = true;
            GlassThemeCheckBox.IsChecked = true;
            _initializing = false;
        }
        _onSettingsChanged();
    }

    private void OnOpacityPresetClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && int.TryParse(btn.Tag as string, out var pct))
        {
            OpacitySlider.Value = Math.Clamp(pct, 25, 95);
        }
    }

    private void OnSimpleOptionChanged(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        _settings.AlwaysOnTop = AlwaysOnTopCheckBox.IsChecked == true;
        _settings.LinkSnippetWindowTopmost = LinkSnippetTopmostCheckBox.IsChecked == true;
        if (_settings.LinkSnippetWindowTopmost)
        {
            _settings.SnippetWindowTopmost = _settings.AlwaysOnTop;
        }
        _settings.CompactMode = CompactModeCheckBox.IsChecked == true;
        _settings.DockMode = DockModeCheckBox.IsChecked == true;
        _settings.AutoUpdateOnStartup = AutoUpdateCheckBox.IsChecked == true;
        _onSettingsChanged();
    }

    private void OnIconStyleClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string style)
        {
            _settings.AppIconStyle = GlobalIconStyles.Normalize(style);
            HighlightIconStyleButtons();
            _onSettingsChanged();
        }
    }

    private void OnDockEdgeClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string edge)
        {
            _settings.DockEdge = DockEdges.Normalize(edge);
            if (!_settings.DockMode)
            {
                _initializing = true;
                _settings.DockMode = true;
                DockModeCheckBox.IsChecked = true;
                _initializing = false;
            }
            HighlightDockEdgeButtons();
            _onSettingsChanged();
        }
    }

    private void OnCheckUpdateNowClick(object sender, RoutedEventArgs e)
    {
        _onCheckUpdateRequested?.Invoke();
    }

    private void OnOpenConfigFolderClick(object sender, RoutedEventArgs e)
    {
        var dir = Path.GetDirectoryName(_configPath);
        if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
        {
            Process.Start(new ProcessStartInfo { FileName = dir, UseShellExecute = true });
        }
    }

    private void OnCloseClick(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
    }
}
