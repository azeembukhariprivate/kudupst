// KUDUPST.exe --self-test --samples <folder>: opens real Outlook files and emails, and drives the windows (reading,
// search, export, contacts, calendar, deleted items, passwords, several files, saving as PST), keeping screenshots.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Kudupst.Core;
using Kudupst.Core.Export;
using Kudupst.Core.Mail;
using Kudupst.Core.Pst;

namespace Kudupst.Views
{
    /// <summary>
    /// KUDUPST.exe --self-test --samples folder: opens real Outlook files (the ones the unit tests download) in the
    /// real window and uses it: folders, emails in the Edge viewer, search with the index, every export (email files,
    /// PDF one by one and joined, attachments, CSV, contacts as .vcf and CSV, calendar as .ics), contacts and contact
    /// groups, the calendar by month, deleted items found inside a file, a password-protected file, an OST, .msg and .eml files, blocked
    /// internet pictures, the File Explorer integration, and every window in both themes. Writes self-test.log next to
    /// the exe; exits with 0 when everything passed.
    /// </summary>
    public static class SelfTest
    {
        /// <summary>True while the self-test runs (errors are kept instead of shown).</summary>
        public static bool Running { get; private set; }
        /// <summary>Errors that weren't expected.</summary>
        public static List<string> Errors { get; } = new List<string>();

        /// <summary>The self-test's log.</summary>
        private static StringBuilder _log;
        /// <summary>The folder for the test's files.</summary>
        private static string _temp;
        /// <summary>The folder of sample files.</summary>
        private static string _samples;

        /// <summary>A sample file's path.</summary>
        private static string Sample(string name)
        {
            var path = Path.Combine(_samples ?? string.Empty, name);
            if (!File.Exists(path)) throw new Exception($"the sample file {name} is missing (run the unit tests first, then --self-test --samples <their samples-cache folder>)");
            return path;
        }

