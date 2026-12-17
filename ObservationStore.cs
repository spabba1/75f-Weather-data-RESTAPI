using Microsoft.Data.Sqlite;

public sealed class ObservationStore(string file)
{
    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = file }.ToString());
        connection.Open();
        return connection;
    }

    public void Initialize()
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            PRAGMA journal_mode = WAL;
            CREATE TABLE IF NOT EXISTS observations (
                station TEXT NOT NULL,
                observed_ms INTEGER NOT NULL,
                temp_c REAL NOT NULL CHECK(temp_c BETWEEN -100 AND 70),
                humidity INTEGER NOT NULL CHECK(humidity BETWEEN 0 AND 100),
                PRIMARY KEY(station, observed_ms)
            ) WITHOUT ROWID;
            """;
        cmd.ExecuteNonQuery();
    }

    public WriteResult Add(string station, long key, double temperature, int humidity)
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        // The database resolves races. Only a key collision is ignored.
        cmd.CommandText = """
            INSERT INTO observations(station, observed_ms, temp_c, humidity)
            VALUES ($station, $key, $temperature, $humidity)
            ON CONFLICT(station, observed_ms) DO NOTHING;
            """;
        cmd.Parameters.AddWithValue("$station", station);
        cmd.Parameters.AddWithValue("$key", key);
        cmd.Parameters.AddWithValue("$temperature", temperature);
        cmd.Parameters.AddWithValue("$humidity", humidity);
        if (cmd.ExecuteNonQuery() == 1) return WriteResult.Created;

        // Rows are immutable and there is no delete endpoint.
        var existing = Find(station, key);
        return existing?.TemperatureC == temperature && existing.Humidity == humidity
            ? WriteResult.Replayed : WriteResult.Conflict;
    }

    public Observation? Find(string station, long key)
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT temp_c, humidity FROM observations WHERE station=$station AND observed_ms=$key";
        cmd.Parameters.AddWithValue("$station", station);
        cmd.Parameters.AddWithValue("$key", key);
        using var row = cmd.ExecuteReader();
        return row.Read() ? new(DateTimeOffset.FromUnixTimeMilliseconds(key), row.GetDouble(0), row.GetInt32(1)) : null;
    }

    public object Summarize(string station, long from, long to)
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            SELECT COUNT(*), MIN(temp_c), MAX(temp_c), ROUND(AVG(temp_c), 2), ROUND(AVG(humidity), 2)
            FROM observations WHERE station=$station AND observed_ms >= $from AND observed_ms < $to;
            """;
        cmd.Parameters.AddWithValue("$station", station);
        cmd.Parameters.AddWithValue("$from", from);
        cmd.Parameters.AddWithValue("$to", to);
        using var row = cmd.ExecuteReader();
        row.Read();
        double? Value(int i) => row.IsDBNull(i) ? null : row.GetDouble(i);
        return new { station, count = row.GetInt64(0), minC = Value(1), maxC = Value(2),
                     averageC = Value(3), averageHumidity = Value(4) };
    }
}
