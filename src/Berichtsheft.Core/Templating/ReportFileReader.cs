using Berichtsheft.Core.Dtos;

namespace Berichtsheft.Core.Templating;

/// <summary>Reads a filled-in Ausbildungsnachweis from .docx, .doc (converted with Word or LibreOffice) or .pdf.</summary>
public static class ReportFileReader
{
    public static readonly string[] Extensions = { ".docx", ".doc", ".pdf" };

    public static ImportWeek Read(byte[] data, string fileName, OfficeConverter converter)
    {
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        return ext switch
        {
            ".docx" => DocxReportReader.Read(data, fileName),
            ".doc" => DocxReportReader.Read(ToDocx(data, converter), fileName),
            ".pdf" => PdfReportReader.Read(data, fileName),
            _ => throw new TemplateError($"Dateityp „{ext}“ wird nicht unterstützt – bitte .docx, .doc oder .pdf wählen."),
        };
    }

    private static byte[] ToDocx(byte[] doc, OfficeConverter converter)
    {
        try { return converter.DocToDocx(doc); }
        catch (FeatureUnavailableError) { throw; }
        catch (Exception exc) when (exc is not OutOfMemoryException and not AppError)
        {
            throw new TemplateError("Die .doc-Datei konnte nicht umgewandelt werden – bitte in Word als .docx speichern.", exc);
        }
    }
}
