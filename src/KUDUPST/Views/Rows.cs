// The rows of the folder list and the item list, and their look, made from XAML so long lists stay quick.
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using Kudupst.Core;
using Kudupst.Core.Mail;
using Kudupst.Core.Pst;
using Kudupst.Core.Search;

namespace Kudupst.Views
{
    /// <summary>A list that can be refilled in one go (one "reset" instead of a change per row), for big folders.</summary>
    public sealed class RowList<T> : ObservableCollection<T>
    {
        /// <summary>Puts these rows in place of the old ones, in one go.</summary>
        public void Replace(IEnumerable<T> items)
        {
            Items.Clear();
            foreach (var i in items) Items.Add(i);
            OnPropertyChanged(new PropertyChangedEventArgs("Count"));
            OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
            OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
        }
    }

    public abstract class RowBase : INotifyPropertyChanged
    {
        /// <summary>Tells the list a value changed.</summary>
        public event PropertyChangedEventHandler PropertyChanged;
        /// <summary>Tells the list every value may have changed.</summary>
        public void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));

        /// <summary>A picture from the theme.</summary>
        public static Geometry Res(string key) => Application.Current?.TryFindResource(key) as Geometry;
    }

    /// <summary>What a row of the folder list is: a folder, an open file (above its folders), or the single emails.</summary>
    public enum FolderRowKind { Folder, File, Singles, Duplicates }

    /// <summary>A row in the folder list.</summary>
    public sealed class FolderRow : RowBase
    {
        /// <summary>The folder.</summary>
        public PstFolder Folder { get; set; }
        /// <summary>How deep it is.</summary>
        public int Depth { get; set; }
        /// <summary>True when it's open.</summary>
        public bool Expanded { get; set; }
        /// <summary>True when it has folders inside.</summary>
        public bool CanExpand { get; set; }
        /// <summary>A folder, a file, or the single emails.</summary>
        public FolderRowKind Type { get; set; }

        /// <summary>The open file the row belongs to (none for "Single emails").</summary>
        public OpenedFile File { get; set; }

        /// <summary>For "Single emails": how many; for "Duplicate emails": how many copies.</summary>
        public int Count { get; set; }

        /// <summary>True for a file's row.</summary>
        public bool IsFile => Type == FolderRowKind.File;
        /// <summary>True for the single emails' row.</summary>
        public bool IsSingles => Type == FolderRowKind.Singles;
        /// <summary>True for the duplicate emails' row.</summary>
        public bool IsDuplicates => Type == FolderRowKind.Duplicates;

        // Rows are drawn from templates, so their own words are put into the language here (names of folders stay as they are).
        public string Name => IsFile ? File.Name : IsSingles ? Lang.T("Single emails") : IsDuplicates ? Lang.T("Duplicate emails") : Folder.Name.Length > 0 ? Folder.Name : Lang.T("(no name)");
        /// <summary>Files' rows in bold.</summary>
        public FontWeight NameWeight => IsFile || IsSingles || IsDuplicates ? FontWeights.SemiBold : FontWeights.Normal;
        /// <summary>Moves the row in by its depth.</summary>
        public Thickness Indent => new Thickness(4 + Depth * 16, 0, 0, 0);
        /// <summary>The little arrow for opening a folder.</summary>
        public string Expander => CanExpand ? (Expanded ? "▾" : "▸") : string.Empty;
        /// <summary>Its picture.</summary>
        public Geometry Icon => Res(IconKey);

        private string IconKey
        {
            get
            {
                if (IsFile) return "IconFile";
                if (IsSingles) return "IconMail";
                if (IsDuplicates) return "IconCopy";
                var c = Folder.ContainerClass.ToUpperInvariant();
                if (Folder.Nid == Recovery.FolderNid) return "IconTrash";
                if (c.StartsWith("IPF.APPOINTMENT")) return "IconCalendar";
                if (c.StartsWith("IPF.CONTACT")) return "IconUser";
                if (c.StartsWith("IPF.TASK")) return "IconTask";
                if (c.StartsWith("IPF.STICKYNOTE") || c.StartsWith("IPF.JOURNAL")) return "IconNote";
                return "IconFolder";
            }
        }

        /// <summary>How many items (or unread).</summary>
        public string CountText => IsSingles || IsDuplicates ? Count.ToString("N0", CultureInfo.CurrentCulture) : IsFile ? string.Empty : Folder.UnreadCount > 0 ? Folder.UnreadCount.ToString("N0", CultureInfo.CurrentCulture) : Folder.ItemCount > 0 ? Folder.ItemCount.ToString("N0", CultureInfo.CurrentCulture) : string.Empty;
        /// <summary>Bold when some are unread.</summary>
        public FontWeight CountWeight => Folder.UnreadCount > 0 ? FontWeights.SemiBold : FontWeights.Normal;
        /// <summary>Its path, or what it is.</summary>
        public string Tip => IsFile ? File.Path : IsSingles ? Lang.T(".msg and .eml files open on their own") : IsDuplicates ? Lang.T("Copies of emails kept more than once in the open files") : Folder.UnreadCount > 0 ? Lang.T("{0} items, {1} not read", Folder.ItemCount.ToString("N0"), Folder.UnreadCount.ToString("N0")) : Format.Count(Folder.ItemCount, "item");
    }

    /// <summary>An item in the mail list.</summary>
    public sealed class MailRow : RowBase
    {
        /// <summary>The item's node.</summary>
        public uint Nid { get; set; }
        /// <summary>Its folder's node.</summary>
        public uint FolderNid { get; set; }
        /// <summary>Its folder's name.</summary>
        public string FolderName { get; set; } = string.Empty;
        /// <summary>Outlook's kind of item.</summary>
        public string MessageClass { get; set; } = string.Empty;
        /// <summary>Its subject.</summary>
        public string Subject { get; set; } = string.Empty;
        /// <summary>Who sent it.</summary>
        public string From { get; set; } = string.Empty;
        /// <summary>Its date.</summary>
        public DateTime? Date { get; set; }
        /// <summary>Its size.</summary>
        public long Size { get; set; }
        /// <summary>True when read.</summary>
        public bool Read { get; set; } = true;
        /// <summary>True when it has attachments.</summary>
        public bool HasAttachments { get; set; }

        // Calendar items (UTC) and contacts.
        public DateTime? Start { get; set; }
        /// <summary>When a calendar item ends.</summary>
        public DateTime? End { get; set; }
        /// <summary>True for an all-day item.</summary>
        public bool AllDay { get; set; }
        /// <summary>True when it repeats.</summary>
        public bool Recurring { get; set; }
        /// <summary>Where it is.</summary>
        public string Location { get; set; } = string.Empty;
        /// <summary>The name a contact is filed as.</summary>
        public string FileAs { get; set; } = string.Empty;
        /// <summary>A contact's company.</summary>
        public string Company { get; set; } = string.Empty;
        /// <summary>A contact's email.</summary>
        public string Email { get; set; } = string.Empty;

        // Deleted items found in the file: where they were, and whether only part of them is left.
        public bool Deleted { get; set; }
        /// <summary>True for a deleted item found only in part.</summary>
        public bool Partial { get; set; }
        /// <summary>Where a deleted item was found.</summary>
        public string FoundIn { get; set; } = string.Empty;

        /// <summary>For a single .msg or .eml file.</summary>
        public MailItem Item { get; set; }

        /// <summary>The open file the item is in.</summary>
        public OpenedFile File { get; set; }

        /// <summary>A row from an item's summary.</summary>
        public static MailRow Of(ItemSummary s) => new MailRow
        {
            Nid = s.Nid, FolderNid = s.FolderNid, MessageClass = s.MessageClass, Subject = s.Subject, From = s.From,
            Date = s.Date, Size = s.Size, Read = s.Read, HasAttachments = s.HasAttachments,
            Start = s.Start, End = s.End, AllDay = s.AllDay, Recurring = s.Recurring, Location = s.Location,
            FileAs = s.FileAs, Company = s.Company, Email = s.Email, Deleted = s.Deleted, Partial = s.Partial, FoundIn = s.FoundIn
        };

        /// <summary>A row from a search result.</summary>
        public static MailRow Of(IndexedItem i) => new MailRow
        {
            Nid = i.Nid, FolderNid = i.FolderNid, MessageClass = i.MessageClass, Subject = i.Subject, From = i.From,
            Date = i.Date, Size = i.Size, Read = i.Read, HasAttachments = i.HasAttachments, Deleted = i.FolderNid == Recovery.FolderNid
        };

        /// <summary>A row from a single email.</summary>
        public static MailRow Of(MailItem m) => new MailRow
        {
            Item = m, MessageClass = m.MessageClass, Subject = m.Contact?.Name ?? m.Group?.Name ?? m.Subject, From = m.From.Short, Date = m.Date, Size = m.Size, Read = true,
            HasAttachments = m.VisibleAttachments.GetEnumerator().MoveNext(),
            Start = m.Appointment?.Start, End = m.Appointment?.End, AllDay = m.Appointment?.AllDay == true, Recurring = m.Appointment?.Recurring == true,
            Location = m.Appointment?.Location ?? string.Empty, FileAs = m.Contact?.FileAs ?? string.Empty, Company = m.Contact?.Company ?? string.Empty,
            Email = m.Contact?.Emails.FirstOrDefault()?.Address ?? string.Empty, Deleted = m.Deleted, Partial = m.Partial, FoundIn = m.FoundIn
        };

        /// <summary>True for a calendar item.</summary>
        public bool IsCalendar => Start.HasValue && (Kind == ItemKind.Appointment || Kind == ItemKind.Meeting);
        /// <summary>True for a contact or group.</summary>
        public bool IsContact => Kind == ItemKind.Contact || Kind == ItemKind.DistributionList;

        /// <summary>When a calendar item starts, else when the item was sent or received: what the list sorts by.</summary>
        public DateTime? When => IsCalendar ? Start : Date;

        /// <summary>The name a contact is sorted by.</summary>
        public string SortName => FileAs.Length > 0 ? FileAs : Subject;

        /// <summary>The day a calendar item is on, in this computer's time.</summary>
        private DateTime? Day => !IsCalendar ? (DateTime?)null : AllDay ? AppointmentInfo.DayOfAllDay(Start.Value) : Start.Value.ToLocalTime().Date;

        /// <summary>The month heading a calendar item is listed under.</summary>
        public string MonthText => Day?.ToString("MMMM yyyy", CultureInfo.CurrentCulture) ?? string.Empty;

        // What the two lines and the right-hand side of a row show.
        public string Line1 => IsCalendar || IsContact ? SubjectText : FromText;

        public string Line2
        {
            get
            {
                if (IsCalendar)
                {
                    string time;
                    if (AllDay)
                    {
                        var days = End.HasValue ? (int)Math.Round((End.Value - Start.Value).TotalDays) : 1;
                        time = days > 1 ? Lang.T("All day, {0} days", days) : Lang.T("All day");
                    }
                    else
                    {
                        var start = Start.Value.ToLocalTime();
                        var end = (End ?? Start.Value).ToLocalTime();
                        time = start.ToString("HH:mm", CultureInfo.CurrentCulture) + " – " +
                               end.ToString(end.Date == start.Date ? "HH:mm" : "d MMM HH:mm", CultureInfo.CurrentCulture);
                    }
                    return Location.Length > 0 ? time + "  ·  " + Location : time;
                }
                if (Kind == ItemKind.DistributionList) return Lang.T("Contact group");
                if (IsContact) return string.Join("  ·  ", new[] { Company, Email }.Where(x => x.Length > 0));
                return SubjectText;
            }
        }

        public string RightText
        {
            get
            {
                if (IsCalendar) return Day.Value.ToString("ddd d MMM", CultureInfo.CurrentCulture);
                if (IsContact) return string.Empty;
                return DateText;
            }
        }

        /// <summary>A mark for deleted items found in the file, and for repeating calendar items.</summary>
        public string MarkText => Lang.T(Partial ? "Partial" : Deleted ? "Deleted" : IsCalendar && Recurring ? "Repeats" : string.Empty);
        /// <summary>Shows the mark when it has one.</summary>
        public Visibility MarkVisible => MarkText.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

        /// <summary>What kind of item it is.</summary>
        public ItemKind Kind => ItemKinds.Of(MessageClass);
        /// <summary>Who sent it, or "(no sender)".</summary>
        public string FromText => From.Length > 0 ? From : Lang.T("(no sender)");
        /// <summary>The subject, or what to show instead.</summary>
        public string SubjectText => Subject.Length > 0 ? Subject : IsContact && Email.Length > 0 ? Email : IsContact ? Lang.T("(no name)") : Lang.T("(no subject)");
        /// <summary>Unread items in bold.</summary>
        public FontWeight Weight => Read ? FontWeights.Normal : FontWeights.SemiBold;
        /// <summary>The bar for unread items.</summary>
        public Visibility UnreadBar => Read ? Visibility.Hidden : Visibility.Visible;
        /// <summary>Shows the paperclip.</summary>
        public Visibility AttachmentVisible => HasAttachments ? Visibility.Visible : Visibility.Collapsed;
        /// <summary>Its kind's picture.</summary>
        public Geometry Icon => Res(KindIcon);
        /// <summary>The paperclip's picture.</summary>
        public Geometry AttachIcon => Res("IconAttach");

        private string KindIcon
        {
            get
            {
            switch (Kind)
            {
                case ItemKind.Appointment:
                case ItemKind.Meeting: return "IconCalendar";
                case ItemKind.Contact:
                case ItemKind.DistributionList: return "IconUser";
                case ItemKind.Task: return "IconTask";
                case ItemKind.Note:
                case ItemKind.Journal: return "IconNote";
                default: return "IconMail";
            }
            }
        }

        public string DateText
        {
            get
            {
                if (!Date.HasValue) return string.Empty;
                var local = Date.Value.ToLocalTime();
                var now = DateTime.Now;
                if (local.Date == now.Date) return local.ToString("HH:mm", CultureInfo.CurrentCulture);
                if (local.Year == now.Year) return local.ToString("d MMM", CultureInfo.CurrentCulture);
                return local.ToString("d MMM yyyy", CultureInfo.CurrentCulture);
            }
        }

        public string Tip
        {
            get
            {
                var parts = new List<string> { SubjectText };
                if (IsCalendar) parts.Add(RightText + ", " + Line2 + (Recurring ? " " + Lang.T("(repeats)") : string.Empty));
                else if (IsContact) parts.Add(Line2);
                else parts.Add(Lang.T("From: {0}", FromText));
                if (Date.HasValue && !IsCalendar && !IsContact) parts.Add(MailHtml.FormatDate(Date.Value));
                if (Size > 0) parts.Add(MailHtml.Size(Size));
                if (FolderName.Length > 0) parts.Add(Lang.T("In: {0}", FolderName));
                if (Kind != ItemKind.Email) parts.Add(Lang.T(ItemKinds.Name(Kind)));
                if (Deleted) parts.Add(Lang.T(Partial ? "Deleted, and only partly found" : "Deleted (found inside the file)"));
                return string.Join("\n", parts);
            }
        }

        /// <summary>The folder line (where a deleted item was found).</summary>
        public string FolderLine => Deleted && FoundIn.Length > 0 ? Lang.T("Was in {0}", FoundIn) : FolderName;
        /// <summary>Shows the folder line when there is one.</summary>
        public Visibility FolderVisible => FolderLine.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Row templates, written in XAML and loaded at startup, so long lists only build the rows on screen.</summary>
    public static class Templates
    {
        /// <summary>The XAML namespaces the templates need.</summary>
        private const string Ns = "xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"";

        /// <summary>The XAML of a picture.</summary>
        private static string Icon(string binding, string brush, double size = 15) =>
            $"<Viewbox Width=\"{size}\" Height=\"{size}\" VerticalAlignment=\"Center\"><Canvas Width=\"24\" Height=\"24\"><Path Data=\"{{Binding {binding}}}\" Stroke=\"{{DynamicResource {brush}}}\" StrokeThickness=\"1.8\" StrokeLineJoin=\"Round\" StrokeStartLineCap=\"Round\" StrokeEndLineCap=\"Round\"/></Canvas></Viewbox>";

        /// <summary>The look of a folder row.</summary>
        public static DataTemplate Folder => Parse(
            "<DataTemplate " + Ns + "><Grid Height=\"28\" ToolTip=\"{Binding Tip}\" Background=\"Transparent\">" +
            "<Grid.ColumnDefinitions><ColumnDefinition Width=\"*\"/><ColumnDefinition Width=\"Auto\"/></Grid.ColumnDefinitions>" +
            "<StackPanel Orientation=\"Horizontal\" Margin=\"{Binding Indent}\">" +
            "<TextBlock x:Name=\"Exp\" Text=\"{Binding Expander}\" Width=\"16\" FontSize=\"12\" Foreground=\"{DynamicResource SubtleText}\" VerticalAlignment=\"Center\" TextAlignment=\"Center\" Cursor=\"Hand\" Background=\"Transparent\"/>" +
            Icon("Icon", "SubtleText") +
            "<TextBlock Text=\"{Binding Name}\" FontWeight=\"{Binding NameWeight}\" Margin=\"8,0,0,0\" VerticalAlignment=\"Center\" TextTrimming=\"CharacterEllipsis\"/></StackPanel>" +
            "<TextBlock Grid.Column=\"1\" Text=\"{Binding CountText}\" FontWeight=\"{Binding CountWeight}\" FontSize=\"12\" Margin=\"6,0,10,0\" VerticalAlignment=\"Center\" Foreground=\"{DynamicResource SubtleText}\"/>" +
            "</Grid></DataTemplate>");

        /// <summary>The look of an item row.</summary>
        public static DataTemplate Mail => Parse(
            "<DataTemplate " + Ns + "><Grid Height=\"54\" ToolTip=\"{Binding Tip}\" Background=\"Transparent\">" +
            "<Grid.ColumnDefinitions><ColumnDefinition Width=\"4\"/><ColumnDefinition Width=\"30\"/><ColumnDefinition Width=\"*\"/><ColumnDefinition Width=\"Auto\"/></Grid.ColumnDefinitions>" +
            "<Border Background=\"{DynamicResource Accent}\" Visibility=\"{Binding UnreadBar}\" Margin=\"0,6,0,6\" CornerRadius=\"1\"/>" +
            "<Grid Grid.Column=\"1\" VerticalAlignment=\"Top\" Margin=\"0,10,0,0\" HorizontalAlignment=\"Center\">" + Icon("Icon", "SubtleText") + "</Grid>" +
            "<StackPanel Grid.Column=\"2\" VerticalAlignment=\"Center\" Margin=\"0,0,8,0\">" +
            "<TextBlock Text=\"{Binding Line1}\" FontWeight=\"{Binding Weight}\" TextTrimming=\"CharacterEllipsis\"/>" +
            "<TextBlock Text=\"{Binding Line2}\" FontSize=\"12.5\" Foreground=\"{DynamicResource SubtleText}\" TextTrimming=\"CharacterEllipsis\" Margin=\"0,1,0,0\"/>" +
            "<TextBlock Text=\"{Binding FolderLine}\" Visibility=\"{Binding FolderVisible}\" FontSize=\"11\" Foreground=\"{DynamicResource SubtleText}\" TextTrimming=\"CharacterEllipsis\" Opacity=\"0.8\"/>" +
            "</StackPanel>" +
            "<StackPanel Grid.Column=\"3\" VerticalAlignment=\"Center\" Margin=\"0,0,12,0\">" +
            "<TextBlock Text=\"{Binding RightText}\" FontSize=\"12\" HorizontalAlignment=\"Right\" FontWeight=\"{Binding Weight}\" Foreground=\"{DynamicResource SubtleText}\"/>" +
            "<TextBlock Text=\"{Binding MarkText}\" Visibility=\"{Binding MarkVisible}\" FontSize=\"11\" HorizontalAlignment=\"Right\" Margin=\"0,3,0,0\" Foreground=\"{DynamicResource Accent}\"/>" +
            "<Grid HorizontalAlignment=\"Right\" Margin=\"0,4,0,0\" Visibility=\"{Binding AttachmentVisible}\">" + Icon("AttachIcon", "SubtleText", 14) + "</Grid>" +
            "</StackPanel>" +
            "</Grid></DataTemplate>");

        /// <summary>The month headings of the calendar list.</summary>
        public static DataTemplate MonthHeading => Parse(
            "<DataTemplate " + Ns + "><TextBlock Text=\"{Binding Name}\" FontWeight=\"SemiBold\" FontSize=\"13\" Margin=\"10,14,0,6\" Foreground=\"{DynamicResource Accent}\"/></DataTemplate>");

        /// <summary>A template from its XAML.</summary>
        private static DataTemplate Parse(string xaml) => (DataTemplate)XamlReader.Parse(xaml);
    }
}
