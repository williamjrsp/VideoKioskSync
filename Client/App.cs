using System;
using System.Windows;

namespace VideoKioskSync.Client
{
    public class App : Application
    {
        [STAThread]
        public static void Main(string[] args)
        {
            var app = new App();
            app.DispatcherUnhandledException += (s, e) =>
            {
                MessageBox.Show(
                    "Ocorreu um erro no Video Kiosk Sync Client:\n\n" + e.Exception.Message,
                    "Video Kiosk Sync Client",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
                e.Handled = true;
            };

            var window = new MainWindow();
            app.Run(window);
        }
    }
}
