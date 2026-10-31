using MQTTnet;
using MQTTnet.Client;
using MQTTnet.Protocol;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SmartIVStation.Services
{
    public static class MqttService
    {
        private static IMqttClient _client;
        private static readonly HashSet<string> _onlineDevices = new HashSet<string>();

        public static bool IsConnected
        {
            get { return _client != null && _client.IsConnected; }
        }

        // Raised on a background thread — UI must use Dispatcher.Invoke
        public static event Action<string> DeviceCameOnline;        // deviceId
        public static event Action<string> DeviceWentOffline;       // deviceId
        public static event Action<string, string> DataReceived;    // deviceId, payload (future JSON)
        public static event Action<string, string> AckReceived;     // deviceId, payload (PAIRED, etc.)

        public static async Task ConnectAsync(string host, int port)
        {
            if (IsConnected) return;

            var factory = new MqttFactory();
            _client = factory.CreateMqttClient();
            _client.ApplicationMessageReceivedAsync += OnMessageAsync;

            var options = new MqttClientOptionsBuilder()
                .WithTcpServer(host, port)
                .WithClientId("smartiv-station-" + Guid.NewGuid().ToString("N").Substring(0, 6))
                .WithTimeout(TimeSpan.FromSeconds(5))
                .Build();

            await _client.ConnectAsync(options);

            // Wildcards: see EVERY device's presence, data, and acknowledgments
            var sub = new MqttClientSubscribeOptionsBuilder()
                .WithTopicFilter(f => f.WithTopic("smartiv/+/status"))
                .WithTopicFilter(f => f.WithTopic("smartiv/+/data"))
                .WithTopicFilter(f => f.WithTopic("smartiv/+/ack"))   // NEW
                .Build();
            await _client.SubscribeAsync(sub);
        }

        private static Task OnMessageAsync(MqttApplicationMessageReceivedEventArgs e)
        {
            string topic = e.ApplicationMessage.Topic;
            string payload = e.ApplicationMessage.ConvertPayloadToString() ?? "";

            // topic = smartiv/{deviceId}/status | /data | /ack
            string[] parts = topic.Split('/');
            if (parts.Length == 3 && parts[0] == "smartiv")
            {
                string deviceId = parts[1];
                string kind = parts[2];

                if (kind == "status")
                {
                    bool online = (payload == "online");
                    bool changed = online ? _onlineDevices.Add(deviceId)
                                          : _onlineDevices.Remove(deviceId);
                    if (changed)
                    {
                        if (online) { var h = DeviceCameOnline; if (h != null) h(deviceId); }
                        else { var h = DeviceWentOffline; if (h != null) h(deviceId); }
                    }
                }
                else if (kind == "data")
                {
                    var h = DataReceived; if (h != null) h(deviceId, payload);
                }
                else if (kind == "ack")                                    // NEW
                {
                    var h = AckReceived; if (h != null) h(deviceId, payload);
                }
            }
            return Task.CompletedTask;
        }

        public static bool IsOnline(string deviceId)
        {
            return deviceId != null && _onlineDevices.Contains(deviceId);
        }

        public static List<string> GetOnlineDevices()
        {
            return _onlineDevices.ToList();
        }

        public static async Task PublishAsync(string topic, string payload)
        {
            if (!IsConnected) return;
            var msg = new MqttApplicationMessageBuilder()
                .WithTopic(topic)
                .WithPayload(payload)
                .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce)
                .Build();
            await _client.PublishAsync(msg);
        }
    }
}