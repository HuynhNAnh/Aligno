using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using Aligno.Application.DTOs.Ml;
using Microsoft.ML;
using Microsoft.ML.Data;
using Microsoft.ML.Trainers.FastTree;
using Microsoft.ML.Transforms.Text;

namespace Aligno.Infrastructure.Ml;

public record TrainingRunSummary(
    string Version,
    string DataMode,
    int RealCompletedTasks,
    long TotalDurationMs,
    List<MlModelMetricsDto> Models);

/// <summary>
/// Thread-safe singleton hosting all 5 compiled ML.NET models with atomic hot-swap,
/// pooled PredictionEngines, Feature Contribution explainability, and TF-IDF similarity.
/// </summary>
public class MlModelRegistry
{
    public static readonly string[] DelayFeatureNames =
    [
        nameof(DelayRiskInput.TaskTypeCode),
        nameof(DelayRiskInput.PriorityLevel),
        nameof(DelayRiskInput.EstimateHours),
        nameof(DelayRiskInput.DaysUntilDue),
        nameof(DelayRiskInput.ProgressRatio),
        nameof(DelayRiskInput.LoggedToEstimateRatio),
        nameof(DelayRiskInput.ReopenCount),
        nameof(DelayRiskInput.OpenBlockerCount),
        nameof(DelayRiskInput.AssigneeActiveTaskCount),
        nameof(DelayRiskInput.AssigneeHistoricalOnTimeRate),
        nameof(DelayRiskInput.TaskAgeDays)
    ];

    public static readonly string[] RejectionFeatureNames =
    [
        nameof(RejectionRiskInput.TaskTypeCode),
        nameof(RejectionRiskInput.PriorityLevel),
        nameof(RejectionRiskInput.EstimateHours),
        nameof(RejectionRiskInput.DescriptionLength),
        nameof(RejectionRiskInput.SubtaskCount),
        nameof(RejectionRiskInput.SubtaskCompletionRate),
        nameof(RejectionRiskInput.HasAttachmentEvidence),
        nameof(RejectionRiskInput.AssigneeHistoricalRejectionRate),
        nameof(RejectionRiskInput.PriorReopenCount),
        nameof(RejectionRiskInput.LoggedHours)
    ];

    private sealed class ModelPool<TIn, TOut> : IDisposable
        where TIn : class
        where TOut : class, new()
    {
        private readonly MLContext _ml;
        private readonly ITransformer _model;
        private readonly ConcurrentBag<PredictionEngine<TIn, TOut>> _bag = [];
        private const int MaxPooled = 4;

        public ModelPool(MLContext ml, ITransformer model)
        {
            _ml = ml;
            _model = model;
        }

        public TOut Predict(TIn input)
        {
            if (!_bag.TryTake(out var engine))
            {
                engine = _ml.Model.CreatePredictionEngine<TIn, TOut>(_model);
            }

            try
            {
                return engine.Predict(input);
            }
            finally
            {
                if (_bag.Count < MaxPooled)
                {
                    _bag.Add(engine);
                }
                else
                {
                    engine.Dispose();
                }
            }
        }

        public void Dispose()
        {
            while (_bag.TryTake(out var engine))
            {
                engine.Dispose();
            }
        }
    }

    private sealed class CompiledModelBundle
    {
        public required string Version { get; init; }
        public required string DataMode { get; init; }
        public required int RealCompletedTasks { get; init; }
        public required DateTime TrainedAtUtc { get; init; }
        public required double EffortMaeHours { get; init; }
        public required List<MlModelMetricsDto> Metrics { get; init; }

        public required ModelPool<DelayRiskInput, BinaryRiskOutput> DelayPool { get; init; }
        public required ModelPool<RejectionRiskInput, BinaryRiskOutput> RejectionPool { get; init; }
        public required ModelPool<TaskTextInput, MulticlassPredictionOutput> TaskTypePool { get; init; }
        public required ModelPool<TaskTextInput, MulticlassPredictionOutput> PriorityPool { get; init; }
        public required ModelPool<TaskTextInput, RegressionPredictionOutput> EffortPool { get; init; }
        public required ModelPool<AssistantIntentInput, MulticlassPredictionOutput> IntentPool { get; init; }
    }

    private readonly SemaphoreSlim _trainLock = new(1, 1);
    private readonly ILogger<MlModelRegistry> _logger;
    private readonly string _modelDir;
    private readonly int _minRealHybrid;
    private readonly int _minRealPure;
    private readonly int _realWeightMultiplier;

