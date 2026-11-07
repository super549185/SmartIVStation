using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using SmartIVStation.Models;
using SmartIVStation.Services;

namespace SmartIVStation
{
    /// <summary>
    /// Room monitor. The IR CAMERA section is replaced by an IR SENSOR:
    ///   - IR sensor (GPIO34) -> REAL drip rate, live + stored in SQLite.
    ///   - Fluid level and bubble detection stay MOCK (firmware sends mock values).
    /// </summary>
    public partial class RoomMonitorWindow : Window
    {
        // MOCK fallback shown while no device is streaming
        private const double MockFluidLevel = 78.5;

        private static readonly Brush OkBrush =
            new SolidColorBrush(Color.FromRgb(0x16, 0xA3, 0x4A));   // green
        private static readonly Brush WarnBrush =
            new SolidColorBrush(Color.FromRgb(0xDC, 0x26, 0x26));   // red
        private static readonly Brush IdleBrush =
            new SolidColorBrush(Color.FromRgb(0xCB, 0xD5, 0xE1));   // gray
        private static readonly Brush PillGreen =
            new SolidColorBrush(Color.FromRgb(0xDC, 0xFC, 0xE7));
        private static readonly Brush PillRed =
            new SolidColorBrush(Color.FromRgb(0xFE, 0xE2, 0xE2));
        private static readonly Brush PillGray =
            new SolidColorBrush(Color.FromRgb(0xE2, 0xE8, 0xF0));
        private static readonly Brush PillGreenTxt =
            new SolidColorBrush(Color.FromRgb(0x15, 0x80, 0x3D));
        private static readonly Brush PillRedTxt =
            new SolidColorBrush(Color.FromRgb(0xB9, 0x1C, 0x1C));
        private static readonly Brush PillGrayTxt =
            new SolidColorBrush(Color.FromRgb(0x47, 0x55, 0x69));

        private readonly string _roomNumber;
        private string _deviceId = "";
        private bool _hasDevice;

        public RoomMonitorWindow() : this("101") { }

        public RoomMonitorWindow(string roomNumber)
        {
            InitializeComponent();
            _roomNumber = roomNumber;
            Loaded += OnLoaded;
            Closed += OnClosed;
        }

        // ---------------------------------------------------------------
        // Lifecycle
        // ---------------------------------------------------------------

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            SensorDatabase.Apply();
            SensorDataCache.Initialize();

            TitleTxt.Text = "Room " + _roomNumber + " - IV Monitoring";
            Title = "SmartIV Station - Room " + _roomNumber;

            Room room = RoomRepository.GetByNumber(_roomNumber);
            _deviceId = room == null || room.DeviceId == null ? "" : room.DeviceId;
            _hasDevice = _deviceId.Length > 0;
            TxtDevice.Text = _hasDevice ? "Device: " + _deviceId : "No device paired yet";

            if (!_hasDevice)
            {
                BannerTxt.Text = "This room has no device yet. Pair an ESP32 in Room Settings to see the live drip rate.";
                OfflineBanner.Visibility = Visibility.Visible;
            }

            MqttService.DeviceCameOnline += OnConnChanged;
            MqttService.DeviceWentOffline += OnConnChanged;
            SensorDataCache.Updated += OnSensorData;

            ApplyStartupValues();
            UpdateConnectionPill();
            RefreshGrid();
        }

        private void OnClosed(object sender, EventArgs e)
        {
            MqttService.DeviceCameOnline -= OnConnChanged;
            MqttService.DeviceWentOffline -= OnConnChanged;
            SensorDataCache.Updated -= OnSensorData;
        }

        // ---------------------------------------------------------------
        // Startup values: mock fluid/bubble + last REAL drip rate from DB
        // ---------------------------------------------------------------

        private void ApplyStartupValues()
        {
            SetFluidLevel(MockFluidLevel);
            SetBubble(false);

            double? dpm = null;
            if (_hasDevice)
            {
                dpm = SensorDataCache.GetLatestDpm(_deviceId);
                if (dpm == null)
                {
                    DripReading last = DripRateRepository.GetLatestByDevice(_deviceId);
                    if (last != null) dpm = last.Dpm;
                }
            }
            TxtDpm.Text = dpm == null ? "-" : string.Format("{0:0}", dpm.Value);
        }

