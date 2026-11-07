using System;

namespace SmartIVStation.Models
{
    /// <summary>
    /// One telemetry packet coming from an ESP32 on smartiv/&lt;deviceId&gt;/data.
    /// dpm (drip rate from the IR sensor on GPIO34) is REAL data.
    /// FluidLevel and Bubble are still mock values produced by the firmware.
    /// </summary>
    public class SensorData
    {
        public string DeviceId { get; set; }

        /// <summary>Real drip rate in drops per minute (IR sensor, GPIO34).</summary>
        public double Dpm { get; set; }

        /// <summary>MOCK: simulated bag level in percent.</summary>
        public double FluidLevel { get; set; }

        /// <summary>MOCK: always false for now.</summary>
        public bool Bubble { get; set; }

        /// <summary>Local time when the packet arrived at the desktop app.</summary>
        public DateTime ReceivedAt { get; set; }

        /// <summary>Original JSON, useful for debugging.</summary>
        public string RawJson { get; set; }
    }
}