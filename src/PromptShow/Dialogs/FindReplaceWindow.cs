using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace PromptShow.Dialogs
{
    public sealed class FindReplaceWindow : Window
    {
        private readonly RichTextBox _editor;
        private readonly TextBox _find = new() { Margin = new Thickness(0, 0, 0, 10) };
        private readonly TextBox _replace = new() { Margin = new Thickness(0, 0, 0, 10) };
        private readonly CheckBox _case = new() { Content = "Maiúsculas/minúsculas iguais" };
        private readonly TextBlock _info = new() { Margin = new Thickness(0, 8, 0, 0) };

        public FindReplaceWindow(RichTextBox editor)
        {
            _editor = editor;
            Title = "Procurar e substituir";
            Width = 420;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = (Brush)Application.Current.FindResource("BgBrush");
            Foreground = (Brush)Application.Current.FindResource("TextBrush");
            FontFamily = new FontFamily("Segoe UI");
            FontSize = 13;

            var root = new StackPanel { Margin = new Thickness(18) };
            root.Children.Add(new TextBlock { Text = "Procurar", Margin = new Thickness(0, 0, 0, 4) });
            root.Children.Add(_find);
            root.Children.Add(new TextBlock { Text = "Substituir por", Margin = new Thickness(0, 0, 0, 4) });
            root.Children.Add(_replace);
            root.Children.Add(_case);

            var row = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
            var next = new Button { Content = "Procurar seguinte", IsDefault = true, Margin = new Thickness(0, 0, 6, 6), Style = (Style)Application.Current.FindResource("AccentButton") };
            var rep = new Button { Content = "Substituir", Margin = new Thickness(0, 0, 6, 6) };
            var all = new Button { Content = "Substituir tudo", Margin = new Thickness(0, 0, 6, 6) };
            var close = new Button { Content = "Fechar", IsCancel = true, Margin = new Thickness(0, 0, 6, 6) };
            next.Click += (_, _) => FindNext(true);
            rep.Click += (_, _) => ReplaceOne();
            all.Click += (_, _) => ReplaceAll();
            close.Click += (_, _) => Close();
            row.Children.Add(next);
            row.Children.Add(rep);
            row.Children.Add(all);
            row.Children.Add(close);
            root.Children.Add(row);
            root.Children.Add(_info);
            Content = root;
            Loaded += (_, _) => { _find.Focus(); _find.SelectAll(); };
        }

        public void SetFind(string text) => _find.Text = text;

        private StringComparison Cmp => _case.IsChecked == true ? StringComparison.CurrentCulture : StringComparison.CurrentCultureIgnoreCase;

        private TextRange? Search(TextPointer from)
        {
            var needle = _find.Text;
            if (string.IsNullOrEmpty(needle)) return null;
            var nav = from;
            while (nav != null)
            {
                if (nav.GetPointerContext(LogicalDirection.Forward) == TextPointerContext.Text)
                {
                    var run = nav.GetTextInRun(LogicalDirection.Forward);
                    int idx = run.IndexOf(needle, Cmp);
                    if (idx >= 0)
                    {
                        var start = nav.GetPositionAtOffset(idx);
                        var end = start?.GetPositionAtOffset(needle.Length);
                        if (start != null && end != null) return new TextRange(start, end);
                    }
                }
                nav = nav.GetNextContextPosition(LogicalDirection.Forward);
            }
            return null;
        }

        private bool FindNext(bool wrap)
        {
            var found = Search(_editor.Selection.End);
            if (found == null && wrap) found = Search(_editor.Document.ContentStart);
            if (found == null) { _info.Text = "Não encontrado."; return false; }
            _editor.Selection.Select(found.Start, found.End);
            found.Start.Paragraph?.BringIntoView();
            _editor.Focus();
            _info.Text = "";
            return true;
        }

        private void ReplaceOne()
        {
            if (_editor.IsReadOnly) { _info.Text = "Saia do modo ao vivo para editar."; return; }
            if (!_editor.Selection.IsEmpty && string.Equals(_editor.Selection.Text, _find.Text, Cmp))
                _editor.Selection.Text = _replace.Text;
            FindNext(true);
        }

        private void ReplaceAll()
        {
            if (_editor.IsReadOnly) { _info.Text = "Saia do modo ao vivo para editar."; return; }
            if (string.IsNullOrEmpty(_find.Text)) return;
            int count = 0;
            _editor.BeginChange();
            var pos = _editor.Document.ContentStart;
            while (true)
            {
                var r = Search(pos);
                if (r == null) break;
                r.Text = _replace.Text;
                pos = r.End;
                if (++count > 100000) break;
            }
            _editor.EndChange();
            _info.Text = $"{count} substituições.";
        }
    }
}
