# Ladder Simulator: Drag and Drop (Spec)

## 1. Goal
A lightweight desktop app (instead of TIA Portal + PLCSIM) to practise ladder logic. The user drags contacts, coils and timers onto rungs, flips inputs by clicking, and watches the logic run live.

**Who uses it:** the author and classmates. The school has only one working PLC station, so everyone else tests their logic in this app first and only uses the real station for a final check. It must therefore run on any classmate's Windows PC with no setup (see section 14).

Not a goal: matching Siemens exactly, real hardware, networking, HMI.

## 2. Tech choice
- **C# .NET 10, WinForms**, with one custom-painted control (`LadderCanvas`) using GDI+ (`OnPaint`).
- Standard controls: `MenuStrip`, `ToolStrip` (Run, Stop, Reset, Save, Open), `ListBox` toolbox, `DataGridView` tag table, `System.Windows.Forms.Timer` for the scan loop.
- Save format: JSON (`System.Text.Json`).

## 3. Window layout
| Area | Contents |
|---|---|
| Menu bar | File (New, Open, Open sample, Save, Export PNG), Edit (Undo, Redo), Help (About) |
| Top toolbar | New, Open, Save, Run/Stop, Pause, Step (one scan), Reset, scan time (ms), speed (1x, 1/2, 1/4, 1/10) |
| Why is this off? | Click a coil: the cells blocking its power are ringed in orange and named in the status bar |
| Move rungs | Drag a rung by its title line; a blue line shows where it will land |
| Zoom | Ctrl + mouse wheel, 50% to 200%; the toolbar button shows the level and resets it, as does Ctrl+0 |
| Tag descriptions | Optional text per tag, edited in the tag table, shown on hover; saved as `description` |
| Autosave | Unsaved changes are copied to `%LOCALAPPDATA%\LadderSim\autosave.ladder.json`; offered back after a crash, deleted on save or normal close |
| Element bar (under the toolbar) | Icons to drag: NO contact, NC contact, coil, TON, CTU, branch, wire |
| Centre | `LadderCanvas`: all rungs, scrollable. "Add rung" and "Delete rung" buttons below it |
| Right | Lamp display (inputs, memory, outputs), tag table (name, type, initial value, value) and a watch list |
| Bottom | Messages (errors, warnings) |

**Reset** sets every tag to its initial value and clears all timer and counter state (`ET`, `CV`, `Q`, `LastCu`).

## 4. Elements
| Element | Behaviour |
|---|---|
| NO contact `-| |-` | passes power if its bit is 1 |
| NC contact `-|/|-` | passes power if its bit is 0 |
| Edge contacts `-|P|-` `-|N|-` | pass power for one scan when the bit turns on (P) or off (N) |
| Coil `-( )-` | writes the incoming power state to its bit every scan |
| Set / Reset coil `-(S)-` `-(R)-` | while powered, switches its bit on / off; otherwise leaves it. One tag may have several. Mixing with a normal coil is an error |
| TON timer | IN, PT (ms). Q = 1 after IN has been on for PT. ET counts up. Resets when IN goes off |
| TOF timer | Q on with IN, and stays on for PT after IN goes off |
| TP timer | a rising IN gives Q for exactly PT |
| CTU counter | Inputs CU (count up) and R (reset), preset PV. Adds 1 to CV on each **rising edge** of CU (off to on). Q = 1 when CV >= PV. R = 1 sets CV back to 0 |
| CTD counter | Inputs CD (count down) and LD (load). LD = 1 sets CV to PV. Each rising edge of CD takes 1 off, stopping at 0. Q = 1 when CV <= 0 |
| Compare | passes power when `C1.CV` or `T1.ET` compares true (`>=` `>` `==` `!=` `<=` `<`) with a number. Saved as `"op"` and `"value"` |
| Branch | parallel path: opens below an element and closes back on the rung |

Optional later: CTD/CTUD counters, set/reset coils, edge contacts (P/N), compare blocks.

## 5. Tags
- A tag has a **name**, **type** (Input, Memory, Output), **initial value** (0/1) and **value** (0/1).
- Click an input in the tag table or on a contact to toggle it. Every input is a toggle.
- Two inputs can be paired as **opposites** (for example cylinder extended and retracted). Turning one on turns the other off. Both may be off. Saved in JSON as `"opposite": "<tag name>"`.
- A tag can be renamed (right-click in the tag table, or F2). Every contact, coil and cylinder using it updates.
- Every contact or coil must have a tag. The tag is picked from a dropdown or typed, and unknown names are created automatically as Memory.
- Each timer has an instance name (for example `T1`). It exposes `T1.Q` and `T1.ET`.
- Each counter has an instance name (for example `C1`). It exposes `C1.Q` and `C1.CV` (the current count). The tag table shows `CV` as a number.

