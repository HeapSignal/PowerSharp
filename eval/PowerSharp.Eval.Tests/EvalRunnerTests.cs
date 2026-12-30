// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Ai;
using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Eval.Tests;

/// <summary>The dataset, the metrics and the profiles (T39.19.01 to T39.19.03). The recordings are scripted: these tests check the evaluation and no model.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-AIS-004")]
[Requirement("TR-AIS-008")]
public sealed class EvalRunnerTests
{
    private static readonly string[] s_profiles = ["hosted", "local-small"];

    private static string Recordings => Path.GetDirectoryName(RepositoryFiles.Path("eval/recordings/scripted/translate-quarter.hosted.json"))![..^"/scripted".Length];

    private static EvalDataset Dataset => EvalDataset.Load(RepositoryFiles.Path("eval/datasets/manifest.json"));

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void TheManifest_IsValid_AndNamesEveryRecording()
    {
        EvalDataset dataset = Dataset;

        Assert.IsEmpty(dataset.Validate(Recordings, s_profiles), string.Join('\n', dataset.Validate(Recordings, s_profiles)));
        CollectionAssert.AreEquivalent(
            Directory.GetFiles(Recordings, "*.json", SearchOption.AllDirectories).Select(static file => Path.GetRelativePath(Recordings, file).Replace('\\', '/')).ToArray(),
            dataset.Recordings.Select(static recording => recording.Path).ToArray());
        CollectionAssert.AreEquivalent(Enum.GetValues<EvalTaskKind>(), dataset.Tasks.Select(static task => task.Kind).Distinct().ToArray());
    }

    [TestMethod]
    public void AManifestWithFaults_IsNotValid()
    {
        EvalDataset dataset = Dataset;
        EvalRecording recording = dataset.Recordings[0];

        Has(dataset with { Version = 2 }, "version");
        Has(dataset with { Tasks = [.. dataset.Tasks, dataset.Tasks[0]] }, "two tasks");
        Has(dataset with { Tasks = [dataset.Tasks[0] with { License = "" }, .. dataset.Tasks.Skip(1)] }, "no license");
        Has(dataset with { Tasks = [dataset.Tasks[0] with { Rubric = [new EvalRubricItem(1)] }, .. dataset.Tasks.Skip(1)] }, "rubric");
        Has(dataset with { Recordings = [recording with { Task = "none" }] }, "task does not exist");
        Has(dataset with { Recordings = [recording with { Profile = "none" }] }, "profile does not exist");
        Has(dataset with { Recordings = [recording with { Path = "../datasets/manifest.json" }] }, "file does not exist");
        Has(dataset with { Recordings = [recording with { Scripted = false }] }, "who gave the answers");

        static void Has(EvalDataset dataset, string problem)
        {
            Assert.Contains(problem, string.Join('\n', dataset.Validate(Recordings, s_profiles)));
        }
    }

    // The evaluation run: every profile on its recordings against its thresholds. The report is attached to the results.
    [TestMethod]
    [DataRow("hosted")]
    [DataRow("local-small")]
    [Requirement("FR-AIS-151")]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public async Task TheRecordingsOfAProfile_ReachItsThresholds(string name)
    {
        var profile = EvalProfile.Load(RepositoryFiles.Path("eval/profiles/" + name + ".json"));

        EvalReport report = await new EvalRunner(Dataset, Recordings).RunAsync(profile, TestContext.CancellationToken);

        string file = Path.Combine(TestContext.TestRunDirectory ?? Path.GetTempPath(), "eval-" + name + ".json");
        _ = Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        await File.WriteAllTextAsync(file, report.ToJson(), TestContext.CancellationToken);
        TestContext.AddResultFile(file);
        Assert.AreEqual(Dataset.Recordings.Any(recording => recording.Profile == name && recording.Scripted), report.IsScripted);
        Assert.IsTrue(report.Tasks.Where(static task => task.IsScripted).All(static task => task.Model.StartsWith("scripted/", StringComparison.Ordinal)));
        Assert.IsEmpty(report.Misses, report.ToJson());
    }

    [TestMethod]
    public async Task TheMetrics_CountWhatTheAnswersHave()
    {
        EvalReport report = await RunAsync("local-small");

        // Five answers: one is no JSON. Twelve segments in two answers, of which one lost its mark.
        Assert.AreEqual(4.0 / 5, report.Metrics.SchemaValidity);
        Assert.AreEqual(11.0 / 12, report.Metrics.RunIdIntegrity);
        Assert.AreEqual(1, report.Metrics.Completed);
        Assert.AreEqual(1, report.Metrics.RubricScore);
        EvalTaskResult altText = report.Tasks.Single(static task => task.Task == "alt-text-chart-photo");
        Assert.IsNull(altText.Metrics.RunIdIntegrity);
        Assert.AreEqual(1, altText.Metrics.SchemaValidity);
    }

    [TestMethod]
    public async Task ARubric_CountsWhatIsMissing_AndThresholdsAreCompared()
    {
        EvalDataset dataset = Dataset;
        EvalTask task = dataset.Tasks.Single(static task => task.Id == "alt-text-chart-photo") with { Rubric = [new EvalRubricItem(3, Contains: "SALES"), new EvalRubricItem(1, Contains: "bicycle")] };
        EvalProfile profile = new("hosted", "standard", new EvalMetrics(1, null, 0, null, 0.8, 1));

        EvalReport report = await new EvalRunner(dataset with { Tasks = [task], Recordings = [.. dataset.Recordings.Where(recording => recording.Task == task.Id)] }, Recordings).RunAsync(profile, TestContext.CancellationToken);

        Assert.AreEqual(0.75, report.Metrics.RubricScore);
        Assert.AreEqual("rubricScore is 0.75, the threshold is 0.8.", report.Misses.Single());
        _ = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => new EvalRunner(dataset, Recordings).RunAsync(profile with { Name = "none" }, TestContext.CancellationToken));
    }

    [TestMethod]
    public void TheLocalProfile_HasTheCompactPrompts_AndThresholdsOfItsOwn()
    {
        var local = EvalProfile.Load(RepositoryFiles.Path("eval/profiles/local-small.json"));
        var hosted = EvalProfile.Load(RepositoryFiles.Path("eval/profiles/hosted.json"));

        Assert.AreEqual("compact", local.Prompts);
        Assert.AreEqual("standard", hosted.Prompts);
        Assert.AreNotEqual(hosted.Thresholds, local.Thresholds);
    }

    private async Task<EvalReport> RunAsync(string name)
    {
        return await new EvalRunner(Dataset, Recordings).RunAsync(EvalProfile.Load(RepositoryFiles.Path("eval/profiles/" + name + ".json")), TestContext.CancellationToken);
    }
}
