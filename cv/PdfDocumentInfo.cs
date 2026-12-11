using System.Text;
using System.Text.RegularExpressions;

namespace cv;

/// <summary>
/// Sets a PDF's document properties (Title, Author, Subject, Keywords, …) without a PDF library.
/// </summary>
/// <remarks>
/// Uses a PDF "incremental update" (PDF spec, section 7.5.6): a new document-information dictionary,
/// a one-entry cross-reference section and a trailer pointing to it are appended to the file.
/// PDF readers use the newest trailer, and the original bytes are left untouched.
/// Needs a classic cross-reference table and trailer, which is what Chrome (Skia/PDF) writes.
/// </remarks>
public static partial class PdfDocumentInfo
{
    /// <param name="pdf">An unencrypted PDF with a classic trailer.</param>
    /// <param name="properties">Entries such as Title or Author; text may be any Unicode.</param>
    /// <exception cref="NotSupportedException">The PDF has no classic trailer, or is encrypted.</exception>
    public static byte[] Set(byte[] pdf, IReadOnlyDictionary<string, string> properties)
    {
        // The trailer and startxref sit at the very end of the file.
        var tailStart = Math.Max(0, pdf.Length - 4096);
        var tail = Encoding.Latin1.GetString(pdf, tailStart, pdf.Length - tailStart);

        var trailer = TrailerPattern().Matches(tail).LastOrDefault()
            ?? throw new NotSupportedException("No classic PDF trailer found (cross-reference streams aren't supported).");
        var trailerEntries = trailer.Groups["entries"].Value;
        if (trailerEntries.Contains("/Encrypt")) throw new NotSupportedException("Encrypted PDFs aren't supported.");

        var size = int.Parse(SizePattern().Match(trailerEntries).Groups[1].Value);
        var root = RootPattern().Match(trailerEntries).Groups[1].Value;
        var id = IdPattern().Match(trailerEntries).Value;  // optional; carried over when present
        if (root.Length == 0) throw new NotSupportedException("The PDF trailer has no /Root.");

        // 1. The new document-information dictionary, as the next free object number.
        var infoNumber = size;
        var now = $"(D:{DateTime.UtcNow:yyyyMMddHHmmss}Z)";
        var update = new StringBuilder("\n");
        var infoOffset = pdf.Length + update.Length;
        update.Append($"{infoNumber} 0 obj\n<<");
        foreach (var (key, value) in properties)
        {
            update.Append($"/{key} {TextString(value)}");
        }
        update.Append($"/CreationDate {now}/ModDate {now}>>\nendobj\n");

        // 2. A cross-reference section with just that object (each entry is exactly 20 bytes),
        //    and a trailer that points to the new dictionary and back to the previous section.
        var xrefOffset = pdf.Length + update.Length;
        update.Append($"xref\n{infoNumber} 1\n{infoOffset:D10} 00000 n \n");
        update.Append($"trailer\n<</Size {infoNumber + 1}/Root {root} R/Info {infoNumber} 0 R{id}/Prev {trailer.Groups["startxref"].Value}>>\n");
        update.Append($"startxref\n{xrefOffset}\n%%EOF\n");

        // Everything above is ASCII, so one char is one byte and the offsets hold.
        var bytes = Encoding.ASCII.GetBytes(update.ToString());
        var result = new byte[pdf.Length + bytes.Length];
        pdf.CopyTo(result, 0);
        bytes.CopyTo(result, pdf.Length);
        return result;
    }

    /// <summary>A PDF text string as hex UTF-16BE with a byte-order mark: any Unicode, nothing to escape.</summary>
    private static string TextString(string value) =>
        $"<FEFF{Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(value))}>";

    [GeneratedRegex(@"trailer\s*<<(?<entries>.*?)>>\s*startxref\s*(?<startxref>\d+)\s*%%EOF", RegexOptions.Singleline)]
    private static partial Regex TrailerPattern();

    [GeneratedRegex(@"/Size\s+(\d+)")]
    private static partial Regex SizePattern();

    [GeneratedRegex(@"/Root\s+(\d+\s+\d+)\s+R")]
    private static partial Regex RootPattern();

    [GeneratedRegex(@"/ID\s*\[[^\]]*\]")]
    private static partial Regex IdPattern();
}
