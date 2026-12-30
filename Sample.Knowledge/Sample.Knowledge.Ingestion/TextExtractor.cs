using System.Text;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

// Stage source material outside the published tree. Never auto-publish local attachments.
internal static class TextExtractor
{
    public static string Draft(string path)
    {
        var extension = Path.GetExtension(path).ToLowerInvariant();
        if (extension is ".txt" or ".md") return File.ReadAllText(path);
        if (extension != ".pdf") throw new NotSupportedException("Use .pdf, .txt or .md.");
        using var pdf = PdfDocument.Open(path);
        var draft = new StringBuilder();
        foreach (var page in pdf.GetPages())
        {
            string text = ContentOrderTextExtractor.GetText(page);
            if (string.IsNullOrWhiteSpace(text))
                throw new InvalidDataException($"No text on page {page.Number}. Review or OCR before publication.");
            draft.AppendLine($"## p. {page.Number}").AppendLine(text).AppendLine();
        }
        return draft.ToString();
    }
}
