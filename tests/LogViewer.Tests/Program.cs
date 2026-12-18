using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;
using WOTBO.App;
using WOTBO.App.Logging;
using WOTBO.Services.Defender;
using WOTBO.Services.Logging;
using WOTBO.Services.Network;
using WOTBO.Services.Processes;
using WOTBO.Services.Privileges;
using WOTBO.Services.Registry;
using WOTBO.Services.Tweaks;
using WOTBO.UI;

internal static class Program
{
    private static int _failed;
    private static int _passed;

    private static int Main()
    {
        Run("parse leveled line", ParseLeveledLine);
        Run("parse plain line", ParsePlainLine);
        Run("merge prefixed stack lines", MergePrefixedStackLines);
        Run("attach unprefixed continuation", AttachUnprefixedContinuation);
        Run("do not merge different timestamps", DoNotMergeDifferentTimestamps);
        Run("ignore empty lines", IgnoreEmptyLines);
        Run("multi-select level filter", MultiSelectLevelFilter);
        Run("default log filter selects error warn info", DefaultLogFilterSelectsErrorWarnInfo);
        Run("search message and category", SearchMessageAndCategory);
        Run("counts follow search but not level mask", CountsFollowSearchButNotLevelMask);
        Run("date headers on day change", DateHeadersOnDayChange);
        Run("wrapping at spaces and long tokens", WrappingAtSpacesAndLongTokens);
        Run("wrapping keeps indentation", WrappingKeepsIndentation);
        Run("wrapping keeps line breaks and tabs", WrappingKeepsLineBreaksAndTabs);
        Run("tail initial load with BOM", TailInitialLoadWithBom);
        Run("tail appends new lines", TailAppendsNewLines);
        Run("tail buffers partial line", TailBuffersPartialLine);
        Run("tail decodes split UTF-8", TailDecodesSplitUtf8);
        Run("tail resets on truncation", TailResetsOnTruncation);
        Run("tail resets after delete and recreate", TailResetsAfterDeleteAndRecreate);
        Run("tail merges multi-line record across polls", TailMergesMultilineAcrossPolls);
        Run("tail waits for file to appear", TailWaitsForFileToAppear);
        Run("tail resets after same-length prefix change", TailResetsAfterPrefixChange);
        Run("logger gives rapid calls unique timestamps", LoggerGivesRapidCallsUniqueTimestamps);
        Run("logger trims old entries from start", LoggerTrimsOldEntriesFromStart);
        Run("logger limit change trims existing file", LoggerLimitChangeTrimsExistingFile);
        Run("beta zip extracts executable", BetaZipExtractsExecutable);
        Run("beta zip rejects missing executable", BetaZipRejectsMissingExecutable);
        Run("beta zip rejects non executable", BetaZipRejectsNonExecutable);
        Run("beta check detects newer commit", BetaCheckDetectsNewerCommit);
        Run("beta check treats same commit as current", BetaCheckSameCommit);
        Run("beta check shows only first release notes", BetaCheckShowsOnlyFirstReleaseNotes);
        Run("beta check reports network error", BetaCheckReportsNetworkError);
        Run("beta check shows only changes since current build", BetaCheckShowsOnlyChangesSinceCurrent);
        Run("beta check shows full notes for new release heading", BetaCheckShowsFullNotesOnNewRelease);
        Run("beta check handles same changelog without new items", BetaCheckHandlesSameChangelog);
        Run("beta check reuses etag cache on 304", BetaCheckReusesEtagCache);
        Run("beta check falls back to cache on api error", BetaCheckFallsBackToCache);
        Run("log viewer args build quoted path", LogViewerArgsBuildQuotedPath);
        Run("log viewer args read path", LogViewerArgsReadPath);
        Run("log viewer args detect switch case-insensitively", LogViewerArgsDetectSwitch);
        Run("log viewer args fallback when path missing", LogViewerArgsFallback);
        Run("log viewer args dropped log path", LogViewerArgsDroppedLog);
        Run("superuser validates PE bytes", SuperUserValidatesPeBytes);
        Run("superuser restores missing file", SuperUserRestoresMissingFile);
        Run("superuser repairs corrupted file", SuperUserRepairsCorruptedFile);
        Run("superuser keeps valid file", SuperUserKeepsValidFile);
        Run("bluefolders target mun when mun exists", BlueFoldersTargetMunExists);
        Run("bluefolders target mun when only mun_bak exists", BlueFoldersTargetMunBackup);
        Run("bluefolders modern never falls back to system32", BlueFoldersModernNoFallback);
        Run("bluefolders legacy dll backup wins on modern", BlueFoldersLegacyDllBackup);
        Run("bluefolders old windows uses system32", BlueFoldersOldWindows);
        Run("bluefolders swap is one privileged command", BlueFoldersSwapIsSingleCommand);
        Run("bluefolders restore is one privileged command", BlueFoldersRestoreIsSingleCommand);
        Run("single instance excludes current and log viewer", SingleInstanceFiltersProcesses);
        Run("two loggers do not interleave lines", TwoLoggersDoNotInterleaveLines);
        Run("quiet process run does not warn on nonzero exit", QuietProcessRunDoesNotWarn);
        Run("registry value convert accepts integers and numeric strings", RegistryValueConvertAcceptsNumbers);
        Run("registry value convert rejects invalid values", RegistryValueConvertRejectsInvalid);
        Run("update script writes utf8 bom", UpdateScriptWritesUtf8Bom);
        Run("update script stops only the old parent pid", UpdateScriptStopsOnlyParentPid);
        Run("update script restores backup only when ready", UpdateScriptRestoresBackupOnlyWhenReady);
        Run("update script updates context copy", UpdateScriptUpdatesContextCopy);
        Run("update temp directory accepts trailing separator", UpdateTempDirectoryAcceptsTrailingSeparator);
        Run("defender progress titles", DefenderProgressTitles);
        Run("defender progress translates apply steps", DefenderProgressTranslatesApplySteps);
        Run("defender progress translates restore steps", DefenderProgressTranslatesRestoreSteps);
        Run("defender progress ignores exec noise", DefenderProgressIgnoresExecNoise);
        Run("checkbox glyph scales with ui scale", CheckBoxGlyphScalesWithUiScale);
        Run("command line help detects -? and aliases", CommandLineHelpDetectsHelp);
        Run("command line help lists available commands", CommandLineHelpListsCommands);
        Run("registry value codec encodes dword little endian", RegistryValueCodecEncodesDword);
        Run("registry value codec encodes qword little endian", RegistryValueCodecEncodesQword);
        Run("registry value codec encodes strings", RegistryValueCodecEncodesStrings);
        Run("registry value codec encodes multi string", RegistryValueCodecEncodesMultiString);
        Run("reg file parser parses sections and values", RegFileParserParsesSectionsAndValues);
        Run("reg file parser parses utf16 bom and continuation", RegFileParserParsesUtf16AndContinuation);
        Run("reg file parser preserves hex types", RegFileParserPreservesHexTypes);
        Run("reg file parser rejects malformed line with number", RegFileParserRejectsMalformedWithLine);
        Run("reg file parser classifies current user keys", RegFileParserClassifiesCurrentUserKeys);

        Console.WriteLine();
        Console.WriteLine("Passed: " + _passed + ", failed: " + _failed);
        return _failed == 0 ? 0 : 1;
    }

    private static void Run(string name, Action test)
    {
        try
        {
            test();
            _passed++;
            Console.WriteLine("PASS " + name);
        }
        catch (Exception exception)
        {
            _failed++;
            Console.WriteLine("FAIL " + name + ": " + exception.Message);
        }
    }

