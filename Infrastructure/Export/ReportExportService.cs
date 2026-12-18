using System.Text;
using Aligno.Application.Common;
using Aligno.Application.Interfaces;
using Aligno.Domain.Enums;
using Aligno.Domain.Exceptions;
using Aligno.Infrastructure.Persistence;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;

namespace Aligno.Infrastructure.Export;

public class ReportExportService : IReportExportService
{
    private readonly AlignoDbContext _db;

    public ReportExportService(AlignoDbContext db)
    {
        _db = db;
    }

    public async Task<ExportedFile> ExportProjectReportAsync(Guid projectId, string format, CancellationToken ct = default)
    {
        var project = await _db.Projects.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == projectId, ct)
            ?? throw new NotFoundException("Không tìm thấy dự án.");

        var tasks = await _db.Tasks.AsNoTracking()
            .Where(t => t.ProjectId == projectId)
            .Include(t => t.Assignee)
            .Include(t => t.Sprint)
            .Include(t => t.Column)
            .OrderBy(t => t.TaskCode)
            .ToListAsync(ct);

        var sprints = await _db.Sprints.AsNoTracking()
            .Where(s => s.ProjectId == projectId)
            .OrderBy(s => s.StartDate)
            .ToListAsync(ct);

        var timeLogs = await _db.TimeLogs.AsNoTracking()
            .Where(tl => tl.Task.ProjectId == projectId)
            .Include(tl => tl.User)
            .Include(tl => tl.Task)
            .Include(tl => tl.Sprint)
            .OrderByDescending(tl => tl.WorkDate)
            .ToListAsync(ct);

        var safeKey = project.ProjectKey.ToUpperInvariant();
        var stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmm");

        if (string.Equals(format, "csv", StringComparison.OrdinalIgnoreCase))
        {
            var sb = new StringBuilder();
            sb.AppendLine("TaskCode,Title,Type,Priority,Status,Sprint,Assignee,StoryPoints,EstimateHours,LoggedHours,ReopenCount,DueDate,CompletedAt");
            foreach (var t in tasks)
            {
                sb.AppendLine(string.Join(",",
                    Csv(t.TaskCode),
                    Csv(t.Title),
                    Csv(t.TaskType.ToString()),
                    Csv(t.Priority.ToString()),
                    Csv(t.Status.ToString()),
                    Csv(t.Sprint?.Name ?? "Backlog"),
                    Csv(t.Assignee?.FullName ?? "Unassigned"),
                    t.StoryPoints?.ToString("0.##") ?? "0",
                    t.EstimateHours?.ToString("0.##") ?? "0",
                    Math.Round(t.TotalLoggedMinutes / 60.0, 2).ToString("0.##"),
                    t.ReopenCount,
                    Csv(t.DueDate?.ToString("yyyy-MM-dd HH:mm") ?? ""),
                    Csv(t.CompletedAt?.ToString("yyyy-MM-dd HH:mm") ?? "")));
            }

            var utf8Bom = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
            return new ExportedFile(utf8Bom, "text/csv; charset=utf-8", $"Aligno_{safeKey}_Report_{stamp}.csv");
        }

        if (!string.Equals(format, "xlsx", StringComparison.OrdinalIgnoreCase))
        {
            throw new ValidationAppException("Định dạng xuất báo cáo chỉ hỗ trợ 'xlsx' hoặc 'csv'.", ErrorCodes.ValidationFailed);
        }

        using var wb = new XLWorkbook();

        // Sheet 1: Overview
        var wsOverview = wb.Worksheets.Add("Overview");
        wsOverview.Cell(1, 1).Value = "Aligno Project Report";
        wsOverview.Cell(1, 1).Style.Font.Bold = true;
        wsOverview.Cell(1, 1).Style.Font.FontSize = 14;
        wsOverview.Cell(2, 1).Value = "Project";
        wsOverview.Cell(2, 2).Value = $"{project.Name} ({project.ProjectKey})";
        wsOverview.Cell(3, 1).Value = "Status";
        wsOverview.Cell(3, 2).Value = project.Status.ToString();
        wsOverview.Cell(4, 1).Value = "Exported (UTC)";
        wsOverview.Cell(4, 2).Value = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss");
        wsOverview.Cell(6, 1).Value = "Total Tasks";
        wsOverview.Cell(6, 2).Value = tasks.Count;
        wsOverview.Cell(7, 1).Value = "Done Tasks";
        wsOverview.Cell(7, 2).Value = tasks.Count(t => t.Status == WorkTaskStatus.Done);
        wsOverview.Cell(8, 1).Value = "In Review Tasks";
        wsOverview.Cell(8, 2).Value = tasks.Count(t => t.Status == WorkTaskStatus.InReview);
        wsOverview.Cell(9, 1).Value = "Total Logged Hours";
        wsOverview.Cell(9, 2).Value = Math.Round(tasks.Sum(t => t.TotalLoggedMinutes) / 60.0, 2);
        wsOverview.Cell(10, 1).Value = "Total Reopens (Rejects)";
        wsOverview.Cell(10, 2).Value = tasks.Sum(t => t.ReopenCount);
        wsOverview.Columns().AdjustToContents();

