using SmartIVStation.Models;
using SmartIVStation.Services;
using SmartIVStation.Views;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Input;

namespace SmartIVStation
{
    /// <summary>
    /// Dashboard - the ORIGINAL rich tile look is back:
    ///   - device MAC address shown on every tile
    ///   - mock data displayed again (patient, IV fluid bar, bubble)
    ///   - live ONLINE / OFFLINE pill (real, from MQTT)
    ///   - drip rate (dpm) is the REAL IR-sensor value, saved to SQLite
    /// Rooms live in the SQLite Rooms table; unplugging an ESP32 only
    /// flips the tile to OFFLINE - the room itself stays.
    /// </summary>
    public partial class DashboardWindow : Window
    {
        private readonly ObservableCollection<RoomTile> _tiles = new ObservableCollection<RoomTile>();
        private string _displayName = "Administrator";
        private string _role = "Admin";

        // mock patient names for the tiles (pure display data, per room)
        private static readonly string[] MockPatients =
            { "J. Doe", "M. Cruz", "A. Lee", "R. Gomez", "S. Tan", "P. Mendoza" };

        public DashboardWindow()
        {
            InitializeComponent();
            RoomsList.ItemsSource = _tiles;
            Loaded += OnLoaded;
            Closed += OnClosed;
        }

        // allows new DashboardWindow(fullName) - role defaults to Admin
        public DashboardWindow(string displayName) : this(displayName, null)
        {
        }

        public DashboardWindow(string displayName, string role) : this()
        {
            _displayName = string.IsNullOrWhiteSpace(displayName) ? "Administrator" : displayName;
            _role = string.IsNullOrWhiteSpace(role) ? "Admin" : role;
        }

        // ---------------------------------------------------------------
        // Lifecycle
        // ---------------------------------------------------------------

