// The tests for duplicate emails: what counts as the same email, grouping copies (the first one found is the one kept),
// and leaving copies out of an export, inside one PST file and across two.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Kudupst.Core;
using Kudupst.Core.Export;
using Kudupst.Core.Mail;
using Kudupst.Core.Pst;

namespace Kudupst.Tests
{
    public static partial class Program
    {
        /// <summary>A made-up email.</summary>
        private static MailItem Mail(string subject, string body, string messageId = "", DateTime? sent = null, string from = "ann@example.com", string kind = "IPM.Note")
        {
            var m = new MailItem
            {
                MessageClass = kind, Subject = subject, From = new MailAddress("Ann", from), MessageId = messageId,
                Sent = sent ?? new DateTime(2024, 3, 4, 10, 20, 30, DateTimeKind.Utc), LoadBody = () => new MailBody { Text = body }
            };
            m.Recipients.Add(new Recipient { Address = new MailAddress("Bob", "bob@example.com") });
            return m;
        }

        /// <summary>Which emails count as the same one.</summary>
        private static void TestDuplicateKeys()
        {
            var a = Mail("Plans", "See you at 10.", "<abc@mail.example.com>");
            var b = Mail("Plans (other subject)", "Other text", "abc@mail.example.com ");
            Equal(Duplicates.KeyOf(a), Duplicates.KeyOf(b), "the same message ID is the same email, with or without < > and spaces");
            Check(Duplicates.KeyOf(a) != Duplicates.KeyOf(Mail("Plans", "See you at 10.", "<xyz@mail.example.com>")), "another message ID is another email");

            // Without a message ID: sender, sent time, subject, text and attachments together.
            var c = Mail("Lunch", "Where shall we go?\r\nSomewhere quiet.");
            var d = Mail("Lunch", "Where shall  we go?\nSomewhere quiet.  ");
            Equal(Duplicates.KeyOf(c), Duplicates.KeyOf(d), "the same text written with other spaces and line breaks is the same");
            Check(Duplicates.KeyOf(c) != Duplicates.KeyOf(Mail("Lunch", "Where shall we go?")), "other text is another email");
            Check(Duplicates.KeyOf(c) != Duplicates.KeyOf(Mail("Lunch", "Where shall we go?\r\nSomewhere quiet.", sent: new DateTime(2024, 3, 4, 10, 20, 31, DateTimeKind.Utc))), "sent a second later is another email");
            Check(Duplicates.KeyOf(c) != Duplicates.KeyOf(Mail("Lunch", "Where shall we go?\r\nSomewhere quiet.", from: "carl@example.com")), "another sender is another email");
            var withFile = Mail("Lunch", "Where shall we go?\r\nSomewhere quiet.");
            withFile.LoadAttachments = () => new List<Attachment> { new Attachment { FileName = "menu.pdf", Size = 1234 } };
            Check(Duplicates.KeyOf(c) != Duplicates.KeyOf(withFile), "an attachment makes it another email");
            Check(Duplicates.KeyOf(Mail("Lunch", "Same", sent: new DateTime(2024, 3, 4, 10, 20, 30, 400, DateTimeKind.Utc))) == Duplicates.KeyOf(Mail("Lunch", "Same", sent: new DateTime(2024, 3, 4, 10, 20, 30, 900, DateTimeKind.Utc))),
                "times are compared to the second");

            // Only emails and meeting requests count.
            Check(Duplicates.KeyOf(Mail("Meet", "x", "<m@x>", kind: "IPM.Schedule.Meeting.Request")) != null, "a meeting request can be a duplicate");
            Equal(null, Duplicates.KeyOf(Mail("Ann", "x", "<c@x>", kind: "IPM.Contact")), "a contact is never a duplicate email");
            Equal(null, Duplicates.KeyOf(Mail("Dentist", "x", "<d@x>", kind: "IPM.Appointment")), "a calendar item is never a duplicate email");
            Equal(null, Duplicates.KeyOf(Mail("Milk", "x", kind: "IPM.Task")), "a task is never a duplicate email");
        }

