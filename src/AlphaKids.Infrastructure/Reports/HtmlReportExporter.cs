using AlphaKids.Application.Abstractions;
using AlphaKids.Application.Services;

namespace AlphaKids.Infrastructure.Reports;

/// <summary>
/// Exports the educator report as a self-contained, printable HTML file (pt-BR) into
/// <c>%USERPROFILE%/Documents/AlphaKids/Relatorios</c> (or the given directory).
/// Owner: Squad Platform (M3).
/// </summary>
public sealed class HtmlReportExporter(string? outputDirectory = null) : IReportExporter
{
    public string OutputDirectory { get; } = outputDirectory
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "AlphaKids", "Relatorios");

    public string Export(EducatorReport report) => throw new NotImplementedException("Squad Platform: M3");
}
