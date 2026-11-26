
using System;

namespace SmartIVStation.Models
{
    public class SensorData
    {
        public string DeviceId { get; set; }

        // IR drip sensor
        public double Dpm { get; set; }

        // Existing mock values
        public double FluidLevel { get; set; }
        public bool Bubble { get; set; }

        // NEW: HX711 load cell
        public double? WeightGrams { get; set; }

        // NEW: estimated remaining fluid volume
        public double? FluidMl { get; set; }

        public DateTime ReceivedAt { get; set; }

        public string RawJson { get; set; }
    }
}