    private volatile CompiledModelBundle? _bundle;
    private volatile bool _enabled;
    private volatile int _autoRetrainIntervalHours;
    private int _isTrainingFlag;

    public MlModelRegistry(IConfiguration config, IHostEnvironment env, ILogger<MlModelRegistry> logger)
    {
        _logger = logger;
        _enabled = config.GetValue("Ml:Enabled", true);
        _autoRetrainIntervalHours = Math.Clamp(config.GetValue("Ml:AutoRetrainIntervalHours", 24), 1, 168);
        _minRealHybrid = Math.Max(5, config.GetValue("Ml:MinRealSamplesForHybrid", 15));
        _minRealPure = Math.Max(_minRealHybrid + 10, config.GetValue("Ml:MinRealSamplesForPureReal", 100));
        _realWeightMultiplier = Math.Clamp(config.GetValue("Ml:RealDataWeightMultiplier", 3), 1, 10);

        var relDir = config["Ml:ModelDirectory"] ?? "App_Data/ml-models";
        _modelDir = Path.IsPathRooted(relDir) ? relDir : Path.Combine(env.ContentRootPath, relDir);
    }

    public bool IsEnabled => _enabled;
    public bool IsReady => _bundle is not null;
    public bool IsTrainingInProgress => Volatile.Read(ref _isTrainingFlag) == 1;
    public int AutoRetrainIntervalHours => _autoRetrainIntervalHours;
    public int MinRealSamplesForHybrid => _minRealHybrid;
    public int MinRealSamplesForPureReal => _minRealPure;
    public string CurrentVersion => _bundle?.Version ?? "untrained";
    public string CurrentDataMode => _bundle?.DataMode ?? "ColdStartSynthetic";
    public double EffortMaeHours => _bundle?.EffortMaeHours ?? 2.0;

    public void UpdateConfig(bool enabled, int? autoRetrainIntervalHours)
    {
        _enabled = enabled;
        if (autoRetrainIntervalHours.HasValue)
        {
            _autoRetrainIntervalHours = Math.Clamp(autoRetrainIntervalHours.Value, 1, 168);
        }
    }

    public MlSystemStatusDto GetSystemStatus()
    {
        var b = _bundle;
        if (b is null)
        {
            var placeholders = new List<MlModelMetricsDto>
            {
                MakePlaceholder("delay_risk", "Dự báo rủi ro trễ hạn", "FastTreeBinary", "BinaryClassification"),
                MakePlaceholder("rejection_risk", "Dự báo rủi ro bị PM từ chối", "FastTreeBinary", "BinaryClassification"),
                MakePlaceholder("task_type", "Phân loại loại công việc", "TF-IDF N-gram + LbfgsMaximumEntropy", "MulticlassClassification"),
                MakePlaceholder("priority", "Phân loại mức độ ưu tiên", "TF-IDF N-gram + LbfgsMaximumEntropy", "MulticlassClassification"),
                MakePlaceholder("effort_hours", "Ước lượng giờ hoàn thành", "TF-IDF + SdcaRegression", "Regression"),
                MakePlaceholder("assistant_intent", "Phân loại ý định Trợ lý AI", "TF-IDF N-gram + LbfgsMaximumEntropy", "MulticlassClassification")
            };
            return new MlSystemStatusDto(
                _enabled, IsTrainingInProgress, _autoRetrainIntervalHours,
                _minRealHybrid, _minRealPure, "Pending", 0, null, placeholders);
        }

        return new MlSystemStatusDto(
            _enabled, IsTrainingInProgress, _autoRetrainIntervalHours,
            _minRealHybrid, _minRealPure, b.DataMode, b.RealCompletedTasks, b.TrainedAtUtc, b.Metrics);
    }

