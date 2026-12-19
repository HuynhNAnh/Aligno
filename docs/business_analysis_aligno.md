# Phân tích Nghiệp vụ, Actor và Use Case — Hệ thống Quản lý Dự án & Công việc Nhóm (Aligno)

> [!IMPORTANT]
> **Phạm vi nghiệp vụ đã chốt cho Aligno:**
> 1. **Đa không gian làm việc (Multi-Workspace)** phân tách dữ liệu và nhân sự theo tổ chức/đội nhóm.
> 2. **Mô hình kết hợp Agile Scrum + Kanban (Scrumban)**: quản lý *Product Backlog*, lập kế hoạch & chạy *Sprint*, thực thi trực quan trên *Kanban Board*.
> 3. **Cổng kiểm duyệt bắt buộc (Mandatory Review Gate)**: Thành viên không được tự chuyển công việc sang `Done`; mọi công việc bắt buộc qua trạng thái `In Review` chờ **Project Manager** duyệt (`Approve`) hoặc từ chối (`Reject`).
> 4. **Tính năng chuyên sâu**: Đồng bộ thời gian thực (**Realtime / SignalR**), ghi nhận thời gian làm việc (**Time Tracking**: Work Timer + Manual Log) và phân quyền chi tiết nhiều cấp (**Full RBAC**).

---

## 1. Tổng quan Mô hình Phân cấp Nghiệp vụ

Cấu trúc dữ liệu và ngữ cảnh phân quyền trong Aligno được tổ chức theo mô hình đa tầng:

```mermaid
flowchart LR
    SYS["Hệ thống (System)"] --> WS["Không gian làm việc (Workspace)"]
    WS --> PRJ["Dự án (Project)"]
    PRJ --> BL["Product Backlog"]
    PRJ --> SP["Sprint (Planned / Active / Completed)"]
    SP --> KB["Kanban Board (Các cột trạng thái)"]
    BL -. "Sprint Planning" .-> SP
    KB --> TASK["Công việc (Task / Story / Bug)"]
    TASK --> SUB["Subtask / Checklist"]
    TASK --> TL["TimeLog (Time Tracking)"]
    TASK --> COL["Comment, Attachment, ActivityLog"]
```

- **Product Backlog**: Kho chứa tập trung các đầu việc chưa đưa vào chu kỳ thực thi (hỗ trợ sắp xếp ưu tiên, ước lượng `Story Points` và `Estimate Hours`).
- **Sprint**: Chu kỳ làm việc cố định (ví dụ 1–2 tuần) lấy các đầu việc từ Backlog đưa lên **Kanban Board** để đội ngũ thực thi.
- **Kanban Board**: Bảng trực quan của *Active Sprint*, luân chuyển Task qua các cột trạng thái chuẩn hóa và kiểm soát cổng duyệt `In Review`.

---

## 2. Phân tích Tác nhân (Actors) & Phân quyền RBAC

Hệ thống áp dụng **phân quyền 3 tầng (System → Workspace → Project)**. Một tài khoản người dùng có thể đồng thời giữ vai trò khác nhau ở các Workspace hoặc Dự án khác nhau (ví dụ: là `Project Manager` ở Dự án A nhưng là `Team Member` ở Dự án B).

### 2.1. Sơ đồ Phân cấp và Kế thừa Actor

```mermaid
flowchart TD
    Guest["Khách vãng lai (Guest)"]
    User["Người dùng đã xác thực (Authenticated User)"]
    SysAdmin["Quản trị viên hệ thống (System Admin)"]

    WsOwner["Chủ sở hữu Workspace (Workspace Owner)"]
    WsAdmin["Quản trị Workspace (Workspace Admin)"]
    WsMember["Thành viên Workspace (Workspace Member)"]

    PM["Quản lý dự án (Project Manager)"]
    Member["Thành viên dự án (Team Member)"]
    Viewer["Người xem (Viewer / Stakeholder)"]

    Email["Dịch vụ Email (SMTP)"]
    Scheduler["Hệ thống lập lịch (Background Scheduler)"]
    Realtime["Realtime Hub (SignalR)"]

    User --> SysAdmin
    User --> WsMember
    WsMember --> WsAdmin
    WsAdmin --> WsOwner

    WsMember --> Viewer
    Viewer --> Member
    Member --> PM
```

### 2.2. Mô tả chi tiết từng Actor

#### A. Tác nhân chính (Primary Actors)

| STT | Tác nhân | Tầng | Vai trò & Trách nhiệm chính |
| :-- | :--- | :--- | :--- |
| 1 | **Khách vãng lai (Guest)** | Hệ thống | Chưa đăng nhập. Xem trang giới thiệu, đăng ký, đăng nhập, đặt lại mật khẩu, nhấn liên kết lời mời từ email. |
| 2 | **Người dùng đã xác thực (Authenticated User)** | Hệ thống | Tác nhân cơ sở. Quản lý hồ sơ, đổi mật khẩu, xem mục *Việc của tôi (My Tasks)*, xem thông báo, tạo Workspace mới và quản lý Work Timer cá nhân. |
| 3 | **Quản trị viên hệ thống (System Admin)** | Hệ thống | Vận hành toàn nền tảng: quản lý người dùng (khóa/mở khóa), giám sát Workspace/Dự án, xem thống kê toàn hệ thống và tra cứu *System Audit Log*. |
| 4 | **Chủ sở hữu Workspace (Workspace Owner)** | Workspace | Quyền cao nhất trong Workspace. Kế thừa toàn bộ quyền của *Workspace Admin*, cộng thêm quyền xóa Workspace, cấu hình thanh toán/hạn mức (nếu mở rộng) và chuyển nhượng quyền Owner. |
| 5 | **Quản trị Workspace (Workspace Admin)** | Workspace | Quản lý thông tin Workspace, mời/xóa thành viên Workspace, gán vai trò cấp Workspace, tạo mới/lưu trữ dự án và chỉ định Project Manager. |
| 6 | **Thành viên Workspace (Workspace Member)** | Workspace | Thành viên thuộc không gian làm việc, có thể được thêm vào các Dự án nội bộ với vai trò cụ thể (`PM`, `Member`, hoặc `Viewer`). |
| 7 | **Quản lý dự án (Project Manager - PM)** | Dự án | Điều hành dự án: quản lý thành viên dự án, thiết lập cột Kanban, quản trị Product Backlog, lập kế hoạch/bắt đầu/đóng Sprint, tạo & phân công Task, **kiểm duyệt công việc (`Approve`/`Reject`)**, xem báo cáo Agile & Timesheet. |
| 8 | **Thành viên dự án (Team Member)** | Dự án | Người trực tiếp thực thi: nhận/tạo Task, chia Subtask, kéo thả Kanban (`To Do` → `In Progress` → `In Review`), **ghi nhận thời gian làm việc (Time Tracking)**, tải tệp đính kèm và bình luận realtime. **Không có quyền tự chuyển sang `Done`.** |
| 9 | **Người xem (Viewer / Stakeholder)** | Dự án | Khách hàng, giảng viên hoặc lãnh đạo: xem bảng Kanban, Backlog, tiến độ Sprint, Dashboard báo cáo và để lại bình luận góp ý; không được tạo/sửa/kéo thả Task hay log thời gian. |

