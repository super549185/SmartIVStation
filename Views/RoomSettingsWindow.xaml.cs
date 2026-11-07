using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SmartIVStation.Models;
using SmartIVStation.Services;

namespace SmartIVStation
{
    /// <summary>
    /// Room Settings - the ONLY place where rooms are created or deleted.
    /// Also binds (pairs) an ESP32 to a room and stores the binding in SQLite.
    ///
    /// PLUG & PLAY: the pair card no longer asks for a MAC address. It lists
    /// every ONLINE ESP32 automatically (retained "online" flags make already
    /// powered boards appear instantly) and refreshes live through
    /// MqttService.DeviceCameOnline / DeviceWentOffline.
    /// Pairing still uses the two gates:
    ///   Gate 1: MqttService.IsOnline(mac)
    ///   Gate 2: HANDSHAKE command -> PAIRED ack within 5 seconds
    /// </summary>
    public partial class RoomSettingsWindow : Window
    {
        private readonly ObservableCollection<RoomRow> _rows = new ObservableCollection<RoomRow>();
        private bool _pairing;   // freezes the detected-device list during a handshake

        public RoomSettingsWindow()
        {
            InitializeComponent();
            RoomsList.ItemsSource = _rows;
            Loaded += OnLoaded;
            Closed += OnClosed;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            SensorDatabase.Apply();
            MqttService.DeviceCameOnline += OnConnChanged;
            MqttService.DeviceWentOffline += OnConnChanged;
            LoadRooms();
            LoadDevices("Looking for ESP32 devices...");
        }

        private void OnClosed(object sender, EventArgs e)
        {
            MqttService.DeviceCameOnline -= OnConnChanged;
            MqttService.DeviceWentOffline -= OnConnChanged;
        }

        // ---------------------------------------------------------------
        // Load / refresh
        // ---------------------------------------------------------------

        private void LoadRooms()
        {
            // remember which room the user had selected so a refresh
            // doesn't jump the dropdown back to the first room
            string selectedRoom = CmbRooms.SelectedItem as string;

            List<Room> rooms = RoomRepository.GetAll();
            _rows.Clear();

            foreach (Room room in rooms)
            {
                RoomRow row = new RoomRow();
                row.RoomNumber = room.RoomNumber;
                row.DeviceId = room.DeviceId == null ? "" : room.DeviceId;
                row.DeviceDisplay = row.DeviceId.Length > 0 ? row.DeviceId : "-";

                bool hasDevice = row.DeviceId.Length > 0;
                bool online = hasDevice && MqttService.IsOnline(row.DeviceId);
                row.StatusText = !hasDevice ? "NO DEVICE" : (online ? "ONLINE" : "OFFLINE");

                double? dpm = null;
                if (hasDevice)
                {
                    dpm = SensorDataCache.GetLatestDpm(row.DeviceId);
                    if (dpm == null)
                    {
                        DripReading last = DripRateRepository.GetLatestByDevice(row.DeviceId);
                        if (last != null) dpm = last.Dpm;
                    }
                }
                row.DpmText = dpm == null ? "-" : string.Format("{0:0} dpm", dpm.Value);
                _rows.Add(row);
            }

            // room combo for pairing (all rooms allowed - re-pairing moves the device)
            List<string> roomNumbers = rooms.Select(r => r.RoomNumber).ToList();
            CmbRooms.ItemsSource = roomNumbers;
            if (!string.IsNullOrEmpty(selectedRoom) && roomNumbers.IndexOf(selectedRoom) >= 0)
            {
                CmbRooms.SelectedItem = selectedRoom;
            }
            if (CmbRooms.SelectedIndex < 0 && roomNumbers.Count > 0) CmbRooms.SelectedIndex = 0;
        }

        private void SelectRoom(string roomNumber)
        {
            RoomRow match = _rows.FirstOrDefault(r =>
                string.Equals(r.RoomNumber, roomNumber, StringComparison.OrdinalIgnoreCase));
            if (match != null) RoomsList.SelectedItem = match;
        }

