using myFirstDotnetProject.Services.Reporting.Models;
using myFirstDotnetProject.ViewModels;

namespace myFirstDotnetProject.Services.Reporting.Interfaces;

public interface IReportPdfExporter
{
    PdfExportResult Export(ResearchDetailViewModel detail);
}