## 6. Editing (drag and drop)
1. Drag an element from the toolbox onto a rung. Valid drop cells highlight green.
2. Drop on a wire to insert in series. Drop on the ghost row below an element to start a parallel branch.
3. Double-click an element to pick its tag. Delete removes the selected element.
4. Drag an element to move it. Ctrl+drag copies it.
5. "Add rung" and "Delete rung" buttons. Rungs are numbered like TIA networks.
6. Undo/Redo (store a JSON snapshot per edit).
7. Ctrl+C / Ctrl+V copies the selected rung. Copied timers and counters get new names.

## 7. Data model
- A rung is a grid of cells (row, column), at most 8 rows by 10 columns. Each cell holds an element, a wire, or nothing. An empty cell does not conduct.
- The left rail feeds the left edge of column 0 in every row.
- `LinkUp` is a vertical link at the **right edge** of a cell, joining it to the same point in the row above. It marks where a branch opens or closes. An empty cell may carry a link.
- A coil must be the last element in its row.
- Rungs run top to bottom, as in a real scan.

**Timer and counter wiring:**
- A **TON** takes one cell. IN is the power arriving from the left. Its Q is the power leaving to the right.
- A **CTU** takes two rows in the same column. The cell holds the block on its top row, where CU arrives from the left. R arrives from the left on the row directly below, and that cell in the block's column is reserved. Q is the power leaving to the right on the top row.
- Contacts elsewhere can also read `T1.Q` or `C1.Q` by name.

```csharp
enum ElType  { None, NO, NC, Coil, TON, CTU, Wire }
enum TagType { Input, Memory, Output }
class Cell    { ElType Type; string Tag; int PtMs; int Pv; bool LinkUp; }
class TimerState { string Name; int EtMs; bool Q; }
class Counter { string Name; int Cv; bool LastCu; bool Q; }
class Rung    { Cell[,] Grid; string Comment; }
class Tag     { string Name; TagType Type; int Init; bool Value; }
class Project { List<Rung> Rungs; List<Tag> Tags; }
```

For a timer or counter cell, `Tag` holds the instance name. `TimerState` and `Counter` are runtime state and are not saved.

## 8. Scan engine (the most important part)
Run every 50 ms (configurable):
1. Read inputs (the tag table already holds them).
2. For each rung, from top to bottom:
   - Compute power flow from the left rail across the grid. Repeat until nothing changes, so branches that join from below also resolve.
   - Power flows **left to right only** through elements and wires. Vertical links carry it both up and down.
   - A contact passes power only if its bit condition is true.
   - A coil assigns the power at its position to its tag.
   - A timer updates its elapsed time using the real scan time, then sets `Q`.
   - A counter checks its power flow at **CU** and **R** (see section 7). If R is on, `CV = 0`. Otherwise, if CU is on now and was off last scan (`LastCu`), add 1 to `CV`. Always store `LastCu = CU` at the end. Then `Q = CV >= PV`.
3. Rungs see changes made by earlier rungs in the same scan. Later rungs overwrite earlier ones (like a real PLC).
4. Repaint: contacts and wires with power turn green, others grey.

**Validation rules (show in the Messages panel):**
- **Duplicate coil.** A tag used as a coil in two places is an error (this was the main mistake in Experiment 3).
- **Duplicate instance name.** Two timers or counters with the same name is an error.
- A coil or contact without a tag is an error.
- A timer without a PT value is an error.
- A counter without a PV value, or with PV below 1, is an error.
- A counter must have its R input connected, or it can never be reset (show a warning).

## 9. Useful extras
- **Auto cylinder.** A cylinder has a valve type (single solenoid with spring return, double solenoid, or 5/3 centre closed), output tags, two sensor tags (retracted, extended) and a travel time. The sensors move by themselves. A fourth type, **solenoid only**, has one output and no sensors, and just shows ON or OFF. Saved in JSON under `"cylinders"`.
- **Step highlight.** Show which memory bit (S1, S2, …) is currently on in a status strip.
- **Initial values.** The tag table has an "initial value" column applied on Reset.
- **Timing chart.** A window graphing inputs and outputs over the last 30 seconds, with Export PNG.
- **Export to text.** Dump the rungs as boolean lines (`S2 = ((S1 & T1.Q) | S2) & !S3`) for use in documentation.

