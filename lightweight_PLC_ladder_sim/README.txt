Ladder Sim v0.1
Practice tool. Final check on the real station.

STARTING
  This build needs the free .NET 10 Desktop Runtime (x64) from Microsoft:
  https://dotnet.microsoft.com/download/dotnet/10.0
  Install it once.

  1. Unzip the whole folder.
  2. Double-click LadderSim.exe.
  If Windows says "Windows protected your PC", click More info, then Run anyway.
  (The app is not signed.)

TRY A SAMPLE
  1. File > Open sample, then pick one.
  2. Press Run. Pause freezes it; Step runs one scan at a time.
     Speed 1/2, 1/4 or 1/10 plays everything in slow motion.
  3. Click an input in the tag table (Value column), or click its contact.
     Powered wires turn green.
  4. A coil is off and you do not know why? Click it. Orange boxes show what
     is blocking it, and the bottom bar says it in words.
  Every input is a toggle: click once for on, click again for off.
  The lamp display (top right) shows inputs, memory and outputs. Click an input
  there to switch it.

OPPOSITE SENSORS
  For two sensors that can never both be on (cylinder extended / retracted),
  pick one in the other's "Opposite of" column. Turning one on turns the other off.
  Both can be off, like a cylinder that is still moving.

DRAW YOUR OWN
  - Drag an icon from the second top bar onto a rung. Green cells show where you can drop.
  - Drop on the empty row below an element to make a parallel branch.
  - Branch tool: adds or removes a vertical link on a lower row.
  - Edge contacts pass power for one scan: P when the bit turns on, N when it turns off.
  - Timers: TON waits before turning on. TOF waits before turning off.
    TP gives one pulse of fixed length.
  - Counters: CTU counts up (R resets). CTD counts down (LD loads the preset);
    its output is on when the count reaches 0.
  - Compare block: passes power when a counter value (C1.CV) or timer time (T1.ET,
    in ms) matches, for example C1.CV >= 3.
  - Set coil (S) switches a bit on and leaves it on. Reset coil (R) switches it off.
  - Double-click an element to set its tag, timer time or counter preset.
  - Drag to move. Ctrl+drag to copy.
  - Drag a rung by its "Network" title line to move it up or down.
  - Ctrl + mouse wheel zooms the ladder. Ctrl+0 goes back to normal size.
  - Click a rung, Ctrl+C, then Ctrl+V pastes a copy below the selected rung.
  - Delete key: first press leaves a wire, second press removes the wire.
  - New tags are Memory. Change the Type to Input in the tag table so you can
    click its contact while running.
  - Right-click a tag in the table (or press F2) to rename it everywhere.
  - Type in the Description column to note what a tag is for (S1 = feeder extends).
    Hover over it on the ladder to read the note.
  - To delete a tag, click it and press Delete (or right-click > Delete).
    A tag still used by the ladder or a cylinder cannot be deleted.
  - Editing is locked while running. Press Stop first.

CYLINDERS
  Press Cylinders in the top bar, then Add cylinder. Choose the valve type and type
  the tag names your ladder uses. While running, the cylinder moves by itself and
  switches its two sensors.
    Single solenoid: extends while its output is on, springs back when off.
    Double solenoid: a pulse on one output moves it; it stays until the other pulses.
    5/3 centre closed: moves only while one output is on, and stops mid-stroke.
    Solenoid only: shows ON or OFF with its output. No sensors (use it for a magnet).

AUTOSAVE
  If the app or the PC crashes, start Ladder Sim again and answer Yes to get your
  unsaved work back. Still save your own file with Ctrl+S.

REPORTS
  File > Export PNG saves a picture of all rungs.
  File > Export text saves them as boolean lines.
  Timing chart (top bar) graphs inputs and outputs over the last 30 seconds while
  running, and has its own Export PNG.

BUGS
  Tell the person who sent you this app. Include the version (v0.1).
