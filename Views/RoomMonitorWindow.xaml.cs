
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using SmartIVStation.Models;
using SmartIVStation.Services;

namespace SmartIVStation
{
    public partial class RoomMonitorWindow : Window
    {
        private const double MockFluidLevel = 78.5;

        private static readonly Brush OkBrush =
            new SolidColorBrush(Color.FromRgb(22, 163, 74));

        private static readonly Brush WarnBrush =
            new SolidColorBrush(Color.FromRgb(220, 38, 38));

        private static readonly Brush IdleBrush =
            new SolidColorBrush(Color.FromRgb(203, 213, 225));

        private static readonly Brush PillGreen =
            new SolidColorBrush(Color.FromRgb(220, 252, 231));

        private static readonly Brush PillRed =
            new SolidColorBrush(Color.FromRgb(254, 226, 226));

        private static readonly Brush PillGray =
            new SolidColorBrush(Color.FromRgb(226, 232, 240));

        private static readonly Brush PillGreenTxt =
            new SolidColorBrush(Color.FromRgb(21, 128, 61));

        private static readonly Brush PillRedTxt =
            new SolidColorBrush(Color.FromRgb(185, 28, 28));

        private static readonly Brush PillGrayTxt =
            new SolidColorBrush(Color.FromRgb(71, 85, 105));

        private readonly string _roomNumber;

        private string _deviceId = "";
        private bool _hasDevice;

        public RoomMonitorWindow() : this("101")
        {
        }

