using System.Text.RegularExpressions;

var builder = WebApplication.CreateBuilder(args);
var store = new ObservationStore(builder.Configuration["WeatherDb"] ?? "weather.db");
store.Initialize();
builder.Services.AddSingleton(store);
builder.Services.AddProblemDetails();
var app = builder.Build();
app.UseExceptionHandler();

app.MapGet("/health", () => Results.Ok(new { status = "ready" }));
app.MapPost("/stations/{station}/observations", (string station, Observation body, ObservationStore db) =>
{
    if (!ValidStation(station) || body.TemperatureC is not (>= -100 and <= 70)
        || body.Humidity is not (>= 0 and <= 100)
        || body.ObservedAt is not { } time || time < DateTimeOffset.UnixEpoch)
        return Results.Problem("Supply a station ID, an ISO timestamp from 1970 onward, temperature (-100 to 70 C) and humidity (0 to 100%).", statusCode: 400);

    var id = station.ToUpperInvariant();
    var key = time.ToUnixTimeMilliseconds();
    var result = db.Add(id, key, body.TemperatureC.Value, body.Humidity.Value);
    var location = $"/stations/{id}/observations/{key}";
    return result switch
    {
        WriteResult.Created => Results.Created(location, new { id, key }),
        WriteResult.Replayed => Results.Ok(new { id, key }),
        _ => Results.Conflict(new { error = "A different observation already exists at this millisecond." })
    };
});
app.MapGet("/stations/{station}/observations/{key:long}", (string station, long key, ObservationStore db) =>
    db.Find(station.ToUpperInvariant(), key) is { } value ? Results.Ok(value) : Results.NotFound());
app.MapGet("/stations/{station}/summary", (string station, DateTimeOffset from, DateTimeOffset to, ObservationStore db) =>
{
    if (!ValidStation(station) || from.ToUnixTimeMilliseconds() >= to.ToUnixTimeMilliseconds() || to - from > TimeSpan.FromDays(31))
        return Results.Problem("Choose a station and a positive window of at most 31 days.", statusCode: 400);
    return Results.Ok(db.Summarize(station.ToUpperInvariant(), from.ToUnixTimeMilliseconds(), to.ToUnixTimeMilliseconds()));
});
app.Run();

static bool ValidStation(string id) => Regex.IsMatch(id, @"\A[A-Za-z0-9-]{1,32}\z");
public record Observation(DateTimeOffset? ObservedAt, double? TemperatureC, int? Humidity);
public enum WriteResult { Created, Replayed, Conflict }
