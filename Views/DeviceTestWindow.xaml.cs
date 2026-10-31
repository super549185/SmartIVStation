using MQTTnet;
using MQTTnet.Client;
using MQTTnet.Protocol;
using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;

namespace SmartIVStation.Views
{
    public partial class DeviceTestWindow : Window
    {
        private IMqttClient _mqtt;

        private const string TopicCmd = "smartiv/test/cmd";     // PC -> ESP32
        private const string TopicAck = "smartiv/test/ack";     // ESP32 -> PC
        private const string TopicStatus = "smartiv/test/status";  // online/offline

        public DeviceTestWindow()
        {
            InitializeComponent();
        }

        // ============ CONNECT TO BROKER ============
        private async void BtnConnect_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var factory = new MqttFactory();
                _mqtt = factory.CreateMqttClient();

                _mqtt.ApplicationMessageReceivedAsync += OnMessageReceivedAsync;
                _mqtt.DisconnectedAsync += OnDisconnectedAsync;

                var options = new MqttClientOptionsBuilder()
                    .WithTcpServer(TxtBrokerIp.Text.Trim(), int.Parse(TxtPort.Text))
                    .WithClientId("smartiv-station-" + Guid.NewGuid().ToString("N").Substring(0, 6))
                    .WithTimeout(TimeSpan.FromSeconds(5))
                    .Build();

                Log("Connecting to broker " + TxtBrokerIp.Text.Trim() + " ...");
                await _mqtt.ConnectAsync(options);

                var sub = new MqttClientSubscribeOptionsBuilder()
                    .WithTopicFilter(f => f.WithTopic(TopicAck))
                    .WithTopicFilter(f => f.WithTopic(TopicStatus))
                    .Build();
                await _mqtt.SubscribeAsync(sub);

                SetBrokerDot(true, "Broker connected");
                Log("Subscribed to " + TopicAck + " and " + TopicStatus);
            }
            catch (Exception ex)
            {
                SetBrokerDot(false, "Broker offline");
                Log("CONNECT FAILED: " + ex.Message);
            }
        }

        private async void BtnDisconnect_Click(object sender, RoutedEventArgs e)
        {
            if (_mqtt != null && _mqtt.IsConnected)
            {
                await _mqtt.DisconnectAsync();
                Log("Disconnected from broker.");
            }
        }

        // ============ RECEIVE ============
        private Task OnMessageReceivedAsync(MqttApplicationMessageReceivedEventArgs e)
        {
            string topic = e.ApplicationMessage.Topic;
            string payload = e.ApplicationMessage.ConvertPayloadToString();

            // MQTT events arrive on a background thread -> marshal to UI thread
            Dispatcher.Invoke(() =>
            {
                Log("< " + topic + "  ->  " + payload);

                if (topic == TopicStatus)
                {
                    if (payload == "online") SetEspDot(true, "online");
                    else if (payload == "offline") SetEspDot(false, "offline (last will)");
                }
                else if (topic == TopicAck)
                {
                    switch (payload)
                    {
                        case "ESP32_READY":
                            SetEspDot(true, "ready · waiting for handshake");
                            break;
                        case "LED_ON_OK":
                            TxtLedState.Text = "● LED ON — HANDSHAKE OK";
                            TxtLedState.Foreground = (Brush)TryFindResource("OkBrush");
                            SetEspDot(true, "connected · LED ON");
                            break;
                        case "LED_OFF_OK":
                            TxtLedState.Text = "○ LED OFF";
                            TxtLedState.Foreground = (Brush)TryFindResource("MutedBrush");
                            break;
                        case "PONG":
                            Log("   Device is alive ✓");
                            break;
                    }
                }
            });

            return Task.CompletedTask;
        }

        private Task OnDisconnectedAsync(MqttClientDisconnectedEventArgs e)
        {
            Dispatcher.Invoke(() =>
            {
                SetBrokerDot(false, "Broker disconnected");
                SetEspDot(false, "unknown");
                Log("DISCONNECTED from broker.");
            });
            return Task.CompletedTask;
        }

        // ============ SEND ============
        private async Task PublishCmdAsync(string payload)
        {
            if (_mqtt == null || !_mqtt.IsConnected)
            {
                MessageBox.Show("Connect to the broker first.", "SmartIV",
                                MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var msg = new MqttApplicationMessageBuilder()
                .WithTopic(TopicCmd)
                .WithPayload(payload)
                .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce)
                .Build();

            await _mqtt.PublishAsync(msg);
            Log("> " + TopicCmd + "  ->  " + payload);
        }

        private async void BtnHandshake_Click(object sender, RoutedEventArgs e)
            => await PublishCmdAsync("HANDSHAKE");

        private async void BtnLedOff_Click(object sender, RoutedEventArgs e)
            => await PublishCmdAsync("LED_OFF");

        private async void BtnPing_Click(object sender, RoutedEventArgs e)
            => await PublishCmdAsync("PING");

        // ============ NAVIGATION ============
        private void BtnBack_Click(object sender, RoutedEventArgs e) => Close();

        // ============ HELPERS ============
        private void SetBrokerDot(bool ok, string text)
        {
            TxtBrokerPill.Text = "● " + text;
            PillBroker.Background = (Brush)TryFindResource(ok ? "OkSoftBrush" : "DangerSoftBrush");
            TxtBrokerPill.Foreground = (Brush)TryFindResource(ok ? "OkBrush" : "DangerBrush");
        }

        private void SetEspDot(bool online, string text)
        {
            DotEsp.Fill = (Brush)TryFindResource(online ? "OkBrush" : "DangerBrush");
            TxtEspState.Text = "ESP32: " + text;
        }

        private void Log(string line)
        {
            LvLog.Items.Add("[" + DateTime.Now.ToString("HH:mm:ss") + "]  " + line);
            LvLog.ScrollIntoView(LvLog.Items[LvLog.Items.Count - 1]);
        }

        private async void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (_mqtt != null)
            {
                try { if (_mqtt.IsConnected) await _mqtt.DisconnectAsync(); } catch { }
                _mqtt.Dispose();
            }
        }
    }
}