#### B. Tác nhân hệ thống / Ngoài (Secondary Actors)

| STT | Tác nhân | Vai trò |
| :-- | :--- | :--- |
| 10 | **Dịch vụ Email (Email Service / SMTP)** | Gửi email xác thực đăng ký, khôi phục mật khẩu, lời mời tham gia Workspace/Dự án và cảnh báo trễ hạn. |
| 11 | **Hệ thống lập lịch (Background Scheduler)** | Chạy định kỳ để quét Task sắp đến hạn/quá hạn, nhắc kết thúc Sprint sắp hết thời gian và tự động dừng Work Timer bị bỏ quên quá ngưỡng cấu hình. |
| 12 | **Realtime Hub (SignalR)** | Kênh kết nối hai chiều đẩy tức thời thay đổi thẻ Kanban, bình luận, `@mention`, kết quả duyệt Task, thông báo và trạng thái trực tuyến (Presence) tới mọi trình duyệt đang mở dự án. |

### 2.3. Ma trận Phân quyền chi tiết (RBAC Permission Matrix)

| Nghiệp vụ / Quyền hạn | SysAdmin | WS Owner | WS Admin | PM | Team Member | Viewer |
| :--- | :---: | :---: | :---: | :---: | :---: | :---: |
| Quản trị tài khoản toàn hệ thống & Audit Log | Có | Không | Không | Không | Không | Không |
| Xóa Workspace / Chuyển nhượng quyền Owner | Giám sát | Có | Không | Không | Không | Không |
| Cấu hình Workspace & Mời/Gỡ thành viên WS | Không | Có | Có | Không | Không | Không |
| Tạo mới / Xóa Dự án trong Workspace | Giám sát | Có | Có | Không | Không | Không |
| Cập nhật cấu hình & Lưu trữ Dự án | Không | Có | Có | Có | Không | Không |
| Thêm / Gỡ & Phân quyền thành viên Dự án | Không | Có | Có | Có | Không | Không |
| Quản trị Product Backlog (Xếp ưu tiên, tạo item) | Không | Có | Có | Có | Đề xuất / Tạo item | Chỉ xem |
| Tạo / Bắt đầu / Đóng Sprint (Carry-over) | Không | Có | Có | Có | Không | Chỉ xem |
| Tùy chỉnh cột Kanban & giới hạn WIP | Không | Có | Có | Có | Không | Không |
| Tạo Task & Phân công người thực hiện (Assign) | Không | Có | Có | Có | Tự tạo / Tự nhận | Không |
| Kéo Task: `To Do` -> `In Progress` -> `In Review` | Không | Có | Có | Có | Có (Task của mình) | Không |
| **Duyệt hoàn thành (`In Review` -> `Done`)** | Không | Có | Có | **Có** | **Không** | Không |
| **Từ chối duyệt (`In Review` -> `In Progress`)** | Không | Có | Có | **Có** | **Không** | Không |
| Ghi nhận thời gian làm việc (Work Timer / TimeLog) | Không | Có | Có | Có | Có (của chính mình) | Không |
| Xem báo cáo Timesheet toàn dự án | Không | Có | Có | Có | Chỉ của chính mình | Xem tổng hợp |
| Bình luận, `@mention`, xem Activity Log | Không | Có | Có | Có | Có | Chỉ bình luận |
| Đính kèm tệp tin lên Task | Không | Có | Có | Có | Có | Không |
| Xem Dashboard Agile (Burn-down, Velocity) & Xuất báo cáo | Thống kê hệ thống | Có | Có | Có | Xem tiến độ | Xem Dashboard |

---

## 3. Phân tích Quy trình Nghiệp vụ (7 Quy trình Cốt lõi)

### Sơ đồ Luồng Nghiệp vụ Tổng thể (End-to-End Scrumban + Mandatory Review)

```mermaid
flowchart TD
    P1["QT1: Đăng ký, Xác thực & Onboarding"] --> P2["QT2: Tạo Workspace, Dự án & Phân quyền"]
    P2 --> P3["QT3: Xây dựng Product Backlog & Sprint Planning"]
    P3 --> P4["Kích hoạt Sprint (Start Sprint) lên Kanban Board"]
    P4 --> P5["QT4: Member thực thi, chạy Time Tracking & cộng tác Realtime"]
    P5 --> P6["Member nộp kết quả (In Review)"]
    P6 --> P7{"PM Kiểm duyệt"}
    P7 -- "Từ chối (Bắt buộc ghi lý do)" --> P5
    P7 -- "Duyệt đạt (Approve)" --> P8["Hoàn thành (Done) & Cập nhật Burn-down"]
    P8 --> P9{"Hết thời hạn Sprint?"}
    P9 -- "Chưa" --> P5
    P9 -- "Đóng Sprint" --> P10["QT5: Complete Sprint, Carry-over Task tồn & Báo cáo Agile"]
    P10 -. "Chu kỳ tiếp theo" .-> P3
```

---

### QT1: Đăng ký, Xác thực & Onboarding Workspace
- **Tác nhân**: Guest, Authenticated User, Email Service.
- **Luồng nghiệp vụ**:
  1. Guest đăng ký tài khoản (Họ tên, Email, Mật khẩu) -> hệ thống xác thực hợp lệ, lưu trạng thái `PendingVerification` và gửi email kích hoạt qua **Email Service**.
  2. Người dùng xác thực email -> tài khoản kích hoạt (`Active`) và đăng nhập nhận token (Access/Refresh Token).
  3. **Rẽ nhánh Onboarding**:
     - Nếu người dùng truy cập từ **Invitation Link**: tự động gia nhập Workspace/Dự án theo đúng vai trò trong lời mời.
     - Nếu người dùng mới hoàn toàn: tạo Workspace đầu tiên (gán vai trò `Workspace Owner`).

---

