// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng.Budgets;
using PowerSharp.Eng.Commands;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Budgets;

/// <summary>
/// The check that a build without a change compiles nothing (T02.09.03, NFR-PLT-003). The binary logs are written here by the MSBuild that reads them, because the format changes with its version and
/// a log holds the paths and the user of the computer that wrote it.
/// </summary>
[TestClass]
public sealed class IncrementalCheckTests
{
    // Two projects with targets of the names that the SDK uses; the first asks for the second, as a project reference does.
    private const string App = """
        <Project DefaultTargets="Build">
          <Target Name="CoreCompile" Inputs="app.cs" Outputs="app.out"><Touch Files="app.out" AlwaysCreate="true" /></Target>
          <Target Name="GenerateNuspec" Condition="'$(Pack)' == 'true'"><Message Text="x" /></Target>
          <Target Name="Build"><MSBuild Projects="library.proj" /><CallTarget Targets="CoreCompile;GenerateNuspec" /></Target>
        </Project>
        """;

    private const string Library = """
        <Project DefaultTargets="Build">
          <Target Name="Other" Inputs="library.cs" Outputs="none.out" />
          <Target Name="CoreCompile" Inputs="library.cs;more.cs" Outputs="library.out"><Touch Files="library.out" AlwaysCreate="true" /></Target>
          <Target Name="Build" DependsOnTargets="Other;CoreCompile" />
        </Project>
        """;

    private static readonly DateTime s_old = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    [TestMethod]
    [Timeout(PackableRepository.SlowTimeout)]
    [TestCategory("Slow")]
    public void ABuildWithoutAChange_Passes_AndOneWithAChangedFile_NamesTheProjectAndTheFile()
    {
        using TempFolder folder = Projects();
        Build(folder, "first");
        string again = Build(folder, "again");
        File.SetLastWriteTimeUtc(folder.Combine("more.cs"), DateTime.UtcNow.AddMinutes(1));
        string changed = Build(folder, "changed", "-p:Pack=true");

        Assert.AreEqual((0, "check-incremental: 2 target(s) up to date, 0 ran again\n", string.Empty), Check(again));

        (int exitCode, string output, string _) = Check(changed);
        string[] lines = output.Split('\n');
        Assert.AreEqual(1, exitCode, output);
        Assert.HasCount(4, lines);
        Assert.StartsWith("error: ", lines[0]);
        Assert.EndsWith("app.proj: GenerateNuspec ran again: the target has no list of inputs and outputs, so it always runs", lines[0]);
        Assert.EndsWith("library.proj: CoreCompile ran again: Input file \"more.cs\" is newer than output file \"library.out\".", lines[1]);
        Assert.AreEqual("check-incremental: 1 target(s) up to date, 2 ran again", lines[2]);
    }

    // The nodes of a parallel build write in turns.
    [TestMethod]
    public void Read_LinesOfSeveralNodes_StayWithTheirProject()
    {
        IncrementalResult result = IncrementalCheck.Read(
        [
            "     1>Target \"CoreCompile\" in project \"/r/a.csproj\" (target \"Build\" depends on it):",
            "     2>Target \"CoreCompile\" in file \"/sdk/x.targets\" from project \"/r/b.csproj\" (target \"Build\" depends on it):",
            "     1>Building target \"CoreCompile\" completely.",
            "     2>Skipping target \"CoreCompile\" because all output files are up-to-date with respect to the input files.",
            "       Input files: b.cs",
            "     1>Output file \"a.dll\" does not exist.",
            "       Target \"GenerateNuspec\" skipped, due to false condition; ('$(IsPackable)'=='true') was evaluated as (''=='true').",
        ]);

        Assert.AreEqual(1, result.Skipped);
        Assert.AreEqual(new ExecutedTarget("/r/a.csproj", "CoreCompile", "Output file \"a.dll\" does not exist."), Assert.ContainsSingle(result.Executed));
    }

    [TestMethod]
    public void NoLogOrNoArgument_IsAUsageError()
    {
        using TempFolder folder = new();

        Assert.AreEqual(2, Check(folder.Combine("missing.binlog")).ExitCode);
        Assert.AreEqual(2, new CheckIncrementalCommand().Run([], TextWriter.Null, TextWriter.Null));
    }

    private static TempFolder Projects()
    {
        TempFolder folder = new();
        File.WriteAllText(folder.Combine("app.proj"), App);
        File.WriteAllText(folder.Combine("library.proj"), Library);
        foreach (string name in new[] { "app.cs", "library.cs", "more.cs" })
        {
            File.WriteAllText(folder.Combine(name), string.Empty);
            File.SetLastWriteTimeUtc(folder.Combine(name), s_old);
        }

        return folder;
    }

    private static string Build(TempFolder folder, string name, params string[] arguments)
    {
        string log = folder.Combine(name + ".binlog");
        ProcessResult result = MSBuildRunner.Run(folder.Combine("app.proj"), ["-bl:" + log, .. arguments]);
        Assert.AreEqual(0, result.ExitCode, result.AllOutput);
        return log;
    }

    private static (int ExitCode, string Output, string Error) Check(string binlog)
    {
        using StringWriter output = new() { NewLine = "\n" };
        using StringWriter error = new() { NewLine = "\n" };
        return (new CheckIncrementalCommand().Run([binlog], output, error), output.ToString(), error.ToString());
    }
}
