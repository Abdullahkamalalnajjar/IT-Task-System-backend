using System.Linq.Expressions;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using ItTaskSystem.Application.Common.Interfaces;
using ItTaskSystem.Application.Common.Models;
using ItTaskSystem.Application.Common.Models.Reports;
using ItTaskSystem.Application.Common.Models.Work;
using ItTaskSystem.Domain.Common.Results;
using ItTaskSystem.Domain.Work;
using ItTaskSystem.Infrastructure.Data;

namespace ItTaskSystem.Infrastructure.Services;

public sealed class ReportService(
    AppDbContext context,
    WorkItemQueries queries,
    IUserDirectory directory,
    IWorkItemService workItems,
    IAuditService audit,
    IBusinessClock clock) : IReportService
{
    private const int MaxExportRows = 5000;

    public async Task<ReportDto> GetReportAsync(WorkItemQuery query, CancellationToken ct = default)
    {
        Normalise(query);

        var today = clock.Today;
        var items = await queries.FilterAsync(queries.Visible(query.Kind), query, ct);

        var totals = (await GroupAsync(items, item => 1, today, ct)).FirstOrDefault();
        var byEmployee = await GroupAsync(items, item => item.AssignedToId, today, ct);
        var byLocation = await GroupAsync(items, item => item.LocationId, today, ct);
        var byType = await GroupAsync(items, item => item.TaskTypeId, today, ct);
        var byPriority = await GroupAsync(items, item => item.Priority, today, ct);

        var people = await directory.GetBriefsAsync(byEmployee.Select(group => group.Key), ct);
        var locations = await context.Locations.AsNoTracking().ToDictionaryAsync(location => location.Id, ct);
        var types = await context.TaskTypes.AsNoTracking().ToDictionaryAsync(type => type.Id, ct);

        return new ReportDto
        {
            From = query.From!.Value,
            To = query.To!.Value,
            Basis = query.Basis,
            Totals = totals is null ? new StatusCounts() : Copy(totals, new StatusCounts()),
            ByEmployee = byEmployee
                .Select(group => Copy(group, new ReportGroupDto
                {
                    // An empty key is the "unassigned" bucket; the client supplies its label.
                    Key = group.Key ?? string.Empty,
                    Name = group.Key is not null && people.TryGetValue(group.Key, out var person) ? person.FullName : string.Empty
                }))
                .OrderByDescending(group => group.Total)
                .ToList(),
            ByLocation = byLocation
                .Select(group => Copy(group, new ReportGroupDto
                {
                    Key = group.Key.ToString(),
                    Name = locations.TryGetValue(group.Key, out var location) ? location.Name : group.Key.ToString(),
                    NameAr = locations.GetValueOrDefault(group.Key)?.NameAr
                }))
                .OrderByDescending(group => group.Total)
                .ToList(),
            ByType = byType
                .Select(group => Copy(group, new ReportGroupDto
                {
                    Key = group.Key.ToString(),
                    Name = types.TryGetValue(group.Key, out var type) ? type.Name : group.Key.ToString(),
                    NameAr = types.GetValueOrDefault(group.Key)?.NameAr
                }))
                .OrderByDescending(group => group.Total)
                .ToList(),
            ByPriority = byPriority
                .OrderByDescending(group => group.Key)
                .Select(group => Copy(group, new ReportGroupDto { Key = group.Key.ToString(), Name = group.Key.ToString() }))
                .ToList()
        };
    }

    public Task<PagedResult<WorkItemDto>> GetItemsAsync(WorkItemQuery query, CancellationToken ct = default)
    {
        Normalise(query);
        query.Sort ??= "date";
        return workItems.ListAsync(query, ct);
    }

    public async Task<Result<ExportFile>> ExportAsync(WorkItemQuery query, string format, string language, CancellationToken ct = default)
    {
        Normalise(query);

        var isPdf = string.Equals(format, "pdf", StringComparison.OrdinalIgnoreCase);
        if (!isPdf && !string.Equals(format, "xlsx", StringComparison.OrdinalIgnoreCase))
        {
            return Error.Validation("Export_Format_Invalid", "The export format must be xlsx or pdf.");
        }

        var items = await queries.FilterAsync(queries.Visible(query.Kind), query, ct);
        var sorted = WorkItemQueries.Sort(items, query.Sort ?? "date").Take(MaxExportRows);
        var rows = await queries.ToDtosAsync<WorkItemDto>(sorted, ct);
        var report = await GetReportAsync(query, ct);
        var labels = new ExportLabels(string.Equals(language, "ar", StringComparison.OrdinalIgnoreCase));

        audit.Add("Report.Exported", "Report", null, $"{format.ToLowerInvariant()} {report.From:yyyy-MM-dd}..{report.To:yyyy-MM-dd} ({query.Basis}), {rows.Count} rows");
        await context.SaveChangesAsync(ct);

        var name = $"it-tasks-{report.From:yyyyMMdd}-{report.To:yyyyMMdd}";

        return isPdf
            ? new ExportFile(BuildPdf(rows, report, labels), "application/pdf", $"{name}.pdf")
            : new ExportFile(BuildExcel(rows, report, labels), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"{name}.xlsx");
    }

    /// <summary>A report always covers a period; without one it covers today.</summary>
    private void Normalise(WorkItemQuery query)
    {
        var today = clock.Today;
        query.From ??= query.To ?? today;
        query.To ??= query.From;

        if (query.From > query.To)
        {
            (query.From, query.To) = (query.To, query.From);
        }
    }

    private static Task<List<GroupRow<TKey>>> GroupAsync<TKey>(
        IQueryable<WorkItem> items,
        Expression<Func<WorkItem, TKey>> key,
        DateOnly today,
        CancellationToken ct) =>
        items
            .GroupBy(key)
            .Select(group => new GroupRow<TKey>
            {
                Key = group.Key,
                Total = group.Count(),
                Completed = group.Count(item => item.Status == WorkStatus.Completed),
                InProgress = group.Count(item => item.Status == WorkStatus.InProgress),
                Pending = group.Count(item => item.Status == WorkStatus.Pending),
                Overdue = group.Count(item => item.Status != WorkStatus.Completed && item.DueDate < today),
                Urgent = group.Count(item => item.Priority == WorkPriority.Urgent)
            })
            .ToListAsync(ct);

    private static TTarget Copy<TTarget>(StatusCounts source, TTarget target)
        where TTarget : StatusCounts
    {
        target.Total = source.Total;
        target.Completed = source.Completed;
        target.InProgress = source.InProgress;
        target.Pending = source.Pending;
        target.Overdue = source.Overdue;
        target.Urgent = source.Urgent;
        return target;
    }

    private string[] ToCells(WorkItemDto row, ExportLabels labels) =>
    [
        row.Reference,
        labels.Kind(row.Kind),
        row.Name,
        labels.Pick(row.TypeName, row.TypeNameAr),
        row.AreaName is null
            ? labels.Pick(row.LocationName, row.LocationNameAr)
            : $"{labels.Pick(row.LocationName, row.LocationNameAr)} / {labels.Pick(row.AreaName, row.AreaNameAr)}",
        row.AssignedToName ?? labels.Unassigned,
        row.SourceName is null
            ? string.Empty
            : row.SourceDetail is null ? labels.Pick(row.SourceName, row.SourceNameAr) : $"{labels.Pick(row.SourceName, row.SourceNameAr)} ({row.SourceDetail})",
        labels.Priority(row.Priority),
        row.IsOverdue ? $"{labels.Status(row.Status)} ({labels.Overdue})" : labels.Status(row.Status),
        row.Date.ToString("yyyy-MM-dd"),
        row.DueDate?.ToString("yyyy-MM-dd") ?? string.Empty,
        clock.ToLocal(row.CreatedUtc).ToString("yyyy-MM-dd HH:mm"),
        row.CompletedAtUtc is { } completed ? clock.ToLocal(completed).ToString("yyyy-MM-dd HH:mm") : string.Empty
    ];

    private byte[] BuildExcel(List<WorkItemDto> rows, ReportDto report, ExportLabels labels)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add(labels.Items);
        sheet.RightToLeft = labels.IsArabic;

        sheet.Cell(1, 1).Value = labels.Title;
        sheet.Cell(1, 1).Style.Font.SetBold().Font.SetFontSize(14);
        sheet.Cell(2, 1).Value = labels.Period(report);

        const int headerRow = 4;
        for (var column = 0; column < labels.Columns.Length; column++)
        {
            sheet.Cell(headerRow, column + 1).Value = labels.Columns[column];
        }

        var header = sheet.Range(headerRow, 1, headerRow, labels.Columns.Length);
        header.Style.Font.SetBold().Font.SetFontColor(XLColor.White).Fill.SetBackgroundColor(XLColor.FromHtml("#1D4ED8"));

        for (var index = 0; index < rows.Count; index++)
        {
            var cells = ToCells(rows[index], labels);
            for (var column = 0; column < cells.Length; column++)
            {
                // Always text: a value typed by a user must never be evaluated as a formula.
                sheet.Cell(headerRow + 1 + index, column + 1).SetValue(cells[column]);
            }
        }

        sheet.SheetView.FreezeRows(headerRow);
        sheet.Columns().AdjustToContents(headerRow, headerRow + Math.Min(rows.Count, 200));

        var summary = workbook.Worksheets.Add(labels.Summary);
        summary.RightToLeft = labels.IsArabic;
        var line = 1;

        void Section(string title, IEnumerable<(string Name, StatusCounts Counts)> groups)
        {
            summary.Cell(line, 1).Value = title;
            summary.Cell(line, 1).Style.Font.SetBold();
            string[] headers = [labels.Total, labels.Status(WorkStatus.Completed), labels.Status(WorkStatus.InProgress), labels.Status(WorkStatus.Pending), labels.Overdue];
            for (var column = 0; column < headers.Length; column++)
            {
                summary.Cell(line, column + 2).Value = headers[column];
                summary.Cell(line, column + 2).Style.Font.SetBold();
            }

            line++;
            foreach (var (name, counts) in groups)
            {
                summary.Cell(line, 1).SetValue(name);
                summary.Cell(line, 2).Value = counts.Total;
                summary.Cell(line, 3).Value = counts.Completed;
                summary.Cell(line, 4).Value = counts.InProgress;
                summary.Cell(line, 5).Value = counts.Pending;
                summary.Cell(line, 6).Value = counts.Overdue;
                line++;
            }

            line++;
        }

        Section(labels.Title, [(labels.Total, report.Totals)]);
        Section(labels.Columns[5], report.ByEmployee.Select(group => (group.Key.Length == 0 ? labels.Unassigned : group.Name, (StatusCounts)group)));
        Section(labels.Columns[4], report.ByLocation.Select(group => (labels.Pick(group.Name, group.NameAr), (StatusCounts)group)));
        Section(labels.Columns[3], report.ByType.Select(group => (labels.Pick(group.Name, group.NameAr), (StatusCounts)group)));
        summary.Columns().AdjustToContents();

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private byte[] BuildPdf(List<WorkItemDto> rows, ReportDto report, ExportLabels labels)
    {
        QuestPDF.Settings.License = LicenseType.Community;

        // Relative widths, in the same order as ExportLabels.Columns.
        float[] widths = [1.5f, 1.1f, 3.2f, 1.7f, 2f, 2f, 2.2f, 1.2f, 1.6f, 1.4f, 1.4f, 1.9f, 1.9f];

        return Document.Create(document => document.Page(page =>
        {
            page.Size(PageSizes.A4.Landscape());
            page.Margin(18);
            // The fallback families cover Arabic on Windows, macOS and Linux respectively.
            page.DefaultTextStyle(style => style.FontSize(7.5f).FontFamily("Arial", "Tahoma", "Geeza Pro", "Noto Sans Arabic", "DejaVu Sans"));

            if (labels.IsArabic)
            {
                page.ContentFromRightToLeft();
            }

            page.Header().PaddingBottom(8).Column(column =>
            {
                column.Item().Text(labels.Title).FontSize(14).Bold().FontColor("#1D4ED8");
                column.Item().Text(labels.Period(report));
                column.Item().Text(
                    $"{labels.Total}: {report.Totals.Total}   {labels.Status(WorkStatus.Completed)}: {report.Totals.Completed}   " +
                    $"{labels.Status(WorkStatus.InProgress)}: {report.Totals.InProgress}   {labels.Status(WorkStatus.Pending)}: {report.Totals.Pending}   " +
                    $"{labels.Overdue}: {report.Totals.Overdue}");
            });

            page.Content().Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    foreach (var width in widths)
                    {
                        columns.RelativeColumn(width);
                    }
                });

                table.Header(header =>
                {
                    foreach (var title in labels.Columns)
                    {
                        header.Cell().Background("#1D4ED8").Padding(3).Text(title).FontColor(Colors.White).Bold();
                    }
                });

                for (var index = 0; index < rows.Count; index++)
                {
                    var background = index % 2 == 0 ? "#FFFFFF" : "#F3F4F6";
                    foreach (var cell in ToCells(rows[index], labels))
                    {
                        table.Cell().Background(background).BorderBottom(0.5f).BorderColor("#E5E7EB").Padding(3).Text(cell);
                    }
                }
            });

            page.Footer().AlignCenter().Text(text =>
            {
                text.CurrentPageNumber();
                text.Span(" / ");
                text.TotalPages();
            });
        })).GeneratePdf();
    }

    private sealed class GroupRow<TKey> : StatusCounts
    {
        public TKey Key { get; set; } = default!;
    }

    private sealed class ExportLabels(bool isArabic)
    {
        public bool IsArabic => isArabic;

        public string Title => isArabic ? "تقرير مهام وتذاكر قسم تقنية المعلومات" : "IT Task System Report";
        public string Items => isArabic ? "البنود" : "Items";
        public string Summary => isArabic ? "الملخص" : "Summary";
        public string Total => isArabic ? "الإجمالي" : "Total";
        public string Overdue => isArabic ? "متأخرة" : "Overdue";
        public string Unassigned => isArabic ? "غير مسندة" : "Unassigned";

        public string[] Columns => isArabic
            ? ["المرجع", "النوع", "الاسم", "نوع العمل", "الموقع", "المسند إليه", "مصدر التكليف", "الأولوية", "الحالة", "التاريخ", "الاستحقاق", "الإنشاء", "الإكمال"]
            : ["Reference", "Kind", "Name", "Type", "Location", "Assigned to", "Assigned by", "Priority", "Status", "Date", "Due", "Created", "Completed"];

        public string Pick(string name, string? nameAr) => isArabic && !string.IsNullOrWhiteSpace(nameAr) ? nameAr : name;

        public string Kind(WorkItemKind kind) => kind == WorkItemKind.Ticket
            ? (isArabic ? "تذكرة" : "Ticket")
            : (isArabic ? "مهمة" : "Task");

        public string Status(WorkStatus status) => status switch
        {
            WorkStatus.Completed => isArabic ? "مكتملة" : "Completed",
            WorkStatus.InProgress => isArabic ? "قيد التنفيذ" : "In Progress",
            _ => isArabic ? "معلقة" : "Pending"
        };

        public string Priority(WorkPriority priority) => priority switch
        {
            WorkPriority.Urgent => isArabic ? "عاجلة" : "Urgent",
            WorkPriority.High => isArabic ? "مرتفعة" : "High",
            _ => isArabic ? "عادية" : "Normal"
        };

        public string Period(ReportDto report)
        {
            var basis = report.Basis switch
            {
                DateBasis.Created => isArabic ? "تاريخ الإنشاء" : "created",
                DateBasis.Due => isArabic ? "تاريخ الاستحقاق" : "due",
                DateBasis.Completed => isArabic ? "تاريخ الإكمال" : "completed",
                DateBasis.Worked => isArabic ? "تم العمل عليها" : "worked on",
                _ => isArabic ? "تاريخ التنفيذ" : "scheduled"
            };

            return isArabic
                ? $"الفترة: {report.From:yyyy-MM-dd} إلى {report.To:yyyy-MM-dd} ({basis})"
                : $"Period: {report.From:yyyy-MM-dd} to {report.To:yyyy-MM-dd} ({basis})";
        }
    }
}