    public async Task<TrainingRunSummary> TrainAllModelsAsync(ExtractedTrainingData realData, CancellationToken ct = default)
    {
        await _trainLock.WaitAsync(ct);
        Interlocked.Exchange(ref _isTrainingFlag, 1);
        var totalSw = Stopwatch.StartNew();

        try
        {
            return await Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();

                var ml = new MLContext(seed: 42);
                var now = DateTime.UtcNow;
                var version = $"v{now:yyyyMMdd.HHmmss}";

                var dataMode = DetermineDataMode(realData.RealCompletedTasksCount);
                var includeSynthetic = dataMode != "RealDataOnly";
                var realWeight = dataMode == "HybridBlended" ? (float)_realWeightMultiplier : 1f;

                var metricsList = new List<MlModelMetricsDto>(6);

                // 1A. Delay Risk Model (FastTree Binary + Feature Contributions)
                var (delayModel, delayMetric) = TrainDelayRiskModel(
                    ml, realData.RealDelaySamples, includeSynthetic, realWeight, version, dataMode, now);
                metricsList.Add(delayMetric);

                // 1B. Rejection Risk Model (FastTree Binary + Feature Contributions)
                var (rejectionModel, rejectionMetric) = TrainRejectionRiskModel(
                    ml, realData.RealRejectionSamples, includeSynthetic, realWeight, version, dataMode, now);
                metricsList.Add(rejectionMetric);

                // 2A / 2B / 2C. Text & Effort Models (TF-IDF + SdcaMaximumEntropy / FastTreeRegression)
                var textRows = BuildTextDataset(realData.RealTextEffortSamples, includeSynthetic, realWeight, out var realTextCount, out var synTextCount);

                var (taskTypeModel, taskTypeMetric) = TrainMulticlassTextModel(
                    ml, textRows, nameof(TaskTextInput.TaskTypeLabel),
                    "task_type", "Phân loại loại công việc",
                    includeTaskTypeFeature: false,
                    realTextCount, synTextCount, version, dataMode, now);
                metricsList.Add(taskTypeMetric);

                var (priorityModel, priorityMetric) = TrainMulticlassTextModel(
                    ml, textRows, nameof(TaskTextInput.PriorityLabel),
                    "priority", "Phân loại mức độ ưu tiên",
                    includeTaskTypeFeature: true,
                    realTextCount, synTextCount, version, dataMode, now);
                metricsList.Add(priorityMetric);

                var (effortModel, effortMetric, effortMae) = TrainEffortRegressionModel(
                    ml, textRows, realTextCount, synTextCount, version, dataMode, now);
                metricsList.Add(effortMetric);

                // 3. Model #6: AI Assistant Intent Classifier (10 bilingual intents)
                var (intentModel, intentMetric) = TrainAssistantIntentModel(ml, version, now);
                metricsList.Add(intentMetric);

                // Save .zip model artifacts (best-effort)
                TryPersistModels(ml, delayModel, rejectionModel, taskTypeModel, priorityModel, effortModel, intentModel, metricsList, version);

                // Atomic hot-swap
                var newBundle = new CompiledModelBundle
                {
                    Version = version,
                    DataMode = dataMode,
                    RealCompletedTasks = realData.RealCompletedTasksCount,
                    TrainedAtUtc = now,
                    EffortMaeHours = effortMae,
                    Metrics = metricsList,
                    DelayPool = new ModelPool<DelayRiskInput, BinaryRiskOutput>(ml, delayModel),
                    RejectionPool = new ModelPool<RejectionRiskInput, BinaryRiskOutput>(ml, rejectionModel),
                    TaskTypePool = new ModelPool<TaskTextInput, MulticlassPredictionOutput>(ml, taskTypeModel),
                    PriorityPool = new ModelPool<TaskTextInput, MulticlassPredictionOutput>(ml, priorityModel),
                    EffortPool = new ModelPool<TaskTextInput, RegressionPredictionOutput>(ml, effortModel),
                    IntentPool = new ModelPool<AssistantIntentInput, MulticlassPredictionOutput>(ml, intentModel)
                };

                _bundle = newBundle;
                totalSw.Stop();

                // Reclaim temporary training buffers immediately for Render Free 512MB RAM budget
                GC.Collect(2, GCCollectionMode.Optimized, blocking: false);

                _logger.LogInformation(
                    "ML.NET trained 6 models ({Version}, mode={Mode}, realTasks={Real}) in {Ms}ms",
                    version, dataMode, realData.RealCompletedTasksCount, totalSw.ElapsedMilliseconds);

                return new TrainingRunSummary(version, dataMode, realData.RealCompletedTasksCount, totalSw.ElapsedMilliseconds, metricsList);
            }, ct);
        }
        finally
        {
            Interlocked.Exchange(ref _isTrainingFlag, 0);
            _trainLock.Release();
        }
    }

    public BinaryRiskOutput PredictDelayRisk(DelayRiskInput input)
    {
        var b = _bundle ?? throw new InvalidOperationException("Mô hình ML.NET đang khởi tạo, vui lòng thử lại sau vài giây.");
        return b.DelayPool.Predict(input);
    }

    public BinaryRiskOutput PredictRejectionRisk(RejectionRiskInput input)
    {
        var b = _bundle ?? throw new InvalidOperationException("Mô hình ML.NET đang khởi tạo, vui lòng thử lại sau vài giây.");
        return b.RejectionPool.Predict(input);
    }

    public MulticlassPredictionOutput PredictTaskType(TaskTextInput input)
    {
        var b = _bundle ?? throw new InvalidOperationException("Mô hình ML.NET đang khởi tạo, vui lòng thử lại sau vài giây.");
        return b.TaskTypePool.Predict(input);
    }

    public MulticlassPredictionOutput PredictPriority(TaskTextInput input)
    {
        var b = _bundle ?? throw new InvalidOperationException("Mô hình ML.NET đang khởi tạo, vui lòng thử lại sau vài giây.");
        return b.PriorityPool.Predict(input);
    }

    public RegressionPredictionOutput PredictEffortHours(TaskTextInput input)
    {
        var b = _bundle ?? throw new InvalidOperationException("Mô hình ML.NET đang khởi tạo, vui lòng thử lại sau vài giây.");
        return b.EffortPool.Predict(input);
    }

    public (string Intent, float Confidence) PredictAssistantIntent(string queryText)
    {
        var b = _bundle ?? throw new InvalidOperationException("Mô hình ML.NET đang khởi tạo, vui lòng thử lại sau vài giây.");
        var pred = b.IntentPool.Predict(new AssistantIntentInput { QueryText = queryText.Trim().ToLowerInvariant() });
        var conf = pred.Score.Length > 0 ? Math.Clamp(pred.Score.Max(), 0f, 1f) : 0f;
        return (string.IsNullOrWhiteSpace(pred.PredictedLabel) ? "HelpAndCapabilities" : pred.PredictedLabel, conf);
    }

    /// <summary>
    /// Computes TF-IDF cosine similarity between the target task description and each member's historical skill corpus.
    /// Runs lightweight in-memory ML.NET FeaturizeText (~5-15ms for up to 50 project members).
    /// </summary>
    public List<float> ComputeSkillSimilarities(string queryText, List<string> memberCorpora)
    {
        if (memberCorpora.Count == 0) return [];
        if (string.IsNullOrWhiteSpace(queryText)) return Enumerable.Repeat(0.5f, memberCorpora.Count).ToList();

        var docs = new List<TextDocumentInput>(memberCorpora.Count + 1)
        {
            new() { Text = queryText.ToLowerInvariant() }
        };
        foreach (var corpus in memberCorpora)
        {
            docs.Add(new TextDocumentInput { Text = string.IsNullOrWhiteSpace(corpus) ? "" : corpus.ToLowerInvariant() });
        }

        var ml = new MLContext(seed: 42);
        var dv = ml.Data.LoadFromEnumerable(docs);
        var pipeline = ml.Transforms.Text.FeaturizeText(
            outputColumnName: "Features",
            options: new TextFeaturizingEstimator.Options
            {
                KeepDiacritics = true,
                CaseMode = TextNormalizingEstimator.CaseMode.Lower,
                WordFeatureExtractor = new WordBagEstimator.Options { NgramLength = 2, UseAllLengths = true, MaximumNgramsCount = [2000, 2000] },
                CharFeatureExtractor = new WordBagEstimator.Options { NgramLength = 3, UseAllLengths = false, MaximumNgramsCount = [2000] }
            },
            nameof(TextDocumentInput.Text));

        var transformed = pipeline.Fit(dv).Transform(dv);
        var vectors = ml.Data.CreateEnumerable<TextVectorOutput>(transformed, reuseRowObject: false).ToList();
        var queryVec = vectors[0].Features;

        var scores = new List<float>(memberCorpora.Count);
        for (var i = 1; i < vectors.Count; i++)
        {
            if (string.IsNullOrWhiteSpace(memberCorpora[i - 1]))
            {
                // Cold-start neutral score for brand-new member with no history/job title yet
                scores.Add(0.35f);
                continue;
            }

            var cos = CosineSimilarity(queryVec, vectors[i].Features);
            // Smooth scaling because high-dimensional TF-IDF cosine on short titles typically sits in [0.05..0.55]
            var calibrated = Math.Clamp(cos * 1.85f, 0f, 1f);
            scores.Add(calibrated);
        }

        return scores;
    }

    // ==================== Individual Model Trainers ====================

    private (ITransformer Model, MlModelMetricsDto Metrics) TrainDelayRiskModel(
        MLContext ml,
        List<DelayRiskInput> realSamples,
        bool includeSynthetic,
        float realWeight,
        string version,
        string dataMode,
        DateTime now)
    {
        var sw = Stopwatch.StartNew();

        var hasBothRealClasses = realSamples.Any(x => x.IsDelayed) && realSamples.Any(x => !x.IsDelayed);
        var useSynthetic = includeSynthetic || realSamples.Count < 30 || !hasBothRealClasses;
        var synSamples = useSynthetic ? SyntheticAgileDatasetGenerator.GenerateDelayRiskSamples(480) : [];

        var combined = new List<DelayRiskInput>(realSamples.Count + synSamples.Count);
        foreach (var r in realSamples)
        {
            r.SampleWeight = realWeight;
            combined.Add(r);
        }
        combined.AddRange(synSamples);

        var fullDv = ml.Data.LoadFromEnumerable(combined);
        var split = ml.Data.TrainTestSplit(fullDv, testFraction: 0.2, seed: 42);

        var featurizer = ml.Transforms.Concatenate("Features", DelayFeatureNames);
        var trainer = ml.BinaryClassification.Trainers.FastTree(new FastTreeBinaryTrainer.Options
        {
            LabelColumnName = "Label",
            FeatureColumnName = "Features",
            ExampleWeightColumnName = nameof(DelayRiskInput.SampleWeight),
            NumberOfTrees = 25,
            NumberOfLeaves = 12,
            MinimumExampleCountPerLeaf = 4,
            LearningRate = 0.15
        });

        var evalModel = featurizer.Append(trainer).Fit(split.TrainSet);
        var evalPred = evalModel.Transform(split.TestSet);
        var evalMetrics = ml.BinaryClassification.Evaluate(evalPred, labelColumnName: "Label");

        // Fit final production model on 100% dataset + attach FeatureContributionCalculatingTransformer
        var featModel = featurizer.Fit(fullDv);
        var featDv = featModel.Transform(fullDv);
        var trainedPredictor = trainer.Fit(featDv);
        var fcc = ml.Transforms.CalculateFeatureContribution(
            trainedPredictor,
            numberOfPositiveContributions: DelayFeatureNames.Length,
            numberOfNegativeContributions: DelayFeatureNames.Length,
            normalize: true);
        var finalModel = featModel.Append(trainedPredictor).Append(fcc.Fit(trainedPredictor.Transform(featDv)));

        sw.Stop();

        var metricDict = new Dictionary<string, double>
        {
            ["auc"] = SafeRound(evalMetrics.AreaUnderRocCurve),
            ["f1Score"] = SafeRound(evalMetrics.F1Score),
            ["accuracy"] = SafeRound(evalMetrics.Accuracy),
            ["precision"] = SafeRound(evalMetrics.PositivePrecision),
            ["recall"] = SafeRound(evalMetrics.PositiveRecall)
        };

        var dto = new MlModelMetricsDto(
            "delay_risk",
            "Dự báo rủi ro trễ hạn",
            "FastTreeBinary + FeatureContribution",
            "BinaryClassification",
            true,
            version,
            useSynthetic && realSamples.Count == 0 ? "ColdStartSynthetic" : dataMode,
            realSamples.Count,
            synSamples.Count,
            combined.Count,
            metricDict,
            now,
            sw.ElapsedMilliseconds);

        return (finalModel, dto);
    }

    private (ITransformer Model, MlModelMetricsDto Metrics) TrainRejectionRiskModel(
        MLContext ml,
        List<RejectionRiskInput> realSamples,
        bool includeSynthetic,
        float realWeight,
        string version,
        string dataMode,
        DateTime now)
    {
        var sw = Stopwatch.StartNew();

        var hasBothRealClasses = realSamples.Any(x => x.WasRejected) && realSamples.Any(x => !x.WasRejected);
        var useSynthetic = includeSynthetic || realSamples.Count < 30 || !hasBothRealClasses;
        var synSamples = useSynthetic ? SyntheticAgileDatasetGenerator.GenerateRejectionRiskSamples(480) : [];

        var combined = new List<RejectionRiskInput>(realSamples.Count + synSamples.Count);
        foreach (var r in realSamples)
        {
            r.SampleWeight = realWeight;
            combined.Add(r);
        }
        combined.AddRange(synSamples);

        var fullDv = ml.Data.LoadFromEnumerable(combined);
        var split = ml.Data.TrainTestSplit(fullDv, testFraction: 0.2, seed: 42);

        var featurizer = ml.Transforms.Concatenate("Features", RejectionFeatureNames);
        var trainer = ml.BinaryClassification.Trainers.FastTree(new FastTreeBinaryTrainer.Options
        {
            LabelColumnName = "Label",
            FeatureColumnName = "Features",
            ExampleWeightColumnName = nameof(RejectionRiskInput.SampleWeight),
            NumberOfTrees = 25,
            NumberOfLeaves = 12,
            MinimumExampleCountPerLeaf = 4,
            LearningRate = 0.15
        });

        var evalModel = featurizer.Append(trainer).Fit(split.TrainSet);
        var evalPred = evalModel.Transform(split.TestSet);
        var evalMetrics = ml.BinaryClassification.Evaluate(evalPred, labelColumnName: "Label");

        var featModel = featurizer.Fit(fullDv);
        var featDv = featModel.Transform(fullDv);
        var trainedPredictor = trainer.Fit(featDv);
        var fcc = ml.Transforms.CalculateFeatureContribution(
            trainedPredictor,
            numberOfPositiveContributions: RejectionFeatureNames.Length,
            numberOfNegativeContributions: RejectionFeatureNames.Length,
            normalize: true);
        var finalModel = featModel.Append(trainedPredictor).Append(fcc.Fit(trainedPredictor.Transform(featDv)));

        sw.Stop();

        var metricDict = new Dictionary<string, double>
        {
            ["auc"] = SafeRound(evalMetrics.AreaUnderRocCurve),
            ["f1Score"] = SafeRound(evalMetrics.F1Score),
            ["accuracy"] = SafeRound(evalMetrics.Accuracy),
            ["precision"] = SafeRound(evalMetrics.PositivePrecision),
            ["recall"] = SafeRound(evalMetrics.PositiveRecall)
        };

        var dto = new MlModelMetricsDto(
            "rejection_risk",
            "Dự báo rủi ro bị PM từ chối",
            "FastTreeBinary + FeatureContribution",
            "BinaryClassification",
            true,
            version,
            useSynthetic && realSamples.Count == 0 ? "ColdStartSynthetic" : dataMode,
            realSamples.Count,
            synSamples.Count,
            combined.Count,
            metricDict,
            now,
            sw.ElapsedMilliseconds);

        return (finalModel, dto);
    }

    private List<TaskTextInput> BuildTextDataset(
        List<TaskTextInput> realSamples,
        bool includeSynthetic,
        float realWeight,
        out int realCount,
        out int syntheticCount)
    {
        var distinctTypes = realSamples.Select(x => x.TaskTypeLabel).Distinct().Count();
        var distinctPrios = realSamples.Select(x => x.PriorityLabel).Distinct().Count();
        var useSynthetic = includeSynthetic || realSamples.Count < 40 || distinctTypes < 3 || distinctPrios < 3;

        var syn = useSynthetic ? SyntheticAgileDatasetGenerator.GenerateTaskTextAndEffortSamples() : [];
        realCount = realSamples.Count;
        syntheticCount = syn.Count;

        var combined = new List<TaskTextInput>(realSamples.Count + syn.Count);
        foreach (var r in realSamples)
        {
            r.SampleWeight = realWeight;
            combined.Add(r);
        }
        combined.AddRange(syn);
        return combined;
    }

    private (ITransformer Model, MlModelMetricsDto Metrics) TrainMulticlassTextModel(
        MLContext ml,
        List<TaskTextInput> combined,
        string labelPropertyName,
        string modelKey,
        string displayName,
        bool includeTaskTypeFeature,
        int realCount,
        int synCount,
        string version,
        string dataMode,
        DateTime now)
    {
        var sw = Stopwatch.StartNew();

        var fullDv = ml.Data.LoadFromEnumerable(combined);
        var split = ml.Data.TrainTestSplit(fullDv, testFraction: 0.2, seed: 42);

        var textOptions = new TextFeaturizingEstimator.Options
        {
            KeepDiacritics = true,
            CaseMode = TextNormalizingEstimator.CaseMode.Lower,
            WordFeatureExtractor = new WordBagEstimator.Options { NgramLength = 2, UseAllLengths = true, MaximumNgramsCount = [1000, 1000] },
            CharFeatureExtractor = new WordBagEstimator.Options { NgramLength = 3, UseAllLengths = false, MaximumNgramsCount = [800] }
        };

        var pipeline = ml.Transforms.Conversion.MapValueToKey("Label", labelPropertyName)
            .Append(ml.Transforms.Text.FeaturizeText("Features", textOptions, nameof(TaskTextInput.CombinedText)))
            .Append(ml.MulticlassClassification.Trainers.LbfgsMaximumEntropy(
                labelColumnName: "Label",
                featureColumnName: "Features",
                exampleWeightColumnName: nameof(TaskTextInput.SampleWeight)))
            .Append(ml.Transforms.Conversion.MapKeyToValue("PredictedLabel"));

        var evalModel = pipeline.Fit(split.TrainSet);
        var evalPred = evalModel.Transform(split.TestSet);
        var evalMetrics = ml.MulticlassClassification.Evaluate(evalPred, labelColumnName: "Label");

        var finalModel = pipeline.Fit(fullDv);
        sw.Stop();

        var metricDict = new Dictionary<string, double>
        {
            ["macroAccuracy"] = SafeRound(evalMetrics.MacroAccuracy),
            ["microAccuracy"] = SafeRound(evalMetrics.MicroAccuracy),
            ["logLoss"] = SafeRound(evalMetrics.LogLoss)
        };

        var dto = new MlModelMetricsDto(
            modelKey,
            displayName,
            "TF-IDF N-gram + LbfgsMaximumEntropy",
            "MulticlassClassification",
            true,
            version,
            synCount > 0 && realCount == 0 ? "ColdStartSynthetic" : dataMode,
            realCount,
            synCount,
            combined.Count,
            metricDict,
            now,
            sw.ElapsedMilliseconds);

        return (finalModel, dto);
    }

    private (ITransformer Model, MlModelMetricsDto Metrics, double Mae) TrainEffortRegressionModel(
        MLContext ml,
        List<TaskTextInput> combined,
        int realCount,
        int synCount,
        string version,
        string dataMode,
        DateTime now)
    {
        var sw = Stopwatch.StartNew();

        var fullDv = ml.Data.LoadFromEnumerable(combined);
        var split = ml.Data.TrainTestSplit(fullDv, testFraction: 0.2, seed: 42);

        var textOptions = new TextFeaturizingEstimator.Options
        {
            KeepDiacritics = true,
            CaseMode = TextNormalizingEstimator.CaseMode.Lower,
            WordFeatureExtractor = new WordBagEstimator.Options { NgramLength = 2, UseAllLengths = true, MaximumNgramsCount = [800, 800] },
            CharFeatureExtractor = null
        };

        var pipeline = ml.Transforms.Text.FeaturizeText("TextFeats", textOptions, nameof(TaskTextInput.CombinedText))
            .Append(ml.Transforms.Concatenate(
                "Features",
                "TextFeats",
                nameof(TaskTextInput.TaskTypeCode),
                nameof(TaskTextInput.PriorityLevel),
                nameof(TaskTextInput.DescriptionWordCount),
                nameof(TaskTextInput.SubtaskCount)))
            .Append(ml.Regression.Trainers.Sdca(
                labelColumnName: nameof(TaskTextInput.ActualHours),
                featureColumnName: "Features",
                exampleWeightColumnName: nameof(TaskTextInput.SampleWeight),
                maximumNumberOfIterations: 80));

        var evalModel = pipeline.Fit(split.TrainSet);
        var evalPred = evalModel.Transform(split.TestSet);
        var evalMetrics = ml.Regression.Evaluate(evalPred, labelColumnName: nameof(TaskTextInput.ActualHours));

        var finalModel = pipeline.Fit(fullDv);
        sw.Stop();

        var mae = Math.Clamp(SafeRound(evalMetrics.MeanAbsoluteError), 0.5, 12.0);
        var metricDict = new Dictionary<string, double>
        {
            ["maeHours"] = SafeRound(evalMetrics.MeanAbsoluteError),
            ["rmseHours"] = SafeRound(evalMetrics.RootMeanSquaredError),
            ["rSquared"] = SafeRound(evalMetrics.RSquared)
        };

        var dto = new MlModelMetricsDto(
            "effort_hours",
            "Ước lượng giờ hoàn thành",
            "TF-IDF + SdcaRegression",
            "Regression",
            true,
            version,
            synCount > 0 && realCount == 0 ? "ColdStartSynthetic" : dataMode,
            realCount,
            synCount,
            combined.Count,
            metricDict,
            now,
            sw.ElapsedMilliseconds);

        return (finalModel, dto, mae);
    }

    private (ITransformer Model, MlModelMetricsDto Metrics) TrainAssistantIntentModel(
        MLContext ml,
        string version,
        DateTime now)
    {
        var sw = Stopwatch.StartNew();
        var samples = SyntheticAgileDatasetGenerator.GenerateAssistantIntentSamples();
        var fullDv = ml.Data.LoadFromEnumerable(samples);
        var split = ml.Data.TrainTestSplit(fullDv, testFraction: 0.2, seed: 42);

        var textOptions = new TextFeaturizingEstimator.Options
        {
            KeepDiacritics = true,
            CaseMode = TextNormalizingEstimator.CaseMode.Lower,
            WordFeatureExtractor = new WordBagEstimator.Options { NgramLength = 2, UseAllLengths = true, MaximumNgramsCount = [1200, 1200] },
            CharFeatureExtractor = new WordBagEstimator.Options { NgramLength = 3, UseAllLengths = false, MaximumNgramsCount = [1000] }
        };

        var pipeline = ml.Transforms.Conversion.MapValueToKey("Label", nameof(AssistantIntentInput.IntentLabel))
            .Append(ml.Transforms.Text.FeaturizeText("Features", textOptions, nameof(AssistantIntentInput.QueryText)))
            .Append(ml.MulticlassClassification.Trainers.LbfgsMaximumEntropy(
                labelColumnName: "Label",
                featureColumnName: "Features",
                l1Regularization: 0.05f,
                l2Regularization: 0.1f))
            .Append(ml.Transforms.Conversion.MapKeyToValue("PredictedLabel"));

        var evalModel = pipeline.Fit(split.TrainSet);
        var evalPred = evalModel.Transform(split.TestSet);
        var evalMetrics = ml.MulticlassClassification.Evaluate(evalPred, labelColumnName: "Label");

        var finalModel = pipeline.Fit(fullDv);
        sw.Stop();

        var metricDict = new Dictionary<string, double>
        {
            ["macroAccuracy"] = SafeRound(evalMetrics.MacroAccuracy),
            ["microAccuracy"] = SafeRound(evalMetrics.MicroAccuracy),
            ["logLoss"] = SafeRound(evalMetrics.LogLoss)
        };

        var dto = new MlModelMetricsDto(
            "assistant_intent",
            "Phân loại ý định Trợ lý AI",
            "TF-IDF N-gram + LbfgsMaximumEntropy",
            "MulticlassClassification",
            true,
            version,
            "ColdStartSynthetic",
            0,
            samples.Count,
            samples.Count,
            metricDict,
            now,
            sw.ElapsedMilliseconds);

        return (finalModel, dto);
    }

    private string DetermineDataMode(int realCompletedTasks)
    {
        if (realCompletedTasks >= _minRealPure) return "RealDataOnly";
        if (realCompletedTasks >= _minRealHybrid) return "HybridBlended";
        return "ColdStartSynthetic";
    }

    private void TryPersistModels(
        MLContext ml,
        ITransformer delayModel,
        ITransformer rejectionModel,
        ITransformer taskTypeModel,
        ITransformer priorityModel,
        ITransformer effortModel,
        ITransformer intentModel,
        List<MlModelMetricsDto> metrics,
        string version)
    {
        try
        {
            Directory.CreateDirectory(_modelDir);
            ml.Model.Save(delayModel, null, Path.Combine(_modelDir, "delay_risk.zip"));
            ml.Model.Save(rejectionModel, null, Path.Combine(_modelDir, "rejection_risk.zip"));
            ml.Model.Save(taskTypeModel, null, Path.Combine(_modelDir, "task_type.zip"));
            ml.Model.Save(priorityModel, null, Path.Combine(_modelDir, "priority.zip"));
            ml.Model.Save(effortModel, null, Path.Combine(_modelDir, "effort_hours.zip"));
            ml.Model.Save(intentModel, null, Path.Combine(_modelDir, "assistant_intent.zip"));

            var metaJson = JsonSerializer.Serialize(new { version, savedAtUtc = DateTime.UtcNow, metrics });
            File.WriteAllText(Path.Combine(_modelDir, "registry_meta.json"), metaJson);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not persist ML.NET .zip artifacts to {Dir}; keeping in-memory models active.", _modelDir);
        }
    }

    private static float CosineSimilarity(float[] a, float[] b)
    {
        var len = Math.Min(a.Length, b.Length);
        if (len == 0) return 0f;

        double dot = 0, normA = 0, normB = 0;
        for (var i = 0; i < len; i++)
        {
            dot += a[i] * b[i];
            normA += a[i] * a[i];
            normB += b[i] * b[i];
        }

        if (normA <= 1e-9 || normB <= 1e-9) return 0f;
        return (float)(dot / (Math.Sqrt(normA) * Math.Sqrt(normB)));
    }

    private static double SafeRound(double val) =>
        double.IsNaN(val) || double.IsInfinity(val) ? 0.0 : Math.Round(val, 4);

    private static MlModelMetricsDto MakePlaceholder(string key, string name, string algo, string kind) =>
        new(key, name, algo, kind, false, "untrained", "Pending", 0, 0, 0, [], null, 0);
}
