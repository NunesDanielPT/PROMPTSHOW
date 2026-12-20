using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using PromptShow.Core;

namespace PromptShow.Dialogs
{
    /// <summary>Create/edit a "chave". The shortcut is captured from a key press and always forced to Shift + key.</summary>
    public sealed class MarkerDialog : Window
    {
        private static readonly string[] Palette = { "#FF4D6D", "#FFB020", "#3DDC84", "#3DA9FC", "#B57BFF", "#FF7A45", "#2EC4B6", "#F15BB5", "#FFFFFF" };

        private readonly MarkerInfo _marker;
        private readonly Func<string, string?> _validate;
        private readonly TextBox _name = new() { Margin = new Thickness(0, 0, 0, 12) };
        private readonly Border _keyBox;
        private readonly TextBlock _keyText = new() { FontSize = 20, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center };
        private readonly TextBlock _error = new() { Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xB0, 0x20)), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
        private readonly WrapPanel _colors = new() { Margin = new Thickness(0, 0, 0, 12) };
        private string _key;
        private string _color;

        public MarkerDialog(MarkerInfo marker, Func<string, string?> validate, bool isNew)
        {
            _marker = marker;
            _validate = validate;
            _key = marker.Key;
            _color = marker.Color;

            Title = isNew ? Loc.L("Nova chave", "New jump key") : Loc.L("Editar chave", "Edit jump key");
            Width = 460;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;
            Background = (Brush)Application.Current.FindResource("BgBrush");
            Foreground = (Brush)Application.Current.FindResource("TextBrush");
            FontFamily = new FontFamily("Segoe UI");
            FontSize = 13;

            var root = new StackPanel { Margin = new Thickness(20) };

            root.Children.Add(new TextBlock { Text = Loc.L("Nome da chave", "Jump key name"), Style = (Style)Application.Current.FindResource("SectionTitle"), Margin = new Thickness(0, 0, 0, 6) });
            _name.Text = marker.Name;
            root.Children.Add(_name);

            root.Children.Add(new TextBlock { Text = Loc.L("Atalho (Shift + tecla)", "Shortcut (Shift + key)"), Style = (Style)Application.Current.FindResource("SectionTitle"), Margin = new Thickness(0, 0, 0, 6) });
            _keyBox = new Border
            {
                Background = (Brush)Application.Current.FindResource("PanelBrush"),
                BorderBrush = (Brush)Application.Current.FindResource("AccentBrush"),
                BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12),
                Focusable = true,
                Cursor = Cursors.Hand,
                FocusVisualStyle = null,
                Child = new StackPanel
                {
                    Children =
                    {
                        _keyText,
                        new TextBlock { Text = Loc.L("Clique aqui e carregue numa tecla (letra, número ou F1–F12). O Shift é acrescentado automaticamente.", "Click here and press a key (letter, number or F1–F12). Shift is added automatically."),
                                        Style = (Style)Application.Current.FindResource("Hint"), TextAlignment = TextAlignment.Center }
                    }
                }
            };
            _keyBox.MouseLeftButtonDown += (_, _) => _keyBox.Focus();
            _keyBox.PreviewKeyDown += KeyBox_PreviewKeyDown;
            _keyBox.GotKeyboardFocus += (_, _) => _keyBox.BorderBrush = (Brush)Application.Current.FindResource("Accent2Brush");
            _keyBox.LostKeyboardFocus += (_, _) => _keyBox.BorderBrush = (Brush)Application.Current.FindResource("AccentBrush");
            root.Children.Add(_keyBox);
            root.Children.Add(_error);

            root.Children.Add(new TextBlock { Text = Loc.L("Cor", "Colour"), Style = (Style)Application.Current.FindResource("SectionTitle") });
            foreach (var hex in Palette)
            {
                var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
                var swatch = new Border
                {
                    Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Background = brush, Margin = new Thickness(0, 0, 8, 0),
                    BorderThickness = new Thickness(3), Cursor = Cursors.Hand, Tag = hex
                };
                swatch.MouseLeftButtonDown += (_, _) => { _color = hex; RefreshColors(); };
                _colors.Children.Add(swatch);
            }
            root.Children.Add(_colors);

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) };
            var cancel = new Button { Content = Loc.L("Cancelar", "Cancel"), IsCancel = true, Margin = new Thickness(0, 0, 8, 0), MinWidth = 90 };
            var ok = new Button { Content = Loc.L("Guardar chave", "Save jump key"), IsDefault = true, MinWidth = 120, Style = (Style)Application.Current.FindResource("AccentButton") };
            ok.Click += Ok_Click;
            buttons.Children.Add(cancel);
            buttons.Children.Add(ok);
            root.Children.Add(buttons);

            Content = root;
            RefreshKey();
            RefreshColors();
            Loaded += (_, _) => { if (string.IsNullOrEmpty(_key)) _keyBox.Focus(); else { _name.Focus(); _name.SelectAll(); } };
        }

        private void KeyBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            var key = KeyMap.RealKey(e);
            if (KeyMap.IsModifierKey(key)) return;
            if (key is Key.Tab or Key.Enter or Key.Escape) return;
            e.Handled = true;
            var mods = ModifierKeys.Shift | (Keyboard.Modifiers & ModifierKeys.Control);
            _key = new KeySpec(key, mods).ToString();
            RefreshKey();
        }

        private void RefreshKey()
        {
            if (KeySpec.TryParse(_key, out var k))
            {
                _keyText.Text = k.Friendly();
                var err = _validate(_key);
                _error.Text = err ?? "";
            }
            else
            {
                _keyText.Text = Loc.L("carregue numa tecla…", "press a key…");
                _error.Text = "";
            }
        }

        private void RefreshColors()
        {
            foreach (Border b in _colors.Children)
                b.BorderBrush = (string)b.Tag == _color ? Brushes.White : Brushes.Transparent;
        }

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_name.Text)) { _error.Text = Loc.L("Dê um nome à chave.", "Give the jump key a name."); return; }
            if (!KeySpec.TryParse(_key, out _)) { _error.Text = Loc.L("Escolha um atalho: clique na caixa e carregue numa tecla.", "Choose a shortcut: click the box and press a key."); _keyBox.Focus(); return; }
            var err = _validate(_key);
            if (err != null) { _error.Text = err; return; }
            _marker.Name = _name.Text.Trim();
            _marker.Key = _key;
            _marker.Color = _color;
            DialogResult = true;
        }
    }
}
