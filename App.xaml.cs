using System.Windows;
using SmartIVStation.Services;

namespace SmartIVStation
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            try
            {
                Database.Init();   // creates smartiv.db + tables + seed users if missing
            }
            catch (System.Exception ex)
            {
                MessageBox.Show("Database initialization failed:\n\n" + ex.Message +
                                "\n\nCheck that the System.Data.SQLite NuGet package is installed.",
                                "SmartIV", MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown();
            }
        }
    }
}