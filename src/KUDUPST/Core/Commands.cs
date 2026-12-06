// KUDUPST's commands for scripts (no window): list a data file's folders, find emails, and export them. Files are only
// ever read. What this writes stays in English. lang.py: only Lang.T texts
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Kudupst.Core.Export;
using Kudupst.Core.Mail;
using Kudupst.Core.Pst;
using Kudupst.Core.Search;

namespace Kudupst.Core
{
    public static class Commands
    {
        /// <summary>What --help shows.</summary>
        public const string HelpText =
@"Commands for scripts (they open no window; the files are only read):

  kudupst --folders <file.pst>
      The folders in an Outlook data file (.pst or .ost), with how many items each holds.

  kudupst --search <file> <words> [--in everything|subject|from|to] [--after <date>] [--before <date>]
                   [--attachments] [--folder <folder>]
      Finds the emails and other items with every word (each can be the start of a word): the date, who sent it,
      the subject and the folder, newest first. Dates are written like 2026-03-31.
      --in                   where to look: everything (the usual: also the text and attachment names),
                             subject, from, or to (also Cc)
      --after, --before      only items sent on or after, or before, that day
      --attachments          only items with attachments
      --folder <folder>      only this folder and the folders in it, like ""Inbox/Projects""
      Exit code 0 when something was found, 1 when nothing was.

  kudupst --export <file> --to <folder or file> [--as <kind>] [--folder <folder>] [--leave-out-duplicates]
      Saves the items. --as is one of:
        eml           each item as an .eml file, in folders like the file's (the usual)
        attachments   the attachments, in folders like the file's
        csv           a list of the emails, in one .csv file
        vcf           the contacts, in one .vcf file
        contacts-csv  the contacts, in one .csv file for Outlook or Google
        ics           the calendar, in one .ics file
        pst           everything in a new Outlook data file (.pst)
      --folder <folder>      only this folder and the folders in it
      --leave-out-duplicates  emails found twice are saved once
      Exit code 0 when every item was saved, 1 when some couldn't be read.

  kudupst --help | --version

<file> can also be a single email (.msg or .eml). Files with a password are left to the window.";

        /// <summary>True when the command line asks for a script command rather than a window.</summary>
        public static bool IsScript(string[] args)
        {
            var first = args.FirstOrDefault(a => a.StartsWith("--", StringComparison.Ordinal))?.ToLowerInvariant();
            return first == "--folders" || first == "--search" || first == "--export" || first == "--help" || first == "--version" ||
                   args.Any(a => a == "-h" || a == "/?");
        }

        /// <summary>Runs a script command and returns its exit code.</summary>
        public static int Run(string[] args) => ScriptOutput.Run(() =>
        {
            if (args.Any(a => a == "-h" || a == "/?")) return ScriptOutput.Help(HelpText);
            var cmd = ScriptArgs.Parse(args, "attachments", "leave-out-duplicates");
            switch (cmd.Command)
            {
                case "help": return ScriptOutput.Help(HelpText);
                case "version":
                    ScriptOutput.Line($"{AppInfo.Name} {AppInfo.VersionText}");
                    return ScriptExit.Done;
                case "folders": return Folders(cmd);
                case "search": return Search(cmd);
                case "export": return Export(cmd);
                default: throw new ScriptUsageException($"Unknown command --{cmd.Command}.");
            }
        });

        /// <summary>Opens the file for reading; a file with a password is refused (it's never typed on a command line).</summary>
        private static MailSource Open(string path)
        {
            var full = Path.GetFullPath(path);
            if (!File.Exists(full)) throw new FileNotFoundException($"\"{path}\" can't be found.");
            var source = MailSource.Open(full);
            if (source.Store != null && source.Store.HasPassword)
            {
                source.Dispose();
                throw new InvalidOperationException("This file has a password, so scripts can't open it. Open it in KUDUPST.");
            }
            return source;
        }

        /// <summary>--folders: every folder with its count.</summary>
        private static int Folders(ScriptArgs cmd)
        {
            var file = cmd.Expect(1, "one Outlook data file")[0];
            cmd.NothingElse();
            using (var source = Open(file))
            {
                if (source.Store == null)
                {
                    ScriptOutput.Line("A single email: it has no folders.");
                    return ScriptExit.Done;
                }
                var store = source.Store;
                var total = 0;
                foreach (var f in store.AllFolders(store.Top).Where(f => f.Nid != store.TopNid && !f.IsSearchFolder))
                {
                    total += f.ItemCount;
                    ScriptOutput.Line($"{PathOf(store, f.Nid)}  ({Plural(f.ItemCount, "item")})");
                }
                ScriptOutput.Line($"In all: {Plural(total, "item")}.");
                return ScriptExit.Done;
            }
        }

