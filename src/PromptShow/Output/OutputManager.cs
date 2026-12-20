using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Documents;
using System.Windows.Input;
using PromptShow.Core;
using PromptShow.Engine;

namespace PromptShow.Output
{
    public sealed class OutputManager
    {
        private readonly List<IOutputSink> _sinks = new();
        private readonly PrompterSurface _surface;
        private readonly Action<KeyEventArgs> _keyHandler;

        public bool Running { get; private set; }

        public OutputManager(PrompterSurface surface, Action<KeyEventArgs> keyHandler)
        {
            _surface = surface;
            _keyHandler = keyHandler;
        }

        public void Start(AppSettings s, Func<FlowDocument> cloneFactory, double position)
        {
            Stop();
            Running = true;
            foreach (var cfg in s.Outputs.Where(o => o.Enabled))
            {
                try
                {
                    IOutputSink sink = cfg.Kind switch
                    {
                        OutputKind.Ndi => new NdiOutput(s, cfg.Clone()),
                        OutputKind.DeckLink => new DeckLinkOutput(s, cfg.Clone()),
                        _ => new ScreenOutput(_surface, cfg.Clone(), _keyHandler)
                    };
                    sink.SetDocument(cloneFactory, s, position);
                    _sinks.Add(sink);
                }
                catch (Exception ex)
                {
                    Log.Error("Could not start output " + cfg.Name, ex);
                }
            }
        }

        public void Stop()
        {
            foreach (var s in _sinks)
            {
                try { s.Dispose(); } catch (Exception ex) { Log.Error("Output dispose", ex); }
            }
            _sinks.Clear();
            Running = false;
        }

        /// <summary>Re-apply settings; restarts if the list of outputs changed.</summary>
        public void ApplySettings(AppSettings s, Func<FlowDocument> cloneFactory, double position)
        {
            if (!Running) return;
            var wanted = s.Outputs.Where(o => o.Enabled).ToList();
            bool sameSet = wanted.Count == _sinks.Count &&
                           wanted.All(w => _sinks.Any(k => k.Config.Id == w.Id && k.Config.Kind == w.Kind));
            if (!sameSet)
            {
                Start(s, cloneFactory, position);
                return;
            }
            foreach (var sink in _sinks)
            {
                var cfg = wanted.First(w => w.Id == sink.Config.Id).Clone();
                sink.Apply(s, cfg);
                sink.SetDocument(cloneFactory, s, position);
            }
        }

        public void SetDocument(Func<FlowDocument> cloneFactory, AppSettings s, double position)
        {
            foreach (var sink in _sinks)
            {
                try { sink.SetDocument(cloneFactory, s, position); }
                catch (Exception ex) { Log.Error("Output document", ex); }
            }
        }

        public void Tick(double position, int direction, bool blackout)
        {
            foreach (var sink in _sinks)
            {
                try { sink.Tick(position, direction, blackout); }
                catch (Exception ex) { Log.Error("Output tick", ex); }
            }
        }

        public string StatusText
        {
            get
            {
                if (!Running) return Loc.L("Saídas desligadas", "Outputs off");
                if (_sinks.Count == 0) return Loc.L("Sem saídas ativas (ver Definições › Saídas)", "No active outputs (see Settings › Outputs)");
                return string.Join("   ·   ", _sinks.Select(s => (s.Ok ? "● " : "▲ ") + s.Config.Name + ": " + s.Status));
            }
        }

        public bool AllOk => _sinks.All(s => s.Ok);
    }
}