### QT2: Quản trị Workspace, Khởi tạo Dự án & Phân quyền Thành viên
- **Tác nhân**: Workspace Owner, Workspace Admin, Project Manager, Email Service.
- **Luồng nghiệp vụ**:
  1. Workspace Owner/Admin mời nhân sự vào Workspace qua email hoặc liên kết mời có thời hạn.
  2. Workspace Owner/Admin khởi tạo **Dự án** mới: Tên, Mã tiền tố (ví dụ `ALG` để sinh mã Task `ALG-1`, `ALG-2`...), Mô tả, Ngày bắt đầu – kết thúc, chế độ truy cập (`Private` / `Workspace`).
  3. Hệ thống khởi tạo sẵn cấu trúc **Product Backlog** và **4 cột Kanban chuẩn**: `To Do`, `In Progress`, `In Review` *(Cột kiểm duyệt)*, `Done` *(Khóa cho PM)*.
  4. PM thêm thành viên từ danh sách Workspace vào dự án và gán đúng vai trò: `PM`, `Team Member` hoặc `Viewer`.

---

### QT3: Quản trị Product Backlog & Lập kế hoạch Sprint (Scrum Planning)
- **Tác nhân**: Project Manager, Team Member, Viewer.
- **Luồng nghiệp vụ**:
  1. PM (và Member đề xuất) tạo các hạng mục công việc trong **Product Backlog** gồm: Loại (`Story`, `Task`, `Bug`), Tiêu đề, Mô tả, Độ ưu tiên (`Low` / `Medium` / `High` / `Urgent`), `Story Points`, `Estimate Hours`, Nhãn và Subtask.
  2. PM sắp xếp thứ tự ưu tiên (**Backlog Ranking**) bằng kéo-thả.
  3. PM tạo mới một **Sprint** ở trạng thái `Planned` (Tên Sprint, Mục tiêu `Sprint Goal`, Ngày bắt đầu, Ngày kết thúc).
  4. PM chọn các đầu việc ưu tiên từ Backlog kéo vào Sprint, phân công `Assignee`, kiểm tra tổng `Story Points` & `Estimate Hours` theo năng lực nhóm (**Workload Balance**).
  5. PM nhấn **Bắt đầu Sprint (Start Sprint)**:
     - Hệ thống kiểm tra dự án không có Sprint nào khác đang `Active` (`BR-05`) và Sprint phải có ít nhất 1 công việc.
     - Trạng thái Sprint chuyển sang `Active`; toàn bộ Task của Sprint xuất hiện trên **Kanban Board** ở cột `To Do` và thông báo realtime tới cả nhóm.

---

### QT4: Thực thi trên Kanban Board, Time Tracking, Cộng tác Realtime & Kiểm duyệt Bắt buộc
- **Tác nhân**: Team Member, Project Manager, Viewer, Realtime Hub (SignalR), Email Service.

#### A. Sơ đồ Trạng thái Công việc (Mandatory Review State Machine)

```mermaid
stateDiagram-v2
    [*] --> Backlog: Tạo hạng mục mới
    Backlog --> Todo: Đưa vào Active Sprint
    Todo --> InProgress: Member bắt đầu thực hiện
    InProgress --> Blocked: Gặp vướng mắc / Chờ phụ thuộc
    Blocked --> InProgress: Đã gỡ vướng mắc
    InProgress --> InReview: Member nộp kết quả chờ duyệt
    InReview --> Done: PM duyệt đạt (Approve)
    InReview --> InProgress: PM từ chối & ghi lý do (Reject)
    Done --> InProgress: PM mở lại công việc (Reopen)
    Todo --> Cancelled: PM hủy công việc
    InProgress --> Cancelled: PM hủy công việc
    Done --> [*]
    Cancelled --> [*]
```

> [!WARNING]
> **Ràng buộc nghiệp vụ then chốt**: Không tồn tại đường chuyển trực tiếp từ `In Progress` sang `Done` đối với `Team Member`. Hệ thống bắt buộc kiểm tra phân quyền ở cả tầng giao diện lẫn tầng Backend API (`BR-04`).

#### B. Sơ đồ Trình tự: Thực thi, Time Tracking, Realtime & PM Review

```mermaid
sequenceDiagram
    actor Member as Team Member
    participant Web as Hệ thống Aligno
    participant Hub as Realtime Hub (SignalR)
    actor PM as Project Manager

    Member->>Web: Kéo Task sang "In Progress" & Bật Work Timer
    Web->>Hub: Broadcast TaskMoved (ProjectGroup)
    Hub-->>PM: Cập nhật Kanban Board tức thời

    Member->>Web: Đánh dấu Subtask, tải file minh chứng, bình luận (@PM)
    Member->>Web: Dừng Work Timer (lưu TimeLog) & kéo Task sang "In Review"
    Web->>Web: Ghi ActivityLog & Notification chờ duyệt
    Web->>Hub: Broadcast TaskMoved & NotifyReviewer
    Hub-->>PM: Thông báo Realtime có Task cần kiểm duyệt

    PM->>Web: Mở chi tiết Task (kiểm tra file, Subtask, TimeLog)

    alt Duyệt đạt (Approve)
        PM->>Web: Nhấn "Approve" -> chuyển sang "Done"
        Web->>Web: Lưu CompletedAt, ReviewedBy, tính lại Burn-down
        Web->>Hub: Broadcast TaskApproved (ProjectGroup)
        Hub-->>Member: Cập nhật thẻ sang "Done" & báo đã duyệt
    else Từ chối (Reject / Request Changes)
        PM->>Web: Nhập lý do từ chối & nhấn "Reject"
        Web->>Web: Chuyển Task về "In Progress" & lưu bình luận phản hồi
        Web->>Hub: Broadcast TaskRejected (ProjectGroup)
        Hub-->>Member: Thẻ trả về "In Progress" & thông báo lý do cần sửa
    end
```

---

### QT5: Đóng Sprint (Sprint Closure), Chuyển tiếp (Carry-over) & Báo cáo Agile
- **Tác nhân**: Project Manager, Workspace Admin, Viewer.
- **Luồng nghiệp vụ**:
  1. Khi kết thúc chu kỳ Sprint, PM mở màn hình **Hoàn tất Sprint (Complete Sprint)**.
  2. Hệ thống thống kê nhanh: số Task đã `Done` (đạt chuẩn kiểm duyệt) và số Task chưa hoàn thành (`To Do`, `In Progress`, `In Review`, `Blocked`).
  3. Nếu còn Task chưa `Done`, hệ thống bắt buộc PM chọn đích chuyển tiếp (**Carry-over**):
     - Chuyển trả về **Product Backlog**, hoặc
     - Chuyển sang một **Sprint `Planned` tiếp theo** (hoặc tạo nhanh Sprint mới).
  4. Hệ thống chốt Sprint sang trạng thái `Completed`, khóa chỉnh sửa các bản ghi `TimeLog` của các Task đã `Done` trong Sprint, lưu dữ liệu lịch sử để vẽ:
     - **Sprint Burn-down Chart** (so sánh đường lý tưởng vs thực tế theo `Story Points` / `Hours`).
     - **Team Velocity Chart** (tổng điểm hoàn thành qua các Sprint).
     - **Timesheet & Estimate vs Actual Report** (tổng giờ thực tế từng thành viên so với giờ ước lượng).
     - **Workload & Review Metrics** (tỷ lệ Task bị Reject/Reopen, tỷ lệ đúng hạn).

