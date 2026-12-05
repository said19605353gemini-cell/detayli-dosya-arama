using System;
using System.Windows;

namespace WizFileUltra
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            AppLogger.Clear();
            AppSettings.ClearOldSessionData();

            AppDomain.CurrentDomain.UnhandledException += (s, args) =>
            {
                LogAndShowError("Uygulama Hatası", args.ExceptionObject as Exception);
            };

            DispatcherUnhandledException += (s, args) =>
            {
                LogAndShowError("Beklenmeyen Hata", args.Exception);
                args.Handled = true;
            };

            base.OnStartup(e);
        }

        private void LogAndShowError(string title, Exception ex)
        {
            AppLogger.Error(title, ex);
            MessageBox.Show(ex?.Message ?? title, title, MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
