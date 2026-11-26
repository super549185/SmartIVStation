
using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.Globalization;
using SmartIVStation.Models;

namespace SmartIVStation.Services
{
    public class WeightReading
    {
        public long Id { get; set; }
        public string DeviceId { get; set; }
        public string RoomNumber { get; set; }
        public double WeightGrams { get; set; }
        public double? FluidMl { get; set; }
        public DateTime RecordedAt { get; set; }

        public string TimeText
        {
            get
            {
                return RecordedAt.ToString("HH:mm:ss");
            }
        }
    }

    public static class WeightReadingRepository
    {
        public static void Insert(
            SensorData data,
            string roomNumber)
        {
            if (data == null ||
                !data.WeightGrams.HasValue)
                return;

            using (SQLiteConnection con =
                   new SQLiteConnection(
                       SensorDatabase.ConnectionString))
            {
                con.Open();

                using (SQLiteCommand cmd =
                       new SQLiteCommand(@"
INSERT INTO WeightReadings
(DeviceId, RoomNumber, WeightGrams, FluidMl, RecordedAt)
VALUES
(@device, @room, @weight, @fluid, @time);", con))
                {
                    cmd.Parameters.AddWithValue(
                        "@device",
                        data.DeviceId ?? "");

                    cmd.Parameters.AddWithValue(
                        "@room",
                        roomNumber ?? "");

                    cmd.Parameters.AddWithValue(
                        "@weight",
                        data.WeightGrams.Value);

                    cmd.Parameters.AddWithValue(
                        "@fluid",
                        data.FluidMl.HasValue
                            ? (object)data.FluidMl.Value
                            : DBNull.Value);

                    cmd.Parameters.AddWithValue(
                        "@time",
                        data.ReceivedAt.ToString(
                            "yyyy-MM-dd HH:mm:ss",
                            CultureInfo.InvariantCulture));

                    cmd.ExecuteNonQuery();
                }
            }
        }

        public static List<WeightReading> GetLatestByRoom(
            string roomNumber,
            int limit)
        {
            List<WeightReading> list =
                new List<WeightReading>();

            using (SQLiteConnection con =
                   new SQLiteConnection(
                       SensorDatabase.ConnectionString))
            {
                con.Open();

                using (SQLiteCommand cmd =
                       new SQLiteCommand(@"
SELECT Id, DeviceId, RoomNumber,
       WeightGrams, FluidMl, RecordedAt
FROM WeightReadings
WHERE RoomNumber = @room COLLATE NOCASE
ORDER BY Id DESC
LIMIT @limit;", con))
                {
                    cmd.Parameters.AddWithValue(
                        "@room",
                        roomNumber ?? "");

                    cmd.Parameters.AddWithValue(
                        "@limit",
                        limit);

                    using (SQLiteDataReader r =
                           cmd.ExecuteReader())
                    {
                        while (r.Read())
                        {
                            WeightReading item =
                                new WeightReading();

                            item.Id =
                                Convert.ToInt64(r["Id"]);

                            item.DeviceId =
                                Convert.ToString(r["DeviceId"]);

                            item.RoomNumber =
                                Convert.ToString(r["RoomNumber"]);

                            item.WeightGrams =
                                Convert.ToDouble(r["WeightGrams"]);

                            item.FluidMl =
                                r["FluidMl"] == DBNull.Value
                                    ? (double?)null
                                    : Convert.ToDouble(r["FluidMl"]);

                            item.RecordedAt =
                                DateTime.ParseExact(
                                    Convert.ToString(r["RecordedAt"]),
                                    "yyyy-MM-dd HH:mm:ss",
                                    CultureInfo.InvariantCulture);

                            list.Add(item);
                        }
                    }
                }
            }

            return list;
        }

        public static WeightReading GetLatestByDevice(
            string deviceId)
        {
            using (SQLiteConnection con =
                   new SQLiteConnection(
                       SensorDatabase.ConnectionString))
            {
                con.Open();

                using (SQLiteCommand cmd =
                       new SQLiteCommand(@"
SELECT Id, DeviceId, RoomNumber,
       WeightGrams, FluidMl, RecordedAt
FROM WeightReadings
WHERE UPPER(DeviceId) = UPPER(@device)
ORDER BY Id DESC
LIMIT 1;", con))
                {
                    cmd.Parameters.AddWithValue(
                        "@device",
                        deviceId ?? "");

                    using (SQLiteDataReader r =
                           cmd.ExecuteReader())
                    {
                        if (!r.Read())
                            return null;

                        WeightReading item =
                            new WeightReading();

                        item.Id =
                            Convert.ToInt64(r["Id"]);

                        item.DeviceId =
                            Convert.ToString(r["DeviceId"]);

                        item.RoomNumber =
                            Convert.ToString(r["RoomNumber"]);

                        item.WeightGrams =
                            Convert.ToDouble(r["WeightGrams"]);

                        item.FluidMl =
                            r["FluidMl"] == DBNull.Value
                                ? (double?)null
                                : Convert.ToDouble(r["FluidMl"]);

                        item.RecordedAt =
                            DateTime.ParseExact(
                                Convert.ToString(r["RecordedAt"]),
                                "yyyy-MM-dd HH:mm:ss",
                                CultureInfo.InvariantCulture);

                        return item;
                    }
                }
            }
        }
    }
}
