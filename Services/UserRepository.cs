using System;
using System.Data.SQLite;
using System.Security.Cryptography;
using System.Text;

namespace SmartIVStation.Services
{
    public class LoginResult
    {
        public bool Success;
        public string Message = "";
    }

    public static class UserRepository
    {
        // ============ PASSWORD HASHING (SHA-256 + per-user salt) ============
        // TODO later: upgrade to BCrypt.Net for production-grade hashing
        public static string NewSalt()
        {
            byte[] bytes = new byte[16];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(bytes);
            var sb = new StringBuilder();
            foreach (byte b in bytes) sb.Append(b.ToString("x2"));
            return sb.ToString();
        }

        public static string HashPassword(string password, string salt)
        {
            using (var sha = SHA256.Create())
            {
                byte[] bytes = Encoding.UTF8.GetBytes(salt + password);
                byte[] hash = sha.ComputeHash(bytes);
                var sb = new StringBuilder();
                foreach (byte b in hash) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }

        // ============ LOGIN ============
        public static LoginResult ValidateLogin(string username, string password)
        {
            var result = new LoginResult();

            using (var conn = Database.GetConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"SELECT Salt, PasswordHash, FullName
                                    FROM Users WHERE Username = @u LIMIT 1;";
                cmd.Parameters.AddWithValue("@u", username);

                using (var reader = cmd.ExecuteReader())
                {
                    if (!reader.Read())
                    {
                        result.Message = "Account not found. Check your username.";
                        return result;
                    }

                    string salt = reader.GetString(0);
                    string storedHash = reader.GetString(1);

                    if (HashPassword(password, salt) == storedHash)
                        result.Success = true;
                    else
                        result.Message = "Incorrect password. Please try again.";
                }
            }
            return result;
        }

        public static bool UserExists(string username)
        {
            using (var conn = Database.GetConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT COUNT(1) FROM Users WHERE Username = @u;";
                cmd.Parameters.AddWithValue("@u", username);
                return (long)cmd.ExecuteScalar() > 0;
            }
        }

        // ============ FORGOT PASSWORD ============
        // Generates a 6-digit code, stores it with a 10-minute expiry, returns it.
        // TODO later: deliver by email/SMS instead of returning it to the UI.
        public static string GenerateAndStoreResetCode(string username)
        {
            Random rnd = new Random();
            string code = rnd.Next(100000, 999999).ToString();
            string expires = DateTime.UtcNow.AddMinutes(10).ToString("o");   // ISO 8601

            using (var conn = Database.GetConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"UPDATE Users
                                    SET ResetCode = @c, ResetExpires = @e
                                    WHERE Username = @u;";
                cmd.Parameters.AddWithValue("@c", code);
                cmd.Parameters.AddWithValue("@e", expires);
                cmd.Parameters.AddWithValue("@u", username);
                cmd.ExecuteNonQuery();
            }
            return code;
        }

        // Checks the code AND that it has not expired
        public static bool ValidateResetCode(string username, string code)
        {
            using (var conn = Database.GetConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"SELECT ResetCode, ResetExpires
                                    FROM Users WHERE Username = @u LIMIT 1;";
                cmd.Parameters.AddWithValue("@u", username);

                using (var reader = cmd.ExecuteReader())
                {
                    if (!reader.Read()) return false;

                    string stored = reader.IsDBNull(0) ? "" : reader.GetString(0);
                    if (stored == "" || stored != code.Trim()) return false;

                    string expiresRaw = reader.IsDBNull(1) ? "" : reader.GetString(1);
                    if (expiresRaw == "") return false;

                    DateTime expires;
                    if (!DateTime.TryParse(expiresRaw, null,
                            System.Globalization.DateTimeStyles.RoundtripKind,
                            out expires))
                        return false;

                    return DateTime.UtcNow <= expires;
                }
            }
        }

        // Re-hash with a NEW salt and clear any pending reset code
        public static bool UpdatePassword(string username, string newPassword)
        {
            string salt = NewSalt();
            using (var conn = Database.GetConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"UPDATE Users
                                    SET Salt = @s, PasswordHash = @h,
                                        ResetCode = NULL, ResetExpires = NULL
                                    WHERE Username = @u;";
                cmd.Parameters.AddWithValue("@s", salt);
                cmd.Parameters.AddWithValue("@h", HashPassword(newPassword, salt));
                cmd.Parameters.AddWithValue("@u", username);
                return cmd.ExecuteNonQuery() > 0;
            }
        }
        // ============ CREATE ACCOUNT ============
        public static void CreateUser(string username, string password, string fullName, string role)
        {
            string salt = NewSalt();

            using (var conn = Database.GetConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"INSERT INTO Users (Username, FullName, Salt, PasswordHash, Role)
                            VALUES (@u, @f, @s, @h, @r);";
                cmd.Parameters.AddWithValue("@u", username);
                cmd.Parameters.AddWithValue("@f", fullName);
                cmd.Parameters.AddWithValue("@s", salt);
                cmd.Parameters.AddWithValue("@h", HashPassword(password, salt));
                cmd.Parameters.AddWithValue("@r", role);
                cmd.ExecuteNonQuery();
            }
        }
    }
}