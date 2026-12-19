using Aligno.Domain.Enums;

namespace Aligno.Infrastructure.Ml;

/// <summary>
/// Deterministic in-memory Cold-Start Agile/Scrumban dataset generator (bilingual Vietnamese + English).
/// NEVER inserts rows into Supabase PostgreSQL; exists strictly in RAM during ML.NET training.
/// </summary>
public static class SyntheticAgileDatasetGenerator
{
    private const int FixedSeed = 42;

    public static List<DelayRiskInput> GenerateDelayRiskSamples(int count = 360)
    {
        var rng = new Random(FixedSeed);
        var list = new List<DelayRiskInput>(count);

        for (var i = 0; i < count; i++)
        {
            var taskType = rng.Next(1, 4); // 1=Story, 2=Task, 3=Bug
            var priority = rng.Next(1, 5); // 1=Low, 2=Medium, 3=High, 4=Urgent
            var estimateHours = taskType switch
            {
                1 => NextFloat(rng, 8f, 32f),
                2 => NextFloat(rng, 2f, 16f),
                _ => NextFloat(rng, 1f, 12f)
            };

            var daysUntilDue = NextFloat(rng, -2f, 18f);
            var progressRatio = NextFloat(rng, 0f, 0.95f);
            var loggedRatio = NextFloat(rng, 0f, 1.85f);
            var reopenCount = rng.NextDouble() < 0.70 ? 0f : (rng.NextDouble() < 0.72 ? 1f : rng.Next(2, 4));
            var openBlockers = rng.NextDouble() < 0.74 ? 0f : (rng.NextDouble() < 0.70 ? 1f : rng.Next(2, 4));
            var assigneeWip = rng.Next(1, 9);
            var assigneeOnTime = NextFloat(rng, 0.40f, 0.98f);
            var taskAgeDays = NextFloat(rng, 0.5f, 22f);

            // Grounded Agile delay risk logit
            var remainingEffortDays = estimateHours * (1f - progressRatio) / 5.5f;
            var slackDays = daysUntilDue - remainingEffortDays;

            var logit = -0.75f;
            if (daysUntilDue < 0f) logit += 2.6f;
            else if (slackDays < 0f) logit += Math.Clamp(-slackDays * 0.65f, 0f, 2.4f);
            else logit -= Math.Clamp(slackDays * 0.22f, 0f, 1.8f);

            logit += openBlockers * 1.15f;
            logit += reopenCount * 0.85f;
            logit += Math.Max(0f, assigneeWip - 3f) * 0.42f;
            logit += (0.80f - assigneeOnTime) * 2.9f;
            logit += Math.Max(0f, loggedRatio - 0.95f) * 1.3f;
            logit += (1f - progressRatio) * (taskAgeDays > 8f ? 0.85f : 0.2f);
            logit += priority >= 3 && progressRatio < 0.35f ? 0.35f : 0f;

            // Realistic label noise
            logit += NextGaussian(rng, 0f, 0.28f);
            var prob = 1f / (1f + MathF.Exp(-logit));
            var isDelayed = rng.NextDouble() < prob;

            list.Add(new DelayRiskInput
            {
                TaskTypeCode = taskType,
                PriorityLevel = priority,
                EstimateHours = MathF.Round(estimateHours, 1),
                DaysUntilDue = MathF.Round(daysUntilDue, 1),
                ProgressRatio = MathF.Round(progressRatio, 2),
                LoggedToEstimateRatio = MathF.Round(loggedRatio, 2),
                ReopenCount = reopenCount,
                OpenBlockerCount = openBlockers,
                AssigneeActiveTaskCount = assigneeWip,
                AssigneeHistoricalOnTimeRate = MathF.Round(assigneeOnTime, 2),
                TaskAgeDays = MathF.Round(taskAgeDays, 1),
                SampleWeight = 1f,
                IsDelayed = isDelayed
            });
        }

        return list;
    }

