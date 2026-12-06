// The commands for scripts: a data file's folders, finding emails, exporting them, and mistakes in the command line.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Kudupst.Core;
using Kudupst.Core.Export;
using Kudupst.Core.Mail;

namespace Kudupst.Tests
{
    public static partial class Program
    {
        /// <summary>Runs a command as a script would: its exit code and what it wrote.</summary>
        private static (int Code, string Output) Script(params string[] args)
        {
            var output = new StringWriter();
            ScriptOutput.Capture = output;
            try
            {
                return (Commands.Run(args), output.ToString().Replace("\r\n", "\n"));
            }
            finally
            {
                ScriptOutput.Capture = null;
            }
        }

        private static void TestScriptCommands()
        {
            var dir = Path.Combine(_root, "script");
            Directory.CreateDirectory(dir);
            var plans = Mail("Plans for Friday", "See you at the lake at ten.", "<plans@example.com>");
            var budget = Mail("Budget", "The numbers for March.", "<budget@example.com>", new DateTime(2025, 6, 1, 9, 0, 0, DateTimeKind.Utc), "carl@example.com");
            var items = new List<ExportItem>
            {
                new ExportItem { Load = () => plans, FolderPath = "Inbox", Subject = plans.Subject, Date = plans.Date },
                new ExportItem { Load = () => budget, FolderPath = "Inbox/Projects", Subject = budget.Subject, Date = budget.Date },
                new ExportItem { Load = () => plans, FolderPath = "Archive", Subject = plans.Subject, Date = plans.Date }
            };
            var pst = Path.Combine(dir, "mail.pst");
            var made = Exporter.Run(items, new ExportOptions { Format = ExportFormat.Pst, Destination = pst }, null, default);
            Equal(3, made.Exported, "the test file is made");

            // --folders
            var folders = Script("--folders", pst);
            Equal(ScriptExit.Done, folders.Code, "folders: 0");
            Check(folders.Output.Contains("Inbox  (1 item)\n") && folders.Output.Contains("Inbox/Projects  (1 item)\n") && folders.Output.Contains("Archive  (1 item)\n"), "each folder: " + folders.Output);
            Check(folders.Output.Contains("In all: 3 items."), "the total");

            // --search
            var lake = Script("--search", pst, "lake");
            Equal(ScriptExit.Done, lake.Code, "found: 0");
            Check(lake.Output.Contains("2024-03-04 ") && lake.Output.Contains("Ann <ann@example.com>  Plans for Friday  [Inbox]") && lake.Output.Contains("[Archive]"), "both copies: " + lake.Output);
            Check(lake.Output.Contains("Found 2 items of 3."), "the count");
            Equal(ScriptExit.Found, Script("--search", pst, "mountains").Code, "nothing found: 1");
            var inFolder = Script("--search", pst, "BUDG", "--in", "subject", "--folder", "inbox/projects");
            Check(inFolder.Code == 0 && inFolder.Output.Contains("Budget  [Inbox/Projects]") && inFolder.Output.Contains("Found 1 item of 1."), "a word's start, in a folder: " + inFolder.Output);
            Equal(ScriptExit.Found, Script("--search", pst, "lake", "--in", "from").Code, "only where asked");
            Equal(ScriptExit.Done, Script("--search", pst, "carl", "--in", "from").Code, "the sender");
            Equal(ScriptExit.Done, Script("--search", pst, "numbers", "--after", "2025-01-01").Code, "after a day");
            Equal(ScriptExit.Found, Script("--search", pst, "lake", "--after", "2025-01-01").Code, "nothing that late");
            Equal(ScriptExit.Found, Script("--search", pst, "lake", "--attachments").Code, "only with attachments");

            // --export
            var emls = Path.Combine(dir, "emls");
            var export = Script("--export", pst, "--to", emls);
            Equal(ScriptExit.Done, export.Code, "exported: 0");
            Equal(3, Directory.GetFiles(emls, "*.eml", SearchOption.AllDirectories).Length, "an .eml per item");
            Check(Directory.Exists(Path.Combine(emls, "Inbox", "Projects")), "in folders like the file's");
            var once = Path.Combine(dir, "once");
            var unique = Script("--export", pst, "--to", once, "--leave-out-duplicates");
            Check(unique.Output.Contains("Saved 2 items in 2 files; 1 duplicate email left out."), "duplicates left out: " + unique.Output);
            var csv = Path.Combine(dir, "list.csv");
            Equal(ScriptExit.Done, Script("--export", pst, "--to", csv, "--as", "csv", "--folder", "Inbox").Code, "a list of one folder");
            var lines = File.ReadAllLines(csv);
            Check(lines.Length == 3 && lines.Any(l => l.Contains("Budget")) && lines.Any(l => l.Contains("Plans for Friday")), "the folder and the one in it: " + string.Join(" | ", lines));
            var copy = Path.Combine(dir, "projects.pst");
            Equal(ScriptExit.Done, Script("--export", pst, "--to", copy, "--as", "pst", "--folder", "Inbox/Projects").Code, "a new PST");
            Check(Script("--folders", copy).Output.Contains("In all: 1 item."), "with the one folder's item");

            // A single email.
            var eml = Path.Combine(dir, "one.eml");
            File.WriteAllBytes(eml, EmlWriter.Write(plans));
            Check(Script("--folders", eml).Output.Contains("A single email: it has no folders."), "a single email's folders");
            Equal(ScriptExit.Done, Script("--search", eml, "lake").Code, "a single email searched");
            Equal(ScriptExit.Done, Script("--export", eml, "--to", Path.Combine(dir, "single")).Code, "and exported");

            // Real files from other projects (as the self-test uses them).
            Check(Script("--folders", Samples.Enron).Output.Contains("In all: "), "a real PST's folders");
            var enron = Script("--search", Samples.Enron, "enron", "--in", "from");
            Check(enron.Code == 0 && enron.Output.Contains("Found "), "found by sender in a real PST: " + enron.Output.Substring(Math.Max(0, enron.Output.Length - 300)));
            var fromOst = Path.Combine(dir, "from-ost");
            Equal(ScriptExit.Done, Script("--export", Samples.Example2013, "--to", fromOst).Code, "exported from a real OST");
            Check(Directory.GetFiles(fromOst, "*.eml", SearchOption.AllDirectories).Length > 0, "with .eml files");
            var locked = Script("--folders", Samples.Passworded);
            Check(locked.Code == ScriptExit.Failed && locked.Output.Contains("has a password"), "a file with a password is left to the window");

            // Mistakes.
            Equal(ScriptExit.WrongUse, Script("--search", pst).Code, "no words");
            Equal(ScriptExit.WrongUse, Script("--search", pst, "lake", "--after", "4/3/2024").Code, "a date written another way");
            Equal(ScriptExit.WrongUse, Script("--search", pst, "lake", "--in", "body").Code, "--in it doesn't know");
            Equal(ScriptExit.WrongUse, Script("--search", pst, "lake", "--folder", "Sent").Code, "a folder that isn't there");
            Equal(ScriptExit.WrongUse, Script("--search", eml, "lake", "--folder", "Inbox").Code, "a single email has no folders");
            Equal(ScriptExit.WrongUse, Script("--export", pst).Code, "no --to");
            Equal(ScriptExit.WrongUse, Script("--export", pst, "--to", Path.Combine(dir, "x"), "--as", "pdf").Code, "a kind it can't save");
            Equal(ScriptExit.WrongUse, Script("--export", pst, "--to", Path.Combine(dir, "folder"), "--as", "csv").Code, "one file needs its name");
            Equal(ScriptExit.WrongUse, Script("--export", pst, "--to", csv, "--as", "csv").Code, "never over a file that's there");
            Equal(ScriptExit.WrongUse, Script("--export", pst, "--to", pst, "--as", "pst").Code, "never over the file being read");
            Equal(ScriptExit.Failed, Script("--folders", Path.Combine(dir, "none.pst")).Code, "a file that isn't there");

            var help = Script("--help");
            Check(help.Code == 0 && help.Output.Contains("kudupst --search <file> <words>") && help.Output.Contains("Exit codes:"), "help");
            Check(Commands.IsScript(new[] { "--export", "a.pst", "--to", "x" }) && !Commands.IsScript(new[] { "a.pst" }) && !Commands.IsScript(new[] { "--register-open" }) &&
                  !Commands.IsScript(new[] { "--self-test", "--samples", "x" }), "script command lines");
        }
    }
}