        private RoomRow SelectedRoom()
        {
            return RoomsList.SelectedItem as RoomRow;
        }

        /// <summary>
        /// A device just came online or went offline (also fires when you plug
        /// or unplug an ESP32). Refresh the room list AND the detected list.
        /// </summary>
        private void OnConnChanged(string deviceId)
        {
            if (_pairing) return;

            Dispatcher.BeginInvoke(new Action(() =>
            {
                LoadRooms();
                LoadDevices(null);

                bool online = !string.IsNullOrEmpty(deviceId) && MqttService.IsOnline(deviceId);
                TxtStatus.Text = online
                    ? "ESP32 plugged in / back online: " + deviceId
                    : "ESP32 unplugged / offline: " + deviceId;
            }));
        }

        // ---------------------------------------------------------------
        // Plug & play device detection
        // ---------------------------------------------------------------

        /// <summary>
        /// Rebuilds the detected-device list from the broker's live online set.
        /// Each row shows the MAC plus whether it is free or already bound.
        /// </summary>
        private void LoadDevices(string statusMessage)
        {
            if (_pairing) return; // don't reshuffle mid-handshake

            string previouslySelected = GetSelectedDeviceMac();

            LstDevices.Items.Clear();

            List<string> devices = MqttService.IsConnected
                ? MqttService.GetOnlineDevices()
                : new List<string>();
            devices.Sort(StringComparer.OrdinalIgnoreCase);

            foreach (string mac in devices)
            {
                string boundRoom = RoomRepository.GetRoomForDevice(mac);
                LstDevices.Items.Add(BuildDeviceItem(mac, boundRoom));
            }

            TrySelect(previouslySelected);

            // live count badge
            TxtDeviceCount.Text = devices.Count == 1
                ? "1 ESP32 plugged in"
                : devices.Count + " ESP32s plugged in";
            TxtDeviceCount.Foreground = devices.Count > 0
                ? new SolidColorBrush(Color.FromRgb(0x16, 0xA3, 0x4A))   // green
                : new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8));  // gray

            if (devices.Count > 0)
            {
                TxtEmptyHint.Visibility = Visibility.Collapsed;
            }
            else
            {
                TxtEmptyHint.Visibility = Visibility.Visible;
                TxtEmptyHint.Text = MqttService.IsConnected
                    ? "No ESP32 detected yet. Plug one in (USB power) - it appears here automatically within a few seconds."
                    : "Not connected to the MQTT broker. Open the Dashboard window first (it connects), then click Refresh.";
            }

