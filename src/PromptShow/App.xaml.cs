using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using PromptShow.Core;

namespace PromptShow
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            // A live show must never die from one bad event: log, keep running, emergency autosave.
            DispatcherUnhandledException += OnDispatcherException;
            AppDomain.CurrentDomain.UnhandledException += (_, a) => Log.Error("Unhandled (domain)", a.ExceptionObject as Exception);
            TaskScheduler.UnobservedTaskException += (_, a) => { Log.Error("Unobserved task", a.Exception); a.SetObserved(); };
            Log.Info("PROMPTSHOW start " + typeof(App).Assembly.GetName().Version);
            base.OnStartup(e);
        }

        private void OnDispatcherException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            Log.Error("Unhandled (UI)", e.Exception);
            e.Handled = true;
            try
            {
                if (Current?.MainWindow is PromptShow.MainWindow mw)
                {
                    mw.EmergencyAutosave();
                    mw.ShowStatus(Loc.L("Ocorreu um erro e foi registado no log. O PROMPTSHOW continua a funcionar.", "An error occurred and was written to the log. PROMPTSHOW keeps running."), true);
                }
            }
            catch { }
        }
    }
}
