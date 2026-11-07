using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MQTTnet;
using MQTTnet.Client;
using SmartIVStation.Models;

namespace SmartIVStation.Services
{
    /// <summary>
    /// Central MQTT client for the desktop app (MQTTnet 4.3.7.1207).
    ///
    /// Subscribes to:
    ///   smartiv/+/status  -> online / offline (retained + Last Will)
    ///   smartiv/+/data    -> sensor JSON, parsed into SensorData and raised on DataReceived
    ///   smartiv/+/ack     -> text acks (PAIRED, UNPAIRED, PONG, ...)
    /// </summary>
    public static class MqttService
    {
        private static IMqttClient _client;
        private static readonly object _sync = new object();
        private static readonly HashSet<string> _onlineDevices =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static string BrokerHost { get; private set; }
        public static int BrokerPort { get; private set; }

        public static bool IsConnected
        {
            get { return _client != null && _client.IsConnected; }
        }

        // ---------------------------------------------------------
        // Events
        // ---------------------------------------------------------

        public static event Action<string> DeviceCameOnline;    // deviceId
        public static event Action<string> DeviceWentOffline;   // deviceId
        public static event Action<SensorData> DataReceived;    // parsed sensor packet
        public static event Action<string, string> AckReceived; // deviceId, ack text

        // ---------------------------------------------------------
        // Connect / disconnect
        // ---------------------------------------------------------

        public static async Task ConnectAsync(string host, int port)
        {
            BrokerHost = host;
            BrokerPort = port;

            if (_client == null)
            {
                MqttFactory factory = new MqttFactory();
                _client = factory.CreateMqttClient();
                _client.ApplicationMessageReceivedAsync += OnMessageReceivedAsync;
                _client.ConnectedAsync += OnConnectedAsync;
                _client.DisconnectedAsync += OnDisconnectedAsync;
            }

            if (_client.IsConnected) return;

            MqttClientOptions options = new MqttClientOptionsBuilder()
                .WithTcpServer(host, port)
                .WithClientId("smartiv-station-" + Guid.NewGuid().ToString("N").Substring(0, 8))
                .WithKeepAlivePeriod(TimeSpan.FromSeconds(5))
                .Build();

            await _client.ConnectAsync(options, CancellationToken.None);
        }

        public static async Task DisconnectAsync()
        {
            if (_client != null && _client.IsConnected)
            {
                await _client.DisconnectAsync();
            }
        }

        // ---------------------------------------------------------
        // Publish / query helpers
        // ---------------------------------------------------------

        public static async Task PublishAsync(string topic, string payload, bool retain = false)
        {
            if (_client == null || !_client.IsConnected) return;

            MqttApplicationMessage message = new MqttApplicationMessageBuilder()
                .WithTopic(topic)
                .WithPayload(Encoding.UTF8.GetBytes(payload))
                .WithRetainFlag(retain)
                .Build();

            await _client.PublishAsync(message, CancellationToken.None);
        }

        public static bool IsOnline(string deviceId)
        {
            if (string.IsNullOrEmpty(deviceId)) return false;
            lock (_sync)
            {
                return _onlineDevices.Contains(deviceId);
            }
        }

        public static List<string> GetOnlineDevices()
        {
            lock (_sync)
            {
                return new List<string>(_onlineDevices);
            }
        }

        // ---------------------------------------------------------
        // Internal handlers
        // ---------------------------------------------------------

        private static async Task OnConnectedAsync(MqttClientConnectedEventArgs args)
        {
            // (re)subscribe after every successful connect
            MqttClientSubscribeOptions subscribeOptions = new MqttClientSubscribeOptionsBuilder()
                .WithTopicFilter(f => f.WithTopic("smartiv/+/status"))
                .WithTopicFilter(f => f.WithTopic("smartiv/+/data"))
                .WithTopicFilter(f => f.WithTopic("smartiv/+/ack"))
                .Build();

            await _client.SubscribeAsync(subscribeOptions, CancellationToken.None);
        }