    public static List<RejectionRiskInput> GenerateRejectionRiskSamples(int count = 360)
    {
        var rng = new Random(FixedSeed + 101);
        var list = new List<RejectionRiskInput>(count);

        for (var i = 0; i < count; i++)
        {
            var taskType = rng.Next(1, 4);
            var priority = rng.Next(1, 5);
            var estimateHours = NextFloat(rng, 1f, 24f);
            var descLen = rng.Next(10, 620);
            var subtaskCount = rng.Next(0, 7);
            var subtaskCompletion = subtaskCount == 0
                ? (rng.NextDouble() < 0.6 ? 1f : 0.5f)
                : NextFloat(rng, 0.2f, 1.0f);
            var hasAttachment = rng.NextDouble() < 0.52 ? 1f : 0f;
            var assigneeRejectRate = NextFloat(rng, 0.03f, 0.55f);
            var priorReopen = rng.NextDouble() < 0.72 ? 0f : rng.Next(1, 4);
            var loggedHours = NextFloat(rng, 0f, estimateHours * 1.3f);

            var logit = -1.15f;
            if (hasAttachment < 0.5f) logit += 0.95f;
            if (descLen < 55) logit += 1.05f;
            else if (descLen > 180) logit -= 0.45f;
            if (subtaskCount > 0 && subtaskCompletion < 0.85f) logit += (1f - subtaskCompletion) * 2.2f;
            logit += (assigneeRejectRate - 0.15f) * 4.2f;
            logit += priorReopen * 0.95f;
            if (estimateHours >= 6f && loggedHours < estimateHours * 0.25f) logit += 0.90f; // rushed submission
            if (taskType == (int)TaskType.Bug && hasAttachment < 0.5f) logit += 0.45f;

            logit += NextGaussian(rng, 0f, 0.28f);
            var prob = 1f / (1f + MathF.Exp(-logit));
            var wasRejected = rng.NextDouble() < prob;

            list.Add(new RejectionRiskInput
            {
                TaskTypeCode = taskType,
                PriorityLevel = priority,
                EstimateHours = MathF.Round(estimateHours, 1),
                DescriptionLength = descLen,
                SubtaskCount = subtaskCount,
                SubtaskCompletionRate = MathF.Round(subtaskCompletion, 2),
                HasAttachmentEvidence = hasAttachment,
                AssigneeHistoricalRejectionRate = MathF.Round(assigneeRejectRate, 2),
                PriorReopenCount = priorReopen,
                LoggedHours = MathF.Round(loggedHours, 1),
                SampleWeight = 1f,
                WasRejected = wasRejected
            });
        }

        return list;
    }

