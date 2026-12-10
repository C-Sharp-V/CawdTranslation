namespace CSharpV.Cawd.Framework;

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;

/// <content>
/// Builds the Dafny library from the generated files and the Dafny models (see the Dafny Build and Output Files sections of the specification).
/// </content>
internal sealed partial class FrameworkBuilder
{
    private const string RequiredVersionPrefix = "4.11.";
    private const string ProbeDirectoryName = "Probe";
    private const string ProbeFileName = "DerivableProbe.dfy";
    private const string ResponseFileExtension = ".rsp";

    // The time of the entries of the library.
    private static readonly DateTimeOffset EntryTime = new(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Writes the files in the temporary directory, checks the version of Dafny, and builds the library.
    /// </summary>
    /// <param name="temporaryDirectory">The temporary directory.</param>
    /// <param name="fileList">The files, with their path in the temporary directory.</param>
    /// <param name="probe">The Dafny classes that derive from the derivable classes of the models, or an empty string if there is none.</param>
    /// <exception cref="BuilderException">Dafny cannot be run, has the wrong version, or reports errors, or a Dafny model of a derivable class doesn't declare
    /// the members that the translation library redeclares.</exception>
    private void BuildLibrary(string temporaryDirectory, List<(string Path, string Content)> fileList, string probe)
    {
        List<string> PathList = [];

        foreach ((string RelativePath, string Content) in fileList.OrderBy(p => p.Path, StringComparer.Ordinal))
        {
            string FullPath = Path.Combine(temporaryDirectory, RelativePath.Replace('/', Path.DirectorySeparatorChar));

            _ = Directory.CreateDirectory(Path.GetDirectoryName(FullPath) ?? temporaryDirectory);
            File.WriteAllText(FullPath, Content);
            PathList.Add(FullPath);
        }

        CheckDafnyVersion();
        CheckDerivableProbe(temporaryDirectory, PathList, probe);

        List<string> ArgumentList = ["--type-system-refresh", "--target", "lib", "--output", Path.Combine(temporaryDirectory, LibraryFileName), .. PathList];

        if (RunDafnyCommand(temporaryDirectory, "build", ArgumentList, out string Output) != 0)
        {
            error.Write(Output);
            throw new BuilderException(BuilderExitCode.DafnyError, "Dafny reported errors when building the framework");
        }

        NormalizeLibrary(Path.Combine(temporaryDirectory, LibraryFileName));
    }

    // The probe derives from each derivable class of the models, with the redeclarations that the translation library writes: Dafny resolves it with the
    // generated files and the models, and reports a model that doesn't follow the rules of derivable classes. The probe is not part of the library.
    private void CheckDerivableProbe(string temporaryDirectory, List<string> pathList, string probe)
    {
        if (probe.Length == 0)
            return;

        string ProbePath = Path.Combine(temporaryDirectory, ProbeDirectoryName, ProbeFileName);

        _ = Directory.CreateDirectory(Path.Combine(temporaryDirectory, ProbeDirectoryName));
        File.WriteAllText(ProbePath, probe);

        if (RunDafnyCommand(temporaryDirectory, "resolve", ["--type-system-refresh", .. pathList, ProbePath], out string Output) != 0)
        {
            error.Write(Output);
            throw new BuilderException(BuilderExitCode.InvalidInput, "The Dafny models of the derivable classes don't declare the members that the translation library redeclares");
        }
    }

    /// <summary>
    /// Rewrites the library with a fixed time for its entries, so that two builds give the same file: Dafny writes the time of the build in the archive.
    /// </summary>
    /// <param name="path">The path of the library.</param>
    private static void NormalizeLibrary(string path)
    {
        List<(string Name, byte[] Content)> EntryList = [];

        using (ZipArchive Archive = ZipFile.OpenRead(path))
        {
            foreach (ZipArchiveEntry Entry in Archive.Entries)
            {
                using Stream EntryStream = Entry.Open();
                using MemoryStream Content = new();

                EntryStream.CopyTo(Content);
                EntryList.Add((Entry.FullName, Content.ToArray()));
            }
        }

        using FileStream Output = File.Create(path);
        using ZipArchive Normalized = new(Output, ZipArchiveMode.Create);

        foreach ((string Name, byte[] Content) in EntryList)
        {
            ZipArchiveEntry Entry = Normalized.CreateEntry(Name, CompressionLevel.Optimal);

            Entry.LastWriteTime = EntryTime;

            using Stream EntryStream = Entry.Open();
            EntryStream.Write(Content);
        }
    }

    private void CheckDafnyVersion()
    {
        _ = RunDafny(["--version"], out string Output);
        string Version = Output.Trim();

        if (!Version.StartsWith(RequiredVersionPrefix, StringComparison.Ordinal))
            throw new BuilderException(BuilderExitCode.EnvironmentError, $"Dafny 4.11 is required, found {Version}");
    }

    // Runs a command of Dafny with its arguments in a response file, so that the length of the command line doesn't depend on the number of files: the file is
    // written in the temporary directory, with one argument per line, in double quotes, since Dafny splits the lines at spaces.
    private int RunDafnyCommand(string temporaryDirectory, string command, List<string> argumentList, out string output)
    {
        string ResponseFile = Path.Combine(temporaryDirectory, $"{command}{ResponseFileExtension}");

        File.WriteAllLines(ResponseFile, argumentList.Select(p => $"\"{p}\""));
        return RunDafny([command, $"@{ResponseFile}"], out output);
    }

    /// <summary>
    /// Runs Dafny, and waits for it to end.
    /// </summary>
    /// <param name="argumentList">The arguments.</param>
    /// <param name="output">The standard output and the standard error of Dafny.</param>
    /// <returns>The exit code of Dafny.</returns>
    /// <exception cref="BuilderException">Dafny cannot be run.</exception>
    private int RunDafny(List<string> argumentList, out string output)
    {
        ProcessStartInfo StartInfo = new(inputs.DafnyCommand) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };

        foreach (string Argument in argumentList)
            StartInfo.ArgumentList.Add(Argument);

        try
        {
            using Process Dafny = Process.Start(StartInfo) ?? throw new BuilderException(BuilderExitCode.EnvironmentError, $"Dafny cannot be run: the process {inputs.DafnyCommand} didn't start.");
            System.Threading.Tasks.Task<string> Error = Dafny.StandardError.ReadToEndAsync();

            output = Dafny.StandardOutput.ReadToEnd() + Error.GetAwaiter().GetResult();
            Dafny.WaitForExit();
            return Dafny.ExitCode;
        }
        catch (Win32Exception args)
        {
            throw new BuilderException(BuilderExitCode.EnvironmentError, $"Dafny cannot be run: {args.Message}");
        }
    }
}
