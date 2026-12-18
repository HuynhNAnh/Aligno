# Thiết kế Cơ sở dữ liệu (ERD & Schema Chi tiết) — Hệ thống Aligno

Tài liệu thiết kế cơ sở dữ liệu quan hệ chuẩn **3NF** (kèm tối ưu có kiểm soát cho truy vấn Kanban, Burn-down và Time Tracking), được thiết kế tối ưu cho **ASP.NET Core 8 + Entity Framework Core 8 + SQL Server** *(có thể chuyển đổi mượt sang PostgreSQL)*, đáp ứng đầy đủ **42 Use Case** và **14 Business Rules (`BR-01` → `BR-14`)** trong [business_analysis_aligno.md](file:///C:/Users/ADMIN/.gemini/antigravity/brain/b23df233-e50f-4b20-8161-69f81b9d65d5/business_analysis_aligno.md).

---

## 1. Quy ước Thiết kế & Kiến trúc Dữ liệu

| Thành phần | Quy ước áp dụng cho Aligno | Lý do kỹ thuật |
| :--- | :--- | :--- |
| **Khóa chính (PK)** | `UNIQUEIDENTIFIER` (`NEWSEQUENTIALID()`) cho bảng nghiệp vụ; `BIGINT IDENTITY` cho bảng Log (`ActivityLogs`, `SystemAuditLogs`) | Bảo mật URL (tránh lộ số thứ tự ID), giảm phân mảnh B-Tree nhờ `NEWSEQUENTIALID()`; bảng Log append-only dùng `BIGINT` để tối ưu tốc độ ghi. |
| **Thời gian (Timestamps)** | `DATETIME2` lưu chuẩn **UTC** (`SYSUTCDATETIME()`) | Hiển thị chính xác theo `Users.TimeZone` của từng thành viên, không lệch giờ khi chạy Work Timer hay nhắc Deadline. |
| **Kéo-thả Kanban / Backlog** | `DECIMAL(18,6)` (*Fractional Indexing*) cho `BacklogRank` và `BoardOrder` | Khi kéo thả thẻ giữa vị trí `100` và `200` chỉ cần cập nhật `150` trên **1 bản ghi duy nhất**, thay vì cập nhật lại toàn bộ cột. |
| **Chống xung đột Realtime** | `ROWVERSION` trên bảng `Tasks` (`BR-08`) | Hỗ trợ *Optimistic Concurrency* chuẩn trong EF Core khi nhiều thành viên kéo thả cùng 1 Task qua SignalR. |
| **Enum** | `TINYINT` (ánh xạ `enum` C# trong EF Core) | Nhỏ gọn, đánh index nhanh, kết hợp `CHECK` constraint chống dữ liệu rác. |
| **Xóa mềm (Soft Delete)** | `IsDeleted BIT` + `DeletedAt DATETIME2` trên `Workspaces`, `Projects`, `Tasks`, `TaskComments` (`BR-13`) | Giữ toàn vẹn báo cáo Velocity, Timesheet, ActivityLog và hỗ trợ khôi phục; tích hợp *Global Query Filter* trong EF Core. |

---

## 2. Sơ đồ Thực thể Kết hợp (ERD)

Hệ thống gồm **26 bảng**, được phân tách thành **1 sơ đồ tổng quan** và **3 sơ đồ chi tiết theo phân hệ** để dễ đọc và đưa vào báo cáo.

### 2.1. ERD Tổng quan (High-Level Entity Overview)

```mermaid
erDiagram
    USERS ||--o{ WORKSPACES : "owns"
    USERS ||--o{ WORKSPACE_MEMBERS : "joins"
    WORKSPACES ||--o{ WORKSPACE_MEMBERS : "has"
    WORKSPACES ||--o{ WORKSPACE_INVITATIONS : "sends"
    WORKSPACES ||--o{ PROJECTS : "contains"

    PROJECTS ||--o{ PROJECT_MEMBERS : "assigns"
    USERS ||--o{ PROJECT_MEMBERS : "participates"
    PROJECTS ||--o{ BOARD_COLUMNS : "defines"
    PROJECTS ||--o{ LABELS : "defines"
    PROJECTS ||--o{ SPRINTS : "plans"
    PROJECTS ||--o{ TASKS : "tracks"

    SPRINTS ||--o{ TASKS : "includes"
    SPRINTS ||--o{ SPRINT_DAILY_SNAPSHOTS : "snapshots"
    BOARD_COLUMNS ||--o{ TASKS : "places"

    TASKS ||--o{ TASK_REVIEWS : "audited_by"
    TASKS ||--o{ SUBTASKS : "splits_into"
    TASKS ||--o{ TASK_LABELS : "tagged"
    LABELS ||--o{ TASK_LABELS : "applied_to"
    TASKS ||--o{ TASK_DEPENDENCIES : "depends"
    TASKS ||--o{ TIME_LOGS : "records_time"
    TASKS ||--o{ ACTIVE_TIMERS : "timed_by"
    TASKS ||--o{ TASK_COMMENTS : "discussed_in"
    TASKS ||--o{ TASK_ATTACHMENTS : "attaches"

    USERS ||--o| ACTIVE_TIMERS : "runs_single"
    USERS ||--o{ TIME_LOGS : "logs"
    USERS ||--o{ NOTIFICATIONS : "receives"
    USERS ||--o{ ACTIVITY_LOGS : "performs"
```

---

### 2.2. ERD Chi tiết Phân hệ 1: Identity, Multi-Workspace & Project RBAC (9 bảng)

```mermaid
erDiagram
    USERS {
        uuid Id PK
        string Email UK
        string PasswordHash
        string FullName
        string AvatarUrl
        string TimeZone
        tinyint SystemRole
        tinyint Status
        datetime EmailVerifiedAt
        datetime CreatedAt
    }

    REFRESH_TOKENS {
        uuid Id PK
        uuid UserId FK
        string TokenHash UK
        datetime ExpiresAt
        datetime RevokedAt
        string DeviceInfo
    }

    USER_VERIFICATION_TOKENS {
        uuid Id PK
        uuid UserId FK
        string TokenHash UK
        tinyint TokenType
        datetime ExpiresAt
        datetime UsedAt
    }

    NOTIFICATION_PREFERENCES {
        uuid Id PK
        uuid UserId FK
        tinyint EventType
        bit EnableInApp
        bit EnableEmail
    }

    WORKSPACES {
        uuid Id PK
        string Name
        string Slug UK
        string LogoUrl
        uuid OwnerId FK
        bit IsDeleted
        datetime CreatedAt
    }

    WORKSPACE_MEMBERS {
        uuid Id PK
        uuid WorkspaceId FK
        uuid UserId FK
        tinyint Role
        bit IsActive
        datetime JoinedAt
    }

    WORKSPACE_INVITATIONS {
        uuid Id PK
        uuid WorkspaceId FK
        uuid ProjectId FK
        string Email
        tinyint WorkspaceRole
        tinyint ProjectRole
        string TokenHash UK
        tinyint Status
        uuid InvitedById FK
        datetime ExpiresAt
    }

    PROJECTS {
        uuid Id PK
        uuid WorkspaceId FK
        string Name
        string ProjectKey
        tinyint Visibility
        tinyint Status
        int DefaultSprintDays
        int TaskSequence
        date StartDate
        date EndDate
        uuid CreatedById FK
        bit IsDeleted
    }

    PROJECT_MEMBERS {
        uuid Id PK
        uuid ProjectId FK
        uuid UserId FK
        tinyint Role
        datetime JoinedAt
    }

    USERS ||--o{ REFRESH_TOKENS : "has"
    USERS ||--o{ USER_VERIFICATION_TOKENS : "verifies"
    USERS ||--o{ NOTIFICATION_PREFERENCES : "configures"
    USERS ||--o{ WORKSPACES : "owns"
    USERS ||--o{ WORKSPACE_MEMBERS : "member_of"
    WORKSPACES ||--o{ WORKSPACE_MEMBERS : "has"
    WORKSPACES ||--o{ WORKSPACE_INVITATIONS : "issues"
    USERS ||--o{ WORKSPACE_INVITATIONS : "invites"
    WORKSPACES ||--o{ PROJECTS : "contains"
    PROJECTS ||--o{ WORKSPACE_INVITATIONS : "optional_target"
    PROJECTS ||--o{ PROJECT_MEMBERS : "has"
    USERS ||--o{ PROJECT_MEMBERS : "assigned_role"
```

---

### 2.3. ERD Chi tiết Phân hệ 2: Scrumban (Backlog, Sprint, Kanban) & Kiểm duyệt Bắt buộc (9 bảng)

```mermaid
erDiagram
    PROJECTS {
        uuid Id PK
        string ProjectKey
        int TaskSequence
    }

    BOARD_COLUMNS {
        uuid Id PK
        uuid ProjectId FK
        string Name
        tinyint ColumnCategory
        bit IsSystemColumn
        int WipLimit
        int SortOrder
    }

    LABELS {
        uuid Id PK
        uuid ProjectId FK
        string Name
        string ColorHex
    }

    SPRINTS {
        uuid Id PK
        uuid ProjectId FK
        string Name
        string Goal
        tinyint Status
        date StartDate
        date EndDate
        decimal CommittedPoints
        decimal CompletedPoints
        datetime StartedAt
        datetime CompletedAt
    }

    SPRINT_DAILY_SNAPSHOTS {
        uuid Id PK
        uuid SprintId FK
        date SnapshotDate
        decimal RemainingPoints
        decimal CompletedPoints
        int RemainingTasks
        int CompletedTasks
        decimal RemainingEstimateHours
    }

    TASKS {
        uuid Id PK
        uuid ProjectId FK
        uuid SprintId FK
        uuid ColumnId FK
        string TaskCode UK
        string Title
        tinyint TaskType
        tinyint Priority
        tinyint Status
        decimal StoryPoints
        decimal EstimateHours
        int TotalLoggedMinutes
        decimal BacklogRank
        decimal BoardOrder
        uuid AssigneeId FK
        uuid ReporterId FK
        uuid ReviewedById FK
        datetime DueDate
        datetime CompletedAt
        int ReopenCount
        bit IsLocked
        bit IsDeleted
        rowversion RowVersion
    }

    TASK_REVIEWS {
        uuid Id PK
        uuid TaskId FK
        uuid SubmittedById FK
        datetime SubmittedAt
        uuid ReviewerId FK
        tinyint Decision
        string ReviewNote
        datetime ReviewedAt
    }

    SUBTASKS {
        uuid Id PK
        uuid TaskId FK
        string Title
        bit IsCompleted
        uuid AssigneeId FK
        int SortOrder
    }

    TASK_LABELS {
        uuid TaskId PK
        uuid LabelId PK
    }

    TASK_DEPENDENCIES {
        uuid Id PK
        uuid TaskId FK
        uuid DependsOnTaskId FK
        tinyint DependencyType
    }

    PROJECTS ||--o{ BOARD_COLUMNS : "defines"
    PROJECTS ||--o{ LABELS : "defines"
    PROJECTS ||--o{ SPRINTS : "runs"
    PROJECTS ||--o{ TASKS : "owns"
    SPRINTS ||--o{ SPRINT_DAILY_SNAPSHOTS : "tracks_burndown"
    SPRINTS |o--o{ TASKS : "schedules"
    BOARD_COLUMNS |o--o{ TASKS : "displays"
    TASKS ||--o{ TASK_REVIEWS : "review_history"
    TASKS ||--o{ SUBTASKS : "contains"
    TASKS ||--o{ TASK_LABELS : "has"
    LABELS ||--o{ TASK_LABELS : "linked"
    TASKS ||--o{ TASK_DEPENDENCIES : "source"
    TASKS ||--o{ TASK_DEPENDENCIES : "target"
```

---

### 2.4. ERD Chi tiết Phân hệ 3: Time Tracking, Cộng tác Realtime & Quản trị Hệ thống (8 bảng)

```mermaid
erDiagram
    USERS {
        uuid Id PK
        string FullName
    }

    TASKS {
        uuid Id PK
        string TaskCode
        int TotalLoggedMinutes
    }

    SPRINTS {
        uuid Id PK
        string Name
    }

    ACTIVE_TIMERS {
        uuid Id PK
        uuid UserId UK
        uuid TaskId FK
        datetime StartedAt
        int AccumulatedSeconds
        bit IsPaused
        datetime PausedAt
        bit AutoPausedBySystem
    }

    TIME_LOGS {
        uuid Id PK
        uuid TaskId FK
        uuid SprintId FK
        uuid UserId FK
        date WorkDate
        int DurationMinutes
        string Description
        tinyint Source
        bit IsLocked
        datetime CreatedAt
    }

    TASK_COMMENTS {
        uuid Id PK
        uuid TaskId FK
        uuid AuthorId FK
        uuid ParentCommentId FK
        string Content
        bit IsSystemComment
        bit IsEdited
        bit IsDeleted
        datetime CreatedAt
    }

    COMMENT_MENTIONS {
        uuid CommentId PK
        uuid MentionedUserId PK
    }

    TASK_ATTACHMENTS {
        uuid Id PK
        uuid TaskId FK
        uuid UploadedById FK
        string FileName
        string StoredPath
        string ContentType
        bigint FileSizeBytes
        datetime CreatedAt
    }

    ACTIVITY_LOGS {
        bigint Id PK
        uuid WorkspaceId FK
        uuid ProjectId FK
        uuid TaskId FK
        uuid ActorId FK
        string ActionType
        string OldValueJson
        string NewValueJson
        datetime CreatedAt
    }

    NOTIFICATIONS {
        uuid Id PK
        uuid RecipientId FK
        uuid WorkspaceId FK
        uuid ProjectId FK
        uuid TaskId FK
        tinyint EventType
        string Title
        string Message
        string ActionUrl
        bit IsRead
        datetime EmailSentAt
        datetime CreatedAt
    }

    SYSTEM_AUDIT_LOGS {
        bigint Id PK
        uuid ActorId FK
        string Action
        string TargetEntity
        string TargetEntityId
        string IpAddress
        string MetadataJson
        datetime CreatedAt
    }

    USERS ||--o| ACTIVE_TIMERS : "max_one_active"
    TASKS ||--o{ ACTIVE_TIMERS : "tracked_by"
    USERS ||--o{ TIME_LOGS : "logs"
    TASKS ||--o{ TIME_LOGS : "accumulates"
    SPRINTS |o--o{ TIME_LOGS : "attributed_to"

    TASKS ||--o{ TASK_COMMENTS : "has"
    USERS ||--o{ TASK_COMMENTS : "writes"
    TASK_COMMENTS |o--o{ TASK_COMMENTS : "replies_to"
    TASK_COMMENTS ||--o{ COMMENT_MENTIONS : "mentions"
    USERS ||--o{ COMMENT_MENTIONS : "mentioned_in"

    TASKS ||--o{ TASK_ATTACHMENTS : "stores"
    USERS ||--o{ TASK_ATTACHMENTS : "uploads"

    USERS ||--o{ NOTIFICATIONS : "receives"
    USERS |o--o{ ACTIVITY_LOGS : "triggers"
    USERS |o--o{ SYSTEM_AUDIT_LOGS : "audited"
```

---

## 3. Đặc tả Schema Chi tiết (26 Bảng)

### Nhóm A: Xác thực, Người dùng & Cấu hình Thông báo

#### 1. `Users` — Tài khoản người dùng
| Cột | Kiểu dữ liệu (SQL Server) | Ràng buộc | Mô tả |
| :--- | :--- | :--- | :--- |
| `Id` | `UNIQUEIDENTIFIER` | PK, DEFAULT `NEWSEQUENTIALID()` | Khóa chính người dùng |
| `Email` | `NVARCHAR(255)` | NOT NULL, UNIQUE | Email đăng nhập (chuẩn hóa chữ thường) |
| `PasswordHash` | `NVARCHAR(500)` | NOT NULL | Mật khẩu đã băm (BCrypt / ASP.NET Identity PasswordHasher) |
| `FullName` | `NVARCHAR(150)` | NOT NULL | Họ và tên hiển thị |
| `AvatarUrl` | `NVARCHAR(500)` | NULL | Đường dẫn ảnh đại diện |
| `JobTitle` | `NVARCHAR(100)` | NULL | Chức danh (VD: Backend Developer, QA) |
| `TimeZone` | `NVARCHAR(64)` | NOT NULL, DEFAULT `'Asia/Ho_Chi_Minh'` | Múi giờ hiển thị cá nhân |
| `SystemRole` | `TINYINT` | NOT NULL, DEFAULT `0` | `0=User`, `1=SystemAdmin` |
| `Status` | `TINYINT` | NOT NULL, DEFAULT `0` | `0=PendingVerification`, `1=Active`, `2=Suspended` |
| `EmailVerifiedAt` | `DATETIME2` | NULL | Thời điểm kích hoạt email |
| `LastLoginAt` | `DATETIME2` | NULL | Lần đăng nhập gần nhất |
| `CreatedAt` | `DATETIME2` | NOT NULL, DEFAULT `SYSUTCDATETIME()` | Ngày tạo |
| `UpdatedAt` | `DATETIME2` | NOT NULL, DEFAULT `SYSUTCDATETIME()` | Ngày cập nhật |

#### 2. `RefreshTokens` — Quản lý phiên đăng nhập JWT
| Cột | Kiểu dữ liệu | Ràng buộc | Mô tả |
| :--- | :--- | :--- | :--- |
| `Id` | `UNIQUEIDENTIFIER` | PK | Khóa chính |
| `UserId` | `UNIQUEIDENTIFIER` | NOT NULL, FK -> `Users(Id)` | Chủ sở hữu phiên |
| `TokenHash` | `NVARCHAR(255)` | NOT NULL, UNIQUE | Giá trị băm SHA-256 của Refresh Token |
| `ExpiresAt` | `DATETIME2` | NOT NULL | Thời điểm hết hạn |
| `RevokedAt` | `DATETIME2` | NULL | Thời điểm thu hồi (đăng xuất / khóa tài khoản) |
| `DeviceInfo` | `NVARCHAR(255)` | NULL | Thông tin trình duyệt / thiết bị |
| `CreatedAt` | `DATETIME2` | NOT NULL | Ngày tạo |

#### 3. `UserVerificationTokens` — Mã xác thực Email & Đặt lại mật khẩu
| Cột | Kiểu dữ liệu | Ràng buộc | Mô tả |
| :--- | :--- | :--- | :--- |
| `Id` | `UNIQUEIDENTIFIER` | PK | Khóa chính |
| `UserId` | `UNIQUEIDENTIFIER` | NOT NULL, FK -> `Users(Id)` | Tài khoản tương ứng |
| `TokenHash` | `NVARCHAR(255)` | NOT NULL, UNIQUE | Mã băm token gửi trong email |
| `TokenType` | `TINYINT` | NOT NULL | `1=EmailVerification`, `2=PasswordReset` |
| `ExpiresAt` | `DATETIME2` | NOT NULL | Hạn sử dụng token |
| `UsedAt` | `DATETIME2` | NULL | Thời điểm đã sử dụng (dùng 1 lần) |
| `CreatedAt` | `DATETIME2` | NOT NULL | Ngày tạo |

#### 4. `NotificationPreferences` — Tùy chọn nhận thông báo cá nhân (`UC-36`)
| Cột | Kiểu dữ liệu | Ràng buộc | Mô tả |
| :--- | :--- | :--- | :--- |
| `Id` | `UNIQUEIDENTIFIER` | PK | Khóa chính |
| `UserId` | `UNIQUEIDENTIFIER` | NOT NULL, FK -> `Users(Id)` | Người dùng |
| `EventType` | `TINYINT` | NOT NULL, UNIQUE(`UserId`,`EventType`) | `1=TaskAssigned`, `2=SubmittedReview`, `3=Approved`, `4=Rejected`, `5=Mentioned`, `6=Deadline`, `7=Sprint`, `8=Invitation` |
| `EnableInApp` | `BIT` | NOT NULL, DEFAULT `1` | Bật/tắt thông báo In-app Realtime |
| `EnableEmail` | `BIT` | NOT NULL, DEFAULT `1` | Bật/tắt thông báo qua Email |

---

### Nhóm B: Không gian làm việc (Multi-Workspace)

#### 5. `Workspaces` — Không gian làm việc
| Cột | Kiểu dữ liệu | Ràng buộc | Mô tả |
| :--- | :--- | :--- | :--- |
| `Id` | `UNIQUEIDENTIFIER` | PK | Khóa chính |
| `Name` | `NVARCHAR(150)` | NOT NULL | Tên không gian làm việc |
| `Slug` | `NVARCHAR(100)` | NOT NULL, UNIQUE | Định danh thân thiện URL (VD: `aligno-dev`) |
| `Description` | `NVARCHAR(1000)` | NULL | Mô tả |
| `LogoUrl` | `NVARCHAR(500)` | NULL | Ảnh logo Workspace |
| `OwnerId` | `UNIQUEIDENTIFIER` | NOT NULL, FK -> `Users(Id)` | Chủ sở hữu hiện tại (`BR-01`) |
| `IsDeleted` | `BIT` | NOT NULL, DEFAULT `0` | Cờ xóa mềm (`BR-13`) |
| `DeletedAt` | `DATETIME2` | NULL | Thời điểm xóa mềm |
| `CreatedAt` | `DATETIME2` | NOT NULL | Ngày tạo |
| `UpdatedAt` | `DATETIME2` | NOT NULL | Ngày cập nhật |

#### 6. `WorkspaceMembers` — Thành viên & Vai trò cấp Workspace
| Cột | Kiểu dữ liệu | Ràng buộc | Mô tả |
| :--- | :--- | :--- | :--- |
| `Id` | `UNIQUEIDENTIFIER` | PK | Khóa chính |
| `WorkspaceId` | `UNIQUEIDENTIFIER` | NOT NULL, FK -> `Workspaces(Id)` | Không gian làm việc |
| `UserId` | `UNIQUEIDENTIFIER` | NOT NULL, FK -> `Users(Id)` | Người dùng; UNIQUE(`WorkspaceId`, `UserId`) |
| `Role` | `TINYINT` | NOT NULL | `1=Owner`, `2=Admin`, `3=Member` |
| `IsActive` | `BIT` | NOT NULL, DEFAULT `1` | Trạng thái hoạt động trong Workspace |
| `JoinedAt` | `DATETIME2` | NOT NULL | Ngày tham gia |

#### 7. `WorkspaceInvitations` — Lời mời tham gia Workspace / Dự án (`BR-12`)
| Cột | Kiểu dữ liệu | Ràng buộc | Mô tả |
| :--- | :--- | :--- | :--- |
| `Id` | `UNIQUEIDENTIFIER` | PK | Khóa chính |
| `WorkspaceId` | `UNIQUEIDENTIFIER` | NOT NULL, FK -> `Workspaces(Id)` | Workspace được mời vào |
| `ProjectId` | `UNIQUEIDENTIFIER` | NULL, FK -> `Projects(Id)` | Dự án cụ thể (tùy chọn nếu mời kèm vào dự án) |
| `Email` | `NVARCHAR(255)` | NOT NULL | Email người nhận lời mời |
| `WorkspaceRole` | `TINYINT` | NOT NULL, DEFAULT `3` | Vai trò WS khi chấp nhận (`2=Admin`, `3=Member`) |
| `ProjectRole` | `TINYINT` | NULL | Vai trò Dự án khi chấp nhận (`1=PM`, `2=Member`, `3=Viewer`) |
| `TokenHash` | `NVARCHAR(255)` | NOT NULL, UNIQUE | Mã băm liên kết mời dùng 1 lần |
| `Status` | `TINYINT` | NOT NULL, DEFAULT `0` | `0=Pending`, `1=Accepted`, `2=Declined`, `3=Revoked`, `4=Expired` |
| `InvitedById` | `UNIQUEIDENTIFIER` | NOT NULL, FK -> `Users(Id)` | Người gửi lời mời |
| `ExpiresAt` | `DATETIME2` | NOT NULL | Hạn lời mời (mặc định +7 ngày theo `BR-12`) |
| `RespondedAt` | `DATETIME2` | NULL | Thời điểm phản hồi |
| `CreatedAt` | `DATETIME2` | NOT NULL | Ngày tạo |

---

### Nhóm C: Dự án, Thành viên Dự án & Cấu trúc Bảng Kanban

#### 8. `Projects` — Dự án
| Cột | Kiểu dữ liệu | Ràng buộc | Mô tả |
| :--- | :--- | :--- | :--- |
| `Id` | `UNIQUEIDENTIFIER` | PK | Khóa chính |
| `WorkspaceId` | `UNIQUEIDENTIFIER` | NOT NULL, FK -> `Workspaces(Id)` | Thuộc Workspace nào |
| `Name` | `NVARCHAR(150)` | NOT NULL | Tên dự án |
| `ProjectKey` | `NVARCHAR(10)` | NOT NULL | Mã viết tắt sinh mã Task (VD: `ALG`), UNIQUE trong Workspace (khi chưa xóa) |
| `Description` | `NVARCHAR(2000)` | NULL | Mô tả dự án |
| `Visibility` | `TINYINT` | NOT NULL, DEFAULT `0` | `0=Private`, `1=Workspace` |
| `Status` | `TINYINT` | NOT NULL, DEFAULT `0` | `0=Active`, `1=OnHold`, `2=Archived` (`BR-14` Read-only) |
| `DefaultSprintDays` | `INT` | NOT NULL, DEFAULT `14` | Độ dài Sprint mặc định (ngày) |
| `TaskSequence` | `INT` | NOT NULL, DEFAULT `0` | Số đếm tự tăng để tạo `TaskCode` (`ALG-1`, `ALG-2`...) |
| `StartDate` | `DATE` | NULL | Ngày bắt đầu dự kiến |
| `EndDate` | `DATE` | NULL | Ngày kết thúc dự kiến (CHECK `EndDate >= StartDate`) |
| `CreatedById` | `UNIQUEIDENTIFIER` | NOT NULL, FK -> `Users(Id)` | Người tạo |
| `IsDeleted` | `BIT` | NOT NULL, DEFAULT `0` | Cờ xóa mềm (`BR-13`) |
| `DeletedAt` | `DATETIME2` | NULL | Thời điểm xóa mềm |
| `CreatedAt` | `DATETIME2` | NOT NULL | Ngày tạo |
| `UpdatedAt` | `DATETIME2` | NOT NULL | Ngày cập nhật |

#### 9. `ProjectMembers` — Thành viên & Phân quyền cấp Dự án (`BR-02`)
| Cột | Kiểu dữ liệu | Ràng buộc | Mô tả |
| :--- | :--- | :--- | :--- |
| `Id` | `UNIQUEIDENTIFIER` | PK | Khóa chính |
| `ProjectId` | `UNIQUEIDENTIFIER` | NOT NULL, FK -> `Projects(Id)` | Dự án |
| `UserId` | `UNIQUEIDENTIFIER` | NOT NULL, FK -> `Users(Id)` | Thành viên; UNIQUE(`ProjectId`, `UserId`) |
| `Role` | `TINYINT` | NOT NULL | `1=ProjectManager`, `2=TeamMember`, `3=Viewer` |
| `JoinedAt` | `DATETIME2` | NOT NULL | Ngày thêm vào dự án |

#### 10. `BoardColumns` — Cột trạng thái Kanban (`UC-21`, `BR-09`)
| Cột | Kiểu dữ liệu | Ràng buộc | Mô tả |
| :--- | :--- | :--- | :--- |
| `Id` | `UNIQUEIDENTIFIER` | PK | Khóa chính |
| `ProjectId` | `UNIQUEIDENTIFIER` | NOT NULL, FK -> `Projects(Id)` | Dự án sở hữu cột |
| `Name` | `NVARCHAR(80)` | NOT NULL, UNIQUE(`ProjectId`,`Name`) | Tên cột (VD: `To Do`, `In Progress`, `In Review`, `Done`) |
| `ColumnCategory` | `TINYINT` | NOT NULL | `1=ToDo`, `2=InProgress`, `3=Blocked`, `4=InReview`, `5=Done`, `6=Cancelled` |
| `IsSystemColumn` | `BIT` | NOT NULL, DEFAULT `0` | `1` cho cột lõi (`In Review`, `Done`) không được phép xóa (`BR-09`) |
| `WipLimit` | `INT` | NULL, CHECK `> 0` | Giới hạn số thẻ tối đa trong cột |
| `ColorHex` | `NVARCHAR(7)` | NULL | Màu nhận diện cột (VD: `#3B82F6`) |
| `SortOrder` | `INT` | NOT NULL | Thứ tự hiển thị từ trái sang phải |
| `CreatedAt` | `DATETIME2` | NOT NULL | Ngày tạo |

#### 11. `Labels` — Nhãn phân loại công việc
| Cột | Kiểu dữ liệu | Ràng buộc | Mô tả |
| :--- | :--- | :--- | :--- |
| `Id` | `UNIQUEIDENTIFIER` | PK | Khóa chính |
| `ProjectId` | `UNIQUEIDENTIFIER` | NOT NULL, FK -> `Projects(Id)` | Dự án |
| `Name` | `NVARCHAR(50)` | NOT NULL, UNIQUE(`ProjectId`,`Name`) | Tên nhãn (VD: `Backend`, `UI/UX`, `Hotfix`) |
| `ColorHex` | `NVARCHAR(7)` | NOT NULL | Mã màu Hex |

---

### Nhóm D: Scrum (Sprint), Công việc & Cổng Kiểm duyệt Bắt buộc

#### 12. `Sprints` — Chu kỳ Sprint Scrum (`BR-03`, `BR-05`, `BR-06`)
| Cột | Kiểu dữ liệu | Ràng buộc | Mô tả |
| :--- | :--- | :--- | :--- |
| `Id` | `UNIQUEIDENTIFIER` | PK | Khóa chính |
| `ProjectId` | `UNIQUEIDENTIFIER` | NOT NULL, FK -> `Projects(Id)` | Thuộc dự án |
| `Name` | `NVARCHAR(120)` | NOT NULL | Tên Sprint (VD: `Sprint 1 - Auth & Workspace`) |
| `Goal` | `NVARCHAR(1000)` | NULL | Mục tiêu Sprint (`Sprint Goal`) |
| `Status` | `TINYINT` | NOT NULL, DEFAULT `0` | `0=Planned`, `1=Active`, `2=Completed` (Filtered Unique Index cho `Status=1` theo `BR-05`) |
| `StartDate` | `DATE` | NOT NULL | Ngày bắt đầu dự kiến |
| `EndDate` | `DATE` | NOT NULL, CHECK `EndDate > StartDate` | Ngày kết thúc dự kiến (`BR-03`) |
| `StartedAt` | `DATETIME2` | NULL | Thời điểm thực tế bấm `Start Sprint` |
| `CompletedAt` | `DATETIME2` | NULL | Thời điểm thực tế bấm `Complete Sprint` |
| `CommittedPoints` | `DECIMAL(8,2)` | NOT NULL, DEFAULT `0` | Tổng Story Points chốt lúc Start Sprint |
| `CompletedPoints` | `DECIMAL(8,2)` | NOT NULL, DEFAULT `0` | Tổng Story Points đạt `Done` lúc Complete Sprint (tính Velocity) |
| `CreatedById` | `UNIQUEIDENTIFIER` | NOT NULL, FK -> `Users(Id)` | PM tạo Sprint |
| `CreatedAt` | `DATETIME2` | NOT NULL | Ngày tạo |
| `UpdatedAt` | `DATETIME2` | NOT NULL | Ngày cập nhật |

#### 13. `SprintDailySnapshots` — Dữ liệu vẽ biểu đồ Burn-down Chart (`UC-39`)
| Cột | Kiểu dữ liệu | Ràng buộc | Mô tả |
| :--- | :--- | :--- | :--- |
| `Id` | `UNIQUEIDENTIFIER` | PK | Khóa chính |
| `SprintId` | `UNIQUEIDENTIFIER` | NOT NULL, FK -> `Sprints(Id)` | Sprint đang chạy |
| `SnapshotDate` | `DATE` | NOT NULL, UNIQUE(`SprintId`,`SnapshotDate`) | Ngày ghi nhận (chụp cuối mỗi ngày bởi Scheduler) |
| `RemainingPoints` | `DECIMAL(8,2)` | NOT NULL | Tổng Story Points chưa `Done` |
| `CompletedPoints` | `DECIMAL(8,2)` | NOT NULL | Tổng Story Points đã `Done` |
| `RemainingTasks` | `INT` | NOT NULL | Số Task chưa `Done` |
| `CompletedTasks` | `INT` | NOT NULL | Số Task đã `Done` |
| `RemainingEstimateHours` | `DECIMAL(8,2)` | NOT NULL | Tổng giờ ước lượng còn lại |

#### 14. `Tasks` — Công việc (Backlog Item & Kanban Card)
| Cột | Kiểu dữ liệu | Ràng buộc | Mô tả |
| :--- | :--- | :--- | :--- |
| `Id` | `UNIQUEIDENTIFIER` | PK | Khóa chính |
| `ProjectId` | `UNIQUEIDENTIFIER` | NOT NULL, FK -> `Projects(Id)` | Dự án sở hữu |
| `SprintId` | `UNIQUEIDENTIFIER` | NULL, FK -> `Sprints(Id)` | `NULL` = đang ở Product Backlog; có giá trị = thuộc Sprint |
| `ColumnId` | `UNIQUEIDENTIFIER` | NULL, FK -> `BoardColumns(Id)` | Cột hiện tại trên Kanban Board (`NULL` khi ở Backlog) |
| `TaskCode` | `NVARCHAR(20)` | NOT NULL, UNIQUE(`ProjectId`,`TaskCode`) | Mã công việc tự sinh (VD: `ALG-102`) |
| `Title` | `NVARCHAR(255)` | NOT NULL | Tiêu đề công việc |
| `Description` | `NVARCHAR(MAX)` | NULL | Mô tả chi tiết (hỗ trợ Markdown) |
| `TaskType` | `TINYINT` | NOT NULL, DEFAULT `2` | `1=Story`, `2=Task`, `3=Bug` |
| `Priority` | `TINYINT` | NOT NULL, DEFAULT `2` | `1=Low`, `2=Medium`, `3=High`, `4=Urgent` |
| `Status` | `TINYINT` | NOT NULL, DEFAULT `0` | `0=Backlog`, `1=ToDo`, `2=InProgress`, `3=Blocked`, `4=InReview`, `5=Done`, `6=Cancelled` |
| `StoryPoints` | `DECIMAL(6,2)` | NULL, CHECK `>= 0` | Điểm độ phức tạp Scrum |
| `EstimateHours` | `DECIMAL(8,2)` | NULL, CHECK `>= 0` | Số giờ ước lượng ban đầu |
| `TotalLoggedMinutes` | `INT` | NOT NULL, DEFAULT `0` | Tổng phút thực tế đã log (cập nhật đồng bộ từ `TimeLogs`) |
| `BacklogRank` | `DECIMAL(18,6)` | NOT NULL, DEFAULT `0` | Thứ tự ưu tiên trong Backlog |
| `BoardOrder` | `DECIMAL(18,6)` | NOT NULL, DEFAULT `0` | Thứ tự thẻ trong cột Kanban |
| `AssigneeId` | `UNIQUEIDENTIFIER` | NULL, FK -> `Users(Id)` | Người thực hiện (`NULL` = Unassigned) |
| `ReporterId` | `UNIQUEIDENTIFIER` | NOT NULL, FK -> `Users(Id)` | Người tạo công việc |
| `StartDate` | `DATETIME2` | NULL | Ngày bắt đầu |
| `DueDate` | `DATETIME2` | NULL | Hạn chót (CHECK `DueDate >= StartDate`) |
| `SubmittedForReviewAt` | `DATETIME2` | NULL | Thời điểm Member chuyển sang `In Review` gần nhất |
| `ReviewedById` | `UNIQUEIDENTIFIER` | NULL, FK -> `Users(Id)` | PM kiểm duyệt lần cuối |
| `ReviewedAt` | `DATETIME2` | NULL | Thời điểm kiểm duyệt lần cuối |
| `CompletedAt` | `DATETIME2` | NULL | Thời điểm được PM `Approve` sang `Done` |
| `ReopenCount` | `INT` | NOT NULL, DEFAULT `0` | Số lần bị PM từ chối (`Reject`) hoặc mở lại (`Reopen`) |
| `IsLocked` | `BIT` | NOT NULL, DEFAULT `0` | `1` khi Task đã `Done` thuộc Sprint `Completed` (`BR-06`) |
| `IsDeleted` | `BIT` | NOT NULL, DEFAULT `0` | Cờ xóa mềm (`BR-13`) |
| `DeletedAt` | `DATETIME2` | NULL | Thời điểm xóa mềm |
| `RowVersion` | `ROWVERSION` | NOT NULL | Token kiểm soát xung đột đồng thời Realtime (`BR-08`) |
| `CreatedAt` | `DATETIME2` | NOT NULL | Ngày tạo |
| `UpdatedAt` | `DATETIME2` | NOT NULL | Ngày cập nhật |

#### 15. `TaskReviews` — Lịch sử Kiểm duyệt Bắt buộc (`UC-26`, `BR-04`)
| Cột | Kiểu dữ liệu | Ràng buộc | Mô tả |
| :--- | :--- | :--- | :--- |
| `Id` | `UNIQUEIDENTIFIER` | PK | Khóa chính |
| `TaskId` | `UNIQUEIDENTIFIER` | NOT NULL, FK -> `Tasks(Id)` | Công việc được kiểm duyệt |
| `SubmittedById` | `UNIQUEIDENTIFIER` | NOT NULL, FK -> `Users(Id)` | Thành viên nộp `In Review` |
| `SubmittedAt` | `DATETIME2` | NOT NULL | Thời điểm nộp duyệt |
| `ReviewerId` | `UNIQUEIDENTIFIER` | NULL, FK -> `Users(Id)` | PM thực hiện kiểm duyệt |
| `Decision` | `TINYINT` | NOT NULL, DEFAULT `0` | `0=Pending`, `1=Approved`, `2=Rejected` |
| `ReviewNote` | `NVARCHAR(2000)` | NULL | Nhận xét của PM — **CHECK bắt buộc NOT NULL và không rỗng khi `Decision = 2`** (`BR-04`) |
| `ReviewedAt` | `DATETIME2` | NULL | Thời điểm PM ra quyết định |

#### 16. `Subtasks` — Đầu việc con / Checklist (`UC-27`)
| Cột | Kiểu dữ liệu | Ràng buộc | Mô tả |
| :--- | :--- | :--- | :--- |
| `Id` | `UNIQUEIDENTIFIER` | PK | Khóa chính |
| `TaskId` | `UNIQUEIDENTIFIER` | NOT NULL, FK -> `Tasks(Id)` | Task cha |
| `Title` | `NVARCHAR(255)` | NOT NULL | Nội dung đầu việc con |
| `IsCompleted` | `BIT` | NOT NULL, DEFAULT `0` | Trạng thái hoàn thành |
| `AssigneeId` | `UNIQUEIDENTIFIER` | NULL, FK -> `Users(Id)` | Người phụ trách (tùy chọn) |
| `SortOrder` | `INT` | NOT NULL, DEFAULT `0` | Thứ tự hiển thị |
| `CompletedAt` | `DATETIME2` | NULL | Thời điểm đánh dấu xong |
| `CreatedAt` | `DATETIME2` | NOT NULL | Ngày tạo |

#### 17. `TaskLabels` — Liên kết N–N giữa Task và Label
| Cột | Kiểu dữ liệu | Ràng buộc | Mô tả |
| :--- | :--- | :--- | :--- |
| `TaskId` | `UNIQUEIDENTIFIER` | PK, FK -> `Tasks(Id)` | Công việc |
| `LabelId` | `UNIQUEIDENTIFIER` | PK, FK -> `Labels(Id)` | Nhãn |

#### 18. `TaskDependencies` — Quan hệ phụ thuộc giữa các Task
| Cột | Kiểu dữ liệu | Ràng buộc | Mô tả |
| :--- | :--- | :--- | :--- |
| `Id` | `UNIQUEIDENTIFIER` | PK | Khóa chính |
| `TaskId` | `UNIQUEIDENTIFIER` | NOT NULL, FK -> `Tasks(Id)` | Công việc hiện tại |
| `DependsOnTaskId` | `UNIQUEIDENTIFIER` | NOT NULL, FK -> `Tasks(Id)` | Công việc phụ thuộc; UNIQUE(`TaskId`,`DependsOnTaskId`), CHECK `TaskId <> DependsOnTaskId` |
| `DependencyType` | `TINYINT` | NOT NULL, DEFAULT `1` | `1=BlockedBy`, `2=RelatesTo` |
| `CreatedAt` | `DATETIME2` | NOT NULL | Ngày tạo |

---

### Nhóm E: Ghi nhận Thời gian làm việc (Time Tracking)

#### 19. `ActiveTimers` — Bộ đếm giờ trực tiếp đang chạy (`UC-28`, `BR-07`)
| Cột | Kiểu dữ liệu | Ràng buộc | Mô tả |
| :--- | :--- | :--- | :--- |
| `Id` | `UNIQUEIDENTIFIER` | PK | Khóa chính |
| `UserId` | `UNIQUEIDENTIFIER` | NOT NULL, **UNIQUE**, FK -> `Users(Id)` | Đảm bảo mỗi user chỉ có tối đa **01 Timer đang chạy** (`BR-07`) |
| `TaskId` | `UNIQUEIDENTIFIER` | NOT NULL, FK -> `Tasks(Id)` | Task đang bấm giờ |
| `StartedAt` | `DATETIME2` | NOT NULL | Thời điểm bắt đầu/tiếp tục chạy gần nhất |
| `AccumulatedSeconds` | `INT` | NOT NULL, DEFAULT `0` | Số giây đã tích lũy trước các lần Pause |
| `IsPaused` | `BIT` | NOT NULL, DEFAULT `0` | Trạng thái đang tạm dừng |
| `PausedAt` | `DATETIME2` | NULL | Thời điểm tạm dừng |
| `Note` | `NVARCHAR(500)` | NULL | Ghi chú nháp |
| `AutoPausedBySystem` | `BIT` | NOT NULL, DEFAULT `0` | `1` nếu Scheduler tự tạm dừng do quên tắt > 12h |

#### 20. `TimeLogs` — Nhật ký thời gian làm việc thực tế (`UC-28`, `UC-29`, `UC-30`)
| Cột | Kiểu dữ liệu | Ràng buộc | Mô tả |
| :--- | :--- | :--- | :--- |
| `Id` | `UNIQUEIDENTIFIER` | PK | Khóa chính |
| `TaskId` | `UNIQUEIDENTIFIER` | NOT NULL, FK -> `Tasks(Id)` | Công việc thực hiện |
| `SprintId` | `UNIQUEIDENTIFIER` | NULL, FK -> `Sprints(Id)` | Sprint tại thời điểm log (giữ chuẩn Timesheet ngay cả khi Task bị Carry-over) |
| `UserId` | `UNIQUEIDENTIFIER` | NOT NULL, FK -> `Users(Id)` | Thành viên thực hiện |
| `WorkDate` | `DATE` | NOT NULL | Ngày làm việc |
| `DurationMinutes` | `INT` | NOT NULL, CHECK `> 0` | Thời lượng làm việc tính bằng phút (`BR-07`) |
| `Description` | `NVARCHAR(1000)` | NULL | Mô tả nội dung đã làm |
| `Source` | `TINYINT` | NOT NULL | `1=WorkTimer`, `2=Manual` |
| `IsLocked` | `BIT` | NOT NULL, DEFAULT `0` | `1` sau khi Sprint đóng cho Task `Done` (`BR-06`) |
| `CreatedAt` | `DATETIME2` | NOT NULL | Ngày tạo |
| `UpdatedAt` | `DATETIME2` | NOT NULL | Ngày cập nhật |

---

### Nhóm F: Cộng tác, Nhật ký Hoạt động, Thông báo & Quản trị

#### 21. `TaskComments` — Bình luận & Phản hồi (`UC-31`)
| Cột | Kiểu dữ liệu | Ràng buộc | Mô tả |
| :--- | :--- | :--- | :--- |
| `Id` | `UNIQUEIDENTIFIER` | PK | Khóa chính |
| `TaskId` | `UNIQUEIDENTIFIER` | NOT NULL, FK -> `Tasks(Id)` | Công việc được bình luận |
| `AuthorId` | `UNIQUEIDENTIFIER` | NOT NULL, FK -> `Users(Id)` | Người viết |
| `ParentCommentId` | `UNIQUEIDENTIFIER` | NULL, FK -> `TaskComments(Id)` | Bình luận cha (hỗ trợ Reply Thread) |
| `Content` | `NVARCHAR(MAX)` | NOT NULL | Nội dung bình luận (Markdown + `@mention`) |
| `IsSystemComment` | `BIT` | NOT NULL, DEFAULT `0` | `1` cho bình luận hệ thống tự sinh khi PM `Reject` |
| `IsEdited` | `BIT` | NOT NULL, DEFAULT `0` | Đánh dấu đã chỉnh sửa |
| `IsDeleted` | `BIT` | NOT NULL, DEFAULT `0` | Cờ xóa mềm |
| `CreatedAt` | `DATETIME2` | NOT NULL | Ngày tạo |
| `UpdatedAt` | `DATETIME2` | NOT NULL | Ngày cập nhật |

#### 22. `CommentMentions` — Gắn thẻ `@mention` trong bình luận
| Cột | Kiểu dữ liệu | Ràng buộc | Mô tả |
| :--- | :--- | :--- | :--- |
| `CommentId` | `UNIQUEIDENTIFIER` | PK, FK -> `TaskComments(Id)` | Bình luận |
| `MentionedUserId` | `UNIQUEIDENTIFIER` | PK, FK -> `Users(Id)` | Người được nhắc tên |

#### 23. `TaskAttachments` — Tệp đính kèm & Minh chứng Review (`UC-32`, `BR-11`)
| Cột | Kiểu dữ liệu | Ràng buộc | Mô tả |
| :--- | :--- | :--- | :--- |
| `Id` | `UNIQUEIDENTIFIER` | PK | Khóa chính |
| `TaskId` | `UNIQUEIDENTIFIER` | NOT NULL, FK -> `Tasks(Id)` | Công việc |
| `UploadedById` | `UNIQUEIDENTIFIER` | NOT NULL, FK -> `Users(Id)` | Người tải lên |
| `FileName` | `NVARCHAR(255)` | NOT NULL | Tên tệp gốc |
| `StoredPath` | `NVARCHAR(500)` | NOT NULL | Đường dẫn lưu trữ (Local Storage / S3 / Azure Blob) |
| `ContentType` | `NVARCHAR(100)` | NOT NULL | MIME Type |
| `FileSizeBytes` | `BIGINT` | NOT NULL, CHECK `> 0 AND <= 20971520` | Dung lượng tối đa 20MB (`BR-11`) |
| `CreatedAt` | `DATETIME2` | NOT NULL | Thời điểm tải lên |

#### 24. `ActivityLogs` — Lịch sử hoạt động Dự án / Công việc (`UC-33`)
| Cột | Kiểu dữ liệu | Ràng buộc | Mô tả |
| :--- | :--- | :--- | :--- |
| `Id` | `BIGINT` | PK, IDENTITY(1,1) | Khóa chính tăng tuần tự |
| `WorkspaceId` | `UNIQUEIDENTIFIER` | NOT NULL, FK -> `Workspaces(Id)` | Không gian làm việc |
| `ProjectId` | `UNIQUEIDENTIFIER` | NULL, FK -> `Projects(Id)` | Dự án liên quan |
| `TaskId` | `UNIQUEIDENTIFIER` | NULL, FK -> `Tasks(Id)` | Công việc liên quan |
| `ActorId` | `UNIQUEIDENTIFIER` | NULL, FK -> `Users(Id)` | Người thực hiện (`NULL` nếu do Scheduler) |
| `ActionType` | `NVARCHAR(60)` | NOT NULL | Mã hành động (`TASK_MOVED`, `TASK_APPROVED`, `TASK_REJECTED`, `SPRINT_COMPLETED`...) |
| `OldValueJson` | `NVARCHAR(MAX)` | NULL | Giá trị trước thay đổi (JSON) |
| `NewValueJson` | `NVARCHAR(MAX)` | NULL | Giá trị sau thay đổi (JSON) |
| `CreatedAt` | `DATETIME2` | NOT NULL | Thời điểm phát sinh |

#### 25. `Notifications` — Thông báo In-app Realtime & Trạng thái Email (`UC-35`, `UC-37`)
| Cột | Kiểu dữ liệu | Ràng buộc | Mô tả |
| :--- | :--- | :--- | :--- |
| `Id` | `UNIQUEIDENTIFIER` | PK | Khóa chính |
| `RecipientId` | `UNIQUEIDENTIFIER` | NOT NULL, FK -> `Users(Id)` | Người nhận thông báo |
| `WorkspaceId` | `UNIQUEIDENTIFIER` | NULL, FK -> `Workspaces(Id)` | Ngữ cảnh Workspace |
| `ProjectId` | `UNIQUEIDENTIFIER` | NULL, FK -> `Projects(Id)` | Ngữ cảnh Dự án |
| `TaskId` | `UNIQUEIDENTIFIER` | NULL, FK -> `Tasks(Id)` | Ngữ cảnh Task |
| `EventType` | `TINYINT` | NOT NULL | Khớp bộ mã `NotificationPreferences.EventType` |
| `Title` | `NVARCHAR(200)` | NOT NULL | Tiêu đề ngắn |
| `Message` | `NVARCHAR(1000)` | NOT NULL | Nội dung chi tiết |
| `ActionUrl` | `NVARCHAR(500)` | NULL | Đường dẫn điều hướng trên Frontend |
| `IsRead` | `BIT` | NOT NULL, DEFAULT `0` | Đã đọc / Chưa đọc |
| `ReadAt` | `DATETIME2` | NULL | Thời điểm đọc |
| `EmailSentAt` | `DATETIME2` | NULL | Thời điểm đã gửi Email thành công |
| `CreatedAt` | `DATETIME2` | NOT NULL | Thời điểm tạo |

#### 26. `SystemAuditLogs` — Nhật ký Bảo mật & Quản trị Toàn hệ thống (`UC-42`)
| Cột | Kiểu dữ liệu | Ràng buộc | Mô tả |
| :--- | :--- | :--- | :--- |
| `Id` | `BIGINT` | PK, IDENTITY(1,1) | Khóa chính tăng tuần tự |
| `ActorId` | `UNIQUEIDENTIFIER` | NULL, FK -> `Users(Id)` | Người thao tác |
| `Action` | `NVARCHAR(100)` | NOT NULL | Hành động (`USER_SUSPENDED`, `LOGIN_FAILED`, `WORKSPACE_DELETED`...) |
| `TargetEntity` | `NVARCHAR(80)` | NULL | Tên bảng/đối tượng tác động |
| `TargetEntityId` | `NVARCHAR(64)` | NULL | ID đối tượng tác động |
| `IpAddress` | `NVARCHAR(45)` | NULL | Địa chỉ IPv4 / IPv6 |
| `UserAgent` | `NVARCHAR(300)` | NULL | Trình duyệt / Client |
| `MetadataJson` | `NVARCHAR(MAX)` | NULL | Chi tiết bổ sung dạng JSON |
| `CreatedAt` | `DATETIME2` | NOT NULL | Thời điểm ghi nhận |

---

## 4. Ánh xạ Đảm bảo 14 Business Rules ở Tầng Database

| Mã BR | Quy tắc nghiệp vụ | Cơ chế thực thi ở CSDL & Service |
| :--- | :--- | :--- |
| **BR-01** | Tối thiểu 1 Workspace Owner | `Workspaces.OwnerId` NOT NULL + kiểm tra trong `WorkspaceService` khi hạ quyền/rời `WorkspaceMembers`. |
| **BR-02** | Chỉ giao Task cho PM/Member của Project | Kiểm tra tồn tại `ProjectMembers(ProjectId, AssigneeId)` với `Role IN (1, 2)` trước khi ghi `Tasks.AssigneeId`. |
| **BR-03** | Ràng buộc ngày & giá trị không âm | `CHECK` constraints trực tiếp trên `Projects`, `Sprints` (`EndDate > StartDate`), `Tasks` (`DueDate >= StartDate`, `StoryPoints >= 0`, `EstimateHours >= 0`). |
| **BR-04** | Bắt buộc `In Review` & Lý do khi `Reject` | `CHECK` trên `TaskReviews`: bắt buộc `ReviewNote` không rỗng khi `Decision = 2`; API kiểm tra `ProjectMembers.Role = 1` (hoặc WS Admin/Owner) khi duyệt `Done` / `Reject`. |
| **BR-05** | Tối đa 01 Active Sprint / Dự án | **Filtered Unique Index** `UX_Sprints_OneActivePerProject ON Sprints(ProjectId) WHERE Status = 1`. |
| **BR-06** | Khóa Task `Done` & `TimeLogs` sau đóng Sprint | Cờ `Tasks.IsLocked = 1` và `TimeLogs.IsLocked = 1` được bật trong cùng transaction `CompleteSprint`; chuyển tiếp Task chưa `Done` cập nhật `Tasks.SprintId`. |
| **BR-07** | Tối đa 01 Work Timer / User & TimeLog > 0 | **UNIQUE constraint** trên `ActiveTimers(UserId)` + `CHECK (DurationMinutes > 0)` trên `TimeLogs`. |
| **BR-08** | Chống đụng độ kéo-thả Kanban Realtime | Cột `Tasks.RowVersion` kết hợp `[Timestamp]` / `.IsRowVersion()` trong EF Core bắt `DbUpdateConcurrencyException`. |
| **BR-09** | Không xóa cột lõi `In Review` / `Done` | Cột `BoardColumns.IsSystemColumn = 1` chặn xóa trên API. |
| **BR-10** | Gỡ thành viên không mất Task/Log | Dùng `DeleteBehavior.NoAction` trên `Tasks.AssigneeId`, cập nhật `AssigneeId = NULL` cho các Task chưa `Done` trong transaction gỡ thành viên. |
| **BR-11** | Giới hạn dung lượng tệp đính kèm | `CHECK (FileSizeBytes > 0 AND FileSizeBytes <= 20971520)` + whitelist phần mở rộng ở tầng Upload Service. |
| **BR-12** | Hết hạn lời mời & dùng 1 lần | `WorkspaceInvitations.TokenHash` UNIQUE + `Status` + `ExpiresAt`. |
| **BR-13** | Xóa mềm bảo toàn dữ liệu thống kê | `IsDeleted` + `DeletedAt` kết hợp EF Core Global Query Filter (`HasQueryFilter(e => !e.IsDeleted)`). |
| **BR-14** | Dự án `Archived` chỉ đọc | Kiểm tra `Projects.Status == 2` tại Authorization Filter / Service trước mọi lệnh ghi (POST/PUT/PATCH/DELETE). |

---

## 5. Chiến lược Đánh Chỉ mục (Indexes) Tối ưu Hiệu năng

```sql
-- 1. BR-05: Đảm bảo cứng tối đa 1 Active Sprint trên mỗi dự án
CREATE UNIQUE INDEX UX_Sprints_OneActivePerProject
ON Sprints(ProjectId)
WHERE Status = 1;

-- 2. Unique ProjectKey trong cùng Workspace (chỉ xét dự án chưa xóa mềm)
CREATE UNIQUE INDEX UX_Projects_Workspace_Key
ON Projects(WorkspaceId, ProjectKey)
WHERE IsDeleted = 0;

-- 3. Tối ưu truy vấn Kanban Board (Active Sprint -> nhóm theo cột & thứ tự kéo thả)
CREATE INDEX IX_Tasks_KanbanBoard
ON Tasks(ProjectId, SprintId, ColumnId, BoardOrder)
INCLUDE (TaskCode, Title, Priority, TaskType, AssigneeId, DueDate, TotalLoggedMinutes)
WHERE IsDeleted = 0;

-- 4. Tối ưu truy vấn Product Backlog (SprintId IS NULL, sắp xếp theo BacklogRank)
CREATE INDEX IX_Tasks_ProductBacklog
ON Tasks(ProjectId, BacklogRank)
WHERE SprintId IS NULL AND IsDeleted = 0;

-- 5. Tối ưu màn hình "Việc của tôi (My Tasks)" xuyên suốt các Workspace
CREATE INDEX IX_Tasks_MyTasks
ON Tasks(AssigneeId, Status, DueDate)
WHERE IsDeleted = 0 AND AssigneeId IS NOT NULL;

-- 6. Tối ưu Background Scheduler quét Deadline (Task chưa Done/Cancelled)
CREATE INDEX IX_Tasks_DeadlineScan
ON Tasks(DueDate, Status)
WHERE IsDeleted = 0 AND Status NOT IN (5, 6) AND DueDate IS NOT NULL;

-- 7. Tối ưu báo cáo Timesheet theo Dự án / Sprint / Thành viên / Ngày
CREATE INDEX IX_TimeLogs_User_WorkDate
ON TimeLogs(UserId, WorkDate)
INCLUDE (TaskId, SprintId, DurationMinutes);

CREATE INDEX IX_TimeLogs_Sprint_Task
ON TimeLogs(SprintId, TaskId)
INCLUDE (UserId, DurationMinutes);

-- 8. Tối ưu hộp thông báo In-app Realtime (lấy chưa đọc mới nhất)
CREATE INDEX IX_Notifications_Recipient_Unread
ON Notifications(RecipientId, IsRead, CreatedAt DESC);

-- 9. Tối ưu lịch sử hoạt động theo Task / Project
CREATE INDEX IX_ActivityLogs_Task_CreatedAt
ON ActivityLogs(TaskId, CreatedAt DESC)
WHERE TaskId IS NOT NULL;

CREATE INDEX IX_ActivityLogs_Project_CreatedAt
ON ActivityLogs(ProjectId, CreatedAt DESC)
WHERE ProjectId IS NOT NULL;
```

---

## 6. Lưu ý Quan trọng khi Triển khai với EF Core 8 (SQL Server)

> [!CAUTION]
> **Tránh lỗi `Multiple Cascade Paths` (SQL Server Error 1785):**
> Trong schema này, bảng `Users` và `Workspaces` được tham chiếu gián tiếp qua nhiều nhánh (ví dụ `Users` → `Workspaces` → `Projects` → `Tasks` → `AssigneeId/ReporterId/ReviewedById`). Khi cấu hình `Fluent API` trong `AlignoDbContext`:
> - Đặt mặc định **`DeleteBehavior.Restrict`** (hoặc `NoAction`) cho các quan hệ trỏ về `Users`, `Workspaces`, `Projects`.
> - Chỉ dùng **`DeleteBehavior.Cascade`** cho các quan hệ sở hữu chặt cấp lá không phân nhánh: `Users -> RefreshTokens`, `Users -> NotificationPreferences`, `Tasks -> Subtasks`, `Tasks -> TaskLabels`, `Tasks -> TaskReviews`, `Tasks -> TaskAttachments`, `Sprints -> SprintDailySnapshots`.
> - Các đối tượng nghiệp vụ chính (`Workspaces`, `Projects`, `Tasks`, `TaskComments`) sử dụng **Soft Delete** thay vì xóa vật lý.

> [!TIP]
> **Xử lý Optimistic Concurrency & Fractional Indexing trong ASP.NET Core 8:**
> - Với cột `Tasks.RowVersion`, cấu hình `builder.Property(t => t.RowVersion).IsRowVersion();` và gửi `rowVersion` (dạng Base64) kèm trong DTO kéo-thả Kanban từ Frontend. Nếu bắt `DbUpdateConcurrencyException`, trả HTTP `409 Conflict` kèm dữ liệu Task mới nhất.
> - Với `BacklogRank` và `BoardOrder` (`DECIMAL(18,6)`): mỗi thẻ mới đặt cách thẻ cuối `1000.000000m`; khi chèn vào giữa thẻ A và thẻ B, gán `(A + B) / 2`. Khi khoảng cách nhỏ hơn `0.0001m`, tự động tái cân bằng lại toàn bộ cột với bước nhảy `1000`.
