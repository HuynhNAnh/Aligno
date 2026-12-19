# Tài liệu Thiết kế Kỹ thuật: Kiến trúc, REST API & SignalR Hub — Hệ thống Aligno

Tài liệu này mô tả kiến trúc phần mềm, cơ chế bảo mật phân quyền 3 tầng, danh sách đầy đủ **REST API (`/api/v1`)**, đặc tả **SignalR Hubs (Realtime)** và các **Background Jobs** cho nền tảng quản lý dự án & công việc nhóm **Aligno** trên nền **ASP.NET Core 8 (.NET 8)**, bám sát 100%:
- Phân tích nghiệp vụ & 42 Use Case: [business_analysis_aligno.md](file:///C:/Users/ADMIN/.gemini/antigravity/brain/b23df233-e50f-4b20-8161-69f81b9d65d5/business_analysis_aligno.md)
- Thiết kế CSDL 26 bảng: [database_design_aligno.md](file:///C:/Users/ADMIN/.gemini/antigravity/brain/b23df233-e50f-4b20-8161-69f81b9d65d5/database_design_aligno.md)

---

## 1. Kiến trúc Hệ thống (System Architecture)

### 1.1. Sơ đồ Kiến trúc Tổng thể (High-Level Architecture)

```mermaid
flowchart TD
    Client["Web Client SPA (React / Next.js / Vue)"]

    subgraph Backend["ASP.NET Core 8 Backend (Aligno)"]
        MW["Middleware Pipeline (CORS, RateLimit, JWT Auth, ProblemDetails)"]
        RBAC["3-Tier RBAC Guard (System / Workspace / Project / Archived)"]
        REST["REST API Controllers (/api/v1/...)"]
        HUB["SignalR Hubs (/hubs/project-board & /hubs/notifications)"]
        APP["Application Services + FluentValidation + Domain Rules"]
        BG["Background Jobs (Quartz.NET / Hangfire)"]
        INFRA["Infrastructure (EF Core 8, Email MailKit, File Storage)"]
    end

    DB[("SQL Server 2022 (26 Tables)")]
    STORAGE[("File Storage (Local / S3 / Azure Blob)")]
    SMTP["Email Service (SMTP)"]
    CACHE[("Redis (Optional Backplane & Presence)")]

    Client -- "HTTPS / REST JSON" --> MW
    Client <-- "WebSocket / SignalR" --> MW
    MW --> RBAC
    RBAC --> REST
    RBAC --> HUB
    REST --> APP
    HUB --> APP
    APP --> INFRA
    APP -. "Broadcast Events" .-> HUB
    BG --> INFRA
    BG -. "Push Reminders" .-> HUB
    INFRA --> DB
    INFRA --> STORAGE
    INFRA --> SMTP
    HUB -. "Scale-out" .-> CACHE
```

### 1.2. Cấu trúc Thư mục (Clean / Modular Architecture cho `.NET 8`)

Để giữ mã nguồn sạch, dễ bảo trì và triển khai nhanh trong [Aligno.csproj](file:///c:/FILEDIHOC/126/LTWNC/Aligno/Aligno.csproj), có thể tổ chức theo **Modular Layered Clean Architecture**:

```text
Aligno/
├── Domain/
│   ├── Entities/                 # 26 Entity khớp Database Schema
│   ├── Enums/                    # SystemRole, WorkspaceRole, ProjectRole, TaskStatus, SprintStatus...
│   └── Exceptions/               # DomainException, ForbiddenException, ConflictException
├── Application/
│   ├── Common/                   # ApiResponse<T>, PagedResult<T>, ErrorCodes, CurrentUser
│   ├── Interfaces/               # IAlignoDbContext, IEmailService, IFileStorage, IRealtimeNotifier
│   ├── Security/                 # IPermissionService (3-tier RBAC check)
│   └── Modules/
│       ├── Auth/                 # DTOs, Validators, AuthService
│       ├── Workspaces/
│       ├── Projects/
│       ├── Sprints/              # Backlog Planning, Start/Complete Sprint, Carry-over
│       ├── Tasks/                # Kanban Move, Mandatory Review (Approve/Reject), Subtasks
│       ├── TimeTracking/         # ActiveTimer + TimeLog + Timesheet
│       ├── Collaboration/        # Comments, @mentions, Attachments, ActivityLogs
│       ├── Notifications/
│       ├── Reports/              # Burn-down, Velocity, Workload, Export Excel/CSV/PDF
│       └── Admin/
├── Infrastructure/
│   ├── Persistence/              # AlignoDbContext, Configurations (Fluent API), Migrations
│   ├── Realtime/                 # ProjectBoardHub, NotificationHub, SignalRNotifier, PresenceTracker
│   ├── BackgroundJobs/           # DeadlineReminderJob, SprintDailySnapshotJob, AbandonedTimerGuardJob
│   ├── Email/                    # SmtpEmailService (MailKit) + Email Templates
│   └── Storage/                  # LocalFileStorageService / S3FileStorageService
└── WebApi/
    ├── Controllers/              # REST Controllers (v1)
    ├── Middlewares/              # GlobalExceptionMiddleware, ActiveUserCheckMiddleware
    ├── Filters/                  # RequireWorkspaceRoleAttribute, RequireProjectRoleAttribute
    └── Program.cs
```

### 1.3. Pipeline Xác thực & Phân quyền 3 Tầng (Contextual RBAC)

Vì một tài khoản có thể là `PM` ở Dự án A nhưng là `Viewer` ở Dự án B, **JWT Token chỉ lưu định danh cốt lõi** (`sub = UserId`, `email`, `sys_role = User/SystemAdmin`), còn quyền theo Workspace và Dự án được kiểm tra động (có thể cache ngắn 1–2 phút trong Memory/Redis và xóa cache khi đổi quyền):

```mermaid
flowchart LR
    R1["1. JWT Bearer Auth (HTTP Header hoặc ?access_token cho SignalR)"] --> R2["2. Kiểm tra User.Status == Active (Chặn Suspended)"]
    R2 --> R3["3. Kiểm tra WorkspaceMembers (Owner / Admin / Member)"]
    R3 --> R4["4. Kiểm tra ProjectMembers (PM / Member / Viewer)"]
    R4 --> R5["5. Kiểm tra Project.Status != Archived (với lệnh ghi - BR-14)"]
    R5 --> R6["6. Kiểm tra Domain Rules (BR-04 Review Gate, BR-06 Lock)"]
```

### 1.4. Quy ước Chung của REST API

- **Base URL**: `/api/v1`
- **Định dạng phản hồi thành công**:
```json
{
  "success": true,
  "data": { },
  "meta": {
    "page": 1,
    "pageSize": 20,
    "totalItems": 145,
    "totalPages": 8
  }
}
```
- **Định dạng lỗi chuẩn RFC 7807 (`ProblemDetails`)** kèm `errorCode` giúp Frontend xử lý đa ngôn ngữ và rollback UI chính xác:
```json
{
  "type": "https://aligno.app/errors/review-required",
  "title": "PM approval is required",
  "status": 403,
  "errorCode": "ERR_REVIEW_REQUIRED",
  "detail": "Thành viên không được chuyển trực tiếp công việc sang Done. Vui lòng chuyển sang In Review để PM kiểm duyệt.",
  "traceId": "00-8d4e1f..."
}
```

#### Danh mục Mã lỗi Nghiệp vụ Chuẩn (`errorCode`)
| HTTP Status | `errorCode` | Ngữ cảnh (Business Rule) |
| :---: | :--- | :--- |
| `400` | `ERR_VALIDATION_FAILED` | Dữ liệu đầu vào không hợp lệ (`DueDate < StartDate`, `DurationMinutes <= 0`, `BR-03`, `BR-07`). |
| `400` | `ERR_REJECT_REASON_REQUIRED` | PM từ chối Task (`Reject`) nhưng bỏ trống `reviewNote` (`BR-04`). |
| `400` | `ERR_CARRYOVER_TARGET_REQUIRED` | Đóng Sprint còn Task chưa `Done` nhưng chưa chọn đích chuyển tiếp (`BR-06`). |
| `400` | `ERR_EMPTY_SPRINT` | Cố `Start Sprint` khi Sprint có 0 công việc (`BR-05`). |
| `400` | `ERR_SYSTEM_COLUMN_PROTECTED` | Cố xóa cột lõi `In Review` hoặc `Done` (`BR-09`). |
| `403` | `ERR_REVIEW_REQUIRED` | `Team Member` cố chuyển Task thẳng sang `Done` (`BR-04`). |
| `403` | `ERR_PROJECT_ARCHIVED` | Thực hiện thao tác ghi trên dự án đã `Archived` (`BR-14`). |
| `403` | `ERR_TASK_LOCKED` | Cố sửa Task `Done` hoặc `TimeLog` thuộc Sprint đã `Completed` (`BR-06`). |
| `409` | `ERR_ACTIVE_SPRINT_EXISTS` | Dự án đã có 01 Sprint đang `Active` (`BR-05`). |
| `409` | `ERR_TIMER_ALREADY_RUNNING` | Đã có 01 Work Timer đang chạy trên Task khác (`BR-07`). |
| `409` | `ERR_CONCURRENCY_CONFLICT` | Xung đột `RowVersion` khi kéo-thả/cập nhật Task đồng thời (`BR-08`). |
| `409` | `ERR_LAST_WORKSPACE_OWNER` | Owner cuối cùng cố hạ quyền hoặc rời Workspace (`BR-01`). |

---

## 2. Đặc tả Danh sách REST API (`/api/v1`)

> Ký hiệu quyền truy cập: `Public` (Guest), `Auth` (Đã đăng nhập), `SysAdmin`, `WS:Owner`, `WS:Admin+` (Owner/Admin), `WS:Member+`, `PRJ:PM+` (PM/WS Admin/WS Owner), `PRJ:Member+` (Member/PM+), `PRJ:Viewer+` (Tất cả thành viên dự án).

### Nhóm 1: Xác thực & Hồ sơ cá nhân (`UC-01` – `UC-05`)
| Method | Endpoint | Quyền | Use Case | Mô tả |
| :--- | :--- | :--- | :---: | :--- |
| `POST` | `/auth/register` | `Public` | UC-01 | Đăng ký tài khoản mới, gửi email xác thực |
| `POST` | `/auth/verify-email` | `Public` | UC-01 | Kích hoạt tài khoản bằng token từ email |
| `POST` | `/auth/resend-verification` | `Public` | UC-01 | Gửi lại email kích hoạt |
| `POST` | `/auth/login` | `Public` | UC-02 | Đăng nhập, trả về `accessToken` + `refreshToken` |
| `POST` | `/auth/refresh` | `Public` | UC-02 | Cấp mới Access Token (Refresh Token Rotation) |
| `POST` | `/auth/logout` | `Auth` | UC-02 | Thu hồi Refresh Token hiện tại |
| `POST` | `/auth/forgot-password` | `Public` | UC-03 | Gửi email chứa token đặt lại mật khẩu |
| `POST` | `/auth/reset-password` | `Public` | UC-03 | Đặt lại mật khẩu mới bằng token |
| `GET` | `/users/me` | `Auth` | UC-04 | Lấy thông tin hồ sơ cá nhân & danh sách Workspace |
| `PUT` | `/users/me` | `Auth` | UC-04 | Cập nhật họ tên, chức danh, múi giờ |
| `POST` | `/users/me/avatar` | `Auth` | UC-04 | Tải lên ảnh đại diện (`multipart/form-data`) |
| `PUT` | `/users/me/password` | `Auth` | UC-05 | Đổi mật khẩu hiện tại |

### Nhóm 2: Không gian làm việc — Multi-Workspace (`UC-06` – `UC-10`)
| Method | Endpoint | Quyền | Use Case | Mô tả |
| :--- | :--- | :--- | :---: | :--- |
| `GET` | `/workspaces` | `Auth` | UC-10 | Danh sách các Workspace người dùng đang tham gia |
| `POST` | `/workspaces` | `Auth` | UC-06 | Tạo Workspace mới (tự gán `Workspace Owner`) |
| `GET` | `/workspaces/{workspaceId}` | `WS:Member+` | UC-07 | Xem chi tiết thông tin Workspace |
| `PUT` | `/workspaces/{workspaceId}` | `WS:Admin+` | UC-07 | Cập nhật tên, mô tả, logo Workspace |
| `POST` | `/workspaces/{workspaceId}/transfer-ownership` | `WS:Owner` | UC-08 | Chuyển nhượng quyền `Workspace Owner` (`BR-01`) |
| `DELETE` | `/workspaces/{workspaceId}` | `WS:Owner` | UC-08 | Xóa mềm Workspace |
| `GET` | `/workspaces/{workspaceId}/members` | `WS:Member+` | UC-09 | Danh sách thành viên & vai trò cấp Workspace |
| `PATCH` | `/workspaces/{workspaceId}/members/{userId}/role` | `WS:Admin+` | UC-09 | Đổi vai trò thành viên Workspace |
| `DELETE` | `/workspaces/{workspaceId}/members/{userId}` | `WS:Admin+` | UC-09 | Gỡ thành viên khỏi Workspace (`BR-10`) |
| `POST` | `/workspaces/{workspaceId}/invitations` | `WS:Admin+` | UC-09 | Gửi lời mời qua email (có thể kèm `projectId` & `projectRole`) |
| `GET` | `/workspaces/{workspaceId}/invitations` | `WS:Admin+` | UC-09 | Danh sách lời mời đang chờ / đã gửi |
| `DELETE` | `/workspaces/{workspaceId}/invitations/{invitationId}` | `WS:Admin+` | UC-09 | Thu hồi lời mời đang `Pending` |
| `GET` | `/invitations/{token}` | `Public` | UC-10 | Xem thông tin lời mời trước khi chấp nhận |
| `POST` | `/invitations/{token}/accept` | `Auth` | UC-10 | Chấp nhận lời mời gia nhập Workspace/Dự án |
| `POST` | `/invitations/{token}/decline` | `Auth` | UC-10 | Từ chối lời mời |

### Nhóm 3: Dự án, Phân quyền Dự án, Cột Kanban & Nhãn (`UC-11` – `UC-15`, `UC-21`, `UC-27`)
| Method | Endpoint | Quyền | Use Case | Mô tả |
| :--- | :--- | :--- | :---: | :--- |
| `GET` | `/workspaces/{workspaceId}/projects` | `WS:Member+` | UC-14 | Danh sách dự án mà người dùng có quyền xem |
| `POST` | `/workspaces/{workspaceId}/projects` | `WS:Admin+` | UC-11 | Tạo dự án mới (tự khởi tạo 4 cột Kanban chuẩn) |
| `GET` | `/projects/{projectId}` | `PRJ:Viewer+` | UC-14 | Chi tiết dự án + tóm tắt Active Sprint |
| `PUT` | `/projects/{projectId}` | `PRJ:PM+` | UC-12 | Cập nhật thông tin, ngày dự kiến, `DefaultSprintDays` |
| `POST` | `/projects/{projectId}/archive` | `PRJ:PM+` | UC-13 | Lưu trữ dự án -> chế độ chỉ đọc (`BR-14`) |
| `POST` | `/projects/{projectId}/restore` | `PRJ:PM+` | UC-13 | Khôi phục dự án từ `Archived` sang `Active` |
| `DELETE` | `/projects/{projectId}` | `WS:Admin+` | UC-13 | Xóa mềm dự án (`BR-13`) |
| `GET` | `/projects/{projectId}/members` | `PRJ:Viewer+` | UC-15 | Danh sách thành viên dự án & vai trò (`PM`/`Member`/`Viewer`) |
| `POST` | `/projects/{projectId}/members` | `PRJ:PM+` | UC-15 | Thêm thành viên Workspace vào dự án kèm vai trò |
| `PATCH` | `/projects/{projectId}/members/{userId}` | `PRJ:PM+` | UC-15 | Cập nhật vai trò thành viên trong dự án |
| `DELETE` | `/projects/{projectId}/members/{userId}` | `PRJ:PM+` | UC-15 | Gỡ thành viên dự án (Task chưa `Done` -> `Unassigned`, `BR-10`) |
| `GET` | `/projects/{projectId}/columns` | `PRJ:Viewer+` | UC-21 | Danh sách cột Kanban của dự án |
| `POST` | `/projects/{projectId}/columns` | `PRJ:PM+` | UC-21 | Thêm cột trung gian mới & đặt WIP limit |
| `PUT` | `/projects/{projectId}/columns/{columnId}` | `PRJ:PM+` | UC-21 | Sửa tên cột, màu, giới hạn WIP |
| `PATCH` | `/projects/{projectId}/columns/reorder` | `PRJ:PM+` | UC-21 | Sắp xếp lại thứ tự các cột Kanban |
| `DELETE` | `/projects/{projectId}/columns/{columnId}?targetColumnId=...` | `PRJ:PM+` | UC-21 | Xóa cột tùy chỉnh & chuyển Task sang cột đích (`BR-09`) |
| `GET` | `/projects/{projectId}/labels` | `PRJ:Viewer+` | UC-27 | Danh sách nhãn dự án |
| `POST` | `/projects/{projectId}/labels` | `PRJ:PM+` | UC-27 | Tạo nhãn mới |
| `PUT` / `DELETE` | `/projects/{projectId}/labels/{labelId}` | `PRJ:PM+` | UC-27 | Sửa / Xóa nhãn |

### Nhóm 4: Scrum — Product Backlog & Sprint Lifecycle (`UC-16` – `UC-20`)
| Method | Endpoint | Quyền | Use Case | Mô tả |
| :--- | :--- | :--- | :---: | :--- |
| `GET` | `/projects/{projectId}/backlog` | `PRJ:Viewer+` | UC-16 | Lấy Product Backlog (sắp theo `BacklogRank`) + danh sách Sprint `Planned`/`Active` |
| `PATCH` | `/projects/{projectId}/backlog/reorder` | `PRJ:PM+` | UC-16 | Kéo-thả sắp xếp thứ tự ưu tiên `BacklogRank` |
| `GET` | `/projects/{projectId}/sprints` | `PRJ:Viewer+` | UC-17 | Danh sách toàn bộ Sprint (`Planned`, `Active`, `Completed`) |
| `POST` | `/projects/{projectId}/sprints` | `PRJ:PM+` | UC-17 | Tạo Sprint mới ở trạng thái `Planned` |
| `PUT` | `/sprints/{sprintId}` | `PRJ:PM+` | UC-17 | Cập nhật tên, `Goal`, `StartDate`, `EndDate` của Sprint chưa đóng |
| `DELETE` | `/sprints/{sprintId}` | `PRJ:PM+` | UC-17 | Xóa Sprint `Planned` (đẩy các Task trong đó về Backlog) |
| `POST` | `/sprints/{sprintId}/tasks` | `PRJ:PM+` | UC-18 | Đưa 1 hoặc nhiều Task từ Backlog vào Sprint (`Sprint Planning`) |
| `DELETE` | `/sprints/{sprintId}/tasks/{taskId}` | `PRJ:PM+` | UC-18 | Rút Task khỏi Sprint trả về Product Backlog |
| `POST` | `/sprints/{sprintId}/start` | `PRJ:PM+` | UC-19 | Kích hoạt Sprint -> `Active` (`BR-05`), chốt `CommittedPoints` & đẩy lên Kanban |
| `GET` | `/sprints/{sprintId}/completion-preview` | `PRJ:PM+` | UC-20 | Xem trước số Task `Done` và Task chưa hoàn thành trước khi đóng |
| `POST` | `/sprints/{sprintId}/complete` | `PRJ:PM+` | UC-20 | Hoàn tất Sprint, khóa Task `Done`/`TimeLogs` & Carry-over Task tồn (`BR-06`) |

### Nhóm 5: Kanban Board, Công việc, Cổng Kiểm duyệt & Subtasks (`UC-22` – `UC-27`)
| Method | Endpoint | Quyền | Use Case | Mô tả |
| :--- | :--- | :--- | :---: | :--- |
| `GET` | `/projects/{projectId}/board` | `PRJ:Viewer+` | UC-22 | Lấy dữ liệu bảng Kanban của Active Sprint (cột + thẻ Task + lọc) |
| `GET` | `/projects/{projectId}/tasks` | `PRJ:Viewer+` | UC-22, UC-38 | Lấy danh sách Task theo List / Calendar view kèm bộ lọc đa tiêu chí |
| `POST` | `/projects/{projectId}/tasks` | `PRJ:Member+` | UC-23 | Tạo Task mới (vào Backlog hoặc Sprint), tự sinh `TaskCode` |
| `GET` | `/tasks/{taskId}` | `PRJ:Viewer+` | UC-22 | Chi tiết đầy đủ Task (Subtasks, Labels, Dependencies, Reviews, TimeLogs) |
| `PUT` | `/tasks/{taskId}` | `PRJ:Member+` | UC-24 | Cập nhật chi tiết Task (kiểm tra `RowVersion` & `IsLocked`) |
| `PATCH` | `/tasks/{taskId}/assignee` | `PRJ:Member+` | UC-23 | Phân công / đổi Assignee (kiểm tra `BR-02`) |
| `DELETE` | `/tasks/{taskId}` | `PRJ:PM+` | UC-24 | Xóa mềm Task (`BR-13`) |
| `PATCH` | `/tasks/{taskId}/move` | `PRJ:Member+` | UC-25 | Kéo-thả chuyển cột (`ToDo`/`InProgress`/`Blocked`/`InReview`) & cập nhật `BoardOrder` (chặn kéo thẳng `Done` theo `BR-04`) |
| `POST` | `/tasks/{taskId}/submit-review` | `PRJ:Member+` | UC-25 | Nộp duyệt -> chuyển sang `In Review`, tạo bản ghi `TaskReviews(Pending)` & gọi SignalR báo PM |
| `POST` | `/tasks/{taskId}/review/approve` | **`PRJ:PM+`** | **UC-26** | **PM duyệt hoàn thành** (`In Review` -> `Done`, lưu `CompletedAt`, cập nhật Burn-down) |
| `POST` | `/tasks/{taskId}/review/reject` | **`PRJ:PM+`** | **UC-26** | **PM từ chối** (`In Review` -> `In Progress`, bắt buộc `reviewNote`, tăng `ReopenCount`) |
| `POST` | `/tasks/{taskId}/reopen` | **`PRJ:PM+`** | **UC-26** | Mở lại Task từ `Done` -> `In Progress` (chỉ khi Sprint chưa `Completed`) |
| `GET` | `/tasks/{taskId}/reviews` | `PRJ:Viewer+` | UC-26 | Xem toàn bộ lịch sử các vòng kiểm duyệt của Task |
| `POST` | `/tasks/{taskId}/subtasks` | `PRJ:Member+` | UC-27 | Thêm Subtask vào Task |
| `PATCH` | `/tasks/{taskId}/subtasks/{subtaskId}` | `PRJ:Member+` | UC-27 | Sửa nội dung / đánh dấu hoàn thành Subtask |
| `DELETE` | `/tasks/{taskId}/subtasks/{subtaskId}` | `PRJ:Member+` | UC-27 | Xóa Subtask |
| `POST` / `DELETE` | `/tasks/{taskId}/dependencies` | `PRJ:Member+` | UC-24 | Thêm / gỡ quan hệ phụ thuộc giữa các Task |

### Nhóm 6: Ghi nhận Thời gian làm việc — Time Tracking (`UC-28` – `UC-30`)
| Method | Endpoint | Quyền | Use Case | Mô tả |
| :--- | :--- | :--- | :---: | :--- |
| `GET` | `/timers/active` | `Auth` | UC-28 | Lấy trạng thái Work Timer đang chạy (nếu có) của người dùng hiện tại |
| `POST` | `/timers/start` | `PRJ:Member+` | UC-28 | Bật Work Timer cho `taskId` (hỗ trợ `forceSwitch: true` để tự chốt Timer cũ theo `BR-07`) |
| `POST` | `/timers/pause` | `Auth` | UC-28 | Tạm dừng Work Timer đang chạy |
| `POST` | `/timers/resume` | `Auth` | UC-28 | Tiếp tục chạy Work Timer đang tạm dừng |
| `POST` | `/timers/stop` | `Auth` | UC-28 | Dừng Timer, tự động tạo `TimeLog(Source=WorkTimer)` & cộng `TotalLoggedMinutes` |
| `DELETE` | `/timers/discard` | `Auth` | UC-28 | Hủy phiên bấm giờ nháp không lưu |
| `GET` | `/tasks/{taskId}/time-logs` | `PRJ:Viewer+` | UC-29 | Danh sách nhật ký thời gian của một Task |
| `POST` | `/tasks/{taskId}/time-logs` | `PRJ:Member+` | UC-29 | Ghi nhận giờ làm thủ công (`Manual TimeLog`) |
| `PUT` / `DELETE` | `/time-logs/{timeLogId}` | `PRJ:Member+` | UC-29 | Sửa / Xóa TimeLog của chính mình (chặn nếu `IsLocked = true`, `BR-06`, `BR-07`) |
| `GET` | `/projects/{projectId}/timesheet` | `PRJ:Viewer+` | UC-30 | Báo cáo Timesheet theo thành viên, Sprint, khoảng ngày & so sánh Estimate vs Actual |

### Nhóm 7: Cộng tác — Comments, Attachments & Activity Logs (`UC-31` – `UC-33`)
| Method | Endpoint | Quyền | Use Case | Mô tả |
| :--- | :--- | :--- | :---: | :--- |
| `GET` | `/tasks/{taskId}/comments` | `PRJ:Viewer+` | UC-31 | Lấy danh sách bình luận theo dạng thread (phân trang) |
| `POST` | `/tasks/{taskId}/comments` | `PRJ:Viewer+` | UC-31 | Tạo bình luận mới (parse `@mention`, lưu `CommentMentions`, phát SignalR) |
| `PUT` / `DELETE` | `/comments/{commentId}` | `Author / PM` | UC-31 | Sửa / Xóa mềm bình luận |
| `GET` | `/tasks/{taskId}/attachments` | `PRJ:Viewer+` | UC-32 | Danh sách tệp đính kèm của Task |
| `POST` | `/tasks/{taskId}/attachments` | `PRJ:Member+` | UC-32 | Upload tệp (`multipart/form-data`, kiểm tra whitelist & <= 20MB theo `BR-11`) |
| `GET` | `/attachments/{attachmentId}/download` | `PRJ:Viewer+` | UC-32 | Tải xuống tệp đính kèm (có kiểm tra quyền dự án) |
| `DELETE` | `/attachments/{attachmentId}` | `Uploader / PM` | UC-32 | Xóa tệp đính kèm |
| `GET` | `/tasks/{taskId}/activities` | `PRJ:Viewer+` | UC-33 | Lịch sử hoạt động của Task |
| `GET` | `/projects/{projectId}/activities` | `PRJ:Viewer+` | UC-33 | Luồng hoạt động tổng hợp của Dự án |

### Nhóm 8: Thông báo & Cấu hình Thông báo (`UC-35` – `UC-36`)
| Method | Endpoint | Quyền | Use Case | Mô tả |
| :--- | :--- | :--- | :---: | :--- |
| `GET` | `/notifications` | `Auth` | UC-35 | Lấy danh sách thông báo phân trang (`?unreadOnly=true`) + tổng số chưa đọc |
| `PATCH` | `/notifications/{notificationId}/read` | `Auth` | UC-35 | Đánh dấu 1 thông báo đã đọc |
| `PATCH` | `/notifications/read-all` | `Auth` | UC-35 | Đánh dấu toàn bộ thông báo đã đọc |
| `GET` | `/notifications/preferences` | `Auth` | UC-36 | Lấy cấu hình nhận thông báo In-app / Email |
| `PUT` | `/notifications/preferences` | `Auth` | UC-36 | Cập nhật cấu hình nhận thông báo theo từng `EventType` |

### Nhóm 9: Tìm kiếm, Việc của tôi & Báo cáo Agile (`UC-38` – `UC-39`)
| Method | Endpoint | Quyền | Use Case | Mô tả |
| :--- | :--- | :--- | :---: | :--- |
| `GET` | `/me/tasks` | `Auth` | UC-38 | Tổng hợp toàn bộ "Việc của tôi" xuyên suốt các Workspace/Dự án |
| `GET` | `/workspaces/{workspaceId}/search?q=...` | `WS:Member+` | UC-38 | Tìm kiếm nhanh toàn cục (Dự án, Mã Task, Tiêu đề, Bình luận) |
| `GET` | `/projects/{projectId}/reports/overview` | `PRJ:Viewer+` | UC-39 | KPI tổng quan: phân bố trạng thái, quá hạn, tỷ lệ duyệt/từ chối (`Reopen Rate`) |
| `GET` | `/projects/{projectId}/reports/burndown?sprintId=...` | `PRJ:Viewer+` | UC-39 | Dữ liệu biểu đồ **Sprint Burn-down** từ `SprintDailySnapshots` (đường lý tưởng vs thực tế) |
| `GET` | `/projects/{projectId}/reports/velocity` | `PRJ:Viewer+` | UC-39 | Dữ liệu biểu đồ **Team Velocity** qua các Sprint đã `Completed` |
| `GET` | `/projects/{projectId}/reports/workload` | `PRJ:Viewer+` | UC-39 | Phân bổ khối lượng (số Task, `Story Points`, `Estimate` vs `Logged Hours`) theo thành viên |
| `GET` | `/projects/{projectId}/reports/export?format=xlsx` | `PRJ:PM+` | UC-39 | Xuất báo cáo dự án & Timesheet (`xlsx` / `csv` / `pdf`) |

### Nhóm 10: Quản trị Hệ thống (`UC-40` – `UC-42`)
| Method | Endpoint | Quyền | Use Case | Mô tả |
| :--- | :--- | :--- | :---: | :--- |
| `GET` | `/admin/dashboard` | `SysAdmin` | UC-41 | Thống kê tổng quan toàn hệ thống (Users, Workspaces, Projects, Storage) |
| `GET` | `/admin/users` | `SysAdmin` | UC-40 | Tìm kiếm, lọc danh sách người dùng toàn hệ thống |
| `PATCH` | `/admin/users/{userId}/status` | `SysAdmin` | UC-40 | Khóa (`Suspended`) / Mở khóa (`Active`); khi khóa -> thu hồi RefreshToken & gửi SignalR `ForceLogout` |
| `GET` | `/admin/workspaces` | `SysAdmin` | UC-41 | Giám sát danh sách Workspace toàn hệ thống |
| `GET` | `/admin/audit-logs` | `SysAdmin` | UC-42 | Tra cứu `SystemAuditLogs` theo thời gian, hành động, người dùng, IP |

---

### Mẫu Payload JSON cho các Endpoint Trọng tâm

#### 1. Di chuyển Task trên Kanban (`PATCH /api/v1/tasks/{taskId}/move`)
```json
// Request
{
  "targetColumnId": "9c62f5a1-4b2c-411f-9a8d-5d6e1002b111",
  "newBoardOrder": 2500.500000,
  "rowVersion": "AAAAAAAAB9E="
}

// Response 200 OK
{
  "success": true,
  "data": {
    "taskId": "3f2a11c0-...",
    "columnId": "9c62f5a1-...",
    "status": "InReview",
    "boardOrder": 2500.500000,
    "rowVersion": "AAAAAAAAB9M="
  }
}
```

#### 2. PM Từ chối kết quả kiểm duyệt (`POST /api/v1/tasks/{taskId}/review/reject`)
```json
// Request
{
  "reviewNote": "API chưa xử lý case trùng Email không phân biệt chữ hoa/thường và thiếu unit test cho BR-04.",
  "rowVersion": "AAAAAAAAB9M="
}
```

#### 3. Hoàn tất Sprint & Chuyển tiếp Task tồn (`POST /api/v1/sprints/{sprintId}/complete`)
```json
// Request
{
  "carryOverAction": "MoveToSprint", // "MoveToBacklog" | "MoveToSprint" | "CreateNewSprint"
  "targetSprintId": "a771b220-...",  // Bắt buộc khi MoveToSprint
  "newSprint": null                  // Điền { name, goal, startDate, endDate } nếu CreateNewSprint
}
```

#### 4. Bật Work Timer với xử lý Timer đang chạy (`POST /api/v1/timers/start`)
```json
// Request
{
  "taskId": "3f2a11c0-...",
  "note": "Triển khai FluentValidation cho SprintService",
  "forceSwitch": true // false -> trả 409 ERR_TIMER_ALREADY_RUNNING nếu đang có Timer cũ
}
```

---

## 3. Đặc tả SignalR Hubs & Realtime Events

Hệ thống tách thành **2 SignalR Hubs** để cô lập phạm vi broadcast và bảo mật kết nối WebSocket:

| Hub Endpoint | Nhiệm vụ | Cách nhóm kết nối (Groups) |
| :--- | :--- | :--- |
| **`/hubs/project-board`** (`ProjectBoardHub`) | Đồng bộ bảng Kanban, Backlog, Sprint, kiểm duyệt Task, bình luận, trạng thái Online/Typing theo ngữ cảnh Dự án. | `project:{projectId}` (mở bảng) và `task:{taskId}` (mở modal chi tiết Task) |
| **`/hubs/notifications`** (`NotificationHub`) | Đẩy thông báo cá nhân tức thời, cập nhật badge chưa đọc, đồng bộ Work Timer đa tab và lệnh `ForceLogout`. | Tự động gắn theo `Context.UserIdentifier` (`user:{userId}`) |

> [!NOTE]
> **Xác thực SignalR trên trình duyệt**: Vì chuẩn WebSocket API không cho phép gắn custom HTTP Header `Authorization`, cấu hình `JwtBearerEvents.OnMessageReceived` trong ASP.NET Core 8 để đọc token từ query string `?access_token=...` chỉ cho các đường dẫn bắt đầu bằng `/hubs/`.

### 3.1. Phương thức Client gọi lên Server (`ProjectBoardHub`)

| Method Name | Tham số | Kiểm tra bảo mật & Xử lý |
| :--- | :--- | :--- |
| `JoinProjectBoard` | `(Guid projectId)` | Kiểm tra `ProjectMembers` (hoặc Workspace Public); thêm connection vào `project:{projectId}`, cập nhật Presence và phát `UserPresenceChanged`. |
| `LeaveProjectBoard` | `(Guid projectId)` | Rời group `project:{projectId}`, cập nhật Presence. |
| `JoinTaskDetail` | `(Guid taskId)` | Kiểm tra quyền xem dự án của Task; thêm vào `task:{taskId}` để nhận bình luận & typing indicator. |
| `LeaveTaskDetail` | `(Guid taskId)` | Rời group `task:{taskId}`. |
| `SendTypingIndicator` | `(Guid taskId, bool isTyping)` | Phát `UserTyping` cho các client khác trong `task:{taskId}` (`Clients.OthersInGroup`). |

### 3.2. Danh sách Sự kiện Server đẩy xuống Client (Server → Client Events)

#### A. Sự kiện trên `ProjectBoardHub`
| Event Name | Group nhận | Payload chính | Hành động UI |
| :--- | :--- | :--- | :--- |
| `TaskCreated` | `project:{projectId}` | `{ taskSummary, sprintId, columnId, actor }` | Chèn thẻ Task mới vào Backlog hoặc Kanban. |
| `TaskUpdated` | `project:{projectId}` | `{ taskId, changedFields, rowVersion, actor }` | Cập nhật tiêu đề, Assignee, Priority, `TotalLoggedMinutes`. |
| `TaskMoved` | `project:{projectId}` | `{ taskId, fromColumnId, toColumnId, newStatus, newBoardOrder, rowVersion, actor }` | Di chuyển thẻ mượt sang cột đích trên màn hình mọi thành viên. |
| `TaskDeleted` | `project:{projectId}` | `{ taskId, actor }` | Xóa thẻ khỏi Board / Backlog. |
| `TaskSubmittedForReview` | `project:{projectId}` | `{ taskId, taskCode, reviewId, submittedBy, submittedAt, rowVersion }` | Chuyển thẻ sang cột `In Review`, hiện huy hiệu *"Chờ PM duyệt"*. |
| `TaskApproved` | `project:{projectId}` | `{ taskId, taskCode, reviewedBy, completedAt, sprintProgress, rowVersion }` | Chuyển thẻ sang `Done`, cập nhật thanh tiến độ Sprint. |
| `TaskRejected` | `project:{projectId}` | `{ taskId, taskCode, reviewedBy, reviewNote, reopenCount, rowVersion }` | Trả thẻ về `In Progress`, hiển thị cảnh báo lý do từ chối. |
| `TaskReopened` | `project:{projectId}` | `{ taskId, reopenedBy, rowVersion }` | Chuyển thẻ từ `Done` về `In Progress`. |
| `SprintStarted` | `project:{projectId}` | `{ sprintId, sprintName, committedPoints }` | Tải lại Active Sprint Kanban Board cho cả nhóm. |
| `SprintCompleted` | `project:{projectId}` | `{ sprintId, completedPoints, carriedOverTaskIds, target }` | Đóng bảng Sprint cũ, hiển thị thông báo tổng kết Sprint. |
| `BacklogReordered` | `project:{projectId}` | `{ taskId, newBacklogRank }` | Cập nhật thứ tự ưu tiên trên màn hình Backlog. |
| `ColumnUpdated` | `project:{projectId}` | `{ action, columns }` | Đồng bộ khi PM thêm/sửa/sắp xếp cột Kanban. |
| `CommentAdded` | `task:{taskId}` | `{ comment, mentions }` | Chèn bình luận mới ngay lập tức vào khung thảo luận. |
| `CommentUpdated` / `CommentDeleted` | `task:{taskId}` | `{ commentId, content?, updatedAt }` | Cập nhật hoặc ẩn bình luận theo thời gian thực. |
| `AttachmentAdded` | `task:{taskId}` | `{ attachment }` | Hiển thị ngay tệp minh chứng vừa tải lên. |
| `UserPresenceChanged` | `project:{projectId}` | `{ onlineUsers: [{ userId, fullName, avatarUrl }] }` | Hiển thị avatar các thành viên đang cùng xem bảng dự án. |
| `UserTyping` | `task:{taskId}` | `{ userId, fullName, isTyping }` | Hiển thị *"Nguyễn Văn A đang nhập bình luận..."*. |

#### B. Sự kiện trên `NotificationHub`
| Event Name | Đích nhận | Payload chính | Hành động UI |
| :--- | :--- | :--- | :--- |
| `NotificationReceived` | `user:{userId}` | `{ notification, unreadCount }` | Bật toast notification + tăng số badge trên icon chuông. |
| `UnreadCountUpdated` | `user:{userId}` | `{ unreadCount }` | Đồng bộ badge chưa đọc giữa nhiều tab đang mở. |
| `TimerStateSynced` | `user:{userId}` | `{ state: "Running"|"Paused"|"Stopped", activeTimer? }` | Đồng bộ đồng hồ Work Timer tức thì trên mọi tab trình duyệt của cùng user. |
| `ForceLogout` | `user:{userId}` | `{ reason: "ACCOUNT_SUSPENDED" }` | Xóa token ở client và chuyển ngay về trang đăng nhập. |

### 3.3. Sơ đồ Trình tự Xử lý Kéo-Thả Đồng thời (Optimistic UI + Concurrency Rollback)

```mermaid
sequenceDiagram
    actor UserA as Member A
    actor UserB as Member B
    participant API as REST API (/tasks/move)
    participant DB as SQL Server (Tasks.RowVersion)
    participant Hub as ProjectBoardHub (SignalR)

    Note over UserA,UserB: Cả hai đang thấy Task ALG-12 với RowVersion = v1

    UserA->>API: PATCH /tasks/ALG-12/move (InProgress, rowVersion=v1)
    UserB->>API: PATCH /tasks/ALG-12/move (Blocked, rowVersion=v1)

    API->>DB: Update Task WHERE Id=ALG-12 AND RowVersion=v1 (User A)
    DB-->>API: 1 row affected -> RowVersion mới = v2
    API-->>UserA: 200 OK (rowVersion=v2)
    API->>Hub: Broadcast TaskMoved (InProgress, rowVersion=v2)
    Hub-->>UserB: Nhận TaskMoved (cập nhật v2)

    API->>DB: Update Task WHERE Id=ALG-12 AND RowVersion=v1 (User B)
    DB-->>API: 0 rows affected (DbUpdateConcurrencyException)
    API-->>UserB: 409 Conflict (ERR_CONCURRENCY_CONFLICT + dữ liệu v2 mới nhất)
    Note over UserB: Frontend rollback trạng thái kéo-thả & hiển thị dữ liệu v2
```

---

## 4. Kiến trúc Background Jobs (Scheduled Workers)

Sử dụng **Quartz.NET** hoặc **Hangfire** chạy tích hợp trong ASP.NET Core 8 để vận hành 4 tác vụ nền:

| Tên Job | Chu kỳ chạy | Nghiệp vụ thực hiện | Bảng tương tác |
| :--- | :--- | :--- | :--- |
| **`DeadlineReminderJob`** | Mỗi 30 phút | Quét Task chưa `Done`/`Cancelled` sắp đến hạn (`<= 24h`) hoặc vừa quá hạn (`Overdue`); kiểm tra không gửi lặp; tạo `Notifications`, đẩy `NotificationHub` và gửi Email theo `NotificationPreferences`. | `Tasks`, `Notifications`, `NotificationPreferences` |
| **`SprintDailySnapshotJob`** | `00:05 UTC` hàng ngày | Quét mọi Sprint `Status = Active`, tổng hợp `RemainingPoints`, `CompletedPoints`, `RemainingTasks`, `RemainingEstimateHours` ghi vào `SprintDailySnapshots` phục vụ Burn-down Chart; nhắc PM nếu Sprint còn `< 24h`. | `Sprints`, `Tasks`, `SprintDailySnapshots`, `Notifications` |
| **`AbandonedTimerGuardJob`** | Mỗi 30 phút | Tìm các `ActiveTimers` chưa Pause mà thời gian chạy liên tục `> 12 giờ`; tự động cập nhật `IsPaused = 1`, `AutoPausedBySystem = 1`, đồng bộ `TimerStateSynced` và gửi thông báo nhắc xác nhận. | `ActiveTimers`, `Notifications` |
| **`TokenAndInvitationCleanupJob`** | `02:00 UTC` hàng ngày | Cập nhật `WorkspaceInvitations` quá `ExpiresAt` sang `Expired`; xóa các `RefreshTokens` và `UserVerificationTokens` đã hết hạn quá 30 ngày. | `WorkspaceInvitations`, `RefreshTokens`, `UserVerificationTokens` |

---

## 5. Bộ Thư viện Đề xuất cho Project ASP.NET Core 8 (`Aligno.csproj`)

| Hạng mục | NuGet Package đề xuất | Mục đích |
| :--- | :--- | :--- |
| ORM & Database | `Microsoft.EntityFrameworkCore.SqlServer`, `Microsoft.EntityFrameworkCore.Tools` | Kết nối SQL Server & Migrations |
| Xác thực JWT | `Microsoft.AspNetCore.Authentication.JwtBearer`, `BCrypt.Net-Next` | JWT Bearer (HTTP + SignalR) & Hash mật khẩu |
| Validation | `FluentValidation.AspNetCore` | Kiểm tra hợp lệ Request DTOs sạch sẽ |
| Realtime | `Microsoft.AspNetCore.SignalR` *(tích hợp sẵn trong .NET 8)* | WebSocket Hubs (`ProjectBoardHub`, `NotificationHub`) |
| Background Jobs | `Quartz.Extensions.Hosting` *(hoặc `Hangfire.AspNetCore`)* | Chạy 4 Scheduled Jobs tự động |
| Gửi Email | `MailKit` | Gửi email SMTP xác thực, mời thành viên, nhắc hạn |
| Xuất báo cáo | `ClosedXML` (Excel), `QuestPDF` (PDF) | Xuất báo cáo dự án & Timesheet (`UC-39`) |
| Logging | `Serilog.AspNetCore` | Structured logging chuẩn Production |