        /// <summary>Runs every step and returns 0 when all passed.</summary>
        public static async Task<int> Run(string samples)
        {
            Running = true;
            _log = new StringBuilder();
            _samples = samples;
            _temp = Path.Combine(Path.GetTempPath(), "kudupst-selftest-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(_temp);
            var savedTheme = Settings.Theme;
            var savedPictures = Settings.AlwaysShowPictures;
            Settings.AlwaysShowPictures = false;

            await Step("Load themes and styles", () => { ThemeManager.Init(ThemeMode.Light); return Task.CompletedTask; });
            await Step("Theme keys and row templates", () =>
            {
                foreach (var key in new[] { "WindowBg", "SurfaceBg", "SurfaceAltBg", "Text", "SubtleText", "Accent", "BorderBrush", "InputBorder", "SelectionBg", "BannerBg", "BadText",
                                            "PrimaryButton", "SecondaryButton", "GhostButton", "LinkButton", "ChipRadio", "ChipToggle", "MonoBox", "TableList",
                                            "IconFolder", "IconMail", "IconAttach", "IconPicture", "IconPrint", "IconLock", "IconFilter", "IconCalendar", "IconUser",
                                            "IconTask", "IconNote", "IconSave", "IconExport", "IconHistory", "IconSettings", "IconInfo", "IconShield", "IconExternal", "IconTrash" })
                    Application.Current.FindResource(key);
                Expect(Templates.Folder != null && Templates.Mail != null, "row templates load");
                return Task.CompletedTask;
            });
            await Step("Edge engine (WebView2) is there", () =>
            {
                var version = Web.RuntimeVersion;
                Note("WebView2 " + version);
                Expect(version != null, "WebView2 runtime");
                return Task.CompletedTask;
            });

            MainWindow main = null;
            await Step("Start page", () =>
            {
                main = new MainWindow();
                OffScreen(main);
                main.Show();
                Pump();
                return Task.CompletedTask;
            });
            if (main != null)
            {
                await PstRound(main);
                await OstRound(main);
                await ContactsAndCalendarRound(main);
                await DeletedRound(main);
                await PasswordRound(main);
                await ScriptRound();
                await SingleFilesRound(main);
                await SeveralFilesRound(main);
                await Step("Dark theme", async () =>
                {
                    main.CloseAll();
                    main.OpenFile(Sample("enron.pst"));
                    main.ExpandAll();
                    var group = main.FolderRows.Select(r => r.Folder).First(f => f.Name == "TW-Commercial Group");
                    main.SelectFolder(group);
                    await Wait(() => main.CurrentFolder?.Nid == group.Nid && main.Rows.Count > 0, 30, "the folder");
                    ThemeManager.Apply(ThemeMode.Dark);
                    await ShowRow(main, "New OBA's");
                    await Capture(main.View, "Dark theme email");
                    Screenshots.All("Dark theme");
                    ShowAndClose(new SettingsWindow(main));
                    ShowAndClose(About.Build(main));
                    ShowAndClose(new ExportWindow(main));
                    ThemeManager.Apply(ThemeMode.Light);
                });
                await Step("Settings window", () => { ShowAndClose(new SettingsWindow(main)); return Task.CompletedTask; });
            foreach (var (code, heading) in new[] { ("ml", "ക്രമീകരണങ്ങൾ"), ("hi", "सेटिंग्स"), ("ar", "الإعدادات"), ("ta", "அமைப்புகள்") })
                await Step("In another language: " + code, () =>
                {
                    LangUi.Use(code);
                    try
                    {
                        Expect(Lang.Current == code, "the language to be loaded from the app");
                        var w = new SettingsWindow(main);
                        OffScreen(w);
                        w.Show();
                        Pump();
                        var texts = LangTexts(w);
                        Expect(texts.Any(t => t != null && t.Contains(heading)), "the settings window in the language: " + string.Join(" | ", texts.Take(8)));
                        Expect(!texts.Contains("Settings") && !texts.Contains("Appearance") && !texts.Contains("Updates"), "no English headings left: " + string.Join(" | ", texts.Take(12)));
                        Expect(w.FlowDirection == (code == "ar" ? FlowDirection.RightToLeft : FlowDirection.LeftToRight), "Arabic windows mirrored, others not");
                        Screenshots.One(w, "Settings in " + code);
                        w.Close();
                        Pump();
                    }
                    finally
                    {
                        LangUi.Use("en");
                    }
                    return Task.CompletedTask;
                });
                await Step("About window", () => { ShowAndClose(About.Build(main)); return Task.CompletedTask; });
                await Step("Close", () =>
                {
                    main.Close();
                    return Task.CompletedTask;
                });
            }
            await Step("File Explorer integration", () =>
            {
                ShellIntegration.RegisterMenu();
                Expect(ShellIntegration.IsMenuRegistered, "the right-click menu is added");
                Expect((ShellIntegration.MenuCommand() ?? string.Empty).EndsWith("\"%1\""), "menu command");
                ShellIntegration.RemoveMenu();
                Expect(!ShellIntegration.IsMenuRegistered, "the right-click menu is removed");
                ShellIntegration.RegisterOpen();
                Expect(ShellIntegration.IsOpenRegistered, "double-click is set up");
                ShellIntegration.RemoveOpen();
                Expect(!ShellIntegration.IsOpenRegistered, "double-click is removed");
                return Task.CompletedTask;
            });

            Settings.Theme = savedTheme;
            Settings.AlwaysShowPictures = savedPictures;
            PasswordWindow.AutoAnswer = null;
            _log.AppendLine(Errors.Count == 0 ? "SELF-TEST PASSED" : $"SELF-TEST FAILED ({Errors.Count})");
            try { File.WriteAllText(Path.Combine(Path.GetDirectoryName(AppInfo.ExePath) ?? ".", "self-test.log"), _log.ToString()); }
            catch { /* read-only folder */ }
            try { Directory.Delete(_temp, true); }
            catch { /* ignore */ }
            return Errors.Count == 0 ? 0 : 1;
        }

        // ================================================================== a PST file

        /// <summary>A PST: folders, emails, search and export.</summary>
        private static async Task PstRound(MainWindow main)
        {
            PstFolder group = null;
            await Step("Open a PST file", async () =>
            {
                main.CloseAll();
                Expect(main.OpenFile(Sample("enron.pst")), "opened");
                Expect(main.Source.IsDataFile && main.FolderRows.Count > 0, "folders listed");
                Expect(main.FolderRows.Any(r => r.Folder.Name == "lokay-m"), "lokay-m listed");
                await Wait(() => main.Index != null, 5, "the search index starts");
            });
            await Step("Go into a folder", async () =>
            {
                main.ExpandAll();
                group = main.FolderRows.Select(r => r.Folder).First(f => f.Name == "TW-Commercial Group");
                main.SelectFolder(group);
                await Wait(() => main.CurrentFolder?.Nid == group.Nid && main.Rows.Count > 0, 30, "the folder's emails");
                Expect(main.Rows.Any(r => r.Subject == "New OBA's"), "an email listed");
            });
            await Step("Read an email", async () =>
            {
                await ShowRow(main, "I/B Link Capacity for November and December 2001");
                var text = await main.View.PageText();
                Expect(text.Contains("Burlington Resources agrees to purchase"), "its text is on the page");
                Expect(text.Contains("Reames Julie"), "the sender is on the page");
                await Capture(main.View, "Reading an email");
            });
            await Step("Search", async () =>
            {
                await Wait(() => main.Index.Complete, 180, "the search index");
                Note(MailIndexText(main));
                main.SetSearch("Burlington");
                await Wait(() => main.IsSearching && main.Rows.Count > 0, 30, "search results");
                Expect(main.Rows.Any(r => r.Subject == "I/B Link Capacity for November and December 2001"), "found by a word in the text");
                Expect(main.Rows.All(r => r.FolderName.Length > 0), "results say which folder");
                main.SetSearch("reames", 0, 2);
                await Wait(() => main.Rows.Count > 0 && main.Rows.All(r => r.From.IndexOf("Reames", StringComparison.OrdinalIgnoreCase) >= 0), 30, "search by sender");
                main.ShowFilters(true);
                main.SetSearch("zzzzqqqq");
                await Wait(() => main.IsSearching && main.Rows.Count == 0, 30, "nothing found");
                main.ClearSearch();
                main.ShowFilters(false);
                await Wait(() => !main.IsSearching && main.Rows.Count > 0, 30, "back to the folder");
            });
            await Step("Email in its own window", async () =>
            {
                main.SelectRow(0);
                await ShownNow(main.View);
                var w = new ItemWindow(main.View.Item, main);
                OffScreen(w);
                var shown = Shown(w.View);
                w.Show();
                await shown;
                Pump();
                Screenshots.One(w, w.Title);
                w.Close();
            });
            await Step("Export as email files", async () =>
            {
                var dir = Path.Combine(_temp, "eml");
                var items = main.FolderItems(main.Source.Store.Top, true);
                var result = await Export(main, items, new ExportOptions { Format = ExportFormat.Eml, Destination = dir, KeepFolders = true });
                Expect(result.Exported == items.Count && result.Problems.Count == 0, $"all {items.Count} saved ({result.Exported}, problems: {string.Join("; ", result.Problems)})");
                var files = Directory.GetFiles(dir, "*.eml", SearchOption.AllDirectories);
                Expect(files.Length == items.Count, "one file each");
                Expect(Directory.Exists(Path.Combine(dir, "lokay-m", "MLOKAY (Non-Privileged)", "TW-Commercial Group")), "folders kept");
                var back = EmlReader.Read(files.First(f => f.Contains("I_B Link Capacity")));
                Expect(back.From.Address == "JReames@br-inc.com", "an exported email reads back");
            });
            await Step("Save as a new Outlook file", async () =>
            {
                var items = main.FolderItems(main.Source.Store.Top, true);
                var pst = Path.Combine(_temp, "copy.pst");
                var result = await Export(main, items, new ExportOptions { Format = ExportFormat.Pst, Destination = pst, KeepFolders = true });
                Expect(result.Exported == items.Count && result.Problems.Count == 0 && result.Files == 1, $"all {items.Count} saved ({result.Exported}, problems: {string.Join("; ", result.Problems)})");
                Expect(File.Exists(pst) && !File.Exists(pst + ".unfinished"), "the file is there under its own name");
                using (var copy = Core.Pst.PstStore.Open(pst))
                {
                    var folders = copy.AllFolders(copy.Top).ToList();
                    Expect(folders.Sum(f => copy.Items(f).Count) == items.Count, "the new file lists every item");
                    var folder = folders.First(f => f.Name == "TW-Commercial Group");
                    var mail = copy.ReadItem(copy.Items(folder).First(i => i.Subject.Contains("Link Capacity")).Nid);
                    Expect(mail.From.Address == "JReames@br-inc.com" && mail.Body.PlainText.Length > 0, "an email in the new file reads back");
                }
                Note($"{items.Count} items in a new .pst of {new FileInfo(pst).Length / 1024:N0} KB");
            });
            await Step("Export as PDF", async () =>
            {
                main.SelectFolder(group);
                await Wait(() => main.CurrentFolder?.Nid == group.Nid && main.Rows.Count > 0, 30, "the folder");
                var items = main.FolderItems(group, false);
                var dir = Path.Combine(_temp, "pdf");
                var result = await Export(main, items, new ExportOptions { Format = ExportFormat.Pdf, Destination = dir, KeepFolders = false });
                Expect(result.Exported == items.Count && result.Problems.Count == 0, "all saved: " + string.Join("; ", result.Problems));
                var files = Directory.GetFiles(dir, "*.pdf");
                Expect(files.Length == items.Count, "one PDF each");
                foreach (var f in files) Expect(Encoding.ASCII.GetString(File.ReadAllBytes(f), 0, 5) == "%PDF-", "a PDF: " + Path.GetFileName(f));
                var joined = Path.Combine(_temp, "pdf-one");
                var r2 = await Export(main, items, new ExportOptions { Format = ExportFormat.Pdf, Destination = joined, CombinePdf = true, KeepFolders = false });
                Expect(r2.Files == 1 && File.Exists(r2.FirstFile), $"one joined PDF (exported {r2.Exported}, files {r2.Files}, cancelled {r2.Cancelled}, problems: {string.Join("; ", r2.Problems)})");
                using (var doc = PdfSharp.Pdf.IO.PdfReader.Open(r2.FirstFile, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import))
                    Expect(doc.PageCount >= items.Count, $"pages: {doc.PageCount} for {items.Count} emails");
                Note($"{items.Count} emails as PDF");
            });
            await Step("Export attachments and a CSV list", async () =>
            {
                var items = main.FolderItems(main.Source.Store.Top, true);
                var csv = Path.Combine(_temp, "list.csv");
                var r = await Export(main, items, new ExportOptions { Format = ExportFormat.Csv, Destination = csv });
                Expect(File.ReadAllLines(csv).Length == items.Count + 1, "a row per email");
                var att = await Export(main, items, new ExportOptions { Format = ExportFormat.Attachments, Destination = Path.Combine(_temp, "att"), KeepFolders = false });
                Expect(att.Problems.Count == 0, "attachments: " + string.Join("; ", att.Problems));
                Expect(att.FirstFile != null && Core.ZoneMark.Has(att.FirstFile), "saved attachments are marked as from the internet, like Outlook's");
            });
            await Step("Export window", () =>
            {
                ShowAndClose(new ExportWindow(main));
                return Task.CompletedTask;
            });
        }

        /// <summary>The index's state, for the log.</summary>
        private static string MailIndexText(MainWindow main) => $"indexed {main.Index.Done} items";

        // ================================================================== an OST file

        /// <summary>An OST.</summary>
        private static async Task OstRound(MainWindow main)
        {
            await Step("Open an OST file (Outlook 2013 and later)", async () =>
            {
                main.CloseAll();
                Expect(main.OpenFile(Sample("mtnman1965@outlook.com.ost")), "opened without asking for a password");
                Expect(main.Source.Store.Top.Name == "IPM_SUBTREE", "the mailbox's folders");
                var inbox = main.FolderRows.First(r => r.Folder.Name == "Inbox").Folder;
                main.SelectFolder(inbox);
                await Wait(() => main.CurrentFolder?.Nid == inbox.Nid && main.Rows.Count == 5, 30, "the inbox");
                await ShowRow(main, "word attachment");
                Expect(main.View.Item.VisibleAttachments.Any(a => a.FileName == "OBA_2760.doc"), "the attachment");
                var text = await main.View.PageText();
                Expect(text.Contains("OBA_2760.doc"), "attachments listed on the page");
                await Capture(main.View, "An email with an attachment");
                await ShowRow(main, "never gonna give you up");
                Expect(!main.View.Item.VisibleAttachments.Any(), "a picture in the text isn't listed as an attachment");
                await Capture(main.View, "A picture in the text");
                var calendar = main.FolderRows.First(r => r.Folder.Name == "Calendar").Folder;
                main.SelectFolder(calendar);
                await Wait(() => main.CurrentFolder?.Nid == calendar.Nid && main.Rows.Count > 0, 30, "the calendar");
                main.SelectRow(0);
                await ShownNow(main.View);
                main.ShowSystemFolders(true);
                Expect(main.FolderRows.Any(r => r.Folder.Name == "Root - Mailbox"), "system folders shown");
                main.ShowSystemFolders(false);
            });
        }

        // ================================================================== contacts and the calendar

        /// <summary>Contacts and the calendar.</summary>
        private static async Task ContactsAndCalendarRound(MainWindow main)
        {
            await Step("Contacts and contact groups", async () =>
            {
                main.CloseAll();
                Expect(main.OpenFile(Sample("mtnman1965@outlook.com.ost")), "opened");
                var contacts = main.FolderRows.First(r => r.Folder.Name == "Contacts").Folder;
                main.SelectFolder(contacts);
                await Wait(() => main.CurrentFolder?.Nid == contacts.Nid && main.Rows.Count == 3, 30, "the contacts");
                Expect(main.Kind == MainWindow.ListKind.Contacts, "listed as contacts");
                Expect(main.Rows[0].Subject == "Ed Pfromer" && main.Rows[0].Line2.Contains("Klonzo, LLC") && main.Rows[0].Line2.Contains("epfromer@gmail.com"), "name, company and email in the list");
                await ShowRow(main, "Ed Pfromer");
                var text = await main.View.PageText();
                Expect(text.Contains("(720) 666-9776") && text.Contains("300 Edison Place") && text.Contains("President"), "the contact's details");
                Expect(text.Contains("rickroll.jpg") && !text.Contains("ContactPicture.jpg"), "the photo is shown, not listed as an attachment");
                await Capture(main.View, "A contact");
                await ShowRow(main, "Staff");
                text = await main.View.PageText();
                Expect(text.Contains("kpfromer2@gmail.com") && text.Contains("2 members"), "the group's members");
                await Capture(main.View, "A contact group");
                ShowAndClose(new ExportWindow(main));

                var items = main.FolderItems(contacts, false);
                var vcf = Path.Combine(_temp, "contacts.vcf");
                var r = await Export(main, items, new ExportOptions { Format = ExportFormat.Vcard, Destination = vcf });
                Expect(r.Exported == 3 && r.Problems.Count == 0, $"three saved as vCard ({r.Exported}; {string.Join("; ", r.Problems)})");
                var card = File.ReadAllText(vcf);
                Expect(card.Contains("FN:Ed Pfromer") && card.Contains("KIND:group") && card.Contains("PHOTO;ENCODING=b"), "the vCard file");
                var csv = Path.Combine(_temp, "contacts.csv");
                r = await Export(main, items, new ExportOptions { Format = ExportFormat.ContactsCsv, Destination = csv });
                Expect(r.Exported == 3 && File.ReadAllText(csv).StartsWith("Title,First Name,"), "the contacts CSV");
            });
            await Step("Calendar by month", async () =>
            {
                main.CloseAll();
                Expect(main.OpenFile(Sample("pstextractortest@outlook.com.ost")), "opened");
                var calendar = main.FolderRows.First(r => r.Folder.Name == "Calendar").Folder;
                main.SelectFolder(calendar);
                await Wait(() => main.CurrentFolder?.Nid == calendar.Nid && main.Rows.Count == 9, 30, "the calendar's 9 items");
                Expect(main.Kind == MainWindow.ListKind.Calendar, "listed as a calendar");
                var starts = main.Rows.Select(x => x.When ?? DateTime.MaxValue).ToList();
                Expect(starts.SequenceEqual(starts.OrderBy(x => x)), "oldest first");
                var groups = System.Windows.Data.CollectionViewSource.GetDefaultView(main.Rows).Groups;
                var august = new DateTime(2021, 8, 1).ToString("MMMM yyyy", System.Globalization.CultureInfo.CurrentCulture);
                Expect(groups != null && groups.Count == 1 && (groups[0] as System.Windows.Data.CollectionViewGroup)?.Name as string == august, "a month heading (all its items are in August 2021)");
                var weekly = main.Rows.First(x => x.Subject == "repeats every monday for 10 weeks");
                Expect(weekly.MarkText == "Repeats", "repeating items are marked");
                Expect(main.Rows.First(x => x.Subject == "all day event for 3 days").Line2.StartsWith("All day, 3 days"), "all-day items are marked");
                await ShowRow(main, "repeats every monday for 10 weeks");
                var text = await main.View.PageText();
                Expect(text.Contains("Every Monday, 10 times") && text.Contains("15 minutes before"), "how it repeats and the reminder");
                await Capture(main.View, "A repeating calendar item");
                await ShowRow(main, "meeting with attachments (jpg, pdf, text)");
                text = await main.View.PageText();
                Expect(text.Contains("home office") && text.Contains("accepted") && text.Contains("Organiser"), "where, the organiser and the replies");
                await Capture(main.View, "A meeting");
                ShowAndClose(new ExportWindow(main));

                var ics = Path.Combine(_temp, "calendar.ics");
                var r = await Export(main, main.FolderItems(calendar, false), new ExportOptions { Format = ExportFormat.Ics, Destination = ics });
                Expect(r.Exported == main.Rows.Count && r.Problems.Count == 0, $"every item saved as .ics ({r.Exported} of {main.Rows.Count}; {string.Join("; ", r.Problems)})");
                var cal = File.ReadAllText(ics);
                Expect(cal.Contains("RRULE:FREQ=WEEKLY;BYDAY=MO;WKST=SU;COUNT=10") && cal.Contains("BEGIN:VTIMEZONE"), "the .ics file");
            });
        }

        // ================================================================== deleted items found inside a file

        /// <summary>Deleted items found.</summary>
        private static async Task DeletedRound(MainWindow main)
        {
            await Step("Deleted items found inside a file", async () =>
            {
                main.CloseAll();
                Expect(main.OpenFile(Sample("example-2013.ost")), "opened");
                await Wait(() => main.FolderRows.Any(r => r.Folder.Nid == Recovery.FolderNid), 60, "the \"Found deleted items\" folder");
                var found = main.FolderRows.First(r => r.Folder.Nid == Recovery.FolderNid);
                Expect(found.Name == PstStore.FoundFolderName && ReferenceEquals(main.FolderRows.Last(), found), "at the end of the folders");
                main.SelectFolder(found.Folder);
                await Wait(() => main.CurrentFolder?.Nid == Recovery.FolderNid && main.Rows.Count == 3, 30, "the three deleted emails");
                Expect(main.Rows.All(r => r.Deleted && !r.Partial && r.MarkText == "Deleted"), "marked deleted");
                Expect(main.Rows.Any(r => r.Subject == "Test Attachment" && r.FolderLine == "Was in Sampler"), "the folder it was in");
                await ShowRow(main, "Test Attachment");
                var text = await main.View.PageText();
                Expect(text.Contains("Found inside the file (it was in Sampler)."), "the page says it was deleted");
                await Capture(main.View, "A deleted email found inside the file");
            });
            await Step("Look deeper for deleted items", async () =>
            {
                await main.LookDeeper();
                Expect(main.Source.Store.Found.Deep, "looked through the whole file");
                await Wait(() => main.Rows.Count == 4, 30, "a fourth, partly found email");
                var partial = main.Rows.Single(r => r.Partial);
                Expect(partial.Subject == "Test1" && partial.MarkText == "Partial", "marked partial");
                await ShowRow(main, "Test1");
                var text = await main.View.PageText();
                Expect(text.Contains("Only part of it is left"), "the page says it's partial");
                await Capture(main.View, "A partly found deleted email");
                await Wait(() => main.Index.Complete && main.Index.FoundIndexed == 4, 120, "the deleted emails in the search index");
                main.SetSearch("Test1");
                await Wait(() => main.IsSearching && main.Rows.Any(r => r.Subject == "Test1" && r.Deleted), 30, "the deleted email in search results");
                main.ClearSearch();
                main.CloseAll();
                Expect(main.OpenFile(Sample("example-2013.ost")), "opened again");
                await Wait(() => main.Source.Store.Found != null && main.Source.Store.Found.Deep, 30, "the deeper look remembered");
            });
        }

        // ================================================================== a file with a password

        /// <summary>A PST with a password.</summary>
        private static async Task PasswordRound(MainWindow main)
        {
            await Step("A file with a password", async () =>
            {
                main.CloseAll();
                PasswordWindow.AutoAnswer = () => "not the password";
                Expect(!main.OpenFile(Sample("passworded.pst")), "a wrong password doesn't open it");
                PasswordWindow.AutoAnswer = () => null;
                Expect(!main.OpenFile(Sample("passworded.pst")), "cancelled");
                PasswordWindow.AutoAnswer = () => string.Empty;
                Expect(main.OpenFile(Sample("passworded.pst")), "\"forgot the password\" opens it");
                Expect(main.FolderRows.Count > 0, "its folders");
                PasswordWindow.AutoAnswer = null;
                await Task.Delay(100);
            });
        }

        /// <summary>The commands for scripts, on the real sample files.</summary>
        private static async Task ScriptRound()
        {
            await Step("Portable mode: settings kept next to the app, and brought from this PC by a new portable copy", () =>
            {
                // What this PC has in the registry goes into a new portable copy's settings file.
                Settings.Theme = Settings.Theme; // so there's one to bring
                var copy = Path.Combine(_temp, "Portable copy");
                Portable.BringIn(Path.Combine(_temp, "no files"), copy, @"Software\" + AppInfo.Name);
                var brought = File.Exists(Path.Combine(copy, "settings.txt")) ? File.ReadAllText(Path.Combine(copy, "settings.txt")) : string.Empty;
                Expect(brought.Contains("\tTheme\t"), "the settings came along: " + brought.Replace("\n", " | "));
                // In portable mode settings go to the file, not the registry.
                var before = Settings.Theme;
                Portable.UseForTests(Path.Combine(_temp, "Portable data"));
                try
                {
                    Settings.Theme = ThemeMode.Dark;
                    Expect(Settings.Theme == ThemeMode.Dark && File.ReadAllText(Portable.SettingsFile).Contains("\tTheme\tDark"), "kept in the Data folder");
                }
                finally { Portable.UseForTests(null); }
                Expect(Settings.Theme == before, "the registry's own setting untouched");
                return Task.CompletedTask;
            });
            await Step("Commands for scripts (kudupst --folders, --search, --export)", () =>
            {
                (int Code, string Output) Script(params string[] args)
                {
                    var output = new StringWriter();
                    ScriptOutput.Capture = output;
                    try { return (Commands.Run(args), output.ToString()); }
                    finally { ScriptOutput.Capture = null; }
                }
                var folders = Script("--folders", Sample("enron.pst"));
                Expect(folders.Code == 0 && folders.Output.Contains("In all: "), "the folders: " + folders.Output);
                var search = Script("--search", Sample("enron.pst"), "enron", "--in", "from");
                Expect(search.Code == 0 && search.Output.Contains("Found "), "found by sender: " + search.Output.Substring(Math.Max(0, search.Output.Length - 200)));
                var to = Path.Combine(_temp, "script-export");
                var export = Script("--export", Sample("example-2013.ost"), "--to", to);
                Expect(export.Code == 0 && Directory.GetFiles(to, "*.eml", SearchOption.AllDirectories).Length > 0, "exported from an OST: " + export.Output);
                var locked = Script("--folders", Sample("passworded.pst"));
                Expect(locked.Code == ScriptExit.Failed && locked.Output.Contains("has a password"), "a file with a password is left to the window: " + locked.Output);
                _log.AppendLine("      " + search.Output.Split('\n').LastOrDefault(l => l.StartsWith("Found ")));
                return Task.CompletedTask;
            });
        }

        // ================================================================== single emails

        /// <summary>Single .msg and .eml emails.</summary>
        private static async Task SingleFilesRound(MainWindow main)
        {
            await Step("Open an .msg email", async () =>
            {
                main.CloseAll();
                Expect(main.OpenFile(Sample("multi-to.msg")), "opened");
                Expect(!main.Source.IsDataFile && main.Rows.Count == 1, "one email");
                await ShownNow(main.View);
                var text = await main.View.PageText();
                Expect(text.Contains("alice@example.com"), "its recipients");
                await Capture(main.View, "An msg file");
            });
            await Step("Open an .eml email, internet pictures blocked", async () =>
            {
                var path = Path.Combine(_temp, "remote.eml");
                File.WriteAllText(path,
                    "From: Shop <news@shop.example>\r\nTo: you@example.com\r\nSubject: Our sale\r\nDate: Tue, 5 Mar 2024 10:30:00 +0000\r\n" +
                    "MIME-Version: 1.0\r\nContent-Type: text/html; charset=utf-8\r\n\r\n<p>Big sale!</p><img src=\"https://shop.example/track.gif\" width=\"1\" height=\"1\">\r\n");
                Expect(main.OpenFile(path), "opened");
                await ShownNow(main.View);
                Expect(main.View.PicturesBlocked, "internet pictures blocked");
                var text = await main.View.PageText();
                Expect(text.Contains("Big sale!"), "the text is shown");
                Screenshots.All("Internet pictures blocked");
                await Capture(main.View, "Internet pictures blocked");
                var shown = Shown(main.View);
                main.View.ShowPictures();
                await shown;
                Expect(!main.View.PicturesBlocked && main.View.AllowRemote, "shown when asked");
            });
        }

        // ================================================================== several files at once

        /// <summary>Several files open at once.</summary>
        private static async Task SeveralFilesRound(MainWindow main)
        {
            OpenedFile enron = null, ost = null;
            await Step("Several files at once", async () =>
            {
                main.CloseAll();
                Expect(main.OpenFile(Sample("enron.pst")), "the PST opened");
                Expect(main.OpenFile(Sample("mtnman1965@outlook.com.ost")), "the OST opened too");
                Expect(main.OpenFile(Sample("multi-to.msg")), "an email opened too");
                Expect(main.Files.Count == 3, "three files open, got " + main.Files.Count);
                enron = main.Files.First(f => f.Path.EndsWith("enron.pst"));
                ost = main.Files.First(f => f.Path.EndsWith(".ost"));
                Expect(main.FolderRows.Count(r => r.IsFile) == 2, "each data file has its own entry in the folder list");
                Expect(main.FolderRows.Any(r => r.File == enron && r.Folder.Name == "lokay-m") && main.FolderRows.Any(r => r.File == ost && r.Folder.Name == "Inbox"), "each with its folders");
                var singles = main.FolderRows.LastOrDefault();
                Expect(singles != null && singles.IsSingles && singles.Count == 1, "the email under \"Single emails\", at the end");
                Expect(main.Title.StartsWith("3 files"), "the title says 3 files: " + main.Title);

                // Opening a file that's open already just goes to it.
                main.GoTo(ost);
                Expect(main.OpenFile(Sample("enron.pst")), "opened again");
                Expect(main.Files.Count == 3 && main.Shown == enron, "not twice, and shown");

                // The OST's contacts are in its own entry.
                var contacts = main.FolderRows.First(r => r.File == ost && r.Folder.Name == "Contacts").Folder;
                main.SelectFolder(contacts);
                await Wait(() => main.Shown == ost && main.Kind == MainWindow.ListKind.Contacts && main.Rows.Count > 0, 30, "the OST's contacts");
                Screenshots.All("Several files at once");
            });
            await Step("Search all open files", async () =>
            {
                await Wait(() => main.Files.Where(f => f.IsDataFile).All(f => f.Index != null && f.Index.Complete), 240, "both search indexes");
                main.GoTo(enron);
                main.SetSearch("rickroll");
                await Wait(() => main.IsSearching && main.Rows.Count > 0, 30, "results from the other file");
                Expect(main.Rows.All(r => r.File == ost), "rickroll is only in the OST");
                Expect(main.Rows.All(r => r.FolderName.StartsWith(ost.Name)), "each result says which file it's from");
                main.SetSearch("Burlington");
                await Wait(() => main.IsSearching && main.Rows.Count > 0 && main.Rows.All(r => r.File == enron), 30, "results from the PST");
                main.SetSearch("multiple recipients");
                await Wait(() => main.IsSearching && main.Rows.Any(r => r.Item != null && r.Item.Subject.StartsWith("Test: multiple To")), 30, "the single email found too");
                Expect(main.Rows.First(r => r.Item != null).FolderName.StartsWith("Single emails"), "it says it's a single email");
                await ShowRow(main, main.Rows.First(r => r.Item != null).Subject);
                Screenshots.All("Search all open files");

                // "This file": only the PST shown.
                main.SetSearch("rickroll", 1);
                await Wait(() => main.IsSearching && main.Rows.Count == 0, 30, "nothing in this file");
                main.SetSearch("rickroll", 0);
                await Wait(() => main.IsSearching && main.Rows.Count > 0, 30, "found again in all files");
                var items = main.ListedRows.Select(main.ToExport).ToList();
                Expect(items.All(i => i.FolderPath.StartsWith(ost.Name)), "exported results keep their file's name in their folder");
                var result = await Export(main, items, new ExportOptions { Format = ExportFormat.Csv, Destination = Path.Combine(_temp, "across") });
                Expect(result.Exported == items.Count && result.Problems.Count == 0, "search results from another file exported");
                main.ClearSearch();
            });
            await Step("Export everything in all open files", () =>
            {
                var all = main.AllFilesItems();
                var inPst = main.FolderItems(enron, enron.Store.Top, true).Count;
                Expect(inPst > 0 && all.Count(i => i.FolderPath.StartsWith(enron.Name)) == inPst, "every item of the PST, under its name");
                Expect(all.Any(i => i.FolderPath.StartsWith(ost.Name)), "items of the OST");
                Expect(all.Count(i => i.FolderPath == "Single emails") == 1, "and the single email");
                var w = new ExportWindow(main);
                OffScreen(w);
                w.Show();
                Pump();
                Screenshots.One(w, "Export with several files open");
                w.Close();
                return Task.CompletedTask;
            });
            await Step("Close one file", async () =>
            {
                main.SetSearch("rickroll", 0);
                await Wait(() => main.IsSearching && main.Rows.Count > 0, 30, "results");
                main.CloseFile(ost);
                Expect(main.Files.Count == 2 && !main.Files.Contains(ost), "two files left");
                Expect(main.FolderRows.All(r => r.File != ost), "its folders are gone");
                await Wait(() => main.IsSearching && main.Rows.All(r => r.File != ost), 30, "its results are gone");
                Expect(ost.Closed, "the file was let go");
                main.ClearSearch();
            });
            await Step("The open files come back next time", async () =>
            {
                var gone = Path.Combine(_temp, "moved away.pst");
                var saved = OpenFiles.Save(main.Files.Select(f => f.Path).Concat(new[] { gone, Sample("passworded.pst") }));
                main.CloseAll();
                Expect(main.Files.Count == 0, "all closed");
                PasswordWindow.AutoAnswer = () => string.Empty;
                var asked = 0;
                var answer = PasswordWindow.AutoAnswer;
                PasswordWindow.AutoAnswer = () => { asked++; return answer(); };
                var note = main.RestoreSession(saved);
                PasswordWindow.AutoAnswer = null;
                Expect(main.Files.Count == 3, "the PST, the email and the file with a password are back: " + string.Join(", ", main.Files.Select(f => f.Name)));
                Expect(asked == 1, "the file with a password asked again");
                Expect(note != null && note.Contains("moved away.pst"), "a note about the file that isn't there: " + note);
                Expect(main.Shown != null, "a file is shown");
                await Wait(() => main.Rows.Count > 0 || main.CurrentFolder != null, 30, "its folder");
                Screenshots.All("Open files came back");
                main.CloseAll();
            });
            await Step("Duplicate emails", async () =>
            {
                main.CloseAll();
                // Two PST files with copies: one email three times in the first file and once in the second, one (with no
                // message ID) twice, and one that isn't copied.
                MailItem M(string subject, string id, string body) => new MailItem
                {
                    Subject = subject, From = new MailAddress("Ann", "ann@example.com"), MessageId = id,
                    Sent = new DateTime(2024, 3, 4, 10, 20, 30, DateTimeKind.Utc), LoadBody = () => new MailBody { Text = body }
                };
                var report = M("Quarterly report", "<report@mail.example.com>", "The numbers are in.");
                var photos = M("Photos", string.Empty, "Here are the photos from Saturday.");
                var other = M("Something else", "<other@mail.example.com>", "Not a copy.");
                ExportItem I(MailItem m, string folder) => new ExportItem { Load = () => m, FolderPath = folder, Subject = m.Subject, Date = m.Date };
                var first = Path.Combine(_temp, "copies.pst");
                var second = Path.Combine(_temp, "copies-too.pst");
                var made = Exporter.Run(new List<ExportItem> { I(report, "Inbox"), I(photos, "Inbox"), I(other, "Inbox"), I(report, "Archive"), I(photos, "Archive"), I(report, "Old mail") },
                    new ExportOptions { Format = ExportFormat.Pst, Destination = first }, null, default);
                var made2 = Exporter.Run(new List<ExportItem> { I(report, "Inbox") }, new ExportOptions { Format = ExportFormat.Pst, Destination = second }, null, default);
                Expect(made.Problems.Count == 0 && made2.Problems.Count == 0 && File.Exists(first) && File.Exists(second), "two PST files with copies made");
                Expect(main.OpenFile(first) && main.OpenFile(second), "both opened");
                await main.FindDuplicates();
                Expect(main.DuplicateCopies == 4, "4 copies found (3 of the report, 1 of the photos), got " + main.DuplicateCopies);
                Expect(main.DuplicateGroups.Count == 2, "of 2 emails");
                var row = main.FolderRows.LastOrDefault();
                Expect(row != null && row.IsDuplicates && row.Count == 4, "\"Duplicate emails\" at the end of the folder list, with the number of copies");
                await Wait(() => main.ShowingDuplicates && main.Rows.Count == 4, 30, "the copies listed");
                Expect(main.Rows.Count(r => r.Subject == "Quarterly report") == 3 && main.Rows.Count(r => r.Subject == "Photos") == 1, "the copies of each");
                Expect(main.Rows.Any(r => r.File.Path == second), "a copy in the other file");
                Expect(main.Rows.All(r => r.FolderName.Contains("a copy of the one in")), "each says where the one kept is: " + main.Rows[0].FolderName);
                await ShowRow(main, "Photos");
                Screenshots.All("Duplicate emails");

                // Exporting from a folder: copies are left out unless the tick is taken off.
                main.GoTo(main.Files[0]);
                await Wait(() => !main.ShowingDuplicates && main.CurrentFolder != null, 30, "a folder shown again");
                var w = new ExportWindow(main);
                OffScreen(w);
                w.Show();
                Pump();
                Expect(w.LeavesOutDuplicates, "\"Leave out duplicate emails\" is ticked once copies were found");
                Screenshots.One(w, "Export leaving out duplicate emails");
                w.Close();
                var items = main.AllFilesItems();
                Expect(items.Count == 7, "7 emails in the two files, got " + items.Count);
                var result = await Export(main, items, new ExportOptions { Format = ExportFormat.Csv, Destination = Path.Combine(_temp, "without copies.csv"), LeaveOutDuplicates = true });
                Expect(result.LeftOutDuplicates == 4 && result.Exported == 3 && result.Problems.Count == 0, $"one of each exported ({result.Exported}), copies left out ({result.LeftOutDuplicates})");
                var lines = File.ReadAllLines(Path.Combine(_temp, "without copies.csv"));
                Expect(lines.Count(l => l.Contains("Quarterly report")) == 1, "the report once in the list");

                // Closing a file: what was found no longer fits, so it's forgotten.
                main.CloseFile(main.Files.First(f => f.Path == second));
                Expect(main.DuplicateCopies == 0 && !main.FolderRows.Any(r => r.IsDuplicates), "forgotten when a file is closed");
                main.CloseAll();
            });
            await Step("Whole conversations", async () =>
            {
                main.CloseAll();
                // A conversation in two PST files and a single .eml: the first email sent, a reply received, and the answer
                // to it saved as an .eml; plus an email on its own.
                MailItem M(string subject, string id, string replyTo, int day, string from, string to, string body)
                {
                    var m = new MailItem
                    {
                        Subject = subject, From = new MailAddress(from.Split('@')[0], from), MessageId = id, InReplyTo = replyTo, References = replyTo,
                        Sent = new DateTime(2024, 6, day, 9, 30, 0, DateTimeKind.Utc), DisplayTo = to, LoadBody = () => new MailBody { Text = body }
                    };
                    m.Recipients.Add(new Recipient { Address = new MailAddress(to, to.ToLowerInvariant() + "@example.com") });
                    return m;
                }
                var start = M("Picnic on Sunday", "<picnic-1@mail.example.com>", string.Empty, 3, "ann@example.com", "Bob", "Shall we have a picnic on Sunday?");
                var reply = M("RE: Picnic on Sunday", "<picnic-2@mail.example.com>", "<picnic-1@mail.example.com>", 4, "bob@example.com", "Ann", "Yes! I'll bring the mangoes.");
                var answer = M("RE: RE: Picnic on Sunday", "<picnic-3@mail.example.com>", "<picnic-2@mail.example.com>", 5, "ann@example.com", "Bob", "Lovely, see you at the park.");
                var alone = M("Library books", "<books@mail.example.com>", string.Empty, 2, "ann@example.com", "Carl", "They're due on Friday.");
                ExportItem I(MailItem m, string folder) => new ExportItem { Load = () => m, FolderPath = folder, Subject = m.Subject, Date = m.Date };
                var sent = Path.Combine(_temp, "talk-sent.pst");
                var inbox = Path.Combine(_temp, "talk-inbox.pst");
                var eml = Path.Combine(_temp, "Picnic answer.eml");
                var made = Exporter.Run(new List<ExportItem> { I(start, "Inbox"), I(alone, "Inbox") }, new ExportOptions { Format = ExportFormat.Pst, Destination = sent }, null, default);
                var made2 = Exporter.Run(new List<ExportItem> { I(reply, "Inbox") }, new ExportOptions { Format = ExportFormat.Pst, Destination = inbox }, null, default);
                EmlWriter.Save(answer, eml);
                Expect(made.Problems.Count == 0 && made2.Problems.Count == 0 && File.Exists(eml), "two PST files and an email made");
                Expect(main.OpenFile(sent) && main.OpenFile(inbox) && main.OpenFile(eml), "all three opened");

                main.GoTo(main.Files.First(f => f.Path == inbox));
                await Wait(() => main.Rows.Any(r => r.Subject == reply.Subject), 30, "the reply listed");
                await ShowRow(main, reply.Subject);
                await main.ShowConversation(main.SelectedRows.Single());
                Expect(main.ShowingConversation, "the conversation is shown");
                Expect(main.Rows.Select(r => r.Subject).SequenceEqual(new[] { start.Subject, reply.Subject, answer.Subject }),
                    "the three emails, oldest first, from both files and the .eml: " + string.Join(" | ", main.Rows.Select(r => r.Subject)));
                Expect(main.SelectedRows.Single().Subject == reply.Subject, "the email asked about is selected");
                Expect(main.ListTitle.Contains("Picnic on Sunday") && !main.ListTitle.Contains("RE:"), "titled with the subject: " + main.ListTitle);
                Expect(main.StatusText.Contains("3"), "the number of emails and the dates: " + main.StatusText);
                Expect(main.Rows.All(r => r.FolderName.Length > 0), "each says where it is");
                await ShowRow(main, answer.Subject);
                Screenshots.All("Whole conversation");

                // Back to the folder shown before.
                main.LeaveConversation();
                await Wait(() => !main.ShowingConversation && main.CurrentFolder != null && main.Rows.Any(r => r.Subject == reply.Subject), 30, "the folder shown again");

                // An email on its own says so.
                main.GoTo(main.Files.First(f => f.Path == sent));
                await Wait(() => main.Rows.Any(r => r.Subject == alone.Subject), 30, "the email on its own listed");
                await ShowRow(main, alone.Subject);
                await main.ShowConversation(main.SelectedRows.Single());
                Expect(!main.ShowingConversation && main.StatusText.Contains("isn't part of a longer conversation"), "an email on its own: " + main.StatusText);

                // Closing a file: what was found is forgotten, and the conversation is put together again without it.
                main.CloseFile(main.Files.First(f => f.Path == eml));
                main.GoTo(main.Files.First(f => f.Path == sent));
                await Wait(() => main.Rows.Any(r => r.Subject == start.Subject), 30, "the first email listed");
                await ShowRow(main, start.Subject);
                await main.ShowConversation(main.SelectedRows.Single());
                Expect(main.ShowingConversation && main.Rows.Count == 2, "two emails left once the .eml is closed, got " + main.Rows.Count);
                main.CloseAll();
            });
        }

        // ================================================================== helpers

        /// <summary>Exports items with these options.</summary>
        private static Task<ExportResult> Export(MainWindow main, List<ExportItem> items, ExportOptions options)
        {
            var w = new ExportWindow(main);
            OffScreen(w);
            w.Show();
            var task = w.Run(items, options);
            return task.ContinueWith(t =>
            {
                w.Close();
                return t.Result;
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        /// <summary>Selects the email with this subject and waits until the page shows it.</summary>
        private static async Task ShowRow(MainWindow main, string subject)
        {
            var index = main.Rows.ToList().FindIndex(r => r.Subject == subject);
            Expect(index >= 0, "\"" + subject + "\" in the list");
            main.SelectRow(index);
            await Wait(() => main.View.ShownItem != null && main.View.ShownItem.Subject == subject, 30, "\"" + subject + "\" to show");
        }

        /// <summary>Waits until the page on screen shows the email the view has.</summary>
        private static Task ShownNow(MailView view) =>
            Wait(() => view.Item != null && ReferenceEquals(view.ShownItem, view.Item), 30, "the email to show");

        /// <summary>Waits until the item is shown.</summary>
        private static Task Shown(MailView view)
        {
            var done = new TaskCompletionSource<bool>();
            void Handler()
            {
                view.Shown -= Handler;
                done.TrySetResult(true);
            }
            view.Shown += Handler;
            return Task.WhenAny(done.Task, Task.Delay(TimeSpan.FromSeconds(30))).ContinueWith(t =>
            {
                if (t.Result != done.Task) throw new Exception("timed out waiting for the email to show");
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        /// <summary>Takes a screenshot of the item shown.</summary>
        private static async Task Capture(MailView view, string name)
        {
            try
            {
                Directory.CreateDirectory(Screenshots.Folder);
                var path = Path.Combine(Screenshots.Folder, $"web {name}.png");
                using (var fs = File.Create(path)) await view.Capture(fs);
            }
            catch (Exception ex)
            {
                Note("couldn't capture the page: " + ex.Message);
            }
        }

        /// <summary>Runs one step, writing to the log whether it passed.</summary>
        private static async Task Step(string name, Func<Task> action)
        {
            var before = Errors.Count;
            var started = DateTime.UtcNow;
            try
            {
                await action();
                Pump();
                Screenshots.All(name);
                if (Errors.Count > before) throw new Exception(string.Join(" | ", Errors.Skip(before)));
                _log.AppendLine($"ok    {name} ({(DateTime.UtcNow - started).TotalSeconds:0.0}s)");
            }
            catch (Exception ex)
            {
                if (Errors.Count == before) Errors.Add(name + ": " + ex.Message);
                _log.AppendLine("FAIL  " + name + ": " + ex);
            }
        }

        /// <summary>Adds a note to the log under the step.</summary>
        private static void Note(string text) => _log.AppendLine("      " + text);

        /// <summary>Fails the step when the condition isn't true.</summary>
        private static void Expect(bool condition, string what)
        {
            if (!condition) throw new Exception("expected " + what);
        }

        /// <summary>Waits until the condition is true (failing after some seconds).</summary>
        private static async Task Wait(Func<bool> condition, int seconds, string what)
        {
            var until = DateTime.UtcNow.AddSeconds(seconds);
            while (!condition())
            {
                if (DateTime.UtcNow > until) throw new Exception("timed out waiting for " + what);
                await Task.Delay(50);
            }
        }

        /// <summary>Lets the windows handle what's waiting.</summary>
        private static void Pump()
        {
            foreach (Window w in Application.Current.Windows) w.UpdateLayout();
            Application.Current.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
        }

        /// <summary>Puts a window where it can't be seen.</summary>
        private static void OffScreen(Window w)
        {
            w.WindowStartupLocation = WindowStartupLocation.Manual;
            w.WindowState = WindowState.Normal;
            w.Left = -20000;
            w.Top = -20000;
            w.ShowActivated = false;
            w.ShowInTaskbar = false;
        }

        /// <summary>Shows a window, takes its screenshot and closes it.</summary>
        private static void ShowAndClose(Window w)
        {
            OffScreen(w);
            w.Show();
            Pump();
            Screenshots.One(w, w.Title);
            w.Close();
        }

        /// <summary>Every text a window shows (its title too), for checking it's in the chosen language.</summary>
        private static List<string> LangTexts(Window w)
        {
            var list = new List<string> { w.Title };
            void Walk(DependencyObject o)
            {
                if (o is System.Windows.Controls.TextBlock t) list.Add(t.Text);
                else if (o is System.Windows.Controls.ContentControl c && c.Content is string text) list.Add(text);
                foreach (var child in LogicalTreeHelper.GetChildren(o))
                    if (child is DependencyObject d) Walk(d);
            }
            Walk(w);
            return list;
        }
    }
}