---

### QT6: Nhắc hạn Tự động & Thông báo Đa kênh
- **Tác nhân**: Background Scheduler, Email Service, Realtime Hub, Authenticated User.
- **Luồng nghiệp vụ**:
  1. Định kỳ theo lịch (Background Job), hệ thống quét:
     - Task chưa `Done`/`Cancelled` còn dưới 24 giờ đến `DueDate` -> gửi cảnh báo `Sắp đến hạn`.
     - Task đã vượt `DueDate` -> gắn cờ `Overdue`, nhắc `Assignee` và tổng hợp báo cáo trễ hạn cho `PM`.
     - Sprint đang chạy sắp kết thúc trong 24 giờ -> nhắc `PM`.
     - Work Timer của người dùng đang chạy liên tục vượt ngưỡng an toàn (ví dụ > 12 giờ quên tắt) -> tự động tạm dừng và gửi thông báo để người dùng xác nhận lại thời gian.
  2. Mọi thông báo được đẩy ngay qua **SignalR** (In-app Notification) và gửi qua **Email** theo cấu hình cá nhân của từng người dùng.

---

### QT7: Quản trị Hệ thống & Giám sát (System Administration)
- **Tác nhân**: System Admin.
- **Luồng nghiệp vụ**:
  1. System Admin giám sát tổng số người dùng, Workspace, Dự án, dung lượng lưu trữ tệp đính kèm và lượng kết nối Realtime.
  2. Thực hiện tìm kiếm, khóa/mở khóa tài khoản vi phạm (đồng thời thu hồi Refresh Token & ngắt kết nối SignalR).
  3. Tra cứu **System Audit Log** các sự kiện bảo mật và quản trị quan trọng.

---

## 4. Danh mục Use Case Chi tiết (42 Use Case)

### 4.1. Sơ đồ Phân nhóm Use Case theo Tác nhân

```mermaid
flowchart LR
    Guest["Khách vãng lai"] --> M1["1. Xác thực & Hồ sơ"]
    User["Người dùng"] --> M1
    User --> M8["8. Thông báo, Tìm kiếm & Báo cáo"]

    WsOwner["WS Owner / Admin"] --> M2["2. Quản lý Workspace"]
    WsOwner --> M3["3. Quản lý Dự án & Phân quyền"]

    PM["Project Manager"] --> M3
    PM --> M4["4. Scrum: Backlog & Sprint"]
    PM --> M5["5. Kanban, Task & Duyệt (Review)"]
    PM --> M6["6. Time Tracking"]
    PM --> M7["7. Cộng tác & Realtime"]
    PM --> M8

    Member["Team Member"] --> M5
    Member --> M6
    Member --> M7

    Viewer["Viewer"] --> M7
    Viewer --> M8

    SysAdmin["System Admin"] --> M9["9. Quản trị Hệ thống"]
    Bg["Scheduler / SignalR / Email"] --> M7
    Bg --> M8
```

### 4.2. Chi tiết 9 Phân hệ Use Case

#### Phân hệ 1: Xác thực & Hồ sơ cá nhân (Auth & Profile)
| Mã UC | Tên Use Case | Actor chính | Mô tả ngắn |
| :--- | :--- | :--- | :--- |
| **UC-01** | Đăng ký & Xác thực Email | Guest | Tạo tài khoản mới và kích hoạt thông qua liên kết xác thực gửi qua email. |
| **UC-02** | Đăng nhập / Đăng xuất | Guest / User | Xác thực tài khoản, cấp cặp Access/Refresh Token và thu hồi phiên khi đăng xuất. |
| **UC-03** | Quên mật khẩu & Đặt lại mật khẩu | Guest | Yêu cầu gửi token đặt lại mật khẩu qua email và cập nhật mật khẩu mới. |
| **UC-04** | Quản lý hồ sơ cá nhân | Authenticated User | Cập nhật họ tên, ảnh đại diện, chức danh, múi giờ hiển thị. |
| **UC-05** | Đổi mật khẩu | Authenticated User | Cập nhật mật khẩu sau khi xác minh mật khẩu hiện tại. |

#### Phân hệ 2: Quản lý Không gian làm việc (Multi-Workspace)
| Mã UC | Tên Use Case | Actor chính | Mô tả ngắn |
| :--- | :--- | :--- | :--- |
| **UC-06** | Tạo Không gian làm việc | Authenticated User | Khởi tạo Workspace mới (tên, mã định danh, logo, mô tả) và nhận vai trò `Workspace Owner`. |
| **UC-07** | Cập nhật thông tin Workspace | WS Owner / Admin | Chỉnh sửa tên, logo, mô tả và cài đặt chung của Workspace. |
| **UC-08** | Chuyển nhượng quyền Owner & Xóa Workspace | Workspace Owner | Chuyển quyền sở hữu Workspace cho Admin khác hoặc lưu trữ/xóa Workspace. |
| **UC-09** | Mời, Phân quyền & Gỡ thành viên Workspace | WS Owner / Admin | Gửi lời mời qua email/link, đổi vai trò (`Admin`/`Member`), gỡ thành viên khỏi Workspace. |
| **UC-10** | Chấp nhận / Từ chối lời mời & Chuyển đổi Workspace | Guest / User | Xác nhận gia nhập Workspace từ lời mời và chuyển đổi qua lại giữa các Workspace đang tham gia. |

#### Phân hệ 3: Quản lý Dự án & Thành viên Dự án (Project & RBAC)
| Mã UC | Tên Use Case | Actor chính | Mô tả ngắn |
| :--- | :--- | :--- | :--- |
| **UC-11** | Tạo mới dự án | WS Owner / Admin | Khởi tạo dự án trong Workspace (tên, mã tiền tố `KEY`, thời gian, quyền riêng tư). |
| **UC-12** | Cập nhật cấu hình dự án | PM / WS Admin | Sửa thông tin dự án, độ dài Sprint mặc định, quy tắc thông báo dự án. |
| **UC-13** | Lưu trữ / Khôi phục / Xóa dự án | WS Owner / Admin / PM | Đưa dự án hoàn thành về trạng thái `Archived` (chỉ đọc), khôi phục hoặc xóa mềm. |
| **UC-14** | Xem danh sách & Tổng quan dự án | WS Member / PM / Member / Viewer | Xem các dự án được phân quyền kèm tiến độ Sprint hiện tại. |
| **UC-15** | Thêm, Phân quyền & Gỡ thành viên dự án | PM / WS Admin | Gán thành viên Workspace vào dự án với vai trò `PM`, `Team Member` hoặc `Viewer`; gỡ thành viên. |

