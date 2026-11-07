namespace SmartIVStation.Models
{
    /// <summary>
    /// A hospital room. Stored in the Rooms table of smartiv.db.
    /// A room lives in the database until it is deleted from
    /// Room Settings - unplugging the ESP32 never deletes it.
    /// </summary>
    public class Room
    {
        public int Id { get; set; }

        public string RoomNumber { get; set; }

        /// <summary>MAC address of the paired ESP32, or null when the room has no device yet.</summary>
        public string DeviceId { get; set; }

        public string CreatedAt { get; set; }

        // ----- runtime-only fields (not stored in the database) -----

        public bool IsOnline { get; set; }

        /// <summary>Latest real drip rate (dpm) known for the bound device, if any.</summary>
        public double? LatestDpm { get; set; }
    }
}