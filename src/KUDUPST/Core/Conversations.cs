// Whole conversations: an email and its replies and forwards, from every open file. Emails are in the same
// conversation when one answers another (In-Reply-To and References name the message IDs before it), when Outlook gave
// them the same conversation mark, or when a reply or forward ("RE:", "FW:"...) has the same subject as another email
// and someone in common. Two emails with only the same subject (a weekly newsletter) are never put together.
// lang.py: only Lang.T texts
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Kudupst.Core.Mail;

namespace Kudupst.Core
{
    public static class Conversations
    {
        /// <summary>True for the kinds of item that can be in a conversation (emails and meeting requests).</summary>
        public static bool CanBeInOne(string messageClass) => Duplicates.CanBeDuplicate(messageClass);

        /// <summary>The words put before a subject by replies and forwards, in the languages mail programs use.</summary>
        private static readonly Regex Prefix = new Regex(
            @"^\s*(?:(?:re|fw|fwd|aw|wg|sv|vs|vb|tr|rv|res|enc|antw|doorst|ynt|ilt|odp|pd|r|i|回复|转发|答复|رد|إعادة توجيه|הועבר|השב)\s*(?:\[\d+\]|\(\d+\))?\s*[:：]\s*)+",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>A subject without "RE:", "FW:" and the like in front, its spaces made alike, in lower case.</summary>
        public static string Topic(string subject)
        {
            var s = Prefix.Replace(subject ?? string.Empty, string.Empty);
            return Duplicates.Squeeze(s).ToLowerInvariant();
        }

        /// <summary>A subject without "RE:", "FW:" and the like in front, as it was written otherwise.</summary>
        public static string Plain(string subject) => Prefix.Replace(subject ?? string.Empty, string.Empty).Trim();

        /// <summary>True when the subject starts with "RE:", "FW:" or the like.</summary>
        public static bool IsReplyOrForward(string subject) => Prefix.IsMatch(subject ?? string.Empty);

        /// <summary>The message IDs in a header such as References ("&lt;a@b&gt; &lt;c@d&gt;"), without the brackets.</summary>
        public static IEnumerable<string> Ids(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) yield break;
            var any = false;
            foreach (Match m in Regex.Matches(text, @"<([^<>\s]+)>"))
            {
                any = true;
                yield return m.Groups[1].Value;
            }
            if (!any)
                foreach (var part in text.Split(new[] { ' ', '\t', '\r', '\n', ',' }, StringSplitOptions.RemoveEmptyEntries))
                    if (part.Contains("@")) yield return part.Trim('<', '>');
        }

        /// <summary>The part of Outlook's conversation mark every email of the conversation shares, or null.</summary>
        public static string Thread(byte[] index)
        {
            // 1 byte that's always 1, 5 bytes of time, then the conversation's 16-byte number.
            if (index == null || index.Length < 22) return null;
            var guid = new byte[16];
            Array.Copy(index, 6, guid, 0, 16);
            return guid.All(b => b == 0) ? null : BitConverter.ToString(guid);
        }

        /// <summary>The people on an email, in lower case: the sender's address and name, and the names in To and Cc.</summary>
        public static HashSet<string> People(MailItem item)
        {
            var people = new HashSet<string>(StringComparer.Ordinal);
            void Add(string s)
            {
                s = (s ?? string.Empty).Trim().Trim('\'', '"').Trim().ToLowerInvariant();
                if (s.Length > 1) people.Add(s);
            }
            foreach (var a in new[] { item.From, item.Sender }.Where(a => a != null))
            {
                Add(a.Address);
                Add(a.Name);
            }
            foreach (var r in item.Recipients)
            {
                Add(r.Address?.Address);
                Add(r.Address?.Name);
            }
            foreach (var list in new[] { item.DisplayTo, item.DisplayCc })
                foreach (var name in (list ?? string.Empty).Split(';'))
                    Add(name);
            return people;
        }

