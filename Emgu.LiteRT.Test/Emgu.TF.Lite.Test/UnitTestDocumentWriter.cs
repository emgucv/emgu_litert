using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Emgu.LiteRT.LM.Agents;
using Microsoft.Extensions.AI;
using NUnit.Framework;

namespace Emgu.TF.Lite.Test;

// The create_document tool's files (Emgu.LiteRT.LM.Agents' DocumentWriter): Word, PDF and Markdown from Markdown;
// no model or native library. Set EMGU_DOCUMENT_OUT to a folder to keep the files for a look.
[TestFixture]
public class UnitTestDocumentWriter
{
    private const string Sample =
        "# Packing list for Iceland\n\n" +
        "A week in **October**: expect *rain*, wind and `0-8 °C`. See [the forecast](https://vedur.is).\n\n" +
        "## Clothes\n\n" +
        "- Waterproof jacket\n" +
        "- Two fleece layers\n" +
        "  - one light, one warm\n" +
        "- Hiking boots\n\n" +
        "## Before leaving\n\n" +
        "1. Check the road conditions\n" +
        "2. Book the Blue Lagoon\n" +
        "3. Download offline maps\n\n" +
        "| Item | Quantity | Note |\n" +
        "|------|---------:|------|\n" +
        "| Socks | 7 | wool |\n" +
        "| Gloves | 2 | one waterproof pair |\n\n" +
        "> Weather changes fast — pack layers.\n\n" +
        "```\nchecklist --print\n```\n\n" +
        "Then:\n\n" +
        "1. Lock the door\n" +
        "2. Water the plants\n";

