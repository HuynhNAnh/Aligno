using Aligno.Domain.Entities;
using Aligno.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Aligno.Infrastructure.Persistence;

public static class DbSeeder
{
    public static async Task SeedAsync(AlignoDbContext db, ILogger logger, CancellationToken ct = default)
    {
        if (await db.Users.IgnoreQueryFilters().AnyAsync(ct))
        {
            return;
        }

        logger.LogInformation("Seeding initial demo data for AlignoDb...");
        var now = DateTime.UtcNow;
        var today = DateOnly.FromDateTime(now);
        var passwordHash = BCrypt.Net.BCrypt.HashPassword("Aligno@123");

        // 1. Users (5 demo roles)
        var adminUser = new User
        {
            Id = Guid.Parse("11111111-1111-1111-1111-111111111101"),
            Email = "admin@aligno.vn",
            PasswordHash = passwordHash,
            FullName = "Nguyễn Quản Trị",
            JobTitle = "System Administrator",
            SystemRole = SystemRole.SystemAdmin,
            Status = UserStatus.Active,
            EmailVerifiedAt = now.AddDays(-30),
            CreatedAt = now.AddDays(-30),
            UpdatedAt = now.AddDays(-30)
        };

        var ownerUser = new User
        {
            Id = Guid.Parse("11111111-1111-1111-1111-111111111102"),
            Email = "owner@aligno.vn",
            PasswordHash = passwordHash,
            FullName = "Trần Minh Chủ",
            JobTitle = "CTO / Workspace Owner",
            SystemRole = SystemRole.User,
            Status = UserStatus.Active,
            EmailVerifiedAt = now.AddDays(-25),
            CreatedAt = now.AddDays(-25),
            UpdatedAt = now.AddDays(-25)
        };

        var pmUser = new User
        {
            Id = Guid.Parse("11111111-1111-1111-1111-111111111103"),
            Email = "pm@aligno.vn",
            PasswordHash = passwordHash,
            FullName = "Lê Hoàng Quản Lý",
            JobTitle = "Project Manager",
            SystemRole = SystemRole.User,
            Status = UserStatus.Active,
            EmailVerifiedAt = now.AddDays(-24),
            CreatedAt = now.AddDays(-24),
            UpdatedAt = now.AddDays(-24)
        };

        var memberUser = new User
        {
            Id = Guid.Parse("11111111-1111-1111-1111-111111111104"),
            Email = "member@aligno.vn",
            PasswordHash = passwordHash,
            FullName = "Phạm Gia Bảo",
            JobTitle = "Backend Developer",
            SystemRole = SystemRole.User,
            Status = UserStatus.Active,
            EmailVerifiedAt = now.AddDays(-22),
            CreatedAt = now.AddDays(-22),
            UpdatedAt = now.AddDays(-22)
        };

        var viewerUser = new User
        {
            Id = Guid.Parse("11111111-1111-1111-1111-111111111105"),
            Email = "viewer@aligno.vn",
            PasswordHash = passwordHash,
            FullName = "Đặng Thu Hà",
            JobTitle = "Product Stakeholder",
            SystemRole = SystemRole.User,
            Status = UserStatus.Active,
            EmailVerifiedAt = now.AddDays(-20),
            CreatedAt = now.AddDays(-20),
            UpdatedAt = now.AddDays(-20)
        };

        var users = new[] { adminUser, ownerUser, pmUser, memberUser, viewerUser };
        db.Users.AddRange(users);

        // Default notification preferences for all seeded users
        var allEventTypes = Enum.GetValues<NotificationEventType>();
        foreach (var u in users)
        {
            foreach (var et in allEventTypes)
            {
                db.NotificationPreferences.Add(new NotificationPreference
                {
                    UserId = u.Id,
                    EventType = et,
                    EnableInApp = true,
                    EnableEmail = true
                });
            }
        }

        // 2. Workspace
        var workspace = new Workspace
        {
            Id = Guid.Parse("22222222-2222-2222-2222-222222222201"),
            Name = "Aligno Tech",
            Slug = "aligno-tech",
            Description = "Không gian làm việc chính phát triển nền tảng quản lý dự án Aligno.",
            OwnerId = ownerUser.Id,
            CreatedAt = now.AddDays(-25),
            UpdatedAt = now.AddDays(-25)
        };
        db.Workspaces.Add(workspace);

        db.WorkspaceMembers.AddRange(
            new WorkspaceMember { WorkspaceId = workspace.Id, UserId = ownerUser.Id, Role = WorkspaceRole.Owner, IsActive = true, JoinedAt = now.AddDays(-25) },
            new WorkspaceMember { WorkspaceId = workspace.Id, UserId = pmUser.Id, Role = WorkspaceRole.Admin, IsActive = true, JoinedAt = now.AddDays(-24) },
            new WorkspaceMember { WorkspaceId = workspace.Id, UserId = memberUser.Id, Role = WorkspaceRole.Member, IsActive = true, JoinedAt = now.AddDays(-22) },
            new WorkspaceMember { WorkspaceId = workspace.Id, UserId = viewerUser.Id, Role = WorkspaceRole.Member, IsActive = true, JoinedAt = now.AddDays(-20) }
        );

        // 3. Project
        var project = new Project
        {
            Id = Guid.Parse("33333333-3333-3333-3333-333333333301"),
            WorkspaceId = workspace.Id,
            Name = "Aligno Core Platform",
            ProjectKey = "ALG",
            Description = "Xây dựng hệ thống Scrumban, Mandatory PM Review, Time Tracking và SignalR Realtime.",
            Visibility = ProjectVisibility.Workspace,
            Status = ProjectStatus.Active,
            DefaultSprintDays = 14,
            TaskSequence = 10,
            StartDate = today.AddDays(-21),
            EndDate = today.AddDays(45),
            CreatedById = ownerUser.Id,
            CreatedAt = now.AddDays(-21),
            UpdatedAt = now.AddDays(-21)
        };
        db.Projects.Add(project);

        db.ProjectMembers.AddRange(
            new ProjectMember { ProjectId = project.Id, UserId = ownerUser.Id, Role = ProjectRole.ProjectManager, JoinedAt = now.AddDays(-21) },
            new ProjectMember { ProjectId = project.Id, UserId = pmUser.Id, Role = ProjectRole.ProjectManager, JoinedAt = now.AddDays(-21) },
            new ProjectMember { ProjectId = project.Id, UserId = memberUser.Id, Role = ProjectRole.TeamMember, JoinedAt = now.AddDays(-20) },
            new ProjectMember { ProjectId = project.Id, UserId = viewerUser.Id, Role = ProjectRole.Viewer, JoinedAt = now.AddDays(-19) }
        );

        // 4. Default 4 Kanban Columns
        var colTodo = new BoardColumn { Id = Guid.Parse("44444444-4444-4444-4444-444444444401"), ProjectId = project.Id, Name = "To Do", ColumnCategory = ColumnCategory.ToDo, IsSystemColumn = false, ColorHex = "#64748B", SortOrder = 1, CreatedAt = now.AddDays(-21) };
        var colInProgress = new BoardColumn { Id = Guid.Parse("44444444-4444-4444-4444-444444444402"), ProjectId = project.Id, Name = "In Progress", ColumnCategory = ColumnCategory.InProgress, IsSystemColumn = false, WipLimit = 5, ColorHex = "#3B82F6", SortOrder = 2, CreatedAt = now.AddDays(-21) };
        var colInReview = new BoardColumn { Id = Guid.Parse("44444444-4444-4444-4444-444444444403"), ProjectId = project.Id, Name = "In Review", ColumnCategory = ColumnCategory.InReview, IsSystemColumn = true, ColorHex = "#F59E0B", SortOrder = 3, CreatedAt = now.AddDays(-21) };
        var colDone = new BoardColumn { Id = Guid.Parse("44444444-4444-4444-4444-444444444404"), ProjectId = project.Id, Name = "Done", ColumnCategory = ColumnCategory.Done, IsSystemColumn = true, ColorHex = "#10B981", SortOrder = 4, CreatedAt = now.AddDays(-21) };
        db.BoardColumns.AddRange(colTodo, colInProgress, colInReview, colDone);

        // 5. Labels
        var lblBackend = new Label { Id = Guid.Parse("55555555-5555-5555-5555-555555555501"), ProjectId = project.Id, Name = "Backend", ColorHex = "#2563EB" };
        var lblFrontend = new Label { Id = Guid.Parse("55555555-5555-5555-5555-555555555502"), ProjectId = project.Id, Name = "Frontend", ColorHex = "#7C3AED" };
        var lblSecurity = new Label { Id = Guid.Parse("55555555-5555-5555-5555-555555555503"), ProjectId = project.Id, Name = "Security", ColorHex = "#DC2626" };
        var lblRealtime = new Label { Id = Guid.Parse("55555555-5555-5555-5555-555555555504"), ProjectId = project.Id, Name = "Realtime", ColorHex = "#0891B2" };
        var lblBug = new Label { Id = Guid.Parse("55555555-5555-5555-5555-555555555505"), ProjectId = project.Id, Name = "Bug", ColorHex = "#EA580C" };
        db.Labels.AddRange(lblBackend, lblFrontend, lblSecurity, lblRealtime, lblBug);

        // 6. Sprints (1 Completed, 1 Active, 1 Planned)
        var sprint1 = new Sprint
        {
            Id = Guid.Parse("66666666-6666-6666-6666-666666666601"),
            ProjectId = project.Id,
            Name = "Sprint 1 - Nền tảng & Xác thực",
            Goal = "Hoàn thiện CSDL 26 bảng, JWT Auth + Refresh Token và phân quyền 3 tầng.",
            Status = SprintStatus.Completed,
            StartDate = today.AddDays(-20),
            EndDate = today.AddDays(-7),
            StartedAt = now.AddDays(-20),
            CompletedAt = now.AddDays(-7),
            CommittedPoints = 13m,
            CompletedPoints = 13m,
            CreatedById = pmUser.Id,
            CreatedAt = now.AddDays(-21),
            UpdatedAt = now.AddDays(-7)
        };

        var sprint2 = new Sprint
        {
            Id = Guid.Parse("66666666-6666-6666-6666-666666666602"),
            ProjectId = project.Id,
            Name = "Sprint 2 - Kanban, Review Gate & Realtime",
            Goal = "Triển khai kéo thả Kanban chống xung đột, cổng kiểm duyệt bắt buộc PM và Work Timer.",
            Status = SprintStatus.Active,
            StartDate = today.AddDays(-6),
            EndDate = today.AddDays(7),
            StartedAt = now.AddDays(-6),
            CommittedPoints = 21m,
            CompletedPoints = 5m,
            CreatedById = pmUser.Id,
            CreatedAt = now.AddDays(-8),
            UpdatedAt = now.AddDays(-6)
        };

        var sprint3 = new Sprint
        {
            Id = Guid.Parse("66666666-6666-6666-6666-666666666603"),
            ProjectId = project.Id,
            Name = "Sprint 3 - Báo cáo Agile & Export",
            Goal = "Hoàn thiện Burn-down, Velocity, Workload và xuất báo cáo Excel/CSV.",
            Status = SprintStatus.Planned,
            StartDate = today.AddDays(8),
            EndDate = today.AddDays(21),
            CommittedPoints = 0m,
            CompletedPoints = 0m,
            CreatedById = pmUser.Id,
            CreatedAt = now.AddDays(-3),
            UpdatedAt = now.AddDays(-3)
        };
        db.Sprints.AddRange(sprint1, sprint2, sprint3);

        // Sprint 2 Daily Snapshots for Burn-down Chart
        db.SprintDailySnapshots.AddRange(
            new SprintDailySnapshot { SprintId = sprint2.Id, SnapshotDate = today.AddDays(-6), RemainingPoints = 21m, CompletedPoints = 0m, RemainingTasks = 5, CompletedTasks = 0, RemainingEstimateHours = 30m },
            new SprintDailySnapshot { SprintId = sprint2.Id, SnapshotDate = today.AddDays(-5), RemainingPoints = 21m, CompletedPoints = 0m, RemainingTasks = 5, CompletedTasks = 0, RemainingEstimateHours = 28m },
            new SprintDailySnapshot { SprintId = sprint2.Id, SnapshotDate = today.AddDays(-4), RemainingPoints = 16m, CompletedPoints = 5m, RemainingTasks = 4, CompletedTasks = 1, RemainingEstimateHours = 22m },
            new SprintDailySnapshot { SprintId = sprint2.Id, SnapshotDate = today.AddDays(-3), RemainingPoints = 16m, CompletedPoints = 5m, RemainingTasks = 4, CompletedTasks = 1, RemainingEstimateHours = 20m },
            new SprintDailySnapshot { SprintId = sprint2.Id, SnapshotDate = today.AddDays(-2), RemainingPoints = 16m, CompletedPoints = 5m, RemainingTasks = 4, CompletedTasks = 1, RemainingEstimateHours = 18m },
            new SprintDailySnapshot { SprintId = sprint2.Id, SnapshotDate = today.AddDays(-1), RemainingPoints = 16m, CompletedPoints = 5m, RemainingTasks = 4, CompletedTasks = 1, RemainingEstimateHours = 16m },
            new SprintDailySnapshot { SprintId = sprint2.Id, SnapshotDate = today, RemainingPoints = 16m, CompletedPoints = 5m, RemainingTasks = 4, CompletedTasks = 1, RemainingEstimateHours = 15m }
        );

        // 7. Tasks (10 realistic items)
        var t1 = new WorkTask
        {
            Id = Guid.Parse("77777777-7777-7777-7777-777777777701"),
            ProjectId = project.Id, SprintId = sprint1.Id, ColumnId = colDone.Id,
            TaskCode = "ALG-1", Title = "Thiết kế Schema 26 bảng và Migration EF Core 10",
            Description = "Cấu hình đầy đủ Fluent API, Check Constraints, Filtered Unique Index và Seed Data.",
            TaskType = TaskType.Story, Priority = TaskPriority.High, Status = WorkTaskStatus.Done,
            StoryPoints = 8m, EstimateHours = 12m, TotalLoggedMinutes = 660,
            BacklogRank = 1000m, BoardOrder = 1000m,
            AssigneeId = memberUser.Id, ReporterId = pmUser.Id,
            StartDate = now.AddDays(-20), DueDate = now.AddDays(-12),
            SubmittedForReviewAt = now.AddDays(-13), ReviewedById = pmUser.Id, ReviewedAt = now.AddDays(-12), CompletedAt = now.AddDays(-12),
            IsLocked = true, CreatedAt = now.AddDays(-21), UpdatedAt = now.AddDays(-7)
        };

        var t2 = new WorkTask
        {
            Id = Guid.Parse("77777777-7777-7777-7777-777777777702"),
            ProjectId = project.Id, SprintId = sprint1.Id, ColumnId = colDone.Id,
            TaskCode = "ALG-2", Title = "Triển khai JWT Auth + Refresh Token Rotation & RBAC 3 tầng",
            Description = "Hỗ trợ đăng ký, xác thực email, đăng nhập, cấp mới token và ActiveUserCheckMiddleware.",
            TaskType = TaskType.Story, Priority = TaskPriority.Urgent, Status = WorkTaskStatus.Done,
            StoryPoints = 5m, EstimateHours = 8m, TotalLoggedMinutes = 480,
            BacklogRank = 2000m, BoardOrder = 2000m,
            AssigneeId = memberUser.Id, ReporterId = pmUser.Id,
            StartDate = now.AddDays(-15), DueDate = now.AddDays(-8),
            SubmittedForReviewAt = now.AddDays(-9), ReviewedById = pmUser.Id, ReviewedAt = now.AddDays(-8), CompletedAt = now.AddDays(-8),
            IsLocked = true, CreatedAt = now.AddDays(-21), UpdatedAt = now.AddDays(-7)
        };

        // Sprint 2 (Active Sprint)
        var t3 = new WorkTask
        {
            Id = Guid.Parse("77777777-7777-7777-7777-777777777703"),
            ProjectId = project.Id, SprintId = sprint2.Id, ColumnId = colDone.Id,
            TaskCode = "ALG-3", Title = "API kéo thả Kanban Board với Fractional Indexing & RowVersion",
            Description = "Chống xung đột đồng thời Optimistic Concurrency trả 409 ERR_CONCURRENCY_CONFLICT.",
            TaskType = TaskType.Story, Priority = TaskPriority.High, Status = WorkTaskStatus.Done,
            StoryPoints = 5m, EstimateHours = 8m, TotalLoggedMinutes = 420,
            BacklogRank = 3000m, BoardOrder = 1000m,
            AssigneeId = memberUser.Id, ReporterId = pmUser.Id,
            StartDate = now.AddDays(-6), DueDate = now.AddDays(-2),
            SubmittedForReviewAt = now.AddDays(-4).AddHours(-2), ReviewedById = pmUser.Id, ReviewedAt = now.AddDays(-4), CompletedAt = now.AddDays(-4),
            CreatedAt = now.AddDays(-8), UpdatedAt = now.AddDays(-4)
        };

        var t4 = new WorkTask
        {
            Id = Guid.Parse("77777777-7777-7777-7777-777777777704"),
            ProjectId = project.Id, SprintId = sprint2.Id, ColumnId = colInReview.Id,
            TaskCode = "ALG-4", Title = "Cổng kiểm duyệt bắt buộc PM (Submit Review / Approve / Reject)",
            Description = "Chặn Team Member kéo thẳng Done (403 ERR_REVIEW_REQUIRED), bắt buộc lý do khi Reject.",
            TaskType = TaskType.Story, Priority = TaskPriority.Urgent, Status = WorkTaskStatus.InReview,
            StoryPoints = 5m, EstimateHours = 7m, TotalLoggedMinutes = 360,
            BacklogRank = 4000m, BoardOrder = 1000m,
            AssigneeId = memberUser.Id, ReporterId = pmUser.Id,
            StartDate = now.AddDays(-4), DueDate = now.AddDays(2),
            SubmittedForReviewAt = now.AddHours(-3),
            CreatedAt = now.AddDays(-8), UpdatedAt = now.AddHours(-3)
        };

        var t5 = new WorkTask
        {
            Id = Guid.Parse("77777777-7777-7777-7777-777777777705"),
            ProjectId = project.Id, SprintId = sprint2.Id, ColumnId = colInProgress.Id,
            TaskCode = "ALG-5", Title = "Triển khai ProjectBoardHub & NotificationHub SignalR",
            Description = "Đồng bộ kéo thả Kanban, trạng thái Presence, Typing indicator và Timer đa tab.",
            TaskType = TaskType.Task, Priority = TaskPriority.High, Status = WorkTaskStatus.InProgress,
            StoryPoints = 5m, EstimateHours = 8m, TotalLoggedMinutes = 240,
            BacklogRank = 5000m, BoardOrder = 1000m,
            AssigneeId = memberUser.Id, ReporterId = pmUser.Id,
            StartDate = now.AddDays(-2), DueDate = now.AddDays(4),
            CreatedAt = now.AddDays(-7), UpdatedAt = now.AddHours(-2)
        };

        var t6 = new WorkTask
        {
            Id = Guid.Parse("77777777-7777-7777-7777-777777777706"),
            ProjectId = project.Id, SprintId = sprint2.Id, ColumnId = colInProgress.Id,
            TaskCode = "ALG-6", Title = "Fix lỗi đồng bộ múi giờ Work Timer khi Pause/Resume",
            Description = "Đảm bảo AccumulatedSeconds và StartedAt luôn tính theo UTC.",
            TaskType = TaskType.Bug, Priority = TaskPriority.Medium, Status = WorkTaskStatus.InProgress,
            StoryPoints = 3m, EstimateHours = 4m, TotalLoggedMinutes = 90,
            BacklogRank = 6000m, BoardOrder = 2000m,
            AssigneeId = pmUser.Id, ReporterId = memberUser.Id,
            StartDate = now.AddDays(-1), DueDate = now.AddDays(1),
            CreatedAt = now.AddDays(-5), UpdatedAt = now.AddHours(-5)
        };

        var t7 = new WorkTask
        {
            Id = Guid.Parse("77777777-7777-7777-7777-777777777707"),
            ProjectId = project.Id, SprintId = sprint2.Id, ColumnId = colTodo.Id,
            TaskCode = "ALG-7", Title = "API Upload tệp minh chứng giới hạn 20MB & Whitelist",
            Description = "Lưu tại App_Data/uploads theo cấu trúc projectId/taskId/guid.ext, chống Path Traversal.",
            TaskType = TaskType.Task, Priority = TaskPriority.Medium, Status = WorkTaskStatus.ToDo,
            StoryPoints = 3m, EstimateHours = 3m, TotalLoggedMinutes = 0,
            BacklogRank = 7000m, BoardOrder = 1000m,
            AssigneeId = memberUser.Id, ReporterId = pmUser.Id,
            StartDate = now, DueDate = now.AddDays(5),
            CreatedAt = now.AddDays(-6), UpdatedAt = now.AddDays(-6)
        };

        // Sprint 3 (Planned)
        var t8 = new WorkTask
        {
            Id = Guid.Parse("77777777-7777-7777-7777-777777777708"),
            ProjectId = project.Id, SprintId = sprint3.Id, ColumnId = null,
            TaskCode = "ALG-8", Title = "Xây dựng API Xuất báo cáo Excel (.xlsx) & CSV cho PM",
            Description = "Dùng ClosedXML xuất nhiều sheet: Overview, Tasks, Timesheet, Velocity.",
            TaskType = TaskType.Story, Priority = TaskPriority.High, Status = WorkTaskStatus.Backlog,
            StoryPoints = 5m, EstimateHours = 6m, TotalLoggedMinutes = 0,
            BacklogRank = 8000m, BoardOrder = 0m,
            AssigneeId = memberUser.Id, ReporterId = pmUser.Id,
            CreatedAt = now.AddDays(-3), UpdatedAt = now.AddDays(-3)
        };

        // Product Backlog
        var t9 = new WorkTask
        {
            Id = Guid.Parse("77777777-7777-7777-7777-777777777709"),
            ProjectId = project.Id, SprintId = null, ColumnId = null,
            TaskCode = "ALG-9", Title = "Tối ưu tìm kiếm toàn cục Workspace & bộ lọc My Tasks",
            Description = "Hỗ trợ lọc theo độ ưu tiên, trạng thái, hạn chót và từ khóa.",
            TaskType = TaskType.Story, Priority = TaskPriority.Medium, Status = WorkTaskStatus.Backlog,
            StoryPoints = 3m, EstimateHours = 5m, TotalLoggedMinutes = 0,
            BacklogRank = 1000m, BoardOrder = 0m,
            AssigneeId = null, ReporterId = pmUser.Id,
            CreatedAt = now.AddDays(-2), UpdatedAt = now.AddDays(-2)
        };

        var t10 = new WorkTask
        {
            Id = Guid.Parse("77777777-7777-7777-7777-777777777710"),
            ProjectId = project.Id, SprintId = null, ColumnId = null,
            TaskCode = "ALG-10", Title = "Dashboard quản trị hệ thống & System Audit Log",
            Description = "Thống kê tổng quan user/workspace/project/storage và chức năng Suspend user tức thì.",
            TaskType = TaskType.Task, Priority = TaskPriority.Low, Status = WorkTaskStatus.Backlog,
            StoryPoints = 3m, EstimateHours = 4m, TotalLoggedMinutes = 0,
            BacklogRank = 2000m, BoardOrder = 0m,
            AssigneeId = null, ReporterId = ownerUser.Id,
            CreatedAt = now.AddDays(-1), UpdatedAt = now.AddDays(-1)
        };

        db.Tasks.AddRange(t1, t2, t3, t4, t5, t6, t7, t8, t9, t10);

        // Task Labels
        db.TaskLabels.AddRange(
            new TaskLabel { TaskId = t1.Id, LabelId = lblBackend.Id },
            new TaskLabel { TaskId = t2.Id, LabelId = lblSecurity.Id },
            new TaskLabel { TaskId = t3.Id, LabelId = lblBackend.Id },
            new TaskLabel { TaskId = t4.Id, LabelId = lblSecurity.Id },
            new TaskLabel { TaskId = t5.Id, LabelId = lblRealtime.Id },
            new TaskLabel { TaskId = t6.Id, LabelId = lblBug.Id }
        );

        // Subtasks
        db.Subtasks.AddRange(
            new Subtask { TaskId = t4.Id, Title = "Chặn Member kéo trực tiếp sang Done (403 ERR_REVIEW_REQUIRED)", IsCompleted = true, AssigneeId = memberUser.Id, SortOrder = 1, CompletedAt = now.AddHours(-6) },
            new Subtask { TaskId = t4.Id, Title = "Bắt buộc nhập reviewNote khi PM Reject (400 ERR_REJECT_REASON_REQUIRED)", IsCompleted = true, AssigneeId = memberUser.Id, SortOrder = 2, CompletedAt = now.AddHours(-4) },
            new Subtask { TaskId = t5.Id, Title = "Thiết lập PresenceTracker cho ProjectBoardHub", IsCompleted = true, AssigneeId = memberUser.Id, SortOrder = 1, CompletedAt = now.AddHours(-10) },
            new Subtask { TaskId = t5.Id, Title = "Đồng bộ TimerStateSynced trên NotificationHub", IsCompleted = false, AssigneeId = memberUser.Id, SortOrder = 2 }
        );

        // Reviews
        db.TaskReviews.AddRange(
            new TaskReview { TaskId = t3.Id, SubmittedById = memberUser.Id, SubmittedAt = now.AddDays(-4).AddHours(-2), ReviewerId = pmUser.Id, Decision = ReviewDecision.Approved, ReviewNote = "Code sạch, test Optimistic Concurrency đạt yêu cầu.", ReviewedAt = now.AddDays(-4) },
            new TaskReview { TaskId = t4.Id, SubmittedById = memberUser.Id, SubmittedAt = now.AddHours(-3), Decision = ReviewDecision.Pending }
        );

        // TimeLogs
        db.TimeLogs.AddRange(
            new TimeLog { TaskId = t1.Id, SprintId = sprint1.Id, UserId = memberUser.Id, WorkDate = today.AddDays(-15), DurationMinutes = 660, Description = "Thiết kế và kiểm thử toàn bộ 26 bảng trên LocalDB.", Source = TimeLogSource.Manual, IsLocked = true, CreatedAt = now.AddDays(-15), UpdatedAt = now.AddDays(-15) },
            new TimeLog { TaskId = t2.Id, SprintId = sprint1.Id, UserId = memberUser.Id, WorkDate = today.AddDays(-10), DurationMinutes = 480, Description = "Hoàn thiện JWT + Refresh Token + PermissionService.", Source = TimeLogSource.WorkTimer, IsLocked = true, CreatedAt = now.AddDays(-10), UpdatedAt = now.AddDays(-10) },
            new TimeLog { TaskId = t3.Id, SprintId = sprint2.Id, UserId = memberUser.Id, WorkDate = today.AddDays(-5), DurationMinutes = 420, Description = "Triển khai Fractional Indexing và RowVersion.", Source = TimeLogSource.WorkTimer, IsLocked = false, CreatedAt = now.AddDays(-5), UpdatedAt = now.AddDays(-5) },
            new TimeLog { TaskId = t4.Id, SprintId = sprint2.Id, UserId = memberUser.Id, WorkDate = today.AddDays(-2), DurationMinutes = 360, Description = "Hoàn thiện endpoint submit-review, approve, reject, reopen.", Source = TimeLogSource.WorkTimer, IsLocked = false, CreatedAt = now.AddDays(-2), UpdatedAt = now.AddDays(-2) },
            new TimeLog { TaskId = t5.Id, SprintId = sprint2.Id, UserId = memberUser.Id, WorkDate = today.AddDays(-1), DurationMinutes = 240, Description = "Thiết lập SignalR Hubs và kiểm thử broadcast.", Source = TimeLogSource.Manual, IsLocked = false, CreatedAt = now.AddDays(-1), UpdatedAt = now.AddDays(-1) },
            new TimeLog { TaskId = t6.Id, SprintId = sprint2.Id, UserId = pmUser.Id, WorkDate = today, DurationMinutes = 90, Description = "Rà soát múi giờ UTC trên ActiveTimers.", Source = TimeLogSource.Manual, IsLocked = false, CreatedAt = now.AddHours(-2), UpdatedAt = now.AddHours(-2) }
        );

        // Comments
        db.TaskComments.AddRange(
            new TaskComment { TaskId = t4.Id, AuthorId = memberUser.Id, Content = "Em đã hoàn thành đầy đủ kiểm duyệt và đẩy lên trạng thái In Review, nhờ @pm@aligno.vn xem giúp ạ!", CreatedAt = now.AddHours(-3), UpdatedAt = now.AddHours(-3) },
            new TaskComment { TaskId = t5.Id, AuthorId = viewerUser.Id, Content = "Tính năng đồng bộ Realtime này rất hữu ích cho buổi demo nhóm.", CreatedAt = now.AddHours(-5), UpdatedAt = now.AddHours(-5) }
        );

        // ActivityLogs & Notifications & SystemAuditLog
        db.ActivityLogs.AddRange(
            new ActivityLog { WorkspaceId = workspace.Id, ProjectId = project.Id, TaskId = t3.Id, ActorId = pmUser.Id, ActionType = "TASK_APPROVED", NewValueJson = "{\"status\":\"Done\"}", CreatedAt = now.AddDays(-4) },
            new ActivityLog { WorkspaceId = workspace.Id, ProjectId = project.Id, TaskId = t4.Id, ActorId = memberUser.Id, ActionType = "TASK_SUBMITTED_REVIEW", NewValueJson = "{\"status\":\"InReview\"}", CreatedAt = now.AddHours(-3) }
        );

        db.Notifications.Add(new Notification
        {
            RecipientId = pmUser.Id,
            WorkspaceId = workspace.Id,
            ProjectId = project.Id,
            TaskId = t4.Id,
            EventType = NotificationEventType.SubmittedReview,
            Title = "Công việc chờ kiểm duyệt: ALG-4",
            Message = "Phạm Gia Bảo đã nộp ALG-4 (Cổng kiểm duyệt bắt buộc PM) sang In Review.",
            ActionUrl = $"/projects/{project.Id}/tasks/{t4.Id}",
            IsRead = false,
            CreatedAt = now.AddHours(-3)
        });

        db.SystemAuditLogs.Add(new SystemAuditLog
        {
            ActorId = adminUser.Id,
            Action = "SYSTEM_SEED_INITIALIZED",
            TargetEntity = "System",
            TargetEntityId = workspace.Id.ToString(),
            MetadataJson = "{\"seededUsers\":5,\"seededTasks\":10}",
            CreatedAt = now
        });

        await db.SaveChangesAsync(ct);
        logger.LogInformation("AlignoDb demo data seeded successfully.");
    }
}
