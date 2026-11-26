
using System;
using System.Data.SQLite;
using System.IO;

namespace SmartIVStation.Services
{
    public static class SensorDatabase
    {
        public static readonly string DbFile =
            Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                "smartiv.db");

        public static string ConnectionString
        {
            get
            {
                return "Data Source=" + DbFile +
                       ";Version=3;Pooling=True;";
            }
        }

        public static void Apply()
        {
            string folder = Path.GetDirectoryName(DbFile);

            if (!string.IsNullOrEmpty(folder) &&
                !Directory.Exists(folder))
            {
                Directory.CreateDirectory(folder);
            }

            if (!File.Exists(DbFile))
                SQLiteConnection.CreateFile(DbFile);

            using (SQLiteConnection con =
                   new SQLiteConnection(ConnectionString))
            {
                con.Open();

                // Create Rooms only if it does not already exist.
                // Never rename or replace an existing Rooms table.
                Execute(con, @"
CREATE TABLE IF NOT EXISTS Rooms (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    RoomNumber TEXT NOT NULL UNIQUE COLLATE NOCASE,
    DeviceId TEXT,
    CreatedAt TEXT NOT NULL
);");

                Execute(con, @"
CREATE TABLE IF NOT EXISTS DripReadings (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    DeviceId TEXT NOT NULL,
    RoomNumber TEXT,
    Dpm REAL NOT NULL DEFAULT 0,
    FluidLevel REAL,
    Bubble INTEGER NOT NULL DEFAULT 0,
    RecordedAt TEXT NOT NULL
);");

                // NEW: HX711 weight history
                Execute(con, @"
CREATE TABLE IF NOT EXISTS WeightReadings (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    DeviceId TEXT NOT NULL,
    RoomNumber TEXT NOT NULL,
    WeightGrams REAL NOT NULL,
    FluidMl REAL,
    RecordedAt TEXT NOT NULL
);");

                Execute(con, @"
CREATE INDEX IF NOT EXISTS
IX_DripReadings_Room
ON DripReadings(RoomNumber, RecordedAt);");

                Execute(con, @"
CREATE INDEX IF NOT EXISTS
IX_DripReadings_Device
ON DripReadings(DeviceId, RecordedAt);");

                Execute(con, @"
CREATE INDEX IF NOT EXISTS
IX_WeightReadings_Room
ON WeightReadings(RoomNumber, RecordedAt);");

                Execute(con, @"
CREATE INDEX IF NOT EXISTS
IX_WeightReadings_Device
ON WeightReadings(DeviceId, RecordedAt);");

                // Keep sensor history for the most recent 24 hours.
                Execute(con, @"
DELETE FROM DripReadings
WHERE RecordedAt <
datetime('now', 'localtime', '-1 day');");

                Execute(con, @"
DELETE FROM WeightReadings
WHERE RecordedAt <
datetime('now', 'localtime', '-1 day');");
            }
        }

        private static void Execute(
            SQLiteConnection con,
            string sql)
        {
            using (SQLiteCommand cmd =
                   new SQLiteCommand(sql, con))
            {
                cmd.ExecuteNonQuery();
            }
        }
    }
}