            if (!string.IsNullOrEmpty(statusMessage))
            {
                TxtStatus.Text = statusMessage;
            }
        }

        private ListBoxItem BuildDeviceItem(string mac, string boundRoom)
        {
            ListBoxItem item = new ListBoxItem();
            item.Tag = mac;
            item.Padding = new Thickness(8, 6, 8, 6);
            item.Cursor = System.Windows.Input.Cursors.Hand;

            StackPanel panel = new StackPanel();
            panel.Orientation = Orientation.Horizontal;

            TextBlock dot = new TextBlock();
            dot.Text = "\u25CF";   // colored status dot
            dot.Margin = new Thickness(0, 0, 8, 0);
            dot.VerticalAlignment = VerticalAlignment.Center;
            dot.Foreground = boundRoom == null
                ? new SolidColorBrush(Color.FromRgb(0x16, 0xA3, 0x4A))   // green = free
                : new SolidColorBrush(Color.FromRgb(0xF5, 0x9E, 0x0B));  // amber = bound

            TextBlock macText = new TextBlock();
            macText.Text = mac;
            macText.FontWeight = FontWeights.Bold;
            macText.FontSize = 13;
            macText.VerticalAlignment = VerticalAlignment.Center;
            macText.Foreground = new SolidColorBrush(Color.FromRgb(0x0F, 0x17, 0x2A));

            TextBlock stateText = new TextBlock();
            stateText.Text = boundRoom == null
                ? "  ready to pair"
                : "  already bound to Room " + boundRoom;
            stateText.FontSize = 10.5;
            stateText.Margin = new Thickness(8, 0, 0, 0);
            stateText.VerticalAlignment = VerticalAlignment.Center;
            stateText.Foreground = boundRoom == null
                ? new SolidColorBrush(Color.FromRgb(0x16, 0xA3, 0x4A))
                : new SolidColorBrush(Color.FromRgb(0xF5, 0x9E, 0x0B));

            panel.Children.Add(dot);
            panel.Children.Add(macText);
            panel.Children.Add(stateText);

            item.Content = panel;
            return item;
        }

        private string GetSelectedDeviceMac()
        {
            ListBoxItem selected = LstDevices.SelectedItem as ListBoxItem;
            return selected == null ? null : selected.Tag as string;
        }

        private bool TrySelect(string mac)
        {
            if (string.IsNullOrEmpty(mac)) return false;
            foreach (object o in LstDevices.Items)
            {
                ListBoxItem item = o as ListBoxItem;
                if (item == null) continue;
                if (string.Equals(item.Tag as string, mac, StringComparison.OrdinalIgnoreCase))
                {
                    item.IsSelected = true;
                    return true;
                }
            }
            return false;
        }

        private void RefreshDevicesBtn_Click(object sender, RoutedEventArgs e)
        {
            if (!MqttService.IsConnected)
            {
                LoadDevices("Not connected to the MQTT broker. Open the Dashboard window first, then try again.");
                return;
            }
            int count = MqttService.GetOnlineDevices().Count;
            LoadDevices("Scan complete - " + count + (count == 1 ? " ESP32 device" : " ESP32 devices") + " online.");
        }

        // ---------------------------------------------------------------
        // Add room
        // ---------------------------------------------------------------

        private void AddRoomBtn_Click(object sender, RoutedEventArgs e)
        {
            string roomNumber = (TxtNewRoom.Text ?? "").Trim();
            if (roomNumber.Length == 0)
            {
                TxtStatus.Text = "Enter a room number first (example: 101).";
                return;
            }

            if (RoomRepository.Add(roomNumber))
            {
                TxtStatus.Text = "Room " + roomNumber + " added to the database.";
                TxtNewRoom.Text = "";
                LoadRooms();
                SelectRoom(roomNumber);
            }
            else
            {
                TxtStatus.Text = "Room " + roomNumber + " already exists.";
            }
        }

        // ---------------------------------------------------------------
        // Pair device -> bind to room (two gates: online check + PAIRED ack)
        // The MAC now comes from the auto-detected list - nothing to type.
        // ---------------------------------------------------------------

        private async void PairBtn_Click(object sender, RoutedEventArgs e)
        {
            string roomNumber = CmbRooms.SelectedItem as string ?? "";
            string hardwareId = GetSelectedDeviceMac();
            if (!string.IsNullOrEmpty(hardwareId))
            {
                hardwareId = hardwareId.Trim().ToUpperInvariant();
            }

            if (roomNumber.Length == 0)
            {
                TxtStatus.Text = "Select a room first. Add one above if the list is empty.";
                return;
            }
            if (string.IsNullOrEmpty(hardwareId))
            {
                TxtStatus.Text = "Select an ESP32 from the detected list (plug it in if the list is empty).";
                return;
            }
            if (!MqttService.IsConnected)
            {
                TxtStatus.Text = "Not connected to the MQTT broker. Open the Dashboard window first, then try again.";
                return;
            }

            // gate 1: device must be online
            if (!MqttService.IsOnline(hardwareId))
            {
                TxtStatus.Text = hardwareId + " just went offline. Wait for it to reappear in the list, then try again.";
                return;
            }

            _pairing = true;
            PairBtn.IsEnabled = false;
            TxtStatus.Text = "Handshaking with " + hardwareId + " ...";

            try
            {
                // gate 2: wait for the PAIRED ack (max 5 s)
                TaskCompletionSource<bool> tcs = new TaskCompletionSource<bool>();
                Action<string, string> handler = (deviceId, payload) =>
                {
                    if (string.Equals(deviceId, hardwareId, StringComparison.OrdinalIgnoreCase) &&
                        payload != null &&
                        payload.Trim().Equals("PAIRED", StringComparison.OrdinalIgnoreCase))
                    {
                        tcs.TrySetResult(true);
                    }
                };
                MqttService.AckReceived += handler;
                try
                {
                    try
                    {
                        await MqttService.PublishAsync("smartiv/" + hardwareId + "/cmd", "HANDSHAKE");
                    }
                    catch (Exception ex)
                    {
                        TxtStatus.Text = "Publish failed: " + ex.Message;
                    }

                    Task done = await Task.WhenAny(tcs.Task, Task.Delay(5000));

                    if (done == tcs.Task)
                    {
                        RoomRepository.BindDevice(roomNumber, hardwareId);
                        TxtStatus.Text = "Paired! " + hardwareId + " is now bound to Room " + roomNumber +
                            ". Drip-rate readings are saved to the database.";
                        LoadRooms();
                        SelectRoom(roomNumber);
                    }
                    else
                    {
                        TxtStatus.Text = "No PAIRED ack within 5 s. Check the ESP32 LED and serial monitor, then try again.";
                    }
                }
                finally
                {
                    MqttService.AckReceived -= handler;
                }
            }
            finally
            {
                _pairing = false;
                PairBtn.IsEnabled = true;
            }

            LoadDevices(null); // refresh the "bound to Room ..." labels
        }

        // ---------------------------------------------------------------
        // Unbind / delete
        // ---------------------------------------------------------------

        private void UnbindBtn_Click(object sender, RoutedEventArgs e)
        {
            RoomRow row = SelectedRoom();
            if (row == null || row.DeviceId.Length == 0)
            {
                TxtStatus.Text = "Select a room that has a paired device.";
                return;
            }

            MessageBoxResult confirm = MessageBox.Show(this,
                "Unbind " + row.DeviceId + " from Room " + row.RoomNumber + "?",
                "Unbind Device", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (confirm != MessageBoxResult.Yes) return;

            _ = MqttService.PublishAsync("smartiv/" + row.DeviceId + "/cmd", "UNPAIR");
            RoomRepository.UnbindDevice(row.RoomNumber);
            TxtStatus.Text = "Device unbound from Room " + row.RoomNumber + ". UNPAIR command sent.";
            LoadRooms();
            LoadDevices(null);
        }

        private void DeleteBtn_Click(object sender, RoutedEventArgs e)
        {
            RoomRow row = SelectedRoom();
            if (row == null)
            {
                TxtStatus.Text = "Select a room to delete.";
                return;
            }

            MessageBoxResult confirm = MessageBox.Show(this,
                "Delete Room " + row.RoomNumber + "?\n\n" +
                "Its drip-rate history is removed from the database too.\n" +
                "The ESP32 itself is not deleted - unplugging a device never removes a room.",
                "Delete Room", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (confirm != MessageBoxResult.Yes) return;

            if (row.DeviceId.Length > 0)
            {
                _ = MqttService.PublishAsync("smartiv/" + row.DeviceId + "/cmd", "UNPAIR");
            }

            RoomRepository.Delete(row.RoomNumber);
            TxtStatus.Text = "Room " + row.RoomNumber + " deleted.";
            LoadRooms();
            LoadDevices(null);
        }

        private void DoneBtn_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }

    /// <summary>Flat row model for the room list.</summary>
    public class RoomRow
    {
        public string RoomNumber { get; set; }
        public string DeviceId { get; set; }
        public string DeviceDisplay { get; set; }
        public string StatusText { get; set; }
        public string DpmText { get; set; }
    }
}