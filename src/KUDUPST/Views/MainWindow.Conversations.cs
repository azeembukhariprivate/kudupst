// Whole conversations in the main window: "Show the whole conversation" (the list's right-click menu) lists an email
// with its replies and forwards from every open file, oldest first. The first time, the open files are looked through
// in the background (Core/Conversations.cs puts the emails together); what was found is kept until a file is opened or
// closed. "Back" returns to the folder or search shown before.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Kudupst.Controls;
using Kudupst.Core;
using Kudupst.Core.Mail;
using Kudupst.Core.Pst;

namespace Kudupst.Views
{
    public sealed partial class MainWindow
    {
        /// <summary>Which conversation each email is in, by its file and node (0 for a single email); null until looked for.</summary>
        private Dictionary<(OpenedFile, uint), List<MailRow>> _conversations;
        /// <summary>Set while the open files are being looked through.</summary>
        private CancellationTokenSource _conversationCancel;
        /// <summary>True while a conversation is listed.</summary>
        private bool _conversationShown;
        /// <summary>The "Back" link above the list, shown with a conversation.</summary>
        private Button _conversationBack;

        /// <summary>True while the list shows a whole conversation.</summary>
        public bool ShowingConversation => _conversationShown;
        /// <summary>True while the open files are being looked through for conversations.</summary>
        public bool FindingConversations => _conversationCancel != null;
        /// <summary>The title above the list (for the self-test).</summary>
        public string ListTitle => _listTitle.Text;
        /// <summary>The line under the list (for the self-test).</summary>
        public string StatusText => _status.Text;

