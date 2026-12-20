using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using System.Windows.Media;

namespace PromptShow.Core
{
    /// <summary>
    /// A "chave": a named jump point attached to a paragraph. The paragraph carries Tag = "m:{Id}".
    /// The shortcut is always Shift + something.
    /// </summary>
    public sealed class MarkerInfo : INotifyPropertyChanged
    {
        private string _name = "";
        private string _key = "";
        private string _color = "#FF4D6D";
        private bool _missing;

        public string Id { get; set; } = Guid.NewGuid().ToString("N").Substring(0, 10);

        public string Name { get => _name; set { _name = value; OnChanged(); OnChanged(nameof(Display)); } }

        /// <summary>Key spec string, e.g. "Shift+A".</summary>
        public string Key { get => _key; set { _key = value; OnChanged(); OnChanged(nameof(Shortcut)); } }

        public string Color { get => _color; set { _color = value; OnChanged(); OnChanged(nameof(Brush)); } }

        [JsonIgnore]
        public bool IsMissing { get => _missing; set { _missing = value; OnChanged(); OnChanged(nameof(Display)); } }

        [JsonIgnore] public string Tag => "m:" + Id;

        [JsonIgnore]
        public string Shortcut => KeySpec.TryParse(Key, out var k) ? k.Friendly() : "—";

        [JsonIgnore]
        public string Display => IsMissing ? Name + Loc.L("  (parágrafo apagado)", "  (paragraph deleted)") : Name;

        [JsonIgnore]
        public Brush Brush
        {
            get
            {
                try { var b = new SolidColorBrush((System.Windows.Media.Color)ColorConverter.ConvertFromString(Color)); b.Freeze(); return b; }
                catch { return Brushes.OrangeRed; }
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        private void OnChanged([CallerMemberName] string? n = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
    }
}
