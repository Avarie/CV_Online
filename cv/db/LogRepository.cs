using LiteDB;
using Microsoft.Extensions.Options;

namespace cv.db;

public interface ILogRepository
{
    void Add(LogItem item);
    List<LogItem> GetAll();
}

/// <summary>Visitor log stored in a LiteDB file. Registered as a singleton: LiteDatabase is thread-safe.</summary>
public sealed class LogRepository : ILogRepository, IDisposable
{
    private readonly LiteDatabase _db;
    private readonly ILiteCollection<LogItem> _logs;

    public LogRepository(IOptions<CvOptions> options, IWebHostEnvironment env)
    {
        var path = Path.Combine(env.ContentRootPath, options.Value.FileDbPath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        // Upgrade=true converts a LiteDB 4 file from the old app to the v5 format on first open.
        _db = new LiteDatabase(new ConnectionString { Filename = path, Upgrade = true });
        _logs = _db.GetCollection<LogItem>("Logs");
        _logs.EnsureIndex(x => x.Date);
    }

    public void Add(LogItem item) => _logs.Insert(item);

    public List<LogItem> GetAll() =>
        _logs.Query().OrderByDescending(x => x.Date).Limit(200).ToList();

    public void Dispose() => _db.Dispose();
}

public class LogItem
{
    public LogItem()
    {
        Id = Guid.NewGuid().ToString();
        Date = DateTime.Now;
    }

    public LogItem(HttpRequest request, string action) : this()
    {
        Ip = request.HttpContext.Connection.RemoteIpAddress.Normalize();
        // Classic ASP.NET's UserHostName was the IP unless reverse DNS was on, so keep the IP here.
        Host = Ip;
        Target = action;
    }

    public string Id { get; set; }
    public DateTime Date { get; set; }
    public string? Ip { get; set; }
    public string? Host { get; set; }
    public string? Target { get; set; }
}
