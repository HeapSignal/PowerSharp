#!/usr/bin/env dotnet
// PdfGroundTruth: makes the corpus of the PDF import: files whose text is known, and what an external renderer shows of them (T31.29.01, TR-IMP-007, TR-IMP-008).
//
//   dotnet run tools/CorpusTools/PdfGroundTruth.cs -- [--check] [--root <dir>]
//
// Every text is written here, so the paragraphs of a page are known before there is a page. LibreOffice lays out the documents of the office categories (SOFFICE, or soffice on the path), the library
// itself the drawings, the text in Chinese and Japanese and the scan, and qpdf (on the path) encrypts. Poppler (pdftoppm on the path) draws the reference renders for 150 DPI. The tool writes
// corpus/pdf/import/manifest.json with the category, the licence, the hashes and the text of each page, and the files and their renders as one archive to artifacts/pdf-import/files.zip, because the
// repository holds no corpus files (FR-TST-040). `tools/corpus add` puts the archive into the store under the id that the manifest names.
//
//   --check       write nothing; exit 1 when a file that the manifest names is missing in the archive of the corpus cache or has another hash
//   --root <dir>  the repository root (default: the nearest ancestor of the current directory that holds PowerSharp.slnx)
//
// Exit codes: 0 success, 1 check mismatch, 2 usage error. A file of an office suite holds the time at which it was made, so a new run makes files with other hashes. The files of TeX that TR-IMP-007
// also names are missing: there is no TeX on the computer of the corpus, and files of others are not taken. The passwords are made up and protect nothing. File-based apps publish with NativeAOT by
// default, which would restore the ILCompiler packages (spec 02 section 2), so it is off. The program is built into the repository, because the test fonts are looked for above it.
#:property PublishAot=false
#:property InvariantGlobalization=true
#:property ImplicitUsings=enable
#:property OutDir=$(MSBuildProjectDirectory)/../../artifacts/pdf-ground-truth/
#:property NuGetLockFilePath=packages.PdfGroundTruth.lock.json
#:project ../../src/PowerSharp.Export.Pdf/PowerSharp.Export.Pdf.csproj
#:project ../../src/PowerSharp.Rendering/PowerSharp.Rendering.csproj
#:project ../../tests/PowerSharp.TestUtilities/PowerSharp.TestUtilities.csproj
#:include PdfGroundTruthDocuments.cs
using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.CorpusTools;
using PowerSharp.Testing.Corpus;
using PowerSharp.Testing.Imaging;

const int RenderDpi = 150;

// Poppler moves each letter to the nearest quarter of a pixel. At 150 DPI that alone makes two of its own renders of a page of small text differ by more than the tests allow (a similarity of 0.971), so it
// draws with four times as many pixels each way, and each pixel of the reference is the mean of 16.
const int Samples = 4;
bool isCheck = args.Contains("--check");
int rootArgument = Array.IndexOf(args, "--root");
if (args.Length != (isCheck ? 1 : 0) + (rootArgument >= 0 ? 2 : 0) || (rootArgument >= 0 && rootArgument == args.Length - 1))
{
    Console.Error.WriteLine("Usage: PdfGroundTruth.cs [--check] [--root <dir>]");
    return 2;
}

string? root = rootArgument >= 0 ? args[rootArgument + 1] : Directory.GetCurrentDirectory();
while (rootArgument < 0 && root is not null && !File.Exists(Path.Combine(root, "PowerSharp.slnx")))
{
    root = Path.GetDirectoryName(root);
}

const string ArchiveId = "team-authored/pdf-import-files";
string folder = Path.Combine(root ?? throw new InvalidOperationException("PowerSharp.slnx was not found; pass --root."), "artifacts", "pdf-import", "files");
string manifest = Path.Combine(root, "corpus", "pdf", "import", "manifest.json");
return isCheck ? Check() : Make();

