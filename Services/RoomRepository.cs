using System;
using System.Collections.Generic;
using System.Data.SQLite;
using SmartIVStation.Models;

namespace SmartIVStation.Services
{
    /// <summary>
    /// CRUD for hospital rooms (Rooms table in smartiv.db).
    /// All SQL lives here - the UI never touches the database directly.
    /// </summary>
    public static class RoomRepository
    {
        // ---------------------------------------------------------------
        // Queries
        // ---------------------------------------------------------------

        public static List<Room> GetAll()
        {
            List<Room> rooms = new List<Room>();
            using (SQLiteConnection con = new SQLiteConnection(SensorDatabase.ConnectionString))
            {
                con.Open();
                using (SQLiteCommand cmd = new SQLiteCommand(
                    "SELECT Id, RoomNumber, DeviceId, CreatedAt FROM Rooms ORDER BY RoomNumber", con))
                using (SQLiteDataReader r = cmd.ExecuteReader())
                {
                    while (r.Read())
                    {
                        rooms.Add(ReadRoom(r));
                    }
                }
            }
            return rooms;
        }

        public static Room GetByNumber(string roomNumber)
        {
            using (SQLiteConnection con = new SQLiteConnection(SensorDatabase.ConnectionString))
            {
                con.Open();
                using (SQLiteCommand cmd = new SQLiteCommand(
                    "SELECT Id, RoomNumber, DeviceId, CreatedAt FROM Rooms WHERE RoomNumber = @rn COLLATE NOCASE LIMIT 1", con))
                {
                    cmd.Parameters.AddWithValue("@rn", roomNumber ?? "");
                    using (SQLiteDataReader r = cmd.ExecuteReader())
                    {
                        if (r.Read()) return ReadRoom(r);
                    }
                }
            }
            return null;
        }

        public static Room GetByDevice(string deviceId)
        {
            using (SQLiteConnection con = new SQLiteConnection(SensorDatabase.ConnectionString))
            {
                con.Open();
                using (SQLiteCommand cmd = new SQLiteCommand(
                    "SELECT Id, RoomNumber, DeviceId, CreatedAt FROM Rooms " +
                    "WHERE DeviceId IS NOT NULL AND UPPER(DeviceId) = UPPER(@dev) LIMIT 1", con))
                {
                    cmd.Parameters.AddWithValue("@dev", deviceId ?? "");
                    using (SQLiteDataReader r = cmd.ExecuteReader())
                    {
                        if (r.Read()) return ReadRoom(r);
                    }
                }
            }
            return null;
        }

        /// <summary>Room number that a device is bound to, or null when unbound.</summary>
        public static string GetRoomForDevice(string deviceId)
        {
            Room room = GetByDevice(deviceId);
            return room == null ? null : room.RoomNumber;
        }

        public static bool RoomExists(string roomNumber)
        {
            return GetByNumber(roomNumber) != null;
        }

        public static List<Room> GetUnboundRooms()
        {
            List<Room> rooms = new List<Room>();
            using (SQLiteConnection con = new SQLiteConnection(SensorDatabase.ConnectionString))
            {
                con.Open();
                using (SQLiteCommand cmd = new SQLiteCommand(
                    "SELECT Id, RoomNumber, DeviceId, CreatedAt FROM Rooms " +
                    "WHERE DeviceId IS NULL ORDER BY RoomNumber", con))
                using (SQLiteDataReader r = cmd.ExecuteReader())
                {
                    while (r.Read()) rooms.Add(ReadRoom(r));
                }
            }
            return rooms;
        }

        // ---------------------------------------------------------------
        // Commands
        // ---------------------------------------------------------------

