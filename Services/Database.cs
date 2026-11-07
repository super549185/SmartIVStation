using System;
using System.Data.SQLite;
using System.IO;

namespace SmartIVStation.Services
{
    public static class Database
    {
        private static readonly string DbFile =
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "smartiv.db");

        private static readonly string ConnectionString =
            "Data Source=" + DbFile + ";Version=3;";

        public static SQLiteConnection GetConnection()
        {
            var conn = new SQLiteConnection(ConnectionString);
            conn.Open();
            return conn;
        }

        // Safe to call on every app start (your existing smartiv.db gains the
        // Rooms table automatically via IF NOT EXISTS — no need to delete it)
        public static void Init()
        {
            if (!File.Exists(DbFile))
                SQLiteConnection.CreateFile(DbFile);

            using (var conn = GetConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
CREATE TABLE IF NOT EXISTS Users (
    Id            INTEGER PRIMARY KEY AUTOINCREMENT,
    Username      TEXT NOT NULL UNIQUE,
    FullName      TEXT NOT NULL,
    Salt          TEXT NOT NULL,
    PasswordHash  TEXT NOT NULL,
    Role          TEXT NOT NULL DEFAULT 'Nurse',
    ResetCode     TEXT,
    ResetExpires  TEXT
);

CREATE TABLE IF NOT EXISTS Rooms (
    Id          INTEGER PRIMARY KEY AUTOINCREMENT,
    RoomName    TEXT NOT NULL UNIQUE,
    BedLabel    TEXT NOT NULL DEFAULT 'Bed A',
    DeviceId    TEXT,
    FluidMl     REAL NOT NULL DEFAULT 720,
    CapacityMl  REAL NOT NULL DEFAULT 1000,
    DpmTarget   INTEGER NOT NULL DEFAULT 60,
    DpmCurrent  REAL NOT NULL DEFAULT 61
);";
                cmd.ExecuteNonQuery();
            }

            SeedDefaultUsers();
        }

        // NOTE: no rooms are seeded — the dashboard starts empty by design

        private static void SeedDefaultUsers()
        {
            CreateUserIfMissing("nurse.bernaldez", "demo1234", "Nurse Bernaldez", "Nurse");
            CreateUserIfMissing("nurse.romeo", "demo1234", "Nurse Romeo", "Nurse");
            CreateUserIfMissing("admin", "admin123", "System Admin", "Admin");
        }

        private static void CreateUserIfMissing(string username, string password,
                                                string fullName, string role)
        {
            if (UserRepository.UserExists(username)) return;

            string salt = UserRepository.NewSalt();
            using (var conn = GetConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"INSERT INTO Users (Username, FullName, Salt, PasswordHash, Role)
                                    VALUES (@u, @f, @s, @h, @r);";
                cmd.Parameters.AddWithValue("@u", username);
                cmd.Parameters.AddWithValue("@f", fullName);
                cmd.Parameters.AddWithValue("@s", salt);
                cmd.Parameters.AddWithValue("@h", UserRepository.HashPassword(password, salt));
                cmd.Parameters.AddWithValue("@r", role);
                cmd.ExecuteNonQuery();
            }
        }
    }
}