    private static void AssertEqual<T>(T expected, T actual, string what)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new Exception(what + ": expected <" + expected + ">, got <" + actual + ">");
        }
    }

    private static void AssertTrue(bool condition, string what)
    {
        if (!condition)
        {
            throw new Exception(what);
        }
    }

    private static T AssertThrows<T>(Action action, string what) where T : Exception
    {
        try
        {
            action();
        }
        catch (T exception)
        {
            return exception;
        }

        throw new Exception(what + ": expected " + typeof(T).Name);
    }

    private static void AssertSequence(IEnumerable<string> expected, IEnumerable<string> actual, string what)
    {
        string[] left = expected.ToArray();
        string[] right = actual.ToArray();
        if (!left.SequenceEqual(right))
        {
            throw new Exception(what + ": expected [" + string.Join(" | ", left) + "], got [" + string.Join(" | ", right) + "]");
        }
    }

    private static void Append(LogStore store, string line, List<LogEntry> added, ref bool changed)
    {
        store.AppendLine(line, added, ref changed);
    }

    private static void ParseLeveledLine()
    {
        var store = new LogStore();
        var added = new List<LogEntry>();
        bool changed = false;
        string line = "2026-12-15 13:09:46.6545 - [INFO ] [Tweak:ui.win11header] применение начато";
        Append(store, line, added, ref changed);

        AssertEqual(1, store.Entries.Count, "entries");
        LogEntry entry = store.Entries[0];
        AssertEqual(LogLevel.Info, entry.Level.Value, "level");
        AssertEqual("Tweak:ui.win11header", entry.Category, "category");
        AssertEqual("применение начато", entry.Message, "message");
        AssertEqual(line, entry.RawText, "raw");
        AssertEqual("2026-12-15 13:09:46.6545", entry.Timestamp.Value.ToString("yyyy-MM-dd HH:mm:ss.ffff"), "timestamp");
        AssertTrue(!changed, "single line is not a merge");
    }

    private static void ParsePlainLine()
    {
        var store = new LogStore();
        var added = new List<LogEntry>();
        bool changed = false;
        string line = "2026-11-11 20:24:51.4461 - старый текст";
        Append(store, line, added, ref changed);

        LogEntry entry = store.Entries[0];
        AssertTrue(!entry.Level.HasValue, "plain has no level");
        AssertEqual("старый текст", entry.Message, "message");
        AssertEqual(LogLevel.Info, entry.EffectiveLevel, "effective level");
        AssertEqual("", entry.Category, "category");
    }

    private static void MergePrefixedStackLines()
    {
        var store = new LogStore();
        var added = new List<LogEntry>();
        bool changed = false;
        string first = "2026-12-15 13:09:47.1000 - [ERROR] [Tweak:test] не удалось";
        string second = "2026-12-15 13:09:47.1000 - [ERROR] [Tweak:test] System.Exception: boom";
        Append(store, first, added, ref changed);
        Append(store, second, added, ref changed);

        AssertEqual(1, store.Entries.Count, "merged entries");
        AssertEqual(1, added.Count, "added entries");
        AssertTrue(changed, "last entry changed");
        AssertEqual("не удалось\nSystem.Exception: boom", store.Entries[0].Message, "merged message");
        AssertEqual(first + "\n" + second, store.Entries[0].RawText, "merged raw");
    }

    private static void AttachUnprefixedContinuation()
    {
        var store = new LogStore();
        var added = new List<LogEntry>();
        bool changed = false;
        Append(store, "2026-12-15 13:09:47.1000 - [WARN ] [App] начало", added, ref changed);
        Append(store, "    at Foo.Bar()", added, ref changed);

        AssertEqual(1, store.Entries.Count, "entries");
        AssertEqual(LogLevel.Warn, store.Entries[0].Level.Value, "level kept");
        AssertEqual("начало\n    at Foo.Bar()", store.Entries[0].Message, "message");
    }

    private static void DoNotMergeDifferentTimestamps()
    {
        var store = new LogStore();
        var added = new List<LogEntry>();
        bool changed = false;
        Append(store, "2026-12-15 13:09:47.1000 - [INFO ] [App] one", added, ref changed);
        Append(store, "2026-12-15 13:09:47.2000 - [INFO ] [App] two", added, ref changed);
        AssertEqual(2, store.Entries.Count, "entries");
    }

    private static void IgnoreEmptyLines()
    {
        var store = new LogStore();
        var added = new List<LogEntry>();
        bool changed = false;
        Append(store, "", added, ref changed);
        Append(store, "2026-12-15 13:09:47.1000 - [INFO ] [App] one", added, ref changed);
        Append(store, "", added, ref changed);
        AssertEqual(1, store.Entries.Count, "entries");
        AssertEqual("one", store.Entries[0].Message, "message");
    }

    private static IReadOnlyList<LogEntry> SampleEntries()
    {
        var store = new LogStore();
        var added = new List<LogEntry>();
        bool changed = false;
        Append(store, "2026-12-15 13:00:00.0001 - [ERROR] [Tweak:main.mmagent] ошибка", added, ref changed);
        Append(store, "2026-12-15 13:00:01.0002 - [WARN ] [Registry] предупреждение", added, ref changed);
        Append(store, "2026-12-15 13:00:02.0003 - [INFO ] [Session] mmagent готов", added, ref changed);
        Append(store, "2026-12-15 13:00:03.0004 - [DEBUG] [Tweak:main.mmagent] debug", added, ref changed);
        Append(store, "2026-12-15 13:00:04.0005 - [TRACE] [App] trace", added, ref changed);
        Append(store, "2026-12-15 13:00:05.0006 - старая запись", added, ref changed);
        return store.Entries;
    }

    private static void MultiSelectLevelFilter()
    {
        IReadOnlyList<LogEntry> entries = SampleEntries();
        AssertEqual(2, LogFilter.BuildRows(entries, LogLevelFilter.Error | LogLevelFilter.Warn, "").Count(r => !r.IsHeader), "error+warn");
        AssertEqual(2, LogFilter.BuildRows(entries, LogLevelFilter.Info, "").Count(r => !r.IsHeader), "info includes plain");
        AssertEqual(6, LogFilter.BuildRows(entries, LogLevelFilter.None, "").Count(r => !r.IsHeader), "none means all");
    }

    private static void DefaultLogFilterSelectsErrorWarnInfo()
    {
        IReadOnlyList<LogEntry> entries = SampleEntries();
        List<LogRow> rows = LogFilter.BuildRows(entries, LogFilter.DefaultLevels, "");
        AssertEqual(4, rows.Count(r => !r.IsHeader), "error+warn+info shown by default");
        AssertTrue(rows.Any(r => !r.IsHeader && r.Entry.Message == "ошибка"), "error kept");
        AssertTrue(rows.Any(r => !r.IsHeader && r.Entry.Message == "предупреждение"), "warn kept");
        AssertTrue(rows.Any(r => !r.IsHeader && r.Entry.Message == "mmagent готов"), "info kept");
        AssertTrue(rows.Any(r => !r.IsHeader && r.Entry.Message == "старая запись"), "plain entry treated as info");
        AssertTrue(!rows.Any(r => !r.IsHeader && r.Entry.Message == "debug"), "debug hidden");
        AssertTrue(!rows.Any(r => !r.IsHeader && r.Entry.Message == "trace"), "trace hidden");
    }

    private static void SearchMessageAndCategory()
    {
        IReadOnlyList<LogEntry> entries = SampleEntries();
        AssertEqual(3, LogFilter.BuildRows(entries, LogLevelFilter.None, "MMAGENT").Count(r => !r.IsHeader), "category+message search");
        AssertEqual(1, LogFilter.BuildRows(entries, LogLevelFilter.None, "ГОТОВ").Count(r => !r.IsHeader), "message search");
        AssertEqual(0, LogFilter.BuildRows(entries, LogLevelFilter.None, "нет такого").Count, "no matches");
    }

    private static void CountsFollowSearchButNotLevelMask()
    {
        IReadOnlyList<LogEntry> entries = SampleEntries();
        LogLevelCounts counts = LogFilter.Count(entries, "");
        AssertEqual(6, counts.Total, "total");
        AssertEqual(1, counts.Error, "error");
        AssertEqual(1, counts.Warn, "warn");
        AssertEqual(2, counts.Info, "info+plain");
        AssertEqual(1, counts.Debug, "debug");
        AssertEqual(1, counts.Trace, "trace");

        LogLevelCounts filtered = LogFilter.Count(entries, "mmagent");
        AssertEqual(3, filtered.Total, "search total");
        AssertEqual(1, filtered.Info, "search info");
        AssertEqual(1, filtered.Debug, "search debug");
    }

    private static void DateHeadersOnDayChange()
    {
        var store = new LogStore();
        var added = new List<LogEntry>();
        bool changed = false;
        Append(store, "2026-12-15 23:59:59.0001 - [INFO ] [App] old", added, ref changed);
        Append(store, "2026-12-16 00:00:01.0002 - [WARN ] [App] new", added, ref changed);
        Append(store, "2026-12-16 00:00:02.0003 - [WARN ] [App] new2", added, ref changed);

        List<LogRow> rows = LogFilter.BuildRows(store.Entries, LogLevelFilter.None, "");
        AssertEqual(5, rows.Count, "rows");
        AssertTrue(rows[0].IsHeader && rows[0].Date.Day == 15, "first header");
        AssertTrue(rows[2].IsHeader && rows[2].Date.Day == 16, "second header");
        AssertEqual("new", rows[3].Entry.Message, "entry after header");

        List<LogRow> warnOnly = LogFilter.BuildRows(store.Entries, LogLevelFilter.Warn, "");
        AssertEqual(3, warnOnly.Count, "warn rows");
        AssertTrue(warnOnly[0].IsHeader && warnOnly[0].Date.Day == 16, "first header starts at first visible date");
    }

    private static void WrappingAtSpacesAndLongTokens()
    {
        AssertSequence(new[] { "alpha beta", "gamma", "delta" },
            LogMessageWrapper.Wrap("alpha beta gamma delta", 10), "word wrap");
        const string token = @"C:\very\long\path\without\spaces";
        string[] chunks = LogMessageWrapper.Wrap(token, 10);
        AssertTrue(chunks.All(c => c.Length <= 10), "hard break width");
        AssertEqual(token, string.Concat(chunks), "hard break keeps text");
    }

    private static void WrappingKeepsIndentation()
    {
        string input = "    one two three four";
        AssertSequence(new[] { "    one two", "    three", "    four" },
            LogMessageWrapper.Wrap(input, 12), "indent wrap");
    }

    private static void WrappingKeepsLineBreaksAndTabs()
    {
        AssertSequence(new[] { "a", "    b" },
            LogMessageWrapper.Wrap("a\r\n\tb", 20), "line breaks and tabs");
        AssertSequence(new[] { "" },
            LogMessageWrapper.Wrap("", 20), "empty message");
    }

    private static string TempLogPath()
    {
        string dir = Path.Combine(Path.GetTempPath(), "wotbo-log-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, "wotbo.log");
    }

    private static void TailInitialLoadWithBom()
    {
        string path = TempLogPath();
        try
        {
            File.WriteAllText(path,
                "2026-12-15 13:00:00.0001 - [INFO ] [App] one\r\n2026-12-15 13:00:01.0002 - [ERROR] [App] two\r\n",
                new UTF8Encoding(true));
            var reader = new LogTailReader(path);
            LogPollResult first = reader.Poll();
            AssertTrue(first.Reset, "initial reset");
            AssertEqual(2, reader.Entries.Count, "entries");
            AssertEqual("one", reader.Entries[0].Message, "first message");
            LogPollResult second = reader.Poll();
            AssertTrue(!second.Reset, "no second reset");
            AssertEqual(0, second.Added.Count, "no added");
            AssertEqual(2, reader.Entries.Count, "no duplicates");
        }
        finally { Cleanup(path); }
    }

    private static void TailAppendsNewLines()
    {
        string path = TempLogPath();
        try
        {
            File.WriteAllText(path, "2026-12-15 13:00:00.0001 - [INFO ] [App] one\n", new UTF8Encoding(false));
            var reader = new LogTailReader(path);
            reader.Poll();
            File.AppendAllText(path, "2026-12-15 13:00:01.0002 - [WARN ] [App] two\n", new UTF8Encoding(false));
            LogPollResult poll = reader.Poll();
            AssertEqual(1, poll.Added.Count, "added");
            AssertEqual("two", poll.Added[0].Message, "new message");
            AssertTrue(!poll.Reset, "incremental");
            AssertEqual(2, reader.Entries.Count, "entries");
        }
        finally { Cleanup(path); }
    }

    private static void TailBuffersPartialLine()
    {
        string path = TempLogPath();
        try
        {
            File.WriteAllText(path, "2026-12-15 13:00:00.0001 - [INFO ] [App] one\n", new UTF8Encoding(false));
            var reader = new LogTailReader(path);
            reader.Poll();
            File.AppendAllText(path, "2026-12-15 13:00:01.0002 - [INFO ] [App] hel", new UTF8Encoding(false));
            LogPollResult first = reader.Poll();
            AssertEqual(0, first.Added.Count, "partial line waits");
            AssertEqual(1, reader.Entries.Count, "entries unchanged");
            File.AppendAllText(path, "lo\n", new UTF8Encoding(false));
            LogPollResult second = reader.Poll();
            AssertEqual(1, second.Added.Count, "completed line");
            AssertEqual("hello", second.Added[0].Message, "message");
        }
        finally { Cleanup(path); }
    }

    private static void TailDecodesSplitUtf8()
    {
        string path = TempLogPath();
        try
        {
            File.WriteAllText(path, "", new UTF8Encoding(false));
            var reader = new LogTailReader(path);
            reader.Poll();

            string line = "2026-12-15 13:00:00.0001 - [INFO ] [App] привет\n";
            byte[] bytes = Encoding.UTF8.GetBytes(line);
            int split = bytes.Length - 2;
            using (var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
            {
                stream.Write(bytes, 0, split);
            }
            AssertEqual(0, reader.Poll().Added.Count, "incomplete utf8 waits");
            using (var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
            {
                stream.Write(bytes, split, bytes.Length - split);
            }
            LogPollResult poll = reader.Poll();
            AssertEqual(1, poll.Added.Count, "completed utf8");
            AssertEqual("привет", poll.Added[0].Message, "decoded text");
        }
        finally { Cleanup(path); }
    }

    private static void TailResetsOnTruncation()
    {
        string path = TempLogPath();
        try
        {
            File.WriteAllText(path,
                "2026-12-15 13:00:00.0001 - [INFO ] [App] one\n2026-12-15 13:00:01.0002 - [INFO ] [App] two\n",
                new UTF8Encoding(false));
            var reader = new LogTailReader(path);
            reader.Poll();
            AssertEqual(2, reader.Entries.Count, "initial entries");
            File.WriteAllText(path, "2026-12-15 13:00:02.0003 - [INFO ] [App] new\n", new UTF8Encoding(false));
            LogPollResult poll = reader.Poll();
            AssertTrue(poll.Reset, "reset flag");
            AssertEqual(1, reader.Entries.Count, "reloaded entries");
            AssertEqual("new", reader.Entries[0].Message, "new content");
        }
        finally { Cleanup(path); }
    }

    private static void TailResetsAfterDeleteAndRecreate()
    {
        string path = TempLogPath();
        try
        {
            File.WriteAllText(path, "2026-12-15 13:00:00.0001 - [INFO ] [App] one\n", new UTF8Encoding(false));
            var reader = new LogTailReader(path);
            reader.Poll();
            File.Delete(path);
            LogPollResult missing = reader.Poll();
            AssertTrue(missing.FileMissing, "missing flag");
            AssertEqual(1, reader.Entries.Count, "old entries kept while missing");
            File.WriteAllText(path, "2026-12-15 13:00:01.0002 - [INFO ] [App] recreated\n", new UTF8Encoding(false));
            LogPollResult recreated = reader.Poll();
            AssertTrue(recreated.Reset, "reset after recreate");
            AssertEqual(1, reader.Entries.Count, "only recreated entries");
            AssertEqual("recreated", reader.Entries[0].Message, "new message");
        }
        finally { Cleanup(path); }
    }

    private static void TailMergesMultilineAcrossPolls()
    {
        string path = TempLogPath();
        try
        {
            File.WriteAllText(path, "2026-12-15 13:00:00.0001 - [ERROR] [App] fail\n", new UTF8Encoding(false));
            var reader = new LogTailReader(path);
            reader.Poll();
            File.AppendAllText(path, "2026-12-15 13:00:00.0001 - [ERROR] [App] stack line\n", new UTF8Encoding(false));
            LogPollResult poll = reader.Poll();
            AssertTrue(poll.LastEntryChanged, "last entry changed");
            AssertEqual(0, poll.Added.Count, "no new entry");
            AssertEqual("fail\nstack line", reader.Entries[0].Message, "merged message");
        }
        finally { Cleanup(path); }
    }

    private static void TailWaitsForFileToAppear()
    {
        string path = TempLogPath();
        try
        {
            var reader = new LogTailReader(path);
            LogPollResult missing = reader.Poll();
            AssertTrue(missing.FileMissing, "missing");
            AssertTrue(!missing.Reset, "no reset while missing");
            File.WriteAllText(path, "2026-12-15 13:00:00.0001 - [INFO ] [App] one\n", new UTF8Encoding(false));
            LogPollResult appeared = reader.Poll();
            AssertTrue(appeared.Reset, "reset on appear");
            AssertEqual(1, reader.Entries.Count, "entries");
        }
        finally { Cleanup(path); }
    }

    private static void TailResetsAfterPrefixChange()
    {
        string path = TempLogPath();
        try
        {
            File.WriteAllText(path,
                "2026-12-15 13:00:00.0001 - [INFO ] [App] one\n2026-12-15 13:00:01.0002 - [INFO ] [App] two\n",
                new UTF8Encoding(false));
            var reader = new LogTailReader(path);
            reader.Poll();
            AssertEqual(2, reader.Entries.Count, "initial entries");

            // Same length, different beginning: in-place rewrite must reload.
            File.WriteAllText(path,
                "2026-12-16 14:00:00.0001 - [WARN ] [New] ааа\n2026-12-16 14:00:01.0002 - [WARN ] [New] bb\n",
                new UTF8Encoding(false));
            LogPollResult poll = reader.Poll();
            AssertTrue(poll.Reset, "prefix change reset");
            AssertEqual(2, reader.Entries.Count, "reloaded entries");
            AssertEqual("New", reader.Entries[0].Category, "new category");
        }
        finally { Cleanup(path); }
    }

    private static void LoggerGivesRapidCallsUniqueTimestamps()
    {
        string path = TempLogPath();
        try
        {
            var logger = new AppLogger(path);
            for (int i = 0; i < 30; i++)
            {
                logger.Info("Rapid", "line " + i);
            }

            var reader = new LogTailReader(path);
            reader.Poll();
            AssertEqual(30, reader.Entries.Count, "rapid calls are separate entries");
            AssertEqual(30, reader.Entries.Select(e => e.Timestamp.Value).Distinct().Count(), "unique timestamps");
            AssertEqual("line 29", reader.Entries[29].Message, "last line");
        }
        finally { Cleanup(path); }
    }

    private static void LoggerTrimsOldEntriesFromStart()
    {
        string path = TempLogPath();
        try
        {
            var logger = new AppLogger(path, 4096);
            for (int i = 0; i < 200; i++)
            {
                logger.Info("Trim", "old record " + i + " " + new string('x', 40));
            }

            long length = new FileInfo(path).Length;
            AssertTrue(length <= 4096, "file stays within limit: " + length);
            string text = File.ReadAllText(path, Encoding.UTF8);
            AssertTrue(text.Contains("old record 199"), "latest record kept");
            AssertTrue(!text.Contains("old record 0 "), "oldest record removed");

            string[] lines = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            AssertTrue(lines.Length > 0, "remaining lines");
            AssertTrue(lines[0].StartsWith("20", StringComparison.Ordinal) && lines[0][13] == ':',
                "starts on a record boundary: " + lines[0]);

            var reader = new LogTailReader(path);
            LogPollResult first = reader.Poll();
            AssertTrue(first.Reset, "reset after trim");
            AssertTrue(reader.Entries.Count > 0, "entries parsed after trim");
            AssertTrue(
                reader.Entries[reader.Entries.Count - 1].Message.Contains("old record 199"),
                "last parsed record");

            logger.Info("Trim", "after trim");
            LogPollResult next = reader.Poll();
            AssertTrue(!next.Reset, "incremental after trim");
            AssertEqual(1, next.Added.Count, "new record appended");
            AssertEqual("after trim", next.Added[0].Message, "new record text");
        }
        finally { Cleanup(path); }
    }

    private static void LoggerLimitChangeTrimsExistingFile()
    {
        string path = TempLogPath();
        try
        {
            var logger = new AppLogger(path);
            for (int i = 0; i < 120; i++)
            {
                logger.Info("Limit", "payload " + i + " " + new string('y', 80));
            }

            AssertTrue(new FileInfo(path).Length > 4096, "file grew above new limit");
            logger.MaxFileBytes = 4096;
            AssertTrue(new FileInfo(path).Length <= 4096, "trimmed on limit change");

            string text = File.ReadAllText(path, Encoding.UTF8);
            AssertTrue(text.Contains("payload 119"), "latest payload kept");
            AssertTrue(!text.Contains("payload 0 "), "old payload removed");

            var reopened = new AppLogger(path, 2048);
            AssertTrue(new FileInfo(path).Length <= 2048, "trimmed on startup");
            AssertTrue(File.ReadAllText(path, Encoding.UTF8).Contains("payload 119"), "latest still kept");
        }
        finally { Cleanup(path); }
    }

    private static string TempZipPath()
    {
        string dir = Path.Combine(Path.GetTempPath(), "wotbo-beta-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, "beta.zip");
    }

    private static void WriteZip(string zipPath, string entryName, byte[] content)
    {
        using (ZipArchive archive = ZipFile.Open(zipPath, ZipArchiveMode.Create))
        {
            ZipArchiveEntry entry = archive.CreateEntry(entryName);
            using (Stream stream = entry.Open())
            {
                stream.Write(content, 0, content.Length);
            }
        }
    }

    private static byte[] FakeExe(bool valid)
    {
        var bytes = new byte[120 * 1024];
        for (int i = 0; i < bytes.Length; i++) bytes[i] = (byte)(i % 251);
        bytes[0] = valid ? (byte)'M' : (byte)'Z';
        bytes[1] = valid ? (byte)'Z' : (byte)'Z';
        return bytes;
    }

    private static string TestSha256(string path)
    {
        using (var sha = SHA256.Create())
        using (FileStream stream = File.OpenRead(path))
        {
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", string.Empty);
        }
    }

    private static void BetaZipExtractsExecutable()
    {
        string zip = TempZipPath();
        string destination = Path.Combine(Path.GetDirectoryName(zip), "WOTBO.exe");
        try
        {
            WriteZip(zip, "WOTBO.exe", FakeExe(true));
            string hash = BetaUpdateService.ExtractExecutable(zip, destination);
            AssertTrue(File.Exists(destination), "extracted file");
            AssertEqual(TestSha256(destination), hash, "returned hash");
            AssertEqual(100 * 1024 <= new FileInfo(destination).Length, true, "size kept");
        }
        finally { Cleanup(zip); }
    }

    private static void BetaZipRejectsMissingExecutable()
    {
        string zip = TempZipPath();
        string destination = Path.Combine(Path.GetDirectoryName(zip), "WOTBO.exe");
        try
        {
            WriteZip(zip, "readme.txt", Encoding.UTF8.GetBytes("nothing"));
            AssertThrows<InvalidDataException>(
                delegate { BetaUpdateService.ExtractExecutable(zip, destination); },
                "missing WOTBO.exe");
            AssertTrue(!File.Exists(destination), "nothing extracted");
        }
        finally { Cleanup(zip); }
    }

    private static void BetaZipRejectsNonExecutable()
    {
        string zip = TempZipPath();
        string destination = Path.Combine(Path.GetDirectoryName(zip), "WOTBO.exe");
        try
        {
            WriteZip(zip, "WOTBO.exe", FakeExe(false));
            AssertThrows<InvalidDataException>(
                delegate { BetaUpdateService.ExtractExecutable(zip, destination); },
                "non executable WOTBO.exe");
            AssertTrue(!File.Exists(destination), "bad file removed");
        }
        finally { Cleanup(zip); }
    }

    private const string SampleRunsJson =
        "{\"workflow_runs\":[{\"id\":123,\"run_number\":42,\"head_sha\":\"ABCDEF1234567890ABCDEF1234567890ABCDEF12\",\"created_at\":\"2026-12-15T10:00:00Z\"}]}";

    private const string SampleChangelog =
        "# Changelog\r\n\r\n" +
        "## 2.34.2 — 2026-12-12\r\n\r\n" +
        "- **Важное изменение.** Сделано что-то\r\n" +
        "  и продолжение строки.\r\n" +
        "- Второе изменение.\r\n\r\n" +
        "## 2.34.1 — 2026-12-12\r\n\r\n" +
        "- Старое изменение.\r\n";

    private static void BetaCheckDetectsNewerCommit()
    {
        var network = new FakeNetwork
        {
            TextProvider = delegate(string url)
            {
                return url.IndexOf("1111111111111111111111111111111111111111", StringComparison.OrdinalIgnoreCase) >= 0
                    ? "# Changelog\r\n\r\n## 2.34.2 — 2026-12-12\r\n\r\n- Старое.\r\n"
                    : SampleChangelog;
            },
        };
        BetaCheckResult check = CheckBeta(network, "1111111111111111111111111111111111111111");

        AssertTrue(check.UpdateAvailable, "update available");
        AssertEqual("abcdef1234567890abcdef1234567890abcdef12", check.LatestCommit, "latest commit");
        AssertEqual(42, check.RunNumber, "run number");
        AssertEqual("2.34.2 — 2026-12-12", check.ReleaseName, "release name");
        AssertTrue(check.ReleaseNotes.IndexOf("Важное изменение. Сделано что-то", StringComparison.Ordinal) >= 0, "notes text");
        AssertTrue(check.ReleaseNotes.IndexOf("**", StringComparison.Ordinal) < 0, "markdown stripped");
        AssertTrue(check.ReleaseNotes.IndexOf("Старое изменение", StringComparison.Ordinal) < 0, "old release excluded");
    }

    private static void BetaCheckSameCommit()
    {
        var network = new FakeNetwork();
        BetaCheckResult check = CheckBeta(network, "abcdef1234567890abcdef1234567890abcdef12");

        AssertTrue(!check.UpdateAvailable, "same commit is current");
        AssertEqual(0, check.Error == null ? 0 : 1, "no error");
    }

    private static void BetaCheckShowsOnlyFirstReleaseNotes()
    {
        string title;
        string notes = BetaUpdateService.ExtractReleaseNotes(SampleChangelog, out title);
        AssertEqual("2.34.2 — 2026-12-12", title, "title");
        AssertTrue(notes.IndexOf("продолжение строки", StringComparison.Ordinal) >= 0, "continuation kept");
        AssertTrue(notes.IndexOf("## ", StringComparison.Ordinal) < 0, "no markdown headings");
    }

    private static void BetaCheckReportsNetworkError()
    {
        var network = new FakeNetwork { Fail = true };
        BetaCheckResult check = CheckBeta(network, "1111111");
        AssertTrue(!check.UpdateAvailable, "no update on error");
        AssertTrue(!string.IsNullOrEmpty(check.Error), "error text");
    }

    private const string OldChangelog =
        "# Changelog\r\n\r\n" +
        "## 2.34.2 — 2026-12-12\r\n\r\n" +
        "- **Старое изменение.** Уже было в текущей сборке.\r\n\r\n" +
        "## 2.34.1 — 2026-12-12\r\n\r\n" +
        "- Совсем старое.\r\n";

    private const string NewChangelog =
        "# Changelog\r\n\r\n" +
        "## 2.34.2 — 2026-12-12\r\n\r\n" +
        "- **Новое изменение.** Добавлено после текущей сборки.\r\n" +
        "- **Старое изменение.** Уже было в текущей сборке.\r\n\r\n" +
        "## 2.34.1 — 2026-12-12\r\n\r\n" +
        "- Совсем старое.\r\n";

    private const string PreviousReleaseChangelog =
        "# Changelog\r\n\r\n" +
        "## 2.34.1 — 2026-12-01\r\n\r\n" +
        "- **Старое изменение.** Уже было в текущей сборке.\r\n";

    private static void BetaCheckShowsOnlyChangesSinceCurrent()
    {
        var network = new FakeNetwork
        {
            TextProvider = delegate(string url)
            {
                return url.IndexOf("1111111111111111111111111111111111111111", StringComparison.OrdinalIgnoreCase) >= 0
                    ? OldChangelog
                    : NewChangelog;
            },
        };

        BetaCheckResult check = CheckBeta(network, "1111111111111111111111111111111111111111");

        AssertTrue(check.UpdateAvailable, "update available");
        AssertTrue(check.ChangesAreDelta, "delta mode");
        AssertTrue(check.ReleaseNotes.IndexOf("Новое изменение", StringComparison.Ordinal) >= 0, "new bullet shown");
        AssertTrue(check.ReleaseNotes.IndexOf("Старое изменение", StringComparison.Ordinal) < 0, "old bullet hidden");
    }

    private static void BetaCheckShowsFullNotesOnNewRelease()
    {
        var network = new FakeNetwork
        {
            TextProvider = delegate(string url)
            {
                return url.IndexOf("1111111111111111111111111111111111111111", StringComparison.OrdinalIgnoreCase) >= 0
                    ? PreviousReleaseChangelog
                    : NewChangelog;
            },
        };

        BetaCheckResult check = CheckBeta(network, "1111111111111111111111111111111111111111");

        AssertTrue(!check.ChangesAreDelta, "new release is not a delta");
        AssertTrue(check.ReleaseNotes.IndexOf("Новое изменение", StringComparison.Ordinal) >= 0, "new bullet shown");
        AssertTrue(check.ReleaseNotes.IndexOf("Старое изменение", StringComparison.Ordinal) >= 0, "full release shown");
    }

    private static void BetaCheckHandlesSameChangelog()
    {
        var network = new FakeNetwork
        {
            TextProvider = delegate { return OldChangelog; },
        };

        BetaCheckResult check = CheckBeta(network, "1111111111111111111111111111111111111111");

        AssertTrue(check.UpdateAvailable, "update available");
        AssertTrue(check.ChangesAreDelta, "delta mode");
        AssertTrue(!string.IsNullOrEmpty(check.ReleaseNotes), "fallback note shown");
        AssertTrue(check.ReleaseNotes.IndexOf("нет новых пунктов", StringComparison.OrdinalIgnoreCase) >= 0, "fallback wording");
    }

    private static BetaCheckResult CheckBeta(INetworkService network, string localCommit)
    {
        string path = TempCachePath();
        try
        {
            return BetaUpdateService.CheckForUpdate(network, localCommit, path);
        }
        finally { Cleanup(path); }
    }

    private static string TempCachePath()
    {
        string dir = Path.Combine(Path.GetTempPath(), "wotbo-beta-cache-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, "beta-runs.cache");
    }

    private static void BetaCheckReusesEtagCache()
    {
        string cache = TempCachePath();
        try
        {
            var network = new FakeNetwork
            {
                ConditionalProvider = delegate(string url, string etag)
                {
                    if (string.IsNullOrEmpty(etag))
                    {
                        return new ConditionalDownload { Text = SampleRunsJson, ETag = "\"etag-1\"" };
                    }

                    AssertEqual("\"etag-1\"", etag, "etag sent back");
                    return new ConditionalDownload { NotModified = true, ETag = etag };
                },
            };

            BetaCheckResult first = BetaUpdateService.CheckForUpdate(network, "1111111", cache);
            AssertEqual(42, first.RunNumber, "first check run");
            AssertTrue(File.Exists(cache), "cache written");

            BetaCheckResult second = BetaUpdateService.CheckForUpdate(network, "1111111", cache);
            AssertEqual(2, network.ConditionalCalls, "conditional request count");
            AssertEqual(42, second.RunNumber, "cached run on 304");
            AssertTrue(second.UpdateAvailable, "update available from cached body");
            AssertTrue(string.IsNullOrEmpty(second.Error), "no error on 304");
        }
        finally { Cleanup(cache); }
    }

    private static void BetaCheckFallsBackToCache()
    {
        string cache = TempCachePath();
        try
        {
            var saving = new FakeNetwork
            {
                ConditionalProvider = delegate
                {
                    return new ConditionalDownload { Text = SampleRunsJson, ETag = "\"etag-1\"" };
                },
            };
            BetaUpdateService.CheckForUpdate(
                saving, "abcdef1234567890abcdef1234567890abcdef12", cache);

            var failing = new FakeNetwork
            {
                ConditionalException = new InvalidOperationException("403 Forbidden"),
            };
            BetaCheckResult check = BetaUpdateService.CheckForUpdate(
                failing, "abcdef1234567890abcdef1234567890abcdef12", cache);

            AssertTrue(!check.UpdateAvailable, "same commit from cached body");
            AssertTrue(string.IsNullOrEmpty(check.Error), "cache hides transient api error");
        }
        finally { Cleanup(cache); }
    }

    private static void CommandLineHelpDetectsHelp()
    {
        AssertTrue(
            CommandLineHelp.IsHelpRequested(new[] { "WOTBO.exe", "-?" }),
            "-? detected");
        AssertTrue(
            CommandLineHelp.IsHelpRequested(new[] { "WOTBO.exe", "/?" }),
            "/? detected");
        AssertTrue(
            CommandLineHelp.IsHelpRequested(new[] { "WOTBO.exe", "-h" }),
            "-h detected");
        AssertTrue(
            CommandLineHelp.IsHelpRequested(new[] { "WOTBO.exe", "--help" }),
            "--help detected");
        AssertTrue(
            !CommandLineHelp.IsHelpRequested(new[] { "WOTBO.exe", "--fix-explorer" }),
            "other switch ignored");
        AssertTrue(!CommandLineHelp.IsHelpRequested(null), "null args ignored");
    }

    private static void CommandLineHelpListsCommands()
    {
        string text = CommandLineHelp.GetText();
        string[] commands =
        {
            "-?",
            "--log-viewer",
            "--export-screenshots",
            "--fix-explorer",
            "--reset-all",
            "--defender-result",
            "--defender-safe-progress",
            "--defender-service",
            "--tweak-test",
            "--program-test",
        };

        foreach (string command in commands)
        {
            AssertTrue(text.Contains(command), "help lists " + command);
        }
    }

    private static void LogViewerArgsBuildQuotedPath()
    {
        AssertEqual(
            "--log-viewer \"C:\\Temp\\wotbo.log\"",
            LogViewerArguments.BuildArguments(@"C:\Temp\wotbo.log"),
            "built arguments");
    }

    private static void LogViewerArgsReadPath()
    {
        string path = LogViewerArguments.GetLogFilePath(
            new[] { "WOTBO.exe", "--log-viewer", @"C:\Temp\custom.log" },
            @"C:\Temp\default.log");
        AssertEqual(@"C:\Temp\custom.log", path, "explicit path");
    }

    private static void LogViewerArgsDetectSwitch()
    {
        AssertTrue(
            LogViewerArguments.IsViewer(new[] { "WOTBO.exe", "--LOG-VIEWER" }),
            "switch detected case-insensitively");
        AssertTrue(
            !LogViewerArguments.IsViewer(new[] { "WOTBO.exe", "--log-viewer-test" }),
            "other switch ignored");
    }

    private static void LogViewerArgsFallback()
    {
        AssertEqual(
            @"C:\Temp\default.log",
            LogViewerArguments.GetLogFilePath(new[] { "WOTBO.exe", "--log-viewer" }, @"C:\Temp\default.log"),
            "fallback path");
    }

    private static void LogViewerArgsDroppedLog()
    {
        string[] dropped = { "WOTBO.exe", @"C:\Temp\wotbo.log" };
        AssertTrue(LogViewerArguments.IsViewer(dropped), "dropped log opens viewer");
        AssertEqual(@"C:\Temp\wotbo.log", LogViewerArguments.GetLogFilePath(dropped, @"C:\Temp\default.log"), "dropped path");
        AssertTrue(
            LogViewerArguments.IsViewer(new[] { "WOTBO.exe", @"D:\Logs\WOTBO.LOG" }),
            "dropped log extension is case-insensitive");
        AssertTrue(
            !LogViewerArguments.IsViewer(new[] { "WOTBO.exe", @"C:\Temp\wotbo.txt" }),
            "other file extensions ignored");
        AssertTrue(
            !LogViewerArguments.IsViewer(new[] { "WOTBO.exe", "--fix-explorer" }),
            "switch is not a dropped file");
        AssertTrue(!LogViewerArguments.IsViewer(new[] { "WOTBO.exe" }), "no dropped file");
        AssertTrue(
            LogViewerArguments.IsViewer(new[] { "WOTBO.exe", "--fix-explorer", @"C:\Temp\wotbo.log" }),
            "dropped log among arguments");
    }

    private static void RegistryValueConvertAcceptsNumbers()
    {
        int value;
        AssertTrue(RegistryValueConvert.TryToInt32(1, out value) && value == 1, "int");
        AssertTrue(RegistryValueConvert.TryToInt32("1", out value) && value == 1, "numeric string");
        AssertTrue(RegistryValueConvert.TryToInt32((uint)2, out value) && value == 2, "uint");
        AssertTrue(RegistryValueConvert.TryToInt32((long)3, out value) && value == 3, "long");
        AssertTrue(RegistryValueConvert.TryToInt32((short)-4, out value) && value == -4, "short");
        AssertTrue(RegistryValueConvert.TryToInt32((ushort)5, out value) && value == 5, "ushort");
        AssertTrue(RegistryValueConvert.TryToInt32((byte)6, out value) && value == 6, "byte");
    }

    private static void RegistryValueConvertRejectsInvalid()
    {
        int value;
        AssertTrue(!RegistryValueConvert.TryToInt32("abc", out value), "garbage");
        AssertTrue(!RegistryValueConvert.TryToInt32(new byte[] { 1, 2 }, out value), "byte[]");
        AssertTrue(!RegistryValueConvert.TryToInt32(null, out value), "null");
        AssertTrue(!RegistryValueConvert.TryToInt32(uint.MaxValue, out value), "uint overflow");
        AssertTrue(!RegistryValueConvert.TryToInt32(long.MaxValue, out value), "long overflow");
        AssertTrue(!RegistryValueConvert.TryToInt32("   ", out value), "blank");
    }

    private static UpdateInstallScriptOptions SampleUpdateScriptOptions(string name)
    {
        string root = Path.Combine(Path.GetTempPath(), "wotbo-update-test");
        string target = Path.Combine(root, name);
        return new UpdateInstallScriptOptions
        {
            TargetPath = target,
            NewPath = Path.Combine(root, "new.exe"),
            ExpectedHash = new string('a', 64),
            ErrorPath = Path.Combine(root, "error.txt"),
            UpdateDir = root,
            ChangePath = Path.Combine(root, "change.txt"),
            HasChangeLog = true,
            ContextPath = string.Empty,
            ParentPid = 1234,
        };
    }

    private static void UpdateScriptWritesUtf8Bom()
    {
        string script = UpdateInstallScript.Build(SampleUpdateScriptOptions("WOTBO.exe")) + "\n# проверка";
        byte[] bytes = UpdateInstallScript.EncodeScript(script);
        AssertTrue(bytes.Length > 3, "script bytes present");
        AssertEqual((byte)0xEF, bytes[0], "bom byte 0");
        AssertEqual((byte)0xBB, bytes[1], "bom byte 1");
        AssertEqual((byte)0xBF, bytes[2], "bom byte 2");
        string text = new UTF8Encoding(false).GetString(bytes, 3, bytes.Length - 3);
        AssertTrue(text.Contains("# проверка"), "utf8 script survives bom encode");
    }

    private static void UpdateScriptStopsOnlyParentPid()
    {
        string script = UpdateInstallScript.Build(SampleUpdateScriptOptions("renamed-tool.exe"));
        AssertTrue(
            script.Contains("Stop-Process -Id $parentPid"),
            "stops only the old parent process by pid");
        AssertTrue(
            !script.Contains("Get-Process -Name"),
            "does not kill processes by image name");
        AssertTrue(
            !script.Contains("Stop-Process -Force -ErrorAction SilentlyContinue"),
            "no broad force-stop pipeline remains");
    }

    private static void UpdateScriptRestoresBackupOnlyWhenReady()
    {
        string script = UpdateInstallScript.Build(SampleUpdateScriptOptions("WOTBO.exe"));
        AssertTrue(script.Contains("$backupReady = $true"), "backup readiness tracked");
        AssertTrue(
            script.Contains("if ($backupReady -and (Test-Path -LiteralPath $backup))"),
            "catch restores only fresh backup");
        AssertTrue(
            script.Contains("Remove-Item -LiteralPath $backup -Force"),
            "stale backup removed before creating a fresh one");
        AssertTrue(
            !script.Contains("if (Test-Path -LiteralPath $backup) { Copy-Item -LiteralPath $backup -Destination $target"),
            "unconditional stale backup restore is gone");
    }

    private static void UpdateScriptUpdatesContextCopy()
    {
        var options = SampleUpdateScriptOptions("WOTBO.exe");
        options.ContextPath = Path.Combine(Path.GetTempPath(), "wotbo-context-test", "wotbo.exe");
        string script = UpdateInstallScript.Build(options);
        AssertTrue(script.Contains("$contextEnabled = $true"), "context copy enabled");
        AssertTrue(
            script.Contains("Copy-Item -LiteralPath $new -Destination $context"),
            "context copy receives new executable");
        AssertTrue(
            script.Contains("$contextBackupReady = $true"),
            "context backup readiness tracked");

        var same = SampleUpdateScriptOptions("WOTBO.exe");
        same.ContextPath = same.TargetPath;
        string sameScript = UpdateInstallScript.Build(same);
        AssertTrue(sameScript.Contains("$contextEnabled = $false"), "same target skips context copy");
    }

    private static void UpdateTempDirectoryAcceptsTrailingSeparator()
    {
        string tempRoot = Path.Combine(Path.GetTempPath(), "wotbo-update-test-root");
        string updateDir = Path.Combine(tempRoot, "wotbo-update-abc123");
        AssertTrue(
            UpdateInstallScript.IsUpdateTempDirectory(updateDir, tempRoot + Path.DirectorySeparatorChar),
            "trailing separator in temp root");
        AssertTrue(
            UpdateInstallScript.IsUpdateTempDirectory(updateDir, tempRoot),
            "temp root without trailing separator");
        AssertTrue(
            !UpdateInstallScript.IsUpdateTempDirectory(
                Path.Combine(tempRoot, "wotbo-beta-abc123"),
                tempRoot + Path.DirectorySeparatorChar),
            "other temp prefixes rejected");
    }

    private static void DefenderProgressTitles()
    {
        AssertEqual("Отключение Windows Defender", DefenderProgressText.WindowTitle("apply"), "apply title");
        AssertEqual("Восстановление Windows Defender", DefenderProgressText.WindowTitle("restore"), "restore title");
        AssertEqual("Безопасный режим: отключаем Windows Defender", DefenderProgressText.Heading("apply"), "apply heading");
        AssertEqual("Безопасный режим: восстанавливаем Windows Defender", DefenderProgressText.Heading("restore"), "restore heading");
        AssertEqual("Отключение завершено. Перезагрузка…", DefenderProgressText.Completed("apply"), "apply complete");
        AssertEqual("Восстановление завершено. Перезагрузка…", DefenderProgressText.Completed("restore"), "restore complete");
    }

    private static void DefenderProgressTranslatesApplySteps()
    {
        AssertEqual(
            "Переименовываем файлы защитника…",
            DefenderProgressText.TranslateLine("[16:12:03] renamed: C:\\Program Files\\Windows Defender", "apply"),
            "rename");
        AssertEqual(
            "Применяем политики реестра…",
            DefenderProgressText.TranslateLine("[16:12:04] policy: HKLM:\\SOFTWARE\\Policies\\Microsoft\\Windows Defender\\DisableAntiSpyware=1", "apply"),
            "policy");
        AssertEqual(
            "Отключаем брандмауэр Windows…",
            DefenderProgressText.TranslateLine("[16:12:05] firewall profiles disabled", "apply"),
            "firewall");
        AssertEqual(
            "Отключаем службы и драйверы защитника…",
            DefenderProgressText.TranslateLine("[16:12:06] disabled service: WinDefend", "apply"),
            "service");
    }

    private static void DefenderProgressTranslatesRestoreSteps()
    {
        AssertEqual(
            "Восстанавливаем реестр…",
            DefenderProgressText.TranslateLine("[16:16:29] registry value restored: HKLM\\SYSTEM\\CurrentControlSet\\Services\\WinDefend\\Start", "restore"),
            "registry");
        AssertEqual(
            "Восстанавливаем брандмауэр Windows…",
            DefenderProgressText.TranslateLine("[16:16:29] firewall profile restored: DomainProfile EnableFirewall=1", "restore"),
            "firewall");
        AssertEqual(
            "Возвращаем файлы защитника на место…",
            DefenderProgressText.TranslateLine("[16:16:26] restored path: C:\\Program Files\\Windows Defender", "restore"),
            "path");
        AssertEqual(
            "Включаем задачи защитника…",
            DefenderProgressText.TranslateLine("[16:16:29] task enable failed: Microsoft\\Windows\\Windows Defender\\Windows Defender Cleanup", "restore"),
            "task");
    }

    private static void DefenderProgressIgnoresExecNoise()
    {
        AssertTrue(
            DefenderProgressText.TranslateLine("[16:16:29] exec: reg.exe query HKLM\\SOFTWARE", "restore") == null,
            "unknown exec ignored");
        AssertTrue(
            DefenderProgressText.TranslateLine("[16:16:29]   The operation completed successfully.", "restore") == null,
            "command output ignored");
        AssertEqual(
            "Восстанавливаем реестр…",
            DefenderProgressText.TranslateLine("[16:16:29] exec: reg.exe import C:\\ProgramData\\oixro\\wotbo\\defender\\reg\\005.reg", "restore"),
            "reg import mapped");
        AssertEqual(
            "Включаем задачи защитника…",
            DefenderProgressText.TranslateLine("[16:16:29] exec: schtasks.exe /change /tn Microsoft\\Windows\\Windows Defender\\Windows Defender Cleanup /enable", "restore"),
            "task mapped");
        AssertEqual(
            "Восстанавливаем брандмауэр Windows…",
            DefenderProgressText.TranslateLine("[16:16:30] exec: netsh.exe advfirewall set domainprofile state on", "restore"),
            "netsh mapped");
    }

    private static void CheckBoxGlyphScalesWithUiScale()
    {
        AssertEqual(13, CheckBoxMetrics.GlyphSize(1.0f), "100% glyph");
        AssertEqual(14, CheckBoxMetrics.GlyphSize(1.1f), "110% glyph");
        AssertEqual(16, CheckBoxMetrics.GlyphSize(1.25f), "125% glyph");
        AssertEqual(20, CheckBoxMetrics.GlyphSize(1.5f), "150% glyph");
        AssertEqual(17, CheckBoxMetrics.TextOffset(1.0f), "100% text offset");
        AssertEqual(26, CheckBoxMetrics.TextOffset(1.5f), "150% text offset");
        AssertEqual(13, CheckBoxMetrics.GlyphSize(0.5f), "too small scale clamps to 100%");
    }

    private sealed class FakeNetwork : INetworkService
    {
        public bool Fail;

        public Func<string, string> TextProvider;

        public Func<string, string, ConditionalDownload> ConditionalProvider;

        public Exception ConditionalException;

        public int ConditionalCalls;

        public bool IsAvailable() { return !Fail; }

        public ConditionalDownload DownloadStringConditional(string url, string etag)
        {
            ConditionalCalls++;
            if (ConditionalException != null) throw ConditionalException;
            if (Fail) throw new InvalidOperationException("нет сети");
            if (ConditionalProvider != null) return ConditionalProvider(url, etag);
            if (url.IndexOf("api.github.com", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return new ConditionalDownload { Text = SampleRunsJson, ETag = "\"sample-etag\"" };
            }

            return new ConditionalDownload
            {
                Text = TextProvider != null ? TextProvider(url) : SampleChangelog,
            };
        }

        public string DownloadString(string url)
        {
            if (Fail) throw new InvalidOperationException("нет сети");
            if (url.IndexOf("api.github.com", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return SampleRunsJson;
            }

            if (TextProvider != null) return TextProvider(url);
            return SampleChangelog;
        }

        public void DownloadFile(string url, string path) { throw new NotSupportedException(); }

        public System.Threading.Tasks.Task DownloadFileAsync(string url, string path)
        {
            return System.Threading.Tasks.Task.FromResult(0);
        }
    }

    private static void SuperUserValidatesPeBytes()
    {
        AssertTrue(!SuperUserFile.IsValidExecutable(null), "null invalid");
        AssertTrue(!SuperUserFile.IsValidExecutable(new byte[0]), "empty invalid");
        AssertTrue(!SuperUserFile.IsValidExecutable(new byte[] { 1, 2, 3 }), "short invalid");
        AssertTrue(SuperUserFile.IsValidExecutable(new byte[] { 0x4D, 0x5A, 0, 0 }), "MZ valid");
        AssertTrue(!SuperUserFile.IsValidExecutable(new byte[] { 0x4D, 0x5B, 0, 0 }), "not MZ invalid");
    }

    private static void SuperUserRestoresMissingFile()
    {
        string dir = Path.Combine(Path.GetTempPath(), "wotbo-su-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(dir, "su.exe");
        byte[] embedded = new byte[] { 0x4D, 0x5A, 90, 0, 1, 2, 3 };
        var log = new NullAppLogger();
        try
        {
            string error;
            bool ok = SuperUserFile.EnsureFile(path, embedded, log, out error);
            AssertTrue(ok, "missing restored: " + error);
            AssertTrue(File.Exists(path), "file exists");
            AssertTrue(File.ReadAllBytes(path).SequenceEqual(embedded), "bytes equal");
            AssertTrue(string.IsNullOrEmpty(error), "no error");
        }
        finally
        {
            Cleanup(path);
        }
    }

    private static void SuperUserRepairsCorruptedFile()
    {
        string dir = Path.Combine(Path.GetTempPath(), "wotbo-su-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(dir, "su.exe");
        byte[] embedded = new byte[] { 0x4D, 0x5A, 90, 0, 4, 5, 6 };
        var log = new NullAppLogger();
        try
        {
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(path, new byte[] { 1, 2 });
            string error;
            bool ok = SuperUserFile.EnsureFile(path, embedded, log, out error);
            AssertTrue(ok, "corrupted repaired: " + error);
            AssertTrue(File.ReadAllBytes(path).SequenceEqual(embedded), "bytes replaced");
        }
        finally
        {
            Cleanup(path);
        }
    }

    private static void SuperUserKeepsValidFile()
    {
        string dir = Path.Combine(Path.GetTempPath(), "wotbo-su-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(dir, "su.exe");
        byte[] embedded = new byte[] { 0x4D, 0x5A, 90, 0, 7, 8, 9 };
        var log = new NullAppLogger();
        try
        {
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(path, embedded);
            DateTime stamp = new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);
            File.SetLastWriteTimeUtc(path, stamp);
            string error;
            bool ok = SuperUserFile.EnsureFile(path, embedded, log, out error);
            AssertTrue(ok, "valid kept: " + error);
            AssertEqual(stamp, File.GetLastWriteTimeUtc(path), "mtime unchanged");
        }
        finally
        {
            Cleanup(path);
        }
    }

    private static void BlueFoldersTargetMunExists()
    {
        string mun = @"C:\Windows\SystemResources\imageres.dll.mun";
        string dll = @"C:\Windows\System32\imageres.dll";
        AssertEqual(
            BlueFoldersTarget.Mun,
            BlueFoldersRecovery.ResolveTarget(mun, dll, false, 26300, p => p == mun),
            "mun target");
        AssertTrue(BlueFoldersRecovery.UsesMun(false, 26300), "win11 uses mun");
    }

    private static void BlueFoldersTargetMunBackup()
    {
        string mun = @"C:\Windows\SystemResources\imageres.dll.mun";
        string dll = @"C:\Windows\System32\imageres.dll";
        AssertEqual(
            BlueFoldersTarget.Mun,
            BlueFoldersRecovery.ResolveTarget(mun, dll, false, 26300, p => p == mun + "_bak"),
            "mun backup target");
        AssertTrue(
            BlueFoldersRecovery.HasRecoverableBackup(mun, p => p == mun + "_bak"),
            "mun backup recoverable");
    }

    private static void BlueFoldersModernNoFallback()
    {
        string mun = @"C:\Windows\SystemResources\imageres.dll.mun";
        string dll = @"C:\Windows\System32\imageres.dll";
        BlueFoldersTarget target = BlueFoldersRecovery.ResolveTarget(
            mun, dll, false, 26300, p => p == dll);
        AssertEqual(BlueFoldersTarget.Mun, target, "modern must choose mun");
        AssertTrue(target != BlueFoldersTarget.SystemDll, "never system32 on modern");
    }

    private static void BlueFoldersLegacyDllBackup()
    {
        string mun = @"C:\Windows\SystemResources\imageres.dll.mun";
        string dll = @"C:\Windows\System32\imageres.dll";
        AssertEqual(
            BlueFoldersTarget.SystemDll,
            BlueFoldersRecovery.ResolveTarget(mun, dll, false, 26300, p => p == dll + "_bak"),
            "legacy dll backup");
        AssertTrue(
            BlueFoldersRecovery.HasRecoverableBackup(dll, p => p == dll + "_bak"),
            "dll backup recoverable");
    }

    private static void BlueFoldersOldWindows()
    {
        string mun = @"C:\Windows\SystemResources\imageres.dll.mun";
        string dll = @"C:\Windows\System32\imageres.dll";
        AssertEqual(
            BlueFoldersTarget.SystemDll,
            BlueFoldersRecovery.ResolveTarget(mun, dll, true, 17763, p => p == dll),
            "old win10 system32");
        AssertEqual(
            BlueFoldersTarget.Mun,
            BlueFoldersRecovery.ResolveTarget(mun, dll, true, 19045, p => false),
            "win10 1903+ uses mun");
        AssertTrue(!BlueFoldersRecovery.UsesMun(true, 17763), "17763 uses dll");
        AssertTrue(BlueFoldersRecovery.UsesMun(true, 19045), "19045 uses mun");
    }

    private static void SingleInstanceFiltersProcesses()
    {
        var processes = new List<ProcessSnapshot>
        {
            new ProcessSnapshot { Id = 10, ProcessName = "WOTBO", MainWindowTitle = "WOTBO", CommandLine = "WOTBO.exe" },
            new ProcessSnapshot { Id = 11, ProcessName = "WOTBO", MainWindowTitle = "WOTBO", CommandLine = "WOTBO.exe" },
            new ProcessSnapshot { Id = 12, ProcessName = "WOTBO", MainWindowTitle = LogViewerArguments.WindowTitle, CommandLine = "WOTBO.exe --log-viewer" },
            new ProcessSnapshot { Id = 13, ProcessName = "notepad", MainWindowTitle = "x", CommandLine = "notepad.exe" },
            new ProcessSnapshot { Id = 14, ProcessName = "wotbo", MainWindowTitle = LogViewerArguments.WindowTitle, CommandLine = "WOTBO.exe" },
        };

        int[] pids = SingleInstanceCoordinator.OtherInstancePids(10, processes);
        AssertEqual(1, pids.Length, "only the other main instance");
        AssertEqual(11, pids[0], "other instance pid");
    }

    private static void TwoLoggersDoNotInterleaveLines()
    {
        string dir = Path.Combine(Path.GetTempPath(), "wotbo-log-race-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(dir, "wotbo.log");
        try
        {
            Directory.CreateDirectory(dir);
            var first = new AppLogger(path);
            var second = new AppLogger(path);
            var writer1 = System.Threading.Tasks.Task.Run(delegate
            {
                for (int i = 0; i < 200; i++) first.Info("Test", "writer1-" + i);
            });
            var writer2 = System.Threading.Tasks.Task.Run(delegate
            {
                for (int i = 0; i < 200; i++) second.Info("Test", "writer2-" + i);
            });
            System.Threading.Tasks.Task.WaitAll(writer1, writer2);

            string[] lines = File.ReadAllLines(path);
            AssertEqual(400, lines.Length, "all lines written");
            for (int i = 0; i < lines.Length; i++)
            {
                AssertTrue(
                    System.Text.RegularExpressions.Regex.IsMatch(
                        lines[i],
                        @"^\d{4}-\d\d-\d\d \d\d:\d\d:\d\d\.\d{4} - \[INFO \] \[Test\] writer[12]-\d+$"),
                    "line " + i + " is intact: " + lines[i]);
            }
        }
        finally
        {
            Cleanup(path);
        }
    }

    private static void QuietProcessRunDoesNotWarn()
    {
        string file = Environment.OSVersion.Platform == PlatformID.Win32NT ? "cmd.exe" : "/bin/sh";
        string arguments = Environment.OSVersion.Platform == PlatformID.Win32NT ? "/c exit 7" : "-c \"exit 7\"";

        var normalLog = new CountingLogger();
        var normal = new ProcessService(normalLog);
        ProcessOutput normalResult = normal.RunAsync(file, arguments, 5000, Encoding.UTF8).GetAwaiter().GetResult();
        AssertEqual(7, normalResult.ExitCode, "normal exit code");
        AssertTrue(normalLog.Warns > 0, "normal nonzero exit warns");

        var quietLog = new CountingLogger();
        var quiet = new ProcessService(quietLog);
        ProcessOutput quietResult = quiet.RunAsyncQuiet(file, arguments, 5000, Encoding.UTF8).GetAwaiter().GetResult();
        AssertEqual(7, quietResult.ExitCode, "quiet exit code");
        AssertEqual(0, quietLog.Warns, "quiet nonzero exit has no WARN");
        AssertEqual(0, quietLog.Errors, "quiet nonzero exit has no ERROR");

        string output = quiet.ReadOutputQuietAsync(file, arguments, 5000).GetAwaiter().GetResult();
        AssertEqual(0, quietLog.Warns, "quiet read has no WARN");
        AssertTrue(output != null, "quiet read returns text");
    }

    private sealed class CountingLogger : IAppLogger
    {
        public int Warns;
        public int Errors;
        public string FilePath { get { return string.Empty; } }
        public LogLevel MinimumLevel { get; set; }
        public void Write(string message) { }
        public void Write(LogLevel level, string category, string message) { }
        public void Trace(string category, string message) { }
        public void Debug(string category, string message) { }
        public void Info(string category, string message) { }
        public void Warn(string category, string message) { Warns++; }
        public void Error(string category, string message, Exception exception = null) { Errors++; }
    }

    private static void BlueFoldersSwapIsSingleCommand()
    {
        string target = @"C:\Windows\SystemResources\imageres.dll.mun";
        string backup = target + "_bak";
        string staged = target + ".wotbo_new";
        string command = BlueFoldersRecovery.BuildSwapCommand(target, backup, staged);
        AssertTrue(command.Contains("ren \"" + target + "\""), "renames original");
        AssertTrue(command.Contains("move /y"), "moves staged into place");
        AssertTrue(command.IndexOf("ren ", StringComparison.Ordinal) < command.IndexOf("move /y", StringComparison.Ordinal), "rename before move");
        AssertTrue(command.Contains("if exist \"" + backup + "\""), "moves only after backup exists");
    }

    private static void BlueFoldersRestoreIsSingleCommand()
    {
        string target = @"C:\Windows\SystemResources\imageres.dll.mun";
        string backup = target + "_bak";
        string command = BlueFoldersRecovery.BuildRestoreCommand(target, backup);
        AssertTrue(command.Contains("del /f /q"), "deletes substituted file");
        AssertTrue(command.Contains("if not exist"), "renames back only after delete");
        AssertTrue(command.Contains("ren \"" + backup + "\""), "restores backup");
        AssertTrue(command.IndexOf("del /f /q", StringComparison.Ordinal) < command.IndexOf("ren \"" + backup, StringComparison.Ordinal), "delete before rename");
    }

    private static void RegistryValueCodecEncodesDword()
    {
        AssertEqual(4u, RegistryValueCodec.TypeFromKind(RegistryValueKind.DWord), "dword type");
        AssertTrue(new byte[] { 0x04, 0x03, 0x02, 0x01 }.SequenceEqual(
            RegistryValueCodec.Encode(RegistryValueKind.DWord, 0x01020304)), "dword bytes");
    }

    private static void RegistryValueCodecEncodesQword()
    {
        AssertEqual(11u, RegistryValueCodec.TypeFromKind(RegistryValueKind.QWord), "qword type");
        AssertTrue(new byte[] { 8, 7, 6, 5, 4, 3, 2, 1 }.SequenceEqual(
            RegistryValueCodec.Encode(RegistryValueKind.QWord, 0x0102030405060708L)), "qword bytes");
    }

    private static void RegistryValueCodecEncodesStrings()
    {
        AssertEqual(1u, RegistryValueCodec.TypeFromKind(RegistryValueKind.String), "sz type");
        AssertEqual(2u, RegistryValueCodec.TypeFromKind(RegistryValueKind.ExpandString), "expand type");
        AssertEqual(0u, RegistryValueCodec.TypeFromKind(RegistryValueKind.Unknown), "unknown type");
        AssertTrue(new byte[] { 0x41, 0, 0, 0 }.SequenceEqual(RegistryValueCodec.EncodeString("A")), "string bytes");
        AssertTrue(RegistryValueCodec.Encode(RegistryValueKind.ExpandString, "%A%").SequenceEqual(
            RegistryValueCodec.EncodeString("%A%")), "expand bytes");
        AssertTrue(RegistryValueCodec.Encode(RegistryValueKind.String, null).SequenceEqual(
            new byte[] { 0, 0 }), "null string");
        AssertTrue(RegistryValueCodec.Encode(RegistryValueKind.Binary, new byte[] { 1, 2 }).SequenceEqual(
            new byte[] { 1, 2 }), "binary bytes");
    }

    private static void RegistryValueCodecEncodesMultiString()
    {
        byte[] expected = new byte[] { 0x41, 0, 0, 0, 0x42, 0, 0, 0, 0, 0 };
        AssertEqual(7u, RegistryValueCodec.TypeFromKind(RegistryValueKind.MultiString), "multi type");
        AssertTrue(expected.SequenceEqual(
            RegistryValueCodec.Encode(RegistryValueKind.MultiString, new[] { "A", "B" })), "multi bytes");
        AssertTrue(RegistryValueCodec.Encode(RegistryValueKind.MultiString, new string[0]).SequenceEqual(
            new byte[] { 0, 0 }), "empty multi bytes");
    }

    private static void RegFileParserParsesSectionsAndValues()
    {
        string text =
            "Windows Registry Editor Version 5.00\r\n" +
            "\r\n" +
            "; comment\r\n" +
            "[HKEY_LOCAL_MACHINE\\Software\\Test]\r\n" +
            "@=\"def\"\r\n" +
            "\"Na\\\"me\"=\"a\\\"b\\\\c\"\r\n" +
            "\"Dw\"=dword:0000002a\r\n" +
            "\"Bin\"=hex:01,02,ff\r\n" +
            "\"Gone\"=-\r\n" +
            "[HKEY_LOCAL_MACHINE\\Software\\Empty]\r\n" +
            "[-HKEY_CURRENT_USER\\Old]\r\n";
        RegFileDocument doc = RegFileParser.Parse(text, "test.reg");
        AssertEqual(3, doc.Sections.Count, "sections");
        RegSection test = doc.Sections[0];
        AssertEqual(@"HKEY_LOCAL_MACHINE\Software\Test", test.KeyPath, "key path");
        AssertTrue(!test.Delete, "not delete section");
        AssertEqual(5, test.Values.Count, "values");
        AssertEqual("", test.Values[0].Name, "default name");
        AssertTrue(RegistryValueCodec.EncodeString("def").SequenceEqual(test.Values[0].Data), "default data");
        AssertEqual("Na\"me", test.Values[1].Name, "escaped name");
        AssertTrue(RegistryValueCodec.EncodeString("a\"b\\c").SequenceEqual(test.Values[1].Data), "escaped string");
        AssertEqual(4u, test.Values[2].Type, "dword type");
        AssertTrue(new byte[] { 0x2a, 0, 0, 0 }.SequenceEqual(test.Values[2].Data), "dword data");
        AssertEqual(3u, test.Values[3].Type, "binary type");
        AssertTrue(new byte[] { 1, 2, 0xff }.SequenceEqual(test.Values[3].Data), "binary data");
        AssertTrue(test.Values[4].Delete, "delete value");
        AssertEqual(0, doc.Sections[1].Values.Count, "empty section");
        AssertTrue(doc.Sections[2].Delete, "delete section");
        AssertEqual(@"HKEY_CURRENT_USER\Old", doc.Sections[2].KeyPath, "delete key path");
    }

    private static void RegFileParserParsesUtf16AndContinuation()
    {
        string text =
            "REGEDIT4\r\n\r\n" +
            "[HKEY_CURRENT_USER\\Software\\Bom]\r\n" +
            "\"Long\"=hex:01,02,\\\r\n" +
            "  03,04\r\n";
        byte[] preamble = new UnicodeEncoding(false, true).GetPreamble();
        byte[] body = Encoding.Unicode.GetBytes(text);
        byte[] bytes = new byte[preamble.Length + body.Length];
        Buffer.BlockCopy(preamble, 0, bytes, 0, preamble.Length);
        Buffer.BlockCopy(body, 0, bytes, preamble.Length, body.Length);
        RegFileDocument doc = RegFileParser.Parse(bytes, "utf16.reg");
        AssertEqual(1, doc.Sections.Count, "sections");
        AssertEqual(1, doc.Sections[0].Values.Count, "values");
        AssertTrue(new byte[] { 1, 2, 3, 4 }.SequenceEqual(doc.Sections[0].Values[0].Data), "continued data");
    }

    private static void RegFileParserPreservesHexTypes()
    {
        string text =
            "Windows Registry Editor Version 5.00\r\n" +
            "[HKLM\\Software\\Types]\r\n" +
            "\"Expand\"=hex(2):25,00,41,00,25,00,00,00\r\n" +
            "\"Multi\"=hex(7):41,00,00,00,42,00,00,00,00,00\r\n" +
            "\"Qword\"=hex(b):08,07,06,05,04,03,02,01\r\n" +
            "\"Big\"=hex(4):01,02,03,04\r\n" +
            "\"Res\"=hex(a):01,02\r\n";
        RegFileDocument doc = RegFileParser.Parse(text);
        RegSection section = doc.Sections[0];
        AssertEqual(@"HKEY_LOCAL_MACHINE\Software\Types", section.KeyPath, "normalized root");
        AssertEqual(2u, section.Values[0].Type, "expand type");
        AssertEqual(7u, section.Values[1].Type, "multi type");
        AssertEqual(11u, section.Values[2].Type, "qword type");
        AssertEqual(4u, section.Values[3].Type, "big dword type");
        AssertEqual(10u, section.Values[4].Type, "resource type");
        AssertTrue(new byte[] { 1, 2, 3, 4 }.SequenceEqual(section.Values[3].Data), "big dword raw bytes");
    }

    private static void RegFileParserRejectsMalformedWithLine()
    {
        string text =
            "Windows Registry Editor Version 5.00\r\n" +
            "\r\n" +
            "[HKEY_CURRENT_USER\\X]\r\n" +
            "\"Bad\"=wat\r\n";
        bool threw = false;
        int line = 0;
        try
        {
            RegFileParser.Parse(text, "bad.reg");
        }
        catch (RegFileParseException ex)
        {
            threw = true;
            line = ex.LineNumber;
        }

        AssertTrue(threw, "malformed threw");
        AssertEqual(4, line, "line number");
    }

    private static void RegFileParserClassifiesCurrentUserKeys()
    {
        AssertEqual(@"HKEY_LOCAL_MACHINE\A", RegFileParser.NormalizeRoot(@"HKLM\A"), "hklm normalize");
        AssertEqual(@"HKEY_CURRENT_USER\A", RegFileParser.NormalizeRoot(@"HKCU\A"), "hkcu normalize");
        AssertTrue(RegFileParser.IsCurrentUserKey(@"HKCU\A"), "hkcu");
        AssertTrue(RegFileParser.IsCurrentUserKey(@"HKEY_CURRENT_USER\A"), "hkcu long");
        AssertTrue(!RegFileParser.IsCurrentUserKey(@"HKLM\A"), "hklm not current user");
        AssertTrue(!RegFileParser.IsCurrentUserKey(@"HKEY_CLASSES_ROOT\A"), "hkcr not current user");
    }

    private static void Cleanup(string path)
    {
        try
        {
            string dir = Path.GetDirectoryName(path);
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
        catch
        {
        }
    }
}
