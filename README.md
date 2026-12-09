<p align="center">
  <img src="docs/logo-512.png" alt="KUDUPST logo" width="128">
</p>

<h1 align="center">KUDUPST</h1>

<p align="center">Open Outlook data files (.pst and .ost) on Windows without Outlook: read your emails, contacts and calendar, get back deleted emails still inside the file, search them all in an instant, and save them as email files, PDF, contact cards, a calendar file or a list. Free and open source.</p>

<p align="center">
  <a href="https://github.com/azeembukhariprivate/kudupst/releases/latest/download/KUDUPST-setup.exe"><img src="https://img.shields.io/badge/Download-KUDUPST%20for%20Windows-4f46e5?style=for-the-badge" alt="Download KUDUPST for Windows"></a>
  <br>
  <sub>The installer for Windows 10 and 11, always the latest version · <a href="https://github.com/azeembukhariprivate/kudupst/releases/latest">portable zip and what's new</a></sub>
</p>

<p align="center">
  <img src="docs/screenshot-1.png" alt="KUDUPST showing the folders of an Outlook file, the list of emails and one email open" width="820">
  <br><br>
  <img src="docs/screenshot-2.png" alt="KUDUPST in its dark look, reading an email with attachments" width="820">
</p>

---

## Features

- **Opens Outlook files without Outlook**:
  - **PST files** from every Outlook version: the old format (Outlook 97–2002, up to 2 GB) and the current one (Outlook 2003 and later).
  - **OST files**, the offline copy of an Exchange or Microsoft 365 mailbox, including the newer kind Outlook 2013 and later makes.
  - **Single emails** saved as **.msg** (dragged out of Outlook) or **.eml** (from other mail programs).
- **Read emails as they were sent**: the folder tree with the number of emails in each, a list of emails (sender, subject, date, attachments), and the email itself with its pictures, formatting and attachments. Open any email in its own window, open or save its attachments, see its internet headers, or print it.
- **Contacts**: a list with each contact's name, company and email, and a card with everything Outlook keeps: name, photo, email addresses, phone numbers, company and job title, addresses, web pages, birthday, anniversary and notes. **Contact groups** show who's in them.
- **Calendar**: appointments and meetings listed by date under month headings, with the time, title and place, and a mark for repeating and all-day items. Open one to see when and where it is, how it repeats (in plain words, such as "Every Monday, 10 times"), the organiser and who accepted or declined, the reminder, the details and attachments. Times are shown in your computer's time zone.
- **Get deleted items back**: Outlook doesn't wipe what you delete straight away; it stays inside the file until the file is compacted. KUDUPST looks for it each time a file is opened and shows what it finds in a **Found deleted items** folder, with the folder each item was in when that's known. *Look deeper for deleted items* reads the whole file for older leftovers too; those may be only partly there (marked *Partial*: some text, recipients or attachments can be missing). Found items can be read, searched (marked *Deleted* in the results) and exported like any other, and what the deeper look found is remembered for next time. Emails, contacts and calendar items are all brought back.
- **Private by design**: pictures from the internet are blocked until you click *Show pictures*, so senders can't tell you've opened their email. Scripts in emails never run. Links open in your browser only after you say yes.
- **Several files at once, like Outlook**: open as many PST and OST files as you like; each one is listed in the folder list with its own folders, contacts, calendar and found deleted items, and single .msg and .eml emails are listed together under *Single emails*. Opening, *Recent* and dropping files add them to the ones already open (a file that's open already is just shown). *Close this file* closes one, *Close all* closes them all, and the files you had open come back the next time you start KUDUPST (files with a password ask for it again; a file that has been moved or deleted is left out, with a note).
- **Search everything at once**: the first time a file is opened, KUDUPST builds a search index in the background (you can read emails meanwhile). After that, searching a whole mailbox for words in the subject, sender, recipients, text or attachment names, or a contact's name, email, company or phone number, is instant, even for files of tens of gigabytes. Search everything or only the subject, sender or recipients, in all open files together (each result says which file it's from), the file shown or one folder, and filter by date or attachments.
- **Find duplicate emails**: the same email kept more than once (in one file, or across all the open files) is found with *Find duplicate emails* and its copies are listed under *Duplicate emails*, each saying where the one that's kept is. Emails count as the same when they have the same message ID (the one every mail server gives an email), or, when they have none, the same sender, time sent, subject, text and attachments. Exports leave the copies out when *Leave out duplicate emails* is ticked (it is, once copies have been found), so a new PST, a folder of .eml files or a list for Excel has each email once. Your files are never changed.
- **Whole conversations**: right-click an email and choose *Show the whole conversation* to see it with the emails before and after it, oldest first, from every open file (and the single emails open too), each saying where it is. Emails belong together when one answers another, when Outlook marked them as one conversation, or when a reply ("RE:", "FW:") has the same subject as an earlier email and someone in common, so two newsletters with the same subject stay apart. *Back* returns to the folder you were in.
- **Export** the selected emails, a folder (with or without its sub-folders), the search results, the whole file or everything in all open files:
  - **Email files (.eml)**, one per email with its attachments inside, keeping the folder structure. They open in Outlook, Thunderbird, Windows Mail and most other mail programs.
  - **A new Outlook file (.pst)** with the folders and everything in them: emails with their attachments, contacts and calendar items, each copied with all its details. Handy for making one tidy file out of part of a big one, out of an OST file Outlook won't open any more, out of several files at once, or out of deleted items that were found. The file you opened is never changed; the new file gets a name of its own. Open it in Outlook with *File › Open & Export › Open Outlook Data File*.
  - **PDF**, looking as the email does on screen, one file per email or all in one PDF with a bookmark for each.
  - **Attachments only**, all the attached files in a folder.
  - **A list (CSV)** for Excel: date, from, to, subject, size and attachment names.
  - **Contacts (.vcf)**: all the contacts in one vCard file, with their photos, for phones, Google Contacts, Apple Contacts, Thunderbird and Outlook. Contact groups are kept with their members.
  - **Contacts list (CSV)** with the columns Outlook and Google Contacts expect, ready to import.
  - **Calendar (.ics)**: all the appointments and meetings in one file for Google Calendar, Apple Calendar, Thunderbird or Outlook, keeping repeats (with skipped and moved times), reminders, attendees and time zones.
