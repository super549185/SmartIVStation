using System;
using System.Collections.Generic;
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
    /// Plug & play pairing window.
    ///
    /// No MAC typing: the window asks MqttService for every ONLINE ESP32
    /// (the broker keeps retained "online" flags, so already-powered boards
    /// appear instantly) and refreshes live via DeviceCameOnline /
    /// DeviceWentOffline whenever a board is plugged in or unplugged.
    ///
    /// Pairing still uses the two gates:
    ///   Gate 1: MqttService.IsOnline(mac)
    ///   Gate 2: HANDSHAKE command -> PAIRED ack within 5 seconds
    /// </summary>
    public partial class PairDeviceWindow : Window
    {
        private string _preselectedDevice;  // MAC passed in by another window (optional)
        private bool _pairing;              // freezes the list while a handshake runs

        public PairDeviceWindow()
        {
            InitializeComponent();
            Loaded += OnLoaded;
            Closed += OnClosed;

            // LIVE plug & play detection (works even while the window is open)
            MqttService.DeviceCameOnline += OnDeviceCameOnline;
            MqttService.DeviceWentOffline += OnDeviceWentOffline;
        }

        // Kept so existing callers like "new PairDeviceWindow(mac)" still compile.
        // The MAC is now pre-SELECTED in the list instead of typed into a TextBox.
        public PairDeviceWindow(string hardwareId) : this()
        {
            _preselectedDevice = hardwareId;
        }

        // ---------------------------------------------------------
        // Load / unload
        // ---------------------------------------------------------

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            SensorDatabase.Apply();
            LoadRooms();
            LoadDevices("Looking for ESP32 devices...");
        }

        private void OnClosed(object sender, EventArgs e)
        {
            MqttService.DeviceCameOnline -= OnDeviceCameOnline;
            MqttService.DeviceWentOffline -= OnDeviceWentOffline;
        }

        // ---------------------------------------------------------
        // Live plug & play detection
        // ---------------------------------------------------------

        private void OnDeviceCameOnline(string deviceId)
        {
            // MQTT thread -> UI thread
            Dispatcher.BeginInvoke(new Action(() =>
            {
                LoadDevices("New ESP32 plugged in: " + deviceId);
            }));
        }

        private void OnDeviceWentOffline(string deviceId)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                LoadDevices("ESP32 unplugged / lost connection: " + deviceId);
            }));
        }

        /// <summary>
        /// Rebuilds the device list from the broker's live online set.
        /// Each row shows the MAC plus whether it is still free or already
        /// bound to a room.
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

            // keep the user's selection stable across refreshes,
            // otherwise select the MAC that was passed into the constructor
            if (!TrySelect(previouslySelected))
            {
                TrySelect(_preselectedDevice);
            }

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
                    ? "No ESP32 detected yet. Plug one in (USB power) - it will appear here automatically within a few seconds."
                    : "Not connected to the MQTT broker. Start Mosquitto first, then click Refresh list.";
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
            item.Padding = new Thickness(10, 8, 10, 8);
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
            macText.FontSize = 14;
            macText.VerticalAlignment = VerticalAlignment.Center;
            macText.Foreground = new SolidColorBrush(Color.FromRgb(0x0F, 0x17, 0x2A));

            TextBlock stateText = new TextBlock();
            stateText.Text = boundRoom == null
                ? "  ready to pair"
                : "  already bound to Room " + boundRoom;
            stateText.FontSize = 12;
            stateText.Margin = new Thickness(10, 0, 0, 0);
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

        private void RefreshBtn_Click(object sender, RoutedEventArgs e)
        {
            if (!MqttService.IsConnected)
            {
                LoadDevices("Not connected to the MQTT broker. Check that Mosquitto is running.");
                return;
            }
            int count = MqttService.GetOnlineDevices().Count;
            LoadDevices("Scan complete - " + count + (count == 1 ? " ESP32 device" : " ESP32 devices") + " online.");
        }

        // ---------------------------------------------------------
        // Rooms dropdown
        // ---------------------------------------------------------

        private void LoadRooms()
        {
            List<Room> rooms = RoomRepository.GetAll();
            List<string> roomNumbers = rooms.Select(r => r.RoomNumber).ToList();
            CmbRooms.ItemsSource = roomNumbers;
            if (roomNumbers.Count > 0) CmbRooms.SelectedIndex = 0;
        }

        // ---------------------------------------------------------
        // Pair (two gates: online check + HANDSHAKE/PAIRED ack)
        // ---------------------------------------------------------

        private async void PairBtn_Click(object sender, RoutedEventArgs e)
        {
            string roomNumber = CmbRooms.SelectedItem as string;
            string hardwareId = GetSelectedDeviceMac();

            if (string.IsNullOrWhiteSpace(hardwareId))
            {
                TxtStatus.Text = "Select an ESP32 from the list above (plug it in if the list is empty).";
                return;
            }
            if (string.IsNullOrWhiteSpace(roomNumber))
            {
                TxtStatus.Text = "Choose a room first (step 2).";
                return;
            }
            if (!MqttService.IsConnected)
            {
                TxtStatus.Text = "Not connected to the MQTT broker. Check that Mosquitto is running.";
                return;
            }
            if (!MqttService.IsOnline(hardwareId))
            {
                TxtStatus.Text = hardwareId + " just went offline. Wait for it to reappear, then try again.";
                return;
            }

            _pairing = true;
            PairBtn.IsEnabled = false;

            try
            {
                TxtStatus.Text = "Pairing " + hardwareId + " with Room " + roomNumber + " ... waiting for the device to confirm.";

                TaskCompletionSource<bool> tcs = new TaskCompletionSource<bool>();
                Action<string, string> handler = (deviceId, payload) =>
                {
                    if (string.Equals(deviceId, hardwareId, StringComparison.OrdinalIgnoreCase) &&
                        payload.Trim().Equals("PAIRED", StringComparison.OrdinalIgnoreCase))
                    {
                        tcs.TrySetResult(true);
                    }
                };

                MqttService.AckReceived += handler;
                try
                {
                    await MqttService.PublishAsync("smartiv/" + hardwareId + "/cmd", "HANDSHAKE");

                    Task done = await Task.WhenAny(tcs.Task, Task.Delay(5000));

                    if (done == tcs.Task)
                    {
                        RoomRepository.BindDevice(roomNumber, hardwareId);
                        TxtStatus.Text = "Paired! " + hardwareId + " is now bound to Room " + roomNumber + ".";
                    }
                    else
                    {
                        TxtStatus.Text = "No PAIRED confirmation within 5 s. Make sure the SmartIV firmware is running on " + hardwareId + ", then try again.";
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

        // ---------------------------------------------------------
        // Unbind
        // ---------------------------------------------------------

        private void UnbindBtn_Click(object sender, RoutedEventArgs e)
        {
            string selectedMac = GetSelectedDeviceMac();
            string selectedRoom = CmbRooms.SelectedItem as string;

            // prefer the selected device's current room, fall back to the dropdown
            string targetRoom = null;
            if (!string.IsNullOrWhiteSpace(selectedMac))
            {
                targetRoom = RoomRepository.GetRoomForDevice(selectedMac);
            }
            if (string.IsNullOrWhiteSpace(targetRoom))
            {
                targetRoom = selectedRoom;
            }
            if (string.IsNullOrWhiteSpace(targetRoom))
            {
                TxtStatus.Text = "Select a device (or a room) to unbind.";
                return;
            }

            Room room = RoomRepository.GetByNumber(targetRoom);
            if (room == null || string.IsNullOrEmpty(room.DeviceId))
            {
                TxtStatus.Text = "Room " + targetRoom + " has no device bound to it.";
                return;
            }

            string deviceId = room.DeviceId;

            // tell the ESP32 it is free again (best effort, no wait)
            _ = MqttService.PublishAsync("smartiv/" + deviceId + "/cmd", "UNPAIR");

            RoomRepository.UnbindDevice(room.RoomNumber);
            TxtStatus.Text = "Room " + room.RoomNumber + " is now free (was bound to " + deviceId + ").";

            LoadDevices(null);
        }

        private void CloseBtn_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}