int Check()
{
    int faults = 0;
    using var archive = new ZipArchive(Corpus.Open(root!).Get(ArchiveId).OpenRead(), ZipArchiveMode.Read);
    foreach (JsonNode? file in JsonNode.Parse(File.ReadAllText(manifest))!["files"]!.AsArray())
    {
        foreach (JsonNode? entry in file!["pages"]!.AsArray().Select(static page => page!["render"]).Prepend(file))
        {
            string path = (string)entry!["path"]!;
            using Stream? content = archive.GetEntry(path)?.Open();
            if (content is null || Convert.ToHexStringLower(SHA256.HashData(content)) != (string)entry["sha256"]!)
            {
                Console.Error.WriteLine("Missing or changed: " + path);
                faults++;
            }
        }
    }

    return faults == 0 ? 0 : 1;
}

int Make()
{
    string work = Directory.CreateTempSubdirectory("pdf-corpus").FullName;
    try
    {
        string renders = Path.Combine(folder, "renders");
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }

        _ = Directory.CreateDirectory(renders);
        string soffice = Environment.GetEnvironmentVariable("SOFFICE") ?? "soffice";
        string profile = "-env:UserInstallation=" + new Uri(Path.Combine(work, "profile")).AbsoluteUri;
        var files = new JsonArray();
        foreach (CorpusDocument document in PdfGroundTruthDocuments.All())
        {
            string made = Path.Combine(work, document.Name + ".pdf");
            if (document.Office is { } office)
            {
                string source = Path.Combine(work, document.Name + "." + office.Extension);
                File.WriteAllText(source, office.Content);
                _ = Run(soffice, profile, "--headless", "--norestore", "--convert-to", "pdf:" + office.Filter, "--outdir", work, source);
            }
            else
            {
                File.WriteAllBytes(made, document.Pdf!());
            }

            string path = Path.Combine(folder, document.Name + ".pdf");
            if (document.Password is { } password)
            {
                _ = Run("qpdf", "--encrypt", password, password + "-owner", "256", "--", made, path);
            }
            else
            {
                File.Copy(made, path);
            }

            string[] login = document.Password is null ? [] : ["-upw", document.Password];
            (int columns, int rows) = GetPixels(Run("pdfinfo", [.. login, path]));
            _ = Run("pdftoppm", [.. login, "-scale-to-x", Number(columns * Samples), "-scale-to-y", Number(rows * Samples), "-png", path, Path.Combine(work, document.Name)]);
            string[] pictures = [.. Directory.GetFiles(work, document.Name + "-*.png").Order(StringComparer.Ordinal)];
            if (pictures.Length != document.Pages.Length)
            {
                throw new InvalidOperationException($"{document.Name} has {pictures.Length} pages and text for {document.Pages.Length}.");
            }

            var pages = new JsonArray();
            for (int i = 0; i < pictures.Length; i++)
            {
                string render = $"renders/{document.Name}-{i + 1}.png";
                byte[] picture = TestPng.Write(Average(TestPng.Read(File.ReadAllBytes(pictures[i])).Over(255)));
                File.WriteAllBytes(Path.Combine(folder, render), picture);
                CheckText(document, login, path, i);
                pages.Add(new JsonObject
                {
                    ["render"] = new JsonObject { ["path"] = render, ["sha256"] = Hash(Path.Combine(folder, render)) },
                    ["paragraphs"] = new JsonArray([.. document.Pages[i].Select(static text => JsonValue.Create(text))]),
                });
            }

            var entry = new JsonObject
            {
                ["path"] = document.Name + ".pdf",
                ["category"] = document.Category,
                ["producer"] = document.Office is null ? "PowerSharp" : "LibreOffice",
                ["license"] = document.License,
                ["sha256"] = Hash(path),
            };
            if (document.Password is not null)
            {
                entry["password"] = document.Password;
            }

            if (document.IsScan)
            {
                entry["hasNoText"] = true;
            }

            entry["pages"] = pages;
            files.Add(entry);
            Console.WriteLine($"{document.Name}: {pictures.Length} pages");
        }

        var result = new JsonObject
        {
            ["schema"] = 1,
            ["group"] = "pdf/import",
            ["description"] = "PDF files whose text is known, with what an external renderer shows of each page (T31.29.01, TR-IMP-007, TR-IMP-008). The paragraphs are in the order in which they are read.",
            ["generator"] = "tools/CorpusTools/PdfGroundTruth.cs",
            ["archive"] = ArchiveId,
            ["producers"] = new JsonObject
            {
                ["LibreOffice"] = Run(soffice, profile, "--version").Trim(),
                ["qpdf"] = Run("qpdf", "--version").Split('\n')[0].Trim(),
            },
            ["renderer"] = new JsonObject { ["name"] = "Poppler", ["version"] = Run("pdftoppm", "-v").Split('\n')[0].Trim(), ["dpi"] = RenderDpi, ["samples"] = Samples },
            ["missing"] = "Files of TeX: no TeX is on the computer that made the corpus, and files of others are not taken.",
            ["files"] = files,
        };
        File.WriteAllText(manifest, result.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }) + "\n");
        Pack();
        return 0;
    }
    finally
    {
        Directory.Delete(work, recursive: true);
    }
}

