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
