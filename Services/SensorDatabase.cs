using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.IO;

namespace SmartIVStation.Services
{
    /// <summary>
    /// Creates / repairs the SQLite tables used by the room + IR-sensor features.
    ///
    /// IMPORTANT: this class points at the same smartiv.db file that your existing
    /// Database.cs creates (next to the .exe). It deliberately does NOT touch the
    /// Users table, so your login code keeps working unchanged.
    ///
    /// NEW: if a table exists but was created by an OLDER build (missing columns
    /// like RoomNumber), it is renamed to &lt;name&gt;_old_&lt;timestamp&gt; as a backup
    /// and a fresh, correct table is created. This fixes the crash
    /// "SQL logic error: no such column: RoomNumber" after login.
    ///
    /// Call SensorDatabase.Apply() once at startup (DashboardWindow.OnLoaded does it).
    /// It is safe to call many times.
    /// </summary>
    public static class SensorDatabase
    {
        /// <summary>
        /// Same file your existing Database.cs uses: smartiv.db next to the .exe.
        /// If your Database.cs uses a different path, change ONLY this line.
        /// </summary>
        public static readonly string DbFile =
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "smartiv.db");

        public static string ConnectionString
        {
            get { return "Data Source=" + DbFile + ";Version=3;Pooling=True;"; }
        }

        public static void Apply()
        {
            string folder = Path.GetDirectoryName(DbFile);
            if (!string.IsNullOrEmpty(folder) && !Directory.Exists(folder))
            {
                Directory.CreateDirectory(folder);
            }
            if (!File.Exists(DbFile))
            {
                SQLiteConnection.CreateFile(DbFile);
            }

            using (SQLiteConnection con = new SQLiteConnection(ConnectionString))
            {
                con.Open();

                // ---------------- Rooms ----------------
                // One row per hospital room. DeviceId = MAC of the paired ESP32,
                // NULL while the room has no device. Rooms are ONLY deleted
                // through Room Settings (never by unplugging hardware).
                RepairTable(con, "Rooms",
                    new[] { "Id", "RoomNumber", "DeviceId", "CreatedAt" },
                    @"CREATE TABLE Rooms (
                        Id         INTEGER PRIMARY KEY AUTOINCREMENT,
                        RoomNumber TEXT NOT NULL UNIQUE COLLATE NOCASE,
                        DeviceId   TEXT,
                        CreatedAt  TEXT NOT NULL)");

                // ---------------- DripReadings ----------------
                // Every data packet of a device that is bound to a room is
                // recorded here (5 s interval). Dpm is the REAL value measured
                // by the IR sensor on GPIO34; FluidLevel / Bubble are mock.
                RepairTable(con, "DripReadings",
                    new[] { "Id", "DeviceId", "RoomNumber", "Dpm", "FluidLevel", "Bubble", "RecordedAt" },
                    @"CREATE TABLE DripReadings (
                        Id         INTEGER PRIMARY KEY AUTOINCREMENT,
                        DeviceId   TEXT NOT NULL,
                        RoomNumber TEXT,
                        Dpm        REAL    NOT NULL DEFAULT 0,
                        FluidLevel REAL,
                        Bubble     INTEGER NOT NULL DEFAULT 0,
                        RecordedAt TEXT NOT NULL)");

                Exec(con, "CREATE INDEX IF NOT EXISTS IX_DripReadings_Room ON DripReadings(RoomNumber, RecordedAt)");
                Exec(con, "CREATE INDEX IF NOT EXISTS IX_DripReadings_Device ON DripReadings(DeviceId, RecordedAt)");

                // Keep the file small: on startup, drop readings older than 24 h.
                Exec(con, "DELETE FROM DripReadings WHERE RecordedAt < datetime('now', 'localtime', '-1 day')");
            }
        }

        // -------------------------------------------------------------------
        // Schema auto-repair
        // -------------------------------------------------------------------

        /// <summary>
        /// If the table exists but is missing any required column (schema from an
        /// older build), rename it to a backup and create a fresh, correct table.
        /// Any other table (Users, ...) is never touched.
        /// </summary>
        private static void RepairTable(SQLiteConnection con, string table,
                                        string[] requiredColumns, string createSql)
        {
            if (!TableExists(con, table))
            {
                Exec(con, createSql);          // normal first run
                return;
            }

            if (TableHasAllColumns(con, table, requiredColumns))
            {
                return;                        // schema already correct - nothing to do
            }

            // Stale schema from an older build -> back it up and rebuild.
            string backup = table + "_old_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");
            Exec(con, "ALTER TABLE " + table + " RENAME TO " + backup);
            DropNamedIndexes(con, backup);     // free the index names for the new table

            Exec(con, createSql);
        }

        private static bool TableExists(SQLiteConnection con, string table)
        {
            using (SQLiteCommand cmd = new SQLiteCommand(
                "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND UPPER(name) = UPPER(@t)", con))
            {
                cmd.Parameters.AddWithValue("@t", table);
                return Convert.ToInt64(cmd.ExecuteScalar()) > 0;
            }
        }

        private static bool TableHasAllColumns(SQLiteConnection con, string table, string[] requiredColumns)
        {
            HashSet<string> columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (SQLiteCommand cmd = new SQLiteCommand("PRAGMA table_info(" + table + ")", con))
            using (SQLiteDataReader r = cmd.ExecuteReader())
            {
                while (r.Read())
                {
                    columns.Add(Convert.ToString(r["name"]));
                }
            }

            foreach (string c in requiredColumns)
            {
                if (!columns.Contains(c)) return false;
            }
            return true;
        }

        /// <summary>
        /// Renamed tables keep their index names, which would block the
        /// CREATE INDEX statements on the fresh table. Drop them from the backup.
        /// </summary>
        private static void DropNamedIndexes(SQLiteConnection con, string table)
        {
            List<string> indexNames = new List<string>();
            using (SQLiteCommand cmd = new SQLiteCommand("PRAGMA index_list(" + table + ")", con))
            using (SQLiteDataReader r = cmd.ExecuteReader())
            {
                while (r.Read())
                {
                    indexNames.Add(Convert.ToString(r["name"]));
                }
            }

            foreach (string idx in indexNames)
            {
                // auto-indexes enforce UNIQUE constraints and cannot be dropped
                if (idx.StartsWith("sqlite_autoindex", StringComparison.OrdinalIgnoreCase)) continue;
                Exec(con, "DROP INDEX IF EXISTS \"" + idx + "\"");
            }
        }

        private static void Exec(SQLiteConnection con, string sql)
        {
            using (SQLiteCommand cmd = new SQLiteCommand(sql, con))
            {
                cmd.ExecuteNonQuery();
            }
        }
    }
}