#### Phân hệ 4: Quản lý Product Backlog & Sprint (Scrum)
| Mã UC | Tên Use Case | Actor chính | Mô tả ngắn |
| :--- | :--- | :--- | :--- |
| **UC-16** | Quản lý Product Backlog & Xếp hạng ưu tiên | PM / Member | Xem, tạo, lọc, ước lượng `Story Points` / `Estimate Hours` và kéo-thả sắp xếp thứ tự ưu tiên trong Backlog. |
| **UC-17** | Tạo & Cập nhật Sprint | Project Manager | Tạo Sprint (`Planned`) với tên, mục tiêu (`Sprint Goal`), ngày bắt đầu và kết thúc dự kiến; sửa/xóa Sprint chưa chạy. |
| **UC-18** | Lập kế hoạch Sprint (Sprint Planning) | Project Manager | Kéo Task từ Product Backlog vào Sprint (hoặc rút lại về Backlog), phân bổ tải công việc cho nhóm. |
| **UC-19** | Bắt đầu Sprint (Start Sprint) | Project Manager | Chuyển Sprint sang trạng thái `Active` và kích hoạt bảng Kanban cho toàn bộ Task thuộc Sprint. |
| **UC-20** | Hoàn tất Sprint & Chuyển tiếp Task tồn (Complete Sprint) | Project Manager | Chốt Sprint sang `Completed`, tính Velocity và chuyển các Task chưa `Done` sang Backlog hoặc Sprint kế tiếp. |

#### Phân hệ 5: Quản lý Bảng Kanban, Công việc & Cổng Kiểm duyệt
| Mã UC | Tên Use Case | Actor chính | Mô tả ngắn |
| :--- | :--- | :--- | :--- |
| **UC-21** | Tùy chỉnh cột Kanban & Giới hạn WIP | Project Manager | Thêm/sửa/sắp xếp cột trung gian, đặt giới hạn WIP; giữ cố định cột kiểm duyệt `In Review` và cột hoàn thành `Done`. |
| **UC-22** | Xem công việc đa chế độ (Kanban / List / Calendar) | PM / Member / Viewer | Chuyển đổi góc nhìn bảng Kanban (Active Sprint), danh sách chi tiết hoặc lịch hạn chót. |
| **UC-23** | Tạo & Phân công công việc (Task) | PM / Member | Tạo Task mới (tiêu đề, loại, mô tả, ưu tiên, hạn chót, `Story Points`, `Estimate Hours`, nhãn) và gán Assignee. |
| **UC-24** | Cập nhật / Xóa mềm công việc | PM / Member | Chỉnh sửa thông tin chi tiết Task, liên kết phụ thuộc Task hoặc xóa mềm/khôi phục Task. |
| **UC-25** | Di chuyển trạng thái & Nộp duyệt (`In Review`) | Member / PM | Kéo-thả Task giữa `To Do`, `In Progress`, `Blocked` và chuyển sang `In Review` để gửi PM kiểm duyệt. |
| **UC-26** | **Kiểm duyệt công việc (Approve / Reject / Reopen)** | Project Manager | Duyệt Task từ `In Review` -> `Done`, hoặc từ chối (`Reject`) kèm lý do bắt buộc trả về `In Progress`, hoặc mở lại (`Reopen`) Task đã `Done`. |
| **UC-27** | Quản lý Subtask & Nhãn (Labels) | PM / Member | Thêm/đánh dấu hoàn thành Subtask (checklist) trong Task; PM tạo/sửa bộ nhãn màu sắc của dự án. |

#### Phân hệ 6: Ghi nhận Thời gian làm việc (Time Tracking)
| Mã UC | Tên Use Case | Actor chính | Mô tả ngắn |
| :--- | :--- | :--- | :--- |
| **UC-28** | Bấm giờ trực tiếp (Start / Pause / Stop Work Timer) | Member / PM | Bật đồng hồ đếm giờ ngay trên Task đang làm; khi dừng sẽ tự động lưu bản ghi `TimeLog`. |
| **UC-29** | Ghi nhận, Sửa & Xóa nhật ký thời gian thủ công (Manual TimeLog) | Member / PM | Nhập tay số giờ/phút, ngày thực hiện và ghi chú công việc; chỉnh sửa/xóa bản ghi của bản thân khi Sprint chưa đóng. |
| **UC-30** | Xem báo cáo Timesheet & So sánh Estimate vs Actual | PM / Member / WS Admin | Xem bảng tổng hợp giờ làm theo thành viên/Task/Sprint và cảnh báo Task vượt giờ ước lượng. |

#### Phân hệ 7: Cộng tác & Thời gian thực (Collaboration & Realtime)
| Mã UC | Tên Use Case | Actor chính | Mô tả ngắn |
| :--- | :--- | :--- | :--- |
| **UC-31** | Bình luận & Nhắc tên (`@mention`) | PM / Member / Viewer | Thảo luận trong chi tiết Task, trả lời bình luận và gắn thẻ `@username` để gửi thông báo ngay. |
| **UC-32** | Đính kèm & Quản lý tệp tin | PM / Member | Tải lên tài liệu yêu cầu hoặc ảnh/file kết quả phục vụ bước `In Review`, xem trước, tải về hoặc xóa tệp. |
| **UC-33** | Xem lịch sử hoạt động (Activity Log) | PM / Member / Viewer | Xem toàn bộ vết thay đổi (ai kéo trạng thái, ai duyệt/từ chối, thay đổi hạn chót, giờ làm) trên Task và Dự án. |
| **UC-34** | Đồng bộ thời gian thực & Trạng thái trực tuyến (SignalR) | PM / Member / Viewer / Realtime Hub | Tự động đồng bộ kéo-thả Kanban, bình luận mới, trạng thái duyệt và hiển thị danh sách thành viên đang online trên dự án. |

