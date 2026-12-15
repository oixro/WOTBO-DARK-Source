# Log Viewer Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Replace the external PowerShell log tail on F12 with an in-app, live, filterable and color-coded WOTBO log window.

**Architecture:** Pure log parsing, filtering and tailing live in `Services/Logging` and are covered by a small console test project. A virtual, owner-drawn `LogListView` renders rows with wrapping, colors, selection and a dark scrollbar. `LogViewerForm` hosts filters, search, copy, follow state and a 350 ms poll timer; `MainForm` opens one owned instance on F12.

**Tech Stack:** C# 7.3, WinForms, .NET Framework 4.8, .NET 11 console test harness (no external packages).

**Spec:** Approved in conversation on 2026-12-15 (F12 in-app log viewer).

## Global Constraints

- Public `main` is not touched; beta 2.34.2 stays on its current version.
- Log window is non-modal, one instance, opens/focuses on F12, closes on Esc and with the main window.
- Fixed width, vertical resize only; dark WOTBO style; Russian UI.
- Newest entries at the bottom; follow is paused when the user scrolls up and resumes at the bottom.
- Level colors: ERROR red, WARN amber, INFO blue, DEBUG gray, TRACE dim, plain LOG neutral.
- Filters by level are multi-select; chronological order is never changed.
- Do not lose full multiline errors and stack traces; copy returns original log lines.
- Build must finish with 0 warnings and 0 errors.

## Tasks

### Task 1: Log model, parser, filter, rows and wrapper

**Files:** Create `Services/Logging/LogEntry.cs`, `LogStore.cs`, `LogFilter.cs`, `LogRow.cs`, `LogMessageWrapper.cs`; create tests in `tests/LogViewer.Tests/`.

- [ ] Write failing tests for parsing leveled/plain lines, merging prefixed and unprefixed continuations, level/search filters, counts, date headers and message wrapping.
- [ ] Run the test harness and confirm the tests fail because the types do not exist.
- [ ] Implement the model and pure logic with C# 7.3-compatible code.
- [ ] Run all tests green and commit.

### Task 2: Incremental tail reader

**Files:** Create `Services/Logging/LogTailReader.cs`; add tests.

- [ ] Write failing tests for initial load with BOM, appended lines, partial lines, split UTF-8 bytes, unchanged file, truncation reset and delete/recreate reset.
- [ ] Confirm RED, implement `LogTailReader` with a stateful UTF-8 decoder, byte offset, pending line buffer and reset detection, confirm GREEN.

### Task 3: Custom log list control

**Files:** Create `UI/LogListView.cs`.

- [ ] Implement owner-drawn virtual rows with date headers, fixed columns, wrapped message, level colors, selection, hover, copy data access, keyboard navigation, mouse wheel, dark scrollbar thumb drag and auto-follow events.
- [ ] No WOTBO build warnings; verify visually on the VM.

### Task 4: Log window and F12 integration

**Files:** Create `UI/LogViewerForm.cs`; modify `MainForm.cs`, `Project.csproj`.

- [ ] Build the dark non-modal window: title bar with close, level chips with live counts, debounced search, copy button, status bar, "К последним" button.
- [ ] Poll `LogTailReader` every 350 ms; append visible rows incrementally; keep full rebuilds for filter changes and merged continuations.
- [ ] Replace the F12 `Process.Start(powershell ...)` handler with a single owned `LogViewerForm`.
- [ ] Update `CHANGELOG.md` and `docs/LOGGING.md`.

### Task 5: Verification

- [ ] Run `dotnet run --project tests/LogViewer.Tests -c Release`, expected all tests pass.
- [ ] Remote build Release|x64, expected 0 warnings, 0 errors; copy exe to VM desktop.
- [ ] Verify on VM: F12 opens window, newest lines visible, live append, filters/counts, search, copy, scroll-up pause + "К последним", Esc close, F12 refocus, dark scrollbar, reopen after close.
- [ ] Close plan workspace and report commit + SHA-256.
