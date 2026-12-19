# Thiết kế Kiến trúc Dự án Full-Stack (Frontend & Backend) — Aligno

Tài liệu này là bản thiết kế kiến trúc tổng thể để xây dựng **cả Frontend và Backend** trong cùng một project `.NET 10` tại [Aligno.csproj](file:///c:/FILEDIHOC/126/LTWNC/Aligno/Aligno.csproj), chạy toàn bộ hệ thống chỉ với **01 lệnh `dotnet run`**, không yêu cầu cài đặt Node.js.

> [!IMPORTANT]
> **Tech Stack Đã Chốt:**
> - **Backend**: ASP.NET Core 10 (`net10.0`), Entity Framework Core 10, SQL Server LocalDB (`(localdb)\MSSQLLocalDB` → `AlignoDb`), JWT Bearer + Refresh Token, BCrypt, ASP.NET Core SignalR, Background Services (`IHostedService`).
> - **Frontend**: Modern Vanilla SPA phục vụ trực tiếp từ `wwwroot/` — **HTML5 Semantic + CSS3 Design System (Light/Dark Mode) + Modular ES6 JavaScript (`type="module"`) + SignalR JS Client + Chart.js**.
> - **Đồng bộ nguồn gốc (Same-Origin Hosting)**: Frontend, REST API (`/api/v1/*`), SignalR Hubs (`/hubs/*`) và Swagger (`/swagger`) chạy cùng host/port — loại bỏ hoàn toàn lỗi CORS và đơn giản hóa triển khai.

---

## 1. Sơ đồ Kiến trúc Full-Stack Tích hợp

```mermaid
flowchart TD
    subgraph Browser["Frontend SPA (Trình duyệt — phục vụ từ wwwroot/)"]
        ROUTER["SPA Router (Auth & Role Guards)"]
        STORE["Central Reactive Store (Pub/Sub State)"]
        VIEWS["10 UI Views (Kanban, Backlog/Sprint, Task Modal, Reports, Timesheet, Admin)"]
        API_JS["ApiClient (Fetch + Auto Refresh JWT + ProblemDetails Handler)"]
        SR_JS["RealtimeManager (SignalR Auto-Reconnect + Multi-Tab Timer Sync)"]
    end

    subgraph Host["ASP.NET Core 10 Unified Host (Aligno.csproj)"]
        STATIC["Static Files + SPA Fallback (wwwroot/index.html)"]
        MW["Middleware Pipeline (ExceptionHandler, JWT Auth, ActiveUserCheck)"]
        RBAC["3-Tier Contextual RBAC Service (System / Workspace / Project / Archived)"]
        CTRL["10 REST API Controllers (/api/v1/...)"]
        HUBS["2 SignalR Hubs (/hubs/project-board & /hubs/notifications)"]
        SVC["Application Domain Services (Scrumban, Mandatory Review, TimeTracking...)"]
        BG["4 Background Workers (Deadline, Burn-down Snapshot, Timer Guard, Cleanup)"]
        INFRA["Infrastructure (EF Core 10, LocalFileStorage, EmailService, DbSeeder)"]
    end

    DB[("SQL Server LocalDB: AlignoDb (26 Bảng)")]
    FS[("Local Storage: App_Data/uploads/")]
    SMTP["SMTP / Dev Email Logger"]

    ROUTER --> VIEWS
    VIEWS <--> STORE
    VIEWS --> API_JS
    SR_JS --> STORE

    Browser -- "GET / , /css/* , /js/*" --> STATIC
    API_JS -- "REST JSON /api/v1/*" --> MW
    SR_JS <-- "WebSocket /hubs/*?access_token=" --> MW

    MW --> RBAC
    RBAC --> CTRL
    RBAC --> HUBS
    CTRL --> SVC
    HUBS --> SVC
    SVC --> INFRA
    SVC -. "Broadcast Realtime" .-> HUBS
    BG --> INFRA
    BG -. "Push Reminders" .-> HUBS
    INFRA --> DB
    INFRA --> FS
    INFRA --> SMTP
```

---

## 2. Cấu trúc Thư mục Dự án Full-Stack (`c:\FILEDIHOC\126\LTWNC\Aligno`)

Dự án áp dụng **Clean Modular Architecture** (tách rõ ranh giới `Domain` → `Application` → `Infrastructure` → `Controllers` → `wwwroot`) ngay trong một project để tối ưu tốc độ build, dễ điều hướng trong Visual Studio/IDE và sạch sẽ về kiến trúc:

```text
Aligno/
├── Aligno.csproj                          # net10.0 + EF Core 10 + JWT + BCrypt + Swagger
├── Program.cs                             # DI Registration, Middleware & Hosting Pipeline
├── appsettings.json                       # LocalDB ConnectionString, JWT, Upload & SMTP config
├── docs/                                  # Tài liệu phân tích, ERD, kiến trúc & API
├── App_Data/
│   └── uploads/                           # Lưu tệp đính kèm theo cấu trúc {projectId}/{taskId}/{guid}.ext
│
├── Domain/                                # [Tầng 1 - Backend Core] Không phụ thuộc hạ tầng
│   ├── Enums/                             # SystemRole, WorkspaceRole, ProjectRole, TaskStatus, SprintStatus...
│   ├── Entities/                          # 26 Entity chuẩn 3NF khớp Database Schema
│   └── Exceptions/                        # DomainException, ForbiddenException, ConflictException, NotFoundException
│
├── Application/                           # [Tầng 2 - Nghiệp vụ & Hợp đồng]
│   ├── Common/                            # ApiResponse<T>, PagedResult<T>, ErrorCodes, CurrentUser
│   ├── Interfaces/                        # IPermissionService, IRealtimeNotifier, IFileStorage, IEmailService
│   └── DTOs/                              # Request/Response DTOs chia theo 10 phân hệ
│       ├── Auth/
│       ├── Workspaces/
│       ├── Projects/
│       ├── Sprints/
│       ├── Tasks/                         # Bao gồm MoveTaskDto, RejectReviewDto, SubtaskDto
│       ├── TimeTracking/                  # StartTimerDto, TimeLogDto, TimesheetDto
│       ├── Collaboration/
│       ├── Notifications/
│       ├── Reports/
│       └── Admin/
│
├── Infrastructure/                        # [Tầng 3 - Triển khai Kỹ thuật]
│   ├── Persistence/
│   │   ├── AlignoDbContext.cs             # 26 DbSet + Global Soft-Delete Query Filters
│   │   ├── Configurations/                # Fluent API (Check Constraints, Filtered Indexes, RowVersion)
│   │   ├── Migrations/                    # EF Core Migrations (InitialCreate...)
│   │   └── DbSeeder.cs                    # Seed sẵn 5 tài khoản vai trò + Workspace + Project ALG + Sprint + Data
│   ├── Security/
│   │   ├── JwtTokenService.cs             # Access Token + Refresh Token Rotation
│   │   └── PermissionService.cs           # Kiểm tra RBAC 3 tầng + Archived Lock (BR-14)
│   ├── Realtime/
│   │   ├── ProjectBoardHub.cs             # /hubs/project-board (Kanban, Review, Comments, Presence, Typing)
│   │   ├── NotificationHub.cs             # /hubs/notifications (Notifications, Multi-tab Timer, ForceLogout)
│   │   ├── PresenceTracker.cs             # Theo dõi thành viên đang online theo từng Project
│   │   └── SignalRNotifier.cs             # Service gửi event từ REST Controllers ra Hubs
│   ├── Services/                          # Nghiệp vụ Backend (TaskService, SprintService, TimerService...)
│   ├── Storage/
│   │   └── LocalFileStorageService.cs     # Kiểm tra whitelist, giới hạn 20MB (BR-11), chống Path Traversal
│   ├── Email/
│   │   └── EmailService.cs                # Hỗ trợ SMTP thật hoặc Dev Console Logger mặc định
│   └── BackgroundJobs/
│       ├── DeadlineReminderWorker.cs      # Quét sắp đến hạn / quá hạn (mỗi 30 phút)
│       ├── SprintDailySnapshotWorker.cs   # Chụp Burn-down snapshot hàng ngày
│       ├── AbandonedTimerGuardWorker.cs   # Tự tạm dừng Work Timer chạy quá 12h
│       └── TokenCleanupWorker.cs          # Dọn lời mời & RefreshToken hết hạn
│
├── Controllers/                           # [Tầng 4 - Presentation REST API /api/v1/*]
│   ├── AuthController.cs
│   ├── UsersController.cs
│   ├── WorkspacesController.cs
│   ├── InvitationsController.cs
│   ├── ProjectsController.cs
│   ├── SprintsController.cs
│   ├── TasksController.cs                 # Kanban Move + Submit Review + Approve/Reject/Reopen + Subtasks
│   ├── TimeTrackingController.cs          # Active Work Timer + Manual TimeLogs + Timesheet
│   ├── CollaborationController.cs         # Comments + @mentions + Attachments + ActivityLogs
│   ├── NotificationsController.cs
│   ├── ReportsController.cs               # Burn-down, Velocity, Workload, CSV Export
│   └── AdminController.cs                 # Dashboard, User Lock + ForceLogout, AuditLogs
│
├── Middlewares/
│   ├── GlobalExceptionMiddleware.cs       # Bắt Exception -> RFC 7807 ProblemDetails + errorCode
│   └── ActiveUserCheckMiddleware.cs       # Chặn tức thì tài khoản vừa bị Admin Suspended
│
└── wwwroot/                               # [Frontend Modern SPA — HTML5 + CSS3 + ES6 Modules]
    ├── index.html                         # Entry shell duy nhất (nạp CSS, Chart.js, SignalR, app.js)
    ├── css/
    │   ├── tokens.css                     # Design Tokens (Light/Dark Theme, Typography, Spacing, Shadows)
    │   ├── base.css                       # Reset, Utility classes, Scrollbar, Accessibility focus rings
    │   ├── layout.css                     # App Shell (Sidebar, Topbar, Live Timer Bar, Presence, Drawer)
    │   └── components.css                 # Kanban Board, Cards, Modals (<dialog>), Badges, Tables, Charts
    └── js/
        ├── app.js                         # Bootstrap ứng dụng: khôi phục session, khởi tạo Router & SignalR
        ├── core/
        │   ├── api.js                     # Fetch client + Auto Refresh JWT + Unified Error Toast
        │   ├── store.js                   # Reactive Pub/Sub State Store
        │   ├── router.js                  # Hash SPA Router + Auth/Role Guards
        │   ├── realtime.js                # SignalR Dual-Hub Client + Auto Rejoin + Presence + Timer Sync
        │   └── utils.js                   # escapeHtml (XSS-safe), Date/TimeZone formatter, Duration helper
        ├── components/
        │   ├── shell.js                   # Sidebar (Workspace/Project switcher) + Topbar + Global Search
        │   ├── timerWidget.js             # Thanh đồng hồ Work Timer chạy giây thực tế trên Topbar
        │   ├── notificationBell.js        # Popover thông báo Realtime + đánh dấu đã đọc
        │   ├── taskModal.js               # Modal chi tiết Task (Subtasks, Review Approve/Reject, TimeLog, Comments, Files, Activity)
        │   ├── modal.js                   # Hệ thống hộp thoại dùng native HTML <dialog> + Toast notifications
        │   └── charts.js                  # Wrapper vẽ biểu đồ Burn-down, Velocity, Workload (Chart.js)
        └── views/
            ├── authView.js                # Đăng nhập, Đăng ký, Quên mật khẩu + Quick Demo Role Login
            ├── workspaceView.js           # Tổng quan Workspace, Danh sách Dự án, Tạo Dự án, Quản lý Thành viên/Lời mời
            ├── boardView.js               # Bảng Kanban Active Sprint (Drag & Drop + Optimistic UI + Mandatory Review UI)
            ├── backlogView.js             # Product Backlog, Sprint Planning, Start Sprint & Complete Sprint Carry-over Modal
            ├── listCalendarView.js        # Chế độ Danh sách lọc nâng cao & Lịch hạn chót (Calendar Grid)
            ├── timesheetView.js           # Bảng chấm công Time Tracking & so sánh Estimate vs Actual
            ├── reportsView.js             # Dashboard Agile (KPI, Burn-down, Velocity, Workload, Export CSV)
            ├── projectSettingsView.js     # Cấu hình Dự án, Phân quyền thành viên, Cột Kanban/WIP, Nhãn, Archive
            ├── myTasksView.js             # "Việc của tôi" xuyên suốt mọi Workspace/Dự án
            └── adminView.js               # System Admin Dashboard, Quản lý User (Khóa/Mở) & System Audit Logs
```

---

## 3. Kiến trúc Request Pipeline trên Backend (`Program.cs`)

Để **REST API**, **SignalR**, **Swagger** và **Frontend SPA** vận hành trơn tru trên cùng một host mà không xung đột định tuyến, thứ tự Middleware trong `Program.cs` được thiết kế chuẩn như sau:

```mermaid
flowchart LR
    M1["1. GlobalExceptionMiddleware"] --> M2["2. Swagger UI (Dev)"]
    M2 --> M3["3. DefaultFiles + StaticFiles (wwwroot/)"]
    M3 --> M4["4. Routing"]
    M4 --> M5["5. Authentication (JWT Header + SignalR Query)"]
    M5 --> M6["6. ActiveUserCheckMiddleware"]
    M6 --> M7["7. Authorization"]
    M7 --> M8["8. MapControllers (/api/v1) & MapHub (/hubs)"]
    M8 --> M9["9. SPA Fallback (chỉ non-/api & non-/hubs -> index.html)"]
```

> [!TIP]
> **Xử lý tránh lỗi SPA Fallback nuốt lỗi API**: Tuyệt đối không gọi `MapFallbackToFile("index.html")` bừa bãi cho đường dẫn `/api/*` hoặc `/hubs/*` — các đường dẫn `/api/*` không khớp route sẽ trả JSON `404 Not Found` (`ProblemDetails`), còn đường dẫn trình duyệt thông thường sẽ trả `wwwroot/index.html`.

---

## 4. Kiến trúc Frontend SPA Chi tiết

### 4.1. Luồng Dữ liệu Một Chiều & Đồng bộ Realtime

```mermaid
flowchart LR
    ACT["Thao tác người dùng (Kéo Kanban / Duyệt Task / Bật Timer)"] --> VIEW["View / Component"]
    VIEW -- "1. Optimistic Update (tùy chọn)" --> STORE["Central Store"]
    VIEW -- "2. REST API Call" --> API["ApiClient (JWT + Auto Refresh)"]
    API -- "3. HTTP Request" --> BE["ASP.NET Core 10 API"]
    BE -- "4a. HTTP Response (200 / 403 / 409)" --> API
    API -- "4b. Commit hoặc Rollback + Toast" --> STORE
    BE -- "5. SignalR Broadcast" --> HUB["RealtimeManager"]
    HUB -- "6. Cập nhật tức thì (mọi user / mọi tab)" --> STORE
    STORE -- "7. Notify Subscribers" --> VIEW
```

### 4.2. Sơ đồ Điều hướng & 10 Màn hình UI/UX (Sitemap)

```mermaid
flowchart TD
    AUTH["Auth Views (#/login, #/register, #/invite/:token)"] --> SHELL["App Shell (Sidebar + Topbar + Live Timer + Notifications)"]

    SHELL --> MYTASKS["Việc của tôi (#/my-tasks)"]
    SHELL --> WS["Workspace Hub (#/w/:wsId) — Dự án, Thành viên, Lời mời"]
    SHELL --> ADMIN["System Admin Console (#/admin) — Chỉ SysAdmin"]

    WS --> PRJ["Project Shell (#/p/:projectId)"]
    PRJ --> BOARD["Kanban Board (Active Sprint + Kéo thả + PM Review)"]
    PRJ --> BACKLOG["Backlog & Sprint Planning (Start / Complete Carry-over)"]
    PRJ --> LIST["Danh sách & Lịch (List / Calendar Filter)"]
    PRJ --> TIME["Timesheet & Estimate vs Actual"]
    PRJ --> REPORT["Báo cáo Agile (Burn-down, Velocity, Workload, Export)"]
    PRJ --> PSET["Cài đặt Dự án (Thành viên RBAC, Cột Kanban, Nhãn, Archive)"]

    BOARD -. "Click thẻ" .-> MODAL["Task Detail Modal (Subtasks, Review Gate, Timer, Files, Comments @mention, Activity)"]
    BACKLOG -. "Click item" .-> MODAL
    LIST -. "Click dòng" .-> MODAL
    MYTASKS -. "Click việc" .-> MODAL
```

### 4.3. Điểm nhấn Kỹ thuật Giao diện (UI/UX Craft)

1. **Quản lý vai trò trực quan (Role-Aware UI)**:
   - Giao diện tự động hiển thị badge vai trò của bạn trong dự án hiện tại (`PM`, `Member`, `Viewer`).
   - Với **`Team Member`**: khi kéo thẻ vào cột `Done` sẽ bị chặn trực quan (vùng thả báo biểu tượng khóa + gợi ý thả vào `In Review`); trong Task Detail hiện nút nổi bật **"Nộp kiểm duyệt (Submit Review)"**.
   - Với **`Project Manager`**: trên mọi thẻ thuộc cột `In Review` hiện thanh hành động nhanh **"Duyệt (`Approve`)"** (xanh lá) và **"Từ chối (`Reject`)"** (đỏ, bật modal bắt buộc nhập lý do).
   - Với **`Viewer`**: ẩn toàn bộ nút tạo/sửa/kéo-thả/bấm giờ, chỉ giữ góc nhìn đọc, biểu đồ và khung bình luận góp ý.
2. **Thanh Live Work Timer toàn cục trên Topbar**:
   - Đếm thời gian thực theo từng giây (`01:24:35`) ở bất kỳ màn hình nào, cho phép `Pause` / `Resume` / `Stop & Save TimeLog`.
   - Mở nhiều tab trình duyệt cùng lúc → thay đổi Timer ở tab A lập tức đồng bộ sang tab B qua sự kiện `TimerStateSynced` của `NotificationHub`.
3. **Trải nghiệm Demo & Kiểm thử 1-Click**:
   - Màn hình Đăng nhập hỗ trợ đăng nhập/đăng ký bình thường **và** cung cấp khay **"Tài khoản Demo theo Vai trò"** (1-click đăng nhập làm `System Admin`, `Workspace Owner`, `Project Manager`, `Team Member`, `Viewer`) giúp kiểm thử nhanh toàn bộ ma trận RBAC, mở 2 cửa sổ trình duyệt song song để test Realtime SignalR và quy trình `Member nộp In Review → PM Approve/Reject`.
4. **Chuẩn Web Hiện đại & An toàn**:
   - Dùng phần tử HTML5 native `<dialog>` cho các modal (hỗ trợ tự động `Esc`, `::backdrop`, focus trapping).
   - Hệ thống **Light Mode / Dark Mode** lưu trong `localStorage` qua CSS Custom Properties (`tokens.css`).
   - Mọi dữ liệu người dùng nhập (tiêu đề, bình luận, tên file, lý do từ chối) đều đi qua hàm `escapeHtml()` trước khi dựng DOM nhằm chống XSS tuyệt đối.

---

## 5. Lộ trình Triển khai Full-Stack (5 Giai đoạn)

Sau khi bạn phê duyệt thiết kế kiến trúc này, mình sẽ tiến hành triển khai trọn gói theo đúng thứ tự:

1. **Giai đoạn 1 — Khởi tạo .NET 10, Domain & Database LocalDB**:
   - Nâng [Aligno.csproj](file:///c:/FILEDIHOC/126/LTWNC/Aligno/Aligno.csproj) lên `net10.0`, cài gói NuGet cần thiết, dọn `WeatherForecast`.
   - Tạo đủ 26 Entity, Enums, `AlignoDbContext`, Fluent API Configurations (đủ Filtered Indexes cho `BR-05`, `UNIQUE(UserId)` cho `BR-07`, `RowVersion` cho `BR-08`, `CHECK` cho `BR-03`/`BR-04`/`BR-11`), chạy Migration tạo `AlignoDb` trên LocalDB và tạo `DbSeeder` với bộ dữ liệu mẫu tiếng Việt phong phú.
2. **Giai đoạn 2 — Hạ tầng Bảo mật, SignalR & Background Workers**:
   - Triển khai JWT Auth + Refresh Token, `PermissionService` (3-tier RBAC + Archived Guard), `GlobalExceptionMiddleware`, `ProjectBoardHub`, `NotificationHub`, `PresenceTracker`, `LocalFileStorageService`, `EmailService`, và 4 Background Workers.
3. **Giai đoạn 3 — Toàn bộ 10 Nhóm REST API Controllers (`/api/v1/*`)**:
   - Triển khai đầy đủ API cho Auth, Workspace/Invitations, Projects/Columns/Labels/Members, Backlog/Sprint Lifecycle (Start + Complete Carry-over), Kanban Tasks + Mandatory PM Review (`submit-review` / `approve` / `reject` / `reopen`) + Subtasks, Time Tracking (Timer + Manual TimeLogs + Timesheet), Collaboration (Comments/`@mention`/Attachments/Activities), Notifications, Agile Reports (Burn-down/Velocity/Workload/Export CSV), và System Admin.
4. **Giai đoạn 4 — Xây dựng Toàn bộ Frontend SPA trong `wwwroot/`**:
   - Xây dựng hệ thống CSS Design System (Light/Dark mode), Core JS (`api`, `store`, `router`, `realtime`, `utils`), các component tái sử dụng (`shell`, `timerWidget`, `notificationBell`, `taskModal`, `charts`) và đủ 10 Views tương tác đầy đủ.
5. **Giai đoạn 5 — Kiểm thử Tích hợp & Xác minh Trực tiếp**:
   - Build & chạy ứng dụng, kiểm tra tạo DB thành công trên LocalDB, kiểm thử các kịch bản nghiệp vụ quan trọng (Member bị chặn kéo thẳng `Done` `403`, luồng `In Review -> Reject -> Approve`, Work Timer, Complete Sprint Carry-over) và mở trình duyệt xác minh trực tiếp giao diện sống!
