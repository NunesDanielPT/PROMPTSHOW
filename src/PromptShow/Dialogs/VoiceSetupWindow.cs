using System;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PromptShow.Voice;

namespace PromptShow.Dialogs
{
    /// <summary>Downloads the voice engine + model on demand, showing a live log. DialogResult = true when installed.</summary>
    public sealed class VoiceSetupWindow : Window
    {
        private readonly string _lang;
        private readonly TextBox _log = new()
        {
            IsReadOnly = true, FontFamily = new FontFamily("Consolas"), FontSize = 12.5, TextWrapping = TextWrapping.NoWrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalContentAlignment = VerticalAlignment.Top, Padding = new Thickness(10)
        };
        private readonly ProgressBar _bar = new() { Height = 8, Minimum = 0, Maximum = 1, Margin = new Thickness(0, 12, 0, 0) };
        private readonly Button _start, _cancel;
        private CancellationTokenSource? _cts;
        private bool _done;

        public VoiceSetupWindow(string lang)
        {
            _lang = lang;
            var model = VoiceInstaller.ModelFor(lang);
            Title = Loc.L("Seguir a voz — instalar", "Voice follow — install");
            Width = 720;
            Height = 520;
            MinWidth = 560;
            MinHeight = 400;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;
            Background = (Brush)Application.Current.FindResource("BgBrush");
            Foreground = (Brush)Application.Current.FindResource("TextBrush");
            FontFamily = new FontFamily("Segoe UI");
            FontSize = 13;

            var root = new DockPanel { Margin = new Thickness(20) };
            var head = new StackPanel();
            head.Children.Add(new TextBlock { Text = Loc.L("Para seguir a voz é preciso descarregar:", "To follow the voice, these need to be downloaded:"), FontSize = 16, FontWeight = FontWeights.SemiBold });
            head.Children.Add(new TextBlock
            {
                Text = Loc.L($"•  Motor de reconhecimento de voz Vosk (offline, Apache-2.0)\n•  Modelo de voz em {model.Label} (~{model.SizeMb} MB)\n\n", $"•  Vosk speech recognition engine (offline, Apache-2.0)\n•  {model.Label} voice model (~{model.SizeMb} MB)\n\n") +
                       Loc.L("Só é descarregado agora, porque ativou esta opção. Depois de instalado funciona sem internet. ", "It is only downloaded now, because you turned this option on. Once installed it works offline. ") +
                       Loc.L("Fica em ", "It is stored in ") + VoiceInstaller.Root + Loc.L(" e pode ser apagado em Definições › Voz.", " and can be deleted in Settings › Voice follow."),
                TextWrapping = TextWrapping.Wrap,
                Foreground = (Brush)Application.Current.FindResource("MutedBrush"),
                Margin = new Thickness(0, 6, 0, 12)
            });
            DockPanel.SetDock(head, Dock.Top);
            root.Children.Add(head);

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
            _cancel = new Button { Content = Loc.L("Cancelar", "Cancel"), MinWidth = 100, Margin = new Thickness(0, 0, 8, 0) };
            _start = new Button { Content = Loc.L("Descarregar", "Download"), MinWidth = 140, Style = (Style)Application.Current.FindResource("AccentButton"), IsDefault = true };
            _cancel.Click += (_, _) => { if (_cts != null && !_done) _cts.Cancel(); else Close(); };
            _start.Click += Start_Click;
            buttons.Children.Add(_cancel);
            buttons.Children.Add(_start);
            DockPanel.SetDock(buttons, Dock.Bottom);
            root.Children.Add(buttons);

            DockPanel.SetDock(_bar, Dock.Bottom);
            root.Children.Add(_bar);
            root.Children.Add(_log);
            Content = root;

            Append(VoiceInstaller.IsInstalled(lang) ? Loc.L("Já está tudo instalado.", "Everything is already installed.") : Loc.L("Carregue em Descarregar para começar.", "Click Download to start."));
            Closing += (_, e) => { if (_cts != null && !_done) { _cts.Cancel(); } };
        }

        private void Append(string line)
        {
            _log.AppendText($"{DateTime.Now:HH:mm:ss}  {line}{Environment.NewLine}");
            _log.ScrollToEnd();
        }

        private async void Start_Click(object sender, RoutedEventArgs e)
        {
            if (_done) { DialogResult = true; return; }
            _start.IsEnabled = false;
            _cts = new CancellationTokenSource();
            var log = new Progress<string>(Append);
            var prog = new Progress<double>(p => _bar.Value = p);
            try
            {
                await System.Threading.Tasks.Task.Run(() => VoiceInstaller.InstallAsync(_lang, log, prog, _cts.Token));
                _done = true;
                Append(Loc.L("✓ Seguir a voz está pronto a usar. Carregue em F7 para ligar.", "✓ Voice follow is ready. Press F7 to turn it on."));
                _start.Content = Loc.L("Concluir", "Finish");
                _start.IsEnabled = true;
                _cancel.Content = Loc.L("Fechar", "Close");
            }
            catch (OperationCanceledException)
            {
                Append(Loc.L("Cancelado. Nada ficou ativo.", "Cancelled. Nothing was enabled."));
                _start.IsEnabled = true;
                _start.Content = Loc.L("Tentar outra vez", "Try again");
            }
            catch (Exception ex)
            {
                Append(Loc.L("✗ Erro: ", "✗ Error: ") + ex.Message);
                if (ex is System.Net.Http.HttpRequestException or System.IO.IOException)
                    Append(Loc.L("Verifique a ligação à internet e tente outra vez.", "Check the internet connection and try again."));
                else
                    Append(Loc.L("Tente outra vez. Se repetir, envie este log ao programador.", "Try again. If it happens again, send this log to the developer."));
                Core.Log.Error("Voice install", ex);
                _start.IsEnabled = true;
                _start.Content = Loc.L("Tentar outra vez", "Try again");
            }
            finally
            {
                _cts = _done ? _cts : null;
            }
        }
    }
}
