// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using System.Text.Json;
using PowerSharp.Security;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tests.Server;

/// <summary>What an agent meets that uses the server for the first time: each error has to say what to do next, in words of the tools and not of the library.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-118")]
public sealed class FirstUseTests
{
    private const string Pixel = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==";

    [TestMethod]
    public async Task FilesThatCannotBeOpened_SayWhatToDo()
    {
        using var folder = new TestFolder();
        File.WriteAllBytes(folder.File("photo.png"), Convert.FromBase64String(Pixel));
        using (var deck = Presentation.Create())
        {
            // A download that stopped early: the main part is there, and not whole.
            using var whole = new MemoryStream();
            deck.Save(whole, DocumentFormat.Pptx);
            File.WriteAllBytes(folder.File("broken.pptx"), whole.ToArray()[..600]);
            deck.Security.SetPassword(SecretValue.FromChars("x"));
            deck.Save(folder.File("secret.pptx"));
        }

        await using TestClient client = Client(folder);
        JsonElement picture = await client.FailAsync("open_presentation", """{"path":"photo.png"}""", "PSA3102");
        JsonElement secret = await client.FailAsync("open_presentation", """{"path":"secret.pptx"}""", "PSA3103");
        JsonElement broken = await client.FailAsync("open_presentation", """{"path":"broken.pptx"}""", "PS0610");

        foreach (JsonElement error in (JsonElement[])[picture, secret, broken])
        {
            Assert.AreEqual("/path", error.GetProperty("jsonPointer").GetString());
            Assert.DoesNotContain("LoadOptions", error.ToString());
            Assert.DoesNotContain("PasswordProvider", error.ToString());
        }

        Assert.Contains("addPicture", picture.GetProperty("hint").GetString()!);
        Assert.Contains("without one", secret.GetProperty("hint").GetString()!);
        Assert.Contains("another copy", broken.GetProperty("hint").GetString()!);
    }

    [TestMethod]
    public async Task ANumberInPlaceOfARef_IsAnsweredWithTheFormThatWorks()
    {
        await using var client = TestClient.Create();
        string deck = await client.BuildAsync();

        JsonElement number = await client.FailAsync("describe_slide", "{\"deck\":\"" + deck + "\",\"slide\":\"2\"}", "PSA3803");
        JsonElement bare = await client.FailAsync("describe_slide", "{\"deck\":\"" + deck + "\",\"slide\":2}", "PSA3805");
        JsonElement missing = await client.FailAsync("describe_slide", "{\"deck\":\"" + deck + "\",\"slide\":\"slide:999\"}", "PSA3803");

        Assert.Contains("slide#3", number.GetProperty("hint").GetString()!);
        Assert.Contains("slide#2 for the second slide", bare.GetProperty("hint").GetString()!);
        Assert.DoesNotContain("\u2026", number.GetProperty("message").GetString()!);
        Assert.DoesNotContain("\u2026", missing.GetProperty("message").GetString()!);
        _ = await client.UseAsync("describe_slide", "{\"deck\":\"" + deck + "\",\"slide\":\"slide#2\"}");
    }

    [TestMethod]
    public async Task ADeckIsSavedAsPdf_ByAnotherTool()
    {
        using var folder = new TestFolder();
        await using TestClient client = Client(folder);
        _ = await client.BuildAsync();
        JsonElement error = await client.FailAsync("save_presentation", """{"path":"deck.pdf"}""", "PSA3805");
        Assert.Contains("export_presentation", error.GetProperty("hint").GetString()!);

        JsonElement noFormat = await client.FailAsync("export_presentation", """{"path":"deck.pdf"}""", "PSA3805");
        Assert.AreEqual("/format", noFormat.GetProperty("jsonPointer").GetString());
        Assert.Contains("The member 'format' is missing", noFormat.GetProperty("message").GetString()!);
        foreach ((string request, string code) in ((string, string)[])[("""{"format":"pdf","path":"deck.pdf"}""", "PSA3805"), ("""{"format":"pdf"}""", "PSA2704")])
        {
            JsonElement noOutput = await client.FailAsync("export_presentation", request, code);
            Assert.Contains("{\"output\":{\"target\":\"deck.pdf\"}}", noOutput.GetProperty("hint").GetString()!);
        }
    }

    [TestMethod]
    [Requirement("FR-AIX-070")]
    public async Task TheReportOfABuiltDeck_HasTheChosenLayoutsOnly_AndTakesPicturesAsData()
    {
        await using var client = TestClient.Create();
        JsonElement report = await client.UseAsync(
            "build_from_outline",
            "{\"outline\":{\"slides\":[{\"kind\":\"title\",\"title\":\"Plan\"},{\"kind\":\"picture\",\"title\":\"Photo\",\"image\":{\"source\":\"data:image/png;base64," + Pixel + "\",\"altText\":\"Dot\"}}]}}");

        foreach (JsonElement item in report.GetProperty("slides").EnumerateArray())
        {
            JsonElement layouts = item.GetProperty("slides")[0].GetProperty("layouts");
            Assert.AreEqual(1, layouts.GetArrayLength());
            Assert.IsNotEmpty(layouts[0].GetProperty("name").GetString()!);
        }
    }

    [TestMethod]
    public async Task TheReportOfAMarkdownImport_HasTheChosenLayoutsOnly()
    {
        await using var client = TestClient.Create();
        JsonElement made = await client.UseAsync("import_markdown", """{"markdown":"# Hello\n\n- a\n- b\n\n# Two\n\ntext"}""");
        foreach (JsonElement item in made.GetProperty("report").GetProperty("slides").EnumerateArray())
        {
            Assert.AreEqual(1, item.GetProperty("slides")[0].GetProperty("layouts").GetArrayLength());
        }
    }

    [TestMethod]
    public async Task AWrongOutline_IsAnsweredWithWhatIsExpected()
    {
        await using var client = TestClient.Create();
        JsonElement bullet = await client.FailAsync("build_from_outline", """{"outline":{"slides":[{"title":"One","bullets":["a"]}]}}""", "PSA3805");
        JsonElement chart = await client.FailAsync("build_from_outline", """{"outline":{"slides":[{"title":"One","chart":{"type":"bar"}}]}}""", "PSA3805");

        Assert.AreEqual("/outline/slides/0/bullets/0", bullet.GetProperty("jsonPointer").GetString());
        Assert.AreEqual("object", bullet.GetProperty("expected")[0].GetString());
        Assert.AreEqual("/outline/slides/0/chart/type", chart.GetProperty("jsonPointer").GetString());
        Assert.IsGreaterThan(0, chart.GetProperty("expected").GetArrayLength());
    }

    [TestMethod]
    public async Task ASchemaOfAUsualName_LeadsToTheOperationThatDoesIt()
    {
        await using var client = TestClient.Create();
        JsonElement error = await client.FailAsync("get_schema", """{"name":"operations/addImage"}""", "PSA3803");
        Assert.AreEqual("operations/addPicture", error.GetProperty("expected")[0].GetString());
    }

    [TestMethod]
    public async Task TheSchemaOfAnOutline_SaysWhatAPictureIs()
    {
        await using var client = TestClient.Create();
        JsonElement schema = await client.UseAsync("get_schema", """{"name":"deck-outline"}""");
        string text = schema.GetRawText();
        Assert.Contains("data:image/png;base64", text);
        Assert.Contains("setThemeColors", text);
    }

    private static TestClient Client(TestFolder folder)
    {
        return TestClient.Create(new PowerSharpMcpServerOptions { AllowedRoots = [folder.Path] });
    }
}