// The pictures and the PDF files are compressed already. The order and the time are fixed, so that the archive depends on nothing but the files.
void Pack()
{
    string archive = folder + ".zip";
    File.Delete(archive);
    using ZipArchive zip = ZipFile.Open(archive, ZipArchiveMode.Create);
    foreach (string name in Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Select(path => Path.GetRelativePath(folder, path).Replace('\\', '/')).Order(StringComparer.Ordinal))
    {
        ZipArchiveEntry entry = zip.CreateEntry(name, CompressionLevel.NoCompression);
        entry.LastWriteTime = new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);
        using Stream content = entry.Open();
        content.Write(File.ReadAllBytes(Path.Combine(folder, name)));
    }

    Console.WriteLine("Add the archive: dotnet run --project tools/corpus -c Release -- add " + archive + " --group team-authored --name pdf-import-files --license MIT --source team");
}

// The page has the words of its truth and no others. The order is not compared, and neither is text from right to left, which every tool gives in its own way.
void CheckText(CorpusDocument document, string[] login, string path, int page)
{
    if (document.IsScan || document.Category == "rtl")
    {
        return;
    }

    string number = (page + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
    string text = Run("pdftotext", [.. login, "-f", number, "-l", number, path, "-"]);
    string expected = Letters(string.Concat(document.Pages[page]));
    if (Letters(text) != expected)
    {
        throw new InvalidOperationException($"{document.Name}, page {number}: the page does not have the text of the truth.\n{expected}\n{Letters(text)}");
    }

    static string Letters(string value)
    {
        return string.Concat(value.Where(static character => !char.IsWhiteSpace(character) && !char.IsControl(character)).Order());
    }
}

// The size of the page in whole pixels, as the library rounds it (FR-RAS-281).
static (int Columns, int Rows) GetPixels(string info)
{
    string[] size = info.Split('\n').Single(static line => line.StartsWith("Page size:", StringComparison.Ordinal)).Split(' ', StringSplitOptions.RemoveEmptyEntries);
    return (ToPixels(size[2]), ToPixels(size[4]));

    static int ToPixels(string points)
    {
        return (int)Math.Round(double.Parse(points, System.Globalization.CultureInfo.InvariantCulture) * RenderDpi / 72);
    }
}

static string Number(int value)
{
    return value.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

static RgbaImage Average(RgbaImage picture)
{
    var result = new RgbaImage(picture.Width / Samples, picture.Height / Samples);
    for (int y = 0; y < result.Height; y++)
    {
        for (int x = 0; x < result.Width; x++)
        {
            for (int channel = 0; channel < 4; channel++)
            {
                int sum = Samples * Samples / 2;
                for (int i = 0; i < Samples * Samples; i++)
                {
                    sum += picture.Pixels[(4 * ((((y * Samples) + (i / Samples)) * picture.Width) + (x * Samples) + (i % Samples))) + channel];
                }

                result.Pixels[(4 * ((y * result.Width) + x)) + channel] = (byte)(sum / (Samples * Samples));
            }
        }
    }

    return result;
}

static string Hash(string path)
{
    return Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
}

static string Run(string program, params string[] arguments)
{
    using Process process = Process.Start(new ProcessStartInfo(program, arguments) { RedirectStandardOutput = true, RedirectStandardError = true })!;
    Task<string> errors = process.StandardError.ReadToEndAsync();
    string output = process.StandardOutput.ReadToEnd();
    process.WaitForExit();
    return process.ExitCode == 0
        ? output.Length > 0 ? output : errors.Result
        : throw new InvalidOperationException($"{program} ended with {process.ExitCode}: {errors.Result}");
}
