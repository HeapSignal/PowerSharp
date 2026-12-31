// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Workflows;

/// <summary>
/// The script <c>eng/ci/start-emulator.sh</c>, against an <c>avdmanager</c>, an <c>emulator</c> and an <c>adb</c> that do what those of Android do: the first two look for the devices
/// in different folders unless <c>ANDROID_AVD_HOME</c> says where they are.
/// </summary>
[TestClass]
[OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
public sealed class EmulatorScriptTests
{
    private const string Manager = """
        #!/usr/bin/env bash
        cat > /dev/null
        folder="${ANDROID_AVD_HOME:-$XDG_CONFIG_HOME/.android/avd}"
        mkdir -p "$folder"
        touch "$folder/$4.ini"
        """;

    // It ends by itself, so that no test leaves a process behind.
    private const string Emulator = """
        #!/usr/bin/env bash
        if [ ! -f "${ANDROID_AVD_HOME:-$HOME/.android/avd}/$2.ini" ]; then echo "ERROR | Unknown AVD name [$2]"; exit 1; fi
        if [ -f "$FAKE/broken" ]; then echo "ERROR | no KVM"; exit 7; fi
        if [ ! -f "$FAKE/never" ]; then touch "$FAKE/ready"; fi
        sleep 5
        """;

    private const string Adb = """
        #!/usr/bin/env bash
        if [ "$1" = start-server ]; then exit; fi
        if [ ! -f "$FAKE/ready" ]; then echo "adb: no devices/emulators found" >&2; exit 1; fi
        printf '1\r\n'
        """;

    // Not every system has it.
    private const string Timeout = """
        #!/usr/bin/env bash
        shift
        exec "$@"
        """;

    [TestMethod]
    public void ADeviceThatStarts_IsFoundInTheFolderOfBothPrograms()
    {
        (int exitCode, string output) = Run(null, "600");

        Assert.AreEqual(0, exitCode, output);
        Assert.Contains("The device tests is ready.", output);
    }

    [TestMethod]
    public void AnEmulatorThatEnds_IsReportedAtOnceWithItsLog()
    {
        (int exitCode, string output) = Run("broken", "600");

        Assert.AreEqual(1, exitCode, output);
        Assert.Contains("error: the emulator ended with exit code 7", output);
        Assert.Contains("ERROR | no KVM", output);
    }

    [TestMethod]
    public void ADeviceThatIsNeverReady_FailsAtTheLimit()
    {
        (int exitCode, string output) = Run("never", "1");

        Assert.AreEqual(1, exitCode, output);
        Assert.Contains("error: the device was not ready in time", output);
    }

    private static (int ExitCode, string Output) Run(string? fault, string seconds)
    {
        using TempFolder folder = new();
        foreach ((string name, string text) in ((string, string)[])
            [("sdk/cmdline-tools/latest/bin/avdmanager", Manager), ("sdk/emulator/emulator", Emulator), ("sdk/platform-tools/adb", Adb), ("bin/timeout", Timeout)])
        {
            string file = folder.Write(name, text.Replace("\r\n", "\n", StringComparison.Ordinal));
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }

        if (fault is not null)
        {
            _ = folder.Write(fault, string.Empty);
        }

        ProcessStartInfo start = new("bash") { RedirectStandardOutput = true, UseShellExecute = false };
        foreach (string argument in new[] { "-c", "exec bash \"$0\" tests 2>&1", RepoPaths.Combine("eng", "ci", "start-emulator.sh") })
        {
            start.ArgumentList.Add(argument);
        }

        string root = folder.Path;
        start.Environment.Remove("ANDROID_AVD_HOME");
        start.Environment["FAKE"] = root;
        start.Environment["HOME"] = Path.Combine(root, "home");
        start.Environment["XDG_CONFIG_HOME"] = Path.Combine(root, "config");
        start.Environment["ANDROID_HOME"] = Path.Combine(root, "sdk");
        start.Environment["RUNNER_TEMP"] = root;
        start.Environment["IMAGE"] = "system-images;android-34;default;x86_64";
        start.Environment["EMULATOR_TIMEOUT"] = seconds;
        start.Environment["PATH"] = Path.Combine(root, "bin") + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH");
        using Process process = Process.Start(start)!;
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, output);
    }
}