- **For scripts**: `kudupst --search mail.pst invoice --after 2026-01-01` finds emails without opening a window, `--export` saves them (as .eml files, attachments, a list, contacts, the calendar or a new PST) and `--folders` lists what's inside (see [Command line](#command-line-for-scripts)).
- **Password-protected PST files** ask for their password. If you've forgotten the password of your own file, KUDUPST can open it anyway (Outlook's password doesn't lock the emails themselves).
- **Never changes your files**: everything is only read. The search index is kept in your own AppData folder, never next to the file.
- **Open files your way**: drop them on the window, use Open or the recent files list, or (optional, chosen when installing or in Settings) right-click a file → *Open with KUDUPST*, or open it with a double-click.
- **In your language**: English, Malayalam (മലയാളം), Hindi (हिन्दी), Tamil (தமிழ்), Spanish, French, German and Arabic (with the windows mirrored for right-to-left). KUDUPST starts in the same language as Windows when it has it; choose another in Settings. Emails themselves are never changed, and exported contact and calendar files keep the column names Outlook and Google expect.
- Light and dark themes, following Windows.

## Download

**[Download the installer](https://github.com/azeembukhariprivate/kudupst/releases/latest/download/KUDUPST-setup.exe)** (`KUDUPST-setup.exe`, always the latest version), or get any of these from the [Releases page](https://github.com/azeembukhariprivate/kudupst/releases/latest):

- `KUDUPST-x.y.z-setup.exe` installs KUDUPST for your Windows account (no administrator rights needed to install).
- `KUDUPST-x.y.z-portable.zip` runs without installing: unzip it anywhere (a USB stick, say) and open `KUDUPST.exe`. It keeps its settings and everything it saves in a `Data` folder next to it, so nothing is left on the PC. The first time, it brings along the settings and files KUDUPST already has on that PC. (Delete `KUDUPST.portable` to have it use Windows' usual places instead.)

Requires Windows 10 or 11. Emails are shown with Microsoft Edge WebView2, which is part of Windows 10 and 11 (on older copies of Windows 10 it can be [installed for free from Microsoft](https://go.microsoft.com/fwlink/p/?LinkId=2124703); without it KUDUPST shows the emails' text).

You can also open a file from a command line: `KUDUPST.exe mailbox.pst`.

## Command line, for scripts

`KUDUPST.com`, next to `KUDUPST.exe`, runs commands without opening a window, prints what it finds and ends with an
exit code, so it works in batch files, PowerShell scripts and Task Scheduler. In a console, typing `kudupst` in its
folder finds it first (installed: `"%LOCALAPPDATA%\Programs\KUDUPST\kudupst"`). Files are only ever read.

```
kudupst --folders mail.pst                                   the folders and how many items each holds
kudupst --search mail.pst invoice march                      emails with both words, newest first
kudupst --search mail.pst ann --in from --after 2026-01-01   by sender, from a day on
kudupst --export mail.pst --to D:\Emails                     each item as an .eml file, in folders
kudupst --export mail.pst --to D:\list.csv --as csv          a list of the emails for Excel
kudupst --export mail.pst --to D:\Inbox.pst --as pst --folder Inbox --leave-out-duplicates
kudupst --help                                               every option
```

`--as` can also be `attachments`, `vcf` or `contacts-csv` (the contacts) and `ics` (the calendar). The file can be a
.pst, an .ost or a single .msg or .eml email; files with a password are left to the window. The exit code is 0 when it
was done (for `--search`, when something was found), 1 when nothing was found or some items couldn't be read, 2 when the
command line was wrong and 3 when it couldn't be done. What it prints is in English, whatever language KUDUPST is in, so
scripts can read it.

## Privacy

KUDUPST works on your computer only. It never changes the files it opens and sends nothing anywhere. The only network requests it makes are an optional check for a newer version on GitHub (can be turned off in Settings), and pictures from the internet inside an email, only after you click *Show pictures*.

## Build from source

You need the [.NET SDK](https://dotnet.microsoft.com/download) (8 or later). The screens are built in C# and the themes are loaded at startup, so the project builds with `dotnet` on any operating system; the app itself runs on Windows.

```
dotnet run --project tests/KUDUPST.Tests
dotnet build src/KUDUPST/KUDUPST.csproj -c Release -o out/KUDUPST
out\KUDUPST\KUDUPST.exe --self-test --samples tests\KUDUPST.Tests\samples-cache
```

KUDUPST reads Outlook files with its own code, written from Microsoft's published specifications. The tests check it against real Outlook files from other open-source projects (downloaded once and checked by SHA-256, not copied into this repository): an Enron mailbox PST, Outlook 2013 OST files and .msg emails, comparing folder trees, subjects, bodies, recipients and attachments byte for byte with what those projects expect, and contacts, contact groups and calendar items (including repeating ones) field by field. For deleted items they build files with deleted emails and contacts left in them on purpose (whole, partly written over, and with no index entry left) and check each is found, whole or partial as it should be, and that nothing is reported as deleted that isn't. They also build PST files byte by byte for the formats those files don't cover (the old format, both kinds of encryption, values spread over many blocks, attached emails), and check compressed RTF bodies, HTML kept inside RTF, internet mail (.eml), writing .eml files and reading them back, the search index saving as a new .pst file (every item of a real mailbox is read back from the new file and compared in each part, the new file is also read by two other open-source PST readers, and files over 50 MB, 9 MB attachments and folders of thousands of items are written and read back) and every export (the .vcf and .ics files are also checked line by line, including repeats with moved and skipped times and summer-time rules). `--self-test` opens those files in the real window and uses it: folders, emails in the viewer, contacts and groups, the calendar by month, deleted emails found inside a file (and looking deeper), search, every export (PDF included), a password-protected file, .msg and .eml files, blocked internet pictures, the File Explorer integration and every window in both themes; it writes `self-test.log` and exits. To build the installer, install [Inno Setup 6](https://jrsoftware.org/isinfo.php) and compile `installer/KUDUPST.iss`.

### Shared code

Some files (the look, dialogs, the update check, administrator helpers) are shared by the KUDU apps and come from
[kudu-common](https://github.com/azeembukhariprivate/kudu-common); each starts with a comment saying so, and `.kudu-common`
lists them. You don't need kudu-common to build this app, but change those files there, not here: the build checks that
they match.

## Publishing a new version

1. Change `<Version>` in `src/KUDUPST/KUDUPST.csproj` (and `MyAppVersion` in `installer/KUDUPST.iss`).
2. Commit and push to `main`.
3. GitHub Actions tests and builds the app. When no release exists yet for that version, it creates the `v` tag and publishes the installer and portable zip on the Releases page. Pushes that keep the same version only build.

## License

[MIT](LICENSE). See [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).

KUDUPST is not affiliated with Microsoft. Outlook, Exchange and Windows are names of Microsoft Corporation.

The names and logos aren't part of the licence: a changed copy needs a name and logo of its own. See [TRADEMARKS.md](TRADEMARKS.md).