        // ---------------------------------------------------------------
        // Live updates
        // ---------------------------------------------------------------

        private void OnSensorData(SensorData data)
        {
            if (data == null || !MatchesDevice(data.DeviceId)) return;

            Dispatcher.BeginInvoke(new Action(() =>
            {
                TxtDpm.Text = string.Format("{0:0}", data.Dpm);
                SetFluidLevel(data.FluidLevel);   // still mock, from firmware JSON
                SetBubble(data.Bubble);           // still mock, from firmware JSON
                UpdateConnectionPill();
                RefreshGrid();
            }));
        }

        private void OnConnChanged(string deviceId)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                UpdateConnectionPill();
                RefreshGrid();
            }));
        }

        private bool MatchesDevice(string deviceId)
        {
            return _hasDevice &&
                   string.Equals(deviceId, _deviceId, StringComparison.OrdinalIgnoreCase);
        }

        // ---------------------------------------------------------------
        // UI helpers
        // ---------------------------------------------------------------

        private void UpdateConnectionPill()
        {
            bool online = _hasDevice && MqttService.IsOnline(_deviceId);

            if (!_hasDevice)
            {
                TxtConn.Text = "NO DEVICE";
                ConnBd.Background = PillGray;
                TxtConn.Foreground = PillGrayTxt;
                LiveDot.Fill = IdleBrush;
            }
            else if (online)
            {
                TxtConn.Text = "ONLINE";
                ConnBd.Background = PillGreen;
                TxtConn.Foreground = PillGreenTxt;
                LiveDot.Fill = OkBrush;
                OfflineBanner.Visibility = Visibility.Collapsed;
            }
            else
            {
                TxtConn.Text = "OFFLINE";
                ConnBd.Background = PillRed;
                TxtConn.Foreground = PillRedTxt;
                LiveDot.Fill = IdleBrush;
                if (_hasDevice)
                {
                    BannerTxt.Text = "Device offline - showing the last known values. The room itself is NOT deleted.";
                    OfflineBanner.Visibility = Visibility.Visible;
                }
            }
        }

        private void SetFluidLevel(double percent)
        {
            if (percent < 0) percent = 0;
            if (percent > 100) percent = 100;
            TxtFluidLevel.Text = percent.ToString("0.0") + "%";
            FluidBar.Value = percent;
        }

        private void SetBubble(bool detected)
        {
            TxtBubble.Text = detected ? "BUBBLE DETECTED - CLOSE THE ROLLER CLAMP!" : "No bubble detected";
            TxtBubble.Foreground = detected ? WarnBrush : OkBrush;
        }

        private void RefreshGrid()
        {
            List<DripReading> readings = DripRateRepository.GetLatestByRoom(_roomNumber, 15);
            List<DripReadingRow> rows = new List<DripReadingRow>();
            foreach (DripReading r in readings)
            {
                DripReadingRow row = new DripReadingRow();
                row.TimeText = r.TimeText;
                row.RoomNumber = r.RoomNumber;
                row.DeviceId = r.DeviceId;
                row.DpmText = string.Format("{0:0}", r.Dpm);
                row.FluidText = r.FluidLevel == null ? "-" : r.FluidLevel.Value.ToString("0.0") + "%";
                rows.Add(row);
            }
            ReadingsGrid.ItemsSource = rows;
            CountTxt.Text = "Newest first. " + rows.Count +
                " recent readings shown. Stored every 5 s while a device is paired to this room and online.";
        }

        // ---------------------------------------------------------------
        // Buttons
        // ---------------------------------------------------------------

        private void BackBtn_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void RefreshBtn_Click(object sender, RoutedEventArgs e)
        {
            RefreshGrid();
        }
    }

    /// <summary>Flat row model for the readings grid.</summary>
    public class DripReadingRow
    {
        public string TimeText { get; set; }
        public string RoomNumber { get; set; }
        public string DeviceId { get; set; }
        public string DpmText { get; set; }
        public string FluidText { get; set; }
    }
}