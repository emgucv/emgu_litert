// Copyright (C) 2004-2026 by EMGU Corporation. All rights reserved.
using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Emgu.LiteRT.LM.Agents.Code;
using NUnit.Framework;

namespace Emgu.TF.Lite.Test;

// The coding agent's tools: the workspace sandbox, the file tools and the command runner; no model.
[TestFixture]
public class UnitTestCodeTools
{
    private string _root;
    private WorkspaceSandbox _sandbox;

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), "codetools_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        _sandbox = new WorkspaceSandbox(_root);
    }

    [TearDown]
    public void TearDown()
    {
        try { Directory.Delete(_root, true); } catch (Exception) { }
    }

    private string Write(string relative, string content, bool bom = false)
    {
        string full = Path.Combine(_root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full));
        byte[] body = new UTF8Encoding(false).GetBytes(content);
        File.WriteAllBytes(full, bom ? new byte[] { 0xEF, 0xBB, 0xBF }.Concat(body).ToArray() : body);
        return full;
    }

    private static bool HasBom(string full)
    {
        byte[] b = File.ReadAllBytes(full);
        return b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF;
    }

    // ---------- sandbox ----------

    [Test]
    public void ARelativePathResolvesInsideTheWorkspace()
    {
        Assert.That(_sandbox.Resolve("src/Program.cs"), Is.EqualTo(Path.Combine(_sandbox.Root, "src", "Program.cs")));
        Assert.That(_sandbox.Resolve(""), Is.EqualTo(_sandbox.Root));
        Assert.That(_sandbox.Resolve("."), Is.EqualTo(_sandbox.Root));
        Assert.That(_sandbox.Resolve("a/../b.txt"), Is.EqualTo(Path.Combine(_sandbox.Root, "b.txt")));
    }

    [TestCase("../outside.txt")]
    [TestCase("a/../../outside.txt")]
    [TestCase("..")]
    public void APathThatLeavesTheWorkspaceIsRefused(string path)
    {
        Assert.Throws<WorkspacePathException>(() => _sandbox.Resolve(path));
    }

    [Test]
    public void AnAbsolutePathOutsideIsRefusedAndInsideIsAllowed()
    {
        string outside = Path.GetFullPath(Path.Combine(_root, "..", "elsewhere.txt"));
        Assert.Throws<WorkspacePathException>(() => _sandbox.Resolve(outside));
        string inside = Path.Combine(_sandbox.Root, "ok.txt");
        Assert.That(_sandbox.Resolve(inside), Is.EqualTo(inside));
    }

    [Test]
    public void AFolderWhoseNameStartsLikeTheRootIsNotInside()
    {
        string sibling = _sandbox.Root + "_other";
        Assert.Throws<WorkspacePathException>(() => _sandbox.Resolve(sibling));
    }

    [Test]
    public void ALinkInsideTheWorkspaceIsNotFollowed()
    {
        string target = Path.Combine(Path.GetTempPath(), "codetools_target_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(target);
        File.WriteAllText(Path.Combine(target, "secret.txt"), "secret");
        try
        {
            try { Directory.CreateSymbolicLink(Path.Combine(_root, "link"), target); }
            catch (Exception ex) when (ex is UnauthorizedAccessException || ex is IOException || ex is PlatformNotSupportedException)
            {
                Assert.Ignore("Symbolic links can't be created here: " + ex.Message);
            }
            Assert.Throws<WorkspacePathException>(() => _sandbox.Resolve("link/secret.txt"));
            Assert.That(CodeTools.ReadFile(_sandbox, "link/secret.txt"), Does.Contain("link"));
            Assert.That(CodeTools.ReadFile(_sandbox, "link/secret.txt").Replace("secret.txt", string.Empty), Does.Not.Contain("secret"));
        }
        finally
        {
            try { Directory.Delete(target, true); } catch (Exception) { }
        }
    }

    [Test]
    public void RelativeGivesSlashesAndDotForTheRoot()
    {
        Assert.That(_sandbox.Relative(Path.Combine(_sandbox.Root, "a", "b.txt")), Is.EqualTo("a/b.txt"));
        Assert.That(_sandbox.Relative(_sandbox.Root), Is.EqualTo("."));
    }

    [Test]
    public void ASandboxNeedsAnExistingFolder()
    {
        Assert.Throws<DirectoryNotFoundException>(() => new WorkspaceSandbox(Path.Combine(_root, "nope")));
        Assert.Throws<ArgumentException>(() => new WorkspaceSandbox(" "));
    }

    // ---------- read_file ----------

    [Test]
    public void ReadFileShowsNumberedLines()
    {
        Write("a.txt", "one\ntwo\nthree\n");
        string text = CodeTools.ReadFile(_sandbox, "a.txt");
        Assert.That(text, Does.StartWith("a.txt (3 lines)"));
        Assert.That(text, Does.Contain("  1 | one"));
        Assert.That(text, Does.Contain("  3 | three"));
    }

    [Test]
    public void ReadFileGivesARangeAndCrLfLinesHaveNoCarriageReturn()
    {
        Write("a.txt", "one\r\ntwo\r\nthree\r\nfour\r\n");
        string text = CodeTools.ReadFile(_sandbox, "a.txt", 2, 3);
        Assert.That(text, Does.Contain("2 | two"));
        Assert.That(text, Does.Contain("3 | three"));
        Assert.That(text, Does.Not.Contain("one"));
        Assert.That(text, Does.Not.Contain("four"));
        Assert.That(text, Does.Not.Contain("\r"));
    }

    [Test]
    public void ReadFileCutsALongFileAndSaysWhereToContinue()
    {
        Write("big.txt", string.Join("\n", Enumerable.Range(1, 500).Select(i => "line " + i)));
        string text = CodeTools.ReadFile(_sandbox, "big.txt");
        Assert.That(text, Does.Contain("line " + CodeTools.MaxReadLines));
        Assert.That(text + "\n", Does.Not.Contain("line " + (CodeTools.MaxReadLines + 1) + "\n"));
        Assert.That(text, Does.Contain("start_line=" + (CodeTools.MaxReadLines + 1)));
    }

    [Test]
    public void ReadFileExplainsAMissingFileAFolderABinaryFileAndAPastTheEndStart()
    {
        Write("Program.cs", "x");
        Directory.CreateDirectory(Path.Combine(_root, "src"));
        File.WriteAllBytes(Path.Combine(_root, "data.bin"), new byte[] { 1, 0, 2, 0 });
        Assert.That(CodeTools.ReadFile(_sandbox, "Program.c"), Does.Contain("Did you mean 'Program.cs'"));
        Assert.That(CodeTools.ReadFile(_sandbox, "src"), Does.Contain("is a folder"));
        Assert.That(CodeTools.ReadFile(_sandbox, "data.bin"), Does.Contain("not a text file"));
        Assert.That(CodeTools.ReadFile(_sandbox, "Program.cs", 9), Does.Contain("past its end"));
        Assert.That(CodeTools.ReadFile(_sandbox, "../x"), Does.Contain("outside the workspace"));
    }

    // ---------- list_directory ----------

    [Test]
    public void ListDirectoryShowsFoldersFirstWithASlash()
    {
        Write("b.txt", "x");
        Write("a.txt", "x");
        Directory.CreateDirectory(Path.Combine(_root, "src"));
        string[] lines = CodeTools.ListDirectory(_sandbox).Split('\n');
        Assert.That(lines.Skip(1).ToArray(), Is.EqualTo(new[] { "src/", "a.txt", "b.txt" }));
    }

    [Test]
    public void ListDirectoryHandlesAnEmptyFolderAFileAndAMissingFolder()
    {
        Directory.CreateDirectory(Path.Combine(_root, "empty"));
        Write("f.txt", "x");
        Assert.That(CodeTools.ListDirectory(_sandbox, "empty"), Does.Contain("is empty"));
        Assert.That(CodeTools.ListDirectory(_sandbox, "f.txt"), Does.Contain("is a file"));
        Assert.That(CodeTools.ListDirectory(_sandbox, "nope"), Does.Contain("no folder"));
    }

    // ---------- search_files ----------

    [Test]
    public void SearchFilesFindsLinesWithFileAndNumberAndIgnoresCase()
    {
        Write("src/Calc.cs", "class Calc\n{\n    int Add(int a, int b) => a + b;\n}\n");
        Write("README.md", "A Calculator\n");
        string result = CodeTools.SearchFiles(_sandbox, "calc");
        Assert.That(result, Does.Contain("src/Calc.cs:1: class Calc"));
        Assert.That(result, Does.Contain("README.md:1: A Calculator"));
    }

    [Test]
    public void SearchFilesSkipsBuildFoldersAndHonoursAFilePattern()
    {
        Write("src/a.cs", "needle\n");
        Write("src/a.txt", "needle\n");
        Write("obj/b.cs", "needle\n");
        Write("bin/c.cs", "needle\n");
        Write(".git/d.cs", "needle\n");
        string all = CodeTools.SearchFiles(_sandbox, "needle");
        Assert.That(all, Does.Contain("src/a.cs"));
        Assert.That(all, Does.Not.Contain("obj/"));
        Assert.That(all, Does.Not.Contain("bin/"));
        Assert.That(all, Does.Not.Contain(".git/"));
        string cs = CodeTools.SearchFiles(_sandbox, "needle", "", "*.cs");
        Assert.That(cs, Does.Contain("a.cs"));
        Assert.That(cs, Does.Not.Contain("a.txt"));
    }

    [Test]
    public void SearchFilesCutsALongListAndSaysWhenNothingMatches()
    {
        Write("many.txt", string.Join("\n", Enumerable.Repeat("hit", 120)));
        string result = CodeTools.SearchFiles(_sandbox, "hit");
        Assert.That(result.Split('\n').Count(l => l.StartsWith("many.txt:")), Is.EqualTo(CodeTools.MaxSearchMatches));
        Assert.That(result, Does.Contain("more matches"));
        Assert.That(CodeTools.SearchFiles(_sandbox, "absent"), Does.Contain("No line contains"));
        Assert.That(CodeTools.SearchFiles(_sandbox, ""), Does.Contain("Give the text"));
    }

    [Test]
    public void SearchFilesStopsInATreeTooLargeAndSaysHowToNarrowIt()
    {
        // A repository with its build output once kept a search (and the model waiting) for hours: the file limit and the time
        // limit end it with what was found and a hint.
        for (int i = 0; i < 10; i++)
            Write("f" + i + ".txt", i < 2 ? "needle\n" : "hay\n");
        string some = CodeTools.SearchFiles(_sandbox, "needle", maxFiles: 5);
        Assert.That(some, Does.Contain("f0.txt:1: needle"));
        Assert.That(some, Does.Contain("stopped after 5 files"));
        Assert.That(some, Does.Contain("file_pattern"));
        string none = CodeTools.SearchFiles(_sandbox, "absent", maxFiles: 5);
        Assert.That(none, Does.Contain("No line contains \"absent\" so far"));
        Assert.That(none, Does.Contain("stopped after 5 files"));
        Assert.That(CodeTools.SearchFiles(_sandbox, "needle", maxTime: TimeSpan.Zero), Does.Contain("stopped after 0 files"));
        Assert.That(CodeTools.SearchFiles(_sandbox, "needle"), Does.Not.Contain("stopped"));
    }

    // ---------- edit_file ----------

    [Test]
    public void EditFileReplacesUniqueTextAndShowsTheResult()
    {
        string full = Write("Calc.cs", "class Calc\n{\n    int Add(int a, int b) => a + b;\n    int Mul(int a, int b) => a * b;\n}\n");
        string result = CodeTools.EditFile(_sandbox, "Calc.cs", "int Add(int a, int b) => a + b;", "int Add(int a, int b, int c) => a + b + c;");
        Assert.That(result, Does.StartWith("Edited Calc.cs: replaced 1 occurrence at line 3"));
        Assert.That(result, Does.Contain("3 |     int Add(int a, int b, int c) => a + b + c;"));
        Assert.That(File.ReadAllText(full), Is.EqualTo("class Calc\n{\n    int Add(int a, int b, int c) => a + b + c;\n    int Mul(int a, int b) => a * b;\n}\n"));
    }

    [Test]
    public void EditFileKeepsCrLfAndABomAndAddsNone()
    {
        string crlf = Write("crlf.txt", "a\r\nb\r\nc\r\n", bom: true);
        CodeTools.EditFile(_sandbox, "crlf.txt", "b\nc", "B\nC");   // the model's text uses LF
        Assert.That(File.ReadAllText(crlf), Is.EqualTo("a\r\nB\r\nC\r\n"));
        Assert.That(HasBom(crlf), Is.True);

        string plain = Write("plain.txt", "hello world\n");
        CodeTools.EditFile(_sandbox, "plain.txt", "world", "there");
        Assert.That(File.ReadAllText(plain), Is.EqualTo("hello there\n"));
        Assert.That(HasBom(plain), Is.False);
    }

    [Test]
    public void EditFileRefusesAnAmbiguousMatchUnlessToldToReplaceAll()
    {
        string full = Write("a.txt", "x = 1;\ny = 2;\nx = 1;\n");
        string refused = CodeTools.EditFile(_sandbox, "a.txt", "x = 1;", "x = 9;");
        Assert.That(refused, Does.Contain("occurs 2 times"));
        Assert.That(refused, Does.Contain("lines 1, 3"));
        Assert.That(File.ReadAllText(full), Is.EqualTo("x = 1;\ny = 2;\nx = 1;\n"));
        string all = CodeTools.EditFile(_sandbox, "a.txt", "x = 1;", "x = 9;", replaceAll: true);
        Assert.That(all, Does.Contain("2 occurrences"));
        Assert.That(File.ReadAllText(full), Is.EqualTo("x = 9;\ny = 2;\nx = 9;\n"));
    }

    [Test]
    public void EditFileThatDoesNotMatchNamesTheClosestLinesAndChangesNothing()
    {
        string full = Write("a.cs", "class A\n{\n    public static int Add(int a, int b) => a + b;\n}\n");
        string result = CodeTools.EditFile(_sandbox, "a.cs", "public static int Add(int x, int y) => x + y;", "nothing");
        Assert.That(result, Does.Contain("not found"));
        Assert.That(result, Does.Contain("closest lines"));
        Assert.That(result, Does.Contain("3 |     public static int Add(int a, int b) => a + b;"));
        Assert.That(File.ReadAllText(full), Is.EqualTo("class A\n{\n    public static int Add(int a, int b) => a + b;\n}\n"));
        Assert.That(CodeTools.EditFile(_sandbox, "a.cs", "zzzzzzzzqqqq", "x"), Does.Contain("No line of the file is close"));
    }

    [Test]
    public void EditFileGivesClearAnswersForTheOddCases()
    {
        Write("a.txt", "abc\n");
        File.WriteAllBytes(Path.Combine(_root, "latin.txt"), new byte[] { 0x63, 0xE9, 0x0A });   // not UTF-8
        Directory.CreateDirectory(Path.Combine(_root, "d"));
        Assert.That(CodeTools.EditFile(_sandbox, "a.txt", "", "x"), Does.Contain("empty"));
        Assert.That(CodeTools.EditFile(_sandbox, "a.txt", "abc", "abc"), Does.Contain("nothing was changed"));
        Assert.That(CodeTools.EditFile(_sandbox, "missing.txt", "a", "b"), Does.Contain("no file"));
        Assert.That(CodeTools.EditFile(_sandbox, "d", "a", "b"), Does.Contain("is a folder"));
        Assert.That(CodeTools.EditFile(_sandbox, "latin.txt", "c", "d"), Does.Contain("not UTF-8"));
        Assert.That(CodeTools.EditFile(_sandbox, "../a.txt", "a", "b"), Does.Contain("outside the workspace"));
    }

    [Test]
    public void EditFileAcceptsTextCopiedWithReadFilesLineNumbersAndSaysSo()
    {
        string full = Write("Calc.cs", "class Calc\n{\n    // Adds two numbers.\n    public static int Add(int a, int b) => a + b;\n}\n");
        // What a model sent: the first line without a number, the second with read_file's gutter (as one run of the E4B did).
        string result = CodeTools.EditFile(_sandbox, "Calc.cs",
            "    // Adds two numbers.\n  4 |     public static int Add(int a, int b) => a + b;",
            "    // Adds three numbers.\n  4 |     public static int Add(int a, int b, int c) => a + b + c;");
        Assert.That(result, Does.StartWith("Edited Calc.cs"));
        Assert.That(result, Does.Contain("line numbers"));
        Assert.That(File.ReadAllText(full), Is.EqualTo("class Calc\n{\n    // Adds three numbers.\n    public static int Add(int a, int b, int c) => a + b + c;\n}\n"));
    }

    [Test]
    public void EditFileUsesTheExactTextWhenItMatchesEvenIfALineLooksLikeAGutter()
    {
        string full = Write("t.txt", "rows\n  1 | one\n  2 | two\n");
        string result = CodeTools.EditFile(_sandbox, "t.txt", "  1 | one", "  1 | uno");
        Assert.That(result, Does.StartWith("Edited t.txt"));
        Assert.That(result, Does.Not.Contain("line numbers"));
        Assert.That(File.ReadAllText(full), Is.EqualTo("rows\n  1 | uno\n  2 | two\n"));
    }

    [Test]
    public void EditFileSaysSoWhenTheGutterIsTheOnlyProblemItCannotFix()
    {
        string full = Write("a.txt", "alpha\nbeta\n");
        string result = CodeTools.EditFile(_sandbox, "a.txt", "  3 | gamma", "x");
        Assert.That(result, Does.Contain("not found"));
        Assert.That(result, Does.Contain("line numbers"));
        Assert.That(File.ReadAllText(full), Is.EqualTo("alpha\nbeta\n"));
    }

    // ---------- write_file ----------

    [Test]
    public void WriteFileCreatesFoldersAndAddsNoBom()
    {
        string result = CodeTools.WriteFile(_sandbox, "new/dir/f.txt", "one\ntwo\n");
        Assert.That(result, Does.Contain("Created new/dir/f.txt (2 lines)"));
        string full = Path.Combine(_root, "new", "dir", "f.txt");
        Assert.That(File.ReadAllText(full), Is.EqualTo("one\ntwo\n"));
        Assert.That(HasBom(full), Is.False);
    }

    [Test]
    public void WriteFileReplacesAFileKeepingItsBomAndRefusesAFolderOrOutside()
    {
        string full = Write("f.txt", "old", bom: true);
        Assert.That(CodeTools.WriteFile(_sandbox, "f.txt", "new"), Does.Contain("Replaced f.txt"));
        Assert.That(File.ReadAllText(full), Is.EqualTo("new"));
        Assert.That(HasBom(full), Is.True);
        Directory.CreateDirectory(Path.Combine(_root, "d"));
        Assert.That(CodeTools.WriteFile(_sandbox, "d", "x"), Does.Contain("is a folder"));
        Assert.That(CodeTools.WriteFile(_sandbox, "../x.txt", "x"), Does.Contain("outside the workspace"));
        Assert.That(File.Exists(Path.Combine(_root, "..", "x.txt")), Is.False);
    }

    // ---------- run_command ----------

    [Test]
    public void RunCommandReportsSuccessAndOutput()
    {
        CommandResult result = new CommandRunner().Run("dotnet --version", _sandbox.Root);
        Assert.That(result.ExitCode, Is.EqualTo(0));
        Assert.That(result.TimedOut, Is.False);
        Assert.That(result.Output.Trim(), Does.Match(@"^\d+\.\d+\.\d+"));
        Assert.That(result.ToString(), Does.Contain("Exit code 0 (success)"));
    }

    [Test]
    public void RunCommandReportsAFailureWithItsExitCodeAndOutput()
    {
        string failing = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "echo broken & exit /b 3" : "echo broken; exit 3";
        CommandResult result = new CommandRunner().Run(failing, _sandbox.Root);
        Assert.That(result.ExitCode, Is.EqualTo(3));
        Assert.That(result.Output, Does.Contain("broken"));
        Assert.That(result.ToString(), Does.Contain("Exit code 3 (failed)"));
    }

    [Test]
    public void RunCommandRunsInTheWorkspaceFolder()
    {
        Write("marker.txt", "here");
        string list = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "dir /b" : "ls";
        Assert.That(new CommandRunner().Run(list, _sandbox.Root).Output, Does.Contain("marker.txt"));
    }

    [Test]
    public void RunCommandStopsOneThatRunsTooLong()
    {
        string slow = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "ping -n 30 127.0.0.1 > nul" : "sleep 30";
        var watch = System.Diagnostics.Stopwatch.StartNew();
        CommandResult result = new CommandRunner().Run(slow, _sandbox.Root, timeoutSeconds: 1);
        watch.Stop();
        Assert.That(result.TimedOut, Is.True);
        Assert.That(watch.Elapsed.TotalSeconds, Is.LessThan(15));
        Assert.That(result.ToString(), Does.Contain("ran too long"));
    }

    [Test]
    public void RunCommandKeepsOnlyTheEndOfLongOutput()
    {
        Assume.That(RuntimeInformation.IsOSPlatform(OSPlatform.Windows), Is.False, "The loop is written for sh.");
        CommandResult result = new CommandRunner().Run("i=0; while [ $i -lt 4000 ]; do echo line$i; i=$((i+1)); done", _sandbox.Root);
        Assert.That(result.OutputCut, Is.True);
        Assert.That(result.Output.Length, Is.LessThanOrEqualTo(CommandRunner.MaxOutputCharacters));
        Assert.That(result.Output, Does.Contain("line3999"));
        Assert.That(result.Output, Does.Not.Contain("line0\n"));
    }

    [Test]
    public void RunCommandAnswersAnEmptyCommandAndABadFolder()
    {
        Assert.That(new CommandRunner().Run("  ", _sandbox.Root).ToString(), Does.Contain("No command"));
        CommandResult result = new CommandRunner().Run("echo hi", Path.Combine(_root, "does-not-exist"));
        Assert.That(result.ToString(), Does.Contain("could not be started"));
    }

    // ---------- the tool list ----------

    [Test]
    public void CreateGivesTheSixToolsAndTheNameListsMatch()
    {
        var tools = CodeTools.Create(_sandbox);
        Assert.That(tools.Select(t => t.Name), Is.EquivalentTo(new[] { "read_file", "list_directory", "search_files", "edit_file", "write_file", "run_command" }));
        Assert.That(CodeTools.ReadOnlyToolNames.Concat(CodeTools.ChangingToolNames), Is.EquivalentTo(tools.Select(t => t.Name)));
        Assert.That(tools.Select(t => t.Description), Has.None.Empty);
    }
}