## 10. Save format (JSON)
Timer cells store their preset in `pt` (ms), counter cells in `pv`.

```json
{
  "tags": [
    { "name": "START_PB", "type": "Input", "init": 0 },
    { "name": "STOP_PB", "type": "Input", "init": 0 },
    { "name": "START_LATCH", "type": "Memory", "init": 0 },
    { "name": "PART_SENSOR", "type": "Input", "init": 0 },
    { "name": "RESET_PB", "type": "Input", "init": 0 }
  ],
  "rungs": [
    { "comment": "Network 1: start/stop latch",
      "cells": [
        { "r": 0, "c": 0, "type": "NO", "tag": "START_PB" },
        { "r": 0, "c": 1, "type": "NC", "tag": "STOP_PB" },
        { "r": 0, "c": 2, "type": "Coil", "tag": "START_LATCH" },
        { "r": 1, "c": 0, "type": "NO", "tag": "START_LATCH", "linkUp": true }
      ] },
    { "comment": "Network 2: count parts",
      "cells": [
        { "r": 0, "c": 0, "type": "NO", "tag": "PART_SENSOR" },
        { "r": 0, "c": 1, "type": "CTU", "tag": "C1", "pv": 5 },
        { "r": 1, "c": 0, "type": "NO", "tag": "RESET_PB" }
      ] },
    { "comment": "Network 3: delay after latch",
      "cells": [
        { "r": 0, "c": 0, "type": "NO", "tag": "START_LATCH" },
        { "r": 0, "c": 1, "type": "TON", "tag": "T1", "pt": 2000 }
      ] }
  ]
}
```

## 11. Test cases (must pass before calling it done)
1. **Latch.** A START_PB pulse turns START_LATCH on and it stays on. Turning STOP_PB on clears it (the rung uses an NC contact on STOP_PB).
2. **TON.** The coil comes on only after PT with IN held. Dropping IN resets ET to 0.
3. **Holding and cancelling.** Chain S1 → S2 → S3. Each step turns on the next and cancels the previous, so only one is on at a time.
4. **Duplicate coil** shows an error and refuses to run.
5. **Counter.** With PV = 3, pulse CU three times (off, on, off, on...). `C1.Q` turns on at the third rising edge, not before. Holding CU on counts only once. Turning R on sets `CV` to 0 and `Q` off. A count beyond PV keeps rising (do not stop at PV).
6. **Pusher sequence** (optional real-world example, from Experiment 3; does not block "done"):
   - `S1 = ((S0 & START_LATCH & RETR_CYL & RETR_PUSH) | (S4 & RETR_CYL & !EXT_PUSH) | (S7 & T5.Q & RETR_PUSH) | S1) & !S2 & START_LATCH`
   - `MAGNET = S1 | S2 | S6 | S7`, `FEED_CYLINDER = S2 | S3 | S5 | S6`
   - Run phase 1 for a few cycles, then set EXT_PUSH to get into phase 2, then back via RETR_PUSH.
   - The full ladder is the sample `6 Experiment 3 pusher.ladder.json`, built from the written procedure. Expected steps: S1 to S4 repeating; with EXT_PUSH on, S5 to S7 repeating; with RETR_PUSH on, back to S1. All delays 1.5 s.

## 12. Build order (see section 13 for file names, section 14 for sharing)
1. Data model, JSON load/save, and the scan engine as a console test (no UI). Pass tests 1 to 5.
2. Read-only drawing of a loaded project in `LadderCanvas`, with live green/grey power.
3. Tag table and clicking inputs.
4. Drag and drop editing (toolbox, series, branches, delete).
5. Validation messages, Undo/Redo, extras. Add test 6 if its equations are available.
6. Sample projects and Export PNG (section 14).
7. Publish a single-file build and test it on a PC that has no Visual Studio.

Do step 1 first. If the scan engine is right, everything else is drawing and editing.

## 13. Project structure
Solution `LightweightPlcLadderSim` (.NET 10, Windows Forms), with a second project for tests.