    private static string Out(string name, byte[] data)
    {
        string folder = Environment.GetEnvironmentVariable("EMGU_DOCUMENT_OUT");
        if (string.IsNullOrEmpty(folder))
            return null;
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, name);
        File.WriteAllBytes(path, data);
        return path;
    }

    [Test]
    public void WritesWordDocuments()
    {
        GeneratedDocument document = DocumentWriter.Create("Packing list for Iceland", Sample, "word");
        Assert.That(document.FileName, Is.EqualTo("Packing list for Iceland.docx"));
        Assert.That(document.MediaType, Is.EqualTo(DocumentWriter.DocxMediaType));
        Out(document.FileName, document.Data);
        using ZipArchive zip = new ZipArchive(new MemoryStream(document.Data));
        Assert.That(zip.Entries.Select(e => e.FullName), Is.SupersetOf(new[]
        {
            "[Content_Types].xml", "_rels/.rels", "word/document.xml", "word/styles.xml", "word/numbering.xml", "word/_rels/document.xml.rels"
        }));
        string xml = new StreamReader(zip.GetEntry("word/document.xml").Open()).ReadToEnd();
        // Well-formed.
        System.Xml.Linq.XDocument.Parse(xml);
        System.Xml.Linq.XDocument.Parse(new StreamReader(zip.GetEntry("word/numbering.xml").Open()).ReadToEnd());
        Assert.That(Regex.Matches(xml, "w:val=\"Title\"").Count, Is.EqualTo(1), "The title once - the Markdown's own # title isn't repeated.");
        Assert.That(xml, Does.Contain("w:val=\"Heading1\"").Or.Contain("w:val=\"Heading2\""));
        Assert.That(xml, Does.Contain("<w:b/></w:rPr><w:t xml:space=\"preserve\">October</w:t>"));
        Assert.That(xml, Does.Contain("<w:i/></w:rPr><w:t xml:space=\"preserve\">rain</w:t>"));
        Assert.That(xml, Does.Contain("Courier New"));
        Assert.That(xml, Does.Contain("the forecast</w:t>").And.Contain("(https://vedur.is)"));
        Assert.That(xml, Does.Contain("<w:tbl>").And.Contain("Gloves").And.Contain("one waterproof pair"));
        Assert.That(xml, Does.Contain("w:val=\"Quote\"").And.Contain("w:val=\"Code\""));
        // Bullets (numId 1, the sub-item at level 1) and two numbered lists that each start at 1 (numIds 2 and 3).
        Assert.That(xml, Does.Contain("<w:ilvl w:val=\"1\"/><w:numId w:val=\"1\"/>"));
        Assert.That(Regex.Matches(xml, "<w:numId w:val=\"2\"/>").Count, Is.EqualTo(3));
        Assert.That(Regex.Matches(xml, "<w:numId w:val=\"3\"/>").Count, Is.EqualTo(2));
        Assert.That(xml, Does.Not.Contain("**").And.Not.Contain("`"));
    }

    [Test]
    public void WritesPdfs()
    {
        GeneratedDocument document = DocumentWriter.Create("Packing list for Iceland", Sample, "pdf");
        Assert.That(document.Format, Is.EqualTo("PDF"));
        Assert.That(document.Note, Is.Null);
        Out(document.FileName, document.Data);
        string pdf = Encoding.Latin1.GetString(document.Data);
        Assert.That(pdf, Does.StartWith("%PDF-1.4").And.EndWith("%%EOF\n"));
        // The cross-reference table points at each object.
        int startxref = int.Parse(Regex.Match(pdf, @"startxref\n(\d+)").Groups[1].Value);
        Assert.That(pdf.Substring(startxref), Does.StartWith("xref"));
        foreach (Match entry in Regex.Matches(pdf.Substring(startxref), @"(\d{10}) 00000 n"))
            Assert.That(pdf.Substring(int.Parse(entry.Groups[1].Value)), Does.Match(@"^\d+ 0 obj"));
        Assert.That(pdf, Does.Contain("(Waterproof jacket) Tj").And.Contain("(Gloves) Tj").And.Contain("(Clothes) Tj"));
        // "—" is WinAnsi 0x97, written in octal.
        Assert.That(pdf, Does.Contain("\\227"));

        // A long document runs onto more pages.
        string longText = string.Join("\n\n", Enumerable.Range(1, 80).Select(i => "Paragraph " + i + ": " + string.Concat(Enumerable.Repeat("word ", 40))));
        string many = Encoding.Latin1.GetString(DocumentWriter.ToPdf("Long", longText));
        Assert.That(int.Parse(Regex.Match(many, @"/Count (\d+)").Groups[1].Value), Is.GreaterThan(3));
        Out("Long.pdf", Encoding.Latin1.GetBytes(many));

        // Text the PDF fonts can't show becomes a Word document.
        GeneratedDocument chinese = DocumentWriter.Create("购物清单", "- 牛奶\n- 面包", "pdf");
        Assert.That(chinese.Format, Is.EqualTo("Word"));
        Assert.That(chinese.FileName, Is.EqualTo("购物清单.docx"));
        Assert.That(chinese.Note, Does.Contain("Word"));
        Out(chinese.FileName, chinese.Data);
    }

    // Gemma 4 E2B decorated "a moving-house checklist I can print" with emoji (2026-12-05): the PDF leaves them out, and
    // writes checkboxes as "[ ]", instead of becoming a Word document.
    [Test]
    public void APrintableChecklistWithEmojiStaysAPdf()
    {
        const string checklist =
            "## 🏡 Before the move ✨\n\n" +
            "- ☐ Book the movers 🚚\n" +
            "- ☑ Order boxes 📦\n" +
            "- ✅ Tell the bank 📞\n" +
            "- Pack the kitchen 👨‍👩‍👧 together\n\n" +
            "## 🔑 Moving day 🇬🇧\n\n" +
            "Done ❤️ and ❌ nothing forgotten";
        GeneratedDocument document = DocumentWriter.Create("🏠 Moving-house checklist", checklist, "pdf");
        Assert.That(document.Format, Is.EqualTo("PDF"));
        Assert.That(document.Note, Is.Null);
        Out(document.FileName, document.Data);
        string pdf = Encoding.Latin1.GetString(document.Data);
        Assert.That(pdf, Does.Contain("(Moving-house checklist) Tj"));
        Assert.That(pdf, Does.Contain("(Before the move) Tj").And.Contain("(Moving day) Tj"));
        Assert.That(pdf, Does.Contain("([ ] Book the movers) Tj").And.Contain("([x] Order boxes) Tj").And.Contain("(v Tell the bank) Tj"));
        Assert.That(pdf, Does.Contain("(Pack the kitchen together) Tj"));
        Assert.That(pdf, Does.Contain("(Done and x nothing forgotten) Tj"));

        // The Word document keeps them: Word shows emoji.
        GeneratedDocument word = DocumentWriter.Create("Moving-house checklist", checklist, "word");
        using var zip = new System.IO.Compression.ZipArchive(new System.IO.MemoryStream(word.Data));
        using var reader = new System.IO.StreamReader(zip.GetEntry("word/document.xml").Open());
        Assert.That(reader.ReadToEnd(), Does.Contain("🚚").And.Contain("☐"));

        // Another script still makes a Word document, emoji or not.
        Assert.That(DocumentWriter.Create("Liste 🛒", "- 牛奶 🥛", "pdf").Format, Is.EqualTo("Word"));
    }

    [Test]
    public void TheUsersWordsChooseTheFormat()
    {
        Assert.That(DocumentWriter.ChooseFormat("markdown", "Put together a checklist I can print"), Is.EqualTo("pdf"));
        Assert.That(DocumentWriter.ChooseFormat("markdown", "Make me a packing list"), Is.EqualTo("word"));
        Assert.That(DocumentWriter.ChooseFormat("word", "Export this as Markdown"), Is.EqualTo("markdown"));
        Assert.That(DocumentWriter.ChooseFormat("word", "Save it as a PDF"), Is.EqualTo("pdf"));
        Assert.That(DocumentWriter.ChooseFormat("pdf", "write that up as a Word doc"), Is.EqualTo("word"));
        Assert.That(DocumentWriter.ChooseFormat("pdf", null), Is.EqualTo("pdf"));
        Assert.That(DocumentWriter.ChooseFormat(null, null), Is.EqualTo("word"));
    }

    [Test]
    public async Task ToolHandsTheFileToTheApp()
    {
        GeneratedDocument saved = null;
        AIFunction tool = AgentTools.CreateDocument((document, token) =>
        {
            saved = document;
            return Task.FromResult(AgentTools.DocumentCreatedResult(document));
        }, () => "Write my notes up as Markdown");
        AIFunctionArguments args = new AIFunctionArguments { ["title"] = "Notes: plan/ideas?", ["content"] = "- one\n- two", ["format"] = "markdown" };
        string result = (await tool.InvokeAsync(args))?.ToString();
        Assert.That(saved.FileName, Is.EqualTo("Notes plan ideas.md"));
        Assert.That(Encoding.UTF8.GetString(saved.Data), Is.EqualTo("# Notes: plan/ideas?\n\n- one\n- two\n"));
        Assert.That(result, Does.Contain("Created \"Notes plan ideas.md\" (Markdown, 34 bytes)"));
        Assert.That(AgentTools.Describe(new FunctionCallContent("1", "create_document", new Dictionary<string, object> { ["title"] = "Plan" })),
            Is.EqualTo("Writing “Plan”"));
        args = new AIFunctionArguments { ["title"] = "Empty", ["content"] = " " };
        Assert.That((await tool.InvokeAsync(args))?.ToString(), Does.Contain("No content"));
    }

    // A long document in parts (TODO item 18): create_document starts it, add_to_document adds to it, each time the whole
    // file is made again, and each call's content becomes a note once it is in the file.
    [Test]
    public async Task ALongDocumentIsWrittenInParts()
    {
        List<GeneratedDocument> saved = new List<GeneratedDocument>();
        Func<GeneratedDocument, System.Threading.CancellationToken, Task<string>> save = (document, token) =>
        {
            saved.Add(document);
            return Task.FromResult(AgentTools.DocumentCreatedResult(document));
        };
        DocumentDraft draft = new DocumentDraft();
        FunctionCallContent call = null;
        AIFunction create = AgentTools.CreateDocument(save, () => "a report as a Word document", draft, () => call);
        AIFunction add = AgentTools.AddToDocument(save, draft, () => call);
        Assert.That(create.Description, Does.Contain("add_to_document"));

        call = new FunctionCallContent("1", "add_to_document", new Dictionary<string, object> { ["content"] = "## Too early" });
        Assert.That((await add.InvokeAsync(new AIFunctionArguments(call.Arguments)))?.ToString(), Does.Contain("call create_document first"));
        Assert.That(saved, Is.Empty);

        call = new FunctionCallContent("2", "create_document", new Dictionary<string, object>
            { ["title"] = "Bicycles", ["content"] = "## Early days\r\nThe draisine came first.\r\n\r\n## The safety bicycle\r\nChains and two equal wheels.", ["format"] = "pdf" });
        string result = (await create.InvokeAsync(new AIFunctionArguments(call.Arguments)))?.ToString();
        Assert.That(saved[0].Part, Is.EqualTo(1));
        Assert.That(saved[0].Format, Is.EqualTo("Word"), "The user's words win");
        Assert.That(saved[0].Headings, Is.EqualTo(new[] { "Early days", "The safety bicycle" }));
        Assert.That(saved[0].Words, Is.EqualTo(14));
        Assert.That(result, Does.StartWith("Created \"Bicycles.docx\" (Word, "));
        Assert.That(result, Does.Contain("14 words; its headings: Early days; The safety bicycle"));
        Assert.That(result, Does.Contain("If not, call add_to_document now"));
        FunctionCallContent first = call;
        Assert.That(first.Arguments["content"], Does.StartWith("## Early days"), "The latest part keeps its text");

        // Gemma 4 E4B copied the note as the next part's content: refused, nothing added.
        call = new FunctionCallContent("2b", "add_to_document", new Dictionary<string, object> { ["content"] = "[removed to save room: this text is in the file]" });
        Assert.That((await add.InvokeAsync(new AIFunctionArguments(call.Arguments)))?.ToString(), Does.StartWith("That is the note"));
        Assert.That((await add.InvokeAsync(new AIFunctionArguments { ["content"] = "(Part 9 of the document, now in the file)" }))?.ToString(), Does.StartWith("That is the note"));
        Assert.That(saved.Count, Is.EqualTo(1));
        Assert.That(draft.Parts, Is.EqualTo(1));

        call = new FunctionCallContent("3", "add_to_document", new Dictionary<string, object> { ["content"] = "## **Today**\n\n### Not listed\n\nE-bikes." });
        result = (await add.InvokeAsync(new AIFunctionArguments(call.Arguments)))?.ToString();
        Assert.That(saved[1].Part, Is.EqualTo(2));
        Assert.That(saved[1].FileName, Is.EqualTo("Bicycles.docx"));
        Assert.That(saved[1].Headings, Is.EqualTo(new[] { "Early days", "The safety bicycle", "Today" }));
        Assert.That(draft.Markdown, Does.EndWith("two equal wheels.\n\n## **Today**\n\n### Not listed\n\nE-bikes."));
        Assert.That(result, Does.StartWith("Added part 2 to \"Bicycles.docx\" (now Word, "));
        Assert.That(first.Arguments["content"], Is.EqualTo("[removed to save room: this text is in the file]"), "The part before is in the file");
        Assert.That(call.Arguments["content"], Does.StartWith("## **Today**"));
        using (ZipArchive zip = new ZipArchive(new MemoryStream(saved[1].Data)))
        using (StreamReader reader = new StreamReader(zip.GetEntry("word/document.xml").Open()))
        {
            string xml = reader.ReadToEnd();
            Assert.That(xml, Does.Contain("The draisine came first.").And.Contain("E-bikes."));
        }

        // Without a draft, create_document is as before: one call, the content kept.
        call = new FunctionCallContent("4", "create_document", new Dictionary<string, object> { ["title"] = "One", ["content"] = "Short." });
        result = (await AgentTools.CreateDocument(save, null).InvokeAsync(new AIFunctionArguments(call.Arguments)))?.ToString();
        Assert.That(result, Does.Contain("Tell the user in one short sentence").And.Not.Contain("add_to_document"));
        Assert.That(call.Arguments["content"], Is.EqualTo("Short."));
        Assert.That(AgentTools.Describe(new FunctionCallContent("5", "add_to_document", new Dictionary<string, object>())), Is.EqualTo("Writing more of the document"));
    }
}
