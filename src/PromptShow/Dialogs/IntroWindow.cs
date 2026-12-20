using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace PromptShow.Dialogs
{
    /// <summary>Illustrated walkthrough, shown on first run and from Settings / the ? button.</summary>
    public sealed class IntroWindow : Window
    {
        private sealed record Page(string Image, string Title, string Body, string[] Keys);

        private static Page[] Pages => new[]
        {
            new Page("01", Loc.L("Bem-vindo ao PROMPTSHOW", "Welcome to PROMPTSHOW"),
                Loc.L("O PROMPTSHOW põe o guião no teleponto e deixa-te controlá-lo com o teclado, um pedal, o telemóvel, o Companion ou até a voz do apresentador. Em dois minutos ficas a saber o essencial.",
                      "PROMPTSHOW puts the script on the prompter and lets you drive it with the keyboard, a pedal, your phone, Companion or even the presenter's voice. In two minutes you will know the essentials."),
                Array.Empty<string>()),
            new Page("02", Loc.L("Escrever o guião", "Writing the script"),
                Loc.L("Escreve ou cola o texto no editor, como no Word: letra, tamanho, cores, realce e alinhamento. Importar aceita Word, RTF, texto e PDF, e também podes arrastar ficheiros para o editor. Na vista \"Ajustar ao teleponto\" as linhas partem exatamente como no ecrã do apresentador.",
                      "Type or paste the text into the editor, just like in Word: font, size, colours, highlight and alignment. Import takes Word, RTF, text and PDF, and you can also drag files into the editor. In the \"Fit to prompter\" view, lines break exactly as on the presenter's screen."),
                new[] { "Ctrl + V", Loc.L("Importar", "Import"), Loc.L("Ctrl + F  procurar", "Ctrl + F  find") }),
            new Page("03", Loc.L("Chaves: saltar para qualquer bloco", "Jump keys: go to any block"),
                Loc.L("Põe o cursor num parágrafo e carrega em Ctrl+K. Dás-lhe um nome e um atalho Shift + tecla. Ao vivo, esse atalho salta logo para lá — ideal quando o alinhamento muda à última hora.",
                      "Put the cursor in a paragraph and press Ctrl+K. Give it a name and a Shift + key shortcut. When live, that shortcut jumps straight there — perfect when the running order changes at the last minute."),
                new[] { "Ctrl + K", Loc.L("Shift + tecla", "Shift + key"), "Shift + ← / →" }),
            new Page("04", Loc.L("Ao vivo", "Going live"),
                Loc.L("F5 entra no modo ao vivo: o teclado passa a controlar o texto e o editor fica protegido contra toques acidentais. Espaço anda e para, os números escolhem a velocidade e as setas andam para a frente ou para trás.",
                      "F5 enters live mode: the keyboard now drives the text and the editor is protected from accidental edits. Space starts and stops, the numbers pick the speed and the arrows scroll forward or back."),
                new[] { "F5", Loc.L("Espaço", "Space"), "1 – 9", "← →", Loc.L("B  negro", "B  blackout"), Loc.L("Esc  sair", "Esc  leave") }),
            new Page("05", Loc.L("Saídas", "Outputs"),
                Loc.L("F8 liga as saídas. Em Definições › Saídas escolhes o monitor do teleponto (com espelho para o vidro), uma janela de teste, NDI ou uma placa Blackmagic. Cada saída tem o seu espelho, rotação e área útil.",
                      "F8 turns the outputs on. In Settings › Outputs you choose the prompter monitor (mirrored for the glass), a test window, NDI or a Blackmagic card. Each output has its own mirror, rotation and safe area."),
                new[] { "F8", Loc.L("Definições › Saídas", "Settings › Outputs"), Loc.L("Identificar ecrãs", "Identify screens") }),
            new Page("06", Loc.L("Controlo remoto", "Remote control"),
                Loc.L("No telemóvel, abre o endereço que aparece em Definições › Controlo remoto (http://IP-do-PC:8095) — sem instalar nada. O Companion controla tudo por HTTP ou OSC, e um comando Xbox também serve.",
                      "On your phone, open the address shown in Settings › Remote control (http://PC-IP:8095) — nothing to install. Companion controls everything over HTTP or OSC, and an Xbox controller works too."),
                new[] { Loc.L("Telemóvel", "Phone"), "Companion", Loc.L("Comando de jogos", "Gamepad") }),
            new Page("07", Loc.L("Seguir a voz", "Voice follow"),
                Loc.L("Com F7, o texto segue a voz do apresentador e para quando ele para. O motor de voz (~60 MB) só é descarregado quando ativas esta opção, e vês o progresso do download. Qualquer tecla de transporte devolve-te o controlo.",
                      "With F7, the text follows the presenter's voice and stops when they stop. The voice engine (~60 MB) is only downloaded when you turn this option on, and you can watch the download progress. Any transport key gives you control back."),
                new[] { "F7", Loc.L("Definições › Voz", "Settings › Voice follow") }),
            new Page("08", Loc.L("Notas técnicas e segurança", "Technical notes & safety"),
                Loc.L("Ctrl+M transforma um parágrafo numa nota técnica: tu vês, o apresentador não. O guião é guardado sozinho e, se o computador falhar, ao abrir de novo é oferecida a recuperação. B esconde o texto num instante.",
                      "Ctrl+M turns a paragraph into a technical note: you see it, the presenter doesn't. The script is saved automatically and, if the computer fails, recovery is offered when you open it again. B hides the text instantly."),
                new[] { "Ctrl + M", "B", "Ctrl + S" }),
            new Page("09", Loc.L("Pronto!", "You're ready!"),
                Loc.L("Já sabes o essencial. Queres experimentar com um guião de exemplo, já com chaves e uma nota técnica? Podes rever esta introdução quando quiseres no botão ? ou em Definições.",
                      "That's the essentials. Want to try it with an example script that already has jump keys and a technical note? You can watch this introduction again anytime from the ? button or in Settings."),
                Array.Empty<string>()),
        };

        private readonly Image _image = new() { Stretch = Stretch.Uniform };
        private readonly TextBlock _title = new() { FontSize = 26, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 18, 0, 8) };
        private readonly TextBlock _body = new() { FontSize = 15, TextWrapping = TextWrapping.Wrap, LineHeight = 23 };
        private readonly WrapPanel _keys = new() { Margin = new Thickness(0, 14, 0, 0) };
        private readonly StackPanel _dots = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        private readonly Button _prev, _next, _example;
        private readonly FrameworkElement _content;
        private readonly TranslateTransform _slide = new();
        private int _index;

        /// <summary>True when the user asked for the example script on the last page.</summary>
        public bool OpenExample { get; private set; }

        public IntroWindow()
        {
            Title = Loc.L("Introdução — PROMPTSHOW", "Introduction — PROMPTSHOW");
            Width = 1040;
            Height = 760;
            MinWidth = 820;
            MinHeight = 620;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;
            Background = (Brush)Application.Current.FindResource("BgBrush");
            Foreground = (Brush)Application.Current.FindResource("TextBrush");
            FontFamily = new FontFamily("Segoe UI");
            try { Icon = new BitmapImage(new Uri("pack://application:,,,/Assets/promptshow.ico")); } catch { }

            var root = new Grid { Margin = new Thickness(28, 22, 28, 18) };
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var stack = new Grid();
            stack.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            stack.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var imgBorder = new Border { CornerRadius = new CornerRadius(16), ClipToBounds = true, Child = _image };
            stack.Children.Add(imgBorder);
            var text = new StackPanel { MaxWidth = 860, HorizontalAlignment = HorizontalAlignment.Center };
            text.Children.Add(_title);
            text.Children.Add(_body);
            text.Children.Add(_keys);
            Grid.SetRow(text, 1);
            stack.Children.Add(text);
            stack.RenderTransform = _slide;
            _content = stack;
            root.Children.Add(stack);

            var bar = new Grid { Margin = new Thickness(0, 18, 0, 0) };
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var skip = new Button { Content = Loc.L("Saltar introdução", "Skip introduction"), HorizontalAlignment = HorizontalAlignment.Left, Style = (Style)Application.Current.FindResource("IconButton"), FontSize = 13 };
            skip.Click += (_, _) => Close();
            bar.Children.Add(skip);

            Grid.SetColumn(_dots, 1);
            bar.Children.Add(_dots);

            var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            _prev = new Button { Content = Loc.L("Anterior", "Previous"), MinWidth = 110, Margin = new Thickness(0, 0, 8, 0) };
            _example = new Button { Content = Loc.L("Abrir guião de exemplo", "Open example script"), Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(14, 6, 14, 6) };
            _next = new Button { Content = Loc.L("Seguinte", "Next"), MinWidth = 130, Style = (Style)Application.Current.FindResource("AccentButton"), IsDefault = true };
            _prev.Click += (_, _) => Go(_index - 1);
            _next.Click += (_, _) => { if (_index == Pages.Length - 1) Close(); else Go(_index + 1); };
            _example.Click += (_, _) => { OpenExample = true; Close(); };
            right.Children.Add(_prev);
            right.Children.Add(_example);
            right.Children.Add(_next);
            Grid.SetColumn(right, 2);
            bar.Children.Add(right);

            Grid.SetRow(bar, 1);
            root.Children.Add(bar);
            Content = root;

            for (int i = 0; i < Pages.Length; i++)
            {
                int n = i;
                var dot = new Ellipse { Width = 9, Height = 9, Margin = new Thickness(4), Cursor = Cursors.Hand };
                dot.MouseLeftButtonDown += (_, _) => Go(n);
                _dots.Children.Add(dot);
            }

            PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Right) { Go(_index + 1); e.Handled = true; }
                else if (e.Key == Key.Left) { Go(_index - 1); e.Handled = true; }
                else if (e.Key == Key.Escape) Close();
            };

            Show(0, false);
        }

        private void Go(int i)
        {
            if (i < 0 || i >= Pages.Length || i == _index) return;
            int dir = i > _index ? 1 : -1;
            _index = i;
            Show(i, true, dir);
        }

        private void Show(int i, bool animate, int dir = 1)
        {
            var p = Pages[i];
            try { _image.Source = new BitmapImage(new Uri($"pack://application:,,,/Assets/Intro/{(Loc.En ? "en/" : "")}{p.Image}.png")); } catch { _image.Source = null; }
            _title.Text = p.Title;
            _body.Text = p.Body;
            _keys.Children.Clear();
            foreach (var k in p.Keys)
            {
                _keys.Children.Add(new Border
                {
                    Background = (Brush)Application.Current.FindResource("Panel2Brush"),
                    BorderBrush = (Brush)Application.Current.FindResource("LineBrush"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(12, 5, 12, 5),
                    Margin = new Thickness(0, 0, 8, 8),
                    Child = new TextBlock { Text = k, FontFamily = new FontFamily("Consolas, Segoe UI"), FontSize = 14, FontWeight = FontWeights.SemiBold }
                });
            }
            for (int d = 0; d < _dots.Children.Count; d++)
            {
                var e = (Ellipse)_dots.Children[d];
                e.Fill = d == i ? (Brush)Application.Current.FindResource("AccentBrush") : (Brush)Application.Current.FindResource("LineBrush");
                e.Width = d == i ? 22 : 9;
            }
            _prev.Visibility = i == 0 ? Visibility.Hidden : Visibility.Visible;
            _example.Visibility = i == Pages.Length - 1 ? Visibility.Visible : Visibility.Collapsed;
            _next.Content = i == Pages.Length - 1 ? Loc.L("Começar", "Get started") : (i == 0 ? Loc.L("Vamos lá", "Let's go") : Loc.L("Seguinte", "Next"));

            if (!animate) return;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            _content.BeginAnimation(OpacityProperty, new DoubleAnimation(0.2, 1, TimeSpan.FromMilliseconds(260)) { EasingFunction = ease });
            _slide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(40 * dir, 0, TimeSpan.FromMilliseconds(320)) { EasingFunction = ease });
        }
    }
}