        /// <summary>
        /// The conversations of two or more emails, each in the order its emails were given. Emails on their own are left
        /// out; an email is in one conversation at most.
        /// </summary>
        public static List<List<T>> Group<T>(IList<(T Item, MailItem Clues)> emails)
        {
            var n = emails.Count;
            var parent = new int[n];
            for (var i = 0; i < n; i++) parent[i] = i;
            int Find(int i)
            {
                while (parent[i] != i)
                {
                    parent[i] = parent[parent[i]];
                    i = parent[i];
                }
                return i;
            }
            void Join(int a, int b)
            {
                a = Find(a);
                b = Find(b);
                if (a != b) parent[Math.Max(a, b)] = Math.Min(a, b);
            }

            // The same message ID (copies) and the same Outlook conversation mark.
            var byId = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var byThread = new Dictionary<string, int>(StringComparer.Ordinal);
            for (var i = 0; i < n; i++)
            {
                var c = emails[i].Clues;
                var id = (c.MessageId ?? string.Empty).Trim().Trim('<', '>').Trim();
                if (id.Length > 0)
                {
                    if (byId.TryGetValue(id, out var j)) Join(i, j);
                    else byId[id] = i;
                }
                var thread = Thread(c.ConversationIndex);
                if (thread != null)
                {
                    if (byThread.TryGetValue(thread, out var j)) Join(i, j);
                    else byThread[thread] = i;
                }
            }
            // Answers to emails that are here.
            for (var i = 0; i < n; i++)
            {
                var c = emails[i].Clues;
                foreach (var id in Ids(c.InReplyTo).Concat(Ids(c.References)))
                    if (byId.TryGetValue(id, out var j)) Join(i, j);
            }
            // A reply or forward with the same subject as another email, and someone in common: it answers the latest such
            // email sent before it (so replies to two issues of a newsletter stay apart). With no such email here, the
            // replies with the same subject and someone in common are put together.
            var keys = new List<string>[n];
            var originals = new Dictionary<string, List<int>>(StringComparer.Ordinal);
            var firstReply = new Dictionary<string, int>(StringComparer.Ordinal);
            var reply = new bool[n];
            for (var i = 0; i < n; i++)
            {
                var c = emails[i].Clues;
                var topic = Topic(c.Subject);
                keys[i] = new List<string>();
                if (topic.Length == 0) continue;
                reply[i] = IsReplyOrForward(c.Subject);
                foreach (var p in People(c))
                {
                    var key = topic + "\n" + p;
                    keys[i].Add(key);
                    if (reply[i]) continue;
                    if (!originals.TryGetValue(key, out var list)) originals[key] = list = new List<int>();
                    list.Add(i);
                }
            }
            long When(int i) => emails[i].Clues.Date?.Ticks ?? long.MaxValue;
            foreach (var list in originals.Values) list.Sort((a, b) => When(a) != When(b) ? When(a).CompareTo(When(b)) : a.CompareTo(b));
            for (var i = 0; i < n; i++)
            {
                if (!reply[i]) continue;
                var answered = false;
                foreach (var key in keys[i])
                {
                    if (!originals.TryGetValue(key, out var list)) continue;
                    // The latest one sent at or before the reply (the first one when all are later).
                    int lo = 0, hi = list.Count - 1, best = 0;
                    var at = When(i);
                    while (lo <= hi)
                    {
                        var mid = (lo + hi) / 2;
                        if (When(list[mid]) <= at)
                        {
                            best = mid;
                            lo = mid + 1;
                        }
                        else hi = mid - 1;
                    }
                    Join(i, list[best]);
                    answered = true;
                }
                if (answered) continue;
                foreach (var key in keys[i])
                {
                    if (firstReply.TryGetValue(key, out var j)) Join(i, j);
                    else firstReply[key] = i;
                }
            }

            var groups = new Dictionary<int, List<T>>();
            var order = new List<List<T>>();
            for (var i = 0; i < n; i++)
            {
                var root = Find(i);
                if (!groups.TryGetValue(root, out var g))
                {
                    g = new List<T>();
                    groups[root] = g;
                    order.Add(g);
                }
                g.Add(emails[i].Item);
            }
            return order.Where(g => g.Count > 1).ToList();
        }
    }
}