        /// <summary>Adds a room. Returns false when the room number already exists.</summary>
        public static bool Add(string roomNumber)
        {
            roomNumber = (roomNumber ?? "").Trim();
            if (roomNumber.Length == 0)
            {
                throw new ArgumentException("Room number is required.");
            }

            using (SQLiteConnection con = new SQLiteConnection(SensorDatabase.ConnectionString))
            {
                con.Open();
                using (SQLiteCommand cmd = new SQLiteCommand(
                    "INSERT INTO Rooms (RoomNumber, DeviceId, CreatedAt) VALUES (@rn, NULL, @ts)", con))
                {
                    cmd.Parameters.AddWithValue("@rn", roomNumber);
                    cmd.Parameters.AddWithValue("@ts", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                    try
                    {
                        cmd.ExecuteNonQuery();
                        return true;
                    }
                    catch (SQLiteException)
                    {
                        return false; // UNIQUE constraint -> duplicate room number
                    }
                }
            }
        }

        /// <summary>
        /// Deletes a room AND its drip-rate history. Called only from Room Settings -
        /// unplugging the ESP32 must never delete a room.
        /// </summary>
        public static bool Delete(string roomNumber)
        {
            using (SQLiteConnection con = new SQLiteConnection(SensorDatabase.ConnectionString))
            {
                con.Open();
                using (SQLiteTransaction tx = con.BeginTransaction())
                {
                    int roomRows = 0;
                    using (SQLiteCommand cmd = new SQLiteCommand(
                        "DELETE FROM Rooms WHERE RoomNumber = @rn COLLATE NOCASE", con, tx))
                    {
                        cmd.Parameters.AddWithValue("@rn", roomNumber ?? "");
                        roomRows = cmd.ExecuteNonQuery();
                    }
                    using (SQLiteCommand cmd = new SQLiteCommand(
                        "DELETE FROM DripReadings WHERE RoomNumber = @rn COLLATE NOCASE", con, tx))
                    {
                        cmd.Parameters.AddWithValue("@rn", roomNumber ?? "");
                        cmd.ExecuteNonQuery();
                    }
                    tx.Commit();
                    return roomRows > 0;
                }
            }
        }

        /// <summary>
        /// Binds a device (MAC address) to a room. If the device was bound to
        /// another room before, that old binding is cleared automatically.
        /// </summary>
        public static bool BindDevice(string roomNumber, string deviceId)
        {
            if (string.IsNullOrWhiteSpace(roomNumber) || string.IsNullOrWhiteSpace(deviceId))
            {
                return false;
            }
            deviceId = deviceId.Trim().ToUpperInvariant();

            using (SQLiteConnection con = new SQLiteConnection(SensorDatabase.ConnectionString))
            {
                con.Open();
                using (SQLiteTransaction tx = con.BeginTransaction())
                {
                    // a device can only live in one room
                    using (SQLiteCommand cmd = new SQLiteCommand(
                        "UPDATE Rooms SET DeviceId = NULL WHERE DeviceId IS NOT NULL AND UPPER(DeviceId) = UPPER(@dev) AND RoomNumber <> @rn COLLATE NOCASE", con, tx))
                    {
                        cmd.Parameters.AddWithValue("@dev", deviceId);
                        cmd.Parameters.AddWithValue("@rn", roomNumber.Trim());
                        cmd.ExecuteNonQuery();
                    }
                    int rows;
                    using (SQLiteCommand cmd = new SQLiteCommand(
                        "UPDATE Rooms SET DeviceId = @dev WHERE RoomNumber = @rn COLLATE NOCASE", con, tx))
                    {
                        cmd.Parameters.AddWithValue("@dev", deviceId);
                        cmd.Parameters.AddWithValue("@rn", roomNumber.Trim());
                        rows = cmd.ExecuteNonQuery();
                    }
                    tx.Commit();
                    return rows > 0;
                }
            }
        }

        public static bool UnbindDevice(string roomNumber)
        {
            using (SQLiteConnection con = new SQLiteConnection(SensorDatabase.ConnectionString))
            {
                con.Open();
                using (SQLiteCommand cmd = new SQLiteCommand(
                    "UPDATE Rooms SET DeviceId = NULL WHERE RoomNumber = @rn COLLATE NOCASE", con))
                {
                    cmd.Parameters.AddWithValue("@rn", roomNumber ?? "");
                    return cmd.ExecuteNonQuery() > 0;
                }
            }
        }

        // ---------------------------------------------------------------

        private static Room ReadRoom(SQLiteDataReader r)
        {
            Room room = new Room();
            room.Id = Convert.ToInt32(r["Id"]);
            room.RoomNumber = Convert.ToString(r["RoomNumber"]);
            object dev = r["DeviceId"];
            room.DeviceId = dev == DBNull.Value ? null : Convert.ToString(dev);
            object created = r["CreatedAt"];
            room.CreatedAt = created == DBNull.Value ? "" : Convert.ToString(created);
            return room;
        }
    }
}