        private async void OnLoaded(object sender, RoutedEventArgs e)
        {
            SensorDatabase.Apply();        // creates / repairs Rooms + DripReadings
            SensorDataCache.Initialize();  // starts saving IR drip rate to SQLite

            UserTxt.Text = _displayName;
            RoleTxt.Text = _role;
            DateTxt.Text = DateTime.Now.ToString("dddd, MMMM d, yyyy");

            MqttService.DeviceCameOnline += OnDeviceCameOnline;
            MqttService.DeviceWentOffline += OnDeviceWentOffline;
            SensorDataCache.Updated += OnSensorData;

            if (!MqttService.IsConnected)
            {
                try
                {
                    // NOTE: if your AppSettings is not static, just hard-code it here, e.g.
                    // await MqttService.ConnectAsync("192.168.1.20", 1883);
                    await MqttService.ConnectAsync(AppSettings.BrokerHost, AppSettings.BrokerPort);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this,
                        "Could not connect to the MQTT broker at " +
                        AppSettings.BrokerHost + ":" + AppSettings.BrokerPort + "\n\n" +
                        ex.Message + "\n\n" +
                        "Check that Mosquitto is running and that BrokerHost is the correct PC IP.",
                        "SmartIV", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }

            RefreshRooms();
        }

        private void OnClosed(object sender, EventArgs e)
        {
            MqttService.DeviceCameOnline -= OnDeviceCameOnline;
            MqttService.DeviceWentOffline -= OnDeviceWentOffline;
            SensorDataCache.Updated -= OnSensorData;
        }

        // ---------------------------------------------------------------
        // Rooms
        // ---------------------------------------------------------------

        private void RefreshRooms()
        {
            List<Room> rooms = RoomRepository.GetAll();
            _tiles.Clear();

            foreach (Room room in rooms)
            {
                _tiles.Add(BuildTile(room));
            }

            EmptyState.Visibility = _tiles.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            RoomsList.Visibility = _tiles.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            UpdateStats();
        }

        private static RoomTile BuildTile(Room room)
        {
            RoomTile tile = new RoomTile();
            tile.RoomNumberRaw = room.RoomNumber;
            tile.RoomNumber = "Room " + room.RoomNumber;
            tile.DeviceId = room.DeviceId;

            bool hasDevice = !string.IsNullOrEmpty(room.DeviceId);

            // ---- MAC ADDRESS IS BACK on every tile ----
            tile.MacDisplay = hasDevice ? room.DeviceId : "---";

            // ---- mock data for the tile (stable per room) ----
            int idx = Math.Abs(room.RoomNumber.GetHashCode()) % MockPatients.Length;
            tile.PatientDisplay = MockPatients[idx];

            double mockFluid = 62 + ((idx * 9) % 33);   // 62 .. 94 %
            tile.FluidPercent = mockFluid;
            tile.FluidDisplay = string.Format("{0:0}%", mockFluid);
            tile.BubbleDisplay = "None";

            // ---- live status (real) ----
            tile.StatusText = !hasDevice ? "NO DEVICE"
                : (MqttService.IsOnline(room.DeviceId) ? "ONLINE" : "OFFLINE");

            // ---- drip rate (REAL, IR sensor) ----
            if (hasDevice)
            {
                SensorData live = SensorDataCache.GetLatest(room.DeviceId);
                if (live != null)
                {
                    ApplyLive(tile, live);
                }
                else
                {
                    DripReading last = DripRateRepository.GetLatestByDevice(room.DeviceId);
                    if (last != null) tile.DpmDisplay = string.Format("{0:0}", last.Dpm);
                }
            }

            return tile;
        }

        /// <summary>Copies one live packet onto a tile: real dpm + mock fluid/bubble from the firmware.</summary>
        private static void ApplyLive(RoomTile tile, SensorData data)
        {
            tile.DpmDisplay = string.Format("{0:0}", data.Dpm);
            tile.FluidPercent = data.FluidLevel;
            tile.FluidDisplay = string.Format("{0:0}%", data.FluidLevel);
            tile.BubbleDisplay = data.Bubble ? "DETECTED" : "None";
        }

        private void UpdateStats()
        {
            int online = 0, offline = 0, unbound = 0;
            foreach (RoomTile t in _tiles)
            {
                if (t.StatusText == "ONLINE") online++;
                else if (t.StatusText == "OFFLINE") offline++;
                else unbound++;
            }
            StatTotalTxt.Text = _tiles.Count.ToString();
            StatOnlineTxt.Text = online.ToString();
            StatOfflineTxt.Text = offline.ToString();
            StatUnboundTxt.Text = unbound.ToString();
        }

        // ---------------------------------------------------------------
        // Live MQTT updates
        // ---------------------------------------------------------------

        private void OnDeviceCameOnline(string deviceId)
        {
            Dispatcher.BeginInvoke(new Action(() => UpdateTileStatus(deviceId, true)));
        }

        private void OnDeviceWentOffline(string deviceId)
        {
            Dispatcher.BeginInvoke(new Action(() => UpdateTileStatus(deviceId, false)));
        }

        private void UpdateTileStatus(string deviceId, bool online)
        {
            RoomTile tile = _tiles.FirstOrDefault(t => t.DeviceId == deviceId);
            if (tile == null) return;
            tile.StatusText = online ? "ONLINE" : "OFFLINE";
            UpdateStats();
        }

        private void OnSensorData(SensorData data)
        {
            if (data == null) return;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                RoomTile tile = _tiles.FirstOrDefault(t => t.DeviceId == data.DeviceId);
                if (tile == null) return;
                ApplyLive(tile, data);
            }));
        }

        // ---------------------------------------------------------------
        // Navigation
        // ---------------------------------------------------------------

        private void RoomTile_Click(object sender, MouseButtonEventArgs e)
        {
            FrameworkElement fe = sender as FrameworkElement;
            RoomTile tile = fe == null ? null : fe.DataContext as RoomTile;
            if (tile == null) return;

            if (string.IsNullOrEmpty(tile.DeviceId))
            {
                // no device yet -> pair one in Room Settings
                OpenRoomSettings();
                return;
            }

            RoomMonitorWindow monitor = new RoomMonitorWindow(tile.RoomNumberRaw);
            monitor.Owner = this;
            monitor.Show();
        }

        private void OpenRoomSettings()
        {
            RoomSettingsWindow settings = new RoomSettingsWindow { Owner = this };
            settings.ShowDialog();
            RefreshRooms();
        }

        private void NavRoomSettings_Click(object sender, RoutedEventArgs e)
        {
            OpenRoomSettings();
        }

        private void NavEventLogs_Click(object sender, RoutedEventArgs e)
        {
            new EventLogsWindow { Owner = this }.ShowDialog();
        }

        private void NavDeviceTest_Click(object sender, RoutedEventArgs e)
        {
            new DeviceTestWindow { Owner = this }.ShowDialog();
        }

        private void NavLogout_Click(object sender, RoutedEventArgs e)
        {
            MessageBoxResult result = MessageBox.Show(this, "Log out of SmartIV Station?",
                "Logout", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (result != MessageBoxResult.Yes) return;

            _ = MqttService.DisconnectAsync();
            new LoginWindow().Show();
            Close();
        }
    }

    /// <summary>View-model for one room tile (raises change notifications for live updates).</summary>
    public class RoomTile : INotifyPropertyChanged
    {
        private string _statusText = "NO DEVICE";
        private string _dpmDisplay = "-";
        private string _fluidDisplay = "--";
        private double _fluidPercent = 0;
        private string _bubbleDisplay = "None";

        // never-changing properties (set once when the tile is built)
        public string RoomNumberRaw { get; set; }
        public string RoomNumber { get; set; }
        public string DeviceId { get; set; }
        public string MacDisplay { get; set; }
        public string PatientDisplay { get; set; }

        // live properties
        public string StatusText
        {
            get { return _statusText; }
            set
            {
                if (_statusText != value)
                {
                    _statusText = value;
                    OnPropertyChanged("StatusText");
                }
            }
        }

        public string DpmDisplay
        {
            get { return _dpmDisplay; }
            set
            {
                if (_dpmDisplay != value)
                {
                    _dpmDisplay = value;
                    OnPropertyChanged("DpmDisplay");
                }
            }
        }

        public string FluidDisplay
        {
            get { return _fluidDisplay; }
            set
            {
                if (_fluidDisplay != value)
                {
                    _fluidDisplay = value;
                    OnPropertyChanged("FluidDisplay");
                }
            }
        }

        public double FluidPercent
        {
            get { return _fluidPercent; }
            set
            {
                if (_fluidPercent != value)
                {
                    _fluidPercent = value;
                    OnPropertyChanged("FluidPercent");
                }
            }
        }

        public string BubbleDisplay
        {
            get { return _bubbleDisplay; }
            set
            {
                if (_bubbleDisplay != value)
                {
                    _bubbleDisplay = value;
                    OnPropertyChanged("BubbleDisplay");
                }
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private void OnPropertyChanged(string name)
        {
            PropertyChangedEventHandler handler = PropertyChanged;
            if (handler != null) handler(this, new PropertyChangedEventArgs(name));
        }
    }
}