using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.Globalization;
using SmartIVStation.Models;

namespace SmartIVStation.Services
{
    /// <summary>
    /// One recorded drip-rate measurement (IR sensor, GPIO34).
    /// </summary>
    public class DripReading
    {
        public long Id { get; set; }
        public string DeviceId { get; set; }
        public string RoomNumber { get; set; }

        /// <summary>REAL drops-per-minute measured by the IR sensor.</summary>
        public double Dpm { get; set; }

        /// <summary>Mock value from the firmware, stored for reference.</summary>
        public double? FluidLevel { get; set; }

        /// <summary>Mock value from the firmware, stored for reference.</summary>
        public bool Bubble { get; set; }

        public DateTime RecordedAt { get; set; }

        /// <summary>Ready-to-show time for grids / lists.</summary>
        public string TimeText
        {
            get { return RecordedAt.ToString("HH:mm:ss"); }
        }
    }

    /// <summary>
    /// Persists every IR-sensor reading into the DripReadings table.
    /// SensorDataCache calls Insert() for every data packet of a device
    /// that is bound to a room (5 s interval).
    /// </summary>
    public static class DripRateRepository
    {
        public static void Insert(SensorData data, string roomNumber)
        {
            if (data == null) return;

            using (SQLiteConnection con = new SQLiteConnection(SensorDatabase.ConnectionString))
            {
                con.Open();
                using (SQLiteCommand cmd = new SQLiteCommand(
                    "INSERT INTO DripReadings (DeviceId, RoomNumber, Dpm, FluidLevel, Bubble, RecordedAt) " +
                    "VALUES (@dev, @room, @dpm, @fluid, @bubble, @ts)", con))
                {
                    cmd.Parameters.AddWithValue("@dev", data.DeviceId ?? "");
                    cmd.Parameters.AddWithValue("@room", (object)roomNumber ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@dpm", data.Dpm);
                    cmd.Parameters.AddWithValue("@fluid", data.FluidLevel);
                    cmd.Parameters.AddWithValue("@bubble", data.Bubble ? 1 : 0);
                    cmd.Parameters.AddWithValue("@ts", data.ReceivedAt.ToString("yyyy-MM-dd HH:mm:ss"));
                    cmd.ExecuteNonQuery();
                }
            }
        }

        /// <summary>Newest readings of a room (for the RoomMonitor grid).</summary>
        public static List<DripReading> GetLatestByRoom(string roomNumber, int limit)
        {
            List<DripReading> list = new List<DripReading>();
            using (SQLiteConnection con = new SQLiteConnection(SensorDatabase.ConnectionString))
            {
                con.Open();
                using (SQLiteCommand cmd = new SQLiteCommand(
                    "SELECT Id, DeviceId, RoomNumber, Dpm, FluidLevel, Bubble, RecordedAt " +
                    "FROM DripReadings WHERE RoomNumber = @rn COLLATE NOCASE " +
                    "ORDER BY Id DESC LIMIT @lim", con))
                {
                    cmd.Parameters.AddWithValue("@rn", roomNumber ?? "");
                    cmd.Parameters.AddWithValue("@lim", limit);
                    using (SQLiteDataReader r = cmd.ExecuteReader())
                    {
                        while (r.Read()) list.Add(ReadReading(r));
                    }
                }
            }
            return list;
        }

        /// <summary>The most recent reading of a device, or null.</summary>
        public static DripReading GetLatestByDevice(string deviceId)
        {
            using (SQLiteConnection con = new SQLiteConnection(SensorDatabase.ConnectionString))
            {
                con.Open();
                using (SQLiteCommand cmd = new SQLiteCommand(
                    "SELECT Id, DeviceId, RoomNumber, Dpm, FluidLevel, Bubble, RecordedAt " +
                    "FROM DripReadings WHERE UPPER(DeviceId) = UPPER(@dev) " +
                    "ORDER BY Id DESC LIMIT 1", con))
                {
                    cmd.Parameters.AddWithValue("@dev", deviceId ?? "");
                    using (SQLiteDataReader r = cmd.ExecuteReader())
                    {
                        if (r.Read()) return ReadReading(r);
                    }
                }
            }
            return null;
        }

        // ---------------------------------------------------------------

        private static DripReading ReadReading(SQLiteDataReader r)
        {
            DripReading d = new DripReading();
            d.Id = Convert.ToInt64(r["Id"]);
            d.DeviceId = Convert.ToString(r["DeviceId"]);
            object room = r["RoomNumber"];
            d.RoomNumber = room == DBNull.Value ? "" : Convert.ToString(room);
            d.Dpm = Convert.ToDouble(r["Dpm"]);
            object fluid = r["FluidLevel"];
            d.FluidLevel = fluid == DBNull.Value ? (double?)null : Convert.ToDouble(fluid);
            d.Bubble = Convert.ToInt64(r["Bubble"]) != 0;
            d.RecordedAt = DateTime.ParseExact(
                Convert.ToString(r["RecordedAt"]),
                "yyyy-MM-dd HH:mm:ss",
                CultureInfo.InvariantCulture);
            return d;
        }
    }
}