        /// <summary>Copies are grouped in the order found, and left out of a list one of each kept.</summary>
        private static void TestDuplicatesGroupAndLeaveOut()
        {
            var keyed = new List<(string, string)> { ("a1", "A"), ("b1", "B"), ("a2", "A"), ("x", null), ("c1", "C"), ("a3", "A"), ("b2", "B"), ("y", null) };
            var groups = Duplicates.Group(keyed);
            Equal(2, groups.Count, "groups of emails kept more than once (C and the ones without a key aren't)");
            Equal("a1", groups[0].Original, "the first one found is the one kept");
            Equal("a2,a3", string.Join(",", groups[0].Copies), "its copies, in the order found");
            Equal("b1", groups[1].Original, "groups in the order their first one was found");

            var (kept, gone) = Duplicates.LeaveOut(keyed, k => k.Item2, default);
            Equal(3, gone, "copies left out");
            Equal("a1,b1,x,c1,y", string.Join(",", kept.Select(k => k.Item1)), "one of each kept, in order, with the items that are never duplicates");

            var failing = new List<string> { "ok", "bad", "ok" };
            var (kept2, gone2) = Duplicates.LeaveOut(failing, s => s == "bad" ? throw new IOException("can't read") : "same", default);
            Equal(1, gone2, "an item that can't be read isn't left out");
            Equal("ok,bad", string.Join(",", kept2), "it's kept (and the export says what went wrong with it)");
        }

        /// <summary>Copies in a PST file, and across two, are found and left out of an export.</summary>
        private static void TestDuplicateEmailsInPst()
        {
            var withId = Mail("Quarterly report", "The numbers are in.", "<report-2024@mail.example.com>");
            var withoutId = Mail("Photos", "Here are the photos from Saturday.");
            var other = Mail("Something else", "Not a copy.", "<other@mail.example.com>");
            var notCopy = Mail("Photos", "Here are more photos.");
            ExportItem Item(MailItem m, string folder) => new ExportItem { Load = () => m, FolderPath = folder, Subject = m.Subject, Date = m.Date };
            var first = new List<ExportItem>
            {
                Item(withId, "Inbox"), Item(withoutId, "Inbox"), Item(other, "Inbox"), Item(notCopy, "Inbox"),
                Item(withId, "Archive"), Item(withoutId, "Archive/2024"), Item(withId, "Sent Items")
            };
            var path = SaveAsPst(first, "duplicates.pst");
            var second = SaveAsPst(new List<ExportItem> { Item(withId, "Inbox"), Item(Mail("Only here", "x", "<only@x>"), "Inbox") }, "duplicates-2.pst");
            using (var store = PstStore.Open(path))
            using (var store2 = PstStore.Open(second))
            {
                var all = AllItems(store);
                Equal(7, all.Count, "every email is in the file");
                var keyed = all.Select(e => (e, store.DuplicateKey(e.Nid))).ToList();
                Check(keyed.All(k => k.Item2 != null), "every email has a key");
                var groups = Duplicates.Group(keyed);
                Equal(2, groups.Count, "two emails are kept more than once");
                var report = groups.Single(g => g.Original.Subject == "Quarterly report");
                Equal(2, report.Copies.Count, "the report is there three times: one kept, two copies");
                Equal("Inbox", report.Original.FolderPath, "the first one found is kept");
                Equal("Archive/2024", groups.Single(g => g.Original.Subject == "Photos").Copies.Single().FolderPath, "an email without a message ID, copied into another folder");
                Equal(Duplicates.KeyOf(store.ReadItem(report.Original.Nid)), report.Key, "the quick key from the file is the same as the key of the whole email");

                // Across two files: the same email in both.
                var keys2 = AllItems(store2).Select(e => store2.DuplicateKey(e.Nid)).ToList();
                Check(keys2.Contains(report.Key), "the same email in another file has the same key");
                var both = all.Concat(AllItems(store2)).ToList();
                var (kept, gone) = Exporter.LeaveOutDuplicates(both, default);
                Equal(4, gone, "copies left out of an export of both files");
                Equal(5, kept.Count, "one of each is saved");
                Equal(1, kept.Count(e => e.Subject == "Quarterly report"), "the report once");
                Equal(2, kept.Count(e => e.Subject == "Photos"), "both different Photos emails");

                // Saved as a new PST without the copies, the new file has no duplicates left.
                var clean = SaveAsPst(kept, "without-duplicates.pst");
                using (var copy = PstStore.Open(clean))
                {
                    var again = AllItems(copy);
                    Equal(5, again.Count, "the new file has one of each");
                    Equal(0, Duplicates.Group(again.Select(e => (e, copy.DuplicateKey(e.Nid)))).Count, "and no duplicates");
                }
            }
        }
    }
}