#### Phân hệ 8: Thông báo, Tìm kiếm & Báo cáo Agile
| Mã UC | Tên Use Case | Actor chính | Mô tả ngắn |
| :--- | :--- | :--- | :--- |
| **UC-35** | Xem & Quản lý thông báo (In-app Realtime) | Authenticated User | Nhận thông báo tức thì, xem danh sách, lọc chưa đọc và đánh dấu đã đọc. |
| **UC-36** | Cấu hình tùy chọn nhận thông báo | Authenticated User | Bật/tắt nhận thông báo qua Email hoặc In-app theo từng nhóm sự kiện (giao việc, duyệt/từ chối, `@mention`, nhắc hạn). |
| **UC-37** | Quét & Gửi cảnh báo tự động (Deadline / Sprint / Timer) | Background Scheduler | Tự động nhắc hạn Task sắp hết hạn/quá hạn, nhắc cuối Sprint và tạm dừng Work Timer bị bỏ quên. |
| **UC-38** | Tìm kiếm, Lọc nâng cao & Việc của tôi (My Tasks) | Authenticated User | Tìm kiếm đa tiêu chí (từ khóa, Sprint, trạng thái, Assignee, ưu tiên, quá hạn); tổng hợp mọi Task của bản thân xuyên suốt các Workspace. |
| **UC-39** | Xem Dashboard Agile & Xuất báo cáo | PM / WS Admin / Viewer | Xem biểu đồ Burn-down, Velocity, phân bổ tải (Workload), tỷ lệ duyệt/từ chối và xuất báo cáo (Excel/CSV/PDF). |

#### Phân hệ 9: Quản trị Hệ thống (System Administration)
| Mã UC | Tên Use Case | Actor chính | Mô tả ngắn |
| :--- | :--- | :--- | :--- |
| **UC-40** | Quản lý tài khoản người dùng toàn hệ thống | System Admin | Tra cứu, khóa/mở khóa tài khoản vi phạm, thu hồi phiên đăng nhập & ngắt kết nối Realtime. |
| **UC-41** | Xem thống kê tổng quan hệ thống | System Admin | Theo dõi tăng trưởng người dùng, số Workspace/Dự án hoạt động, dung lượng lưu trữ. |
| **UC-42** | Tra cứu Nhật ký Hệ thống (System Audit Log) | System Admin | Kiểm tra lịch sử truy cập, lỗi bảo mật và thao tác quản trị cấp hệ thống. |

### 4.3. Bảng Quan hệ UML (`<<include>>` & `<<extend>>`)

| Use Case gốc | Quan hệ | Use Case liên quan | Giải thích |
| :--- | :---: | :--- | :--- |
| Các UC sau đăng nhập (`UC-04`..`UC-42`) | `<<include>>` | **UC-02** (Xác thực người dùng) | Bắt buộc có phiên xác thực hợp lệ trước khi thực thi. |
| **UC-25** (Nộp duyệt `In Review`), **UC-26** (Duyệt/Từ chối) | `<<include>>` | **UC-33** (Ghi Activity Log) & **UC-34** (Đồng bộ Realtime) | Mọi thay đổi trạng thái & quyết định duyệt đều ghi log và phát SignalR tức thời. |
| **UC-20** (Hoàn tất Sprint) | `<<extend>>` | Chuyển tiếp Task tồn (Carry-over) | Kích hoạt khi trong Sprint vẫn còn ít nhất 1 Task chưa đạt trạng thái `Done`. |
| **UC-26** (Kiểm duyệt Task) | `<<extend>>` | **UC-31** (Ghi bình luận lý do từ chối) | Bắt buộc kích hoạt khi PM chọn `Reject` thay vì `Approve`. |
| **UC-23** (Tạo Task) | `<<extend>>` | **UC-27** (Thêm Subtask), **UC-32** (Đính kèm tệp) | Người dùng có thể tùy chọn đính kèm tài liệu hoặc tách Subtask ngay lúc tạo. |
| **UC-28** (Dừng Work Timer) | `<<include>>` | **UC-29** (Lưu bản ghi TimeLog) | Kết thúc phiên đếm giờ luôn sinh một bản ghi `TimeLog` hợp lệ. |
| **UC-31** (Bình luận) | `<<extend>>` | **UC-35** (Gửi thông báo `@mention`) | Chỉ gửi thông báo nhắc tên khi nội dung chứa cú pháp `@username`. |
| **UC-09** (Mời thành viên Workspace) | `<<include>>` | Gửi Email lời mời (Email Service) | Khi mời địa chỉ email mới, hệ thống luôn gửi thư chứa liên kết xác nhận. |

---

## 5. Quy tắc Nghiệp vụ Bắt buộc (14 Business Rules)

- **BR-01 (Chủ sở hữu Workspace tối thiểu)**: Mỗi Workspace luôn có ít nhất **01 Workspace Owner**; không thể hạ quyền hoặc rời Workspace khi là Owner cuối cùng mà chưa chuyển nhượng quyền sở hữu.
- **BR-02 (Ràng buộc thành viên & phân công)**: Chỉ thành viên đã thuộc Workspace mới được thêm vào Dự án; chỉ `PM` hoặc `Team Member` của Dự án mới có thể được gán làm `Assignee` của Task (không giao việc cho `Viewer`).
- **BR-03 (Ràng buộc thời gian)**: `DueDate >= StartDate` đối với Task và `EndDate > StartDate` đối với Sprint; `Story Points` và `Estimate Hours` không âm.
- **BR-04 (Cổng kiểm duyệt bắt buộc - Mandatory Review Gate)**: `Team Member` **tuyệt đối không có quyền** chuyển Task sang trạng thái `Done`. Mọi công việc hoàn thiện phải đi qua `In Review`. Chỉ `Project Manager` (hoặc `Workspace Owner/Admin`) mới có quyền `Approve` (`In Review` -> `Done`) hoặc `Reject` (`In Review` -> `In Progress`). Khi `Reject`, hệ thống **bắt buộc nhập lý do từ chối**.
- **BR-05 (Giới hạn Active Sprint)**: Tại một thời điểm, mỗi dự án chỉ có tối đa **01 Active Sprint** đang chạy trên bảng Kanban; các Sprint khác phải ở trạng thái `Planned` hoặc `Completed`. Không thể kích hoạt Sprint rỗng (0 Task).
- **BR-06 (Quy tắc Đóng Sprint & Carry-over)**: Không thể đóng Sprint nếu còn Task chưa `Done` mà chưa chỉ định đích chuyển tiếp (về Backlog hoặc sang Sprint `Planned` kế tiếp). Sau khi Sprint đóng (`Completed`), các Task đã `Done` và `TimeLog` của chúng bị khóa chỉnh sửa để đảm bảo tính toàn vẹn báo cáo Velocity/Burn-down.
- **BR-07 (Quy tắc Time Tracking)**: Mỗi người dùng chỉ được chạy tối đa **01 Work Timer** tại cùng một thời điểm trên toàn hệ thống (bật Timer trên Task mới sẽ yêu cầu dừng Timer cũ). Thời lượng ghi nhận phải lớn hơn 0; thành viên chỉ được sửa/xóa `TimeLog` của chính mình khi Task chưa bị khóa.
- **BR-08 (Chống xung đột đồng thời trên Kanban Realtime)**: Khi nhiều người cùng kéo-thả một Task đồng thời, hệ thống kiểm tra phiên bản bản ghi (*Optimistic Concurrency / RowVersion*), chấp nhận thao tác hợp lệ trước và đẩy sự kiện SignalR để đồng bộ lại trạng thái chuẩn cho trình duyệt còn lại.
- **BR-09 (Bảo vệ cột hệ thống trên Kanban)**: PM có thể thêm/sửa các cột tùy chỉnh, nhưng không được xóa 2 cột nghiệp vụ cốt lõi là `In Review` và `Done`; khi xóa cột tùy chỉnh đang chứa Task, bắt buộc chọn cột đích để di chuyển Task sang.
- **BR-10 (Xử lý gỡ thành viên)**: Khi gỡ thành viên khỏi Dự án/Workspace, các Task chưa `Done` đang giao cho họ tự động chuyển về `Unassigned` (không xóa Task), kèm thông báo cho PM; toàn bộ `TimeLog` và `ActivityLog` quá khứ vẫn được giữ nguyên.
- **BR-11 (Giới hạn tệp đính kèm)**: Kiểm tra phần mở rộng tệp an toàn (whitelist: ảnh, PDF, tài liệu Office, file nén) và dung lượng tối đa (ví dụ: 20 MB/tệp) trước khi lưu.
- **BR-12 (Hết hạn lời mời)**: `Invitation Token` chỉ dùng 1 lần và tự động hết hiệu lực sau 7 ngày hoặc khi bị người mời thu hồi.
- **BR-13 (Xóa mềm - Soft Delete)**: Dự án và Task khi bị xóa sẽ đánh dấu `IsDeleted = true` thay vì xóa vật lý để bảo toàn dữ liệu thống kê và khả năng khôi phục.
- **BR-14 (Dự án lưu trữ - Archived)**: Khi dự án chuyển sang `Archived`, toàn bộ quyền ghi (tạo/sửa Task, kéo Kanban, chạy Timer, bình luận) bị khóa về chế độ **Chỉ đọc (Read-only)**.