```
LightweightPlcLadderSim/
  LightweightPlcLadderSim.sln
  LightweightPlcLadderSim/          (the WinForms app)
    Model.cs          Tag, Cell, Rung, TimerState, Counter, Project, ElType, TagType.  No UI code.
    Engine.cs         Scan loop logic: power flow, timers, counters, duplicate-coil check.
                      No UI code, no WinForms references, so it can be tested alone.
    ProjectIO.cs      Save and load the JSON format (System.Text.Json).
    LadderCanvas.cs   Custom control: drawing (OnPaint), hit testing, drag and drop.
    MainForm.cs       Menu, toolbar, toolbox, tag table, messages panel, scan Timer.
    Program.cs        Entry point.
    Samples/          Example .ladder.json files (see section 14).
  LightweightPlcLadderSim.Tests/     (xUnit)
    EngineTests.cs    Test cases 1 to 5 from section 11 (6 is optional).
```

Rules:
- `Engine.cs` and `Model.cs` must not reference `System.Windows.Forms`. That keeps them testable and reusable.
- Only `LadderCanvas.cs` (ladder) and `IoPanel.cs` (lamps) draw. `MainForm.cs` talks to the engine, never the other way round.
- The save file extension is `.ladder.json` (plain JSON, easy to share and inspect).

## 14. Sharing with classmates
The goal is that a classmate unzips a folder and double-clicks the exe.

Set `<AssemblyName>LadderSim</AssemblyName>` in the `.csproj`, so the exe is called `LadderSim.exe`.

**Publish settings** (Release build, from the project folder):
```
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
```
- This gives one `.exe` that needs no .NET install. Expect around 100 to 160 MB. Do not turn on trimming (it is not supported for WinForms).
- Smaller option: `--self-contained false`. The exe is tiny, but each classmate must install the **.NET 10 Desktop Runtime**. Offer this only if file size is a problem.
- The exe is unsigned, so Windows SmartScreen may warn ("Windows protected your PC"). The README must say: click **More info**, then **Run anyway**.

**What goes in the shared zip:**
- `LadderSim.exe`
- `Samples/` folder: the pusher mechanism (Experiment 3), the stamping press, counted repeat, magnet lift, two cylinders in order, and alternating cylinders (the practice problems), each as a `.ladder.json`.
- `README.txt`: how to open a sample, how to run it, the SmartScreen note, and the contact for bugs.

**Features that help for school use:**
- **Export PNG** of all rungs (File menu), so a classmate can paste ladder diagrams into the experiment report.
- **File > Open sample** that lists the Samples folder.
- Show the app version in the title bar (for example `v0.1`), so bug reports say which build.
- Load and save must never crash on a bad file: show a message in the Messages panel instead.
- No install, no admin rights, no internet, no registry. Settings (if any) live next to the exe.

**Do not:**
- Claim it behaves exactly like a Siemens S7. Add a line in the README and the About box: "Practice tool. Final check on the real station."
- Include Siemens software, TIA project files or anything copyrighted in the zip.


## 15. Installer with Inno Setup (optional, instead of sending a zip)
Inno Setup does not compile the C# app. First build it with `dotnet publish` (section 14), then Inno Setup packs the result into one `Setup.exe`.

Setup in the project:
- Put the installer script in the repo as `installer/LadderSim.iss`.
- Publish to `installer/publish/` (add `-o <path to installer/publish>` to the publish command), and copy `Samples/` and `README.txt` there too.

Starting script:
```ini
[Setup]
AppName=Lightweight PLC Ladder Sim
AppVersion=0.1
DefaultDirName={autopf}\LadderSim
DefaultGroupName=Ladder Sim
OutputBaseFilename=LadderSim-Setup-0.1
OutputDir=output
Compression=lzma2
SolidCompression=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; Flags: unchecked

[Files]
Source: "publish\LadderSim.exe"; DestDir: "{app}"
Source: "publish\Samples\*"; DestDir: "{app}\Samples"; Flags: recursesubdirs
Source: "publish\README.txt"; DestDir: "{app}"; Flags: isreadme

[Icons]
Name: "{group}\Ladder Sim"; Filename: "{app}\LadderSim.exe"
Name: "{autodesktop}\Ladder Sim"; Filename: "{app}\LadderSim.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\LadderSim.exe"; Description: "Launch Ladder Sim"; Flags: nowait postinstall skipifsilent
```

Notes:
- `PrivilegesRequired=lowest` means no admin rights are needed (important on school PCs). The app installs into the user's own Programs folder.
- `lzma2` compression usually shrinks a self-contained exe to roughly half its size.
- The installer is also unsigned, so SmartScreen may still warn. Keep the README note from section 14.
- Keep the version number in the `.iss` file in step with the app version shown in the title bar.
