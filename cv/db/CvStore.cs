using Microsoft.Extensions.Options;

namespace cv.db;

/// <summary>Reads and writes the CV HTML file.</summary>
public class CvStore(IOptions<CvOptions> options, IWebHostEnvironment env)
{
    private readonly string _path = Path.Combine(env.ContentRootPath, options.Value.CvPath);

    public string Read() => File.ReadAllText(_path);

    public void Write(string html) => File.WriteAllText(_path, html);
}