        private static Task OnDisconnectedAsync(MqttClientDisconnectedEventArgs args)
        {
            // The desktop app itself lost the broker -> everything is offline now.
            List<string> snapshot;
            lock (_sync)
            {
                snapshot = new List<string>(_onlineDevices);
                _onlineDevices.Clear();
            }
            foreach (string deviceId in snapshot)
            {
                Action<string> handler = DeviceWentOffline;
                if (handler != null) handler(deviceId);
            }
            return Task.CompletedTask;
        }

        private static Task OnMessageReceivedAsync(MqttApplicationMessageReceivedEventArgs e)
        {
            try
            {
                string topic = e.ApplicationMessage.Topic ?? "";

                ArraySegment<byte> seg = e.ApplicationMessage.PayloadSegment;
                string payload = (seg.Array != null && seg.Count > 0)
                    ? Encoding.UTF8.GetString(seg.Array, seg.Offset, seg.Count)
                    : "";

                // expected: smartiv/{deviceId}/{kind}
                string[] parts = topic.Split('/');
                if (parts.Length != 3 || parts[0] != "smartiv") return Task.CompletedTask;

                string deviceId = parts[1];
                string kind = parts[2];

                if (kind == "status")
                {
                    bool online = payload.Trim().ToLowerInvariant() == "online";
                    bool changed;
                    lock (_sync)
                    {
                        changed = online ? _onlineDevices.Add(deviceId) : _onlineDevices.Remove(deviceId);
                    }
                    if (changed)
                    {
                        if (online)
                        {
                            Action<string> handler = DeviceCameOnline;
                            if (handler != null) handler(deviceId);
                        }
                        else
                        {
                            Action<string> handler = DeviceWentOffline;
                            if (handler != null) handler(deviceId);
                        }
                    }
                }
                else if (kind == "data")
                {
                    SensorData data = ParseSensorData(deviceId, payload);
                    if (data != null)
                    {
                        Action<SensorData> handler = DataReceived;
                        if (handler != null) handler(data);
                    }
                }
                else if (kind == "ack")
                {
                    Action<string, string> handler = AckReceived;
                    if (handler != null) handler(deviceId, payload.Trim());
                }
            }
            catch
            {
                // a malformed payload must never crash the app
            }
            return Task.CompletedTask;
        }

        // ---------------------------------------------------------
        // Minimal JSON parsing (no extra NuGet packages needed).
        // The firmware sends a small flat JSON:
        //   {"device":"...","fluid_level":87.4,"dpm":36,"bubble":false}
        // ---------------------------------------------------------

        private static SensorData ParseSensorData(string deviceId, string json)
        {
            string dpmStr = ExtractValue(json, "dpm");
            string fluidStr = ExtractValue(json, "fluid_level");
            string bubbleStr = ExtractValue(json, "bubble");

            if (dpmStr == null && fluidStr == null) return null;

            SensorData data = new SensorData();
            data.DeviceId = deviceId;
            data.ReceivedAt = DateTime.Now;
            data.RawJson = json;

            double number;
            data.Dpm = (dpmStr != null &&
                        double.TryParse(dpmStr, NumberStyles.Any, CultureInfo.InvariantCulture, out number))
                       ? number : 0.0;

            data.FluidLevel = (fluidStr != null &&
                               double.TryParse(fluidStr, NumberStyles.Any, CultureInfo.InvariantCulture, out number))
                              ? number : 0.0;

            data.Bubble = bubbleStr != null &&
                          (bubbleStr.Equals("true", StringComparison.OrdinalIgnoreCase) || bubbleStr == "1");

            return data;
        }

        private static string ExtractValue(string json, string key)
        {
            if (string.IsNullOrEmpty(json)) return null;
            Match m = Regex.Match(
                json,
                "\"" + Regex.Escape(key) + "\"\\s*:\\s*(-?[0-9]+(?:\\.[0-9]+)?|true|false)",
                RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value : null;
        }
    }
}