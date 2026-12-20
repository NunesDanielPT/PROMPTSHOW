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

        private static readonly Page[] Pages =
        {
            new("01", "Bem-vindo ao PROMPTSHOW",
                "O PROMPTSHOW põe o guião no teleponto e deixa-te controlá-lo com o teclado, um pedal, o telemóvel, o Companion ou até a voz do apresentador. Em dois minutos ficas a saber o essencial.",
                Array.Empty<string>()),
            new("02", "Escrever o guião",
                "Escreve ou cola o texto no editor, como no Word: letra, tamanho, cores, realce e alinhamento. Importar aceita Word, RTF, texto e PDF, e também podes arrastar ficheiros para o editor. Na vista \"Ajustar ao teleponto\" as linhas partem exatamente como no ecrã do apresentador.",
                new[] { "Ctrl + V", "Importar", "Ctrl + F  procurar" }),
            new("03", "Chaves: saltar para qualquer bloco",
                "Põe o cursor num parágrafo e carrega em Ctrl+K. Dás-lhe um nome e um atalho Shift + tecla. Ao vivo, esse atalho salta logo para lá — ideal quando o alinhamento muda à última hora.",
                new[] { "Ctrl + K", "Shift + tecla", "Shift + ← / →" }),
            new("04", "Ao vivo",
                "F5 entra no modo ao vivo: o teclado passa a controlar o texto e o editor fica protegido contra toques acidentais. Espaço anda e para, os números escolhem a velocidade e as setas andam para a frente ou para trás.",
                new[] { "F5", "Espaço", "1 – 9", "← →", "B  negro", "Esc  sair" }),
            new("05", "Saídas",
                "F8 liga as saídas. Em Definições › Saídas escolhes o monitor do teleponto (com espelho para o vidro), uma janela de teste, NDI ou uma placa Blackmagic. Cada saída tem o seu espelho, rotação e área útil.",
                new[] { "F8", "Definições › Saídas", "Identificar ecrãs" }),
            new("06", "Controlo remoto",
                "No telemóvel, abre o endereço que aparece em Definições › Controlo remoto (http://IP-do-PC:8095) — sem instalar nada. O Companion controla tudo por HTTP ou OSC, e um comando Xbox também serve.",
                new[] { "Telemóvel", "Companion", "Comando de jogos" }),
            new("07", "Seguir a voz",
                "Com F7, o texto segue a voz do apresentador e para quando ele para. O motor de voz (~60 MB) só é descarregado quando ativas esta opção, e vês o progresso do download. Qualquer tecla de transporte devolve-te o controlo.",
                new[] { "F7", "Definições › Voz" }),
            new("08", "Notas técnicas e segurança",
                "Ctrl+M transforma um parágrafo numa nota técnica: tu vês, o apresentador não. O guião é guardado sozinho e, se o computador falhar, ao abrir de novo é oferecida a recuperação. B esconde o texto num instante.",
                new[] { "Ctrl + M", "B", "Ctrl + S" }),
            new("09", "Pronto!",
                "Já sabes o essencial. Queres experimentar com um guião de exemplo, já com chaves e uma nota técnica? Podes rever esta introdução quando quiseres no botão ? ou em Definições.",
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
            Title = "Introdução — PROMPTSHOW";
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

            var skip = new Button { Content = "Saltar introdução", HorizontalAlignment = HorizontalAlignment.Left, Style = (Style)Application.Current.FindResource("IconButton"), FontSize = 13 };
            skip.Click += (_, _) => Close();
            bar.Children.Add(skip);

            Grid.SetColumn(_dots, 1);
            bar.Children.Add(_dots);

            var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            _prev = new Button { Content = "Anterior", MinWidth = 110, Margin = new Thickness(0, 0, 8, 0) };
            _example = new Button { Content = "Abrir guião de exemplo", Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(14, 6, 14, 6) };
            _next = new Button { Content = "Seguinte", MinWidth = 130, Style = (Style)Application.Current.FindResource("AccentButton"), IsDefault = true };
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
            try { _image.Source = new BitmapImage(new Uri($"pack://application:,,,/Assets/Intro/{p.Image}.png")); } catch { _image.Source = null; }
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
            _next.Content = i == Pages.Length - 1 ? "Começar" : (i == 0 ? "Vamos lá" : "Seguinte");

            if (!animate) return;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            _content.BeginAnimation(OpacityProperty, new DoubleAnimation(0.2, 1, TimeSpan.FromMilliseconds(260)) { EasingFunction = ease });
            _slide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(40 * dir, 0, TimeSpan.FromMilliseconds(320)) { EasingFunction = ease });
        }
    }
}
