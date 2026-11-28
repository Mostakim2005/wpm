using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Microsoft.Data.Sqlite;
using WPMOverlay.Models;

namespace WPMOverlay.Services
{
    public class DatabaseService
    {
        private const int CurrentDbSchemaVersion = 1;
        private static readonly UTF8Encoding Utf8NoBom = new(false);

        private readonly string _connectionString;
        private static readonly string DbFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "WPMOverlay");
        private static readonly string DbFilePath = Path.Combine(DbFolder, "typing_history.db");

        public string DatabasePath { get; }

        public DatabaseService(string? databasePath = null)
        {
            DatabasePath = databasePath ?? DbFilePath;
            string? folder = Path.GetDirectoryName(DatabasePath);
            if (!string.IsNullOrEmpty(folder) && !Directory.Exists(folder))
            {
                Directory.CreateDirectory(folder);
            }

            _connectionString = new SqliteConnectionStringBuilder
            {
                DataSource = DatabasePath,
                Mode = SqliteOpenMode.ReadWriteCreate,
                DefaultTimeout = 5
            }.ToString();

            InitializeDatabase();
        }

        private SqliteConnection OpenConnection()
        {
            var connection = new SqliteConnection(_connectionString);
            connection.Open();

            using var pragmaCmd = new SqliteCommand("PRAGMA busy_timeout = 5000; PRAGMA synchronous = NORMAL;", connection);
            pragmaCmd.ExecuteNonQuery();

            return connection;
        }

        private void InitializeDatabase()
        {
            using var connection = OpenConnection();

            using (var walCmd = new SqliteCommand("PRAGMA journal_mode = WAL;", connection))
            {
                walCmd.ExecuteNonQuery();
            }

            string createTablesSql = $@"
                CREATE TABLE IF NOT EXISTS sessions (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    started_at TEXT NOT NULL,
                    ended_at TEXT NOT NULL,
                    duration_seconds REAL NOT NULL,
                    gross_keystrokes INTEGER NOT NULL,
                    backspaces INTEGER NOT NULL,
                    net_words REAL NOT NULL,
                    avg_wpm REAL NOT NULL,
                    peak_15s_wpm REAL NOT NULL,
                    peak_30s_wpm REAL NOT NULL,
                    peak_60s_wpm REAL NOT NULL,
                    accuracy_percent REAL NOT NULL
                );

                CREATE INDEX IF NOT EXISTS idx_sessions_started ON sessions(started_at);
                PRAGMA user_version = {CurrentDbSchemaVersion};
            ";

            using var command = new SqliteCommand(createTablesSql, connection);
            command.ExecuteNonQuery();
        }

        public void SaveSession(TypingSession session)
        {
            try
            {
                using var connection = OpenConnection();

                string insertSql = @"
                    INSERT INTO sessions (
                        started_at, ended_at, duration_seconds, gross_keystrokes,
                        backspaces, net_words, avg_wpm, peak_15s_wpm,
                        peak_30s_wpm, peak_60s_wpm, accuracy_percent
                    ) VALUES (
                        @started_at, @ended_at, @duration_seconds, @gross_keystrokes,
                        @backspaces, @net_words, @avg_wpm, @peak_15s_wpm,
                        @peak_30s_wpm, @peak_60s_wpm, @accuracy_percent
                    );
                    SELECT last_insert_rowid();
                ";

                using var command = new SqliteCommand(insertSql, connection);
                command.Parameters.AddWithValue("@started_at", session.StartedAt.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture));
                command.Parameters.AddWithValue("@ended_at", session.EndedAt.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture));
                command.Parameters.AddWithValue("@duration_seconds", session.DurationSeconds);
                command.Parameters.AddWithValue("@gross_keystrokes", session.GrossKeystrokes);
                command.Parameters.AddWithValue("@backspaces", session.Backspaces);
                command.Parameters.AddWithValue("@net_words", session.NetWords);
                command.Parameters.AddWithValue("@avg_wpm", session.AvgWpm);
                command.Parameters.AddWithValue("@peak_15s_wpm", session.Peak15sWpm);
                command.Parameters.AddWithValue("@peak_30s_wpm", session.Peak30sWpm);
                command.Parameters.AddWithValue("@peak_60s_wpm", session.Peak60sWpm);
                command.Parameters.AddWithValue("@accuracy_percent", session.AccuracyPercent);

