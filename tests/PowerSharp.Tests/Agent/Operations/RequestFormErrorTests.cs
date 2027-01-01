// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>What an agent is told when a value has a form that its member does not take (FR-AIX-034): the forms of the schema, never the name of a CLR type.</summary>
[TestClass]
[Requirement("FR-AIX-034")]
public sealed class RequestFormErrorTests
{
    [TestMethod]
    [DataRow("""{"op":"fitText","target":"slide:256/shape:2","mode":"shrink"}""", "/ops/0/mode", "autofit|shrinkFont", "shrink", "allowed values")]
    [DataRow("""{"op":"removeHyperlinks","scope":"slide:256"}""", "/ops/0/scope", "deck", "slide:256", "a list of refs")]
    [DataRow("""{"op":"addSlide","layout":7}""", "/ops/0/layout", "string|object", "number", "one of name, type and hint")]
    [DataRow("""{"op":"addShape","parent":"slide:256","kind":"textBox","text":{"text":"a"}}""", "/ops/0/text", "string|array", "object", "a list of paragraphs")]
    [DataRow("""{"op":"deleteCustomXmlPart","itemId":"{6b1f3c1a-2a4e-4a57-9a1c-0d6f2f6b8d31}"}""", "/ops/0/itemId", "uuid", "string", "operations/deleteCustomXmlPart")]
    public void AValueOfAWrongForm_NamesTheForms(string operation, string place, string expected, string found, string hint)
    {
        OpError error = Errors(operation).Single(one => one.JsonPointer == place);

        Assert.AreEqual("PSA3805", error.Code);
        Assert.AreEqual(expected, string.Join('|', error.Expected));
        Assert.AreEqual(found, error.Found);
        StringAssert.Contains(error.Hint, hint);
        Assert.DoesNotContain("Json", error.Message);
        Assert.DoesNotContain("<name>", error.Hint!);
    }

    [TestMethod]
    [DataRow("""{"op":"addShape","kind":"textBox"}""")]
    [DataRow("""{"op":"addShape","parent":"slide:256","kind":"textBox","colour":"red"}""")]
    public void AMemberThatIsMissingOrUnknown_LeadsToTheSchemaOfTheOperation(string operation)
    {
        StringAssert.Contains(Errors(operation)[0].Hint, "operations/addShape");
    }

    [TestMethod]
    public void ARequestThatIsNoJson_SaysWhatToSend()
    {
        using var presentation = Presentation.Create();

        OpError error = new OperationEngine(OperationRegistry.Core).ApplyJson(presentation, """{"ops":[{"op":"addSlide","notes":"a "quoted" word"}]}""").Errors.Single();

        StringAssert.Contains(error.Message, "line 1");
        StringAssert.Contains(error.Hint, "Send one JSON object with the list ops.");
    }

    [TestMethod]
    [Requirement("FR-AIX-030")]
    public void EverySchemaSaysWhatAMemberOfSeveralFormsTakes()
    {
        var silent = new List<string>();
        foreach (OperationDescriptor descriptor in OperationRegistry.Core.Operations)
        {
            Walk(descriptor.GetSchema(), descriptor.Name, silent);
        }

        Assert.IsEmpty(silent, string.Join(' ', silent));
    }

    private static void Walk(JsonElement schema, string path, List<string> silent)
    {
        if (schema.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        if (schema.TryGetProperty("properties", out JsonElement members) && members.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty member in members.EnumerateObject())
            {
                if (member.Value.ValueKind == JsonValueKind.Object && !member.Value.EnumerateObject().Any())
                {
                    silent.Add(path + "." + member.Name);
                }

                Walk(member.Value, path + "." + member.Name, silent);
            }
        }

        if (schema.TryGetProperty("items", out JsonElement items))
        {
            Walk(items, path + "[]", silent);
        }
    }

    private static IReadOnlyList<OpError> Errors(string operation)
    {
        using var presentation = Presentation.Create();
        ApplyResult result = new OperationEngine(OperationRegistry.Core).ApplyJson(presentation, "{\"ops\":[" + operation + "]}");
        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        return result.Errors;
    }
}