    public static List<TaskTextInput> GenerateTaskTextAndEffortSamples()
    {
        var rng = new Random(FixedSeed + 202);
        var list = new List<TaskTextInput>(384);

        // Domain modules for rich Vietnamese + English combinations
        var modules = new[]
        {
            "đăng nhập JWT", "thanh toán online", "bảng Kanban realtime", "thông báo SignalR",
            "báo cáo xuất Excel", "quản lý người dùng", "phân quyền RBAC", "tìm kiếm công việc",
            "đính kèm tài liệu", "đồng bộ PostgreSQL", "Sprint Burn-down", "giao diện mobile",
            "authentication API", "payment gateway", "notification hub", "dashboard analytics"
        };

        var bugTemplates = new (string Prefix, string Desc, TaskPriority Prio, float MinH, float MaxH)[]
        {
            ("Khẩn cấp: sửa lỗi crash 500 trên production ở", "Hệ thống bị lỗi 500 liên tục khi người dùng thao tác, gây gián đoạn dịch vụ khẩn cấp cần hotfix ngay lập tức", TaskPriority.Urgent, 2.5f, 6.5f),
            ("Hotfix lỗi bảo mật rò rỉ token tại", "Phát hiện lỗ hổng xác thực nghiêm trọng chặn release production, cần vá gấp và kiểm tra toàn diện", TaskPriority.Urgent, 3.0f, 8.0f),
            ("Sửa lỗi mất dữ liệu nghiêm trọng khi lưu", "Dữ liệu bị ghi đè sai sau khi thao tác đồng thời, lỗi crash dữ liệu khẩn cấp mức urgent", TaskPriority.Urgent, 4.0f, 9.0f),
            ("Fix bug lỗi không lưu được dữ liệu ở", "Người dùng bấm lưu nhưng trả về lỗi 400/500, cần debug truy vấn EF Core và sửa lỗi gấp", TaskPriority.High, 2.0f, 5.5f),
            ("Sửa lỗi sai phân quyền không truy cập được", "Tài khoản thành viên gặp lỗi 403 hoặc hiển thị nhầm dữ liệu workspace khác, ưu tiên cao xử lý sớm", TaskPriority.High, 2.5f, 6.0f),
            ("Khắc phục lỗi chậm tải timeout truy vấn", "API phản hồi quá 10 giây gây timeout, cần tối ưu index và sửa lỗi N+1 query ưu tiên cao", TaskPriority.High, 3.0f, 7.5f),
            ("Fix bug vỡ layout giao diện trên màn hình nhỏ của", "Các nút bấm bị tràn khung trên điện thoại và tablet, cần chỉnh sửa CSS responsive", TaskPriority.Medium, 1.5f, 4.0f),
            ("Sửa lỗi hiển thị sai định dạng ngày giờ tại", "Lệch múi giờ UTC so với giờ Việt Nam trong bảng chi tiết, cần chuẩn hóa lại bộ định dạng", TaskPriority.Medium, 1.5f, 3.5f),
            ("Fix lỗi chính tả và thông báo cảnh báo nhỏ ở", "Thông báo lỗi tiếng Việt còn thiếu dấu và sai chính tả nhỏ, không ảnh hưởng luồng chính", TaskPriority.Low, 0.5f, 1.5f)
        };

        var storyTemplates = new (string Prefix, string Desc, TaskPriority Prio, float MinH, float MaxH)[]
        {
            ("Xây dựng tính năng toàn diện cho phân hệ", "Thiết kế kiến trúc đầy đủ từ database schema, REST API, phân quyền và giao diện người dùng end-to-end cho epic chính", TaskPriority.High, 16.0f, 28.0f),
            ("Thiết kế luồng nghiệp vụ mới tích hợp", "Người dùng có thể cấu hình và theo dõi toàn bộ quy trình làm việc tự động, bao gồm thông báo realtime và kiểm thử chấp nhận", TaskPriority.High, 12.0f, 22.0f),
            ("Phát triển module quản trị và thống kê cho", "Xây dựng dashboard trực quan với biểu đồ, bộ lọc đa chiều và xuất báo cáo phục vụ quản lý dự án", TaskPriority.Medium, 10.0f, 20.0f),
            ("User Story: nâng cấp trải nghiệm người dùng cho", "Cải tiến toàn bộ luồng tương tác, bổ sung bộ lọc thông minh, kéo thả mượt mà và đồng bộ đa thiết bị", TaskPriority.Medium, 9.0f, 18.0f),
            ("Xây dựng tính năng cảnh báo khẩn cấp và kiểm soát rủi ro", "Yêu cầu nghiệp vụ ưu tiên chặn release: tự động phát hiện sự cố và đẩy cảnh báo tức thì cho PM", TaskPriority.Urgent, 14.0f, 24.0f),
            ("Khởi tạo tính năng tùy chỉnh giao diện và chủ đề cho", "Cho phép người dùng cá nhân hóa màu sắc, bố cục hiển thị nâng cao không ảnh hưởng tiến độ chính", TaskPriority.Low, 6.0f, 12.0f)
        };

        var taskTemplates = new (string Prefix, string Desc, TaskPriority Prio, float MinH, float MaxH)[]
        {
            ("Viết REST API và service xử lý cho", "Triển khai controller, DTO, FluentValidation và unit test cho các endpoint CRUD chính", TaskPriority.Medium, 4.0f, 9.0f),
            ("Thiết kế bảng CSDL và tạo EF Core migration cho", "Bổ sung entity, khóa ngoại, index tối ưu trên PostgreSQL và kiểm tra tính toàn vẹn dữ liệu", TaskPriority.High, 3.5f, 8.0f),
            ("Cấu hình CI/CD Docker và triển khai Render cho", "Cập nhật Dockerfile, biến môi trường, health check và kiểm thử deploy tự động lên môi trường cloud", TaskPriority.High, 3.0f, 7.0f),
            ("Tích hợp giao diện frontend gọi API cho", "Kết nối dữ liệu thật từ backend, xử lý trạng thái loading, phân trang và hiển thị toast phản hồi", TaskPriority.Medium, 4.0f, 8.5f),
            ("Viết kịch bản kiểm thử tích hợp E2E cho", "Tự động hóa bộ test xác nhận luồng hoạt động chính, kiểm tra phân quyền 403 và độ ổn định API", TaskPriority.Medium, 3.0f, 6.5f),
            ("Cấu hình giám sát bảo mật gấp và vá cấu hình CORS cho", "Rà soát khẩn cấp JWT signing key, rate limit và cấu hình bảo mật trước khi mở truy cập công khai", TaskPriority.Urgent, 3.5f, 7.5f),
            ("Cập nhật tài liệu kỹ thuật và hướng dẫn sử dụng", "Bổ sung mô tả endpoint Swagger/Scalar và ghi chú quy trình vận hành cho thành viên mới", TaskPriority.Low, 1.5f, 3.5f),
            ("Tối ưu dọn dẹp mã nguồn và tái cấu trúc nhẹ", "Loại bỏ hàm trùng lặp, chuẩn hóa tên biến và cải thiện khả năng bảo trì mã nguồn", TaskPriority.Low, 2.0f, 4.5f),
            ("Thêm validation kiểm tra đầu vào cho", "Bổ sung kiểm tra trường bắt buộc, giới hạn độ dài chuỗi và thông báo tiếng Việt rõ ràng", TaskPriority.Medium, 1.5f, 3.0f),
            ("Chỉnh sửa màu sắc icon và khoảng cách padding ở", "Tinh chỉnh nhẹ UI theo nhận xét thiết kế, thay đổi nhỏ gọn không ảnh hưởng logic", TaskPriority.Low, 0.5f, 1.5f)
        };

        void Expand(
            (string Prefix, string Desc, TaskPriority Prio, float MinH, float MaxH)[] templates,
            TaskType taskType,
            int targetCount)
        {
            for (var i = 0; i < targetCount; i++)
            {
                var tpl = templates[i % templates.Length];
                var mod = modules[(i + rng.Next(modules.Length)) % modules.Length];
                var subtaskCount = taskType switch
                {
                    TaskType.Story => rng.Next(3, 8),
                    TaskType.Task => rng.Next(0, 5),
                    _ => rng.Next(0, 3)
                };
                var title = $"{tpl.Prefix} {mod}";
                var desc = $"{tpl.Desc}. Phạm vi áp dụng: {mod}.";
                var combined = $"{title} {desc}".ToLowerInvariant();
                var wordCount = combined.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;

                var baseHours = NextFloat(rng, tpl.MinH, tpl.MaxH) + subtaskCount * 0.45f;
                var actualHours = MathF.Round(Math.Clamp(baseHours, 0.5f, 40f), 1);

                list.Add(new TaskTextInput
                {
                    CombinedText = combined,
                    TaskTypeCode = (float)taskType,
                    PriorityLevel = (float)tpl.Prio,
                    DescriptionWordCount = wordCount,
                    SubtaskCount = subtaskCount,
                    SampleWeight = 1f,
                    TaskTypeLabel = taskType.ToString(),
                    PriorityLabel = tpl.Prio.ToString(),
                    ActualHours = actualHours
                });
            }
        }

        // Balanced 120 samples per TaskType (360 rows total, covering all 3 TaskTypes & 4 Priorities)
        Expand(bugTemplates, TaskType.Bug, 120);
        Expand(storyTemplates, TaskType.Story, 120);
        Expand(taskTemplates, TaskType.Task, 120);

        // Deterministic Fisher-Yates shuffle for i.i.d. train/test splitting
        for (var i = list.Count - 1; i > 0; i--)
        {
            var j = rng.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }

        return list;
    }

