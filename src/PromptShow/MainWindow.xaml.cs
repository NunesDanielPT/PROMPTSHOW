using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using PromptShow.Controllers;
using PromptShow.Core;
using PromptShow.Dialogs;
using PromptShow.Engine;
using PromptShow.Output;
using PromptShow.Remote;
using PromptShow.Voice;

namespace PromptShow
{
    public partial class MainWindow : Window, IRemoteTarget
    {
        private static readonly string[] MarkerPalette = { "#FF4D6D", "#FFB020", "#3DDC84", "#3DA9FC", "#B57BFF", "#FF7A45", "#2EC4B6", "#F15BB5" };

        private AppSettings _s;
        private Dictionary<PrompterAction, List<KeySpec>> _keys;
        private readonly PrompterEngine _engine = new();
        private readonly PrompterSurface _preview = new();
        private readonly OutputManager _outputs;
        private readonly ObservableCollection<MarkerInfo> _markers = new();

        private readonly DispatcherTimer _syncTimer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(350) };
        private readonly DispatcherTimer _normalizeTimer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(700) };
        private readonly DispatcherTimer _uiTimer = new(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(100) };
        private readonly DispatcherTimer _autosaveTimer = new(DispatcherPriority.Background);
        private readonly DispatcherTimer _statusTimer = new() { Interval = TimeSpan.FromSeconds(7) };

        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private double _lastTick;
        private TimeSpan _lastRenderTime;
        private double _countdown;
        private double _elapsedSeconds;
        private int _uiCounter;

        private string? _filePath;
        private bool _dirty, _live, _blackout;
        private bool _suppressUi, _loadingDoc, _normalizing, _syncPending, _ignoreMarkerSelection;
        private Brush _lastTextColor = new SolidColorBrush(Color.FromRgb(0xFF, 0xB0, 0x20));
        private Brush _lastHighlight = new SolidColorBrush(Color.FromRgb(0x6E, 0x3A, 0xFF));
        private readonly List<Button> _presetButtons = new();
        private readonly HttpControlServer _http;
        private readonly OscServer _osc;
        private readonly ControllerHub _hub;
        private volatile string _stateJson = "{}";
        private readonly VoiceFollower _voice = new();
        private readonly ScriptAligner _aligner = new();
        private TextPointer[] _wordPtrs = Array.Empty<TextPointer>();
        private string[] _wordRaw = Array.Empty<string>();
        private double[] _wordY = Array.Empty<double>();
        private bool _voiceOn;
        private double? _voiceTarget;
        private double _voiceLevel;
        private DateTime _lastHeard;

        public MainWindow()
        {
            _s = SettingsStore.Load();
            Loc.Set(_s.Language);
            InitializeComponent();
            Loc.Apply(this);
            Loc.Changed += () => Dispatcher.BeginInvoke(new Action(OnLanguageChanged));
            Application.Current.ShutdownMode = ShutdownMode.OnMainWindowClose;

            _keys = KeyMap.Build(_s.Keys);
            _outputs = new OutputManager(_preview, e => HandleKey(e, true));
            _http = new HttpControlServer(this);
            _osc = new OscServer(this);
            _hub = new ControllerHub(Dispatcher);

            PreviewHost.Content = _preview;
            MarkersList.ItemsSource = _markers;
            _markers.CollectionChanged += (_, _) => NoMarkersText.Visibility = _markers.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            SetupCombos();
            BuildPresetButtons();

            _syncTimer.Tick += (_, _) => { _syncTimer.Stop(); SyncDocument(); };
            _normalizeTimer.Tick += (_, _) => { _normalizeTimer.Stop(); NormalizeMarkers(); };
            _uiTimer.Tick += (_, _) => UpdateInfo();
            _autosaveTimer.Tick += (_, _) => Autosave();
            _statusTimer.Tick += (_, _) => { _statusTimer.Stop(); StatusText.Text = ""; };

            Editor.TextChanged += Editor_TextChanged;
            Editor.SelectionChanged += (_, _) => UpdateFormatState();
            DataObject.AddPastingHandler(Editor, OnPasting);
            Editor.PreviewDragOver += Editor_PreviewDragOver;
            Editor.PreviewDrop += Editor_PreviewDrop;

            PreviewKeyDown += (_, e) => HandleKey(e, false);
            CompositionTarget.Rendering += OnRendering;
            _engine.ReachedEnd += () => ShowStatus(Loc.L("Fim do guião.", "End of script."));

            Loaded += OnLoaded;
            Closing += OnClosing;

            _engine.TargetSpeed = _s.SpeedForPreset(_s.DefaultPreset);
            ApplySettings();
        }

        // =====================================================================
        //  Startup / shutdown
        // =====================================================================

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            bool crashed = File.Exists(ProjectFile.LockPath);
            try { File.WriteAllText(ProjectFile.LockPath, Environment.ProcessId.ToString()); } catch { }

            bool loaded = false;
            if (crashed && File.Exists(ProjectFile.AutosavePath))
            {
                var r = MessageBox.Show(this,
                    Loc.L("O PROMPTSHOW não foi fechado corretamente da última vez.\n\nQuer recuperar o último guião guardado automaticamente?", "PROMPTSHOW was not closed properly last time.\n\nDo you want to recover the last autosaved script?"),
                    Loc.L("Recuperar guião", "Recover script"), MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (r == MessageBoxResult.Yes)
                {
                    try { LoadProject(ProjectFile.AutosavePath, true); loaded = true; ShowStatus(Loc.L("Guião recuperado.", "Script recovered.")); }
                    catch (Exception ex) { ShowError(Loc.L("Não foi possível recuperar", "Could not recover"), ex); }
                }
            }

            var args = Environment.GetCommandLineArgs();
            if (!loaded && args.Length > 1 && File.Exists(args[1]))
            {
                try
                {
                    if (args[1].EndsWith(ProjectFile.Extension, StringComparison.OrdinalIgnoreCase)) LoadProject(args[1]);
                    else ImportFile(args[1], replace: true);
                    loaded = true;
                }
                catch (Exception ex) { ShowError(Loc.L("Não foi possível abrir o ficheiro", "Could not open the file"), ex); }
            }

            if (!loaded) LoadDocument(WelcomeDocument(), Array.Empty<MarkerInfo>());

            _uiTimer.Start();
            _autosaveTimer.Start();
            Editor.Focus();

            if (!_s.IntroSeen)
                Dispatcher.BeginInvoke(new Action(ShowIntro), DispatcherPriority.ApplicationIdle);
            else if (_s.CheckUpdatesOnStart)
                Dispatcher.BeginInvoke(new Action(() => _ = CheckUpdatesAsync(false)), DispatcherPriority.ApplicationIdle);

            _voice.Heard += (w, f) => Dispatcher.BeginInvoke(new Action(() => OnHeard(w, f)));
            _voice.Level += l => _voiceLevel = Math.Max(_voiceLevel * 0.8, l);
        }

        // =====================================================================
        //  Updates
        // =====================================================================

        private bool _updating;

        public async System.Threading.Tasks.Task CheckUpdatesAsync(bool manual)
        {
            if (_updating) return;
            var info = await UpdateChecker.CheckAsync();
            if (info == null)
            {
                if (manual)
                    MessageBox.Show(this, Loc.L($"Já tem a versão mais recente ({UpdateChecker.CurrentVersionText}).", $"You already have the latest version ({UpdateChecker.CurrentVersionText})."), "PROMPTSHOW",
                        MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            // never interrupt a live show with a dialog
            if (!manual && (_live || _outputs.Running || _engine.IsPlaying))
            {
                ShowStatus(Loc.L($"Há uma atualização disponível: {info.Tag} (Definições › Sobre › Procurar atualizações).", $"An update is available: {info.Tag} (Settings › About › Check for updates)."), true);
                return;
            }
            if (!manual && _s.SkippedUpdate == info.Tag) return;

            var notes = string.IsNullOrWhiteSpace(info.Notes) ? "" :
                Loc.L("\n\nNovidades:\n", "\n\nWhat's new:\n") + (info.Notes.Length > 600 ? info.Notes.Substring(0, 600) + "…" : info.Notes);
            var r = MessageBox.Show(this,
                Loc.L($"Está disponível o PROMPTSHOW {info.Tag} (tem a {UpdateChecker.CurrentVersionText}).{notes}\n\n", $"PROMPTSHOW {info.Tag} is available (you have {UpdateChecker.CurrentVersionText}).{notes}\n\n") +
                Loc.L("Quer atualizar agora?\n\nSim = descarregar e instalar (o programa reabre sozinho)\nNão = agora não\nCancelar = não perguntar por esta versão", "Update now?\n\nYes = download and install (the program reopens by itself)\nNo = not now\nCancel = don't ask again for this version"),
                Loc.L("Atualização disponível", "Update available"), MessageBoxButton.YesNoCancel, MessageBoxImage.Information);

            if (r == MessageBoxResult.Cancel) { _s.SkippedUpdate = info.Tag; SettingsStore.Save(_s); return; }
            if (r != MessageBoxResult.Yes) return;
            if (!ConfirmDiscard()) return;

            _updating = true;
            try
            {
                ShowStatus(Loc.L("A descarregar a atualização…", "Downloading the update…"));
                bool launched = await UpdateChecker.DownloadAndRunAsync(info,
                    new Progress<double>(p => StatusText.Text = Loc.L($"A descarregar a atualização… {p:P0}", $"Downloading the update… {p:P0}")));
                if (launched)
                {
                    _dirty = false;
                    _outputs.Stop();
                    SettingsStore.Save(_s);
                    try { File.Delete(ProjectFile.LockPath); } catch { }
                    Application.Current.Shutdown();
                }
            }
            catch (Exception ex)
            {
                ShowError(Loc.L("A atualização falhou", "The update failed"), ex);
            }
            finally { _updating = false; }
        }

        private void OnClosing(object? sender, CancelEventArgs e)
        {
            if (_live && _engine.IsPlaying && _s.ConfirmExit)
            {
                if (MessageBox.Show(this, Loc.L("O teleponto está AO VIVO e a andar. Quer mesmo sair?", "The prompter is LIVE and running. Do you really want to quit?"), "PROMPTSHOW",
                        MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                {
                    e.Cancel = true;
                    return;
                }
            }
            if (!ConfirmDiscard()) { e.Cancel = true; return; }

            CompositionTarget.Rendering -= OnRendering;
            _outputs.Stop();
            _http.Stop();
            _osc.Stop();
            _voice.Stop();
            _hub.Dispose();
            SettingsStore.Save(_s);
            try { File.Delete(ProjectFile.LockPath); } catch { }
        }

        // =====================================================================
        //  Settings
        // =====================================================================

        private void ApplySettings()
        {
            _s.Validate();
            _keys = KeyMap.Build(_s.Keys);
            _engine.Acceleration = _s.Acceleration;
            _engine.StopAtEnd = _s.StopAtEnd;
            _preview.ApplySettings(_s);
            AspectText.Text = $"{_s.Aspect}  ·  {_s.PageWidth:0}×{_s.PageHeight:0}";

            var bg = PrompterSurface.ParseBrush(_s.BackgroundColor, Brushes.Black);
            Editor.Background = bg;
            EditorHost.Background = bg;
            _autosaveTimer.Interval = TimeSpan.FromSeconds(_s.AutosaveSeconds);
            ApplyRemote();
            _hub.Apply(_s);

            for (int i = 0; i < _presetButtons.Count; i++)
                _presetButtons[i].ToolTip = Loc.L($"Velocidade {i + 1}: {_s.SpeedForPreset(i + 1):0} px/s  (tecla {i + 1} ou Num {i + 1})", $"Speed {i + 1}: {_s.SpeedForPreset(i + 1):0} px/s  (key {i + 1} or Num {i + 1})");

            if (Editor.Document != null && IsLoaded)
            {
                ApplyEditorLayout();
                SyncDocument();
                _outputs.ApplySettings(_s, CloneForOutput, _engine.Position);
            }
        }

        private void Controllers_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new ControllersWindow(_s, _hub) { Owner = this };
            dlg.Applied += () =>
            {
                SettingsStore.Save(_s);
                ApplySettings();
                ShowStatus(Loc.L("Controladores atualizados.", "Controllers updated."));
            };
            dlg.ShowDialog();
        }

        private void Settings_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new SettingsWindow(_s, _markers.ToList(), _outputs.Running) { Owner = this };
            dlg.CheckUpdatesRequested += () => _ = CheckUpdatesAsync(true);
            dlg.IntroRequested += () => { dlg.Close(); Dispatcher.BeginInvoke(new Action(ShowIntro)); };
            if (dlg.ShowDialog() == true && dlg.Result != null)
            {
                bool wasVoice = _s.VoiceEnabled, oldLang = _s.VoiceLanguage != dlg.Result.VoiceLanguage, oldDev = _s.VoiceDevice != dlg.Result.VoiceDevice;
                _s = dlg.Result;
                Loc.Set(_s.Language);
                SettingsStore.Save(_s);
                ApplySettings();
                ShowStatus(Loc.L("Definições aplicadas.", "Settings applied."));
                if (!_s.VoiceEnabled && _voiceOn) SetVoice(false);
                else if (_s.VoiceEnabled && !VoiceInstaller.IsInstalled(_s.VoiceLanguage)) Dispatcher.BeginInvoke(new Action(() => EnsureVoiceInstalled()));
                else if (_voiceOn && (oldLang || oldDev)) { SetVoice(false); SetVoice(true); }
                else if (_s.VoiceEnabled && !wasVoice) ShowStatus(Loc.L("Seguir a voz ativado: carregue em F7 (ou no botão VOZ) para ligar.", "Voice follow enabled: press F7 (or the VOICE button) to turn it on."));
            }
        }

        // =====================================================================
        //  Rendering loop
        // =====================================================================

        private void OnRendering(object? sender, EventArgs e)
        {
            if (e is RenderingEventArgs re)
            {
                if (re.RenderingTime == _lastRenderTime) return;
                _lastRenderTime = re.RenderingTime;
            }
            double now = _clock.Elapsed.TotalSeconds;
            double dt = now - _lastTick;
            _lastTick = now;

            if (_countdown > 0)
            {
                _countdown -= dt;
                if (_countdown <= 0)
                {
                    _countdown = 0;
                    _preview.ShowCountdown(null);
                    _engine.IsPlaying = true;
                }
                else _preview.ShowCountdown((int)Math.Ceiling(_countdown));
            }

            try { _hub.Tick(dt, _s, _engine, ExecuteRemote); }
            catch (Exception ex) { Log.Error("Controllers", ex); }

            if (_voiceOn && _voiceTarget.HasValue)
            {
                double diff = _voiceTarget.Value - _engine.Position;
                if (Math.Abs(diff) > 0.3) _engine.JumpTo(_engine.Position + diff * Math.Min(1, dt * _s.VoiceSmoothing));
            }

            _engine.Tick(dt);
            if (_engine.IsPlaying) _elapsedSeconds += Math.Min(dt, 0.1);
            _preview.SetPosition(_engine.Position);
            _outputs.Tick(_engine.Position, _engine.Direction, _blackout);
        }

        private void UpdateInfo()
        {
            _suppressUi = true;
            try
            {
                bool playing = _engine.IsPlaying || _countdown > 0;
                PlayGlyph.Text = playing ? "\uE769" : "\uE768";
                string dir = _engine.Direction < 0 ? "◀ " : "";
                SpeedText.Text = $"{dir}{_engine.TargetSpeed:0} px/s";
                if (Math.Abs(SpeedSlider.Value - _engine.TargetSpeed) > 0.5) SpeedSlider.Value = Math.Min(SpeedSlider.Maximum, _engine.TargetSpeed);

                PositionSlider.Maximum = Math.Max(1, _engine.MaxPosition);
                if (!PositionSlider.IsMouseCaptureWithin) PositionSlider.Value = _engine.Position;
                ProgressText.Text = $"{_engine.Progress * 100:0}%";

                ElapsedText.Text = FormatTime(_elapsedSeconds);
                RemainingText.Text = _engine.TargetSpeed > 0.5
                    ? FormatTime((_engine.MaxPosition - _engine.Position) / _engine.TargetSpeed)
                    : "--:--";
                ClockText.Text = DateTime.Now.ToString("HH:mm:ss");

                for (int i = 0; i < _presetButtons.Count; i++)
                {
                    bool on = Math.Abs(_s.SpeedForPreset(i + 1) - _engine.TargetSpeed) < 0.5;
                    _presetButtons[i].Background = on ? (Brush)FindResource("Accent2Brush") : (Brush)FindResource("Panel2Brush");
                    _presetButtons[i].Foreground = on ? Brushes.Black : (Brush)FindResource("TextBrush");
                }

                if (_voiceOn)
                {
                    VoiceLevel.Width = Math.Clamp(_voiceLevel * 1.6, 0, 1) * 40;
                    _voiceLevel *= 0.85;
                    if (_voice.Error != null) VoiceText.Text = _voice.Error;
                    else if ((DateTime.Now - _lastHeard).TotalSeconds > 4 && _lastHeard != default) VoiceText.Text = Loc.L("à espera da voz…", "waiting for the voice…");
                }
                if (_uiCounter % 3 == 0) _stateJson = BuildStateJson();

                if (++_uiCounter % 5 == 0)
                {
                    OutputsText.Text = _outputs.StatusText + (_blackout ? Loc.L("   ·   ECRÃ NEGRO", "   ·   BLACKOUT") : "");
                    OutputsText.Foreground = _outputs.Running && !_outputs.AllOk ? (Brush)FindResource("Accent2Brush") : (Brush)FindResource("MutedBrush");
                    OutputsToggle.IsChecked = _outputs.Running;
                    OutputsText.ToolTip = RemoteStatus;
                }
            }
            finally { _suppressUi = false; }
        }

        private static string FormatTime(double seconds)
        {
            if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0) seconds = 0;
            var t = TimeSpan.FromSeconds(seconds);
            return t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"mm\:ss");
        }

        // =====================================================================
        //  Keyboard
        // =====================================================================

        /// <summary>Handles keys from the main window and from output windows.</summary>
        public void HandleKey(KeyEventArgs e, bool fromOutput)
        {
            var key = KeyMap.RealKey(e);
            var mods = Keyboard.Modifiers;
            if (KeyMap.IsModifierKey(key)) return;

            if (!fromOutput && HandleAppShortcut(key, mods)) { e.Handled = true; return; }

            foreach (var kv in _keys)
            {
                if (KeyMap.IsGlobal(kv.Key) && kv.Value.Any(k => k.Matches(key, mods)))
                {
                    Execute(kv.Key);
                    e.Handled = true;
                    return;
                }
            }

            if (!_live && !fromOutput && IsTextInputFocused()) return;

            if (mods.HasFlag(ModifierKeys.Shift))
            {
                foreach (var m in _markers)
                {
                    if (KeySpec.TryParse(m.Key, out var k) && k.Matches(key, mods))
                    {
                        JumpToMarker(m);
                        e.Handled = true;
                        return;
                    }
                }
            }

            foreach (var kv in _keys)
            {
                if (!KeyMap.IsGlobal(kv.Key) && kv.Value.Any(k => k.Matches(key, mods)))
                {
                    Execute(kv.Key);
                    e.Handled = true;
                    return;
                }
            }
        }

        private static bool IsTextInputFocused()
        {
            var f = Keyboard.FocusedElement;
            return f is TextBoxBase || f is PasswordBox;
        }

        private bool HandleAppShortcut(Key key, ModifierKeys mods)
        {
            if (mods == ModifierKeys.Control)
            {
                switch (key)
                {
                    case Key.N: New_Click(this, new RoutedEventArgs()); return true;
                    case Key.O: Open_Click(this, new RoutedEventArgs()); return true;
                    case Key.S: Save(); return true;
                    case Key.K: AddMarker_Click(this, new RoutedEventArgs()); return true;
                    case Key.M: Note_Click(this, new RoutedEventArgs()); return true;
                    case Key.F: case Key.H: Find_Click(this, new RoutedEventArgs()); return true;
                    case Key.OemOpenBrackets: FontSmaller_Click(this, new RoutedEventArgs()); return true;
                    case Key.OemCloseBrackets: FontBigger_Click(this, new RoutedEventArgs()); return true;
                }
            }
            else if (mods == (ModifierKeys.Control | ModifierKeys.Shift) && key == Key.S)
            {
                SaveAs();
                return true;
            }
            return false;
        }

        private void Execute(PrompterAction a)
        {
            if (_voiceOn && a is PrompterAction.PlayPause or PrompterAction.Forward or PrompterAction.Reverse)
            {
                SetVoice(false);
                ShowStatus(Loc.L("Voz desligada: passou para controlo manual.", "Voice off: back to manual control."));
            }
            switch (a)
            {
                case PrompterAction.PlayPause: TogglePlay(); break;
                case PrompterAction.Forward:
                    _engine.SetDirection(1);
                    if (!_engine.IsPlaying && _countdown <= 0) StartPlay(false);
                    break;
                case PrompterAction.Reverse:
                    _engine.SetDirection(-1);
                    if (!_engine.IsPlaying && _countdown <= 0) StartPlay(false);
                    break;
                case PrompterAction.SpeedUp: SetSpeed(_engine.TargetSpeed + _s.FineStep); break;
                case PrompterAction.SpeedDown: SetSpeed(_engine.TargetSpeed - _s.FineStep); break;
                case PrompterAction.NudgeBack: _engine.Nudge(-_s.LineStep); break;
                case PrompterAction.NudgeForward: _engine.Nudge(_s.LineStep); break;
                case PrompterAction.ScreenBack: _engine.Nudge(-_s.PageHeight * 0.6); break;
                case PrompterAction.ScreenForward: _engine.Nudge(_s.PageHeight * 0.6); break;
                case PrompterAction.GoToStart: _engine.JumpTo(0); _elapsedSeconds = 0; break;
                case PrompterAction.GoToEnd: _engine.JumpTo(_engine.MaxPosition); break;
                case PrompterAction.PrevMarker: JumpRelativeMarker(-1); break;
                case PrompterAction.NextMarker: JumpRelativeMarker(1); break;
                case PrompterAction.JumpToCursor: JumpToCursor(); break;
                case PrompterAction.Blackout: SetBlackout(!_blackout); break;
                case PrompterAction.ToggleLive: SetLive(!_live); break;
                case PrompterAction.ExitLive: if (_live) SetLive(false); break;
                case PrompterAction.ToggleOutputs: SetOutputs(!_outputs.Running); break;
                case PrompterAction.ToggleVoice: SetVoice(!_voiceOn); break;
                default:
                    if (a >= PrompterAction.Speed1 && a <= PrompterAction.Speed9)
                        SetSpeed(_s.SpeedForPreset(a - PrompterAction.Speed1 + 1));
                    break;
            }
            if (_voiceOn && a is PrompterAction.GoToStart or PrompterAction.GoToEnd or PrompterAction.JumpToCursor
                    or PrompterAction.ScreenBack or PrompterAction.ScreenForward or PrompterAction.NudgeBack or PrompterAction.NudgeForward)
                Dispatcher.BeginInvoke(new Action(ResyncAligner), DispatcherPriority.Background);
        }

        // =====================================================================
        //  Transport
        // =====================================================================

        private void TogglePlay()
        {
            if (_countdown > 0)
            {
                _countdown = 0;
                _preview.ShowCountdown(null);
                return;
            }
            if (_engine.IsPlaying) _engine.IsPlaying = false;
            else StartPlay(true);
        }

        private void StartPlay(bool allowCountdown)
        {
            FlushSync();
            if (_engine.TargetSpeed < 1) SetSpeed(_s.SpeedForPreset(_s.DefaultPreset));
            if (allowCountdown && _s.CountdownSeconds > 0 && _engine.Position < 1 && _engine.Direction > 0)
                _countdown = _s.CountdownSeconds;
            else
                _engine.IsPlaying = true;
        }

        private void SetBlackout(bool on)
        {
            _blackout = on;
            _preview.SetBlackout(on);
            ShowStatus(on ? Loc.L("Ecrã negro ATIVO (B para mostrar o texto).", "Blackout ON (B to show the text).") : Loc.L("Texto visível.", "Text visible."));
        }

        private void SetSpeed(double v)
        {
            _engine.TargetSpeed = Math.Clamp(v, 0, 2000);
        }

        private void SetLive(bool on)
        {
            _live = on;
            LiveToggle.IsChecked = on;
            Editor.IsReadOnly = on;
            LiveBanner.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            Header.Background = on ? new SolidColorBrush(Color.FromRgb(0x3A, 0x10, 0x16)) : (Brush)FindResource("PanelBrush");
            if (on)
            {
                FlushSync();
                PreviewBorder.Focus();
                Keyboard.Focus(PreviewBorder);
                ShowStatus(Loc.L("AO VIVO: Espaço = play/pausa · 1–9 = velocidades · ← → = trás/frente · Shift+tecla = chave · Esc = sair", "LIVE: Space = play/pause · 1–9 = speeds · ← → = back/forward · Shift+key = jump key · Esc = leave"));
            }
            else
            {
                Editor.Focus();
                ShowStatus(Loc.L("Modo de edição.", "Edit mode."));
            }
        }

        private void SetOutputs(bool on)
        {
            FlushSync();
            if (on)
            {
                _outputs.Start(_s, CloneForOutput, _engine.Position);
                Activate();
                if (_live) Keyboard.Focus(PreviewBorder);
            }
            else _outputs.Stop();
            OutputsToggle.IsChecked = _outputs.Running;
            OutputsText.Text = _outputs.StatusText;
        }

        private void Play_Click(object sender, RoutedEventArgs e) => TogglePlay();
        private void Forward_Click(object sender, RoutedEventArgs e) => Execute(PrompterAction.Forward);
        private void Reverse_Click(object sender, RoutedEventArgs e) => Execute(PrompterAction.Reverse);
        private void GoStart_Click(object sender, RoutedEventArgs e) => Execute(PrompterAction.GoToStart);
        private void GoEnd_Click(object sender, RoutedEventArgs e) => Execute(PrompterAction.GoToEnd);
        private void FromCursor_Click(object sender, RoutedEventArgs e) => JumpToCursor();
        private void LiveToggle_Click(object sender, RoutedEventArgs e) => SetLive(LiveToggle.IsChecked == true);
        private void OutputsToggle_Click(object sender, RoutedEventArgs e) => SetOutputs(OutputsToggle.IsChecked == true);

        private void SpeedSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_suppressUi || !IsLoaded) return;
            SetSpeed(e.NewValue);
        }

        private void PositionSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_suppressUi || !IsLoaded) return;
            _engine.JumpTo(e.NewValue);
        }

        private void Preview_MouseDown(object sender, MouseButtonEventArgs e)
        {
            PreviewBorder.Focus();
            Keyboard.Focus(PreviewBorder);
        }

        private void Preview_MouseWheel(object sender, MouseWheelEventArgs e)
        {
            _engine.Nudge(-e.Delta / 120.0 * _s.LineStep);
            e.Handled = true;
        }

        private void BuildPresetButtons()
        {
            for (int i = 1; i <= 9; i++)
            {
                int n = i;
                var b = new Button { Content = n.ToString(), Margin = new Thickness(2), Padding = new Thickness(0, 4, 0, 4), FontWeight = FontWeights.SemiBold };
                b.Click += (_, _) => SetSpeed(_s.SpeedForPreset(n));
                _presetButtons.Add(b);
                PresetGrid.Children.Add(b);
            }
        }

        // =====================================================================
        //  Document sync (editor → prompter)
        // =====================================================================

        private FlowDocument CloneForOutput() => DocUtil.Clone(Editor.Document);

        private void SyncDocument()
        {
            _syncPending = false;
            try
            {
                var clone = DocUtil.Clone(Editor.Document);
                _preview.SetDocument(clone);
                _preview.UpdateLayout();
                _engine.MaxPosition = _preview.DocumentHeight;
                _engine.JumpTo(Math.Min(_engine.Position, _engine.MaxPosition));
                _outputs.SetDocument(CloneForOutput, _s, _engine.Position);
                UpdateWordCount();
                if (_voiceOn) RebuildVoiceWords(true);
            }
            catch (Exception ex)
            {
                Log.Error("SyncDocument", ex);
                ShowStatus(Loc.L("Não foi possível atualizar o teleponto (ver log).", "Could not update the prompter (see log)."), true);
            }
        }

        private void FlushSync()
        {
            if (_syncPending)
            {
                _syncTimer.Stop();
                SyncDocument();
            }
        }

        private void Editor_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_loadingDoc) return;
            MarkDirty();
            _syncPending = true;
            _syncTimer.Stop();
            _syncTimer.Start();
            if (!_normalizing)
            {
                _normalizeTimer.Stop();
                _normalizeTimer.Start();
            }
        }

        private void UpdateWordCount()
        {
            int words = DocUtil.WordCount(_preview.View.Document);
            double minutes = words / (double)Math.Max(1, _s.WordsPerMinute);
            WordsText.Text = Loc.L($"{words} palavras  ·  ~{FormatTime(minutes * 60)} de leitura", $"{words} words  ·  ~{FormatTime(minutes * 60)} reading time");
        }

        // =====================================================================
        //  Editor layout (WYSIWYG line breaks)
        // =====================================================================

        private void SetupCombos()
        {
            _suppressUi = true;
            FontCombo.ItemsSource = Fonts.SystemFontFamilies.Select(f => f.Source).Distinct().OrderBy(n => n).ToList();
            SizeCombo.ItemsSource = new[] { 24, 32, 40, 48, 56, 64, 72, 80, 96, 110, 128, 150, 180, 220 }.Select(x => x.ToString()).ToList();
            FillLocalizedCombos();
            ZoomCombo.SelectedIndex = _s.EditorFitToPage ? 0 : 1;
            _suppressUi = false;
        }

        private void FillLocalizedCombos()
        {
            bool old = _suppressUi;
            _suppressUi = true;
            int zoom = ZoomCombo.SelectedIndex;
            LineSpacingCombo.ItemsSource = Loc.En
                ? new[] { "Lines 1.0", "Lines 1.15", "Lines 1.5", "Lines 2.0", "Lines 2.5" }
                : new[] { "Linhas 1,0", "Linhas 1,15", "Linhas 1,5", "Linhas 2,0", "Linhas 2,5" };
            ParaSpacingCombo.ItemsSource = Loc.En
                ? new[] { "Paragraph 0", "Paragraph S", "Paragraph M", "Paragraph L" }
                : new[] { "Parágrafo 0", "Parágrafo P", "Parágrafo M", "Parágrafo G" };
            ZoomCombo.ItemsSource = Loc.En
                ? new[] { "Fit to prompter", "Free 50%", "Free 75%", "Free 100%" }
                : new[] { "Ajustar ao teleponto", "Livre 50%", "Livre 75%", "Livre 100%" };
            if (zoom >= 0) ZoomCombo.SelectedIndex = zoom;
            _suppressUi = old;
        }

        /// <summary>Language switched (Settings): translate this window in place and refresh texts built in code.</summary>
        private void OnLanguageChanged()
        {
            Loc.Apply(this);
            FillLocalizedCombos();
            UpdateTitle();
            UpdateWordCount();
            for (int i = 0; i < _presetButtons.Count; i++)
                _presetButtons[i].ToolTip = Loc.L($"Velocidade {i + 1}: {_s.SpeedForPreset(i + 1):0} px/s  (tecla {i + 1} ou Num {i + 1})",
                                                  $"Speed {i + 1}: {_s.SpeedForPreset(i + 1):0} px/s  (key {i + 1} or Num {i + 1})");
            foreach (var m in _markers) m.Name = m.Name; // refresh "(paragraph deleted)" text
            OutputsText.Text = _outputs.StatusText;
            if (_live) LiveBanner.Visibility = Visibility.Visible;
        }

        private void EditorHost_SizeChanged(object sender, SizeChangedEventArgs e) => ApplyEditorLayout();

        private void Zoom_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressUi) return;
            _s.EditorFitToPage = ZoomCombo.SelectedIndex == 0;
            ApplyEditorLayout();
        }

        private void ApplyEditorLayout()
        {
            if (Editor.Document == null || EditorHost.ActualWidth <= 0 || EditorHost.ActualHeight <= 0) return;
            bool wasLoading = _loadingDoc;
            _loadingDoc = true;
            try
            {
                double hostW = EditorHost.ActualWidth, hostH = EditorHost.ActualHeight;
                double scale;
                if (ZoomCombo.SelectedIndex <= 0)
                {
                    double contentW = _s.PageWidth * (1 - 2 * _s.MarginPercent / 100.0) / _s.TextScale;
                    Editor.Document.PageWidth = contentW;
                    double rtbW = contentW + Editor.Padding.Left + Editor.Padding.Right + SystemParameters.VerticalScrollBarWidth + 6;
                    scale = Math.Max(0.08, (hostW - 4) / rtbW);
                    Editor.Width = rtbW;
                }
                else
                {
                    Editor.Document.ClearValue(FlowDocument.PageWidthProperty);
                    scale = ZoomCombo.SelectedIndex switch { 1 => 0.5, 2 => 0.75, _ => 1.0 };
                    Editor.Width = hostW / scale;
                }
                Editor.Height = hostH / scale;
                Editor.LayoutTransform = new ScaleTransform(scale, scale);
            }
            finally { _loadingDoc = wasLoading; }
        }

        // =====================================================================
        //  Formatting
        // =====================================================================

        private void UpdateFormatState()
        {
            _suppressUi = true;
            try
            {
                var ff = Editor.Selection.GetPropertyValue(TextElement.FontFamilyProperty);
                FontCombo.SelectedItem = ff is FontFamily f ? f.Source : null;
                var fs = Editor.Selection.GetPropertyValue(TextElement.FontSizeProperty);
                SizeCombo.Text = fs is double d ? Math.Round(d).ToString(CultureInfo.InvariantCulture) : "";
            }
            catch { }
            finally { _suppressUi = false; }
        }

        private void FontCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressUi || FontCombo.SelectedItem is not string name) return;
            Editor.Selection.ApplyPropertyValue(TextElement.FontFamilyProperty, new FontFamily(name));
            Editor.Focus();
        }

        private void SizeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressUi || SizeCombo.SelectedItem is not string s) return;
            if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)) ApplyFontSize(v);
        }

        private void SizeCombo_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter) return;
            var t = SizeCombo.Text.Replace(',', '.');
            if (double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)) ApplyFontSize(v);
            e.Handled = true;
        }

        private void ApplyFontSize(double v)
        {
            v = Math.Clamp(v, 6, 600);
            Editor.Selection.ApplyPropertyValue(TextElement.FontSizeProperty, v);
            Editor.Focus();
        }

        private double CurrentFontSize()
        {
            var fs = Editor.Selection.GetPropertyValue(TextElement.FontSizeProperty);
            return fs is double d ? d : _s.DefaultFontSize;
        }

        private void FontBigger_Click(object sender, RoutedEventArgs e) => ApplyFontSize(Math.Round(CurrentFontSize() * 1.1));
        private void FontSmaller_Click(object sender, RoutedEventArgs e) => ApplyFontSize(Math.Round(CurrentFontSize() / 1.1));

        private void TextColor_Click(object sender, RoutedEventArgs e) => ShowColorMenu((FrameworkElement)sender, false);
        private void Highlight_Click(object sender, RoutedEventArgs e) => ShowColorMenu((FrameworkElement)sender, true);

        private void ShowColorMenu(FrameworkElement target, bool highlight)
        {
            var colors = new (string name, string hex)[]
            {
                (Loc.L("Branco", "White"), "#FFFFFF"), (Loc.L("Amarelo", "Yellow"), "#FFD400"), (Loc.L("Laranja", "Orange"), "#FFB020"), (Loc.L("Vermelho", "Red"), "#FF4D4D"),
                (Loc.L("Rosa", "Pink"), "#FF4D6D"), (Loc.L("Verde", "Green"), "#3DDC84"), (Loc.L("Ciano", "Cyan"), "#2EE6F0"), (Loc.L("Azul", "Blue"), "#3DA9FC"),
                (Loc.L("Roxo", "Purple"), "#B57BFF"), (Loc.L("Cinzento", "Grey"), "#9AA0AA"), (Loc.L("Preto", "Black"), "#000000")
            };
            var menu = new ContextMenu();
            if (highlight)
            {
                var none = new MenuItem { Header = Loc.L("Sem realce", "No highlight") };
                none.Click += (_, _) => ApplyBackground(null);
                menu.Items.Add(none);
                menu.Items.Add(new Separator());
            }
            foreach (var (name, hex) in colors)
            {
                var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
                var mi = new MenuItem
                {
                    Header = name,
                    Icon = new Rectangle { Width = 14, Height = 14, Fill = brush, Stroke = Brushes.Gray, StrokeThickness = 0.5 }
                };
                mi.Click += (_, _) => { if (highlight) ApplyBackground(brush); else ApplyForeground(brush); };
                menu.Items.Add(mi);
            }
            menu.Items.Add(new Separator());
            var custom = new MenuItem { Header = Loc.L("Personalizada…", "Custom…") };
            custom.Click += (_, _) =>
            {
                using var cd = new System.Windows.Forms.ColorDialog { FullOpen = true };
                if (cd.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    var b = new SolidColorBrush(Color.FromRgb(cd.Color.R, cd.Color.G, cd.Color.B));
                    if (highlight) ApplyBackground(b); else ApplyForeground(b);
                }
            };
            menu.Items.Add(custom);
            menu.PlacementTarget = target;
            menu.Placement = PlacementMode.Bottom;
            menu.IsOpen = true;
        }

        private void ApplyForeground(Brush b)
        {
            Editor.Selection.ApplyPropertyValue(TextElement.ForegroundProperty, b);
            _lastTextColor = b;
            TextColorSwatch.Fill = b;
            Editor.Focus();
        }

        private void ApplyBackground(Brush? b)
        {
            try { Editor.Selection.ApplyPropertyValue(TextElement.BackgroundProperty, b); }
            catch { Editor.Selection.ApplyPropertyValue(TextElement.BackgroundProperty, Brushes.Transparent); }
            if (b != null) { _lastHighlight = b; HighlightSwatch.Fill = b; }
            Editor.Focus();
        }

        private void ClearFormat_Click(object sender, RoutedEventArgs e)
        {
            Editor.Selection.ClearAllProperties();
            Editor.Focus();
        }

        private IEnumerable<Paragraph> SelectedParagraphs()
        {
            var sel = Editor.Selection;
            foreach (var p in DocUtil.Paragraphs(Editor.Document))
                if (p.ContentStart.CompareTo(sel.End) <= 0 && p.ContentEnd.CompareTo(sel.Start) >= 0)
                    yield return p;
        }

        private static double MaxRunSize(Paragraph p)
        {
            double max = p.FontSize;
            foreach (var i in DocUtil.AllInlines(p.Inlines))
                if (i is Run r) max = Math.Max(max, r.FontSize);
            return max;
        }

        private void LineSpacing_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressUi || LineSpacingCombo.SelectedIndex < 0) return;
            double factor = LineSpacingCombo.SelectedIndex switch { 0 => 1.0, 1 => 1.15, 2 => 1.5, 3 => 2.0, _ => 2.5 };
            Editor.BeginChange();
            foreach (var p in SelectedParagraphs().ToList())
            {
                if (factor <= 1.0)
                {
                    p.ClearValue(Block.LineHeightProperty);
                    p.ClearValue(Block.LineStackingStrategyProperty);
                }
                else
                {
                    p.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
                    p.LineHeight = Math.Round(MaxRunSize(p) * 1.33 * factor);
                }
            }
            Editor.EndChange();
            _suppressUi = true; LineSpacingCombo.SelectedIndex = -1; _suppressUi = false;
            Editor.Focus();
        }

        private void ParaSpacing_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressUi || ParaSpacingCombo.SelectedIndex < 0) return;
            double factor = ParaSpacingCombo.SelectedIndex switch { 0 => 0, 1 => 0.3, 2 => 0.7, _ => 1.4 };
            Editor.BeginChange();
            foreach (var p in SelectedParagraphs().ToList())
                p.Margin = new Thickness(0, 0, 0, Math.Round(MaxRunSize(p) * factor));
            Editor.EndChange();
            _suppressUi = true; ParaSpacingCombo.SelectedIndex = -1; _suppressUi = false;
            Editor.Focus();
        }

        private void Uppercase_Click(object sender, RoutedEventArgs e)
        {
            var sel = Editor.Selection;
            if (sel.IsEmpty) { ShowStatus(Loc.L("Selecione o texto primeiro.", "Select the text first.")); return; }
            Editor.BeginChange();
            var paras = SelectedParagraphs().ToList();
            bool toUpper = sel.Text != sel.Text.ToUpper(CultureInfo.CurrentCulture);
            foreach (var p in paras)
            {
                var start = p.ContentStart.CompareTo(sel.Start) < 0 ? sel.Start : p.ContentStart;
                var end = p.ContentEnd.CompareTo(sel.End) > 0 ? sel.End : p.ContentEnd;
                // change run by run so formatting is preserved
                var nav = start;
                while (nav != null && nav.CompareTo(end) < 0)
                {
                    if (nav.GetPointerContext(LogicalDirection.Forward) == TextPointerContext.Text)
                    {
                        var text = nav.GetTextInRun(LogicalDirection.Forward);
                        int len = Math.Min(text.Length, nav.GetOffsetToPosition(end));
                        if (len > 0)
                        {
                            var segEnd = nav.GetPositionAtOffset(len);
                            var r = new TextRange(nav, segEnd);
                            var t = r.Text;
                            r.Text = toUpper ? t.ToUpper(CultureInfo.CurrentCulture) : t.ToLower(CultureInfo.CurrentCulture);
                            nav = r.End;
                            continue;
                        }
                    }
                    nav = nav.GetNextContextPosition(LogicalDirection.Forward);
                }
            }
            Editor.EndChange();
            Editor.Focus();
        }

        private void Find_Click(object sender, RoutedEventArgs e)
        {
            var existing = OwnedWindows.OfType<FindReplaceWindow>().FirstOrDefault();
            if (existing != null) { existing.Activate(); return; }
            var w = new FindReplaceWindow(Editor) { Owner = this };
            if (!Editor.Selection.IsEmpty && !Editor.Selection.Text.Contains('\n')) w.SetFind(Editor.Selection.Text);
            w.Show();
        }

        // =====================================================================
        //  Paste / drag & drop
        // =====================================================================

        private void OnPasting(object sender, DataObjectPastingEventArgs e)
        {
            if (!_s.PasteAdaptColors && !_s.PasteNormalizeSize) return;
            if (e.DataObject.GetDataPresent(DataFormats.Xaml) || e.DataObject.GetDataPresent(DataFormats.XamlPackage)) return;
            if (!e.DataObject.GetDataPresent(DataFormats.Rtf)) return;
            var rtf = e.DataObject.GetData(DataFormats.Rtf) as string;
            var plain = e.DataObject.GetData(DataFormats.UnicodeText) as string;
            if (string.IsNullOrEmpty(rtf)) return;
            e.CancelCommand();
            Dispatcher.BeginInvoke(new Action(() =>
            {
                try
                {
                    var doc = DocUtil.FromRtf(rtf, _s);
                    DocUtil.NormalizeForPrompter(doc, _s, _s.PasteAdaptColors, _s.PasteNormalizeSize);
                    DocUtil.InsertDocument(Editor.Selection, doc);
                    var end = Editor.Selection.End;
                    Editor.Selection.Select(end, end);
                }
                catch (Exception ex)
                {
                    Log.Error("Paste RTF", ex);
                    if (plain != null) Editor.Selection.Text = plain;
                }
            }));
        }

        private void Editor_PreviewDragOver(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effects = DragDropEffects.Copy;
                e.Handled = true;
            }
        }

        private void Editor_PreviewDrop(object sender, DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            e.Handled = true;
            if (e.Data.GetData(DataFormats.FileDrop) is not string[] files || files.Length == 0) return;
            var f = files[0];
            try
            {
                if (f.EndsWith(ProjectFile.Extension, StringComparison.OrdinalIgnoreCase))
                {
                    if (ConfirmDiscard()) LoadProject(f);
                }
                else AskImport(f);
            }
            catch (Exception ex) { ShowError(Loc.L("Não foi possível abrir o ficheiro", "Could not open the file"), ex); }
        }

        // =====================================================================
        //  Markers ("chaves")
        // =====================================================================

        private string? ValidateMarkerKey(string spec, string? excludeId)
        {
            if (!KeySpec.TryParse(spec, out var k)) return Loc.L("Tecla inválida.", "Invalid key.");
            if (!k.Modifiers.HasFlag(ModifierKeys.Shift)) return Loc.L("As chaves usam sempre Shift + tecla.", "Jump keys always use Shift + key.");
            foreach (var m in _markers)
                if (m.Id != excludeId && KeySpec.TryParse(m.Key, out var other) && other.Equals(k))
                    return Loc.L($"Esse atalho já é usado pela chave \"{m.Name}\".", $"That shortcut is already used by the jump key \"{m.Name}\".");
            foreach (var kv in _keys)
                if (kv.Value.Any(x => x.Equals(k)))
                    return Loc.L($"Esse atalho já é usado em \"{KeyMap.Label(kv.Key)}\" (pode mudar em Definições › Teclas).", $"That shortcut is already used for \"{KeyMap.Label(kv.Key)}\" (you can change it in Settings › Keys).");
            return null;
        }

        private void AddMarker_Click(object sender, RoutedEventArgs e)
        {
            if (_live) { ShowStatus(Loc.L("Saia do modo ao vivo (F5) para criar chaves.", "Leave live mode (F5) to create jump keys.")); return; }
            var p = Editor.CaretPosition.Paragraph;
            if (p == null) { ShowStatus(Loc.L("Ponha o cursor dentro de um parágrafo de texto.", "Put the cursor inside a paragraph of text."), true); return; }
            if (DocUtil.IsNote(p)) { ShowStatus(Loc.L("Este parágrafo é uma nota técnica (não aparece no teleponto): não pode ter chave.", "This paragraph is a technical note (not shown on the prompter): it can't have a jump key."), true); return; }

            if (p.Tag is string tag && tag.StartsWith("m:"))
            {
                var existing = _markers.FirstOrDefault(m => m.Tag == tag);
                if (existing != null) { EditMarker(existing); return; }
            }

            var text = new TextRange(p.ContentStart, p.ContentEnd).Text.Trim();
            var marker = new MarkerInfo
            {
                Name = text.Length > 40 ? text.Substring(0, 40) + "…" : (text.Length == 0 ? Loc.L($"Chave {_markers.Count + 1}", $"Key {_markers.Count + 1}") : text),
                Color = MarkerPalette[_markers.Count % MarkerPalette.Length],
                Key = SuggestMarkerKey()
            };
            var dlg = new MarkerDialog(marker, s => ValidateMarkerKey(s, marker.Id), isNew: true) { Owner = this };
            if (dlg.ShowDialog() != true) return;

            _normalizing = true;
            DocUtil.ApplyMarkerStyle(p, marker);
            _normalizing = false;
            _markers.Add(marker);
            SortMarkers();
            MarkDirty();
            _syncPending = true;
            FlushSync();
            ShowStatus(Loc.L($"Chave \"{marker.Name}\" criada: {marker.Shortcut}", $"Jump key \"{marker.Name}\" created: {marker.Shortcut}"));
        }

        private string SuggestMarkerKey()
        {
            for (char c = 'A'; c <= 'Z'; c++)
            {
                var spec = "Shift+" + c;
                if (ValidateMarkerKey(spec, null) == null) return spec;
            }
            return "";
        }

        private void EditMarker_Click(object sender, RoutedEventArgs e)
        {
            if (MarkersList.SelectedItem is MarkerInfo m) EditMarker(m);
            else ShowStatus(Loc.L("Selecione uma chave na lista.", "Select a jump key in the list."));
        }

        private void EditMarker(MarkerInfo m)
        {
            var copy = new MarkerInfo { Id = m.Id, Name = m.Name, Key = m.Key, Color = m.Color };
            var dlg = new MarkerDialog(copy, s => ValidateMarkerKey(s, m.Id), isNew: false) { Owner = this };
            if (dlg.ShowDialog() != true) return;
            m.Name = copy.Name;
            m.Key = copy.Key;
            m.Color = copy.Color;
            var p = DocUtil.Paragraphs(Editor.Document).FirstOrDefault(x => x.Tag as string == m.Tag);
            if (p != null)
            {
                _normalizing = true;
                DocUtil.ApplyMarkerStyle(p, m);
                _normalizing = false;
            }
            MarkDirty();
        }

        private void RemoveMarker_Click(object sender, RoutedEventArgs e)
        {
            if (MarkersList.SelectedItem is not MarkerInfo m) { ShowStatus(Loc.L("Selecione uma chave na lista.", "Select a jump key in the list.")); return; }
            var p = DocUtil.Paragraphs(Editor.Document).FirstOrDefault(x => x.Tag as string == m.Tag);
            _normalizing = true;
            if (p != null) DocUtil.ClearMarkerStyle(p);
            _normalizing = false;
            _markers.Remove(m);
            MarkDirty();
            ShowStatus(Loc.L($"Chave \"{m.Name}\" apagada.", $"Jump key \"{m.Name}\" deleted."));
        }

        private void MarkersList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_ignoreMarkerSelection || MarkersList.SelectedItem is not MarkerInfo m) return;
            JumpToMarker(m);
            if (!_live)
            {
                var p = DocUtil.Paragraphs(Editor.Document).FirstOrDefault(x => x.Tag as string == m.Tag);
                if (p != null)
                {
                    Editor.CaretPosition = p.ContentStart;
                    p.BringIntoView();
                }
            }
        }

        private void MarkersList_DoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (MarkersList.SelectedItem is MarkerInfo m && !_live) EditMarker(m);
        }

        private void JumpToMarker(MarkerInfo m)
        {
            FlushSync();
            int idx = DocUtil.IndexOfTag(Editor.Document, m.Tag);
            if (idx < 0) { ShowStatus(Loc.L($"A chave \"{m.Name}\" já não tem parágrafo.", $"The jump key \"{m.Name}\" no longer has a paragraph."), true); return; }
            var pos = _preview.ParagraphPosition(idx);
            if (pos == null) return;
            _engine.JumpTo(pos.Value);
            if (_voiceOn) ResyncAligner();
            ShowStatus(Loc.L($"Chave: {m.Name}", $"Jump key: {m.Name}"));
            _ignoreMarkerSelection = true;
            MarkersList.SelectedItem = m;
            _ignoreMarkerSelection = false;
        }

        private void JumpRelativeMarker(int dir)
        {
            FlushSync();
            var list = new List<(MarkerInfo m, double pos)>();
            foreach (var m in _markers)
            {
                int idx = DocUtil.IndexOfTag(Editor.Document, m.Tag);
                if (idx < 0) continue;
                var pos = _preview.ParagraphPosition(idx);
                if (pos != null) list.Add((m, pos.Value));
            }
            if (list.Count == 0) { ShowStatus(Loc.L("Não há chaves.", "There are no jump keys.")); return; }
            list.Sort((a, b) => a.pos.CompareTo(b.pos));
            double cur = _engine.Position;
            var target = dir > 0
                ? list.FirstOrDefault(x => x.pos > cur + 2)
                : list.LastOrDefault(x => x.pos < cur - 2);
            if (target.m == null) { ShowStatus(dir > 0 ? Loc.L("Não há mais chaves à frente.", "No more jump keys ahead.") : Loc.L("Não há chaves para trás.", "No jump keys behind.")); return; }
            JumpToMarker(target.m);
        }

        private void JumpToCursor()
        {
            FlushSync();
            int idx = DocUtil.IndexOf(Editor.Document, Editor.CaretPosition.Paragraph);
            if (idx < 0) return;
            var pos = _preview.ParagraphPosition(idx);
            if (pos != null) _engine.JumpTo(pos.Value);
        }

        private void SortMarkers()
        {
            var order = _markers.OrderBy(m =>
            {
                int i = DocUtil.IndexOfTag(Editor.Document, m.Tag);
                return i < 0 ? int.MaxValue : i;
            }).ToList();
            _ignoreMarkerSelection = true;
            for (int i = 0; i < order.Count; i++)
            {
                int cur = _markers.IndexOf(order[i]);
                if (cur != i) _markers.Move(cur, i);
            }
            _ignoreMarkerSelection = false;
        }

        /// <summary>Keeps marker tags/bars consistent after edits (split paragraphs, deletions, pasted images…).</summary>
        private void NormalizeMarkers()
        {
            if (Editor.Document == null) return;
            _normalizing = true;
            try
            {
                if (DocUtil.RemoveUiContainers(Editor.Document))
                    ShowStatus(Loc.L("Imagens e objetos foram removidos: o teleponto só usa texto.", "Images and objects were removed: the prompter only uses text."));

                var seen = new HashSet<string>();
                foreach (var p in DocUtil.Paragraphs(Editor.Document))
                {
                    if (DocUtil.IsNote(p))
                    {
                        if (!DocUtil.HasNoteLook(p)) DocUtil.ApplyNoteStyle(p);
                        continue;
                    }
                    if (DocUtil.HasNoteLook(p)) DocUtil.ClearNoteStyle(p);
                    if (p.Tag is string tag && tag.StartsWith("m:"))
                    {
                        var id = tag.Substring(2);
                        var m = _markers.FirstOrDefault(x => x.Id == id);
                        if (m != null && seen.Add(id))
                        {
                            if (p.BorderBrush is not SolidColorBrush b || b.Color != ((SolidColorBrush)m.Brush).Color || p.BorderThickness.Left != DocUtil.MarkerBorderWidth)
                                DocUtil.ApplyMarkerStyle(p, m);
                        }
                        else DocUtil.ClearMarkerStyle(p);
                    }
                    else if (p.BorderThickness.Left == DocUtil.MarkerBorderWidth)
                    {
                        DocUtil.ClearMarkerStyle(p);
                    }
                }
                foreach (var m in _markers) m.IsMissing = !seen.Contains(m.Id);
                SortMarkers();
            }
            catch (Exception ex) { Log.Error("NormalizeMarkers", ex); }
            finally { _normalizing = false; }
        }

        // =====================================================================
        //  Voice following
        // =====================================================================

        private void VoiceToggle_Click(object sender, RoutedEventArgs e) => SetVoice(VoiceToggle.IsChecked == true);

        /// <summary>Makes sure the engine is there; downloads it (with a visible log) only now that the user asked for it.</summary>
        private bool EnsureVoiceInstalled()
        {
            if (VoiceInstaller.IsInstalled(_s.VoiceLanguage)) return true;
            var w = new VoiceSetupWindow(_s.VoiceLanguage) { Owner = this };
            w.ShowDialog();
            bool ok = VoiceInstaller.IsInstalled(_s.VoiceLanguage);
            if (ok && !_s.VoiceEnabled) { _s.VoiceEnabled = true; SettingsStore.Save(_s); }
            return ok;
        }

        private void SetVoice(bool on)
        {
            if (on == _voiceOn) { VoiceToggle.IsChecked = _voiceOn; return; }
            if (on)
            {
                if (!EnsureVoiceInstalled()) { VoiceToggle.IsChecked = false; ShowStatus(Loc.L("Seguir a voz não foi instalado.", "Voice follow was not installed.")); return; }
                FlushSync();
                _countdown = 0;
                _preview.ShowCountdown(null);
                _engine.IsPlaying = false;
                _voiceOn = true;
                RebuildVoiceWords(false);
                ResyncAligner();
                _voiceTarget = null;
                _lastHeard = default;
                if (!_voice.Start(_s.VoiceLanguage, _s.VoiceDevice, _wordRaw))
                {
                    _voiceOn = false;
                    VoiceToggle.IsChecked = false;
                    ShowStatus(_voice.Error ?? Loc.L("Não foi possível ligar a voz.", "Could not turn voice on."), true);
                    return;
                }
                VoicePanel.Visibility = Visibility.Visible;
                VoiceText.Text = Loc.L("a ouvir…", "listening…");
                ShowStatus(Loc.L("VOZ: o texto segue o apresentador. Espaço ou setas voltam ao controlo manual.", "VOICE: the text follows the presenter. Space or the arrows go back to manual control."));
            }
            else
            {
                _voice.Stop();
                _voiceOn = false;
                _voiceTarget = null;
                VoicePanel.Visibility = Visibility.Collapsed;
            }
            VoiceToggle.IsChecked = _voiceOn;
        }

        private void RebuildVoiceWords(bool updateRecognizer)
        {
            try
            {
                _preview.UpdateLayout();
                var (norm, raw, ptrs) = _preview.CollectWords();
                _wordPtrs = ptrs;
                _wordRaw = raw;
                _wordY = Enumerable.Repeat(double.NaN, ptrs.Length).ToArray();
                _aligner.SetScript(norm);
                if (updateRecognizer)
                {
                    var words = raw;
                    System.Threading.Tasks.Task.Run(() => _voice.SetVocabulary(words));
                }
            }
            catch (Exception ex) { Log.Error("Voice words", ex); }
        }

        private double WordY(int i)
        {
            if (i < 0 || i >= _wordY.Length) return _engine.Position;
            if (double.IsNaN(_wordY[i])) _wordY[i] = _preview.PointerPosition(_wordPtrs[i]) ?? _engine.Position;
            return _wordY[i];
        }

        /// <summary>After a jump, tells the aligner which word is now on the reading line.</summary>
        private void ResyncAligner()
        {
            if (_wordPtrs.Length == 0) return;
            double pos = _engine.Position - 2;
            int lo = 0, hi = _wordPtrs.Length - 1;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (WordY(mid) < pos) lo = mid + 1; else hi = mid;
            }
            _aligner.Current = lo;
            _voiceTarget = null;
        }

        private void OnHeard(string[] words, bool final)
        {
            if (!_voiceOn) return;
            int idx = _aligner.Align(words);
            var tail = string.Join(" ", words.Skip(Math.Max(0, words.Length - 6)));
            if (idx >= 0)
            {
                _voiceTarget = WordY(idx);
                _lastHeard = DateTime.Now;
                VoiceText.Text = "“…" + tail + "”";
            }
            else VoiceText.Text = Loc.L("fora do guião: “…", "off script: “…") + tail + "”";
        }

        // =====================================================================
        //  Introduction & example script
        // =====================================================================

        private void Intro_Click(object sender, RoutedEventArgs e) => ShowIntro();

        private void ShowIntro()
        {
            var w = new IntroWindow { Owner = this };
            w.ShowDialog();
            if (!_s.IntroSeen) { _s.IntroSeen = true; SettingsStore.Save(_s); }
            if (w.OpenExample && ConfirmDiscard())
            {
                var (doc, markers) = ExampleDocument();
                _filePath = null;
                LoadDocument(doc, markers);
                ShowStatus(Loc.L("Guião de exemplo aberto. Experimente: F5, Espaço, 1–9, Shift+A/B/C.", "Example script opened. Try: F5, Space, 1–9, Shift+A/B/C."));
            }
        }

        private (FlowDocument doc, List<MarkerInfo> markers) ExampleDocument()
        {
            var doc = DocUtil.CreateEmpty(_s);
            doc.Blocks.Clear();
            var markers = new List<MarkerInfo>
            {
                new() { Name = Loc.L("Abertura", "Opening"), Key = "Shift+A", Color = "#FF4D6D" },
                new() { Name = Loc.L("Entrevista", "Interview"), Key = "Shift+B", Color = "#FFB020" },
                new() { Name = Loc.L("Fecho", "Closing"), Key = "Shift+C", Color = "#3DDC84" },
            };
            Paragraph P(string text, string? color = null, bool bold = false)
            {
                var r = new Run(text);
                if (color != null) r.Foreground = (Brush)new BrushConverter().ConvertFromString(color)!;
                if (bold) r.FontWeight = FontWeights.Bold;
                var p = new Paragraph(r) { Margin = new Thickness(0, 0, 0, Math.Round(_s.DefaultFontSize * 0.4)) };
                doc.Blocks.Add(p);
                return p;
            }
            DocUtil.ApplyMarkerStyle(P(Loc.L("Boa noite e bem-vindos ao grande final da temporada!", "Good evening and welcome to the season finale!"), "#FFB020", true), markers[0]);
            P(Loc.L("Esta noite temos três convidados e muita música ao vivo.", "Tonight we have three guests and plenty of live music."));
            P(Loc.L("Antes de começar, um obrigado enorme a toda a equipa que tornou isto possível.", "Before we start, a huge thank you to the whole team who made this possible."));
            DocUtil.ApplyNoteStyle(P(Loc.L("NOTA: câmara 2 no plano geral quando o público aplaudir. (Esta nota só aparece no editor.)", "NOTE: camera 2 on the wide shot when the audience applauds. (This note only shows in the editor.)"), "#9FD3FF"));
            DocUtil.ApplyMarkerStyle(P(Loc.L("O nosso primeiro convidado dispensa apresentações.", "Our first guest needs no introduction."), null, true), markers[1]);
            P(Loc.L("Trinta anos de carreira, e continua a encher todas as salas por onde passa.", "Thirty years on stage, and still filling every room they play."));
            P(Loc.L("Por favor, recebam-no com um grande aplauso!", "Please give them a big round of applause!"));
            P(Loc.L("Obrigado por ter vindo. Conte-nos como tudo começou.", "Thank you for coming. Tell us how it all began."));
            DocUtil.ApplyMarkerStyle(P(Loc.L("Chegámos ao fim de mais uma noite.", "We have reached the end of another night."), "#3DDC84", true), markers[2]);
            P(Loc.L("Obrigado por estarem connosco, em casa e aqui na sala.", "Thank you for being with us, at home and here in the room."));
            P(Loc.L("Até para a semana, e boa noite!", "See you next week, and good night!"));
            return (doc, markers);
        }

        // =====================================================================
        //  Technical notes
        // =====================================================================

        private void Note_Click(object sender, RoutedEventArgs e)
        {
            if (_live) { ShowStatus(Loc.L("Saia do modo ao vivo (F5) para editar.", "Leave live mode (F5) to edit.")); return; }
            var paras = SelectedParagraphs().ToList();
            if (paras.Count == 0) return;
            bool makeNote = !paras.All(DocUtil.IsNote);
            int skipped = 0;
            _normalizing = true;
            Editor.BeginChange();
            foreach (var p in paras)
            {
                if (makeNote)
                {
                    if (p.Tag is string t && t.StartsWith("m:")) { skipped++; continue; }
                    DocUtil.ApplyNoteStyle(p);
                }
                else DocUtil.ClearNoteStyle(p);
            }
            Editor.EndChange();
            _normalizing = false;
            MarkDirty();
            _syncPending = true;
            FlushSync();
            ShowStatus(makeNote
                ? Loc.L("Nota técnica: aparece só aqui no editor, nunca no teleponto.", "Technical note: shown only here in the editor, never on the prompter.") + (skipped > 0 ? Loc.L($" ({skipped} parágrafo(s) com chave ficaram iguais.)", $" ({skipped} paragraph(s) with a jump key were left unchanged.)") : "")
                : Loc.L("O parágrafo voltou a aparecer no teleponto.", "The paragraph is shown on the prompter again."));
            Editor.Focus();
        }

        // =====================================================================
        //  Remote control (phone, Companion HTTP/OSC, gamepad)
        // =====================================================================

        private void ApplyRemote()
        {
            if (!_s.RemoteEnabled)
            {
                _http.Stop();
                _osc.Stop();
                return;
            }
            _http.Start(_s.HttpPort);
            _osc.Start(_s.OscPort);
        }

        public string RemoteStatus
        {
            get
            {
                if (!_s.RemoteEnabled) return Loc.L("Controlo remoto desligado", "Remote control off");
                var ips = RemoteCommandParser.LocalAddresses();
                var http = _http.Error ?? "http://" + (ips.FirstOrDefault() ?? "localhost") + ":" + _s.HttpPort;
                var osc = _osc.Error ?? "OSC UDP " + _s.OscPort;
                return Loc.L($"Telemóvel/Companion: {http}   ·   {osc}", $"Phone/Companion: {http}   ·   {osc}") + (_hub.GamepadConnected ? Loc.L("   ·   Comando ligado", "   ·   Gamepad connected") : "") + (_hub.ShuttleKind is DeviceKind sk ? "   ·   " + ControllerCatalog.DeviceName(sk) : "") + (_hub.MidiConnected ? "   ·   MIDI" : "");
            }
        }

        void IRemoteTarget.Execute(RemoteCommand cmd, double arg) =>
            Dispatcher.BeginInvoke(new Action(() => ExecuteRemote(cmd, arg)));

        string IRemoteTarget.StateJson() => _stateJson;

        private void ExecuteRemote(RemoteCommand cmd, double arg)
        {
            try
            {
                switch (cmd)
                {
                    case RemoteCommand.Play: if (!_engine.IsPlaying && _countdown <= 0) StartPlay(true); break;
                    case RemoteCommand.Pause:
                        _countdown = 0; _preview.ShowCountdown(null); _engine.IsPlaying = false; break;
                    case RemoteCommand.PlayPause: TogglePlay(); break;
                    case RemoteCommand.Forward: Execute(PrompterAction.Forward); break;
                    case RemoteCommand.Reverse: Execute(PrompterAction.Reverse); break;
                    case RemoteCommand.Faster: Execute(PrompterAction.SpeedUp); break;
                    case RemoteCommand.Slower: Execute(PrompterAction.SpeedDown); break;
                    case RemoteCommand.SpeedPreset:
                        if (arg >= 1 && arg <= 9) SetSpeed(_s.SpeedForPreset((int)Math.Round(arg)));
                        break;
                    case RemoteCommand.SpeedSet: SetSpeed(arg); break;
                    case RemoteCommand.Start: Execute(PrompterAction.GoToStart); break;
                    case RemoteCommand.End: Execute(PrompterAction.GoToEnd); break;
                    case RemoteCommand.LineBack: Execute(PrompterAction.NudgeBack); break;
                    case RemoteCommand.LineForward: Execute(PrompterAction.NudgeForward); break;
                    case RemoteCommand.ScreenBack: Execute(PrompterAction.ScreenBack); break;
                    case RemoteCommand.ScreenForward: Execute(PrompterAction.ScreenForward); break;
                    case RemoteCommand.Marker:
                        {
                            int i = (int)Math.Round(arg) - 1;
                            if (i >= 0 && i < _markers.Count) JumpToMarker(_markers[i]);
                            break;
                        }
                    case RemoteCommand.MarkerNext: JumpRelativeMarker(1); break;
                    case RemoteCommand.MarkerPrev: JumpRelativeMarker(-1); break;
                    case RemoteCommand.Blackout: SetBlackout(!_blackout); break;
                    case RemoteCommand.BlackoutOn: SetBlackout(true); break;
                    case RemoteCommand.BlackoutOff: SetBlackout(false); break;
                    case RemoteCommand.Live: SetLive(!_live); break;
                    case RemoteCommand.LiveOn: if (!_live) SetLive(true); break;
                    case RemoteCommand.LiveOff: if (_live) SetLive(false); break;
                    case RemoteCommand.OutputsOn: if (!_outputs.Running) SetOutputs(true); break;
                    case RemoteCommand.OutputsOff: if (_outputs.Running) SetOutputs(false); break;
                    case RemoteCommand.Cursor: JumpToCursor(); break;
                    case RemoteCommand.Position: _engine.JumpTo(_engine.MaxPosition * Math.Clamp(arg, 0, 100) / 100.0); break;
                    case RemoteCommand.Voice: SetVoice(!_voiceOn); break;
                    case RemoteCommand.VoiceOn: if (!_voiceOn) SetVoice(true); break;
                    case RemoteCommand.VoiceOff: if (_voiceOn) SetVoice(false); break;
                }
                _stateJson = BuildStateJson();
            }
            catch (Exception ex) { Log.Error("Remote " + cmd, ex); }
        }

        private string BuildStateJson()
        {
            int preset = 0;
            for (int i = 1; i <= 9; i++)
                if (Math.Abs(_s.SpeedForPreset(i) - _engine.TargetSpeed) < 0.5) { preset = i; break; }
            double? remaining = _engine.TargetSpeed > 0.5 ? (_engine.MaxPosition - _engine.Position) / _engine.TargetSpeed : null;
            var state = new
            {
                app = "PROMPTSHOW",
                version = UpdateChecker.CurrentVersionText,
                playing = _engine.IsPlaying || _countdown > 0,
                direction = _engine.Direction,
                speed = Math.Round(_engine.TargetSpeed, 1),
                preset,
                progress = Math.Round(_engine.Progress, 4),
                remainingSeconds = remaining.HasValue ? Math.Round(remaining.Value) : (double?)null,
                elapsedSeconds = Math.Round(_elapsedSeconds),
                live = _live,
                blackout = _blackout,
                outputs = _outputs.Running,
                voice = _voiceOn,
                file = _filePath != null ? System.IO.Path.GetFileName(_filePath) : "",
                markers = _markers.Select((m, i) => new { index = i + 1, name = m.Name, key = m.Shortcut, color = m.Color, missing = m.IsMissing }).ToList()
            };
            return System.Text.Json.JsonSerializer.Serialize(state);
        }

        // =====================================================================
        //  Files
        // =====================================================================

        private FlowDocument WelcomeDocument()
        {
            var doc = DocUtil.CreateEmpty(_s);
            doc.Blocks.Clear();
            void Add(string t, bool bold = false, string? color = null)
            {
                var r = new Run(t);
                if (bold) r.FontWeight = FontWeights.Bold;
                if (color != null) r.Foreground = (Brush)new BrushConverter().ConvertFromString(color)!;
                doc.Blocks.Add(new Paragraph(r) { Margin = new Thickness(0, 0, 0, 24) });
            }
            Add(Loc.L("Bem-vindo ao PROMPTSHOW.", "Welcome to PROMPTSHOW."), true, "#FFB020");
            Add(Loc.L("Escreva ou cole aqui o seu guião. Pode formatar o texto como no Word: tipo de letra, tamanho, cores, negrito, alinhamento.", "Type or paste your script here. You can format the text like in Word: font, size, colours, bold, alignment."));
            Add(Loc.L("Carregue em F5 para entrar em modo AO VIVO. Espaço reproduz e pausa. As teclas 1 a 9 escolhem a velocidade.", "Press F5 to go LIVE. Space plays and pauses. Keys 1 to 9 pick the speed."));
            Add(Loc.L("Seta direita anda para a frente. Seta esquerda anda para trás.", "The right arrow scrolls forward. The left arrow scrolls back."));
            Add(Loc.L("Ponha o cursor num parágrafo e carregue em Ctrl+K para criar uma chave. Ao vivo, Shift + a tecla da chave salta logo para lá.", "Put the cursor in a paragraph and press Ctrl+K to create a jump key. When live, Shift + that key jumps straight there."));
            Add(Loc.L("F8 liga as saídas: segundo ecrã com espelho, janela de teste ou NDI. Configure tudo em Definições.", "F8 turns the outputs on: a mirrored second screen, a test window, NDI or Blackmagic. Set everything up in Settings."));
            Add(Loc.L("Bom espetáculo!", "Have a great show!"), true, "#FF4D6D");
            return doc;
        }

        private void LoadDocument(FlowDocument doc, IEnumerable<MarkerInfo> markers)
        {
            _loadingDoc = true;
            try
            {
                _markers.Clear();
                foreach (var m in markers) _markers.Add(m);
                doc.PagePadding = new Thickness(0);
                if (doc.ReadLocalValue(FlowDocument.ForegroundProperty) == DependencyProperty.UnsetValue) doc.Foreground = Brushes.White;
                Editor.Document = doc;
                ApplyEditorLayout();
            }
            finally { _loadingDoc = false; }

            NormalizeMarkers();
            _engine.IsPlaying = false;
            _countdown = 0;
            _engine.JumpTo(0);
            _elapsedSeconds = 0;
            SyncDocument();
            Editor.CaretPosition = doc.ContentStart;
            _dirty = false;
            UpdateTitle();
        }

        private void LoadProject(string path, bool recovery = false)
        {
            var data = ProjectFile.Load(path);
            var doc = DocUtil.Deserialize(data.Document);
            LoadDocument(doc, data.Markers);
            _filePath = recovery ? data.OriginalPath : path;
            if (recovery) MarkDirty();
            if (!recovery) _s.LastFolder = System.IO.Path.GetDirectoryName(path) ?? "";
            UpdateTitle();
        }

        private ProjectData BuildProjectData()
        {
            NormalizeMarkers();
            return new ProjectData
            {
                Document = DocUtil.Serialize(Editor.Document),
                Markers = _markers.Where(m => !m.IsMissing).ToList(),
                OriginalPath = _filePath
            };
        }

        private bool Save() => _filePath == null ? SaveAs() : SaveTo(_filePath);

        private bool SaveAs()
        {
            var dlg = new SaveFileDialog
            {
                Filter = ProjectFile.Filter,
                DefaultExt = ProjectFile.Extension,
                FileName = _filePath != null ? System.IO.Path.GetFileName(_filePath) : Loc.L("guiao.promptshow", "script.promptshow"),
                InitialDirectory = Directory.Exists(_s.LastFolder) ? _s.LastFolder : ""
            };
            return dlg.ShowDialog(this) == true && SaveTo(dlg.FileName);
        }

        private bool SaveTo(string path)
        {
            try
            {
                ProjectFile.Save(path, BuildProjectData());
                _filePath = path;
                _dirty = false;
                _s.LastFolder = System.IO.Path.GetDirectoryName(path) ?? "";
                UpdateTitle();
                ShowStatus(Loc.L("Guardado: ", "Saved: ") + System.IO.Path.GetFileName(path));
                return true;
            }
            catch (Exception ex)
            {
                ShowError(Loc.L("Não foi possível guardar", "Could not save"), ex);
                return false;
            }
        }

        private bool ConfirmDiscard()
        {
            if (!_dirty) return true;
            var r = MessageBox.Show(this, Loc.L("Quer guardar as alterações ao guião?", "Save the changes to the script?"), "PROMPTSHOW",
                MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            if (r == MessageBoxResult.Cancel) return false;
            if (r == MessageBoxResult.Yes) return Save();
            return true;
        }

        private void Autosave()
        {
            if (!_dirty) return;
            try
            {
                var d = BuildProjectData();
                ProjectFile.Save(ProjectFile.AutosavePath, d);
            }
            catch (Exception ex) { Log.Error("Autosave", ex); }
        }

        public void EmergencyAutosave()
        {
            try { ProjectFile.Save(ProjectFile.AutosavePath, BuildProjectData()); } catch { }
        }

        private void New_Click(object sender, RoutedEventArgs e)
        {
            if (!ConfirmDiscard()) return;
            _filePath = null;
            LoadDocument(DocUtil.CreateEmpty(_s), Array.Empty<MarkerInfo>());
            Editor.Focus();
        }

        private void Open_Click(object sender, RoutedEventArgs e)
        {
            if (!ConfirmDiscard()) return;
            var dlg = new OpenFileDialog
            {
                Filter = ProjectFile.Filter + "|" + ProjectFile.ImportFilter,
                InitialDirectory = Directory.Exists(_s.LastFolder) ? _s.LastFolder : ""
            };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                if (dlg.FileName.EndsWith(ProjectFile.Extension, StringComparison.OrdinalIgnoreCase)) LoadProject(dlg.FileName);
                else ImportFile(dlg.FileName, replace: true);
            }
            catch (Exception ex) { ShowError(Loc.L("Não foi possível abrir", "Could not open"), ex); }
        }

        private void Save_Click(object sender, RoutedEventArgs e) => Save();
        private void SaveAs_Click(object sender, RoutedEventArgs e) => SaveAs();

        private void Import_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Filter = ProjectFile.ImportFilter,
                InitialDirectory = Directory.Exists(_s.LastFolder) ? _s.LastFolder : ""
            };
            if (dlg.ShowDialog(this) != true) return;
            try { AskImport(dlg.FileName); }
            catch (Exception ex) { ShowError(Loc.L("Não foi possível importar", "Could not import"), ex); }
        }

        private void AskImport(string path)
        {
            var r = MessageBox.Show(this,
                Loc.L("Como quer importar?\n\nSim = substituir o guião atual\nNão = inserir onde está o cursor", "How do you want to import?\n\nYes = replace the current script\nNo = insert at the cursor"),
                Loc.L("Importar ", "Import ") + System.IO.Path.GetFileName(path), MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            if (r == MessageBoxResult.Cancel) return;
            if (r == MessageBoxResult.Yes && !ConfirmDiscard()) return;
            ImportFile(path, r == MessageBoxResult.Yes);
        }

        private void ImportFile(string path, bool replace)
        {
            var ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
            FlowDocument doc;
            switch (ext)
            {
                case ".docx":
                    doc = DocxImporter.Load(path, _s);
                    DocUtil.NormalizeForPrompter(doc, _s, _s.PasteAdaptColors, _s.PasteNormalizeSize);
                    break;
                case ".rtf":
                    doc = DocUtil.FromRtfFile(path, _s);
                    DocUtil.NormalizeForPrompter(doc, _s, _s.PasteAdaptColors, _s.PasteNormalizeSize);
                    break;
                case ".pdf":
                    doc = DocUtil.FromPdf(path, _s);
                    break;
                default:
                    doc = DocUtil.FromPlainText(File.ReadAllText(path), _s);
                    break;
            }
            _s.LastFolder = System.IO.Path.GetDirectoryName(path) ?? "";
            if (replace)
            {
                _filePath = null;
                LoadDocument(doc, Array.Empty<MarkerInfo>());
                MarkDirty();
            }
            else
            {
                DocUtil.InsertDocument(Editor.Selection, doc);
            }
            ShowStatus(Loc.L("Importado: ", "Imported: ") + System.IO.Path.GetFileName(path));
        }

        private void Export_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new SaveFileDialog
            {
                Filter = Loc.L("RTF (abre no Word) (*.rtf)|*.rtf|Texto (*.txt)|*.txt", "RTF (opens in Word) (*.rtf)|*.rtf|Text (*.txt)|*.txt"),
                FileName = (_filePath != null ? System.IO.Path.GetFileNameWithoutExtension(_filePath) : Loc.L("guiao", "script")) + ".rtf",
                InitialDirectory = Directory.Exists(_s.LastFolder) ? _s.LastFolder : ""
            };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                var range = new TextRange(Editor.Document.ContentStart, Editor.Document.ContentEnd);
                if (dlg.FileName.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
                    File.WriteAllText(dlg.FileName, range.Text);
                else
                {
                    using var fs = File.Create(dlg.FileName);
                    range.Save(fs, DataFormats.Rtf);
                }
                ShowStatus(Loc.L("Exportado: ", "Exported: ") + System.IO.Path.GetFileName(dlg.FileName));
            }
            catch (Exception ex) { ShowError(Loc.L("Não foi possível exportar", "Could not export"), ex); }
        }

        // =====================================================================
        //  Helpers
        // =====================================================================

        private void MarkDirty()
        {
            if (_loadingDoc) return;
            if (!_dirty) { _dirty = true; UpdateTitle(); }
        }

        private void UpdateTitle()
        {
            var name = _filePath != null ? System.IO.Path.GetFileName(_filePath) : Loc.L("sem título", "untitled");
            Title = $"PROMPTSHOW — {name}{(_dirty ? " •" : "")}";
            FileNameText.Text = $"  ·  {name}{(_dirty ? " •" : "")}";
        }

        public void ShowStatus(string text, bool warning = false)
        {
            StatusText.Text = text;
            StatusText.Foreground = warning ? (Brush)FindResource("Accent2Brush") : (Brush)FindResource("TextBrush");
            _statusTimer.Stop();
            _statusTimer.Start();
        }

        private void ShowError(string title, Exception ex)
        {
            Log.Error(title, ex);
            MessageBox.Show(this, title + ":\n\n" + ex.Message, "PROMPTSHOW", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
