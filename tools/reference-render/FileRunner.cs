// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Testing.Visual;

namespace PowerSharp.ReferenceRenderTool;

/// <summary>How one file ended.</summary>
/// <param name="Outcome">What PowerPoint did with it.</param>
/// <param name="Opened">What PowerPoint said about it, or <see langword="null"/> when it did not open it.</param>
/// <param name="Message">What went wrong, without paths of the computer, or <see langword="null"/>.</param>
internal sealed record FileRun(OpenOutcome Outcome, OpenedFile? Opened, string? Message);

/// <summary>
/// Gives files to a session, one after another, and keeps the rules of spec 36 section 6.9: a write-protected copy of each file, closed without saving, one time limit for all
/// steps of a file, and an end of the run as soon as PowerPoint needs a person.
/// </summary>
/// <param name="session">The session.</param>
/// <param name="workFolder">The folder of the copies. PowerPoint writes its lock files there; nothing in it may be committed. The copies lie directly in it: macOS asks a person for each
/// new folder that PowerPoint uses, also for a new one in a folder that was allowed.</param>
/// <param name="timeout">The time for one file.</param>
/// <param name="time">The clock.</param>
internal sealed class FileRunner(IPowerPointSession session, string workFolder, TimeSpan timeout, TimeProvider time)
{
    // A PowerPoint that ends more often than this has a fault of its own, and the files say nothing.
    private const int MaxCrashes = 10;

    private static readonly TimeSpan s_closeTimeout = TimeSpan.FromSeconds(15);

    private bool _ended;

    /// <summary>Gets why the run ended, or <see langword="null"/> while it goes on.</summary>
    public string? Stopped { get; private set; }

    /// <summary>Gets how often PowerPoint ended by itself.</summary>
    public int Crashes { get; private set; }

    /// <summary>Starts PowerPoint.</summary>
    /// <returns>The version, or <see langword="null"/> when <see cref="Stopped"/> says why there is none.</returns>
    public PowerPointInfo? Start()
    {
        try
        {
            return session.Start(timeout);
        }
        catch (PowerPointException exception)
        {
            Stopped = Clean(exception.Message);
            return null;
        }
    }

    /// <summary>Opens a file, works with it and closes it. When PowerPoint ends by itself, it is started again and gets the file once more: the fault can be that of an earlier file.</summary>
    /// <param name="content">The bytes.</param>
    /// <param name="format">The format, which gives the extension.</param>
    /// <param name="work">The work, which gets the open file, an empty folder and a function for the time that is left, or <see langword="null"/>. It can be called twice.</param>
    /// <returns>How it ended.</returns>
    public FileRun Run(byte[] content, string format, Action<OpenedFile, string, Func<TimeSpan>>? work = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        FileRun run = RunOnce(content, format, work);
        if (_ended && Stopped is null)
        {
            run = RunOnce(content, format, work);
        }

        return run;
    }

    private FileRun RunOnce(byte[] content, string format, Action<OpenedFile, string, Func<TimeSpan>>? work)
    {
        _ended = false;
        if (Stopped is not null)
        {
            return new FileRun(OpenOutcome.NotRun, null, null);
        }

        // The name is unique, because the session knows its presentation by it.
        string stem = "powersharp-" + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture);
        string folder = Path.Combine(workFolder, stem);
        string path = folder + "." + format;
        _ = Directory.CreateDirectory(folder);
        File.WriteAllBytes(path, content);
        File.SetAttributes(path, FileAttributes.ReadOnly);

        long start = time.GetTimestamp();
        TimeSpan Left()
        {
            TimeSpan left = timeout - time.GetElapsedTime(start);
            return left > TimeSpan.Zero ? left : throw new PowerPointException(PowerPointFailure.NoAnswer, string.Create(CultureInfo.InvariantCulture, $"The file took more than {(int)timeout.TotalSeconds} seconds."));
        }

        OpenedFile? opened = null;
        FileRun result;
        try
        {
            opened = session.Open(path, Left());
            work?.Invoke(opened, folder, Left);
            result = new FileRun(OpenOutcome.Opened, opened, null);
        }
        catch (PowerPointException exception) when (exception.Failure == PowerPointFailure.NoAnswer)
        {
            GoOn(exception);
            if (Stopped is null)
            {
                Delete(stem);
            }

            // Otherwise PowerPoint still has the copy open, perhaps with a question to a person, so it stays.
            return new FileRun(OpenOutcome.NoAnswer, opened, Clean(exception.Message));
        }
        catch (PowerPointException exception) when (exception.Failure == PowerPointFailure.Ended)
        {
            StartAgain(exception);
            Delete(stem);
            return new FileRun(OpenOutcome.Crashed, null, Clean(exception.Message));
        }
        catch (PowerPointException exception)
        {
            bool goesOn = exception.Failure is PowerPointFailure.Refused or PowerPointFailure.Unsupported;
            Stopped = goesOn ? null : Clean(exception.Message);
            result = new FileRun(opened is not null ? OpenOutcome.Opened : goesOn ? OpenOutcome.Refused : OpenOutcome.NotRun, opened, Clean(exception.Message));
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            result = new FileRun(OpenOutcome.Opened, opened, Clean(exception.Message));
        }

        // Also after a refusal: PowerPoint may have opened the file and failed after that.
        try
        {
            session.Close(s_closeTimeout);
        }
        catch (PowerPointException exception) when (exception.Failure == PowerPointFailure.NoAnswer)
        {
            GoOn(exception);
        }
        catch (PowerPointException exception) when (exception.Failure == PowerPointFailure.Ended)
        {
            StartAgain(exception);
            result = new FileRun(OpenOutcome.Crashed, null, Clean(exception.Message));
        }
        catch (PowerPointException exception)
        {
            Stopped ??= Clean(exception.Message);
        }

        if (!File.ReadAllBytes(path).AsSpan().SequenceEqual(content))
        {
            Stopped ??= "PowerPoint changed a write-protected copy.";
        }

        Delete(stem);
        return result;
    }

    // PowerPoint quotes the path of the file. The folders of the account are nobody's business.
    private string Clean(string message)
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        foreach (string folder in new[] { Path.GetFullPath(workFolder), home })
        {
            if (folder.Length > 1)
            {
                message = message.Replace(folder, "(folder)", StringComparison.OrdinalIgnoreCase).Replace(folder.Trim('/').Replace('/', ':'), "(folder)", StringComparison.OrdinalIgnoreCase);
            }
        }

        return message;
    }

    // The folder of the pictures, the copy, what the session wrote beside it, and the lock file, whose name has "~$" in place of the first two letters.
    private void Delete(string stem)
    {
        string folder = Path.Combine(workFolder, stem);
        try
        {
            foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Concat(Directory.EnumerateFiles(workFolder, "*" + stem[2..] + "*")).ToArray())
            {
                File.SetAttributes(file, FileAttributes.Normal);
                File.Delete(file);
            }

            Directory.Delete(folder, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Something still has a file open. The folder is outside of Git, and the file is only a copy.
        }
    }

    private void StartAgain(PowerPointException cause)
    {
        _ended = true;
        if (++Crashes > MaxCrashes)
        {
            Stopped = string.Create(CultureInfo.InvariantCulture, $"PowerPoint ended by itself {Crashes} times. {Clean(cause.Message)}");
            return;
        }

        GoOn(cause);
    }

    private void GoOn(PowerPointException cause)
    {
        try
        {
            Stopped = session.Restart(timeout) ? null : Clean(cause.Message);
        }
        catch (PowerPointException exception)
        {
            Stopped = Clean(exception.Message);
        }
    }
}