        public RoomMonitorWindow(string roomNumber)
        {
            InitializeComponent();

            _roomNumber = roomNumber;

            Loaded += OnLoaded;
            Closed += OnClosed;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            SensorDatabase.Apply();
            SensorDataCache.Initialize();

            TitleTxt.Text =
                "Room " + _roomNumber + " - IV Monitoring";

            Title =
                "SmartIV Station - Room " + _roomNumber;

            Room room =
                RoomRepository.GetByNumber(_roomNumber);

            _deviceId =
                room == null || room.DeviceId == null
                ? ""
                : room.DeviceId;

            _hasDevice = _deviceId.Length > 0;

            TxtDevice.Text =
                _hasDevice
                ? "Device: " + _deviceId
                : "No device paired yet";

            if (!_hasDevice)
            {
                BannerTxt.Text =
                    "This room has no device yet. Pair an ESP32 in Room Settings.";

                OfflineBanner.Visibility =
                    Visibility.Visible;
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

        private void ApplyStartupValues()
        {
            SetFluidLevel(MockFluidLevel);
            SetBubble(false);

            if (!_hasDevice)
                return;

            SensorData latest =
                SensorDataCache.GetLatest(_deviceId);

            if (latest != null)
            {
                UpdateSensorDisplay(latest);
            }
            else
            {
                DripReading drip =
                    DripRateRepository.GetLatestByDevice(_deviceId);

                if (drip != null)
                {
                    TxtDpm.Text =
                        drip.Dpm.ToString("0");
                }

                WeightReading weight =
                    WeightReadingRepository.GetLatestByDevice(
                        _deviceId);

                if (weight != null)
                {
                    TxtWeightGrams.Text =
                        weight.WeightGrams.ToString("0.0");

                    TxtWeightMl.Text =
                        weight.FluidMl.HasValue
                        ? weight.FluidMl.Value.ToString("0.0")
                        : "-";
                }
            }
        }

        private void OnSensorData(SensorData data)
        {
            if (data == null || !MatchesDevice(data.DeviceId))
                return;

            Dispatcher.BeginInvoke(new Action(() =>
            {
                UpdateSensorDisplay(data);
                UpdateConnectionPill();
                RefreshGrid();
            }));
        }

        private void UpdateSensorDisplay(SensorData data)
        {
            TxtDpm.Text =
                data.Dpm.ToString("0");

            SetFluidLevel(data.FluidLevel);

            SetBubble(data.Bubble);

            if (data.WeightGrams.HasValue)
            {
                TxtWeightGrams.Text =
                    data.WeightGrams.Value.ToString("0.0");
            }

            if (data.FluidMl.HasValue)
            {
                TxtWeightMl.Text =
                    data.FluidMl.Value.ToString("0.0");
            }
        }

        private void OnConnChanged(string deviceId)
        {
            if (!MatchesDevice(deviceId))
                return;

            Dispatcher.BeginInvoke(new Action(() =>
            {
                UpdateConnectionPill();
                RefreshGrid();
            }));
        }

        private bool MatchesDevice(string deviceId)
        {
            return _hasDevice &&
                   string.Equals(
                       deviceId,
                       _deviceId,
                       StringComparison.OrdinalIgnoreCase);
        }

        private void UpdateConnectionPill()
        {
            bool online =
                _hasDevice &&
                MqttService.IsOnline(_deviceId);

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

                OfflineBanner.Visibility =
                    Visibility.Collapsed;
            }
            else
            {
                TxtConn.Text = "OFFLINE";

                ConnBd.Background = PillRed;
                TxtConn.Foreground = PillRedTxt;
                LiveDot.Fill = IdleBrush;

                BannerTxt.Text =
                    "Device offline - showing the last known values.";

                OfflineBanner.Visibility =
                    Visibility.Visible;
            }
        }

        private void SetFluidLevel(double percent)
        {
            percent = Math.Max(0, Math.Min(100, percent));

            TxtFluidLevel.Text =
                percent.ToString("0.0") + "%";

            FluidBar.Value = percent;
        }

        private void SetBubble(bool detected)
        {
            TxtBubble.Text = detected
                ? "BUBBLE DETECTED"
                : "No bubble detected";

            TxtBubble.Foreground =
                detected ? WarnBrush : OkBrush;
        }

        private void RefreshGrid()
        {
            List<DripReading> readings =
                DripRateRepository.GetLatestByRoom(
                    _roomNumber,
                    15);

            List<DripReadingRow> dripRows =
                new List<DripReadingRow>();

            foreach (DripReading r in readings)
            {
                dripRows.Add(new DripReadingRow
                {
                    TimeText = r.TimeText,
                    RoomNumber = r.RoomNumber,
                    DeviceId = r.DeviceId,
                    DpmText = r.Dpm.ToString("0"),
                    FluidText = r.FluidLevel.HasValue
                        ? r.FluidLevel.Value.ToString("0.0") + "%"
                        : "-"
                });
            }

            ReadingsGrid.ItemsSource = dripRows;

            CountTxt.Text =
                dripRows.Count + " recent drip readings";

            List<WeightReading> weights =
                WeightReadingRepository.GetLatestByRoom(
                    _roomNumber,
                    15);

            List<WeightReadingRow> weightRows =
                new List<WeightReadingRow>();

            foreach (WeightReading w in weights)
            {
                weightRows.Add(new WeightReadingRow
                {
                    TimeText = w.TimeText,
                    WeightText =
                        w.WeightGrams.ToString("0.0"),
                    FluidText = w.FluidMl.HasValue
                        ? w.FluidMl.Value.ToString("0.0")
                        : "-"
                });
            }

            WeightReadingsGrid.ItemsSource = weightRows;

            WeightCountTxt.Text =
                weightRows.Count + " recent weight readings";
        }

        private void BackBtn_Click(
            object sender,
            RoutedEventArgs e)
        {
            Close();
        }

        private void RefreshBtn_Click(
            object sender,
            RoutedEventArgs e)
        {
            RefreshGrid();
        }
    }

    public class DripReadingRow
    {
        public string TimeText { get; set; }
        public string RoomNumber { get; set; }
        public string DeviceId { get; set; }
        public string DpmText { get; set; }
        public string FluidText { get; set; }
    }

    public class WeightReadingRow
    {
        public string TimeText { get; set; }
        public string WeightText { get; set; }
        public string FluidText { get; set; }
    }
}
