namespace myFirstDotnetProject.Services.Reporting.Models;

public record PdfExportResult(
    byte[] Content,
    string FileName,
    string ContentType = "application/pdf");