        // Sheet 2: Tasks
        var wsTasks = wb.Worksheets.Add("Tasks");
        var taskHeaders = new[] { "TaskCode", "Title", "Type", "Priority", "Status", "Sprint", "Assignee", "StoryPoints", "EstimateHours", "LoggedHours", "ReopenCount", "DueDate", "CompletedAt" };
        for (int i = 0; i < taskHeaders.Length; i++)
        {
            wsTasks.Cell(1, i + 1).Value = taskHeaders[i];
            wsTasks.Cell(1, i + 1).Style.Font.Bold = true;
            wsTasks.Cell(1, i + 1).Style.Fill.BackgroundColor = XLColor.LightGray;
        }

        int row = 2;
        foreach (var t in tasks)
        {
            wsTasks.Cell(row, 1).Value = t.TaskCode;
            wsTasks.Cell(row, 2).Value = t.Title;
            wsTasks.Cell(row, 3).Value = t.TaskType.ToString();
            wsTasks.Cell(row, 4).Value = t.Priority.ToString();
            wsTasks.Cell(row, 5).Value = t.Status.ToString();
            wsTasks.Cell(row, 6).Value = t.Sprint?.Name ?? "Backlog";
            wsTasks.Cell(row, 7).Value = t.Assignee?.FullName ?? "Unassigned";
            wsTasks.Cell(row, 8).Value = (double)(t.StoryPoints ?? 0m);
            wsTasks.Cell(row, 9).Value = (double)(t.EstimateHours ?? 0m);
            wsTasks.Cell(row, 10).Value = Math.Round(t.TotalLoggedMinutes / 60.0, 2);
            wsTasks.Cell(row, 11).Value = t.ReopenCount;
            wsTasks.Cell(row, 12).Value = t.DueDate?.ToString("yyyy-MM-dd HH:mm") ?? "";
            wsTasks.Cell(row, 13).Value = t.CompletedAt?.ToString("yyyy-MM-dd HH:mm") ?? "";
            row++;
        }
        wsTasks.Columns().AdjustToContents();

        // Sheet 3: Timesheet
        var wsTime = wb.Worksheets.Add("Timesheet");
        var timeHeaders = new[] { "WorkDate", "Member", "TaskCode", "TaskTitle", "Sprint", "DurationMinutes", "Hours", "Source", "Description", "IsLocked" };
        for (int i = 0; i < timeHeaders.Length; i++)
        {
            wsTime.Cell(1, i + 1).Value = timeHeaders[i];
            wsTime.Cell(1, i + 1).Style.Font.Bold = true;
            wsTime.Cell(1, i + 1).Style.Fill.BackgroundColor = XLColor.LightGray;
        }

        row = 2;
        foreach (var tl in timeLogs)
        {
            wsTime.Cell(row, 1).Value = tl.WorkDate.ToString("yyyy-MM-dd");
            wsTime.Cell(row, 2).Value = tl.User.FullName;
            wsTime.Cell(row, 3).Value = tl.Task.TaskCode;
            wsTime.Cell(row, 4).Value = tl.Task.Title;
            wsTime.Cell(row, 5).Value = tl.Sprint?.Name ?? "-";
            wsTime.Cell(row, 6).Value = tl.DurationMinutes;
            wsTime.Cell(row, 7).Value = Math.Round(tl.DurationMinutes / 60.0, 2);
            wsTime.Cell(row, 8).Value = tl.Source.ToString();
            wsTime.Cell(row, 9).Value = tl.Description ?? "";
            wsTime.Cell(row, 10).Value = tl.IsLocked ? "Locked" : "Editable";
            row++;
        }
        wsTime.Columns().AdjustToContents();

        // Sheet 4: Velocity
        var wsVel = wb.Worksheets.Add("Velocity");
        var velHeaders = new[] { "Sprint", "Status", "StartDate", "EndDate", "CommittedPoints", "CompletedPoints" };
        for (int i = 0; i < velHeaders.Length; i++)
        {
            wsVel.Cell(1, i + 1).Value = velHeaders[i];
            wsVel.Cell(1, i + 1).Style.Font.Bold = true;
            wsVel.Cell(1, i + 1).Style.Fill.BackgroundColor = XLColor.LightGray;
        }

        row = 2;
        foreach (var s in sprints)
        {
            wsVel.Cell(row, 1).Value = s.Name;
            wsVel.Cell(row, 2).Value = s.Status.ToString();
            wsVel.Cell(row, 3).Value = s.StartDate.ToString("yyyy-MM-dd");
            wsVel.Cell(row, 4).Value = s.EndDate.ToString("yyyy-MM-dd");
            wsVel.Cell(row, 5).Value = (double)s.CommittedPoints;
            wsVel.Cell(row, 6).Value = (double)s.CompletedPoints;
            row++;
        }
        wsVel.Columns().AdjustToContents();

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return new ExportedFile(
            ms.ToArray(),
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"Aligno_{safeKey}_Report_{stamp}.xlsx");
    }

    private static string Csv(string value)
    {
        if (value.Contains('"') || value.Contains(',') || value.Contains('\n') || value.Contains('\r'))
        {
            return $"\"{value.Replace("\"", "\"\"")}\"";
        }
        return value;
    }
}