                var idObj = command.ExecuteScalar();
                if (idObj != null && long.TryParse(Convert.ToString(idObj, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out long newId))
                {
                    session.Id = newId;
                }
            }
            catch (Exception ex)
            {
                AppLogger.LogError("DatabaseService.SaveSession", ex);
            }
        }

        public StatsSummary GetStatsSummary()
        {
            var summary = new StatsSummary();

            try
            {
                using var connection = OpenConnection();
                using var tx = connection.BeginTransaction();

                string sqlSummary = @"
                    SELECT
                        COALESCE(MAX(MAX(peak_15s_wpm, peak_30s_wpm, peak_60s_wpm, avg_wpm)), 0) AS top_wpm,
                        COALESCE(AVG(avg_wpm), 0) AS avg_wpm,
                        COALESCE(SUM(net_words), 0) AS total_words,
                        COUNT(*) AS session_count
                    FROM sessions;
                ";

                using (var cmd = new SqliteCommand(sqlSummary, connection, tx))
                using (var reader = cmd.ExecuteReader())
                {
                    if (reader.Read())
                    {
                        summary.AllTimeTopWpm = reader.GetDouble(0);
                        summary.OverallAvgWpm = reader.GetDouble(1);
                        summary.TotalWordsTyped = reader.GetDouble(2);
                        summary.TotalSessions = reader.GetInt32(3);
                    }
                }

                string todayStartIso = DateTime.Today.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture);
                string sqlToday = @"
                    SELECT COALESCE(MAX(MAX(peak_15s_wpm, peak_30s_wpm, peak_60s_wpm, avg_wpm)), 0)
                    FROM sessions
                    WHERE started_at >= @today_start;
                ";

                using (var cmdToday = new SqliteCommand(sqlToday, connection, tx))
                {
                    cmdToday.Parameters.AddWithValue("@today_start", todayStartIso);
                    var val = cmdToday.ExecuteScalar();
                    if (val != null && val != DBNull.Value)
                    {
                        summary.TodayTopWpm = Convert.ToDouble(val, CultureInfo.InvariantCulture);
                    }
                }

                string sqlLast = @"
                    SELECT avg_wpm, peak_15s_wpm, peak_30s_wpm, peak_60s_wpm, accuracy_percent
                    FROM sessions
                    ORDER BY id DESC
                    LIMIT 1;
                ";

                using (var cmdLast = new SqliteCommand(sqlLast, connection, tx))
                using (var reader = cmdLast.ExecuteReader())
                {
                    if (reader.Read())
                    {
                        summary.LastSessionWpm = reader.GetDouble(0);
                        summary.LastSession15sWpm = reader.GetDouble(1);
                        summary.LastSession30sWpm = reader.GetDouble(2);
                        summary.LastSession60sWpm = reader.GetDouble(3);
                        summary.LastSessionAccuracy = reader.GetDouble(4);
                    }
                }

                tx.Commit();
            }
            catch (Exception ex)
            {
                AppLogger.LogError("DatabaseService.GetStatsSummary", ex);
                throw;
            }

            return summary;
        }

        public List<TypingSession> GetRecentSessions(int limit = 100, int offset = 0, DateTime? startedAfterUtc = null, double? minAvgWpm = null)
        {
            var sessions = new List<TypingSession>();

            try
            {
                using var connection = OpenConnection();

                var clauses = new List<string>();
                if (startedAfterUtc.HasValue)
                {
                    clauses.Add("started_at >= @started_after");
                }
                if (minAvgWpm.HasValue && minAvgWpm.Value > 0)
                {
                    clauses.Add("avg_wpm >= @min_avg_wpm");
                }

                string whereSql = clauses.Count > 0 ? $"WHERE {string.Join(" AND ", clauses)}" : "";
                string query = $@"
                    SELECT id, started_at, ended_at, duration_seconds,
                           gross_keystrokes, backspaces, net_words, avg_wpm,
                           peak_15s_wpm, peak_30s_wpm, peak_60s_wpm, accuracy_percent
                    FROM sessions
                    {whereSql}
                    ORDER BY id DESC
                    LIMIT @limit OFFSET @offset;
                ";

                using var cmd = new SqliteCommand(query, connection);
                cmd.Parameters.AddWithValue("@limit", Math.Max(1, limit));
                cmd.Parameters.AddWithValue("@offset", Math.Max(0, offset));
                if (startedAfterUtc.HasValue)
                {
                    cmd.Parameters.AddWithValue("@started_after", startedAfterUtc.Value.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture));
                }
                if (minAvgWpm.HasValue && minAvgWpm.Value > 0)
                {
                    cmd.Parameters.AddWithValue("@min_avg_wpm", minAvgWpm.Value);
                }

                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    sessions.Add(new TypingSession
                    {
                        Id = reader.GetInt64(0),
                        StartedAt = DateTime.Parse(reader.GetString(1), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                        EndedAt = DateTime.Parse(reader.GetString(2), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                        DurationSeconds = reader.GetDouble(3),
                        GrossKeystrokes = reader.GetInt32(4),
                        Backspaces = reader.GetInt32(5),
                        NetWords = reader.GetDouble(6),
                        AvgWpm = reader.GetDouble(7),
                        Peak15sWpm = reader.GetDouble(8),
                        Peak30sWpm = reader.GetDouble(9),
                        Peak60sWpm = reader.GetDouble(10),
                        AccuracyPercent = reader.GetDouble(11)
                    });
                }
            }
            catch (Exception ex)
            {
                AppLogger.LogError("DatabaseService.GetRecentSessions", ex);
                throw;
            }

            return sessions;
        }

        public bool DeleteSession(long id)
        {
            try
            {
                using var connection = OpenConnection();

                using var cmd = new SqliteCommand("DELETE FROM sessions WHERE id = @id;", connection);
                cmd.Parameters.AddWithValue("@id", id);
                return cmd.ExecuteNonQuery() > 0;
            }
            catch (Exception ex)
            {
                AppLogger.LogError("DatabaseService.DeleteSession", ex);
                throw;
            }
        }

        public int DeleteSessions(IEnumerable<long> ids)
        {
            int deletedCount = 0;
            try
            {
                using var connection = OpenConnection();
                using var transaction = connection.BeginTransaction();

                using var cmd = new SqliteCommand("DELETE FROM sessions WHERE id = @id;", connection, transaction);
                var idParam = cmd.Parameters.Add("@id", SqliteType.Integer);

                foreach (var id in ids)
                {
                    idParam.Value = id;
                    deletedCount += cmd.ExecuteNonQuery();
                }

                transaction.Commit();
                return deletedCount;
            }
            catch (Exception ex)
            {
                AppLogger.LogError("DatabaseService.DeleteSessions", ex);
                throw;
            }
        }

        public void ClearHistory()
        {
            try
            {
                using var connection = OpenConnection();

                using (var cmd = new SqliteCommand("DELETE FROM sessions;", connection))
                {
                    cmd.ExecuteNonQuery();
                }
                using (var maintenanceCmd = new SqliteCommand("PRAGMA wal_checkpoint(TRUNCATE); VACUUM;", connection))
                {
                    maintenanceCmd.ExecuteNonQuery();
                }
            }
            catch (Exception ex)
            {
                AppLogger.LogError("DatabaseService.ClearHistory", ex);
                throw;
            }
        }

        public void BackupDatabase(string destinationPath)
        {
            try
            {
                using var source = OpenConnection();
                string destConnStr = new SqliteConnectionStringBuilder
                {
                    DataSource = destinationPath,
                    Mode = SqliteOpenMode.ReadWriteCreate,
                    Pooling = false
                }.ToString();

                using var dest = new SqliteConnection(destConnStr);
                dest.Open();
                source.BackupDatabase(dest);
            }
            catch (Exception ex)
            {
                AppLogger.LogError("DatabaseService.BackupDatabase", ex);
                throw;
            }
        }

        public void ExportToCsv(string filePath)
        {
            var sessions = GetRecentSessions(10000);
            using var writer = new StreamWriter(filePath, false, Utf8NoBom);
            writer.WriteLine("Id,Date,DurationSeconds,GrossKeys,Backspaces,AccuracyPercent,NetWords,AvgWpm,Peak15sWpm,Peak30sWpm,Peak60sWpm");

            foreach (var s in sessions)
            {
                writer.WriteLine(FormattableString.Invariant(
                    $"{s.Id},{s.StartedAt.ToLocalTime():yyyy-MM-dd HH:mm:ss},{s.DurationSeconds:F2},{s.GrossKeystrokes},{s.Backspaces},{s.AccuracyPercent:F1},{s.NetWords:F1},{s.AvgWpm:F1},{s.Peak15sWpm:F1},{s.Peak30sWpm:F1},{s.Peak60sWpm:F1}"));
            }
        }
    }
}
