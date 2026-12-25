using HtmlNdiEngine.Engine;
using HtmlNdiEngine.Models;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;

namespace HtmlNdiEngine;

public partial class MainWindow : Window
{
    private static readonly double[] FrameRates = [23.976, 24, 25, 29.97, 30, 50, 59.94, 60];

    private static readonly (string Label, int W, int H)[] Resolutions =
    [
        ("3840 × 2160 (UHD)", 3840, 2160),
        ("1920 × 1080 (FHD)", 1920, 1080),
        ("1280 × 720 (HD)", 1280, 720),
        ("720 × 576 (PAL)", 720, 576),
        ("720 × 480 (NTSC)", 720, 480),
        ("Custom", 0, 0),
    ];

    private readonly ObservableCollection<ConverterInstance> _converters = [];
    private bool _loading;

    public MainWindow()
    {
        InitializeComponent();

        foreach (var fps in FrameRates)
        {
            FrameRateCombo.Items.Add(fps.ToString("0.###", CultureInfo.InvariantCulture));
        }

        foreach (var (label, _, _) in Resolutions)
        {
            ResolutionCombo.Items.Add(label);
        }

        foreach (var config in ConfigStore.Load())
        {
            _converters.Add(new ConverterInstance(config));
        }

        ConverterList.ItemsSource = _converters;

        if (_converters.Count == 0)
        {
            AddConverter();
        }

        ConverterList.SelectedIndex = 0;

        foreach (var c in _converters.Where(c => c.Config.AutoStart))
        {
            c.Start();
        }
    }

    private ConverterInstance? Selected => ConverterList.SelectedItem as ConverterInstance;

    private void AddConverter()
    {
        var config = new ConverterConfig { Name = $"HTML5-{_converters.Count + 1}" };
        var instance = new ConverterInstance(config);
        _converters.Add(instance);
        ConverterList.SelectedItem = instance;
    }

    private void AddConverter_Click(object sender, RoutedEventArgs e) => AddConverter();

    private void RemoveConverter_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is null)
        {
            return;
        }

        Selected.Stop();
        _converters.Remove(Selected);
        Save();
    }

    private void ConverterList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        LoadSelection();
    }

    private void LoadSelection()
    {
        var sel = Selected;
        DetailsPanel.IsEnabled = sel is not null;
        _loading = true;

        try
        {
            if (sel is null)
            {
                return;
            }

            var c = sel.Config;
            NameBox.Text = c.Name;
            UrlBox.Text = c.Url;
            CmdUrlBox.Text = c.Url;
            WidthBox.Text = c.Width.ToString();
            HeightBox.Text = c.Height.ToString();
            PortBox.Text = c.Port.ToString();
            AutoStartCheck.IsChecked = c.AutoStart;

            var fpsLabel = c.FrameRate.ToString("0.###", CultureInfo.InvariantCulture);
            FrameRateCombo.SelectedItem = FrameRateCombo.Items.Contains(fpsLabel) ? fpsLabel : "60";

            var preset = Resolutions.FirstOrDefault(r => r.W == c.Width && r.H == c.Height);
            ResolutionCombo.SelectedItem = preset.Label ?? "Custom";

            sel.PropertyChanged -= Instance_PropertyChanged;
            sel.PropertyChanged += Instance_PropertyChanged;
            UpdateRuntimeUi(sel);
        }
        finally
        {
            _loading = false;
        }
    }

    private void Instance_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is ConverterInstance inst && inst == Selected)
        {
            Dispatcher.BeginInvoke(() => UpdateRuntimeUi(inst));
        }
    }

    private void UpdateRuntimeUi(ConverterInstance inst)
    {
        StartStopButton.Content = inst.IsRunning ? "Stop" : "Start";
        StatusText.Text = inst.Status;
        CommandsGroup.IsEnabled = inst.IsRunning;
        ApiText.Text = inst.IsRunning
            ? $"HTTP API: http://localhost:{inst.AssignedPort}/  " +
              $"(/seturl, /scroll/{{n}}, /click/{{x}}/{{y}}, /type/{{text}}, /refresh, /status)"
            : "Start the converter to enable its HTTP control API and commands.";
    }

    private void Apply_Click(object sender, RoutedEventArgs e) => ApplyOptions();

    private void ApplyOptions()
    {
        var sel = Selected;
        if (sel is null || _loading)
        {
            return;
        }

        var restart = sel.IsRunning;

        if (restart)
        {
            MessageBox.Show("The converter is running. Stop it before changing options.",
                "HTML-NDI Engine", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        sel.Config.Name = string.IsNullOrWhiteSpace(NameBox.Text) ? "HTML5" : NameBox.Text.Trim();
        sel.Config.Url = UrlBox.Text.Trim();
        if (double.TryParse(FrameRateCombo.SelectedItem?.ToString(),
                NumberStyles.Float, CultureInfo.InvariantCulture, out var fps))
        {
            sel.Config.FrameRate = fps;
        }

        if (int.TryParse(WidthBox.Text, out var w) && w > 0)
        {
            sel.Config.Width = w;
        }

        if (int.TryParse(HeightBox.Text, out var h) && h > 0)
        {
            sel.Config.Height = h;
        }

        if (int.TryParse(PortBox.Text, out var p) && p is >= 0 and <= 65535)
        {
            sel.Config.Port = p;
        }

        sel.Config.AutoStart = AutoStartCheck.IsChecked == true;
        Save();
        ConverterList.Items.Refresh();
    }

    private void Save() => ConfigStore.Save(_converters.Select(c => c.Config));

    private void Option_Changed(object sender, SelectionChangedEventArgs e)
    {
        // No-op hook; options are applied via the Apply button.
    }

    private void ResolutionCombo_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || ResolutionCombo.SelectedIndex < 0)
        {
            return;
        }

        var r = Resolutions[ResolutionCombo.SelectedIndex];
        if (r.W > 0)
        {
            WidthBox.Text = r.W.ToString();
            HeightBox.Text = r.H.ToString();
        }
    }

    private void StartStop_Click(object sender, RoutedEventArgs e)
    {
        var sel = Selected;
        if (sel is null)
        {
            return;
        }

        ApplyOptions();
        if (sel.IsRunning)
        {
            sel.Stop();
        }
        else
        {
            ApplyOptions();
            sel.Start();
        }

        UpdateRuntimeUi(sel);
    }

    private void CmdSetUrl_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(CmdUrlBox.Text))
        {
            Selected?.SetUrl(CmdUrlBox.Text.Trim());
        }
    }

    private void CmdScroll_Click(object sender, RoutedEventArgs e)
    {
        if (int.TryParse(ScrollBox.Text, out var inc))
        {
            Selected?.ScrollBy(inc);
        }
    }

    private void CmdRefresh_Click(object sender, RoutedEventArgs e) => Selected?.Refresh();

    private void CmdClick_Click(object sender, RoutedEventArgs e)
    {
        if (int.TryParse(ClickXBox.Text, out var x) && int.TryParse(ClickYBox.Text, out var y))
        {
            Selected?.Click(x, y);
        }
    }

    private void CmdType_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(TypeBox.Text))
        {
            Selected?.SendKeystrokes(TypeBox.Text);
        }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        Save();
        foreach (var c in _converters)
        {
            c.Stop();
        }

        base.OnClosing(e);
    }
}