---

## 6. Đặc tả Use Case Mẫu (Cho các Luồng Nghiệp vụ Trọng tâm)

### 6.1. Đặc tả UC-26: Kiểm duyệt Công việc Hoàn thành — Approve / Reject (Mandatory PM Review)

| Mục | Nội dung |
| :--- | :--- |
| **Mã & Tên Use Case** | **UC-26**: Kiểm duyệt công việc hoàn thành (`Approve` / `Reject`) |
| **Actor chính** | Project Manager (hoặc Workspace Owner/Admin) |
| **Actor phụ** | Realtime Hub (SignalR), Email Service |
| **Mô tả** | PM đánh giá kết quả công việc do Team Member nộp ở trạng thái `In Review`, quyết định phê duyệt hoàn tất (`Done`) hoặc yêu cầu chỉnh sửa (`In Progress`). |
| **Tiền điều kiện** | Người dùng đã đăng nhập, có vai trò `PM` trong dự án; Task đang ở trạng thái `In Review`; dự án đang hoạt động (không bị `Archived`). |
| **Hậu điều kiện** | Trạng thái Task được cập nhật (`Done` hoặc `In Progress`); lưu thông tin kiểm duyệt (`ReviewedBy`, `ReviewedAt`, `CompletedAt` hoặc `RejectReason`), ghi `ActivityLog`, cập nhật biểu đồ Sprint và đẩy thông báo Realtime tới Assignee. |

**Luồng sự kiện chính — Phê duyệt (Approve):**
1. PM mở danh sách Task ở cột `In Review` (hoặc nhấn vào thông báo yêu cầu duyệt).
2. Hệ thống hiển thị chi tiết Task: mô tả yêu cầu, trạng thái Subtask, tệp đính kèm minh chứng, tổng thời gian đã log (`Logged Hours` vs `Estimate Hours`) và bình luận.
3. PM kiểm tra kết quả đạt yêu cầu và nhấn nút **"Duyệt hoàn thành (Approve)"** (hoặc kéo thẻ từ `In Review` sang `Done`).
4. Hệ thống kiểm tra quyền `PM` theo `BR-04` và trạng thái hiện tại là `In Review`.
5. Hệ thống cập nhật `Status = Done`, gán `CompletedAt = Now`, `ReviewedBy = PM.Id`, `ReviewedAt = Now`.
6. Hệ thống ghi `ActivityLog`, tính toán lại tiến độ hoàn thành & Burn-down của Active Sprint.
7. Hệ thống phát sự kiện SignalR (`TaskApproved`) tới toàn bộ thành viên đang mở dự án và tạo thông báo gửi cho `Assignee`.

**Luồng rẽ nhánh — Từ chối / Yêu cầu chỉnh sửa (Reject):**
- **A1 (PM từ chối kết quả)**:
  1. Tại bước 3, PM đánh giá chưa đạt yêu cầu và nhấn **"Yêu cầu sửa lại (Reject)"**.
  2. Hệ thống hiển thị ô nhập **Lý do từ chối** (bắt buộc nhập theo `BR-04`).
  3. PM nhập lý do cụ thể và xác nhận.
  4. Hệ thống chuyển `Status = In Progress`, tăng bộ đếm `ReopenCount`, tự động tạo một bình luận hệ thống chứa lý do từ chối và ghi `ActivityLog`.
  5. Hệ thống phát sự kiện SignalR (`TaskRejected`) di chuyển thẻ về cột `In Progress` và gửi thông báo Realtime + Email cho `Assignee`.

**Luồng ngoại lệ (Exception Flows):**
- **E1 (Không đủ quyền)**: `Team Member` gửi yêu cầu API chuyển thẳng Task sang `Done` -> hệ thống trả lỗi `403 Forbidden`, giữ nguyên trạng thái và hoàn trả vị trí thẻ trên UI.
- **E2 (Thiếu lý do từ chối)**: PM chọn `Reject` nhưng để trống lý do -> hệ thống trả lỗi xác thực `400 Bad Request` và yêu cầu bổ sung.
- **E3 (Task đã thay đổi trạng thái)**: Trong lúc PM đang xem, Task đã được PM khác duyệt hoặc xử lý -> kiểm tra `RowVersion` thất bại (`409 Conflict`), hệ thống tải lại trạng thái mới nhất.

---

### 6.2. Đặc tả UC-20: Hoàn tất Sprint & Chuyển tiếp Công việc tồn (Complete Sprint)

