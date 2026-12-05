// The tests for whole conversations: subjects without "RE:" and the like, message IDs, Outlook's conversation mark, and
// putting emails together (answers, the same mark, a reply with the same subject and someone in common), in one PST file,
// across two, and in .eml files.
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
        /// <summary>Outlook's conversation mark: 1, five bytes of time, the conversation's 16 bytes, then 5 bytes per reply.</summary>
        private static byte[] Mark(byte conversation, int replies = 0, byte time = 7)
        {
            var b = new byte[22 + 5 * replies];
            b[0] = 1;
            b[1] = time;
            for (var i = 6; i < 22; i++) b[i] = (byte)(conversation + i);
            for (var i = 22; i < b.Length; i++) b[i] = (byte)(time + i);
            return b;
        }

        /// <summary>Subjects, message IDs and the conversation mark.</summary>
        private static void TestConversationPieces()
        {
            Equal("lunch on friday", Conversations.Topic("RE: FW: Lunch  on Friday"), "replies and forwards taken off, spaces made alike");
            Equal("lunch on friday", Conversations.Topic("Re[2]: AW: lunch on friday "), "with numbers and in other languages");
            Equal("lunch on friday", Conversations.Topic("回复：Lunch on Friday"), "Chinese mail programs' reply");
            Equal("Lunch on Friday", Conversations.Plain("RE: Fwd: Lunch on Friday"), "the subject as written, for the title");
            Equal("re-opening the shop", Conversations.Topic("Re-opening the shop"), "a word that only starts with \"re\" stays");
            Equal("revised plan", Conversations.Topic("Revised plan"), "\"Revised\" isn't a reply");
            Check(Conversations.IsReplyOrForward("Fw: photos"), "a forward");
            Check(!Conversations.IsReplyOrForward("Photos: the beach"), "an ordinary subject");
            Equal("a@x.com,b@y.com", string.Join(",", Conversations.Ids("<a@x.com>\r\n\t<b@y.com>")), "IDs in References");
            Equal("a@x.com", string.Join(",", Conversations.Ids("a@x.com")), "an ID written without < >");
            Equal(0, Conversations.Ids("  ").Count(), "nothing in an empty header");
            Check(Conversations.Thread(Mark(1)) == Conversations.Thread(Mark(1, 3, 9)), "a reply's mark has the same conversation");
            Check(Conversations.Thread(Mark(1)) != Conversations.Thread(Mark(2)), "another conversation");
            Equal(null, Conversations.Thread(new byte[10]), "too short to be a mark");
            Equal(null, Conversations.Thread(new byte[22]), "a mark of only zeros says nothing");
            Check(Conversations.CanBeInOne("IPM.Note") && Conversations.CanBeInOne("IPM.Schedule.Meeting.Request"), "emails and meeting requests");
            Check(!Conversations.CanBeInOne("IPM.Contact") && !Conversations.CanBeInOne("IPM.Appointment"), "not contacts or calendar items");
        }

        /// <summary>Which emails are put together.</summary>
        private static void TestConversationsGroup()
        {
            MailItem M(string subject, string id = "", string replyTo = "", string refs = "", byte[] mark = null, string from = "ann@example.com", string to = "Bob")
            {
                var m = Mail(subject, "x", id, from: from);
                m.From = new MailAddress(from.Split('@')[0], from);
                m.InReplyTo = replyTo;
                m.References = refs;
                m.ConversationIndex = mark;
                m.DisplayTo = to;
                m.Recipients.Clear();
                return m;
            }
            var emails = new List<(string, MailItem)>
            {
                ("start", M("Trip", "<1@x>")),
                ("reply", M("RE: Trip", "<2@x>", replyTo: "<1@x>", from: "bob@example.com", to: "Ann")),
                ("reply2", M("RE: RE: Trip", "<3@x>", refs: "<1@x> <2@x>", to: "Carl")),
                ("news1", M("Weekly news", "<n1@x>", from: "news@shop.example")),
                ("news2", M("Weekly news", "<n2@x>", from: "news@shop.example")),
                ("outlook1", M("Budget", mark: Mark(5))),
                ("outlook2", M("Budget figures", mark: Mark(5, 1))),
                ("fw", M("FW: Weekly news", "<f@x>", from: "dan@example.com", to: "Eve")),
                ("subjectOnly", M("RE: Lunch", from: "eve@example.com", to: "Fay")),
                ("lunch", M("Lunch", from: "fay@example.com", to: "Eve")),
                ("strangerLunch", M("RE: Lunch", from: "gus@example.com", to: "Hal")),
                ("copy", M("Trip", "<1@x>")),
            };
            var groups = Conversations.Group(emails);
            string Of(string name) => string.Join(",", groups.SingleOrDefault(g => g.Contains(name)) ?? new List<string> { name });
            Equal("start,reply,reply2,copy", Of("start"), "answers by In-Reply-To and References, and a copy, in the order given");
            Equal("news1", Of("news1"), "two emails with only the same subject (a newsletter) aren't one conversation");
            Equal("fw", Of("fw"), "a forward of the newsletter to someone else isn't in it either: nobody in common");
            Equal("outlook1,outlook2", Of("outlook1"), "Outlook's conversation mark, even when the subject was changed");
            Equal("subjectOnly,lunch", Of("lunch"), "a reply with the same subject and someone in common, without IDs");
            Equal("strangerLunch", Of("strangerLunch"), "the same subject between other people is another conversation");
            Equal(3, groups.Count, "only conversations of two or more (the trip, the budget, lunch)");

            // Replies to two issues of a newsletter: each goes with the issue it answers (the latest one before it).
            DateTime Day(int d) => new DateTime(2024, 5, d, 9, 0, 0, DateTimeKind.Utc);
            MailItem On(MailItem m, int d) { m.Sent = Day(d); return m; }
            var news = new List<(string, MailItem)>
            {
                ("may1", On(M("Club news", from: "club@example.org", to: "Members"), 1)),
                ("replyMay1", On(M("Re: Club news", from: "ann@example.com", to: "club"), 2)),
                ("may8", On(M("Club news", from: "club@example.org", to: "Members"), 8)),
                ("replyMay8", On(M("Re: Club news", from: "ann@example.com", to: "club"), 9)),
                ("may15", On(M("Club news", from: "club@example.org", to: "Members"), 15)),
            };
            var newsGroups = Conversations.Group(news);
            Equal(2, newsGroups.Count, "two conversations, and the issue nobody answered is on its own");
            Equal("may1,replyMay1", string.Join(",", newsGroups[0]), "the first reply with the first issue");
            Equal("may8,replyMay8", string.Join(",", newsGroups[1]), "the second reply with the second issue");

            // A reply that names a message that isn't here, and a long list, stay quick and alone.
            var many = Enumerable.Range(0, 20000).Select(i => (i, M("RE: Same subject", "<m" + i + "@x>", replyTo: "<gone@x>", from: "p" + i + "@example.com", to: "Q" + i))).ToList();
            var started = DateTime.UtcNow;
            Equal(0, Conversations.Group(many).Count, "20,000 replies with nobody in common aren't put together");
            Check((DateTime.UtcNow - started).TotalSeconds < 5, "and it's quick");
            var chain = Enumerable.Range(0, 5000).Select(i => (i, M("RE: Long one", "<c" + i + "@x>", replyTo: i == 0 ? "" : "<c" + (i - 1) + "@x>", from: "p" + i + "@example.com"))).ToList();
            Equal(5000, Conversations.Group(chain).Single().Count, "a chain of 5,000 answers is one conversation");
        }

        /// <summary>The clues are kept when saving as PST and .eml, and read back from the file alone.</summary>
        private static void TestConversationsInPst()
        {
            var first = Mail("Garden party", "Who's coming?", "<party-1@mail.example.com>");
            first.ConversationIndex = Mark(9);
            var answer = Mail("RE: Garden party", "We are!", "<party-2@mail.example.com>", sent: new DateTime(2024, 3, 5, 9, 0, 0, DateTimeKind.Utc), from: "bob@example.com");
            answer.InReplyTo = "<party-1@mail.example.com>";
            answer.References = "<party-1@mail.example.com>";
            answer.ConversationIndex = Mark(9, 1);
            var other = Mail("Invoice", "Attached.", "<invoice@mail.example.com>");
            var contact = Mail("Ann", "x", kind: "IPM.Contact");
            ExportItem Item(MailItem m, string folder) => new ExportItem { Load = () => m, FolderPath = folder, Subject = m.Subject, Date = m.Date };
            var path = SaveAsPst(new List<ExportItem> { Item(first, "Sent Items"), Item(other, "Inbox"), Item(contact, "Contacts") }, "conversation-1.pst");
            var path2 = SaveAsPst(new List<ExportItem> { Item(answer, "Inbox") }, "conversation-2.pst");
            using (var store = PstStore.Open(path))
            using (var store2 = PstStore.Open(path2))
            {
                var items = AllItems(store).Concat(AllItems(store2)).ToList();
                var clues = items.Select(e => (e, e.Store.ConversationClues(e.Nid))).ToList();
                Equal(1, clues.Count(c => c.Item2 == null), "a contact has no clues");
                var withClues = clues.Where(c => c.Item2 != null).ToList();
                var read = withClues.Single(c => c.e.Subject == "RE: Garden party").Item2;
                Equal("<party-1@mail.example.com>", read.InReplyTo, "In-Reply-To kept in the PST file");
                Equal(Convert.ToBase64String(answer.ConversationIndex), Convert.ToBase64String(read.ConversationIndex ?? new byte[0]), "Outlook's mark kept in the PST file");
                var groups = Conversations.Group(withClues);
                Equal(1, groups.Count, "one conversation across the two files");
                Equal("Garden party,RE: Garden party", string.Join(",", groups[0].Select(e => e.Subject)), "the email and its answer");
            }

            // .eml keeps them too, so a saved email still finds its conversation.
            var eml = EmlReader.Read(EmlWriter.Write(answer));
            Equal(Convert.ToBase64String(answer.ConversationIndex), Convert.ToBase64String(eml.ConversationIndex ?? new byte[0]), "Outlook's mark kept in an .eml file (Thread-Index)");
            Equal("<party-1@mail.example.com>", eml.InReplyTo, "In-Reply-To kept in an .eml file");
            Equal(1, Conversations.Group(new List<(int, MailItem)> { (1, first), (2, eml) }).Count, "a single .eml email joins its conversation");
        }
    }
}
