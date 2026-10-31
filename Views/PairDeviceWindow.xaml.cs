using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using SmartIVStation.Services;

namespace SmartIVStation.Views
{
    public partial class PairDeviceWindow : Window
    {
        // The dashboard reads this after the dialog closes
        public string PairedRoom { get; private set; } = "Room 105";

        public PairDeviceWindow()
        {
            InitializeComponent();
            Loaded += PairDeviceWindow_Loaded;
        }

        // ============ PLUG-AND-PLAY DISCOVERY ============
        private void PairDeviceWindow_Loaded(object sender, RoutedEventArgs e)
        {
            RefreshDiscovered();
            MqttService.DeviceCameOnline += MqttService_DeviceCameOnline;
            MqttService.DeviceWentOffline += MqttService_DeviceWentOffline;
            Closed += PairDeviceWindow_Closed;
        }

        private void PairDeviceWindow_Closed(object sender, EventArgs e)
        {
            MqttService.DeviceCameOnline -= MqttService_DeviceCameOnline;
            MqttService.DeviceWentOffline -= MqttService_DeviceWentOffline;
        }

        private void MqttService_DeviceCameOnline(string deviceId)
        {
            Dispatcher.Invoke(RefreshDiscovered);
        }

        private void MqttService_DeviceWentOffline(string deviceId)
        {
            Dispatcher.Invoke(() =>
            {
                RefreshDiscovered();

                // stale selection: the ID in the text box just went offline -> clear it
                if (TxtHardwareId.Text.Trim() == deviceId)
                    TxtHardwareId.Text = "";
            });
        }

        private void RefreshDiscovered()
        {
            List<string> current = MqttService.GetOnlineDevices();
            List<string> items = LvDiscovered.Items.OfType<string>().ToList();

            foreach (string id in current)
                if (!items.Contains(id)) LvDiscovered.Items.Add(id);

            foreach (string id in items)
                if (!current.Contains(id)) LvDiscovered.Items.Remove(id);
        }

        private void LvDiscovered_DoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (LvDiscovered.SelectedItem != null)
                TxtHardwareId.Text = LvDiscovered.SelectedItem.ToString();
        }

        // ============ PAIRING FLOW ============
        private async void BtnPair_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(TxtHardwareId.Text))
            {
                MessageBox.Show("Please enter the hardware ID.", "SmartIV",
                                MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            PairedRoom = string.IsNullOrWhiteSpace(TxtRoom.Text) ? "Room 105" : TxtRoom.Text.Trim();

            BtnPair.IsEnabled = false;
            StatusOk.Visibility = Visibility.Collapsed;
            StatusWait.Visibility = Visibility.Visible;

            await Task.Delay(1500);   // UI simulation of the handshake delay ONLY

            StatusWait.Visibility = Visibility.Collapsed;
            StatusOk.Visibility = Visibility.Visible;
            BtnContinue.Visibility = Visibility.Visible;
            BtnPair.Content = "Resend Handshake";
            BtnPair.IsEnabled = true;
        }

        // Tells the dashboard "pairing finished" — but ONLY after the device
        // is proven online AND confirms with a real PAIRED acknowledgment.
        private async void BtnContinue_Click(object sender, RoutedEventArgs e)
        {
            string deviceId = TxtHardwareId.Text.Trim();

            if (string.IsNullOrWhiteSpace(deviceId))
            {
                MessageBox.Show("Please select or enter a hardware ID first.", "SmartIV",
                                MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (!MqttService.IsConnected)
            {
                MessageBox.Show("MQTT is not connected — cannot pair.\n" +
                                "Check that Mosquitto is running and the broker IP is correct.",
                                "SmartIV", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // ===== GATE 1: refuse to handshake an offline device =====
            if (!MqttService.IsOnline(deviceId))
            {
                MessageBox.Show("Device " + deviceId + " is NOT online.\n\n" +
                                "It was probably disconnected. Power it on, wait for it to appear " +
                                "in the Discovered Devices list, then double-click it.",
                                "SmartIV", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;   // dialog stays open — no fake pairing
            }

            // ===== GATE 2: wait for the ESP32's PAIRED ack (max 5 s) =====
            BtnContinue.IsEnabled = false;
            StatusOk.Visibility = Visibility.Collapsed;
            StatusWait.Visibility = Visibility.Visible;

            bool paired = await WaitForPairAckAsync(deviceId, TimeSpan.FromSeconds(5));

            StatusWait.Visibility = Visibility.Collapsed;
            BtnContinue.IsEnabled = true;

            if (!paired)
            {
                MessageBox.Show("No 'PAIRED' confirmation from " + deviceId +
                                " within 5 seconds.\n\nThe device likely disconnected mid-handshake. " +
                                "It has NOT been paired.",
                                "SmartIV", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;   // dialog stays open — no fake pairing
            }

            // TODO later: save the room <-> deviceId binding to SQLite here

            DialogResult = true;   // success — dashboard opens the Room Monitor
        }

        // Publishes HANDSHAKE and waits for the device's PAIRED reply.
        // The ack handler is attached BEFORE publishing so the reply can't be missed.
        private static async Task<bool> WaitForPairAckAsync(string deviceId, TimeSpan timeout)
        {
            var tcs = new TaskCompletionSource<bool>();

            Action<string, string> handler = null;
            handler = (id, payload) =>
            {
                if (id == deviceId && payload == "PAIRED")
                    tcs.TrySetResult(true);
            };

            MqttService.AckReceived += handler;
            try
            {
                await MqttService.PublishAsync("smartiv/" + deviceId + "/cmd", "HANDSHAKE");

                var finished = await Task.WhenAny(tcs.Task, Task.Delay(timeout));
                return finished == tcs.Task && tcs.Task.Result;
            }
            finally
            {
                MqttService.AckReceived -= handler;
            }
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }
    }
}