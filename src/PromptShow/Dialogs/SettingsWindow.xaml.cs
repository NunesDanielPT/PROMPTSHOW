using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Navigation;
using System.Windows.Threading;
using PromptShow.Core;
using PromptShow.Output;

namespace PromptShow.Dialogs
{
    public sealed class SpeedRow
    {
        public string Label { get; set; } = "";
        public double Value { get; set; }
    }

    public sealed class KeyRow : INotifyPropertyChanged
    {
        private string _spec = "";
        public PrompterAction Action { get; set; }
        public string Label { get; set; } = "";
        public string Spec { get => _spec; set { _spec = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Spec))); } }
        public string RecordText => Loc.L("Gravar", "Record");
        public string ResetTip => Loc.L("Repor tecla original", "Restore original key");
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    public sealed class ScreenInfo
    {
        public string DeviceName { get; set; } = "";
        public string Label { get; set; } = "";
        public System.Drawing.Rectangle Bounds { get; set; }
    }

    public partial class SettingsWindow : Window
    {
        private static (string label, int w, int h)[] Resolutions => new[]
        {
            ("1920 × 1080 (16:9)", 1920, 1080),
            ("1280 × 720 (16:9)", 1280, 720),
            ("3840 × 2160 (4K)", 3840, 2160),
            (Loc.L("1080 × 1920 (vertical)", "1080 × 1920 (portrait)"), 1080, 1920),
            (Loc.L("720 × 1280 (vertical)", "720 × 1280 (portrait)"), 720, 1280),
            ("1440 × 1080 (4:3)", 1440, 1080),
        };

        private readonly AppSettings _w;
        private readonly ObservableCollection<SpeedRow> _speeds;
        private readonly ObservableCollection<OutputConfig> _outs;
        private readonly ObservableCollection<KeyRow> _keyRows;
        private List<ScreenInfo> _screens = new();
        private KeyRow? _capturing;
        private Button? _captureButton;
        private bool _suppress;

        public AppSettings? Result { get; private set; }

        public event Action? CheckUpdatesRequested;
        public event Action? IntroRequested;

        private string _originalLang = "pt";
        private bool _langReady;

        private void FillLocalizedLists()
        {
            AspectCombo.ItemsSource = new[] { "16:9", "9:16", "4:3", "3:4", "1:1", "21:9" }
                .Select(a => new KeyValuePair<string, string>(a, a))
                .Append(new KeyValuePair<string, string>("Personalizado", Loc.L("Personalizado", "Custom"))).ToList();
            AspectCombo.SelectedValue = _w.Aspect;
        }

        /// <summary>Language picked in the combo: switch the whole program now (Cancel switches it back).</summary>
        private void Language_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_langReady || LanguageCombo.SelectedValue is not string lang || lang == Loc.Lang) return;
            Loc.Set(lang);
            Loc.Apply(this);
            FillLocalizedLists();
            foreach (var r in _keyRows) r.Label = KeyMap.Label(r.Action);
            for (int i = 0; i < _speeds.Count; i++) _speeds[i].Label = Loc.L($"Velocidade {i + 1}", $"Speed {i + 1}");
            KeysList.Items.Refresh();
            SpeedList.Items.Refresh();
            int res = ResCombo.SelectedIndex;
            ResCombo.ItemsSource = Resolutions.Select(r => r.label).ToList();
            ResCombo.SelectedIndex = res;
            RefreshScreens();
            VersionText.Text = Loc.L("Versão ", "Version ") + UpdateChecker.CurrentVersionText;
            RefreshVoiceStatus();
        }

        private void Intro_Click(object sender, RoutedEventArgs e) => IntroRequested?.Invoke();

        private void RefreshVoiceStatus()
        {
            var lang = VoiceLangCombo.SelectedValue as string ?? _w.VoiceLanguage;
            bool ok = Voice.VoiceInstaller.IsInstalled(lang);
            VoiceStatus.Text = ok
                ? Loc.L($"Instalado ✓  ({Voice.VoiceInstaller.InstalledBytes() / 1048576.0:0} MB em {Voice.VoiceInstaller.Root})", $"Installed ✓  ({Voice.VoiceInstaller.InstalledBytes() / 1048576.0:0} MB in {Voice.VoiceInstaller.Root})")
                : Loc.L("Ainda não instalado. Será descarregado quando ativar e guardar (ou já, com o botão abaixo).", "Not installed yet. It will be downloaded when you enable it and save (or now, with the button below).");
            VoiceInstallButton.Content = ok ? Loc.L("Reinstalar", "Reinstall") : Loc.L("Descarregar agora", "Download now");
            VoiceRemoveButton.IsEnabled = System.IO.Directory.Exists(Voice.VoiceInstaller.Root) && Voice.VoiceInstaller.InstalledBytes() > 0;
        }

        private void VoiceLang_SelectionChanged(object sender, SelectionChangedEventArgs e) { if (IsLoaded) RefreshVoiceStatus(); }

        private void VoiceInstall_Click(object sender, RoutedEventArgs e)
        {
            var lang = VoiceLangCombo.SelectedValue as string ?? _w.VoiceLanguage;
            var w = new VoiceSetupWindow(lang) { Owner = this };
            w.ShowDialog();
            RefreshVoiceStatus();
        }

        private void VoiceRemove_Click(object sender, RoutedEventArgs e)
        {
            if (MessageBox.Show(this, Loc.L("Apagar o motor e os modelos de voz deste computador?", "Delete the voice engine and models from this computer?"), Loc.L("Seguir a voz", "Voice follow"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            try { Voice.VoiceInstaller.Uninstall(); }
            catch (Exception ex) { MessageBox.Show(this, Loc.L("Não foi possível apagar (o motor pode estar em uso; desligue a voz e reinicie o programa).\n\n", "Could not delete (the engine may be in use; turn voice off and restart the program).\n\n") + ex.Message); }
            _w.VoiceEnabled = false;
            DataContext = null;
            DataContext = _w;
            RefreshVoiceStatus();
        }

        private void CheckUpdates_Click(object sender, RoutedEventArgs e) => CheckUpdatesRequested?.Invoke();

        public SettingsWindow(AppSettings current, List<MarkerInfo> markers, bool outputsRunning)
        {
            InitializeComponent();
            Loc.Apply(this);
            _w = current.Clone();
            DataContext = _w;

            DefaultFontCombo.ItemsSource = Fonts.SystemFontFamilies.Select(f => f.Source).Distinct().OrderBy(n => n).ToList();
            DefaultPresetCombo.ItemsSource = Enumerable.Range(1, 9).ToList();
            CountdownCombo.ItemsSource = Enumerable.Range(0, 11).ToList();
            _originalLang = Loc.Lang;
            LanguageCombo.ItemsSource = new[] { new KeyValuePair<string, string>("pt", "Português"), new KeyValuePair<string, string>("en", "English") };
            FillLocalizedLists();
            FpsCombo.ItemsSource = new[] { 24, 25, 30, 50, 60 };
            RotationCombo.ItemsSource = new[] { 0, 90, 180, 270 };
            ResCombo.ItemsSource = Resolutions.Select(r => r.label).ToList();
            DeckLinkModeCombo.ItemsSource = DeckLinkInterop.Modes;
            VoiceLangCombo.ItemsSource = Voice.VoiceInstaller.Models;
            var mics = Voice.VoiceFollower.Devices();
            VoiceDeviceCombo.ItemsSource = mics.Count > 0 ? mics : new List<string> { Loc.L("(nenhum microfone encontrado)", "(no microphone found)") };
            var ips = Remote.RemoteCommandParser.LocalAddresses();
            RemoteUrls.Text = ips.Length == 0 ? $"http://localhost:{_w.HttpPort}" : string.Join("\n", ips.Select(ip => $"http://{ip}:{_w.HttpPort}"));

            _speeds = new ObservableCollection<SpeedRow>(Enumerable.Range(0, 9).Select(i => new SpeedRow { Label = Loc.L($"Velocidade {i + 1}", $"Speed {i + 1}"), Value = _w.SpeedPresets[i] }));
            SpeedList.ItemsSource = _speeds;

            _outs = new ObservableCollection<OutputConfig>(_w.Outputs.Select(o => o.Clone()));
            OutputsList.ItemsSource = _outs;

            _keyRows = new ObservableCollection<KeyRow>(Enum.GetValues(typeof(PrompterAction)).Cast<PrompterAction>().Select(a => new KeyRow
            {
                Action = a,
                Label = KeyMap.Label(a),
                Spec = _w.Keys.TryGetValue(a.ToString(), out var s) ? s : ""
            }));
            KeysList.ItemsSource = _keyRows;
            MarkersKeysList.ItemsSource = markers;

            VersionText.Text = Loc.L("Versão ", "Version ") + UpdateChecker.CurrentVersionText;

            RefreshScreens();
            PreviewKeyDown += OnPreviewKeyDown;

            Categories.SelectedIndex = 0;
            Closed += (_, _) => { if (DialogResult != true) Loc.Set(_originalLang); };
            _langReady = true;
            if (_outs.Count > 0) OutputsList.SelectedIndex = 0;
            else UpdateOutputDetails();
        }

        // ---------------------------------------------------------------- navigation

        private void Categories_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (Categories.SelectedItem is not ListBoxItem item) return;
            var tag = item.Tag as string;
            PanelGeneral.Visibility = tag == "General" ? Visibility.Visible : Visibility.Collapsed;
            PanelPlayback.Visibility = tag == "Playback" ? Visibility.Visible : Visibility.Collapsed;
            PanelPage.Visibility = tag == "Page" ? Visibility.Visible : Visibility.Collapsed;
            PanelOutputs.Visibility = tag == "Outputs" ? Visibility.Visible : Visibility.Collapsed;
            PanelKeys.Visibility = tag == "Keys" ? Visibility.Visible : Visibility.Collapsed;
            PanelRemote.Visibility = tag == "Remote" ? Visibility.Visible : Visibility.Collapsed;
            PanelVoice.Visibility = tag == "Voice" ? Visibility.Visible : Visibility.Collapsed;
            if (tag == "Voice") RefreshVoiceStatus();
            PanelAbout.Visibility = tag == "About" ? Visibility.Visible : Visibility.Collapsed;
        }

        // ---------------------------------------------------------------- general

        private void OpenDataFolder_Click(object sender, RoutedEventArgs e)
        {
            try { Process.Start(new ProcessStartInfo("explorer.exe", SettingsStore.Folder) { UseShellExecute = true }); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message); }
        }

        private void PickColor_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button b || b.Tag is not string prop) return;
            var pi = typeof(AppSettings).GetProperty(prop);
            if (pi == null) return;
            using var cd = new System.Windows.Forms.ColorDialog { FullOpen = true };
            try
            {
                var cur = (Color)ColorConverter.ConvertFromString((string)pi.GetValue(_w)!);
                cd.Color = System.Drawing.Color.FromArgb(cur.R, cur.G, cur.B);
            }
            catch { }
            if (cd.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
            pi.SetValue(_w, $"#{cd.Color.R:X2}{cd.Color.G:X2}{cd.Color.B:X2}");
            DataContext = null;
            DataContext = _w;
        }

        // ---------------------------------------------------------------- outputs

        private void RefreshScreens()
        {
            _screens = System.Windows.Forms.Screen.AllScreens.Select((s, i) => new ScreenInfo
            {
                DeviceName = s.DeviceName,
                Bounds = s.Bounds,
                Label = Loc.L($"Ecrã {i + 1} — {s.Bounds.Width}×{s.Bounds.Height}{(s.Primary ? " (principal)" : "")}", $"Screen {i + 1} — {s.Bounds.Width}×{s.Bounds.Height}{(s.Primary ? " (main)" : "")}")
            }).ToList();
            ScreenCombo.ItemsSource = _screens;
        }

        private OutputConfig? SelectedOutput => OutputsList.SelectedItem as OutputConfig;

        private void OutputsList_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateOutputDetails();

        private void UpdateOutputDetails()
        {
            var o = SelectedOutput;
            OutputDetails.DataContext = o;
            OutputDetails.Visibility = o == null ? Visibility.Collapsed : Visibility.Visible;
            NoOutputText.Visibility = o == null ? Visibility.Visible : Visibility.Collapsed;
            if (o == null) return;
            ScreenSection.Visibility = o.Kind == OutputKind.Screen ? Visibility.Visible : Visibility.Collapsed;
            NdiSection.Visibility = o.Kind == OutputKind.Ndi ? Visibility.Visible : Visibility.Collapsed;
            DeckLinkSection.Visibility = o.Kind == OutputKind.DeckLink ? Visibility.Visible : Visibility.Collapsed;
            bool frameOutput = o.Kind is OutputKind.Ndi or OutputKind.DeckLink;
            RotationRow.Visibility = frameOutput ? Visibility.Collapsed : Visibility.Visible;
            AreaSection.Visibility = frameOutput ? Visibility.Collapsed : Visibility.Visible;

            _suppress = true;
            int idx = Array.FindIndex(Resolutions, r => r.w == o.Width && r.h == o.Height);
            ResCombo.SelectedIndex = idx;
            _suppress = false;
        }

        private void ResCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppress || SelectedOutput is not OutputConfig o || ResCombo.SelectedIndex < 0) return;
            var r = Resolutions[ResCombo.SelectedIndex];
            o.Width = r.w;
            o.Height = r.h;
        }

        private void OutputField_LostFocus(object sender, RoutedEventArgs e)
        {
            var sel = OutputsList.SelectedItem;
            OutputsList.Items.Refresh();
            OutputsList.SelectedItem = sel;
        }

        private void AddScreen_Click(object sender, RoutedEventArgs e)
        {
            var target = System.Windows.Forms.Screen.AllScreens.FirstOrDefault(s => !s.Primary) ?? System.Windows.Forms.Screen.PrimaryScreen;
            AddOutput(new OutputConfig { Name = Loc.L("Ecrã ", "Screen ") + (_outs.Count + 1), Kind = OutputKind.Screen, ScreenDevice = target?.DeviceName ?? "" });
        }

        private void AddWindow_Click(object sender, RoutedEventArgs e) =>
            AddOutput(new OutputConfig { Name = Loc.L("Janela de teste", "Test window"), Kind = OutputKind.Window });

        private void AddNdi_Click(object sender, RoutedEventArgs e)
        {
            var name = "PROMPTSHOW";
            int n = 2;
            while (_outs.Any(o => o.Kind == OutputKind.Ndi && o.NdiName == name)) name = "PROMPTSHOW " + n++;
            AddOutput(new OutputConfig { Name = "NDI " + name, Kind = OutputKind.Ndi, NdiName = name });
        }

        private void AddDeckLink_Click(object sender, RoutedEventArgs e)
        {
            AddOutput(new OutputConfig { Name = "Blackmagic", Kind = OutputKind.DeckLink, DeckLinkMode = "Hp50" });
            RefreshDeckLink_Click(sender, e);
        }

        private async void RefreshDeckLink_Click(object sender, RoutedEventArgs e)
        {
            DeckLinkHint.Text = Loc.L("A procurar placas Blackmagic…", "Looking for Blackmagic cards…");
            var list = await System.Threading.Tasks.Task.Run(() => DeckLinkInterop.ListDevices());
            DeckLinkCombo.ItemsSource = list;
            DeckLinkHint.Text = list.Count == 0
                ? Loc.L("Não encontrei placas Blackmagic com saída. Confirme que o Blackmagic Desktop Video 12+ está instalado e a placa ligada.", "No Blackmagic cards with outputs found. Check that Blackmagic Desktop Video 12+ is installed and the card is connected.")
                : Loc.L($"Encontradas: {string.Join(", ", list)}. Deixe em branco para usar a primeira.", $"Found: {string.Join(", ", list)}. Leave empty to use the first one.");
            if (SelectedOutput is OutputConfig o && string.IsNullOrEmpty(o.DeckLinkDevice) && list.Count > 0)
            {
                o.DeckLinkDevice = list[0];
                OutputDetails.DataContext = null;
                OutputDetails.DataContext = o;
            }
        }

        private void AddOutput(OutputConfig o)
        {
            _outs.Add(o);
            OutputsList.SelectedItem = o;
        }

        private void RemoveOutput_Click(object sender, RoutedEventArgs e)
        {
            if (SelectedOutput is OutputConfig o) _outs.Remove(o);
            if (_outs.Count > 0) OutputsList.SelectedIndex = 0;
            UpdateOutputDetails();
        }

        private void Identify_Click(object sender, RoutedEventArgs e)
        {
            RefreshScreens();
            for (int i = 0; i < _screens.Count; i++)
            {
                var sc = _screens[i];
                var w = new Window
                {
                    WindowStyle = WindowStyle.None,
                    ResizeMode = ResizeMode.NoResize,
                    AllowsTransparency = true,
                    Background = new SolidColorBrush(Color.FromArgb(200, 0, 0, 0)),
                    Topmost = true,
                    ShowInTaskbar = false,
                    ShowActivated = false,
                    Content = new TextBlock
                    {
                        Text = (i + 1).ToString(),
                        FontSize = 260,
                        FontWeight = FontWeights.Bold,
                        Foreground = (Brush)FindResource("AccentBrush"),
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    }
                };
                w.SourceInitialized += (_, _) => OutputWindow.PlaceWindow(w, sc.Bounds, true);
                w.Show();
                var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
                t.Tick += (_, _) => { t.Stop(); w.Close(); };
                t.Start();
            }
        }

        // ---------------------------------------------------------------- keys

        private void CaptureKey_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button b || b.Tag is not KeyRow row) return;
            if (_captureButton != null) _captureButton.Content = Loc.L("Gravar", "Record");
            _capturing = row;
            _captureButton = b;
            b.Content = Loc.L("Carregue…", "Press…");
            Keyboard.Focus(b);
        }

        private void ResetKey_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button b && b.Tag is KeyRow row && KeyMap.Defaults().TryGetValue(row.Action.ToString(), out var d))
                row.Spec = d;
        }

        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (_capturing == null) return;
            var key = KeyMap.RealKey(e);
            if (KeyMap.IsModifierKey(key)) return;
            e.Handled = true;
            if (key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None)
            {
                // Esc cancels capture (to bind Esc itself, type "Escape" in the box)
            }
            else
            {
                _capturing.Spec = new KeySpec(key, Keyboard.Modifiers).ToString();
            }
            if (_captureButton != null) _captureButton.Content = Loc.L("Gravar", "Record");
            _capturing = null;
            _captureButton = null;
        }

        // ---------------------------------------------------------------- save

        private void Link_RequestNavigate(object sender, RequestNavigateEventArgs e)
        {
            try { Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true }); } catch { }
            e.Handled = true;
        }

        private void ResetAll_Click(object sender, RoutedEventArgs e)
        {
            if (MessageBox.Show(this, Loc.L("Repor TODAS as definições de origem (incluindo saídas e teclas)?", "Restore ALL default settings (including outputs and keys)?"), Loc.L("Repor predefinições", "Restore defaults"),
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            var d = new AppSettings();
            d.Validate();
            Result = d;
            DialogResult = true;
        }

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            // validate keys
            var map = new Dictionary<string, string>();
            var used = new Dictionary<KeySpec, string>();
            foreach (var row in _keyRows)
            {
                var spec = (row.Spec ?? "").Trim();
                foreach (var part in spec.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    if (!KeySpec.TryParse(part, out var k))
                    {
                        Fail(Loc.L($"Tecla inválida em \"{row.Label}\": {part}", $"Invalid key in \"{row.Label}\": {part}"));
                        return;
                    }
                    if (used.TryGetValue(k, out var other))
                    {
                        Fail(Loc.L($"A tecla {k.Friendly()} está em \"{other}\" e em \"{row.Label}\".", $"The key {k.Friendly()} is used in both \"{other}\" and \"{row.Label}\"."));
                        return;
                    }
                    used[k] = row.Label;
                }
                map[row.Action.ToString()] = spec;
            }

            _w.Keys = map;
            _w.SpeedPresets = _speeds.Select(s => s.Value).ToList();
            _w.Outputs = _outs.ToList();
            _w.Validate();
            Result = _w;
            DialogResult = true;
        }

        private void Fail(string msg)
        {
            Categories.SelectedItem = Categories.Items.OfType<ListBoxItem>().FirstOrDefault(i => i.Tag as string == "Keys");
            MessageBox.Show(this, msg, Loc.L("Teclas", "Keys"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
