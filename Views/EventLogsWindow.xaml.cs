using System.Collections.Generic;
using System.Windows;

namespace SmartIVStation.Views
{
    // Simple display model (NOT a database — just sample rows for the UI)
    public class LogItem
    {
        public string Time { get; set; }
        public string Room { get; set; }
        public string Severity { get; set; }
        public string Message { get; set; }
    }

    public partial class EventLogsWindow : Window
    {
        public EventLogsWindow()
        {
            InitializeComponent();
            LoadSampleLogs();
        }

        private void LoadSampleLogs()
        {
            // TODO later: replace with real "SELECT * FROM EventLog" (SQLite)
            var logs = new List<LogItem>
            {
                new LogItem{ Time="14:02:11", Room="Room 101", Severity="CRITICAL", Message="Air bubble detected → servo halted, flow stopped" },
                new LogItem{ Time="13:45:02", Room="Room 101", Severity="INFO",     Message="Setpoint updated 45 → 60 DPM via dashboard" },
                new LogItem{ Time="13:12:40", Room="System",   Severity="OK",       Message="Nurse r.bernaldez authenticated (log #4821)" },
                new LogItem{ Time="12:58:05", Room="Room 104", Severity="WARNING",  Message="Fluid level low — 120 mL remaining" },
                new LogItem{ Time="12:40:33", Room="Room 101", Severity="INFO",     Message="Bag replaced — HX711 tare zeroed" },
                new LogItem{ Time="12:15:58", Room="Room 102", Severity="OK",       Message="Drip rate stabilized at 60 DPM (settling 8.2 s)" },
                new LogItem{ Time="11:58:20", Room="Room 105", Severity="WARNING",  Message="Device offline — fail-safe NC engaged" },
                new LogItem{ Time="09:00:01", Room="System",   Severity="INFO",     Message="Nursing station session started" },
            };

            LvLogs.ItemsSource = logs;
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e)
        {
            Close();   // returns to dashboard (dialog closes)
        }
    }
}