        /// <summary>Notes whether a conversation is listed, and shows or hides "Back".</summary>
        private void SetConversationShown(bool shown)
        {
            _conversationShown = shown;
            if (_conversationBack != null) _conversationBack.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>The "Back" link (made once, put next to the list's title).</summary>
        private Button ConversationBack()
        {
            _conversationBack = Ui.Link("Back", (s, e) => LeaveConversation());
            _conversationBack.Visibility = Visibility.Collapsed;
            _conversationBack.VerticalAlignment = VerticalAlignment.Center;
            _conversationBack.Margin = new Thickness(10, 0, 10, 0);
            _conversationBack.ToolTip = "Go back to the list shown before";
            return _conversationBack;
        }

        /// <summary>True when a row can be in a conversation (an email or meeting request, not a deleted one found).</summary>
        private static bool CanShowConversation(MailRow row) => row != null && !row.Deleted && Conversations.CanBeInOne(row.MessageClass);

        /// <summary>The key a row is known by in the map of conversations.</summary>
        private (OpenedFile, uint) ConversationKey(MailRow row) => (row.File ?? _file, row.Item != null ? 0u : row.Nid);

        /// <summary>
        /// Lists the whole conversation an email is in, oldest first, with the email selected. The first time, the open
        /// files are looked through (asked again while that runs, it stops).
        /// </summary>
        public async Task ShowConversation(MailRow row)
        {
            if (!CanShowConversation(row)) return;
            if (_conversationCancel != null)
            {
                _conversationCancel.Cancel();
                return;
            }
            if (_conversations == null && !await FindConversations()) return;
            if (!_conversations.TryGetValue(ConversationKey(row), out var group))
            {
                _status.Text = Lang.T("This email isn't part of a longer conversation in the open files.");
                return;
            }
            ++_loadGeneration;
            _searchTimer.Stop();
            _searching = false;
            _duplicatesShown = false;
            SetConversationShown(true);
            var rows = group.Where(r => r.File != null && !r.File.Closed).ToList();
            _folderItems = rows;
            SetKind(ListKind.Mail);
            _mailRows.Replace(rows);
            var first = rows.FirstOrDefault(r => r.Date.HasValue) ?? rows[0];
            var topic = Conversations.Plain(first.Subject);
            _listTitle.Text = topic.Length > 0 ? Lang.T("Conversation: {0}", topic) : Lang.T("Conversation");
            var dated = rows.Where(r => r.Date.HasValue).Select(r => r.Date.Value.ToLocalTime()).ToList();
            string Day(DateTime d) => d.ToString("d MMM yyyy", CultureInfo.CurrentCulture);
            _status.Text = dated.Count == 0
                ? Lang.T("{0} emails in this conversation.", rows.Count.ToString("N0"))
                : Day(dated.Min()) == Day(dated.Max())
                    ? Lang.T("{0} emails in this conversation, on {1}.", rows.Count.ToString("N0"), Day(dated.Min()))
                    : Lang.T("{0} emails in this conversation, from {1} to {2}.", rows.Count.ToString("N0"), Day(dated.Min()), Day(dated.Max()));
            var key = ConversationKey(row);
            var chosen = rows.FirstOrDefault(r => ConversationKey(r).Equals(key)) ?? rows[0];
            _list.SelectedItem = chosen;
            _list.ScrollIntoView(chosen);
        }

        /// <summary>Goes back from a conversation to the search or folder shown before.</summary>
        public void LeaveConversation()
        {
            if (!_conversationShown) return;
            SetConversationShown(false);
            if (HasQuery) RunSearch();
            else if (_folders.SelectedItem is FolderRow row) ShowRow(row);
            else if (_files.Count > 0) GoTo(_files[0]);
        }

        /// <summary>Looks through every open file and puts the emails into conversations. False when stopped or it failed.</summary>
        private async Task<bool> FindConversations()
        {
            var files = _files.Where(f => !f.Closed).ToList();
            if (files.Count == 0) return false;
            var cancel = new CancellationTokenSource();
            _conversationCancel = cancel;
            var many = _files.Count > 1;
            var total = 0;
            foreach (var f in files.Where(f => f.IsDataFile))
            {
                try { total += Folders(f.Store).Sum(x => Math.Max(0, x.ItemCount)); }
                catch (PstException) { }
            }
            total += files.Count(f => !f.IsDataFile);
            _status.Text = Lang.T("Putting the emails into conversations…");
            Dictionary<(OpenedFile, uint), List<MailRow>> map = null;
            string problem = null;
            try
            {
                map = await Task.Run(() =>
                {
                    var emails = new List<(MailRow, MailItem)>();
                    var done = 0;
                    var last = DateTime.UtcNow;
                    void Tell()
                    {
                        if ((DateTime.UtcNow - last).TotalMilliseconds < 250) return;
                        last = DateTime.UtcNow;
                        var d = done;
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            if (_conversationCancel == cancel)
                                _status.Text = Lang.T("Putting the emails into conversations… {0} of {1}", d.ToString("N0"), Math.Max(d, total).ToString("N0"));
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
                                    if (!Conversations.CanBeInOne(s.MessageClass)) continue;
                                    MailItem clues;
                                    try { clues = store.ConversationClues(s.Nid); }
                                    catch (Exception ex) when (Core.Export.Exporter.IsReadProblem(ex)) { continue; }
                                    if (clues == null) continue;
                                    var row = MailRow.Of(s);
                                    row.File = file;
                                    row.FolderName = where ?? (where = Where(file, folder.Nid, many));
                                    emails.Add((row, clues));
                                }
                            }
                        }
                        else
                        {
                            cancel.Token.ThrowIfCancellationRequested();
                            done++;
                            var item = file.Source.Single;
                            if (!Conversations.CanBeInOne(item.MessageClass)) continue;
                            var row = MailRow.Of(item);
                            row.File = file;
                            row.FolderName = many ? Lang.T("Single emails › {0}", file.Name) : file.Name;
                            emails.Add((row, item));
                        }
                    }
                    var found = new Dictionary<(OpenedFile, uint), List<MailRow>>();
                    foreach (var group in Conversations.Group(emails))
                    {
                        // Oldest first; emails with no date at the end.
                        var ordered = group.Select((r, i) => (r, i)).OrderBy(x => x.r.Date.HasValue ? 0 : 1).ThenBy(x => x.r.Date ?? DateTime.MaxValue)
                            .ThenBy(x => x.i).Select(x => x.r).ToList();
                        foreach (var r in ordered) found[(r.File, r.Item != null ? 0u : r.Nid)] = ordered;
                    }
                    return found;
                }, cancel.Token);
            }
            catch (OperationCanceledException)
            {
                problem = Lang.T("Stopped putting the emails into conversations.");
            }
            catch (Exception ex) when (ex is IOException || ex is ObjectDisposedException || ex is PstException || ex is InvalidDataException)
            {
                problem = Lang.T("The conversations couldn't be put together: {0}", ex.Message);
            }
            finally
            {
                if (_conversationCancel == cancel) _conversationCancel = null;
            }
            if (map == null)
            {
                // Stopped because a file was opened or closed: nothing to say.
                if (problem != null && _files.Where(f => !f.Closed).SequenceEqual(files)) _status.Text = problem;
                return false;
            }
            if (!files.SequenceEqual(_files.Where(f => !f.Closed))) return false;
            _conversations = map;
            return true;
        }

        /// <summary>Forgets the conversations found when a file is opened or closed (a look that's running is stopped).</summary>
        private void ForgetConversations()
        {
            _conversationCancel?.Cancel();
            _conversations = null;
        }
    }
}
