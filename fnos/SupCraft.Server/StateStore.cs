using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace SupCraft.Server;

public sealed class StateStore
{
    readonly string connectionString;
    readonly object gate = new();
    static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = false
    };

    public StateStore(AppPaths paths)
    {
        Directory.CreateDirectory(paths.DataDirectory);
        connectionString = new SqliteConnectionStringBuilder { DataSource = Path.Combine(paths.DataDirectory, "supcraft.db") }.ToString();
        Initialize();
    }

    void Initialize()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            PRAGMA journal_mode=WAL;
            CREATE TABLE IF NOT EXISTS settings (id INTEGER PRIMARY KEY CHECK (id = 1), json TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS jobs (id TEXT PRIMARY KEY, json TEXT NOT NULL, updated INTEGER NOT NULL);
            """;
        command.ExecuteNonQuery();
    }

    SqliteConnection Open()
    {
        var connection = new SqliteConnection(connectionString);
        connection.Open();
        return connection;
    }

    public AppSettings LoadSettings()
    {
        lock (gate)
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT json FROM settings WHERE id = 1";
            string? json = command.ExecuteScalar() as string;
            var settings = json == null ? new AppSettings() : JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
            return settings with { SourceDirectories = settings.SourceDirectories ?? [] };
        }
    }

    public void SaveSettings(AppSettings settings)
    {
        lock (gate)
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = "INSERT INTO settings (id, json) VALUES (1, $json) ON CONFLICT(id) DO UPDATE SET json = excluded.json";
            command.Parameters.AddWithValue("$json", JsonSerializer.Serialize(settings, JsonOptions));
            command.ExecuteNonQuery();
        }
    }

    public void SaveJob(JobRecord job)
    {
        lock (gate)
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = "INSERT INTO jobs (id, json, updated) VALUES ($id, $json, $updated) ON CONFLICT(id) DO UPDATE SET json = excluded.json, updated = excluded.updated";
            command.Parameters.AddWithValue("$id", job.Id);
            command.Parameters.AddWithValue("$json", JsonSerializer.Serialize(job, JsonOptions));
            command.Parameters.AddWithValue("$updated", job.UpdatedAt.ToUnixTimeMilliseconds());
            command.ExecuteNonQuery();
        }
    }

    public JobRecord? LoadJob(string id)
    {
        lock (gate)
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT json FROM jobs WHERE id = $id";
            command.Parameters.AddWithValue("$id", id);
            string? json = command.ExecuteScalar() as string;
            return json == null ? null : JsonSerializer.Deserialize<JobRecord>(json, JsonOptions);
        }
    }

    // The job list always contains every active job plus the most recent terminal jobs.
    public IReadOnlyList<JobRecord> LoadJobs(int limit = 200)
    {
        limit = Math.Max(0, limit);
        lock (gate)
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT json FROM jobs
                WHERE COALESCE(json_extract(json, '$.status'), '') IN ('queued', 'running')
                   OR id IN (
                       SELECT id FROM jobs
                       WHERE COALESCE(json_extract(json, '$.status'), '') NOT IN ('queued', 'running')
                       ORDER BY updated DESC
                       LIMIT $limit
                   )
                ORDER BY updated DESC
                """;
            command.Parameters.AddWithValue("$limit", limit);
            return ReadJobs(command);
        }
    }

    public IReadOnlyList<string> DeleteTerminalJobs()
    {
        lock (gate)
        {
            using var connection = Open();
            using var transaction = connection.BeginTransaction();
            var ids = new List<string>();
            using (var select = connection.CreateCommand())
            {
                select.Transaction = transaction;
                select.CommandText = """
                    SELECT id FROM jobs
                    WHERE COALESCE(json_extract(json, '$.status'), '') IN ('completed', 'failed', 'canceled')
                    """;
                using var reader = select.ExecuteReader();
                while (reader.Read()) ids.Add(reader.GetString(0));
            }
            using (var delete = connection.CreateCommand())
            {
                delete.Transaction = transaction;
                delete.CommandText = """
                    DELETE FROM jobs
                    WHERE COALESCE(json_extract(json, '$.status'), '') IN ('completed', 'failed', 'canceled')
                    """;
                delete.ExecuteNonQuery();
            }
            transaction.Commit();
            return ids;
        }
    }

    // Used for startup recovery without a history limit.
    public IReadOnlyList<JobRecord> LoadActiveJobs()
    {
        lock (gate)
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT json FROM jobs
                WHERE COALESCE(json_extract(json, '$.status'), '') IN ('queued', 'running')
                ORDER BY updated ASC
                """;
            return ReadJobs(command);
        }
    }

    static IReadOnlyList<JobRecord> ReadJobs(SqliteCommand command)
    {
        using var reader = command.ExecuteReader();
        var jobs = new List<JobRecord>();
        while (reader.Read())
        {
            string json = reader.GetString(0);
            var job = JsonSerializer.Deserialize<JobRecord>(json, JsonOptions);
            if (job != null) jobs.Add(job);
        }
        return jobs;
    }
}
