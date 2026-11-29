// Duplicate emails: the same email kept more than once, in one file or across several open files. Emails are the same
// when they carry the same message ID (the one every mail server gives an email); emails without one are the same when
// their sender, sent time (to the second), subject, text and attachments all match. Only emails count: contacts,
// calendar items, tasks and notes never do.
// lang.py: only Lang.T texts (the rest are the keys' own words)
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Kudupst.Core.Mail;

namespace Kudupst.Core
{
    /// <summary>One email kept more than once: the first one found, and its copies.</summary>
    public sealed class DuplicateGroup<T>
    {
        /// <summary>What makes them the same.</summary>
        public string Key { get; set; } = string.Empty;
        /// <summary>The first one found (kept).</summary>
        public T Original { get; set; }
        /// <summary>The others, in the order they were found.</summary>
        public List<T> Copies { get; } = new List<T>();
    }

    public static class Duplicates
    {
        /// <summary>True for the kinds of item that can be duplicate emails (emails and meeting requests).</summary>
        public static bool CanBeDuplicate(string messageClass)
        {
            var kind = ItemKinds.Of(messageClass);
            return kind == ItemKind.Email || kind == ItemKind.Meeting;
        }

        /// <summary>An email's key from its message ID alone, or null when it has none.</summary>
        public static string IdKey(string messageId)
        {
            var id = (messageId ?? string.Empty).Trim().Trim('<', '>').Trim();
            return id.Length == 0 ? null : "id:" + id;
        }

        /// <summary>
        /// What makes an email the same as another: its message ID, else its sender, sent time, subject, text and
        /// attachments together. Null for items that are never duplicates (contacts, calendar items...).
        /// </summary>
        public static string KeyOf(MailItem item)
        {
            if (item == null || !CanBeDuplicate(item.MessageClass)) return null;
            var id = IdKey(item.MessageId);
            if (id != null) return id;
            var when = item.Sent ?? item.Received;
            var sb = new StringBuilder();
            sb.Append((item.From?.Address ?? string.Empty).Trim().ToLowerInvariant()).Append('\n');
            sb.Append((item.From?.Name ?? string.Empty).Trim()).Append('\n');
            sb.Append(when.HasValue ? when.Value.ToUniversalTime().ToString("yyyyMMddHHmmss") : "-").Append('\n');
            sb.Append((item.Subject ?? string.Empty).Trim()).Append('\n');
            sb.Append(Squeeze(item.Body.PlainText)).Append('\n');
            foreach (var a in item.VisibleAttachments.Select(a => a.FileName + ":" + a.Size).OrderBy(x => x, StringComparer.Ordinal))
                sb.Append(a).Append('\n');
            using (var sha = SHA256.Create())
                return "body:" + BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(sb.ToString()))).Replace("-", string.Empty);
        }

        /// <summary>Text with its spaces and line breaks made alike, so the same text written out twice matches.</summary>
        public static string Squeeze(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            var sb = new StringBuilder(text.Length);
            var space = false;
            foreach (var c in text)
            {
                if (char.IsWhiteSpace(c) || c == ' ') { space = sb.Length > 0; continue; }
                if (space) sb.Append(' ');
                space = false;
                sb.Append(c);
            }
            return sb.ToString();
        }

        /// <summary>
        /// The emails kept more than once, in the order found: each group's first one is the original, the others its
        /// copies. Items without a key (null) are never grouped.
        /// </summary>
        public static List<DuplicateGroup<T>> Group<T>(IEnumerable<(T Item, string Key)> keyed)
        {
            var groups = new Dictionary<string, DuplicateGroup<T>>(StringComparer.Ordinal);
            var order = new List<DuplicateGroup<T>>();
            foreach (var (item, key) in keyed)
            {
                if (key == null) continue;
                if (groups.TryGetValue(key, out var group))
                {
                    group.Copies.Add(item);
                    continue;
                }
                group = new DuplicateGroup<T> { Key = key, Original = item };
                groups[key] = group;
                order.Add(group);
            }
            return order.Where(g => g.Copies.Count > 0).ToList();
        }

        /// <summary>
        /// The items with every copy of an email left out (the first one of each is kept), and how many were left out.
        /// The key is worked out for one item at a time; progress is told after each.
        /// </summary>
        public static (List<T> Kept, int LeftOut) LeaveOut<T>(IList<T> items, Func<T, string> key, CancellationToken cancel, Action<int> progress = null)
        {
            var kept = new List<T>(items.Count);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var leftOut = 0;
            for (var i = 0; i < items.Count; i++)
            {
                cancel.ThrowIfCancellationRequested();
                progress?.Invoke(i);
                string k;
                try { k = key(items[i]); }
                catch (Exception ex) when (Export.Exporter.IsReadProblem(ex)) { k = null; } // an item that can't be read is kept, and the export says so
                if (k != null && !seen.Add(k))
                {
                    leftOut++;
                    continue;
                }
                kept.Add(items[i]);
            }
            return (kept, leftOut);
        }
    }
}
