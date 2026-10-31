using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using SmartIVStation.Services;

namespace SmartIVStation.Views
{
    public partial class DashboardWindow : Window
    {
        private readonly DispatcherTimer _clock = new DispatcherTimer();

        // TODO later: this binding lives in the SQLite rooms table
        private const string Room101Device = "A4CF129B3F20";   // <-- your ESP32's MAC

        public DashboardWindow(string username = "Nurse User")
        {
            InitializeComponent();

            TxtUserName.Text = ToDisplayName(username);
            TxtAvatar.Text = GetInitials(username);

            _clock.Interval = TimeSpan.FromSeconds(1);
            _clock.Tick += (s, e) => TxtClock.Text = DateTime.Now.ToString("hh:mm:ss tt");
            _clock.Start();
            TxtClock.Text = DateTime.Now.ToString("hh:mm:ss tt");

            Loaded += DashboardWindow_Loaded;
            Closed += DashboardWindow_Closed;
        }

        // ============ MQTT PLUG-AND-PLAY ============
        private async void DashboardWindow_Loaded(object sender, RoutedEventArgs e)
        {
            // subscribe BEFORE connecting so retained "online" messages are caught
            MqttService.DeviceCameOnline += MqttService_DeviceCameOnline;
            MqttService.DeviceWentOffline += MqttService_DeviceWentOffline;

            try
            {
                await MqttService.ConnectAsync(AppSettings.BrokerHost, AppSettings.BrokerPort);
            }
            catch
            {
                // broker offline — the UI still works, devices just show offline
            }

            // snapshot: mark Room 101 based on whatever is already online
            UpdateRoom101Pill(MqttService.IsOnline(Room101Device));
        }

        private void DashboardWindow_Closed(object sender, EventArgs e)
        {
            MqttService.DeviceCameOnline -= MqttService_DeviceCameOnline;
            MqttService.DeviceWentOffline -= MqttService_DeviceWentOffline;
        }

        private void MqttService_DeviceCameOnline(string deviceId)
        {
            Dispatcher.Invoke(() =>
            {
                if (deviceId == Room101Device) UpdateRoom101Pill(true);
            });
        }

        private void MqttService_DeviceWentOffline(string deviceId)
        {
            Dispatcher.Invoke(() =>
            {
                if (deviceId == Room101Device) UpdateRoom101Pill(false);
            });
        }

        private void UpdateRoom101Pill(bool online)
        {
            Pill101Bd.Background = (System.Windows.Media.Brush)TryFindResource(
                online ? "OkSoftBrush" : "DangerSoftBrush");
            Pill101Txt.Text = online ? "ONLINE" : "OFFLINE";
            Pill101Txt.Foreground = (System.Windows.Media.Brush)TryFindResource(
                online ? "OkBrush" : "DangerBrush");
        }

        // ============ display helpers ============
        private static string ToDisplayName(string username)
        {
            var parts = username.Split('.');
            return parts.Length == 2
                ? char.ToUpper(parts[1][0]) + parts[1].Substring(1)
                : username;
        }

        private static string GetInitials(string username)
        {
            var parts = username.Split('.');
            return parts.Length == 2
                ? (parts[0][0].ToString() + parts[1][0]).ToUpper()
                : "NU";
        }

        // ============ NAVIGATION ============
        private void RoomTile_Click(object sender, RoutedEventArgs e)
        {
            string room = ((Button)sender).Tag.ToString();
            var monitor = new RoomMonitorWindow(room);
            monitor.Show();
            this.Close();
        }

        private void BtnPairDevice_Click(object sender, RoutedEventArgs e)
        {
            var pair = new PairDeviceWindow { Owner = this };
            bool? result = pair.ShowDialog();

            if (result == true)
            {
                var monitor = new RoomMonitorWindow(pair.PairedRoom);
                monitor.Show();
                this.Close();
            }
        }

        private void BtnEventLogs_Click(object sender, RoutedEventArgs e)
        {
            var logs = new EventLogsWindow { Owner = this };
            logs.ShowDialog();
        }

        private void BtnHardwareTest_Click(object sender, RoutedEventArgs e)
        {
            var test = new DeviceTestWindow { Owner = this };
            test.ShowDialog();
        }

        private void BtnLogout_Click(object sender, RoutedEventArgs e)
        {
            var login = new LoginWindow();
            login.Show();
            this.Close();
        }
    }
}