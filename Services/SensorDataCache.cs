
using System;
using System.Collections.Generic;
using SmartIVStation.Models;

namespace SmartIVStation.Services
{
    public static class SensorDataCache
    {
        private static readonly object _sync = new object();

        private static readonly Dictionary<string, SensorData> _latest =
            new Dictionary<string, SensorData>(
                StringComparer.OrdinalIgnoreCase);

        private static bool _initialized;

        public static event Action<SensorData> Updated;

        public static void Initialize()
        {
            if (_initialized)
                return;

            _initialized = true;
            MqttService.DataReceived += OnDataReceived;
        }

        private static void OnDataReceived(SensorData data)
        {
            if (data == null ||
                string.IsNullOrEmpty(data.DeviceId))
                return;

            lock (_sync)
            {
                _latest[data.DeviceId] = data;
            }

            try
            {
                string roomNumber =
                    RoomRepository.GetRoomForDevice(data.DeviceId);

                if (!string.IsNullOrEmpty(roomNumber))
                {
                    // Existing drip history
                    DripRateRepository.Insert(
                        data,
                        roomNumber);

                    // NEW: weight history
                    if (data.WeightGrams.HasValue)
                    {
                        WeightReadingRepository.Insert(
                            data,
                            roomNumber);
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(
                    "Sensor database error: " + ex.Message);
            }

            Action<SensorData> handler = Updated;

            if (handler != null)
                handler(data);
        }

        public static SensorData GetLatest(string deviceId)
        {
            if (string.IsNullOrEmpty(deviceId))
                return null;

            lock (_sync)
            {
                SensorData data;

                return _latest.TryGetValue(
                    deviceId,
                    out data)
                    ? data
                    : null;
            }
        }

        public static double? GetLatestDpm(string deviceId)
        {
            SensorData data = GetLatest(deviceId);

            return data == null
                ? (double?)null
                : data.Dpm;
        }
    }
}