| Mục | Nội dung |
| :--- | :--- |
| **Mã & Tên Use Case** | **UC-20**: Hoàn tất Sprint và xử lý công việc chưa hoàn thành |
| **Actor chính** | Project Manager |
| **Actor phụ** | Realtime Hub (SignalR) |
| **Mô tả** | Kết thúc Active Sprint, chốt số liệu báo cáo Agile (Velocity, Burn-down) và chuyển tiếp các công việc chưa `Done` sang Backlog hoặc Sprint kế tiếp. |
| **Tiền điều kiện** | Người dùng có vai trò `PM`; dự án đang có 01 Sprint ở trạng thái `Active`. |
| **Hậu điều kiện** | Sprint chuyển sang `Completed`; các Task `Done` được chốt lịch sử và khóa `TimeLog`; các Task chưa `Done` được chuyển đúng vị trí đích; bảng Kanban của Sprint cũ được đóng lại. |

**Luồng sự kiện chính (Main Flow):**
1. PM chọn **"Hoàn tất Sprint (Complete Sprint)"** trên giao diện Backlog hoặc Active Sprint Board.
2. Hệ thống tổng hợp hộp thoại tóm tắt: tổng số Task `Done` (và tổng `Story Points` đạt được), danh sách Task chưa `Done` (gồm `To Do`, `In Progress`, `In Review`, `Blocked`).
3. Nếu tồn tại Task chưa `Done`, hệ thống hiển thị lựa chọn đích chuyển tiếp (**Carry-over Target**):
   - *Product Backlog*, hoặc
   - *Một Sprint `Planned` đã tạo*, hoặc
   - *Tạo mới nhanh Sprint tiếp theo*.
4. PM chọn phương án chuyển tiếp và nhấn **"Xác nhận hoàn tất"**.
5. Hệ thống thực thi trong một giao dịch dữ liệu (*Database Transaction*):
   - Cập nhật `Sprint.Status = Completed`, lưu `ActualEndDate = Now` và lưu `CompletedPoints`.
   - Di chuyển toàn bộ Task chưa `Done` sang đích đã chọn (giữ nguyên tiến độ Subtask, Comment, TimeLog đã ghi nhận và ghi rõ trong `ActivityLog` việc chuyển từ Sprint cũ).
   - Tự động dừng các Work Timer đang chạy (nếu có) trên các Task đã `Done` thuộc Sprint vừa đóng.
6. Hệ thống phát sự kiện SignalR cập nhật giao diện dự án và chuyển PM đến màn hình **Báo cáo tổng kết Sprint (Sprint Report)**.

**Luồng ngoại lệ (Exception Flows):**
- **E1 (Chưa chọn đích chuyển tiếp)**: Còn Task chưa `Done` nhưng chưa chọn nơi chuyển (`BR-06`) -> hệ thống chặn thao tác và yêu cầu chọn đích.
- **E2 (Lỗi giao dịch dữ liệu)**: Nếu có lỗi trong quá trình cập nhật -> Rollback toàn bộ giao dịch, đảm bảo không mất hoặc tách lẻ Task.

---

### 6.3. Đặc tả UC-28 & UC-29: Ghi nhận Thời gian làm việc (Work Timer & Manual TimeLog)

| Mục | Nội dung |
| :--- | :--- |
| **Mã & Tên Use Case** | **UC-28 / UC-29**: Ghi nhận thời gian làm việc (Time Tracking) |
| **Actor chính** | Team Member, Project Manager |
| **Actor phụ** | Background Scheduler |
| **Mô tả** | Cho phép thành viên đo thời gian làm việc thực tế bằng đồng hồ bấm giờ trực tiếp hoặc nhập tay nhật ký thời gian cho từng Task. |
| **Tiền điều kiện** | Người dùng đã đăng nhập, có vai trò `Member` hoặc `PM` trong dự án; Task thuộc Sprint chưa bị đóng (`Completed`) và dự án không bị `Archived`. |
| **Hậu điều kiện** | Bản ghi `TimeLog` được lưu; tổng `LoggedHours` trên Task được cập nhật lại; nếu vượt `EstimateHours` hệ thống hiển thị cảnh báo quá giờ ước lượng. |

**Luồng sự kiện chính A — Bấm giờ trực tiếp (Work Timer - UC-28):**
1. Trong chi tiết Task (hoặc thẻ trên Kanban), người dùng nhấn **"Bắt đầu bấm giờ (Start Timer)"**.
2. Hệ thống kiểm tra người dùng có đang chạy Timer nào khác không (`BR-07`).
3. Hệ thống tạo phiên đếm giờ (`ActiveTimer`) với `StartedAt = Now` và hiển thị bộ đếm thời gian chạy trực tiếp trên thanh điều hướng.
4. Khi hoàn tất phiên làm việc, người dùng nhấn **"Dừng (Stop)"** và nhập ghi chú ngắn (tùy chọn).
5. Hệ thống tính `DurationMinutes = Now - StartedAt`, lưu bản ghi `TimeLog`, xóa `ActiveTimer` và cập nhật lại tổng thời gian thực tế (`TotalLoggedHours`) của Task.

**Luồng sự kiện chính B — Nhập thủ công (Manual TimeLog - UC-29):**
1. Người dùng mở tab **Time Tracking** trong chi tiết Task và chọn **"Ghi nhận giờ làm"**.
2. Người dùng nhập thời lượng (giờ/phút), ngày làm việc và mô tả nội dung thực hiện, sau đó nhấn **"Lưu"**.
3. Hệ thống kiểm tra thời lượng `> 0`, ngày làm việc hợp lệ và trạng thái khóa của Task (`BR-06`, `BR-07`).
4. Hệ thống lưu bản ghi `TimeLog`, cộng dồn vào `TotalLoggedHours` của Task và ghi `ActivityLog`.

**Luồng rẽ nhánh & Ngoại lệ:**
- **A1 (Đang có Timer khác chạy)**: Tại bước 2 của UC-28, hệ thống cảnh báo người dùng đang chạy Timer ở Task X và hỏi *"Dừng & lưu Timer ở Task X để bắt đầu Timer mới?"*. Nếu đồng ý, hệ thống tự động chốt `TimeLog` cũ rồi bật Timer mới.
- **A2 (Quên tắt Timer)**: Background Scheduler phát hiện `ActiveTimer` chạy vượt ngưỡng tối đa (ví dụ > 12 giờ) -> tự động tạm dừng, đánh dấu cần xác nhận và gửi thông báo cho người dùng điều chỉnh lại thời lượng chính xác.
- **E1 (Sửa/Xóa TimeLog không hợp lệ)**: Người dùng cố sửa `TimeLog` của thành viên khác hoặc của Task đã khóa sau khi đóng Sprint -> hệ thống từ chối (`403 Forbidden` / `400 Bad Request`).