    /// <summary>
    /// Generates ~300 balanced bilingual (Vietnamese + English) training queries across 10 assistant intents
    /// for Model #6 (AssistantIntentClassifier). Exists strictly in RAM during training.
    /// </summary>
    public static List<AssistantIntentInput> GenerateAssistantIntentSamples()
    {
        var rng = new Random(FixedSeed + 303);
        var byIntent = new Dictionary<string, string[]>
        {
            ["MyTasksStatus"] =
            [
                "hôm nay tôi còn mấy việc chưa xong",
                "liệt kê việc của tôi đang làm",
                "tôi có công việc nào sắp trễ hạn không",
                "việc của tôi hiện tại có gì cần ưu tiên",
                "xem danh sách task được giao cho tôi",
                "tôi còn bao nhiêu đầu việc đang mở",
                "công việc cá nhân của tôi hôm nay",
                "những việc tôi chưa hoàn thành trong team này",
                "tôi có task nào bị quá hạn deadline không",
                "kiểm tra việc tôi phải làm trong tuần này",
                "việc được giao cho mình gồm những gì",
                "mình còn mấy task chưa nộp duyệt",
                "my tasks status today",
                "what tasks are assigned to me",
                "show my overdue tasks and open work",
                "list my pending tasks in this workspace",
                "tôi cần làm gì tiếp theo hôm nay",
                "xem nhanh danh sách việc của tôi",
                "có task nào của tôi bị trễ hạn không",
                "mình đang phụ trách những công việc nào",
                "tóm tắt công việc cá nhân đang mở của tôi",
                "nhắc tôi các đầu việc cần làm gấp hôm nay",
                "việc của tôi còn bao nhiêu phần chưa xong",
                "cho tôi xem các task của tôi đang thực hiện",
                "my open work items and deadlines",
                "tôi có bao nhiêu task trong mục việc của tôi",
                "kiểm tra deadline các việc được giao cho mình",
                "các công việc đang gán cho tôi là gì",
                "xem các đầu việc tôi phải hoàn tất sớm",
                "danh sách task cá nhân chưa hoàn tất"
            ],
            ["ProjectRisks"] =
            [
                "công việc nào đang có nguy cơ trễ hạn cao nhất",
                "phân tích rủi ro trễ hạn của dự án hiện tại",
                "task nào dễ bị trễ deadline nhất trong dự án",
                "dự án có cảnh báo rủi ro ml nào không",
                "liệt kê các công việc rủi ro cao và nguyên nhân",
                "những task nào dễ bị pm từ chối duyệt nhất",
                "kiểm tra xác suất trễ hạn các đầu việc đang mở",
                "mô hình ml dự báo việc nào có nguy cơ trễ",
                "cảnh báo rủi ro dự án hôm nay",
                "có công việc nào đang bị chặn và dễ trễ không",
                "top công việc rủi ro trễ hạn cần xử lý gấp",
                "đánh giá nguy cơ trễ tiến độ và bị từ chối",
                "which tasks have the highest delay risk",
                "analyze project delay and rejection risks",
                "show high risk tasks predicted by ml",
                "what tasks are likely to miss deadline",
                "task nào nguy cơ cao nhất cần pm can thiệp",
                "dự báo rủi ro bằng machine learning cho dự án",
                "xem các công việc đang gặp rủi ro trễ hạn",
                "tại sao các công việc này có nguy cơ trễ cao",
                "báo cáo rủi ro công việc đang mở",
                "những đầu việc nào có khả năng bị reject khi review",
                "kiểm tra cảnh báo trễ hạn ml của dự án",
                "liệt kê task rủi ro trung bình và cao",
                "dự án đang có bao nhiêu việc rủi ro trễ hạn",
                "risk analysis for open tasks in this project",
                "cảnh báo công việc có nguy cơ quá hạn",
                "những việc nào dễ trượt deadline tuần này",
                "xem phân tích nguy cơ trễ hạn và lý do",
                "task nào cần chú ý vì rủi ro cao"
            ],
            ["PendingReviews"] =
            [
                "có công việc nào đang chờ pm duyệt không",
                "liệt kê danh sách task đang chờ duyệt",
                "hàng chờ kiểm duyệt của pm hiện có bao nhiêu việc",
                "những công việc nào đang ở cột in review",
                "xem các task thành viên vừa nộp hoàn thành",
                "có bao nhiêu việc đang chờ phê duyệt sang done",
                "kiểm tra danh sách công việc cần pm review",
                "những đầu việc nào cần kiểm tra nội dung để duyệt",
                "task nào đang đợi duyệt từ project manager",
                "show all tasks waiting for pm review",
                "list in review tasks needing approval",
                "what work items are pending approval right now",
                "xem hàng chờ duyệt công việc của dự án",
                "có task nào nộp duyệt rồi mà chưa được duyệt không",
                "danh sách việc đang ở trạng thái chờ duyệt",
                "công việc nào thành viên đã đánh dấu hoàn thành",
                "pm cần duyệt những task nào hôm nay",
                "kiểm tra các công việc chờ duyệt in review",
                "còn mấy công việc đang đợi pm phê duyệt",
                "pending review queue in current project",
                "xem các đầu việc đã nộp chờ kiểm duyệt",
                "liệt kê task ở cột chờ duyệt để tôi xem",
                "những việc nào đang đợi xác nhận hoàn thành",
                "cho xem danh sách task chờ pm kiểm tra",
                "review queue tasks waiting for done approval",
                "công việc nào đang chờ duyệt nội dung",
                "kiểm tra số lượng task in review hiện tại",
                "có bao nhiêu bài nộp chờ pm duyệt hôm nay",
                "danh sách các task cần pm duyệt hoặc từ chối",
                "xem nhanh các công việc đang chờ phê duyệt"
            ],
            ["ProjectOverview"] =
            [
                "tóm tắt tiến độ dự án hiện tại giúp tôi",
                "dự án đã hoàn thành được bao nhiêu phần trăm rồi",
                "tổng quan tình hình dự án hôm nay thế nào",
                "báo cáo nhanh số lượng việc đã xong và còn lại",
                "tình trạng tổng thể của dự án hiện tại",
                "dự án có tổng cộng bao nhiêu công việc và đã done mấy việc",
                "cho tôi xem tổng quan tiến độ và tỷ lệ từ chối duyệt",
                "project overview and completion summary",
                "how much progress has this project made",
                "summarize current project status and metrics",
                "báo cáo tiến độ hoàn thành dự án",
                "tỷ lệ hoàn tất công việc của dự án hiện là bao nhiêu",
                "xem nhanh kpi tổng quan dự án",
                "dự án hiện còn bao nhiêu việc đang mở và quá hạn",
                "tình hình thực hiện dự án có ổn không",
                "thống kê số task todo in progress in review done",
                "tóm tắt báo cáo dự án để gửi quản lý",
                "give me a quick summary of the project",
                "tiến độ chung của dự án đang ở mức nào",
                "tổng hợp số liệu hoàn thành của dự án hiện tại",
                "xem bức tranh tổng quan tiến độ dự án",
                "dự án có bao nhiêu lượt duyệt và tỷ lệ bị từ chối",
                "báo cáo ngắn gọn về trạng thái dự án",
                "overall project progress percentage and stats",
                "đánh giá nhanh tiến độ hiện tại của dự án",
                "thống kê nhanh tình hình công việc toàn dự án",
                "hiện dự án đang có bao nhiêu việc cần làm và đang làm",
                "tổng quan số giờ ước lượng và giờ làm thực tế của dự án",
                "cho biết tiến độ hiện tại của dự án này",
                "summary of done open and overdue tasks"
            ],
            ["TeamWorkload"] =
            [
                "ai đang làm nhiều việc nhất trong dự án",
                "thành viên nào đang bị quá tải công việc",
                "phân bổ công việc theo từng thành viên thế nào",
                "xem khối lượng việc của các thành viên trong team",
                "ai đang rảnh và ít việc nhất hiện tại",
                "kiểm tra tải công việc wip của cả nhóm",
                "thống kê số việc được giao của mỗi thành viên",
                "có ai trong team đang có nhiều việc quá hạn không",
                "team workload distribution across members",
                "who is overloaded with tasks right now",
                "show member workload and task counts",
                "ai trong dự án hoàn thành nhiều việc nhất",
                "xem bảng phân bổ đầu việc cho từng người",
                "kiểm tra xem khối lượng việc chia có đều không",
                "thành viên nào đang gánh tải cao nhất",
                "mỗi người trong dự án đang phụ trách bao nhiêu task",
                "có bao nhiêu công việc chưa phân công cho ai",
                "workload summary by project member",
                "so sánh số việc đang làm của các thành viên",
                "xem tải làm việc hiện tại của đội ngũ",
                "ai đang giữ nhiều công việc đang mở nhất",
                "báo cáo phân bổ nhân sự và tải công việc",
                "thành viên nào đang còn ít task nhất",
                "check team capacity and active task counts",
                "ai đang bị dồn nhiều việc quá hạn",
                "liệt kê tải công việc từng thành viên trong dự án",
                "xem hiệu suất hoàn thành việc của từng người trong team",
                "nhân sự nào đang quá tải cần san sẻ việc",
                "tình hình chia việc trong nhóm hiện tại ra sao",
                "member task breakdown done overdue and open"
            ],
            ["RecommendAssignee"] =
            [
                "ai phù hợp nhất để làm api thanh toán postgresql",
                "gợi ý người phụ trách cho công việc sửa lỗi đăng nhập",
                "nên giao việc thiết kế giao diện mobile cho ai",
                "giao task tối ưu truy vấn cơ sở dữ liệu cho ai hợp nhất",
                "đề xuất thành viên thích hợp để xử lý tính năng báo cáo excel",
                "chọn giúp tôi người phụ trách tối ưu cho việc cấu hình docker",
                "recommend best assignee for backend jwt security fix",
                "who should i assign the kanban drag and drop bug to",
                "suggest the right team member for signalr realtime feature",
                "tìm người phù hợp nhất trong dự án để giao task viết unit test",
                "nên phân công ai làm module phân quyền rbac",
                "gợi ý nhân sự làm việc tích hợp cổng thanh toán online",
                "ai có kỹ năng khớp nhất để làm task tối ưu hiệu năng api",
                "giao công việc thiết kế trang dashboard cho thành viên nào",
                "đề xuất người làm phù hợp nhất cho lỗi bảo mật token",
                "nhờ ml gợi ý người phụ trách cho việc nâng cấp giao diện",
                "ai hợp để nhận công việc xử lý thông báo realtime",
                "best candidate to work on database migration task",
                "who is the best fit to handle frontend responsive layout",
                "phân công ai xử lý lỗi crash 500 trên production",
                "tư vấn chọn người phụ trách cho công việc triển khai render",
                "nên giao đầu việc viết tài liệu api swagger cho ai",
                "gợi ý thành viên ít tải và đúng chuyên môn để làm api",
                "ai là ứng viên số một cho task tìm kiếm công việc",
                "recommend assignee for fixing notification bug",
                "tìm thành viên phù hợp giao việc kiểm thử tự động e2e",
                "nên để ai phụ trách tính năng xuất báo cáo pdf",
                "chọn ứng viên tốt nhất để làm phần xác thực người dùng",
                "gợi ý người làm cho task tối ưu hóa truy vấn sql",
                "giao việc sửa lỗi giỏ hàng cho ai là hợp lý nhất"
            ],
            ["EstimateAndClassifyTask"] =
            [
                "ước lượng giúp tôi task khẩn cấp sửa lỗi crash 500 đăng nhập",
                "phân loại và ước lượng giờ cho công việc thiết kế module báo cáo",
                "task sửa lỗi thanh toán mất khoảng mấy giờ",
                "đánh giá độ ưu tiên và loại công việc cho việc xây dựng trang quản trị",
                "ước tính thời gian hoàn thành cho việc viết rest api quản lý người dùng",
                "gợi ý loại và mức ưu tiên cho task hotfix lỗ hổng bảo mật jwt",
                "estimate hours and priority for urgent production login crash bug",
                "classify task type and effort for building analytics dashboard",
                "predict story points and hours for database migration task",
                "công việc tối ưu giao diện responsive điện thoại mất bao lâu",
                "nhờ ml ước lượng giờ làm cho tính năng tích hợp signalr realtime",
                "phân loại giúp tôi việc sửa lỗi chính tả trên nút bấm",
                "task xây dựng tính năng xuất báo cáo excel nên để ưu tiên nào và mấy giờ",
                "ước lượng story points cho việc cấu hình ci cd docker",
                "dự đoán loại công việc và thời gian cho lỗi timeout truy vấn",
                "tạo gợi ý ml cho công việc phát triển module quản lý dự án",
                "việc thêm bộ lọc tìm kiếm nâng cao tốn khoảng bao nhiêu tiếng",
                "how many hours will fixing a critical database crash take",
                "suggest task type priority and estimate for user profile feature",
                "ước lượng công việc viết kịch bản kiểm thử tự động e2e",
                "phân tích mức độ ưu tiên cho lỗi mất dữ liệu khi lưu đồng thời",
                "dự báo giờ hoàn thành cho tính năng thông báo đẩy toàn hệ thống",
                "gợi ý phân loại task cập nhật màu sắc và biểu tượng giao diện",
                "ước tính công sức cho việc xây dựng phân hệ quản trị người dùng",
                "task sửa lỗi 403 sai phân quyền thuộc loại gì và mất mấy giờ",
                "predict effort hours for implementing oauth login flow",
                "định mức thời gian cho đầu việc tích hợp tải tệp đính kèm",
                "ước lượng nhanh cho task xây dựng luồng duyệt công việc pm",
                "phân loại và dự đoán giờ làm cho lỗi không nhận được thông báo",
                "nhờ ước lượng thời gian thực hiện cho việc làm mới giao diện trang chủ"
            ],
            ["TaskLookup"] =
            [
                "kiểm tra chi tiết công việc tkgd-2",
                "xem thông tin của task tkgd-1",
                "trạng thái hiện tại của công việc alg-5 là gì",
                "tkgd-3 đang do ai phụ trách và bao giờ hết hạn",
                "tra cứu nhanh công việc mlp-4",
                "xem rủi ro và tiến độ của task crm-12",
                "check status and details of task tkgd-2",
                "look up task alg-10",
                "what is the risk score for task prj-7",
                "tìm giúp tôi thông tin đầu việc tkgd-4",
                "task dev-8 đang ở cột nào rồi",
                "cho tôi xem chi tiết mã công việc api-15",
                "kiểm tra hạn chót của công việc web-3",
                "xem trạng thái duyệt của task tkgd-2",
                "ai đang làm công việc app-9",
                "công việc ui-6 đã hoàn thành chưa",
                "tra cứu thông tin chi tiết mã task ux-11",
                "show details of issue alg-2",
                "inspect task tkgd-1 risk and assignee",
                "thông tin về mã việc be-21",
                "kiểm tra xem task fe-14 có bị trễ không",
                "tkgd-2 có nguy cơ bị từ chối không",
                "xem nhanh tiến độ mã công việc qa-4",
                "công việc sys-7 hiện đang ở trạng thái gì",
                "tìm kiếm nhanh task theo mã ops-2",
                "detail summary for task core-9",
                "xem mô tả và hạn chót của tkgd-5",
                "mã việc ml-1 đang giao cho ai",
                "check deadline and status for task tkgd-3",
                "cho xem tình trạng công việc prj-1"
            ],
            ["AdminSystemSummary"] =
            [
                "thống kê toàn hệ thống hôm nay thế nào",
                "xem trạng thái các mô hình machine learning hiện tại",
                "hệ thống hiện có bao nhiêu tài khoản và workspace",
                "có tài khoản người dùng nào đang bị khóa không",
                "tổng quan quản trị hệ thống và độ chính xác mô hình ml",
                "kiểm tra sức khỏe toàn nền tảng aligno",
                "báo cáo nhanh cho system admin về users workspaces và projects",
                "system admin dashboard summary and ml model status",
                "how many users workspaces and suspended accounts exist",
                "check status and accuracy of all ml models",
                "xem số lượng kết nối realtime và dung lượng lưu trữ toàn hệ thống",
                "có bao nhiêu tài khoản admin và người dùng mới 7 ngày qua",
                "tình trạng huấn luyện mô hình ml.net đang ở chế độ nào",
                "liệt kê tổng quan các workspace bị xóa mềm và dự án lưu trữ",
                "kiểm tra chỉ số auc và mae của các mô hình ml hệ thống",
                "admin overview report for entire platform",
                "show mlops metrics and model readiness",
                "hệ thống có bao nhiêu dự án và công việc trên toàn bộ các team",
                "kiểm tra nhật ký quản trị và tình trạng bảo mật gần đây",
                "thống kê số người dùng active và pending verification",
                "báo cáo tổng hợp cấp quản trị viên hệ thống",
                "xem dữ liệu dashboard của system admin",
                "mô hình ml đã chuyển sang chế độ hybrid hay real data chưa",
                "platform wide statistics for system administrator",
                "tình trạng hoạt động của 6 mô hình ml.net",
                "toàn hệ thống hiện có bao nhiêu team đang chạy",
                "kiểm tra xem có user nào đang bị suspended không",
                "tóm tắt tình hình vận hành toàn hệ thống cho admin",
                "xem nhanh thông số mlops và độ chính xác dự báo",
                "system health users count and ml training summary"
            ],
            ["HelpAndCapabilities"] =
            [
                "xin chào bạn",
                "chào trợ lý ai",
                "bạn có thể làm được những gì",
                "hướng dẫn tôi cách sử dụng trợ lý aligno",
                "bạn hỗ trợ các chức năng nào",
                "giúp tôi với",
                "hello aligno assistant",
                "hi what can you help me with",
                "help me understand your capabilities",
                "tôi có thể hỏi bạn những câu hỏi gì",
                "giới thiệu về trợ lý ai ml.net của aligno",
                "bạn biết làm gì vậy",
                "hướng dẫn dùng chatbox ai",
                "chào buổi sáng trợ lý",
                "cho tôi xem các câu lệnh gợi ý",
                "list what you can do",
                "how do i use this ai chatbox",
                "bạn có thể giúp gì cho quản lý dự án",
                "trợ lý này hỗ trợ những tính năng nào",
                "xin chào cho hỏi cách dùng",
                "menu chức năng của trợ lý ai",
                "bắt đầu như thế nào",
                "bạn hoạt động dựa trên công nghệ gì",
                "tôi nên hỏi gì bây giờ",
                "gợi ý các câu hỏi mẫu cho tôi",
                "hey assistant",
                "chào bạn nhé",
                "cần trợ giúp sử dụng hệ thống",
                "what commands or questions do you support",
                "giải thích cách hoạt động của trợ lý dự án"
            ],
            ["CreateTaskAutonomous"] =
            [
                "tạo công việc sửa lỗi đăng nhập 500 trên production",
                "tạo giúp tôi task viết api thanh toán postgresql hạn ngày mai",
                "tạo task mới thiết kế giao diện trang báo cáo với nội dung biểu đồ doanh thu",
                "tôi muốn tạo công việc tối ưu truy vấn cơ sở dữ liệu giao cho lanh1",
                "thêm công việc mới hotfix lỗi bảo mật jwt mức khẩn cấp hạn thứ 6",
                "tạo đầu việc kiểm thử tự động e2e luồng duyệt pm hạn 3 ngày nữa",
                "lập công việc mới nâng cấp trang chủ responsive trên điện thoại",
                "tạo ngay task sửa lỗi không gửi được thông báo signalr ưu tiên cao",
                "tạo một công việc mới xây dựng chức năng xuất báo cáo excel",
                "thêm giúp tôi task dọn dẹp mã nguồn và thêm validation đầu vào",
                "create a new task fix login 500 error assign to backend dev due tomorrow",
                "add task implement payment api with description integrate stripe webhook",
                "create task redesign dashboard layout high priority due next week",
                "tạo công việc với nội dung viết tài liệu hướng dẫn sử dụng hệ thống",
                "tôi cần tạo task xử lý lỗi mất dữ liệu khi kéo thả kanban gấp",
                "tạo mới công việc cấu hình docker và deploy tự động lên render",
                "thêm đầu việc mới phân quyền quản trị viên hệ thống hạn tuần sau",
                "tạo giúp công việc thiết kế màn hình hồ sơ cá nhân và đổi mật khẩu",
                "tạo task kiểm tra bảo mật cors và giới hạn tốc độ api hạn 25/12",
                "tôi muốn thêm công việc sửa lỗi vỡ giao diện trên mobile với nội dung căn chỉnh nút bấm",
                "tạo việc mới tích hợp gửi email xác thực tài khoản ưu tiên trung bình",
                "lên lịch tạo task tối ưu tốc độ tải bảng công việc kanban",
                "khởi tạo công việc xây dựng trang quản lý thành viên workspace",
                "tạo nhanh task sửa lỗi chính tả thông báo tiếng việt ưu tiên thấp",
                "add a new bug task fix crash when uploading large attachment",
                "create feature story build realtime notification center due in 5 days",
                "tạo công việc tự động phân công người làm cho tính năng tìm kiếm nâng cao",
                "tạo task mới với mô tả bổ sung bộ lọc theo người phụ trách và trạng thái",
                "giúp tôi tạo công việc hoàn thiện slide báo cáo và tài liệu kiến trúc",
                "thêm một task mới vá lỗi 403 sai quyền truy cập dự án riêng tư"
            ]
        };

        var list = new List<AssistantIntentInput>(990);
        var politePrefixes = new[] { "", "cho tôi biết ", "hãy kiểm tra ", "giúp tôi xem " };
        var politeSuffixes = new[] { "", " giúp tôi", " ngay bây giờ", " hôm nay" };

        foreach (var kv in byIntent)
        {
            var baseSamples = kv.Value;
            // Original 30 diverse utterances
            foreach (var sample in baseSamples)
            {
                list.Add(new AssistantIntentInput
                {
                    QueryText = sample.Trim().ToLowerInvariant(),
                    IntentLabel = kv.Key
                });
            }
            // Add 60 realistic conversational variations per intent (total = 90/intent = 900 rows)
            for (var i = 0; i < 60; i++)
            {
                var core = baseSamples[i % baseSamples.Length].Trim().ToLowerInvariant();
                var pref = politePrefixes[(i / 15) % politePrefixes.Length];
                var suff = politeSuffixes[i % politeSuffixes.Length];
                var isEnglish = core.StartsWith("my ") || core.StartsWith("what ") || core.StartsWith("show ") ||
                                core.StartsWith("list ") || core.StartsWith("which ") || core.StartsWith("analyze ") ||
                                core.StartsWith("risk ") || core.StartsWith("pending ") || core.StartsWith("review ") ||
                                core.StartsWith("project ") || core.StartsWith("how ") || core.StartsWith("summarize ") ||
                                core.StartsWith("give ") || core.StartsWith("overall ") || core.StartsWith("summary ") ||
                                core.StartsWith("team ") || core.StartsWith("who ") || core.StartsWith("workload ") ||
                                core.StartsWith("check ") || core.StartsWith("member ") || core.StartsWith("recommend ") ||
                                core.StartsWith("suggest ") || core.StartsWith("best ") || core.StartsWith("estimate ") ||
                                core.StartsWith("classify ") || core.StartsWith("predict ") || core.StartsWith("look ") ||
                                core.StartsWith("inspect ") || core.StartsWith("detail ") || core.StartsWith("system ") ||
                                core.StartsWith("admin ") || core.StartsWith("platform ") || core.StartsWith("hello ") ||
                                core.StartsWith("hi ") || core.StartsWith("help ") || core.StartsWith("hey ") ||
                                core.StartsWith("create ") || core.StartsWith("add ");

                var variant = isEnglish
                    ? (i % 2 == 0 ? $"please {core}" : $"{core} right now")
                    : $"{pref}{core}{suff}".Trim();

                list.Add(new AssistantIntentInput
                {
                    QueryText = variant,
                    IntentLabel = kv.Key
                });
            }
        }

        // Deterministic Fisher-Yates shuffle
        for (var i = list.Count - 1; i > 0; i--)
        {
            var j = rng.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }

        return list;
    }

    private static float NextFloat(Random rng, float min, float max) =>
        min + (float)rng.NextDouble() * (max - min);

    private static float NextGaussian(Random rng, float mean, float stdDev)
    {
        var u1 = 1.0 - rng.NextDouble();
        var u2 = 1.0 - rng.NextDouble();
        var randStdNormal = Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Sin(2.0 * Math.PI * u2);
        return mean + stdDev * (float)randStdNormal;
    }
}
