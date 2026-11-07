using System;
using System.Collections.Generic;
using SmartIVStation.Models;

namespace SmartIVStation.Services
{
    /// <summary>
    /// Keeps the newest SensorData packet of every device in memory and
    /// persists the IR-sensor drip rate into SQLite.
    ///
    /// Call SensorDataCache.Initialize() ONCE at startup (DashboardWindow does it).
    /// After that every window can simply subscribe to SensorDataCache.Updated
    /// instead of touching MqttService directly.
    ///
    /// DB rule: readings are stored ONLY for devices that are bound to a room.
    /// </summary>
    public static class SensorDataCache
    {
        private static readonly object _sync = new object();
        private static readonly Dictionary<string, SensorData> _latest =
            new Dictionary<string, SensorData>(StringComparer.OrdinalIgnoreCase);
        private static bool _initialized;

        /// <summary>Raised on a background thread for every sensor packet received.</summary>
        public static event Action<SensorData> Updated;

        public static void Initialize()
        {
            if (_initialized) return;
            _initialized = true;
            MqttService.DataReceived += OnDataReceived;
        }

        private static void OnDataReceived(SensorData data)
        {
            if (data == null || string.IsNullOrEmpty(data.DeviceId)) return;

            lock (_sync)
            {
                _latest[data.DeviceId] = data;
            }

            // ---- persist the REAL drip rate (only for devices bound to a room) ----
            try
            {
                string roomNumber = RoomRepository.GetRoomForDevice(data.DeviceId);
                if (!string.IsNullOrEmpty(roomNumber))
                {
                    DripRateRepository.Insert(data, roomNumber);
                }
            }
            catch
            {
                // database problems must never break the MQTT pipeline
            }

            Action<SensorData> handler = Updated;
            if (handler != null) handler(data);
        }

        /// <summary>Newest packet of a device, or null when nothing arrived yet.</summary>
        public static SensorData GetLatest(string deviceId)
        {
            if (string.IsNullOrEmpty(deviceId)) return null;
            lock (_sync)
            {
                SensorData data;
                return _latest.TryGetValue(deviceId, out data) ? data : null;
            }
        }

        /// <summary>Latest live drip rate of a device, or null when unknown.</summary>
        public static double? GetLatestDpm(string deviceId)
        {
            SensorData data = GetLatest(deviceId);
            return data == null ? (double?)null : data.Dpm;
        }
    }
}