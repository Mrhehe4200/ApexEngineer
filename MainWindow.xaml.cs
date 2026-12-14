using System.Diagnostics;
using System.ComponentModel;
using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Win32;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Path = System.IO.Path;

namespace ApexEngineer;

public partial class MainWindow : Window
{
    private const string CurrentVersion = "0.3.1";
    private const string GitHubManifestUrl = "https://api.github.com/repos/Mrhehe4200/ApexEngineer/contents/latest.json";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(25) };
    private static readonly Dictionary<string, string[]> Themes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Midnight"] = ["#090E14", "#111923", "#0D151E", "#E8EEF5", "#C5D0DA", "#8998A8", "#233140", "#54D6A5", "#06110D", "#102019", "#0B131D", "#2A3948", "#1D3343", "#1A2734", "#191D1D", "#58472A", "#28674F"],
        ["Ocean"] = ["#07121D", "#0D1D2A", "#102434", "#E6F3FF", "#C2D8E8", "#91A9BC", "#203B50", "#43B7FF", "#04111C", "#0E2C43", "#081723", "#274458", "#153149", "#102435", "#14232D", "#315266", "#245F7D"],
        ["Violet"] = ["#100E1A", "#1A1727", "#141220", "#F0ECFA", "#D5CDE6", "#A59CB8", "#39304B", "#BB91FF", "#140F20", "#281C3E", "#13111F", "#3C3350", "#2B2141", "#211B31", "#211A2B", "#524264", "#5D4385"],
        ["Ember"] = ["#17100D", "#241914", "#1B140F", "#F8EDE5", "#E3CFC3", "#BAA59A", "#49352B", "#FFA766", "#241205", "#3A2518", "#1A120E", "#543B2D", "#3A271C", "#2E211B", "#2C201B", "#64422E", "#82512D"]
    };
    private static readonly string[] ThemeBrushKeys = ["ThemeBackground", "ThemeSurface", "ThemeSurfaceAlt", "ThemeText", "ThemeTextSecondary", "ThemeMuted", "ThemeLine", "ThemeAccent", "ThemeAccentText", "ThemeAccentSurface", "ThemeField", "ThemeFieldBorder", "ThemeChatUser", "ThemeChatEngineer", "ThemeStatusSurface", "ThemeStatusBorder", "ThemeAccentBorder"];
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(20) };
    private readonly AssettoCorsaReader _acReader = new();
    private DateTime _lastAttempt = DateTime.MinValue;
    private AssettoCorsaTrackMap? _trackMap;
    private string _loadedTrackKey = "";
    private DateTime _nextMapLoadAttempt = DateTime.MinValue;
    private readonly AppSettings _settings = AppSettingsStore.Load();
    private UpdateManifest? _availableUpdate;
    private string _selectedSetupVersion = "Old Setup";
    private string _selectedSetupCategory = "Tires";
    private readonly Dictionary<string, Dictionary<string, double>> _setupValues = new(StringComparer.Ordinal)
    {
        ["Old Setup"] = new(StringComparer.Ordinal),
        ["Current Setup"] = new(StringComparer.Ordinal),
        ["Testing Setup"] = new(StringComparer.Ordinal)
    };
    private readonly Dictionary<string, Slider> _visibleSetupSliders = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (double Minimum, double Maximum, double Step, string Unit)> _setupSliderRanges = new(StringComparer.Ordinal);
    private AcTelemetry? _latestTelemetry;
    private string _lastSetupMemoryCar = "";
    private bool _hasSetupMemorySnapshot;
    private sealed record PedalSample(DateTime Timestamp, double Throttle, double Brake, double Clutch, double? Handbrake);
    private readonly List<PedalSample> _pedalSamples = new(800);
    private const double PedalChartSeconds = 10;
    private sealed record SetupParameter(string Key, string Label, double Minimum, double Maximum, double Step, double Initial, string Unit);

    public MainWindow()
    {
        InitializeComponent();
        PedalChartCanvas.SizeChanged += (_, _) => DrawPedalTelemetry();
        SetupCategoryList.SelectionChanged += SetupCategory_SelectionChanged;
        BaselineSetupOption.Checked += SetupVersion_Checked;
        CurrentSetupOption.Checked += SetupVersion_Checked;
        TestingSetupOption.Checked += SetupVersion_Checked;
        BuildSetupValues();
        SetupCategoryList.SelectedIndex = 0;
        BuildSetupCategory();
        VersionText.Text = $"v{CurrentVersion}";
        if (string.IsNullOrWhiteSpace(_settings.UpdateManifestUrl) || _settings.UpdateManifestUrl.Equals("https://raw.githubusercontent.com/Mrhehe4200/ApexEngineer/main/latest.json", StringComparison.OrdinalIgnoreCase))
            _settings.UpdateManifestUrl = GitHubManifestUrl;
        UpdateManifestBox.Text = _settings.UpdateManifestUrl;
        try { UpdateGitHubTokenBox.Password = UserSecretProtector.Unprotect(_settings.UpdateGitHubTokenProtected); }
        catch (Exception ex) when (ex is Win32Exception or FormatException or CryptographicException)
        {
            _settings.UpdateGitHubTokenProtected = "";
            UpdateStatusText.Text = "The saved GitHub token could not be unlocked on this Windows account. Enter it again.";
        }
        CoachEndpointBox.Text = _settings.CoachEndpoint;
        CoachModelIdBox.Text = _settings.CoachModel;
        CoachModelPicker.SelectionChanged += CoachModelPicker_SelectionChanged;
        CoachModelIdBox.TextChanged += CoachModelId_TextChanged;
        SelectModelPickerValue(CoachModelIdBox.Text);
        CoachModeBox.SelectedIndex = _settings.CoachMode.Equals("online", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        CoachModeBox.SelectionChanged += CoachMode_SelectionChanged;
        if (_settings.CoachEndpoint.Equals("https://api.openai.com/v1", StringComparison.OrdinalIgnoreCase) && _settings.CoachModel.Equals("gpt-6-luna", StringComparison.OrdinalIgnoreCase))
        {
            _settings.CoachEndpoint = "https://oai.endpoints.kepler.ai.cloud.ovh.net/v1";
            _settings.CoachModel = "mistral@latest";
            _settings.CoachApiKeyProtected = "";
            CoachApiKeyBox.Clear();
            CoachEndpointBox.Text = _settings.CoachEndpoint;
            CoachModelIdBox.Text = _settings.CoachModel;
            SelectModelPickerValue(CoachModelIdBox.Text);
        }
        try { CoachApiKeyBox.Password = UserSecretProtector.Unprotect(_settings.CoachApiKeyProtected); }
        catch (Exception ex) when (ex is Win32Exception or FormatException or CryptographicException)
        {
            _settings.CoachApiKeyProtected = "";
            CoachConnectionStatus.Text = "The saved API key could not be unlocked on this Windows account. Enter it again in Settings.";
        }
        StartupBox.IsChecked = IsStartupRegistered();
        _settings.RunOnStartup = StartupBox.IsChecked == true;
        StartupStatus.Text = _settings.RunOnStartup ? "Startup is enabled for this Windows account." : "Startup is off.";
        var themeIndex = Array.IndexOf(Themes.Keys.ToArray(), _settings.Theme);
        ThemeBox.SelectedIndex = themeIndex < 0 ? 0 : themeIndex;
        ApplyTheme(themeIndex < 0 ? "Midnight" : _settings.Theme);
        ThemeBox.SelectionChanged += ThemeBox_SelectionChanged;
        StartupBox.Click += StartupBox_Click;
        CheckUpdateButton.Click += CheckUpdate_Click;
        InstallUpdateButton.Click += InstallUpdate_Click;
        _timer.Tick += (_, _) => UpdateDisplay();
        Closed += (_, _) => _acReader.Dispose();
        _timer.Start();
    }

    private void UpdateDisplay()
    {
        if (DateTime.UtcNow - _lastAttempt < TimeSpan.FromMilliseconds(400) && !_acReader.IsConnected) return;
        _lastAttempt = DateTime.UtcNow;
        if (_acReader.TryRead(out var data, out var message))
        {
            var isLive = data.SessionStatus == 2;
            SetStatus(isLive ? "ASSETTO CORSA · LIVE TELEMETRY" : "ASSETTO CORSA · CONNECTED", isLive);
            SimText.Text = $"Shared memory connected · car {CleanId(data.CarName)} · track {CleanId(data.TrackName)}";
            CarText.Text = $"{CleanId(data.CarName)}  /  {CleanId(data.TrackName)}";
            SetupCarText.Text = CarText.Text;
            _latestTelemetry = data;
            MapTrackText.Text = CleanId(data.TrackName);
            var trackKey = $"{data.TrackName}/{data.LayoutName}";
            if (isLive)
            {
                var now = DateTime.UtcNow;
                _pedalSamples.Add(new PedalSample(now, Math.Clamp(data.Throttle, 0, 1), Math.Clamp(data.Brake, 0, 1), Math.Clamp(data.Clutch, 0, 1), null));
                _pedalSamples.RemoveAll(sample => (now - sample.Timestamp).TotalSeconds > PedalChartSeconds);
                PedalTraceStatus.Text = "LIVE · LAST 10 SECONDS";
                DrawPedalTelemetry();
            }
            else
            {
                PedalTraceStatus.Text = "WAITING FOR LIVE SESSION";
            }
            var setupCarKey = $"{data.CarName}/{data.TrackName}/{data.LayoutName}";
            if (!setupCarKey.Equals(_lastSetupMemoryCar, StringComparison.OrdinalIgnoreCase))
            {
                _lastSetupMemoryCar = setupCarKey;
                ResetCurrentSetupForGameCar();
                _pedalSamples.Clear();
                SyncAvailableSetupData(data, preservePrevious: false);
                LoadAssettoCorsaSetupFile(data);
            }
            if (!trackKey.Equals(_loadedTrackKey, StringComparison.OrdinalIgnoreCase) || (_trackMap is null && DateTime.UtcNow >= _nextMapLoadAttempt))
            {
                if (!trackKey.Equals(_loadedTrackKey, StringComparison.OrdinalIgnoreCase))
                {
                    _pedalSamples.Clear();
                    _trackMap = null;
                    _loadedTrackKey = trackKey;
                }
                _nextMapLoadAttempt = DateTime.UtcNow.AddSeconds(2);
                AssettoCorsaTrackMap.TryLoad(data.TrackName, data.LayoutName, out _trackMap, out var mapMessage);
                MapCaption.Text = mapMessage;
            }
            if (_trackMap is not null)
            {
                MapStatusText.Text = "LIVE POSITION";
                MapStatusText.Foreground = ThemeBrush("ThemeAccent");
                MapStatusDot.Fill = ThemeBrush("ThemeAccent");
                _trackMap.Draw(MapCanvas, data.CarX, data.CarZ, ThemeBrush("ThemeAccent"), ThemeBrush("ThemeLine"));
            }
            else
            {
                MapStatusText.Text = "TRACK LINE NOT FOUND";
                MapStatusText.Foreground = new SolidColorBrush(Color.FromRgb(243, 183, 79));
                MapStatusDot.Fill = new SolidColorBrush(Color.FromRgb(243, 183, 79));
                MapCanvas.Children.Clear();
            }
            SpeedText.Text = $"{data.SpeedKmh:0} km/h";
            GearText.Text = data.Gear switch { 0 => "R", 1 => "N", _ => (data.Gear - 1).ToString() };
            RpmText.Text = $"{data.Rpm:N0} rpm";
            var steering = Math.Clamp(data.SteeringInput, -1f, 1f);
            SteeringText.Text = $"{steering * 100:+0;-0;0}%  ·  {(Math.Abs(steering) < 0.01 ? "CENTER" : "INPUT")}";
            SteeringSide.Text = Math.Abs(steering) < 0.01 ? "STRAIGHT" : steering < 0 ? "LEFT" : "RIGHT";
            SteeringMarker.RenderTransform = new TranslateTransform(steering * 115, 0);
            LapText.Text = $"LAP {Math.Max(data.CompletedLaps + 1, 1):00}";
            LapTime.Text = FormatTime(data.CurrentTimeMs > 0 ? data.CurrentTimeMs : data.LastTimeMs);
            BestTimeText.Text = FormatTime(data.BestTimeMs);
            DeltaText.Text = $"{data.DeltaSeconds:+0.000;-0.000;0.000} s";
            DeltaText.Foreground = data.DeltaSeconds <= 0 ? ThemeBrush("ThemeAccent") : new SolidColorBrush(Color.FromRgb(255, 154, 139));
            return;
        }

        var acRunning = IsAssettoCorsaRunning();
        _latestTelemetry = null;
        SetStatus(acRunning ? "ASSETTO CORSA · WAITING FOR DATA" : "WAITING FOR ASSETTO CORSA", false);
        SimText.Text = acRunning ? message : "Start Assetto Corsa and load into a session to connect.";
        CarText.Text = "Waiting for Assetto Corsa";
        SetupCarText.Text = "Waiting for Assetto Corsa car data";
        SetupMemoryStatus.Text = "Waiting for Assetto Corsa shared memory. Setup sliders use editable draft values until live readings are available.";
        MapTrackText.Text = "Waiting for Assetto Corsa";
        MapStatusText.Text = "NO LIVE POSITION";
        MapStatusText.Foreground = new SolidColorBrush(Color.FromRgb(243, 183, 79));
        MapStatusDot.Fill = new SolidColorBrush(Color.FromRgb(243, 183, 79));
        MapCanvas.Children.Clear();
        MapCaption.Text = "Map and car marker appear when Assetto Corsa telemetry is live.";
        SpeedText.Text = "— km/h"; GearText.Text = "—"; RpmText.Text = "— rpm";
        LapTime.Text = "—:—.---"; LapText.Text = "LAP —"; DeltaText.Text = "— s";
        BestTimeText.Text = "—:—.---";
        SteeringText.Text = "—%  ·  NO DATA"; SteeringSide.Text = "WAITING";
        SteeringMarker.RenderTransform = Transform.Identity;
        _pedalSamples.Clear();
        DrawPedalTelemetry();
    }

    private void BuildSetupValues()
    {
        var parameters = SetupParameters("Tires").Concat(SetupParameters("Fuel"))
            .Concat(SetupParameters("Electronics")).Concat(SetupParameters("Alignment"))
            .Concat(SetupParameters("Dampers")).Concat(SetupParameters("Suspension"))
            .Concat(SetupParameters("Aero")).Concat(SetupParameters("Brakes"));
        foreach (var version in _setupValues.Values)
            foreach (var parameter in parameters) version[parameter.Key] = parameter.Initial;
        _setupValues["Old Setup"]["brakeBias"] = 54.0;
        _setupValues["Old Setup"]["tirePressureFL"] = 27.2;
        _setupValues["Old Setup"]["tirePressureFR"] = 27.2;
        _setupValues["Old Setup"]["tirePressureRL"] = 26.8;
        _setupValues["Old Setup"]["tirePressureRR"] = 26.8;
        _setupValues["Old Setup"]["arbFL"] = 4;
        _setupValues["Old Setup"]["arbFR"] = 4;
        _setupValues["Old Setup"]["arbRL"] = 4;
        _setupValues["Old Setup"]["arbRR"] = 4;
    }

    private void ResetCurrentSetupForGameCar()
    {
        _setupSliderRanges.Clear();
        var categories = new[] { "Tires", "Fuel", "Electronics", "Alignment", "Dampers", "Suspension", "Aero", "Brakes" };
        foreach (var parameter in categories.SelectMany(SetupParameters))
            _setupValues["Current Setup"][parameter.Key] = parameter.Initial;
        if (_selectedSetupVersion == "Current Setup") BuildSetupCategory();
    }

    private void DrawPedalTelemetry()
    {
        if (PedalChartCanvas is null) return;
        var canvas = PedalChartCanvas;
        var width = canvas.ActualWidth;
        var height = canvas.ActualHeight;
        if (width < 80 || height < 70) return;
        canvas.Children.Clear();
        const double left = 38, right = 10, top = 10, bottom = 24;
        var plotWidth = width - left - right;
        var plotHeight = height - top - bottom;
        var axisBrush = ThemeBrush("ThemeLine");
        var muted = ThemeBrush("ThemeMuted");
        for (var tick = 0; tick <= 4; tick++)
        {
            var y = top + plotHeight * tick / 4;
            canvas.Children.Add(new Line { X1 = left, X2 = width - right, Y1 = y, Y2 = y, Stroke = axisBrush, StrokeThickness = 1 });
            AddChartLabel($"{100 - tick * 25}%", 0, y - 7, 34, muted, TextAlignment.Right);
        }
        var now = DateTime.UtcNow;
        _pedalSamples.RemoveAll(sample => (now - sample.Timestamp).TotalSeconds > PedalChartSeconds);
        var visibleSamples = _pedalSamples.ToArray();
        var channels = new (Func<PedalSample, double?> Value, Brush Brush)[]
        {
            (sample => sample.Throttle, ThemeBrush("ThemeAccent")),
            (sample => sample.Brake, new SolidColorBrush(Color.FromRgb(255, 129, 120))),
            (sample => sample.Clutch, new SolidColorBrush(Color.FromRgb(120, 184, 255))),
            (sample => sample.Handbrake, new SolidColorBrush(Color.FromRgb(243, 183, 79)))
        };
        foreach (var channel in channels)
        {
            var points = new PointCollection();
            foreach (var sample in visibleSamples)
            {
                var value = channel.Value(sample);
                if (value is null) continue;
                var ageSeconds = (now - sample.Timestamp).TotalSeconds;
                var xFraction = Math.Clamp(1 - ageSeconds / PedalChartSeconds, 0, 1);
                var x = left + xFraction * plotWidth;
                var y = top + (1 - Math.Clamp(value.Value, 0, 1)) * plotHeight;
                points.Add(new Point(x, y));
            }
            if (points.Count > 1)
                canvas.Children.Add(new Polyline { Points = points, Stroke = channel.Brush, StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round, SnapsToDevicePixels = true });
        }
        AddChartLabel("−10 s", left, height - 19, 58, muted, TextAlignment.Left);
        AddChartLabel("−5 s", left + plotWidth * .5 - 22, height - 19, 44, muted, TextAlignment.Center);
        AddChartLabel("NOW", width - right - 44, height - 19, 44, muted, TextAlignment.Right);

        void AddChartLabel(string text, double x, double y, double labelWidth, Brush brush, TextAlignment alignment)
        {
            var label = new TextBlock { Text = text, Width = labelWidth, FontSize = 9, Foreground = brush, TextAlignment = alignment };
            Canvas.SetLeft(label, x); Canvas.SetTop(label, y); canvas.Children.Add(label);
        }
    }

    private static IReadOnlyList<SetupParameter> SetupParameters(string category) => category switch
    {
        "Tires" => CornerParameters("tirePressure", "Tire Pressure", 15, 40, .1, 27, "psi"),
        "Fuel" => [new("fuel", "Fuel in Tank", 1, 120, 1, 45, "L")],
        "Electronics" => [new("tc", "Traction Control", 0, 12, 1, 4, ""), new("abs", "ABS Setting", 0, 12, 1, 4, ""), new("engineBrake", "Engine Braking", 0, 12, 1, 4, ""), new("throttleMap", "Throttle Map", 1, 10, 1, 1, ""), new("diffPower", "Differential Power", 0, 100, 1, 35, "%"), new("diffCoast", "Differential Coast", 0, 100, 1, 25, "%"), new("diffPreload", "Differential Preload", 0, 400, 5, 100, "Nm")],
        "Alignment" => CornerParameters("camber", "Camber", -5, 0, .1, -3, "°").Concat(CornerParameters("toe", "Toe", -.5, .5, .01, .05, "°")).ToArray(),
        "Dampers" => CornerParameters("bump", "Bump", 1, 20, 1, 8, "clicks").Concat(CornerParameters("fastBump", "Fast Bump", 1, 20, 1, 6, "clicks")).Concat(CornerParameters("rebound", "Rebound", 1, 30, 1, 12, "clicks")).Concat(CornerParameters("fastRebound", "Fast Rebound", 1, 30, 1, 8, "clicks")).Concat(CornerParameters("bumpstopHeight", "Bumpstop Height", 0, 80, 1, 25, "mm")).Concat(CornerParameters("bumpstopRate", "Bumpstop Rate", 0, 500, 5, 120, "N/mm")).ToArray(),
        "Suspension" => CornerParameters("springRate", "Spring Rate", 80, 300, 5, 170, "N/mm").Concat(CornerParameters("rideHeight", "Ride Height", 20, 120, 1, 55, "mm")).Concat(CornerParameters("arb", "Anti-Roll Bar Link", 1, 10, 1, 4, "position")).ToArray(),
        "Aero" => [new("frontWing", "Front Wing", 0, 20, 1, 8, "clicks"), new("rearWing", "Rear Wing", 0, 20, 1, 10, "clicks")],
        "Brakes" => [new("brakeBias", "Brake Bias", 45, 65, .1, 54, "%"), new("brakePower", "Brake Power", 70, 100, 1, 100, "%")],
        _ => []
    };

    private static IReadOnlyList<SetupParameter> CornerParameters(string key, string label, double min, double max, double step, double initial, string unit)
    {
        var corners = new[] { ("FL", "Front Left"), ("FR", "Front Right"), ("RL", "Rear Left"), ("RR", "Rear Right") };
        return corners.Select(corner => new SetupParameter($"{key}{corner.Item1}", $"{corner.Item2} · {label}", min, max, step, initial, unit)).ToArray();
    }

    private void SetupCategory_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (SetupParameterPanel is null || SetupCategoryList.SelectedItem is not ListBoxItem item) return;
        _selectedSetupCategory = item.Content?.ToString() ?? "Tires";
        try { BuildSetupCategory(); }
        catch (Exception ex)
        {
            SetupParameterPanel.Children.Clear();
            SetupSectionTitle.Text = "Setup Controls Unavailable";
            SetupSectionDescription.Text = $"Could not open {_selectedSetupCategory}: {ex.Message}";
        }
    }

    private void SetupVersion_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton { Tag: string version } || SetupParameterPanel is null) return;
        _selectedSetupVersion = version;
        BuildSetupCategory();
    }

    private void BuildSetupCategory()
    {
        if (SetupParameterPanel is null || SetupSectionTitle is null) return;
        SetupSectionTitle.Text = _selectedSetupCategory;
        SetupSectionDescription.Text = $"Adjust {_selectedSetupCategory.ToLowerInvariant()} for {_selectedSetupVersion.ToLowerInvariant()}. Values are kept separately for each version.";
        SetupParameterPanel.Children.Clear();
        _visibleSetupSliders.Clear();
        var groupedParameters = SetupParameters(_selectedSetupCategory).GroupBy(parameter =>
        {
            var separator = parameter.Label.IndexOf(" · ", StringComparison.Ordinal);
            return separator < 0 ? "General" : parameter.Label[..separator];
        });
        foreach (var group in groupedParameters)
        {
            var card = new StackPanel { Margin = new Thickness(8), Background = ThemeBrush("ThemeSurfaceAlt") };
            card.Children.Add(new TextBlock { Text = group.Key.ToUpperInvariant(), FontSize = 10, FontWeight = FontWeights.Bold, Foreground = ThemeBrush("ThemeAccent"), Margin = new Thickness(8, 8, 8, 4) });
            foreach (var sourceParameter in group)
            {
                var parameter = sourceParameter;
                if (_setupSliderRanges.TryGetValue(parameter.Key, out var range))
                    parameter = parameter with { Minimum = range.Minimum, Maximum = range.Maximum, Step = range.Step, Unit = range.Unit };
                var versionValues = _setupValues[_selectedSetupVersion];
                if (!versionValues.TryGetValue(parameter.Key, out var current))
                    versionValues[parameter.Key] = current = parameter.Initial;
                var row = new StackPanel { Margin = new Thickness(8, 4, 8, 5) };
                var header = new Grid();
                header.ColumnDefinitions.Add(new ColumnDefinition());
                header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var label = parameter.Label.Contains(" · ", StringComparison.Ordinal) ? parameter.Label[(parameter.Label.IndexOf(" · ", StringComparison.Ordinal) + 3)..] : parameter.Label;
                header.Children.Add(new TextBlock { Text = label, FontSize = 10, Foreground = ThemeBrush("ThemeTextSecondary") });
                var valueText = new TextBlock { Text = FormatSetupValue(current, parameter), Foreground = ThemeBrush("ThemeAccent"), FontSize = 10, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(valueText, 1); header.Children.Add(valueText); row.Children.Add(header);
                var slider = new Slider { Style = (Style)FindResource("SetupSliderStyle"), Minimum = parameter.Minimum, Maximum = parameter.Maximum, Value = current, TickFrequency = parameter.Step, IsSnapToTickEnabled = true, Margin = new Thickness(0, 1, 0, 0), Foreground = ThemeBrush("ThemeAccent") };
                var version = _selectedSetupVersion;
                slider.ValueChanged += (_, args) => { _setupValues[version][parameter.Key] = args.NewValue; valueText.Text = FormatSetupValue(args.NewValue, parameter); };
                _visibleSetupSliders[parameter.Key] = slider;
                row.Children.Add(slider);
                card.Children.Add(row);
            }
            SetupParameterPanel.Children.Add(card);
        }
    }

    private void SyncSetupFromGame_Click(object sender, RoutedEventArgs e)
    {
        if (_latestTelemetry is not { } data)
        {
            SetupMemoryStatus.Text = "Assetto Corsa shared memory is not connected yet.";
            return;
        }
        SyncAvailableSetupData(data, preservePrevious: _hasSetupMemorySnapshot);
        LoadAssettoCorsaSetupFile(data);
    }

    private void ExportSetupToAssettoCorsa_Click(object sender, RoutedEventArgs e)
    {
        if (_latestTelemetry is not { } data)
        {
            SetupMemoryStatus.Text = "Connect to Assetto Corsa before exporting a setup file.";
            return;
        }
        try
        {
            var setupRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Assetto Corsa", "setups", CleanPathPart(data.CarName));
            var targetFolder = Path.Combine(setupRoot, CleanPathPart(data.TrackName), string.IsNullOrWhiteSpace(data.LayoutName) ? "generic" : CleanPathPart(data.LayoutName));
            Directory.CreateDirectory(targetFolder);
            var preferred = new[] { Path.Combine(targetFolder, "last.ini"), Path.Combine(setupRoot, CleanPathPart(data.TrackName), "last.ini"), Path.Combine(setupRoot, "generic", "last.ini") };
            var source = preferred.FirstOrDefault(File.Exists) ?? (Directory.Exists(setupRoot)
                ? Directory.GetFiles(setupRoot, "*.ini", SearchOption.AllDirectories).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault()
                : null);
            if (source is null)
            {
                SetupMemoryStatus.Text = "No AC setup template was found for this car. Save one from AC first, then export again.";
                return;
            }
            var dialog = new SaveFileDialog
            {
                Title = "Export setup to Assetto Corsa",
                InitialDirectory = targetFolder,
                FileName = "Apex Engineer Test.ini",
                DefaultExt = ".ini",
                Filter = "Assetto Corsa setup (*.ini)|*.ini"
            };
            if (dialog.ShowDialog(this) != true) return;
            var rawBySection = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var values = _setupValues[_selectedSetupVersion];
            foreach (var mapping in AcSetupMappings())
            {
                if (!values.TryGetValue(mapping.Key, out var value)) continue;
                var raw = value / mapping.Scale;
                if (double.IsFinite(raw)) rawBySection[mapping.Section] = raw.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);
            }
            var output = new List<string>();
            var availableSections = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var line in File.ReadLines(source))
                if (line.Trim() is { } sectionLine && sectionLine.StartsWith('[') && sectionLine.EndsWith(']'))
                    availableSections.Add(sectionLine[1..^1].Trim());
            foreach (var missing in rawBySection.Keys.Where(section => !availableSections.Contains(section)).ToArray()) rawBySection.Remove(missing);
            string? activeSection = null;
            var replaced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var line in File.ReadLines(source))
            {
                var trimmed = line.Trim();
                if (trimmed.StartsWith('[') && trimmed.EndsWith(']')) activeSection = trimmed[1..^1].Trim();
                if (activeSection is not null && rawBySection.TryGetValue(activeSection, out var rawValue) && trimmed.StartsWith("VALUE=", StringComparison.OrdinalIgnoreCase))
                {
                    if (replaced.Add(activeSection)) output.Add($"VALUE={rawValue}");
                    continue;
                }
                output.Add(line);
            }
            File.WriteAllLines(dialog.FileName, output, Encoding.UTF8);
            SetupMemoryStatus.Text = $"Exported {_selectedSetupVersion.ToLowerInvariant()} to {Path.GetFileName(dialog.FileName)}. Select it in AC’s setup screen to load it.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            SetupMemoryStatus.Text = $"Could not export the AC setup file: {ex.Message}";
        }
    }

    private void SyncAvailableSetupData(AcTelemetry data, bool preservePrevious)
    {
        var current = _setupValues["Current Setup"];
        var old = _setupValues["Old Setup"];
        if (preservePrevious)
            foreach (var (key, prior) in current) old[key] = prior;

        CopyLive("fuel", data.Fuel);
        CopyLive("tirePressureFL", data.TirePressureFL);
        CopyLive("tirePressureFR", data.TirePressureFR);
        CopyLive("tirePressureRL", data.TirePressureRL);
        CopyLive("tirePressureRR", data.TirePressureRR);
        CopyLive("camberFL", RadiansToDegrees(data.CamberFL));
        CopyLive("camberFR", RadiansToDegrees(data.CamberFR));
        CopyLive("camberRL", RadiansToDegrees(data.CamberRL));
        CopyLive("camberRR", RadiansToDegrees(data.CamberRR));
        var frontHeight = data.RideHeightFrontMeters * 1000;
        var rearHeight = data.RideHeightRearMeters * 1000;
        CopyLive("rideHeightFL", frontHeight); CopyLive("rideHeightFR", frontHeight);
        CopyLive("rideHeightRL", rearHeight); CopyLive("rideHeightRR", rearHeight);
        CopyLive("brakeBias", data.BrakeBias * 100);
        CopyLive("engineBrake", data.EngineBrake);

        if (_selectedSetupVersion == "Current Setup")
            foreach (var key in new[] { "fuel", "tirePressureFL", "tirePressureFR", "tirePressureRL", "tirePressureRR", "camberFL", "camberFR", "camberRL", "camberRR", "rideHeightFL", "rideHeightFR", "rideHeightRL", "rideHeightRR", "brakeBias", "engineBrake" })
                if (current.TryGetValue(key, out var value) && _visibleSetupSliders.TryGetValue(key, out var slider)) slider.Value = value;

        SetupMemoryStatus.Text = "Synced live AC data: fuel, tire pressures, camber, axle ride height, brake bias, and engine braking. Sync again after loading a setup to save the previous snapshot. AC shared memory does not include spring rates, damper clicks, or anti-roll-bar settings.";
        _hasSetupMemorySnapshot = true;

        void CopyLive(string key, double value)
        {
            if (double.IsFinite(value) && SetupParameterByKey(key) is { } parameter && value >= parameter.Minimum && value <= parameter.Maximum)
                current[key] = value;
        }
    }

    private void LoadAssettoCorsaSetupFile(AcTelemetry data)
    {
        try
        {
            var setupRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Assetto Corsa", "setups", CleanPathPart(data.CarName));
            if (!Directory.Exists(setupRoot))
            {
                SetupMemoryStatus.Text = "AC live readings synced. No saved setup folder exists for this car yet.";
                return;
            }

            var trackFolder = Path.Combine(setupRoot, CleanPathPart(data.TrackName));
            var layoutFolder = Path.Combine(trackFolder, CleanPathPart(data.LayoutName));
            var candidates = new[]
            {
                Path.Combine(layoutFolder, "last.ini"), Path.Combine(trackFolder, "last.ini"),
                Path.Combine(trackFolder, "generic", "last.ini"), Path.Combine(setupRoot, "generic", "last.ini")
            };
            var setupFile = candidates.FirstOrDefault(File.Exists);
            if (setupFile is null)
                setupFile = Directory.GetFiles(setupRoot, "last.ini", SearchOption.AllDirectories)
                    .OrderByDescending(path => Path.GetDirectoryName(path)?.Contains(CleanPathPart(data.TrackName), StringComparison.OrdinalIgnoreCase) == true)
                    .ThenByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
            if (setupFile is null)
            {
                SetupMemoryStatus.Text = "AC live readings synced. Save a setup in AC for this car, then use Sync From Game to load it.";
                return;
            }

            var sections = ReadIniSections(setupFile);
            var loadedCount = 0;
            foreach (var mapping in AcSetupMappings())
            {
                if (!sections.TryGetValue(mapping.Section, out var raw)) continue;
                var value = raw * mapping.Scale;
                if (!double.IsFinite(value)) continue;
                _setupValues["Current Setup"][mapping.Key] = value;
                _setupSliderRanges[mapping.Key] = mapping.Range(value);
                loadedCount++;
            }
            if (_selectedSetupVersion == "Current Setup") BuildSetupCategory();
            SetupMemoryStatus.Text = loadedCount > 0
                ? $"Loaded {loadedCount} values from the AC saved setup file {Path.GetFileName(setupFile)}. Sync again after loading another file to snapshot the previous values."
                : $"Found {Path.GetFileName(setupFile)}, but it had no setup values this app can map.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            SetupMemoryStatus.Text = $"Could not read the AC saved setup file: {ex.Message}";
        }
    }

    private static string CleanPathPart(string value) =>
        string.Concat(value.Where(character => !Path.GetInvalidFileNameChars().Contains(character))).Trim();

    private static Dictionary<string, double> ReadIniSections(string path)
    {
        var result = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        string? section = null;
        foreach (var rawLine in File.ReadLines(path))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith(';') || line.StartsWith('#')) continue;
            if (line.StartsWith('[') && line.EndsWith(']')) { section = line[1..^1].Trim(); continue; }
            if (section is null || !line.StartsWith("VALUE=", StringComparison.OrdinalIgnoreCase)) continue;
            if (double.TryParse(line[6..].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var value))
                result[section] = value;
        }
        return result;
    }

    private sealed record AcSetupMapping(string Section, string Key, double Scale, Func<double, (double Minimum, double Maximum, double Step, string Unit)> Range);

    private static IEnumerable<AcSetupMapping> AcSetupMappings()
    {
        static (double, double, double, string) Fixed(double min, double max, double step, string unit) => (min, max, step, unit);
        static (double, double, double, string) Scaled(double value, double step, string unit)
        {
            var max = Math.Max(step * 20, Math.Ceiling(Math.Max(Math.Abs(value), 1) * 1.6 / step) * step);
            return (0, max, step, unit);
        }
        var corners = new[] { ("LF", "FL"), ("RF", "FR"), ("LR", "RL"), ("RR", "RR") };
        foreach (var (ini, corner) in corners)
        {
            yield return new($"PRESSURE_{ini}", $"tirePressure{corner}", 1, _ => Fixed(10, 50, .1, "psi"));
            yield return new($"CAMBER_{ini}", $"camber{corner}", .1, _ => Fixed(-10, 0, .1, "°"));
            yield return new($"TOE_OUT_{ini}", $"toe{corner}", .01, _ => Fixed(-.5, .5, .01, "°"));
            yield return new($"SPRING_RATE_{ini}", $"springRate{corner}", 1, _ => Fixed(0, 500, 1, "N/mm"));
            yield return new($"ROD_LENGTH_{ini}", $"rideHeight{corner}", 1, value => Scaled(value, 1, "AC steps"));
            yield return new($"DAMP_BUMP_{ini}", $"bump{corner}", 1, value => Scaled(value, 100, "N·s/m"));
            yield return new($"DAMP_FAST_BUMP_{ini}", $"fastBump{corner}", 1, value => Scaled(value, 100, "N·s/m"));
            yield return new($"DAMP_REBOUND_{ini}", $"rebound{corner}", 1, value => Scaled(value, 100, "N·s/m"));
            yield return new($"DAMP_FAST_REBOUND_{ini}", $"fastRebound{corner}", 1, value => Scaled(value, 100, "N·s/m"));
            yield return new($"PACKER_RANGE_{ini}", $"bumpstopHeight{corner}", 1, value => Scaled(value, 1, "mm"));
            yield return new($"BUMP_STOP_RATE_{ini}", $"bumpstopRate{corner}", 1, value => Scaled(value, 100, "N/m"));
        }
        foreach (var axle in new[] { ("ARB_FRONT", "arbFL", "arbFR"), ("ARB_REAR", "arbRL", "arbRR") })
        {
            yield return new(axle.Item1, axle.Item2, 1, value => Scaled(value, 100, "N/m"));
            yield return new(axle.Item1, axle.Item3, 1, value => Scaled(value, 100, "N/m"));
        }
        yield return new("FUEL", "fuel", 1, _ => Fixed(1, 150, 1, "L"));
        yield return new("FRONT_BIAS", "brakeBias", 1, _ => Fixed(45, 65, .1, "%"));
        yield return new("BRAKE_POWER_MULT", "brakePower", 1, _ => Fixed(50, 150, 1, "%"));
        yield return new("TRACTION_CONTROL", "tc", 1, _ => Fixed(0, 20, 1, ""));
        yield return new("ABS", "abs", 1, _ => Fixed(0, 20, 1, ""));
        yield return new("BRAKE_ENGINE", "engineBrake", 1, _ => Fixed(0, 20, 1, ""));
        yield return new("DIFF_POWER", "diffPower", 1, _ => Fixed(0, 100, 1, "%"));
        yield return new("DIFF_COAST", "diffCoast", 1, _ => Fixed(0, 100, 1, "%"));
        yield return new("DIFF_PRELOAD", "diffPreload", 1, _ => Fixed(0, 500, 1, "Nm"));
    }

    private static double RadiansToDegrees(float radians) => radians * (180.0 / Math.PI);

    private static SetupParameter? SetupParameterByKey(string key) =>
        SetupParameters("Tires").Concat(SetupParameters("Alignment")).Concat(SetupParameters("Suspension")).Concat(SetupParameters("Brakes")).Concat(SetupParameters("Electronics"))
            .FirstOrDefault(parameter => parameter.Key == key);

    private static string FormatSetupValue(double value, SetupParameter parameter)
    {
        var number = parameter.Step < 1 ? value.ToString("0.##") : value.ToString("0");
        return string.IsNullOrEmpty(parameter.Unit) ? number : $"{number} {parameter.Unit}";
    }

    private void SetStatus(string text, bool live)
    {
        var color = live ? ((SolidColorBrush)Resources["ThemeAccent"]).Color : Color.FromRgb(243, 183, 79);
        StatusText.Text = text;
        StatusText.Foreground = new SolidColorBrush(color);
        StatusDot.Fill = new SolidColorBrush(color);
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Maximize_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Window_StateChanged(object? sender, EventArgs e)
    {
        if (MaximizeButton is null) return;
        var maximized = WindowState == WindowState.Maximized;
        MaximizeButton.Content = maximized ? "\uE923" : "\uE922";
        MaximizeButton.ToolTip = maximized ? "Restore" : "Maximize";
    }

    private static int Percent(float value) => Math.Clamp((int)Math.Round(value * 100), 0, 100);
    private static bool IsAssettoCorsaRunning()
    {
        try { return Process.GetProcesses().Any(p => p.ProcessName.Equals("acs", StringComparison.OrdinalIgnoreCase) || p.ProcessName.Equals("AssettoCorsa", StringComparison.OrdinalIgnoreCase)); }
        catch { return false; }
    }
    private static string CleanId(string value) => string.IsNullOrWhiteSpace(value) ? "Unknown" : value.Replace('_', ' ').Trim();
    private static string FormatTime(int milliseconds) => milliseconds <= 0 ? "—:—.---" : $"{milliseconds / 60000}:{milliseconds / 1000 % 60:00}.{milliseconds % 1000:000}";

    private async void Suggest_Click(object sender, RoutedEventArgs e)
    {
        var feedback = FeedbackBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(feedback)) return;

        AddChatBubble("YOU", feedback, true);
        var phase = (CornerBox.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Entry / braking";
        var mode = (CoachModeBox.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "local";
        var online = mode.Equals("online", StringComparison.OrdinalIgnoreCase);
        var endpoint = CoachEndpointBox.Text.Trim().TrimEnd('/');
        var model = CoachModelIdBox.Text.Trim();
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var baseUri) || baseUri.Scheme is not ("http" or "https") || string.IsNullOrWhiteSpace(model))
        {
            AddChatBubble("COACH CONNECTION", "Enter a valid model API address and model name in Settings, then save the coach settings.", false);
            return;
        }
        if (online && !CoachOnlineConsentBox.IsChecked.GetValueOrDefault())
        {
            AddChatBubble("ONLINE COACH PRIVACY", "To continue, enable the online consent option in Settings. It covers sending your feedback, car and track names, and current setup values to the endpoint shown there. Your provider may charge for API use.", false);
            return;
        }
        var apiKey = CoachApiKeyBox.Password;
        SaveCoachSettings_Click(this, new RoutedEventArgs());
        CoachSubmitButton.IsEnabled = false;
        CoachConnectionStatus.Text = $"Generating with {model}…";
        try
        {
            var setupText = string.Join("\n", _setupValues[_selectedSetupVersion].OrderBy(pair => pair.Key).Select(pair => $"{pair.Key}: {pair.Value:0.##}"));
            var car = _latestTelemetry is { } telemetry ? $"Car: {CleanId(telemetry.CarName)}; track: {CleanId(telemetry.TrackName)}." : "No live car or track telemetry is connected.";
            var userPrompt = $"{car}\nSelected setup workspace: {_selectedSetupVersion}. Its setup values:\n{setupText}\n\nDriver feedback: {feedback}\nCorner phase: {phase}\n\nAnalyze the described handling symptom for this car and phase. Give a short explanation, recommend one conservative setup adjustment that is represented in the selected setup values when possible, describe the expected effect, and name one thing to monitor on the next repeatable test. If the information is insufficient, ask one specific follow-up question instead of guessing. Do not claim the change was applied.";
            var messages = new[]
            {
                new { role = "system", content = "You are a careful sim-racing setup coach. Reason from the user's actual report and provided setup context; create a fresh response for each conversation rather than selecting from canned replies. Be concise, explain uncertainty, recommend one change at a time, and never claim to control or change the simulator." },
                new { role = "user", content = userPrompt }
            };
            var requestBody = online
                ? new { model, stream = false, messages }
                : new { model, stream = false, messages };
            var requestUri = online ? new Uri(baseUri.AbsoluteUri.TrimEnd('/') + "/chat/completions") : new Uri(new Uri(baseUri.AbsoluteUri.TrimEnd('/') + "/"), "api/chat");
            using var requestMessage = new HttpRequestMessage(HttpMethod.Post, requestUri) { Content = JsonContent.Create(requestBody) };
            if (online && !string.IsNullOrWhiteSpace(apiKey)) requestMessage.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", apiKey);
            using var response = await Http.SendAsync(requestMessage);
            var responseBody = await response.Content.ReadAsStringAsync();
            if (!response.IsSuccessStatusCode) throw new HttpRequestException($"The provider returned HTTP {(int)response.StatusCode} ({response.ReasonPhrase}).");
            using var document = JsonDocument.Parse(responseBody);
            var answer = online
                ? document.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString()?.Trim()
                : document.RootElement.GetProperty("message").GetProperty("content").GetString()?.Trim();
            if (string.IsNullOrWhiteSpace(answer)) throw new InvalidDataException("The model returned an empty response.");
            AddChatBubble($"SETUP COACH · {model.ToUpperInvariant()}", answer, false);
            CoachConnectionStatus.Text = $"Connected · generated with {model} via {(online ? "online API" : "local Ollama")}.";
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or InvalidDataException or UriFormatException)
        {
            CoachConnectionStatus.Text = online ? "Could not reach the online model. Check the provider endpoint and model name, or add a key if that provider requires one." : "Could not reach the local model. Start Ollama and install the selected model.";
            AddChatBubble("COACH CONNECTION", $"Could not generate a reply ({ex.Message}). Check the {(online ? "provider settings and model endpoint" : "Ollama service and installed model")}.", false);
        }
        finally { CoachSubmitButton.IsEnabled = true; ChatScroll.ScrollToEnd(); }
    }

    private void SaveCoachSettings_Click(object sender, RoutedEventArgs e)
    {
        _settings.CoachEndpoint = CoachEndpointBox.Text.Trim().TrimEnd('/');
        _settings.CoachModel = CoachModelIdBox.Text.Trim();
        _settings.CoachMode = (CoachModeBox.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "local";
        _settings.CoachApiKeyProtected = string.IsNullOrWhiteSpace(CoachApiKeyBox.Password) ? "" : UserSecretProtector.Protect(CoachApiKeyBox.Password);
        SaveSettings();
        CoachConnectionStatus.Text = $"Saved {_settings.CoachMode} coach endpoint and model {_settings.CoachModel}.";
    }

    private async void RefreshCoachModels_Click(object sender, RoutedEventArgs e)
    {
        var online = ((CoachModeBox.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "local").Equals("online", StringComparison.OrdinalIgnoreCase);
        var endpoint = CoachEndpointBox.Text.Trim().TrimEnd('/');
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var baseUri) || baseUri.Scheme is not ("http" or "https"))
        {
            CoachConnectionStatus.Text = "Enter a valid API address before refreshing model names.";
            return;
        }
        var apiKey = CoachApiKeyBox.Password;

        RefreshCoachModelsButton.IsEnabled = false;
        CoachConnectionStatus.Text = online ? "Loading models from the online provider…" : "Loading installed Ollama models…";
        try
        {
            var requestUri = online ? new Uri(baseUri.AbsoluteUri.TrimEnd('/') + "/models") : new Uri(new Uri(baseUri.AbsoluteUri.TrimEnd('/') + "/"), "api/tags");
            using var request = new HttpRequestMessage(HttpMethod.Get, requestUri);
            if (online && !string.IsNullOrWhiteSpace(apiKey)) request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", apiKey);
            using var response = await Http.SendAsync(request);
            response.EnsureSuccessStatusCode();
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var collectionName = online ? "data" : "models";
            if (!document.RootElement.TryGetProperty(collectionName, out var models) || models.ValueKind != JsonValueKind.Array)
                throw new InvalidDataException("The model list was not in the expected format.");
            var modelNames = models.EnumerateArray()
                .Select(item => item.TryGetProperty(online ? "id" : "name", out var name) ? name.GetString() : null)
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                .ToArray();
            var currentText = CoachModelIdBox.Text;
            CoachModelPicker.Items.Clear();
            foreach (var name in modelNames) CoachModelPicker.Items.Add(name);
            SelectModelPickerValue(currentText);
            CoachConnectionStatus.Text = modelNames.Length == 0
                ? "The provider returned no models. You can still type a model ID manually."
                : $"Loaded {modelNames.Length} models. Select one or type a model ID manually.";
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or InvalidDataException or UriFormatException)
        {
            CoachConnectionStatus.Text = $"Could not load model names ({ex.Message}). You can still type a model ID manually.";
        }
        finally { RefreshCoachModelsButton.IsEnabled = true; }
    }

    private void CoachMode_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var mode = (CoachModeBox.SelectedItem as ComboBoxItem)?.Tag?.ToString();
        if (mode == "online" && CoachEndpointBox.Text.Trim().Equals("http://localhost:11434", StringComparison.OrdinalIgnoreCase) && CoachModelIdBox.Text.Trim().Equals("llama3.2", StringComparison.OrdinalIgnoreCase))
        {
            CoachEndpointBox.Text = "https://oai.endpoints.kepler.ai.cloud.ovh.net/v1";
            CoachModelIdBox.Text = "mistral@latest";
            CoachApiKeyBox.Clear();
            _settings.CoachApiKeyProtected = "";
        }
        else if (mode == "local" && CoachEndpointBox.Text.Trim().Equals("https://oai.endpoints.kepler.ai.cloud.ovh.net/v1", StringComparison.OrdinalIgnoreCase) && CoachModelIdBox.Text.Trim().Equals("mistral@latest", StringComparison.OrdinalIgnoreCase))
        {
            CoachEndpointBox.Text = "http://localhost:11434";
            CoachModelIdBox.Text = "llama3.2";
        }
        CoachConnectionStatus.Text = mode == "online"
            ? "Online mode uses the configured AI endpoint. A key is optional; anonymous OVHcloud access is rate limited. Enable consent before sending data."
            : "Local mode needs Ollama running with the selected model installed.";
        SelectModelPickerValue(CoachModelIdBox.Text);
    }

    private void SelectModelPickerValue(string model)
    {
        model = model.Trim();
        if (model.Length == 0) { CoachModelPicker.SelectedItem = null; return; }
        var available = CoachModelPicker.Items.Cast<string>().FirstOrDefault(name => name.Equals(model, StringComparison.OrdinalIgnoreCase));
        if (available is null)
        {
            CoachModelPicker.Items.Add(model);
            available = model;
        }
        CoachModelPicker.SelectedItem = available;
    }

    private void CoachModelPicker_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CoachModelPicker.SelectedItem is string modelName)
            CoachModelIdBox.Text = modelName;
    }

    private void CoachModelId_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (CoachModelPicker.SelectedItem is string selected &&
            !selected.Equals(CoachModelIdBox.Text, StringComparison.OrdinalIgnoreCase))
            CoachModelPicker.SelectedItem = null;
    }

    private void ForgetCoachKey_Click(object sender, RoutedEventArgs e)
    {
        CoachApiKeyBox.Clear();
        _settings.CoachApiKeyProtected = "";
        SaveSettings();
        CoachConnectionStatus.Text = "Saved API key removed from this Windows account.";
    }

    private void AddChatBubble(string speaker, string message, bool user)
    {
        var bubble = new Border
        {
            Background = ThemeBrush(user ? "ThemeChatUser" : "ThemeChatEngineer"),
            CornerRadius = user ? new CornerRadius(14, 14, 4, 14) : new CornerRadius(14, 14, 14, 4),
            Padding = new Thickness(13),
            Margin = new Thickness(user ? 42 : 0, 0, user ? 0 : 42, 10),
            HorizontalAlignment = user ? HorizontalAlignment.Right : HorizontalAlignment.Left,
            MaxWidth = 450
        };
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock { Text = speaker, FontSize = 9, FontWeight = FontWeights.Bold, Foreground = ThemeBrush(user ? "ThemeMuted" : "ThemeAccent") });
        stack.Children.Add(new TextBlock { Text = message, FontSize = 13, Foreground = ThemeBrush("ThemeTextSecondary"), TextWrapping = TextWrapping.Wrap, LineHeight = 19, Margin = new Thickness(0, 5, 0, 0) });
        bubble.Child = stack;
        ChatStack.Children.Add(bubble);
    }

    private void ThemeBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var selected = (ThemeBox.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Midnight";
        var theme = selected.Split('·')[0].Trim();
        ApplyTheme(theme);
        _settings.Theme = theme;
        SaveSettings();
    }

    private void ApplyTheme(string theme)
    {
        if (!Themes.TryGetValue(theme, out var colors)) return;
        for (var i = 0; i < ThemeBrushKeys.Length; i++)
            Resources[ThemeBrushKeys[i]] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(colors[i]));
        if (SetupParameterPanel is not null) BuildSetupCategory();
    }

    private SolidColorBrush ThemeBrush(string key) => (SolidColorBrush)Resources[key];

    private void StartupBox_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            SetStartup(StartupBox.IsChecked == true);
            _settings.RunOnStartup = StartupBox.IsChecked == true;
            StartupStatus.Text = _settings.RunOnStartup ? "Startup is enabled for this Windows account." : "Startup is off.";
            SaveSettings();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException or InvalidOperationException)
        {
            StartupBox.IsChecked = IsStartupRegistered();
            StartupStatus.Text = "Could not change Windows startup: " + ex.Message;
        }
    }

    private static bool IsStartupRegistered()
    {
        using var key = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run", false);
        return key?.GetValue("ApexEngineer") is string value && !string.IsNullOrWhiteSpace(value);
    }

    private static void SetStartup(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run", true)
            ?? throw new InvalidOperationException("Windows did not allow access to the startup registry key.");
        if (!enabled)
        {
            key.DeleteValue("ApexEngineer", false);
            return;
        }
        var executable = Environment.ProcessPath ?? Process.GetCurrentProcess().MainModule?.FileName
            ?? throw new InvalidOperationException("Could not find the application executable path.");
        key.SetValue("ApexEngineer", $"\"{executable}\"", RegistryValueKind.String);
    }

    private async void CheckUpdate_Click(object sender, RoutedEventArgs e)
    {
        _availableUpdate = null;
        InstallUpdateButton.IsEnabled = false;
        _settings.UpdateManifestUrl = UpdateManifestBox.Text.Trim();
        SaveSettings();
        if (!Uri.TryCreate(_settings.UpdateManifestUrl, UriKind.Absolute, out var manifestUri) || manifestUri.Scheme != Uri.UriSchemeHttps)
        {
            UpdateStatusText.Text = "Enter a valid HTTPS URL for your latest.json manifest.";
            return;
        }
        if (manifestUri.Host.Equals("api.github.com", StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(UpdateGitHubTokenBox.Password))
        {
            UpdateStatusText.Text = "This private feed needs a fine-grained GitHub token with read-only Contents access. Save it above.";
            return;
        }

        CheckUpdateButton.IsEnabled = false;
        UpdateStatusText.Text = "Checking release feed…";
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, manifestUri);
            ConfigureGitHubRequest(request, "application/vnd.github.raw+json");
            using var response = await Http.SendAsync(request);
            if (!response.IsSuccessStatusCode && response.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.NotFound)
            {
                UpdateStatusText.Text = "GitHub denied access. Check the saved token and its read-only Contents permission for this repository.";
                return;
            }
            response.EnsureSuccessStatusCode();
            var manifest = await response.Content.ReadFromJsonAsync<UpdateManifest>();
            if (manifest is null || string.IsNullOrWhiteSpace(manifest.Version) || !Version.TryParse(manifest.Version.TrimStart('v', 'V'), out var latest) || !Version.TryParse(CurrentVersion, out var current))
                throw new InvalidDataException("The release manifest is missing a valid version.");
            if (latest <= current)
            {
                UpdateStatusText.Text = $"You’re up to date · v{CurrentVersion}";
                return;
            }
            if (string.IsNullOrWhiteSpace(manifest.DownloadUrl) || !Uri.TryCreate(manifest.DownloadUrl, UriKind.Absolute, out var downloadUri) || downloadUri.Scheme != Uri.UriSchemeHttps ||
                string.IsNullOrWhiteSpace(manifest.Sha256) || manifest.Sha256.Length != 64 || !manifest.Sha256.All(Uri.IsHexDigit))
            {
                throw new InvalidDataException("The update needs an HTTPS download URL and a 64-character SHA-256 hash.");
            }

            _availableUpdate = manifest;
            InstallUpdateButton.IsEnabled = true;
            UpdateStatusText.Text = $"Update v{manifest.Version.TrimStart('v', 'V')} is ready. {manifest.ReleaseNotes}";
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidDataException or System.Text.Json.JsonException)
        {
            UpdateStatusText.Text = "Update check failed: " + ex.Message;
        }
        finally { CheckUpdateButton.IsEnabled = true; }
    }

    private async void InstallUpdate_Click(object sender, RoutedEventArgs e)
    {
        var manifest = _availableUpdate;
        if (manifest is null) return;
        var target = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(target))
        {
            UpdateStatusText.Text = "Could not locate the running executable.";
            return;
        }

        CheckUpdateButton.IsEnabled = false;
        InstallUpdateButton.IsEnabled = false;
        UpdateStatusText.Text = "Downloading and verifying update…";
        string? package = null;
        try
        {
            var updateFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ApexEngineer", "updates");
            Directory.CreateDirectory(updateFolder);
            package = Path.Combine(updateFolder, "ApexEngineer-" + SanitizeVersion(manifest.Version) + ".exe");
            using var request = new HttpRequestMessage(HttpMethod.Get, manifest.DownloadUrl);
            ConfigureGitHubRequest(request, "application/octet-stream");
            using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
            response.EnsureSuccessStatusCode();
            await using (var source = await response.Content.ReadAsStreamAsync())
            await using (var destination = File.Create(package))
                await source.CopyToAsync(destination);

            await using var verifyStream = File.OpenRead(package);
            var actualHash = Convert.ToHexString(await SHA256.HashDataAsync(verifyStream));
            if (!CryptographicOperations.FixedTimeEquals(Convert.FromHexString(actualHash), Convert.FromHexString(manifest.Sha256)))
                throw new InvalidDataException("The downloaded file did not match the published SHA-256 hash.");

            StartVerifiedUpdater(target, package);
            UpdateStatusText.Text = "Update verified. Restarting Apex Engineer to finish installation…";
            Application.Current.Shutdown();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or UnauthorizedAccessException or InvalidDataException or FormatException or System.ComponentModel.Win32Exception)
        {
            if (package is not null && File.Exists(package)) File.Delete(package);
            UpdateStatusText.Text = "Update install failed: " + ex.Message;
            CheckUpdateButton.IsEnabled = true;
        }
    }

    private static string SanitizeVersion(string version) => string.Concat(version.Where(c => char.IsLetterOrDigit(c) || c is '.' or '-'));

    private void ConfigureGitHubRequest(HttpRequestMessage request, string accept)
    {
        if (!string.Equals(request.RequestUri?.Host, "api.github.com", StringComparison.OrdinalIgnoreCase)) return;
        request.Headers.UserAgent.ParseAdd($"ApexEngineer/{CurrentVersion}");
        var token = UpdateGitHubTokenBox.Password.Trim();
        if (token.Length > 0)
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.Add(new System.Net.Http.Headers.MediaTypeWithQualityHeaderValue(accept));
    }

    private void SaveUpdateGitHubToken_Click(object sender, RoutedEventArgs e)
    {
        var token = UpdateGitHubTokenBox.Password.Trim();
        _settings.UpdateGitHubTokenProtected = token.Length == 0 ? "" : UserSecretProtector.Protect(token);
        SaveSettings();
        UpdateStatusText.Text = token.Length == 0
            ? "No private-repository token is saved."
            : "Private repository access saved encrypted for this Windows account.";
    }

    private static void StartVerifiedUpdater(string target, string package)
    {
        static string B64(string value) => Convert.ToBase64String(Encoding.UTF8.GetBytes(value));
        var script = $$"""
            $ErrorActionPreference = 'Stop'
            $target = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('{{B64(target)}}'))
            $package = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('{{B64(package)}}'))
            $parentId = {{Environment.ProcessId}}
            $parent = Get-Process -Id $parentId -ErrorAction SilentlyContinue
            if ($parent) { $parent.WaitForExit() }
            $stage = $target + '.incoming'
            $backup = $target + '.previous'
            try {
              Copy-Item -LiteralPath $package -Destination $stage -Force
              if (Test-Path -LiteralPath $target) { Move-Item -LiteralPath $target -Destination $backup -Force }
              Move-Item -LiteralPath $stage -Destination $target -Force
              Start-Process -FilePath $target
              Remove-Item -LiteralPath $backup -Force -ErrorAction SilentlyContinue
              Remove-Item -LiteralPath $package -Force -ErrorAction SilentlyContinue
            } catch {
              if ((Test-Path -LiteralPath $backup) -and !(Test-Path -LiteralPath $target)) { Move-Item -LiteralPath $backup -Destination $target -Force }
              throw
            }
            """;
        var start = new ProcessStartInfo("powershell.exe")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden
        };
        start.ArgumentList.Add("-NoProfile");
        start.ArgumentList.Add("-WindowStyle");
        start.ArgumentList.Add("Hidden");
        start.ArgumentList.Add("-EncodedCommand");
        start.ArgumentList.Add(Convert.ToBase64String(Encoding.Unicode.GetBytes(script)));
        if (Process.Start(start) is null) throw new InvalidOperationException("Could not start the update installer.");
    }

    private void SaveSettings()
    {
        try { AppSettingsStore.Save(_settings); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { UpdateStatusText.Text = "Could not save preferences: " + ex.Message; }
    }

    private sealed class UpdateManifest
    {
        [JsonPropertyName("version")] public string Version { get; set; } = "";
        [JsonPropertyName("downloadUrl")] public string DownloadUrl { get; set; } = "";
        [JsonPropertyName("sha256")] public string Sha256 { get; set; } = "";
        [JsonPropertyName("releaseNotes")] public string ReleaseNotes { get; set; } = "";
    }
}

