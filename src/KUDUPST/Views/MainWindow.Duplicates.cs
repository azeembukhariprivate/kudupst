// Duplicate emails in the main window: "Find duplicate emails" looks through every open file in the background, and the
// copies are listed under a made-up "Duplicate emails" row at the end of the folder list. Nothing is changed in any file:
// the copies are only shown, and left out of an export when asked (ExportWindow).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Kudupst.Core;
using Kudupst.Core.Mail;
using Kudupst.Core.Pst;

namespace Kudupst.Views
{
    public sealed partial class MainWindow
    {
        /// <summary>The emails kept more than once in the open files (null until looked for).</summary>
        private List<DuplicateGroup<MailRow>> _duplicates;
        /// <summary>Set while the open files are being looked through.</summary>
        private CancellationTokenSource _duplicateCancel;
        /// <summary>True while the copies are listed.</summary>
        private bool _duplicatesShown;

        /// <summary>How many copies were found (0 when none, or not looked for yet).</summary>
        public int DuplicateCopies => _duplicates?.Sum(g => g.Copies.Count) ?? 0;
        /// <summary>The groups found (for the self-test).</summary>
        public IReadOnlyList<DuplicateGroup<MailRow>> DuplicateGroups => _duplicates ?? new List<DuplicateGroup<MailRow>>();
        /// <summary>True while the list shows the copies.</summary>
        public bool ShowingDuplicates => _duplicatesShown;
        /// <summary>True while the open files are being looked through.</summary>
        public bool FindingDuplicates => _duplicateCancel != null;

        /// <summary>The words on the "Find duplicate emails" link.</summary>
        private const string FindDuplicatesText = "Find duplicate emails";

