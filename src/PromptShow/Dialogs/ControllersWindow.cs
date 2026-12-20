using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using PromptShow.Controllers;
using PromptShow.Remote;

namespace PromptShow.Dialogs
{
    /// <summary>
    /// vMix-style controller editor: pick a device on the left, see a drawing of it with what every button does,
    /// click (or press) a control to change it, keep several templates per device.
    /// </summary>
    public sealed class ControllersWindow : Window
    {
        private readonly AppSettings _s;
        private readonly ControllerHub _hub;

        private DeviceKind _dev = DeviceKind.ShuttlePro;
        private List<ControllerTemplate> _templates = new();
        private ControllerTemplate _work = new();
        private bool _workBuiltIn;
        private bool _dirty;
        private string? _sel;
        private bool _loading;

        private readonly ListBox _devices = new() { BorderThickness = new Thickness(0), Background = Brushes.Transparent };
        private readonly ComboBox _tplCombo = new() { MinWidth = 280, Margin = new Thickness(0, 0, 8, 0), VerticalContentAlignment = VerticalAlignment.Center };
        private readonly TextBlock _tplState = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0), FontSize = 12 };
        private readonly Button _useBtn, _saveBtn, _saveAsBtn, _deleteBtn, _exportBtn, _importBtn;
        private readonly StackPanel _deviceOptions = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        private readonly Canvas _canvas = new();
        private readonly Viewbox _view = new() { Stretch = Stretch.Uniform, Margin = new Thickness(8) };
        private readonly StackPanel _inspector = new() { Margin = new Thickness(16) };
        private readonly Dictionary<string, Border> _tiles = new();
        private readonly DispatcherTimer _statusTimer = new() { Interval = TimeSpan.FromSeconds(1) };

        /// <summary>Raised after a template was put in use or device settings changed (main window saves settings).</summary>
        public event Action? Applied;

        private Brush B(string key) => (Brush)Application.Current.FindResource(key);

        public ControllersWindow(AppSettings s, ControllerHub hub)
        {
            _s = s;
            _hub = hub;
            Title = Loc.L("Controladores — PROMPTSHOW", "Controllers — PROMPTSHOW");
            Width = 1320;
            Height = 800;
            MinWidth = 1000;
            MinHeight = 620;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;
            Background = B("BgBrush");
            Foreground = B("TextBrush");
            FontFamily = new FontFamily("Segoe UI");
            FontSize = 13;

            var root = new Grid();
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(230) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(330) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // ---------------- left: devices
            var left = new DockPanel { Background = B("PanelBrush") };
            var lt = new TextBlock { Text = Loc.L("DISPOSITIVOS", "DEVICES"), FontSize = 11, FontWeight = FontWeights.Bold, Foreground = B("MutedBrush"), Margin = new Thickness(16, 18, 16, 8) };
            DockPanel.SetDock(lt, Dock.Top);
            left.Children.Add(lt);
            foreach (DeviceKind d in Enum.GetValues(typeof(DeviceKind)))
                _devices.Items.Add(new ListBoxItem { Tag = d, Content = DeviceItem(d), Padding = new Thickness(12, 10, 12, 10) });
            _devices.SelectionChanged += (_, _) =>
            {
                if (_loading || _devices.SelectedItem is not ListBoxItem it) return;
                var d = (DeviceKind)it.Tag;
                if (d == _dev) return;
                if (!ConfirmDiscard()) { _loading = true; SelectDeviceItem(_dev); _loading = false; return; }
                LoadDevice(d);
            };
            left.Children.Add(_devices);
            root.Children.Add(left);

            // ---------------- centre: template bar + drawing
            var centre = new DockPanel { Margin = new Thickness(18, 16, 18, 8) };
            var bar = new WrapPanel { Orientation = Orientation.Horizontal };
            bar.Children.Add(new TextBlock { Text = Loc.L("Template:", "Template:"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0), FontWeight = FontWeights.SemiBold });
            _tplCombo.SelectionChanged += (_, _) =>
            {
                if (_loading || _tplCombo.SelectedItem is not ComboBoxItem it || it.Tag is not ControllerTemplate t) return;
                if (t.Name == _work.Name && t.BuiltIn == _workBuiltIn) return;
                if (!ConfirmDiscard()) { SelectTemplateItem(_work.Name, _workBuiltIn); return; }
                LoadTemplate(t);
            };
            bar.Children.Add(_tplCombo);
            _useBtn = Btn(Loc.L("✓ Usar este", "✓ Use this one"), Use_Click, accent: true);
            _saveBtn = Btn(Loc.L("Guardar", "Save"), (_, _) => Save(false));
            _saveAsBtn = Btn(Loc.L("Guardar como novo…", "Save as new…"), (_, _) => Save(true));
            _deleteBtn = Btn(Loc.L("Apagar", "Delete"), Delete_Click);
            _exportBtn = Btn(Loc.L("Exportar…", "Export…"), Export_Click);
            _importBtn = Btn(Loc.L("Importar…", "Import…"), Import_Click);
            foreach (var b in new[] { _useBtn, _saveBtn, _saveAsBtn, _deleteBtn, _exportBtn, _importBtn }) bar.Children.Add(b);
            bar.Children.Add(_tplState);
            DockPanel.SetDock(bar, Dock.Top);
            centre.Children.Add(bar);
            DockPanel.SetDock(_deviceOptions, Dock.Top);
            centre.Children.Add(_deviceOptions);

            _view.Child = _canvas;
            var stage = new Border
            {
                Background = new RadialGradientBrush(Color.FromRgb(0x1B, 0x1F, 0x28), Color.FromRgb(0x0F, 0x11, 0x15)),
                CornerRadius = new CornerRadius(10), Margin = new Thickness(0, 12, 0, 0), Child = _view,
                BorderBrush = B("LineBrush"), BorderThickness = new Thickness(1)
            };
            centre.Children.Add(stage);
            Grid.SetColumn(centre, 1);
            root.Children.Add(centre);

            // ---------------- right: inspector
            var right = new Border { Background = B("PanelBrush"), Child = new ScrollViewer { Content = _inspector, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } };
            Grid.SetColumn(right, 2);
            root.Children.Add(right);

            // ---------------- footer
            var foot = new DockPanel { Background = B("PanelBrush"), LastChildFill = true };
            var close = new Button { Content = Loc.L("Fechar", "Close"), MinWidth = 110, Margin = new Thickness(12, 10, 16, 10), IsCancel = true };
            close.Click += (_, _) => Close();
            DockPanel.SetDock(close, Dock.Right);
            foot.Children.Add(close);
            foot.Children.Add(new TextBlock
            {
                Text = Loc.L("Dica: carregue num botão do controlador (ou numa tecla) para o selecionar aqui. Com esta janela aberta os controladores não mexem no teleponto.",
                             "Tip: press a button on the controller (or a key) to select it here. While this window is open the controllers don't move the prompter."),
                Foreground = B("MutedBrush"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0), TextWrapping = TextWrapping.Wrap
            });
            Grid.SetRow(foot, 1);
            Grid.SetColumnSpan(foot, 3);
            root.Children.Add(foot);

            Content = root;

            _hub.Suspended = true;
            _hub.ControlPressed += OnHardwarePress;
            _statusTimer.Tick += (_, _) => RefreshDeviceStatus();
            _statusTimer.Start();
            Closing += OnClosingWindow;
            Closed += (_, _) => { _hub.Suspended = false; _hub.ControlPressed -= OnHardwarePress; _statusTimer.Stop(); };
            PreviewKeyDown += OnKey;

            var start = _hub.ShuttleKind ?? (_hub.MidiConnected ? DeviceKind.Midi : _hub.GamepadConnected ? DeviceKind.Gamepad : DeviceKind.ShuttlePro);
            LoadDevice(start);
        }

        private Button Btn(string text, RoutedEventHandler click, bool accent = false)
        {
            var b = new Button { Content = text, Margin = new Thickness(0, 0, 6, 0), Padding = new Thickness(12, 5, 12, 5) };
            if (accent) b.Style = (Style)Application.Current.FindResource("AccentButton");
            b.Click += click;
            return b;
        }

        // =====================================================================
        //  Devices
        // =====================================================================

        private FrameworkElement DeviceItem(DeviceKind d)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var icon = new TextBlock
            {
                Text = d switch { DeviceKind.Keyboard => "\uE765", DeviceKind.Gamepad => "\uE7FC", DeviceKind.Midi => "\uEC4F", _ => "\uE7F8" },
                FontFamily = (FontFamily)Application.Current.FindResource("IconFont"), FontSize = 20, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center
            };
            g.Children.Add(icon);
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = ControllerCatalog.DeviceName(d), FontWeight = FontWeights.SemiBold });
            var st = new TextBlock { FontSize = 11.5, Foreground = B("MutedBrush"), Tag = "status" };
            sp.Children.Add(st);
            Grid.SetColumn(sp, 1);
            g.Children.Add(sp);
            return g;
        }

        private void RefreshDeviceStatus()
        {
            foreach (ListBoxItem it in _devices.Items)
            {
                var d = (DeviceKind)it.Tag;
                if (it.Content is not Grid g || g.Children[1] is not StackPanel sp || sp.Children[1] is not TextBlock st) continue;
                bool on = _hub.IsConnected(d);
                st.Text = d == DeviceKind.Keyboard ? Loc.L("Sempre disponível", "Always available")
                    : on ? "● " + Loc.L("Ligado", "Connected") + (d == DeviceKind.Midi && _hub.MidiName != null ? " — " + _hub.MidiName : "")
                    : "○ " + Loc.L("Não ligado", "Not connected");
                st.Foreground = on ? B("OkBrush") : B("MutedBrush");
            }
        }

        private void SelectDeviceItem(DeviceKind d)
        {
            foreach (ListBoxItem it in _devices.Items)
                if ((DeviceKind)it.Tag == d) { _devices.SelectedItem = it; break; }
        }

        private void LoadDevice(DeviceKind d)
        {
            _dev = d;
            _loading = true;
            SelectDeviceItem(d);
            _loading = false;
            RefreshDeviceStatus();
            BuildDeviceOptions();
            ReloadTemplates();
            var active = _hub.Active(d);
            var match = _templates.FirstOrDefault(t => t.Name == active.Name) ?? _templates[0];
            LoadTemplate(match);
        }

        private void BuildDeviceOptions()
        {
            _deviceOptions.Children.Clear();
            CheckBox Check(string text, bool value, Action<bool> set)
            {
                var c = new CheckBox { Content = text, IsChecked = value, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 18, 0) };
                c.Click += (_, _) => { set(c.IsChecked == true); _hub.Apply(_s); Applied?.Invoke(); RefreshDeviceStatus(); };
                return c;
            }
            void Hint(string t) => _deviceOptions.Children.Add(new TextBlock { Text = t, Foreground = B("MutedBrush"), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxWidth = 640 });

            switch (_dev)
            {
                case DeviceKind.Keyboard:
                    Hint(Loc.L("Clique numa tecla para ver/mudar o que faz sozinha, com Shift ou com Ctrl. As chaves do guião (Shift + tecla) têm sempre prioridade.",
                               "Click a key to see/change what it does alone, with Shift or with Ctrl. Script jump keys (Shift + key) always win."));
                    break;
                case DeviceKind.ShuttlePro:
                case DeviceKind.ShuttleXpress:
                    _deviceOptions.Children.Add(Check(Loc.L("Usar ShuttlePro / ShuttleXpress", "Use ShuttlePro / ShuttleXpress"), _s.ShuttleEnabled, v => _s.ShuttleEnabled = v));
                    Hint(Loc.L("Funciona sem o software da Contour. Se o tiver aberto, desative lá o PROMPTSHOW para não fazer as coisas a dobrar.",
                               "Works without Contour's software. If you run it, disable it for PROMPTSHOW so actions don't happen twice."));
                    break;
                case DeviceKind.Gamepad:
                    _deviceOptions.Children.Add(Check(Loc.L("Usar comando Xbox", "Use Xbox controller"), _s.GamepadEnabled, v => _s.GamepadEnabled = v));
                    Hint(Loc.L("O stick esquerdo roda sempre o texto à mão.", "The left stick always jogs the text by hand."));
                    break;
                case DeviceKind.Midi:
                    _deviceOptions.Children.Add(Check(Loc.L("Usar MIDI", "Use MIDI"), _s.MidiEnabled, v => _s.MidiEnabled = v));
                    var inputs = MidiDevice.Inputs();
                    var combo = new ComboBox { MinWidth = 240, Margin = new Thickness(0, 0, 12, 0) };
                    combo.Items.Add(new ComboBoxItem { Content = Loc.L("— escolher entrada MIDI —", "— choose MIDI input —"), Tag = "" });
                    foreach (var name in inputs) combo.Items.Add(new ComboBoxItem { Content = name, Tag = name });
                    combo.SelectedIndex = Math.Max(0, inputs.IndexOf(_s.MidiInput) + 1);
                    combo.SelectionChanged += (_, _) =>
                    {
                        _s.MidiInput = (combo.SelectedItem as ComboBoxItem)?.Tag as string ?? "";
                        if (_s.MidiInput.Length > 0) _s.MidiEnabled = true;
                        BuildDeviceOptions();
                        _hub.Apply(_s);
                        Applied?.Invoke();
                        RefreshDeviceStatus();
                    };
                    _deviceOptions.Children.Add(combo);
                    if (inputs.Count == 0) Hint(Loc.L("Nenhum controlador MIDI encontrado.", "No MIDI controller found."));
                    else Hint(Loc.L("Carregue num pad/botão: aparece aqui e escolhe o que faz.", "Press a pad/button: it shows up here and you choose what it does."));
                    break;
            }
        }

        // =====================================================================
        //  Templates
        // =====================================================================

        private void ReloadTemplates()
        {
            _templates = TemplateStore.All(_dev);
            _loading = true;
            _tplCombo.Items.Clear();
            foreach (var t in _templates) _tplCombo.Items.Add(new ComboBoxItem { Content = t.DisplayName, Tag = t });
            _loading = false;
        }

        private void SelectTemplateItem(string name, bool builtIn)
        {
            _loading = true;
            foreach (ComboBoxItem it in _tplCombo.Items)
                if (it.Tag is ControllerTemplate t && t.Name == name && t.BuiltIn == builtIn) { _tplCombo.SelectedItem = it; break; }
            _loading = false;
        }

        private void LoadTemplate(ControllerTemplate t)
        {
            _work = t.Clone();
            _workBuiltIn = t.BuiltIn;
            _dirty = false;
            _work.MidiControls ??= _dev == DeviceKind.Midi ? new List<string>() : null;
            if (_dev == DeviceKind.Keyboard)
            {
                _work.Keys ??= KeyMap.Defaults();
                // the active keyboard template shows the keys really in use (Settings › Keys may have changed them)
                if (_hub.Active(DeviceKind.Keyboard).Name == t.Name && !SameKeys(_work.Keys, _s.Keys))
                {
                    _work.Keys = new Dictionary<string, string>(_s.Keys);
                    _dirty = true;
                }
            }
            SelectTemplateItem(t.Name, t.BuiltIn);
            if (_sel != null && !LayoutHas(_sel)) _sel = null;
            Redraw();
            UpdateTemplateState();
        }

        private static bool SameKeys(Dictionary<string, string> a, Dictionary<string, string> b) =>
            a.Count == b.Count && a.All(kv => b.TryGetValue(kv.Key, out var v) && v == kv.Value);

        private bool WorkInUse => _hub.Active(_dev).Name == _work.Name;

        private void UpdateTemplateState()
        {
            _saveBtn.IsEnabled = _dirty && !_workBuiltIn;
            _deleteBtn.IsEnabled = !_workBuiltIn;
            if (WorkInUse && !_dirty) { _tplState.Text = "● " + Loc.L("Em uso", "In use"); _tplState.Foreground = B("OkBrush"); }
            else if (_dirty) { _tplState.Text = "✎ " + Loc.L("Alterações por guardar", "Unsaved changes") + (_workBuiltIn ? Loc.L(" (guarde como novo)", " (save as new)") : ""); _tplState.Foreground = B("Accent2Brush"); }
            else { _tplState.Text = Loc.L("Não está em uso", "Not in use"); _tplState.Foreground = B("MutedBrush"); }
        }

        private void MarkDirty()
        {
            _dirty = true;
            UpdateTemplateState();
        }

        private bool ConfirmDiscard()
        {
            if (!_dirty) return true;
            var r = MessageBox.Show(this, Loc.L("Há alterações neste template que não foram guardadas. Guardar antes de mudar?", "This template has unsaved changes. Save before switching?"),
                "PROMPTSHOW", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            if (r == MessageBoxResult.Cancel) return false;
            if (r == MessageBoxResult.Yes) return Save(_workBuiltIn);
            _dirty = false;
            return true;
        }

        private bool Save(bool asNew)
        {
            if (asNew || _workBuiltIn)
            {
                var suggestion = _workBuiltIn ? _work.Name + Loc.L(" (meu)", " (mine)") : _work.Name + Loc.L(" (cópia)", " (copy)");
                var name = InputBox.Ask(this, Loc.L("Guardar template", "Save template"), Loc.L("Nome do novo template:", "Name of the new template:"), suggestion);
                if (string.IsNullOrWhiteSpace(name)) return false;
                name = name.Trim();
                if (TemplateStore.BuiltIns(_dev).Any(b => b.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
                {
                    MessageBox.Show(this, Loc.L("Esse nome é de um template predefinido. Escolha outro.", "That name belongs to a preset. Pick another one."), "PROMPTSHOW", MessageBoxButton.OK, MessageBoxImage.Information);
                    return false;
                }
                if (_templates.Any(t => !t.BuiltIn && t.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) &&
                    MessageBox.Show(this, Loc.L($"Já existe \"{name}\". Substituir?", $"\"{name}\" already exists. Replace it?"), "PROMPTSHOW", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                    return false;
                _work.Name = name;
            }
            _work.Device = _dev;
            try { TemplateStore.Save(_work); }
            catch (Exception ex)
            {
                MessageBox.Show(this, Loc.L("Não foi possível guardar: ", "Could not save: ") + ex.Message, "PROMPTSHOW", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }
            bool wasActive = _hub.Active(_dev).Name == _work.Name;
            _workBuiltIn = false;
            _dirty = false;
            ReloadTemplates();
            SelectTemplateItem(_work.Name, false);
            if (wasActive) { _hub.Use(_work.Clone(), _s); Applied?.Invoke(); }
            UpdateTemplateState();
            return true;
        }

        private void Use_Click(object sender, RoutedEventArgs e)
        {
            if (_dirty && !Save(_workBuiltIn)) return;
            var t = _work.Clone();
            t.BuiltIn = _workBuiltIn;
            _hub.Use(t, _s);
            Applied?.Invoke();
            UpdateTemplateState();
        }

        private void Delete_Click(object sender, RoutedEventArgs e)
        {
            if (_workBuiltIn) return;
            if (MessageBox.Show(this, Loc.L($"Apagar o template \"{_work.Name}\"?", $"Delete the template \"{_work.Name}\"?"), "PROMPTSHOW",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            bool wasActive = WorkInUse;
            TemplateStore.Delete(_work);
            _dirty = false;
            ReloadTemplates();
            if (wasActive) { _hub.Use(_templates[0], _s); Applied?.Invoke(); }
            LoadTemplate(_templates[0]);
        }

        private void Export_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new SaveFileDialog { Filter = Loc.L("Template PROMPTSHOW (*.json)|*.json", "PROMPTSHOW template (*.json)|*.json"), FileName = _work.Name + ".json" };
            if (dlg.ShowDialog(this) != true) return;
            try { TemplateStore.Export(_work, dlg.FileName); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "PROMPTSHOW", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }

        private void Import_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog { Filter = Loc.L("Template PROMPTSHOW (*.json)|*.json", "PROMPTSHOW template (*.json)|*.json") };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                var t = TemplateStore.Import(dlg.FileName);
                if (TemplateStore.BuiltIns(t.Device).Any(b => b.Name == t.Name)) t.Name += Loc.L(" (importado)", " (imported)");
                TemplateStore.Save(t);
                if (t.Device != _dev) { if (!ConfirmDiscard()) return; LoadDevice(t.Device); }
                ReloadTemplates();
                LoadTemplate(_templates.First(x => !x.BuiltIn && x.Name == t.Name));
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, Loc.L("Ficheiro inválido: ", "Invalid file: ") + ex.Message, "PROMPTSHOW", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void OnClosingWindow(object? sender, System.ComponentModel.CancelEventArgs e)
        {
            if (!ConfirmDiscard()) e.Cancel = true;
        }

        // =====================================================================
        //  Drawing
        // =====================================================================

        private bool LayoutHas(string id) =>
            _dev == DeviceKind.Midi ? (_work.MidiControls?.Contains(id) ?? false) : DeviceLayouts.For(_dev).Shapes.Any(s => s.Id == id);

        private DeviceLayout CurrentLayout()
        {
            if (_dev != DeviceKind.Midi) return DeviceLayouts.For(_dev);
            var list = _work.MidiControls ?? new List<string>();
            int cols = 6;
            int rows = Math.Max(2, (list.Count + cols - 1) / cols);
            var l = new DeviceLayout { Width = cols * 130 + 40, Height = rows * 110 + 40 };
            for (int i = 0; i < list.Count; i++)
                l.Shapes.Add(new ControlShape(list[i], MidiDevice.Describe(list[i]), 20 + (i % cols) * 130, 20 + (i / cols) * 110, 120, 100, ShapeKind.Button));
            return l;
        }

        private void Redraw()
        {
            _canvas.Children.Clear();
            _tiles.Clear();
            var l = CurrentLayout();
            _canvas.Width = l.Width;
            _canvas.Height = l.Height;

            var body = new LinearGradientBrush(Color.FromRgb(0x2E, 0x33, 0x40), Color.FromRgb(0x15, 0x18, 0x1F), 90);
            if (l.Body != null)
                _canvas.Children.Add(new Path { Data = Geometry.Parse(l.Body), Fill = body, Stroke = new SolidColorBrush(Color.FromRgb(0x44, 0x4A, 0x58)), StrokeThickness = 2 });
            else if (_dev == DeviceKind.Keyboard)
            {
                var r = new Rectangle { Width = l.Width, Height = l.Height, RadiusX = 18, RadiusY = 18, Fill = body, Stroke = new SolidColorBrush(Color.FromRgb(0x44, 0x4A, 0x58)), StrokeThickness = 2 };
                _canvas.Children.Add(r);
            }
            else if (_dev == DeviceKind.Midi && (l.Shapes.Count == 0))
            {
                var t = new TextBlock
                {
                    Text = Loc.L("Ainda não há botões.\nCarregue num pad, tecla ou botão do seu controlador MIDI\ne ele aparece aqui.", "No controls yet.\nPress a pad, key or button on your MIDI controller\nand it shows up here."),
                    Foreground = B("MutedBrush"), FontSize = 20, TextAlignment = TextAlignment.Center, Width = l.Width
                };
                Canvas.SetTop(t, l.Height / 2 - 40);
                _canvas.Children.Add(t);
            }

            Dictionary<Key, PrompterAction> plain = new(), shift = new(), ctrl = new();
            if (_dev == DeviceKind.Keyboard && _work.Keys != null)
            {
                foreach (var kv in _work.Keys)
                {
                    if (!Enum.TryParse<PrompterAction>(kv.Key, out var act)) continue;
                    foreach (var spec in KeyMap.ParseList(kv.Value))
                    {
                        if (spec.Modifiers == ModifierKeys.None) plain[spec.Key] = act;
                        else if (spec.Modifiers == ModifierKeys.Shift) shift[spec.Key] = act;
                        else if (spec.Modifiers == ModifierKeys.Control) ctrl[spec.Key] = act;
                    }
                }
            }

            foreach (var sh in l.Shapes)
            {
                FrameworkElement el = sh.Kind switch
                {
                    ShapeKind.Ring => RingTile(sh),
                    ShapeKind.Jog => JogTile(sh),
                    ShapeKind.Stick => StickTile(sh),
                    ShapeKind.Key => KeyTile(sh, plain, shift, ctrl),
                    _ => ButtonTile(sh)
                };
                Canvas.SetLeft(el, sh.X);
                Canvas.SetTop(el, sh.Y);
                _canvas.Children.Add(el);
            }
            ApplySelection();
            BuildInspector();
        }

        private Border Tile(ControlShape sh, double radius)
        {
            var b = new Border
            {
                Width = sh.W, Height = sh.H, CornerRadius = new CornerRadius(radius), Cursor = Cursors.Hand,
                Background = new SolidColorBrush(Color.FromRgb(0x23, 0x27, 0x31)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x4A, 0x50, 0x5E)), BorderThickness = new Thickness(1.5),
                ToolTip = sh.Name, Tag = sh.Id
            };
            b.MouseLeftButtonDown += (_, e) => { Select(sh.Id); e.Handled = true; };
            _tiles[sh.Id] = b;
            return b;
        }

        private FrameworkElement ButtonTile(ControlShape sh)
        {
            var b = Tile(sh, sh.Kind == ShapeKind.Round ? sh.W / 2 : 8);
            var bind = _work.Find(sh.Id);
            var g = new Grid();
            var name = sh.Kind == ShapeKind.Round ? sh.Name : (sh.Id.StartsWith("B") && sh.Id.Length <= 3 ? sh.Id.Substring(1) : _dev == DeviceKind.Midi ? sh.Name : sh.Id);
            g.Children.Add(new TextBlock { Text = name, FontSize = sh.Kind == ShapeKind.Round ? 11 : 10.5, Foreground = B("MutedBrush"), Margin = new Thickness(6, 3, 0, 0), HorizontalAlignment = sh.Kind == ShapeKind.Round ? HorizontalAlignment.Center : HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false });
            g.Children.Add(new TextBlock
            {
                Text = bind?.Cmd is RemoteCommand c ? ControllerCatalog.Short(c, bind.Arg) : "—",
                Foreground = bind?.Cmd != null ? B("Accent2Brush") : B("MutedBrush"),
                FontWeight = FontWeights.SemiBold, FontSize = sh.H < 50 ? 12 : 13.5, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, sh.H < 50 ? 10 : 12, 4, 2), IsHitTestVisible = false
            });
            b.Child = g;
            return b;
        }

        private FrameworkElement KeyTile(ControlShape sh, Dictionary<Key, PrompterAction> plain, Dictionary<Key, PrompterAction> shift, Dictionary<Key, PrompterAction> ctrl)
        {
            var b = Tile(sh, 6);
            var g = new Grid();
            g.Children.Add(new TextBlock { Text = sh.Name, FontSize = 11, Foreground = B("MutedBrush"), Margin = new Thickness(5, 2, 0, 0), VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false });
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(3, 0, 3, 3), IsHitTestVisible = false };
            if (plain.TryGetValue(sh.Key, out var a))
                sp.Children.Add(new TextBlock { Text = ControllerCatalog.Short(a), FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = B("Accent2Brush"), TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Center });
            if (shift.TryGetValue(sh.Key, out var sa))
                sp.Children.Add(new TextBlock { Text = "⇧ " + ControllerCatalog.Short(sa), FontSize = 9.5, Foreground = new SolidColorBrush(Color.FromRgb(0x6F, 0xB7, 0xFF)), TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Center });
            if (ctrl.TryGetValue(sh.Key, out var ca))
                sp.Children.Add(new TextBlock { Text = "^ " + ControllerCatalog.Short(ca), FontSize = 9.5, Foreground = new SolidColorBrush(Color.FromRgb(0xC0, 0x8B, 0xFF)), TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Center });
            g.Children.Add(sp);
            if (plain.ContainsKey(sh.Key) || shift.ContainsKey(sh.Key) || ctrl.ContainsKey(sh.Key))
                ((SolidColorBrush)b.Background).Color = Color.FromRgb(0x2A, 0x2A, 0x24);
            b.Child = g;
            return b;
        }

        private FrameworkElement RingTile(ControlShape sh)
        {
            // the ring is a thick circle; its centre is left free for the jog wheel
            var g = new Grid { Width = sh.W, Height = sh.H, Background = null };
            var ring = new Ellipse { Stroke = new SolidColorBrush(Color.FromRgb(0x30, 0x35, 0x41)), StrokeThickness = 36, Cursor = Cursors.Hand, ToolTip = sh.Name };
            ring.MouseLeftButtonDown += (_, e) => { Select(sh.Id); e.Handled = true; };
            g.Children.Add(ring);
            g.Children.Add(new Ellipse { Stroke = new SolidColorBrush(Color.FromRgb(0x4A, 0x50, 0x5E)), StrokeThickness = 1.5, IsHitTestVisible = false });
            for (int i = -7; i <= 7; i++)
            {
                double ang = (i * 15 - 90) * Math.PI / 180, r = sh.W / 2 - 18;
                var dot = new Ellipse { Width = i == 0 ? 7 : 4, Height = i == 0 ? 7 : 4, Fill = i == 0 ? B("Accent2Brush") : B("MutedBrush"), IsHitTestVisible = false, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
                dot.Margin = new Thickness(sh.W / 2 + Math.Cos(ang) * r - dot.Width / 2, sh.H / 2 + Math.Sin(ang) * r - dot.Height / 2, 0, 0);
                g.Children.Add(dot);
            }
            var label = _work.RingMode == "speed"
                ? Loc.L($"◀ Anel: velocidade até {_work.ShuttleMaxSpeed:0} ▶", $"◀ Ring: speed up to {_work.ShuttleMaxSpeed:0} ▶")
                : Loc.L("Anel: desligado", "Ring: off");
            g.Children.Add(new TextBlock { Text = label, Foreground = _work.RingMode == "speed" ? B("Accent2Brush") : B("MutedBrush"), FontWeight = FontWeights.SemiBold, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, -26), IsHitTestVisible = false });
            var holder = new Border { Child = g, Tag = sh.Id, BorderThickness = new Thickness(0), CornerRadius = new CornerRadius(sh.W / 2) };
            _tiles[sh.Id] = holder;
            return holder;
        }

        private FrameworkElement JogTile(ControlShape sh)
        {
            var b = Tile(sh, sh.W / 2);
            b.Background = new RadialGradientBrush(Color.FromRgb(0x3A, 0x3F, 0x4C), Color.FromRgb(0x1B, 0x1E, 0x26));
            var label = _work.JogMode switch
            {
                "line" => Loc.L("Roda:\nlinha a linha", "Jog:\nline by line"),
                "speed" => Loc.L("Roda:\nafinar velocidade", "Jog:\nfine speed"),
                _ => Loc.L("Roda:\ndesligada", "Jog:\noff")
            };
            b.Child = new TextBlock { Text = label, Foreground = _work.JogMode == "none" ? B("MutedBrush") : B("Accent2Brush"), FontWeight = FontWeights.SemiBold, FontSize = 12.5, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
            return b;
        }

        private FrameworkElement StickTile(ControlShape sh)
        {
            var b = Tile(sh, sh.W / 2);
            b.Background = new RadialGradientBrush(Color.FromRgb(0x3A, 0x3F, 0x4C), Color.FromRgb(0x1B, 0x1E, 0x26));
            b.Child = new TextBlock { Text = Loc.L("Stick:\nrodar texto", "Stick:\njog text"), Foreground = B("Accent2Brush"), FontWeight = FontWeights.SemiBold, FontSize = 12, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
            return b;
        }

        private void Select(string id)
        {
            _sel = id;
            ApplySelection();
            BuildInspector();
        }

        private void ApplySelection()
        {
            foreach (var (id, b) in _tiles)
            {
                bool on = id == _sel;
                if (b.Child is Grid g && g.Children.Count > 0 && g.Children[0] is Ellipse ring && b.Tag as string == "Ring")
                {
                    ring.Stroke = on ? new SolidColorBrush(Color.FromRgb(0x4A, 0x3E, 0x20)) : new SolidColorBrush(Color.FromRgb(0x30, 0x35, 0x41));
                    continue;
                }
                b.BorderBrush = on ? B("Accent2Brush") : new SolidColorBrush(Color.FromRgb(0x4A, 0x50, 0x5E));
                b.BorderThickness = new Thickness(on ? 3 : 1.5);
            }
        }

        private void Flash(string id)
        {
            if (!_tiles.TryGetValue(id, out var b)) return;
            var brush = new SolidColorBrush(Color.FromRgb(0xFF, 0x4D, 0x6D));
            var flash = new Border { Width = b.ActualWidth > 0 ? b.ActualWidth : b.Width, Height = b.ActualHeight > 0 ? b.ActualHeight : b.Height, CornerRadius = b.CornerRadius, Background = brush, IsHitTestVisible = false, Opacity = 0.75 };
            Canvas.SetLeft(flash, Canvas.GetLeft(b));
            Canvas.SetTop(flash, Canvas.GetTop(b));
            _canvas.Children.Add(flash);
            var anim = new DoubleAnimation(0.75, 0, TimeSpan.FromMilliseconds(450));
            anim.Completed += (_, _) => _canvas.Children.Remove(flash);
            flash.BeginAnimation(OpacityProperty, anim);
        }

        // =====================================================================
        //  Hardware → select
        // =====================================================================

        private void OnHardwarePress(DeviceKind dev, string control)
        {
            if (!IsLoaded) return;
            if (dev != _dev)
            {
                if (_dirty) return;
                LoadDevice(dev);
            }
            if (dev == DeviceKind.Midi && _work.MidiControls != null && !_work.MidiControls.Contains(control))
            {
                _work.MidiControls.Add(control);
                MarkDirty();
                _sel = control;
                Redraw();
            }
            else if (control != _sel) Select(control);
            Flash(control);
        }

        private void OnKey(object sender, KeyEventArgs e)
        {
            if (_dev != DeviceKind.Keyboard || Keyboard.FocusedElement is TextBox || Keyboard.FocusedElement is ComboBox) return;
            var key = KeyMap.RealKey(e);
            if (key == Key.Escape) return;
            if (KeyMap.IsModifierKey(key)) return;
            var shape = DeviceLayouts.For(DeviceKind.Keyboard).Shapes.FirstOrDefault(s => s.Key == key);
            if (shape == null) return;
            Select(shape.Id);
            Flash(shape.Id);
            e.Handled = true;
        }

        // =====================================================================
        //  Inspector
        // =====================================================================

        private TextBlock Section(string t) => new() { Text = t, FontSize = 11, FontWeight = FontWeights.Bold, Foreground = B("MutedBrush"), Margin = new Thickness(0, 18, 0, 6) };

        private void BuildInspector()
        {
            _inspector.Children.Clear();
            _inspector.Children.Add(new TextBlock { Text = ControllerCatalog.DeviceName(_dev), FontSize = 20, FontWeight = FontWeights.SemiBold });
            _inspector.Children.Add(new TextBlock { Text = _work.DisplayName.Trim(), Foreground = B("MutedBrush"), Margin = new Thickness(0, 2, 0, 0), TextWrapping = TextWrapping.Wrap });

            var shape = _sel == null ? null : CurrentLayout().Shapes.FirstOrDefault(s => s.Id == _sel);
            if (shape == null)
            {
                _inspector.Children.Add(new TextBlock
                {
                    Text = Loc.L("Clique num botão do desenho — ou carregue nele no controlador — para escolher o que faz.",
                                 "Click a button on the drawing — or press it on the controller — to choose what it does."),
                    TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 24, 0, 0), Foreground = B("MutedBrush")
                });
                AddSummary();
                return;
            }

            _inspector.Children.Add(Section(Loc.L("CONTROLO SELECIONADO", "SELECTED CONTROL")));
            _inspector.Children.Add(new TextBlock { Text = shape.Name, FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = B("Accent2Brush") });

            switch (shape.Kind)
            {
                case ShapeKind.Key: KeyInspector(shape); break;
                case ShapeKind.Ring: RingInspector(); break;
                case ShapeKind.Jog: JogInspector(); break;
                case ShapeKind.Stick:
                    _inspector.Children.Add(new TextBlock { Text = Loc.L("Empurre para cima/baixo para rodar o texto à mão. Quanto mais empurra, mais depressa.", "Push up/down to jog the text by hand. The further you push, the faster."), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) });
                    break;
                default: ButtonInspector(shape); break;
            }
        }

        private void AddSummary()
        {
            if (_dev is DeviceKind.Keyboard) return;
            var used = _work.Bindings.Where(b => b.Cmd != null).ToList();
            if (used.Count == 0) return;
            _inspector.Children.Add(Section(Loc.L("NESTE TEMPLATE", "IN THIS TEMPLATE")));
            var names = CurrentLayout().Shapes.ToDictionary(s => s.Id, s => s.Name);
            foreach (var b in used.OrderBy(b => names.Keys.ToList().IndexOf(b.Control)))
            {
                var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
                var n = new TextBlock { Text = names.TryGetValue(b.Control, out var nm) ? nm : b.Control, Foreground = B("MutedBrush"), Width = 110 };
                row.Children.Add(n);
                row.Children.Add(new TextBlock { Text = ControllerCatalog.Short(b.Cmd!.Value, b.Arg), TextTrimming = TextTrimming.CharacterEllipsis });
                _inspector.Children.Add(row);
            }
        }

        private void ButtonInspector(ControlShape shape)
        {
            var bind = _work.Find(shape.Id);
            _inspector.Children.Add(Section(Loc.L("AÇÃO", "ACTION")));
            var combo = new ComboBox();
            combo.Items.Add(new ComboBoxItem { Content = Loc.L("— nada —", "— nothing —"), Tag = null });
            foreach (var c in ControllerCatalog.Commands) combo.Items.Add(new ComboBoxItem { Content = ControllerCatalog.Label(c), Tag = c });
            combo.SelectedIndex = bind?.Cmd is RemoteCommand cur ? Array.IndexOf(ControllerCatalog.Commands, cur) + 1 : 0;
            _inspector.Children.Add(combo);

            var argPanel = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
            _inspector.Children.Add(argPanel);

            void BuildArg()
            {
                argPanel.Children.Clear();
                if ((combo.SelectedItem as ComboBoxItem)?.Tag is not RemoteCommand c || !ControllerCatalog.NeedsArg(c)) return;
                var (label, min, max, def) = c switch
                {
                    RemoteCommand.SpeedPreset => (Loc.L("Velocidade (1 a 9)", "Speed (1 to 9)"), 1.0, 9.0, 5.0),
                    RemoteCommand.SpeedSet => (Loc.L("Velocidade em px/s", "Speed in px/s"), 1.0, 2000.0, 100.0),
                    RemoteCommand.Marker => (Loc.L("Número da chave (pela ordem no guião)", "Jump key number (order in the script)"), 1.0, 99.0, 1.0),
                    _ => (Loc.L("Posição em %", "Position in %"), 0.0, 100.0, 50.0)
                };
                argPanel.Children.Add(new TextBlock { Text = label, Foreground = B("MutedBrush"), Margin = new Thickness(0, 0, 0, 4) });
                var cur = _work.Find(shape.Id);
                var box = new TextBox { Text = (cur != null && cur.Cmd == c ? cur.Arg : def).ToString("0"), Width = 100, HorizontalAlignment = HorizontalAlignment.Left };
                box.TextChanged += (_, _) =>
                {
                    if (!double.TryParse(box.Text, out var v)) return;
                    v = Math.Clamp(v, min, max);
                    _work.Set(shape.Id, c, v);
                    MarkDirty();
                    RefreshTile();
                };
                argPanel.Children.Add(box);
                if (cur == null || cur.Cmd != c) _work.Set(shape.Id, c, def);
            }

            combo.SelectionChanged += (_, _) =>
            {
                var c = (combo.SelectedItem as ComboBoxItem)?.Tag as RemoteCommand?;
                _work.Set(shape.Id, c, 0);
                BuildArg();
                MarkDirty();
                RefreshTile();
            };
            BuildArg();

            if (_dev == DeviceKind.Midi)
            {
                var rm = new Button { Content = Loc.L("Remover este controlo", "Remove this control"), Margin = new Thickness(0, 22, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(12, 5, 12, 5) };
                rm.Click += (_, _) =>
                {
                    _work.MidiControls?.Remove(shape.Id);
                    _work.Set(shape.Id, null, 0);
                    _sel = null;
                    MarkDirty();
                    Redraw();
                };
                _inspector.Children.Add(rm);
            }
        }

        private void RefreshTile()
        {
            // cheap: redraw everything but keep the inspector (it holds focus)
            var keep = _inspector.Children.Cast<UIElement>().ToList();
            Redraw();
            _inspector.Children.Clear();
            foreach (var c in keep) _inspector.Children.Add(c);
        }

        private void KeyInspector(ControlShape shape)
        {
            _work.Keys ??= KeyMap.Defaults();
            void Row(string title, ModifierKeys mods)
            {
                _inspector.Children.Add(Section(title));
                var spec = new KeySpec(shape.Key, mods);
                PrompterAction? current = null;
                foreach (var kv in _work.Keys!)
                    if (Enum.TryParse<PrompterAction>(kv.Key, out var a) && KeyMap.ParseList(kv.Value).Any(k => k.Equals(spec))) { current = a; break; }

                var combo = new ComboBox();
                combo.Items.Add(new ComboBoxItem { Content = Loc.L("— nada —", "— nothing —"), Tag = null });
                foreach (PrompterAction a in Enum.GetValues(typeof(PrompterAction)))
                    combo.Items.Add(new ComboBoxItem { Content = KeyMap.Label(a), Tag = a });
                combo.SelectedIndex = current.HasValue ? (int)current.Value + 1 : 0;
                combo.SelectionChanged += (_, _) =>
                {
                    var chosen = (combo.SelectedItem as ComboBoxItem)?.Tag as PrompterAction?;
                    foreach (var k in _work.Keys!.Keys.ToList())
                    {
                        var list = KeyMap.ParseList(_work.Keys[k]);
                        if (list.RemoveAll(x => x.Equals(spec)) > 0) _work.Keys[k] = string.Join("|", list.Select(x => x.ToString()));
                    }
                    if (chosen.HasValue)
                    {
                        var name = chosen.Value.ToString();
                        var list = _work.Keys.TryGetValue(name, out var v) ? KeyMap.ParseList(v) : new List<KeySpec>();
                        list.Add(spec);
                        _work.Keys[name] = string.Join("|", list.Select(x => x.ToString()));
                    }
                    MarkDirty();
                    RefreshTile();
                };
                _inspector.Children.Add(combo);
            }
            Row(Loc.L("SOZINHA", "ON ITS OWN"), ModifierKeys.None);
            Row(Loc.L("COM SHIFT", "WITH SHIFT"), ModifierKeys.Shift);
            Row(Loc.L("COM CTRL", "WITH CTRL"), ModifierKeys.Control);
            _inspector.Children.Add(new TextBlock
            {
                Text = Loc.L("Uma tecla só pode ter uma ação em cada linha. Ao escolher aqui, sai de onde estava.", "A key can only have one action per row. Choosing it here removes it from where it was."),
                TextWrapping = TextWrapping.Wrap, Foreground = B("MutedBrush"), Margin = new Thickness(0, 14, 0, 0), FontSize = 12
            });
        }

        private void RingInspector()
        {
            _inspector.Children.Add(Section(Loc.L("O QUE FAZ", "WHAT IT DOES")));
            var combo = new ComboBox();
            combo.Items.Add(new ComboBoxItem { Content = Loc.L("Velocidade variável (rodar = andar, largar = parar)", "Variable speed (turn = run, let go = stop)"), Tag = "speed" });
            combo.Items.Add(new ComboBoxItem { Content = Loc.L("Desligado", "Off"), Tag = "none" });
            combo.SelectedIndex = _work.RingMode == "speed" ? 0 : 1;
            combo.SelectionChanged += (_, _) => { _work.RingMode = (string)((ComboBoxItem)combo.SelectedItem).Tag; MarkDirty(); RefreshTile(); };
            _inspector.Children.Add(combo);

            _inspector.Children.Add(Section(Loc.L("VELOCIDADE MÁXIMA (ANEL TODO RODADO)", "TOP SPEED (RING FULLY TURNED)")));
            var val = new TextBlock { Text = $"{_work.ShuttleMaxSpeed:0} px/s" };
            var slider = new Slider { Minimum = 50, Maximum = 1500, Value = _work.ShuttleMaxSpeed, TickFrequency = 50, IsSnapToTickEnabled = true };
            slider.ValueChanged += (_, _) => { _work.ShuttleMaxSpeed = slider.Value; val.Text = $"{slider.Value:0} px/s"; MarkDirty(); };
            slider.PreviewMouseUp += (_, _) => RefreshTile();
            _inspector.Children.Add(slider);
            _inspector.Children.Add(val);
            _inspector.Children.Add(new TextBlock
            {
                Text = Loc.L("Rode para a direita para andar para a frente e para a esquerda para trás. Quanto mais roda, mais depressa. Ao largar, o texto para e volta à velocidade que tinha.",
                             "Turn right to go forward, left to go back. The further you turn, the faster. Let go and the text stops and returns to its previous speed."),
                TextWrapping = TextWrapping.Wrap, Foreground = B("MutedBrush"), Margin = new Thickness(0, 12, 0, 0), FontSize = 12
            });
        }

        private void JogInspector()
        {
            _inspector.Children.Add(Section(Loc.L("O QUE FAZ", "WHAT IT DOES")));
            var combo = new ComboBox();
            combo.Items.Add(new ComboBoxItem { Content = Loc.L("Avançar/recuar linha a linha", "Move line by line"), Tag = "line" });
            combo.Items.Add(new ComboBoxItem { Content = Loc.L("Afinar a velocidade", "Fine-tune the speed"), Tag = "speed" });
            combo.Items.Add(new ComboBoxItem { Content = Loc.L("Desligada", "Off"), Tag = "none" });
            combo.SelectedIndex = _work.JogMode switch { "line" => 0, "speed" => 1, _ => 2 };
            combo.SelectionChanged += (_, _) => { _work.JogMode = (string)((ComboBoxItem)combo.SelectedItem).Tag; MarkDirty(); RefreshTile(); };
            _inspector.Children.Add(combo);
        }
    }

    /// <summary>Tiny text prompt.</summary>
    public static class InputBox
    {
        public static string? Ask(Window owner, string title, string label, string initial)
        {
            var w = new Window
            {
                Title = title, Owner = owner, Width = 440, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false,
                Background = (Brush)Application.Current.FindResource("BgBrush"), Foreground = (Brush)Application.Current.FindResource("TextBrush"),
                FontFamily = new FontFamily("Segoe UI"), FontSize = 13
            };
            var sp = new StackPanel { Margin = new Thickness(20) };
            sp.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 0, 0, 6) });
            var box = new TextBox { Text = initial };
            sp.Children.Add(box);
            var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
            var cancel = new Button { Content = Loc.L("Cancelar", "Cancel"), MinWidth = 90, IsCancel = true, Margin = new Thickness(0, 0, 8, 0) };
            var ok = new Button { Content = "OK", MinWidth = 90, IsDefault = true, Style = (Style)Application.Current.FindResource("AccentButton") };
            ok.Click += (_, _) => w.DialogResult = true;
            bar.Children.Add(cancel);
            bar.Children.Add(ok);
            sp.Children.Add(bar);
            w.Content = sp;
            w.Loaded += (_, _) => { box.Focus(); box.SelectAll(); };
            return w.ShowDialog() == true ? box.Text : null;
        }
    }
}