        /// <summary>The search a --search command line asks for.</summary>
        public static SearchQuery Query(ScriptArgs cmd, IEnumerable<string> words)
        {
            var field = cmd.Choice("in", "everything", "everything", "subject", "from", "to");
            return new SearchQuery
            {
                Text = string.Join(" ", words),
                Field = field == "subject" ? SearchField.Subject : field == "from" ? SearchField.From : field == "to" ? SearchField.To : SearchField.Everything,
                From = Day(cmd, "after", 0),
                To = Day(cmd, "before", 0),
                OnlyWithAttachments = cmd.Has("attachments")
            };
        }

        /// <summary>A day given as 2026-03-31.</summary>
        private static DateTime? Day(ScriptArgs cmd, string name, int add)
        {
            var text = cmd.Value(name);
            if (text == null) return null;
            if (!DateTime.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
                throw new ScriptUsageException($"--{name} needs a day written like 2026-03-31.");
            return day.AddDays(add);
        }

        /// <summary>--search: every item with the words, newest first.</summary>
        private static int Search(ScriptArgs cmd)
        {
            var plain = cmd.AtLeastOne("a file and the words to find");
            if (plain.Count < 2) throw new ScriptUsageException("--search needs a file and the words to find.");
            var query = Query(cmd, plain.Skip(1));
            var folder = cmd.Value("folder");
            cmd.NothingElse();
            if (!Words.Of(query.Text).Any()) throw new ScriptUsageException("Give at least one word to find.");

            using (var source = Open(plain[0]))
            {
                var found = new List<(ExportItem Item, MailItem Mail)>();
                var unreadable = 0;
                var items = Items(source, folder);
                for (var i = 0; i < items.Count; i++)
                {
                    if (i % 200 == 0 && items.Count > 400) ScriptOutput.Progress($"\rLooking through {i} of {items.Count} items...");
                    MailItem mail;
                    try { mail = items[i].Load(); }
                    catch (Exception ex) when (Exporter.IsReadProblem(ex)) { unreadable++; continue; }
                    if (OpenFiles.Matches(mail, query)) found.Add((items[i], mail));
                }
                if (items.Count > 400) ScriptOutput.Progress("\r" + new string(' ', 50) + "\r");
                foreach (var (item, mail) in found.OrderByDescending(f => f.Mail.Date ?? f.Item.Date ?? DateTime.MinValue))
                {
                    var date = mail.Date ?? item.Date;
                    ScriptOutput.Line($"{(date.HasValue ? date.Value.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) : "(no date)        ")}  " +
                                      $"{(mail.From == null || mail.From.IsEmpty ? "(nobody)" : mail.From.Display)}  {(string.IsNullOrEmpty(mail.Subject) ? "(no subject)" : mail.Subject)}" +
                                      (item.FolderPath.Length > 0 ? $"  [{item.FolderPath}]" : string.Empty));
                }
                ScriptOutput.Line($"Found {Plural(found.Count, "item")} of {items.Count}." + (unreadable > 0 ? $" {Plural(unreadable, "item")} couldn't be read." : string.Empty));
                return found.Count > 0 ? ScriptExit.Done : ScriptExit.Found;
            }
        }

        /// <summary>The export kinds by the word --as takes.</summary>
        private static readonly Dictionary<string, ExportFormat> Kinds = new Dictionary<string, ExportFormat>
        {
            ["eml"] = ExportFormat.Eml,
            ["attachments"] = ExportFormat.Attachments,
            ["csv"] = ExportFormat.Csv,
            ["vcf"] = ExportFormat.Vcard,
            ["contacts-csv"] = ExportFormat.ContactsCsv,
            ["ics"] = ExportFormat.Ics,
            ["pst"] = ExportFormat.Pst
        };

        /// <summary>The export an --export command line asks for (the file to read comes back in `file`).</summary>
        public static ExportOptions ExportOptionsOf(ScriptArgs cmd, out string file, out string folder)
        {
            file = Path.GetFullPath(cmd.Expect(1, "one file to export from")[0]);
            var to = cmd.Value("to") ?? throw new ScriptUsageException("--export needs --to: the folder (or file) to save into.");
            var kind = cmd.Choice("as", "eml", Kinds.Keys.ToArray());
            folder = cmd.Value("folder");
            var options = new ExportOptions { Format = Kinds[kind], Destination = Path.GetFullPath(to), LeaveOutDuplicates = cmd.Has("leave-out-duplicates") };
            cmd.NothingElse();

            var oneFile = options.Format != ExportFormat.Eml && options.Format != ExportFormat.Attachments;
            if (oneFile)
            {
                var wanted = options.Format == ExportFormat.Vcard ? ".vcf" : options.Format == ExportFormat.Ics ? ".ics" : options.Format == ExportFormat.Pst ? ".pst" : ".csv";
                if (!string.Equals(Path.GetExtension(options.Destination), wanted, StringComparison.OrdinalIgnoreCase))
                    throw new ScriptUsageException($"--as {kind} saves one file: give --to a name ending in {wanted}.");
                if (File.Exists(options.Destination) || Directory.Exists(options.Destination))
                    throw new ScriptUsageException($"\"{options.Destination}\" is already there; choose another name.");
            }
            else if (File.Exists(options.Destination)) throw new ScriptUsageException("--to is a file; give a folder to save into.");
            if (OpenFiles.Same(options.Destination, file)) throw new ScriptUsageException("The file being read is never written to; choose another --to.");
            return options;
        }

        /// <summary>--export: the items saved as asked.</summary>
        private static int Export(ScriptArgs cmd)
        {
            var options = ExportOptionsOf(cmd, out var file, out var folder);
            using (var source = Open(file))
            {
                var items = Items(source, folder);
                var leftOut = 0;
                if (options.LeaveOutDuplicates)
                {
                    var (kept, count) = Exporter.LeaveOutDuplicates(items, CancellationToken.None);
                    items = kept;
                    leftOut = count;
                }
                ScriptOutput.Line($"Saving {Plural(items.Count, "item")} from {Path.GetFileName(file)} to {options.Destination}...");
                var result = Exporter.Run(items, options, (i, subject) =>
                {
                    if (i % 100 == 0 && i > 0) ScriptOutput.Progress($"\r{i} of {items.Count}...");
                }, CancellationToken.None);
                if (items.Count > 100) ScriptOutput.Progress("\r" + new string(' ', 30) + "\r");
                ScriptOutput.Line($"Saved {Plural(result.Exported, "item")}" +
                                  (result.Files > 1 ? $" in {Plural(result.Files, "file")}" : string.Empty) +
                                  (leftOut > 0 ? $"; {Plural(leftOut, "duplicate email")} left out" : string.Empty) + ".");
                if (options.Format == ExportFormat.Vcard || options.Format == ExportFormat.ContactsCsv || options.Format == ExportFormat.Ics)
                    if (result.Exported < items.Count - result.Problems.Count)
                        ScriptOutput.Line($"Only {(options.Format == ExportFormat.Ics ? "calendar items" : "contacts")} go into this kind of file; the rest were left out.");
                foreach (var p in result.Problems.Take(20)) ScriptOutput.Line("  Couldn't read " + p);
                if (result.Problems.Count > 20) ScriptOutput.Line($"  and {result.Problems.Count - 20} more.");
                if (result.FirstFile != null) ScriptOutput.Line((result.Files > 1 ? "The first: " : "File: ") + result.FirstFile);
                return result.Problems.Count > 0 ? ScriptExit.Found : ScriptExit.Done;
            }
        }

        /// <summary>The items in the file, or in the folder given and the folders in it, as things to read or export.</summary>
        public static List<ExportItem> Items(MailSource source, string folder)
        {
            var list = new List<ExportItem>();
            if (source.Store == null)
            {
                if (folder != null) throw new ScriptUsageException("A single email has no folders, so --folder doesn't apply.");
                var item = source.Single;
                list.Add(new ExportItem { Load = () => item, Subject = item.Subject, Date = item.Date });
                return list;
            }
            var store = source.Store;
            var start = store.Top;
            if (folder != null)
            {
                var wanted = folder.Replace('\\', '/').Trim('/');
                start = store.AllFolders(store.Top).FirstOrDefault(f => f.Nid != store.TopNid && string.Equals(PathOf(store, f.Nid), wanted, StringComparison.OrdinalIgnoreCase))
                        ?? throw new ScriptUsageException($"There's no folder \"{folder}\" in this file. --folders lists them.");
            }
            foreach (var f in store.AllFolders(start).Where(f => !f.IsSearchFolder))
            {
                var path = PathOf(store, f.Nid);
                List<ItemSummary> summaries;
                try { summaries = store.Items(f); }
                catch (PstException) { continue; }
                foreach (var s in summaries)
                {
                    var nid = s.Nid;
                    list.Add(new ExportItem { Load = () => store.ReadItem(nid), FolderPath = path, Subject = s.Subject, Date = s.Date, Store = store, Nid = nid });
                }
            }
            return list;
        }

        /// <summary>Where a folder is in the file, like "Inbox/Projects".</summary>
        public static string PathOf(PstStore store, uint nid)
        {
            try
            {
                return string.Join("/", store.PathOf(nid).Where(f => f.Nid != store.TopNid && f.Nid != PstStore.RootFolderNid).Select(f => f.Name));
            }
            catch (PstException)
            {
                return string.Empty;
            }
        }

        private static string Plural(int n, string word) => n == 1 ? "1 " + word : n.ToString(CultureInfo.InvariantCulture) + " " + word + "s";
    }
}