        /// <summary>
        /// Looks through every open file for emails kept more than once, then lists the copies (or says there are none).
        /// Clicked again while looking, it stops.
        /// </summary>
        public async Task FindDuplicates()
        {
            if (_duplicateCancel != null)
            {
                _duplicateCancel.Cancel();
                return;
            }
            var files = _files.Where(f => !f.Closed).ToList();
            if (files.Count == 0) return;
            var cancel = new CancellationTokenSource();
            _duplicateCancel = cancel;
            _findDuplicates.Content = "Stop looking for duplicates";
            var many = _files.Count > 1;
            var total = 0;
            foreach (var f in files.Where(f => f.IsDataFile))
            {
                try { total += Folders(f.Store).Sum(x => Math.Max(0, x.ItemCount)); }
                catch (PstException) { }
            }
            total += files.Count(f => !f.IsDataFile);
            _status.Text = Lang.T("Looking for duplicate emails…");
            List<DuplicateGroup<MailRow>> groups = null;
            string problem = null;
            try
            {
                groups = await Task.Run(() =>
                {
                    var keyed = new List<(MailRow, string)>();
                    var done = 0;
                    var last = DateTime.UtcNow;
                    void Tell()
                    {
                        if ((DateTime.UtcNow - last).TotalMilliseconds < 250) return;
                        last = DateTime.UtcNow;
                        var d = done;
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            if (_duplicateCancel == cancel) _status.Text = Lang.T("Looking for duplicate emails… {0} of {1}", d.ToString("N0"), Math.Max(d, total).ToString("N0"));
                        }));
                    }
                    foreach (var file in files)
                    {
                        if (file.IsDataFile)
                        {
                            var store = file.Store;
                            foreach (var folder in Folders(store))
                            {
                                List<ItemSummary> items;
                                try { items = store.Items(folder); }
                                catch (PstException) { continue; }
                                string where = null;
                                foreach (var s in items)
                                {
                                    cancel.Token.ThrowIfCancellationRequested();
                                    done++;
                                    Tell();
                                    if (!Duplicates.CanBeDuplicate(s.MessageClass)) continue;
                                    string key;
                                    try { key = store.DuplicateKey(s.Nid); }
                                    catch (Exception ex) when (Core.Export.Exporter.IsReadProblem(ex)) { continue; }
                                    if (key == null) continue;
                                    var row = MailRow.Of(s);
                                    row.File = file;
                                    row.FolderName = where ?? (where = Where(file, folder.Nid, many));
                                    keyed.Add((row, key));
                                }
                            }
                        }
                        else
                        {
                            cancel.Token.ThrowIfCancellationRequested();
                            done++;
                            var item = file.Source.Single;
                            string key;
                            try { key = Duplicates.KeyOf(item); }
                            catch (Exception ex) when (Core.Export.Exporter.IsReadProblem(ex)) { key = null; }
                            if (key == null) continue;
                            var row = MailRow.Of(item);
                            row.File = file;
                            row.FolderName = many ? Lang.T("Single emails › {0}", file.Name) : file.Name;
                            keyed.Add((row, key));
                        }
                    }
                    return Duplicates.Group(keyed);
                }, cancel.Token);
            }
            catch (OperationCanceledException)
            {
                problem = Lang.T("Stopped looking for duplicate emails.");
            }
            catch (Exception ex) when (ex is IOException || ex is ObjectDisposedException || ex is PstException || ex is InvalidDataException)
            {
                problem = Lang.T("The duplicate emails couldn't be looked for: {0}", ex.Message);
            }
            finally
            {
                if (_duplicateCancel == cancel) _duplicateCancel = null;
                _findDuplicates.Content = FindDuplicatesText;
            }
            // A file was opened or closed while looking: what was found no longer fits.
            if (cancel.IsCancellationRequested && groups == null && problem == null) return;
            if (groups == null)
            {
                _status.Text = problem;
                return;
            }
            if (!files.SequenceEqual(_files.Where(f => !f.Closed))) return;
            foreach (var g in groups)
            {
                var original = g.Original.FolderName;
                foreach (var copy in g.Copies) copy.FolderName = Lang.T("{0} · a copy of the one in {1}", copy.FolderName, original);
            }
            _duplicates = groups;
            UpdateDuplicatesRow();
            if (groups.Count == 0)
            {
                _status.Text = files.Count > 1 ? Lang.T("No duplicate emails in the {0} open files.", files.Count) : Lang.T("No duplicate emails in this file.");
                return;
            }
            var row = _folderRows.FirstOrDefault(r => r.IsDuplicates);
            if (row == null) return;
            if (_folders.SelectedItem == row) ShowRow(row);
            else _folders.SelectedItem = row;
            _folders.ScrollIntoView(row);
        }

        /// <summary>The folders whose emails count: every real folder (not search folders, nor the deleted items found).</summary>
        private static IEnumerable<PstFolder> Folders(PstStore store) =>
            store.AllFolders(store.Top).Where(f => !f.IsSearchFolder && f.Nid != Recovery.FolderNid);

        /// <summary>Where an email is, in words: the folder's path, with the file's name first when several are open.</summary>
        private static string Where(OpenedFile file, uint folderNid, bool many)
        {
            var store = file.Store;
            string path;
            try { path = string.Join(" › ", store.PathOf(folderNid).Where(f => f.Nid != store.TopNid && f.Nid != PstStore.RootFolderNid).Select(f => f.Name)); }
            catch (Exception ex) when (ex is PstException || ex is ObjectDisposedException) { path = string.Empty; }
            if (!many) return path.Length > 0 ? path : file.Name;
            return path.Length > 0 ? file.Name + " › " + path : file.Name;
        }

        /// <summary>The "Duplicate emails" row at the end of the folder list (only while copies have been found).</summary>
        private void UpdateDuplicatesRow()
        {
            var copies = DuplicateCopies;
            var row = _folderRows.FirstOrDefault(r => r.IsDuplicates);
            if (copies == 0)
            {
                if (row != null) _folderRows.Remove(row);
                return;
            }
            if (row == null)
            {
                row = new FolderRow { Type = FolderRowKind.Duplicates, Folder = new PstFolder { Name = "Duplicate emails" }, Depth = 0 };
                _folderRows.Add(row);
            }
            row.Count = copies;
            row.Refresh();
        }

        /// <summary>Lists the copies (each group's first email is the one kept; its copies are listed).</summary>
        private void ShowDuplicates()
        {
            ++_loadGeneration;
            ClearSearchQuiet();
            var groups = _duplicates ?? new List<DuplicateGroup<MailRow>>();
            var rows = groups.SelectMany(g => g.Copies).Where(r => r.File != null && !r.File.Closed).ToList();
            _folderItems = rows;
            _searching = false;
            _duplicatesShown = true;
            SetConversationShown(false);
            SetKind(ListKind.Mail);
            _mailRows.Replace(Sorted(rows));
            _listTitle.Text = Lang.T("Duplicate emails");
            var size = Core.Mail.MailHtml.Size(rows.Sum(r => r.Size));
            _status.Text = rows.Count == 1
                ? Lang.T("1 copy of 1 email ({0}). The files aren't changed; copies can be left out when exporting.", size)
                : groups.Count == 1
                    ? Lang.T("{0} copies of 1 email ({1}). The files aren't changed; copies can be left out when exporting.", rows.Count.ToString("N0"), size)
                    : Lang.T("{0} copies of {1} emails ({2}). The files aren't changed; copies can be left out when exporting.", rows.Count.ToString("N0"), groups.Count.ToString("N0"), size);
            if (rows.Count > 0) _list.SelectedIndex = 0;
            else _view.Clear();
        }

        /// <summary>
        /// Forgets what was found when the open files change (a file opened or closed): it may no longer be true. A look
        /// that's running is stopped.
        /// </summary>
        private void ForgetDuplicates()
        {
            _duplicateCancel?.Cancel();
            if (_duplicates == null) return;
            _duplicates = null;
            UpdateDuplicatesRow();
        }
    }
}
