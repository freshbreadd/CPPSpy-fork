# Changelog

## 1.0.1 - 2026-12-08

- Script export writes C# and C++ files into separate folders, gives each script its own decompilation budget, and uses an independent decompiler per worker.
- Script documents use an independent decompiler for their C# and C++ views, and code views resume receiving theme changes after being loaded again.
- Light and dark code highlighting follows the selected Windows app theme.

## 1.0.0 - 2026-12-07

- Scan for Anti-Cheat Checks no longer gets stuck near the end. If a method cannot be decompiled within 10 seconds, its machine code is checked for the same signals instead, so no method is skipped. The status bar shows which class is being checked, and Cancel works at once. Before, one very large method could run without end.
- Find in Decompiled Code and Index Field Reads and Writes skip methods that take more than 10 seconds, and type and script views show a note in place of their code. Opening the method on its own still decompiles it without a limit.
- The Unity Scripts (Assets) export writes compiler-generated names as valid C#, such as `_Health_k__BackingField`. Before, those files had syntax errors. Code views and dumps keep the original names.
- C# output for metadata versions 24.2 to 28 shows the names of custom attributes, without their arguments. Before, it showed none.
- Opening an IL2CPP game whose metadata is missing, unusable or hidden by a protector shows a message that says why names and the C# view are not available. Before, the status bar only said "ready", and once the metadata banner had been dismissed it stayed hidden for every file opened after it.
- Libraries with most of their section table removed, as some protectors do, have all their data read. Before, a few leftover sections were taken for the whole table, so most strings were missing and the IL2CPP tables could not be found.
- Large blocks of encrypted data in such a library are named `.encrypted` and are not searched for strings.
- IL2CPP > Analyze > Compare with Another Build... opens an older build and lists the types, methods, fields and strings that were added, removed or changed. Select one to see the code of both builds side by side. Code that only moved is not listed. The list can be exported as a report.
- IL2CPP > Analyze > Browse Unity Assets... lists the objects in a game's Unity asset files, with a filter, a preview and an export. For an object that runs a game script, the saved field values are decoded with the game's own types and can be exported as JSON. This needs metadata version 29 or later, unless the file holds Unity's type information. Bundles can use LZ4 or LZMA compression.
- The asset browser shows textures as pictures. It reads uncompressed, 16-bit, ETC, ETC2, ASTC, DXT1 and DXT5 textures. Crunched textures and HDR ASTC blocks are not decoded.
- The asset browser exports textures as PNG, sounds as WAV, meshes as OBJ and fonts as TTF, OTF or TTC. Sounds in Vorbis and other compressed formats are written as FSB files, which other tools can play. Compressed meshes, and meshes from before Unity 2018, are skipped. All the files in a bundle can be exported too.
- Asset files that hold Unity's type information show the values of almost any object, and export them as JSON.
- Assets can be edited from the right-click menu of the asset browser: replace an object with a file, edit a text asset or edit the saved values of a script. Save Edited File... writes a new copy and leaves the original alone. The copy has to be put into the package and signed with another tool. It has not been tested in a game.
- The asset browser shows the game objects of a file as a tree, the position, rotation and scale of each one, and which objects in the same file refer to the selected one.
- Open Class in the asset browser opens the class of a script object, and Find Assets That Use This in the sidebar lists the objects that use a class.
- File > Show Android Manifest..., Export Android Manifest... and Show Manifest Summary... read the manifest of an APK. The manifest of an `.aab` is not read.
- IL2CPP > Analyze > Type Hierarchy... shows the base classes and interfaces of a type, the types that derive from it or implement it, and the overrides of a method. It is also in the right-click menu of the sidebar.
- Local variables in decompiled C# can be renamed from the right-click menu or with N. The names are saved in the project, and Undo works. Parameters cannot be renamed yet.
- `CppSpy.exe dump <file> --out <folder>` writes dumps from the command line, without opening the window. `CppSpy.exe --help` lists the options.
- IL2CPP > Export > Other Tools > Export rizin Script writes names and strings as a script for rizin or radare2. It has not been run in either.
- `.xapk`, `.apks` and `.apkm` bundles open, and the library and metadata are found inside split APKs, AABs and OBBs. If there are several `libil2cpp.so` files, you are asked which one to open. Before, these bundles were refused.
- Metadata versions 35 to 37 and 104 to 107 (Unity 6) load. Versions 104 to 107 have not been tested against a real build. Version 108 is refused with a message when it is attached.
- Metadata versions 38 and 39 read string literals and assemblies correctly, and small builds use the right index sizes. Before, string literals were empty and the assembly fields were shifted.
- x86_64 libraries open for types, strings, dumps and names. Decompiling, disassembly, patches, hooks and code scans need arm64-v8a code and are off for them. Before, these libraries were refused.
- A library that was cut short keeps the headers, sections and symbols that fit, with a load warning. Before, one entry past the end of the file dropped all of them.
- A damaged `.eh_frame` record is skipped on its own. Before, the first bad record dropped every later one, so functions could be missed.
- Return value hooks accept structs of up to four float or double fields, such as Vector2, Vector3, Color and Quaternion. Type the numbers in order, such as `1, 0.5, 0`. Before, these methods could not be hooked.
- Cleanup code that only releases resources is decompiled as `finally`. Before, it was written as a `catch` that threw again.
- Vector shuffles, compares, conversions, rounding, bitwise logic and single-register `ld1` and `st1` are decompiled. Before, each was shown as inline assembly.
- Export DLLs writes the default values of fields and parameters. Before, constants loaded as zero.
- Reopening a saved project brings back the function, type and script tabs that were open. Each one loads when you select it.
- After a patch, only the visible tab is rendered again, and the others when you open them. Before, every open tab was rendered at once.
- The Pseudo C view and the folding marks in code views are worked out in the background. Before, opening a large function or type could freeze the window.
- The decompiler keeps the last 1,024 managed methods and the last 1,024 native functions in memory. Before, it kept every one you opened.
- Opening a large library is faster. On 100 MB of synthetic code, cross-references took 2.0 seconds instead of 10.3, strings 1.6 instead of 3.0, and finding functions 4 or less instead of 15 or more. Cross-references are built once when a file opens, instead of up to three times, and packages are unpacked without freezing the window.
- Search is ready almost at once. On the same code, its index took 69 seconds to build in the background. Exact matches are listed first, then names that start with the text, then shorter ones.
- Adding, removing or turning off a hook or patch only scans the code it changed. Before, the whole library was scanned each time, with the window frozen.
- The C# dump and both script exports use all processor cores.
- The window's own code is compiled ahead of time so that CPPSpy starts faster. The download is about 6 MB larger.

## 0.9.0 - 2026-12-07

- The Theme, IL2CPP, Hooks, View and Help menus are grouped into submenus, such as IL2CPP > Metadata, Analyze and Export. Before, each listed every command at once, and IL2CPP showed more than 20.
- Scan for Anti-Cheat Checks is much faster on large games. It now finds the methods that call a relevant API or use a relevant string first, and decompiles only those, on all but one CPU core. Before, it decompiled every method of every class on one core, which could take many minutes, and after 10 minutes it skipped the methods that were left.
- The anti-cheat scan can be cancelled from the status bar.
- IL2CPP > Find in Decompiled Code... searches the recovered C# of every method and lists up to 1,000 matching lines. Double-click one to open the method. Methods with more than 256 KB of code are skipped. Before, only the open view could be searched.
- Edit > Undo and Edit > Redo (Ctrl+Z and Ctrl+Y) step through the last 100 renames, comments and bookmarks. Before, each had to be changed back by hand.
- Analysis > Call Graph lists the callers and callees of the current function, two levels each way. Analysis > Export Call Graph as DOT... writes it as a Graphviz file. Calls through interfaces and virtual methods are not listed.
- Lock value works on static fields. Before, they were refused. A read that the decompiler moved elsewhere can be missed.
- Block calls on a void method also stops tail calls, by turning each jump to the method into a return. Before, the method still ran for those.
- Hooks > Check Hook File... reports which hooks in a file would apply to the open build, and why the others would not, without changing the project.
- Right-click a patch in the Binary tab and choose Revert patch to undo only that patch. Before, the only way was Revert All Patches, which also cleared every hook and string edit.
- IL2CPP > Export Pseudo C (all functions)... writes the pseudo C of every function to one file.
- Pseudo C sorts the string list once per file. Before, it sorted it again for every function.
- IL2CPP > Export String Literals (CSV)... writes every string literal with its number of uses and its first use.
- Tools > Export Secrets Report... saves every secret finding with its location and full text. Before, the Secrets tab showed only a short preview.

## 0.8.9 - 2026-12-07

- Patch instruction, Edit code (asm) and custom asm hooks accept `csel`, `cset`, `csetm`, `csinc`, `csinv`, `csneg`, `mul`, `madd`, `msub`, `udiv`, `sdiv`, `lsl`, `lsr`, `asr`, `ubfx`, `sbfx`, `sxtw`, `neg`, `mvn` and `tst`, and the condition names `hs` and `lo`. Before, these were refused, and the Edit code listing showed them as `.inst` words.
- They also accept post-index and pre-index loads and stores, such as `ldr x30, [sp], #16` and `str x0, [sp, #-16]!`, and the unscaled `ldur`, `stur`, `ldurb`, `sturb`, `ldurh` and `sturh`. Before, a post-index operand was ignored without an error, so `ldr x30, [sp], #16` was written as `ldr x30, [sp]`.
- `ldrb`, `strb`, `ldrh` and `strh` refuse an x register, and loads and stores with extra operands are refused. Before, both were accepted.
- Block calls and Lock value accept whole numbers that one instruction can load, such as 0x10000, 0x80000000 or -65537, and 0 for floats. Before, they refused whole numbers outside -65536 to 65535 and refused 0 for floats.
- Custom asm hooks keep `ldrsw` and float or vector literal loads working when they are in the first 16 bytes of the hooked method. Before, those loads were copied unchanged and read the wrong address.
- Load Hooks replaces a hook the project already has for the same target. Before, each of those entries failed with "already patched". If the new value cannot be applied, the earlier hook is put back and the report says so.
- A hook file with an entry that is not a hook is refused with a message that names the file, and an entry with missing fields fails with its own reason. Before, both could crash Load Hooks.
- Patch instruction and Patch bytes refuse a range that overlaps a patch already in the file. Before, the overlapping patch was written anyway, and Revert All Patches could leave bytes of the earlier patch in the file. Patching the same range again still replaces that patch.
- Decompiled code shows exclusive and atomic instructions (`ldxr`, `stxr`, `ldaxr`, `stlxr`, `ldadd`, `ldclr`, `ldeor`, `ldset`, `swp` and `cas`) as memory reads, writes and compares. Before, each was shown as inline assembly. A store-exclusive is treated as always succeeding. Exclusive pairs and the min and max atomics are still shown as assembly.
- The decompiler no longer turns a 64-bit left shift into a 32-bit shift when the amount is 32 or more or is not a constant. Before, a shift by 40 that was read as 32 bits was written as a shift by 8, which gives a different value.
- C# output writes member and parameter names that are C# keywords, such as `event` or `default`, with an `@` in front. Before, they were written bare, so the C# dump and the Unity Scripts (Assets) export had syntax errors for them. Calls to a method with such a name are still written without the `@`.
- Damaged default values and attribute data in `global-metadata.dat` are left out of the C# output. Before, they could stop it with an error.
- Export DLLs replaces path characters and Windows-reserved names in the file names, and gives repeated names a `_2` suffix. Before, the name in the metadata was used as it was, so a name with a drive letter or `..` could write outside the folder you chose, and two modules with the same name overwrote each other.
- Cross-references include `ldrsw`, `prfm` and float or vector loads from the literal pool. Before, only the 32- and 64-bit integer loads were listed.
- The update check no longer offers a release older than the running build. Before, a build newer than the latest release was offered that older release as an update.

## 0.8.8 - 2026-12-06

- Search Everything finds instructions in libraries of any size. Before, libraries with more than 24 MB of executable code were skipped, the status bar said "instruction search skipped: large library", and the Instructions filter found nothing.
- Instructions are scanned when you search instead of being indexed after a file loads, so smaller libraries build their search index with less work and memory. Symbol, string and comment matches are listed first while the scan runs, and changing the query stops the old scan.
- Instruction search reads the patched bytes. Before, it could still list the instructions from before a patch or hook.

## 0.8.7 - 2026-12-05

- Hooks can be turned off and on again from the Hooks tab's right-click menu or Hooks > Turn Hook On or Off. Turning a hook off puts the original bytes back and keeps the hook in the list, marked (off). Before, the only way to undo a hook was to remove it.
- Double-clicking a hook in the Hooks tab opens the method, class, field or string it changes.
- Field locks now handle pair stores (`stp`) that write the field and a neighbour. The store becomes a single store of the neighbour. Before, these writes were left alone, so the field could still change.
- Hooks > Hook Methods by Name... hooks every method whose name matches a pattern with `*` and `?`, such as `get_Is*Premium*`, with one return value. It lists the matches first and refuses more than 500. Methods that share code are skipped.
- Loading a hook file and hooking by name rebuild the cross-references once at the end instead of after every hook.
- Hooks > Export Frida Script... writes a `.js` file that applies the hooks' bytes in the running game with Frida. String replacements and custom asm hooks are not included. The script has not been run on a device.

## 0.8.6 - 2026-12-05

- The window stays responsive while the video background plays. Every piece of text had its own drop-shadow effect, and the video made the window redraw all of them on every frame. The shadows are gone, so text over a bright background has less contrast than before. The star field is drawn once and cached.
- Opening a class tab no longer freezes the window while the class is decompiled. Before, it could block for up to 6 seconds. The tab shows "Decompiling..." and fills in when it is done. The Pseudo C view of a function is generated in the background too.
- Switching sidebar tabs builds the Types, Scripts, Functions, Strings and Binary trees in the background. The Secrets scan also runs in the background. Before, each one blocked the window the first time it was opened.
- The glass buttons update once after each layout change instead of on every layout pass.
- The menus no longer read the hook list from the project file each time they check which commands are available.
- The video background pauses while the window is minimized.
- Hook > Block calls... on a method replaces every direct call to it with one instruction: nothing for void methods, or a fixed return value. The method itself is not changed, so this works when its code is shared with other methods. Tail calls are left alone and counted.
- Hook > Disable Unity callbacks... on a class stops only the Unity messages you name, such as Update, FixedUpdate or OnTriggerEnter. The default is the per-frame ones: Update, LateUpdate, FixedUpdate and OnGUI. Names that are not Unity messages are refused.
- Both new hooks are saved in hook files and found by name when a hook file is loaded.
- There is now a test project, `tests/CppSpy.Core.Tests`, with 52 tests for the hook encoders, the field access decoder, the trampoline relocation and the callback parser. `scripts\check.ps1` runs it.

## 0.8.5 - 2026-12-05

- Hooks > Save Hooks... writes the project's hooks to a `.hooks.json` file, and Load Hooks... applies one to the open build. Hooks are matched by name, not address, so a hook file made for one version of a game can be loaded into an update. Methods are matched by class, name and parameter types; properties and fields by class and name; scripts by class; strings by their original text. Edited code (asm) is not saved, because it is tied to its build. Hooks that cannot be applied are listed with the reason. Hooks made before this version have no names and are not saved.
- Hooks > Export Hooked Game Files... writes the patched library and the patched `global-metadata.dat` into one folder under their original names.
- Return value hooks accept enum member names, such as `Idle`, and hex numbers, such as `0x10`. A number that does not fit the return type is refused. Before, it was cut off without a message. `1`/`0`, `yes`/`no` and `on`/`off` work for bools, and `1.5f` works for floats.
- Hooking a method, property or field again shows the current value and replaces the hook. Before, it failed because the code was already patched.
- Lock value on a field also changes unscaled loads and stores (`ldur`, `stur`), and leaves loads and stores through the stack pointer alone. Before, it could change a local variable that had the same offset as the field.
- Lock value on a property says when its setter was also stopped. A property without a getter gives a message instead of doing nothing.
- Replacing a string with its original text removes the replacement.

## 0.8.4 - 2026-12-05

- A custom hook works on methods that start with a conditional branch (b.cond, cbz, cbnz, tbz or tbnz). Before, those methods were refused.

## 0.8.3 - 2026-12-03

- Right-click a tree item and its menu acts on that item. Before, it acted on the item you last clicked.
- Hook managed methods from the Functions tab, not only from the Types tab.
- New Hooks menu. Show Hooks (Alt+6) opens the Hooks tab. The hook entries act on the item selected in the sidebar.

## 0.8.2 - 2026-12-02

- Double-click a string literal to open the first code that loads it. The status bar says how many uses there are; Find Usages lists them all.

## 0.8.1 - 2026-12-02

- Right-click a method in the sidebar and choose Hook > Return value or skip, or Custom hook (asm). A custom hook runs your arm64 code instead of the method, and `bl {original}` calls the original.
- Right-click a method and choose Hook > Edit code (asm). The method's arm64 listing opens, and the edited code is written in place and padded with NOPs. It must fit in the method's existing bytes. Lines the assembler cannot write stay as `.inst` words.
- Right-click a property or field and choose Hook > Lock value. The property getter or the field reads always return the value. The field's writes are removed in the methods that use it.
- Right-click a class or script and choose Hook > Disable script. Each of its methods returns a default value.
- Right-click a string literal and choose Hook > Replace string. Export Patched global-metadata.dat writes the new strings.
- The new Hooks tab in the sidebar lists every hook. Remove hook undoes one.
- Export Patched .so writes the custom hook code into a new segment of the file. Revert All Patches undoes every hook.

## 0.8.0 - 2026-12-02

Merged from the fork by freshbreadd:

- IL2CPP > Export Unity Scripts (Assets) writes the scripts as C# into `Assets/CppSpy/Generated` inside a Unity project folder, one folder per namespace, with an assembly definition. Code that could not be recovered is written as `throw new NotSupportedException(...)` so every file parses, and each file is checked with the C# parser. Syntax errors are listed when the export ends. The normal views and exports still show the readable form.
- On ARM64, strings passed to native functions in argument registers become cross-references, and the pseudo-C shows them as literals in the call. Small constant arguments are shown too.
- Functions that start with a BTI instruction are found on ARM64 builds.
- A function with more than one symbol name keeps the others as aliases. Search and Go to Address find it by any of them.
- A call into shared code that belongs to one method, or to one generic instance, is written as a call to that method. When several methods share the code, a comment lists them before the call.
- Float operands and float parameters get the `float` type in recovered C#. Native functions get parameter and return types guessed from how the registers are used.
- The generic method table is validated before it is used, and its entry size is detected. If validation fails, the old search is used, so generic methods do not go missing.
- `break` and `continue` are no longer dropped when a branch leads straight out of a loop, and empty `else` blocks are removed.
- InternalCall methods are shown as `extern` declarations without a body.

## 0.7.9 - 2026-12-02

- On the first start after an update, CPPSpy deletes the older CPPSpy exes in its folder, such as `CppSpy (2).exe` from earlier downloads. They are recognized by their version information, whatever their file name. Newer copies, copies that are open and files in other folders are left alone. The status bar names what was deleted. Before, an update replaced only the copy you ran, and other downloads stayed.
- Each start deletes the native libraries that other versions unpacked to `%TEMP%\.net\CppSpy`, about 15 MB per version. Folders with a file in use are skipped.
- Help > Remove Older Copies of CPPSpy... lists the older copies in the folder and moves them to the Recycle Bin if you press Yes.

## 0.7.8 - 2026-12-02

- A maximized window stays inside the screen's work area. Before, it covered the taskbar, which Windows then treated as a full-screen app and showed as a blank dark bar. With an auto-hiding taskbar, a 1-pixel edge is left free so the taskbar can still slide out.
- Corners are less round: buttons, the command palette, the announcement and update popups, control-flow graph blocks, the colour squares in the sidebar and the text selection. Text boxes, menus and popups from the Windows theme use smaller radii too, where the theme allows it.

## 0.7.7 - 2026-12-02

- Recovered C# decompiles exception handlers. Code covered by a handler sits in a `try` block, followed by its `catch` or cleanup block, and a handler that rethrows ends in `throw;`. The C++ view writes `catch (Il2CppExceptionWrapper&)` or `catch (...)`. The catch block still shows the runtime's type checks rather than `catch (SomeException e)`, and `finally` shows as a cleanup handler. The handler list from 0.7.6 above the body is gone.
- `foreach` loops are recovered when the enumerator's `Dispose` runs in a cleanup handler.
- Find Usages: right-click a method, field, type, property, event or string literal in the sidebar to list the code that calls, references, reads or writes it. Double-click a row to go there. Calls and references come from the IL2CPP usage slots and the cross-references. Field reads and writes come from a scan of every method (IL2CPP > Index Field Reads and Writes), which can be cancelled and is not saved in the project.
- IL2CPP > Match Methods with Another Build opens a second build, pairs its types and methods with this one by name, shape, signature and string literals, and shows how many matched. If you apply it, the other build's type and member names are applied here as a deobfuscation map, and its function renames and comments are copied to the matching functions. Matches are structural guesses, so check the ones you rely on.
- IL2CPP > Export il2cpp.h writes the types as plain C structs: one struct per class with its object header, fields at their real offsets with padding between them, and a static-fields struct for each type that has them.
- The IDA and Ghidra scripts also apply a C prototype to each method (`this`, the parameters and the `MethodInfo*`) using the types from `il2cpp.h`, and add each string literal as a comment where it is used. Parse `il2cpp.h` in IDA or Ghidra before running the script, or the prototypes are skipped.
- Metadata versions 24 to 26 (Unity 2019 and 2020.1, metadata 24.2 and later) and 28 load. Neither has been tested against a real build. Metadata 24.0 and 24.1 (Unity 2018) are still refused, with a message saying why.
- Generic method tables with 12-byte entries (metadata before 24.5 and 27.1) are read with the right stride, and by-ref types in metadata before 27 are read from the right bit.

## 0.7.6 - 2026-12-02

- Async methods show the decompiled body of their state machine's `MoveNext()` instead of a stub, with a first line that names the state machine. Iterator methods do the same.
- Methods with exception handlers list each catch or cleanup handler, with its address and the code range it covers, above the body. The handler code itself is not decompiled yet. Before, it was left out without a note.
- `.eh_frame` records now carry their LSDA address, and a damaged `.eh_frame` no longer stops function discovery with an error.
- Buttons, the command palette, and the update and announcement popups have slightly smaller corner radii.
- IL2CPP > Apply Deobfuscation Map reads a Cpp2IL-style map (`obfuscated;deobfuscated` per line, plain or gzipped) and shows the clean names for types, namespaces, methods, fields, properties and events in dumps, exports and the sidebar. The original names stay in the function symbols for searching.
- Export Dummy DLLs and Export Normal DLLs add Cpp2IL's call analysis attributes to each method with code: `CallerCount`, `Calls`, `CallsUnknownMethods`, `CallsDeduplicatedMethods` and `DeduplicatedMethod`, in the `Cpp2ILInjected.CallAnalysis` namespace of each assembly. Calls come from the cross-references, `bl` and tail-call `b` only. The C# dump writes the same attributes when `CSharpOptions.CallAnalysis` is set, and is unchanged by default.

## 0.7.5 - 2026-12-02

- Libraries with damaged or forged section headers load from their program headers instead of failing. A broken symbol, version, or relocation table is skipped and the rest of the file still loads. What was skipped is shown in the status bar and listed under Load warnings in the build report.
- Section counts and name indexes stored in section 0 (more than 65,279 sections) are read.
- Metadata whose types, methods, or assemblies point outside their tables loads with those ranges emptied, instead of failing later in a view. The counts are listed under Load warnings.
- A damaged `.apk` or `.aab` entry gives an error that names it instead of a crash. If only the archive's `global-metadata.dat` can't be read, the library still opens without it.
- The control-flow graph resolves clang and gcc jump tables (`ldrb`, `ldrh` and `ldrsw` entries) and draws one edge for each switch case. Tables it can't resolve keep the inferred edges.
- The disassembler keeps one Capstone handle per thread instead of opening one on every call, which speeds up the search index and the decompiler.

## 0.7.4 - 2026-11-30

- The announcement popup has a glass look. Its background is the blurred view behind it, under a dark tint, the same as the buttons.

## 0.7.3 - 2026-11-30

- Announcements appear within about 10 seconds of a push to `main`. CPPSpy checks the tip of `main` every 10 seconds and downloads `docs/Announcements.md` only when it changes. Version 0.7.1 checked every 2 minutes, and GitHub's 5-minute cache could add up to 5 more minutes.
- The check uses GitHub's git endpoint, not the REST API, so it does not count against the API's hourly limit. PRIVACY.md describes what is sent.

## 0.7.2 - 2026-11-30

- The announcement popup shows its text in white. Some headings and quotes were black or grey before. Links are light blue.

## 0.7.1 - 2026-11-30

- The announcement check runs once at start and then every 2 minutes. Version 0.7.0 checked every 3 seconds, which made many requests to GitHub. A new announcement can take up to about seven minutes to appear: up to two minutes for the check, plus up to five minutes for GitHub's cache.

## 0.7.0 - 2026-11-30

- Announcements: while CPPSpy is open, it checks `docs/Announcements.md` on the `main` branch every 3 seconds. When the content changes, a popup shows it. The file is Markdown: headings, lists, tables, code, and links are rendered. Images are not loaded; each shows as a link to its address. The first check records the current content without a popup. Closing a popup records its content, so the same version does not show again.
- Help > Announcements... shows the current file on demand. Help > Watch for announcements turns the watch off or on.
- The watch makes a request every 3 seconds while CPPSpy is open. The requests are conditional, so most come back as "not changed". PRIVACY.md describes exactly what is sent.

## 0.6.0 - 2026-11-30

- Export Normal DLLs writes the same assemblies as Export Dummy DLLs, with IL for the methods it can recover: straight-line code, field access, calls and object creation between methods in the dump, integer and float arithmetic, and comparisons. Every other method keeps the `throw null` stub. `il_recovery.txt` in the output folder lists each method as emitted or stubbed, with the reason. On the test game, 59,323 methods are recovered and 157,347 are stubs. The export takes several minutes on a large game. The recovered IL is checked for stack depth and branch targets, but not with a full IL verifier, and the DLLs haven't been opened in a decompiler.
- The ELF loader reads Android packed relocations (APS2 and RELR). These are untested, because no packed sample was available.
- The C# dump writes static array fields (HasFieldRVA) with their initial bytes, such as `= new byte[] { 0x01, 0x02 }`.
- Names follow Cpp2IL's rules for shared and obfuscated names. A type whose name is unique gets `Unique`, and types that share a name get 0, 1, 2, and so on. This changes names in dumps: on the test game, 152 lines change. Enum constants with obfuscated names are named `EnumValue{value}`, with a minus sign written as `Minus`. The test game has none of these, so that path isn't exercised.
- Metadata version 38 is read with the version 39 parser, with 4-byte parameter indices. This is untested, because no version 38 sample is available. One-byte and two-byte indices are read as unsigned, so values from 128 to 254 are no longer read as negative numbers in version 39.

## 0.5.0 - 2026-11-30

- Export Dummy DLLs writes one .NET assembly for each game assembly. Each one has the types, fields, methods, properties, and events with their signatures, so a decompiler can browse the game's types. Every method body throws `null`. The dummy DLLs don't include the game's code, and the normal DLLs with recovered code aren't in this release.
- The C# dump writes `nint` and `nuint` for native-integer types, instead of `IntPtr` and `UIntPtr`.
- Fields that have a default value in the metadata show it in the C# dump, not only `const` fields.

## 0.4.0 - 2026-11-30

- The C# dump shows custom attributes above types, fields, methods, properties, and events, such as `[RequireComponent(typeof(Rigidbody))]` and `[Tooltip("...")]`. This needs metadata version 29 or later. If an argument can't be read, that attribute and the rest on the same member show only their names.
- Export Diffable C# Dump writes one file meant for diffing two builds. It leaves out addresses, tokens, and type indexes, and it sorts members and types by name.
- Builds with method table entries outside the mapped image load instead of failing, which fixes metadata version 31 builds.

## 0.3.1 - 2026-11-29

- Every build produces one `CppSpy.exe`, in Debug and in Release. The release is the same file.
- The release script publishes the same single exe, with its SHA-256 in `SHA256SUMS.txt`.

## 0.3.0 - 2026-11-29

- First public version.
- First-run page: a welcome note to pick a background, give an optional star rating, and save. A start page has buttons to open a library or a project, and a list of recent files.
- IL2CPP names for obfuscated members: types, methods, fields, properties, and events get Cpp2IL-style stable names, such as `Method_Public_Void_String` and `field_Private_Int32`. The names come only from the metadata, so the same input gives the same names on every run.
- Build Report export: IL2CPP > Export Build Report (Markdown) writes a Markdown summary of the loaded build.
- Libraries that are not arm64-v8a are refused with a message that says so.
- Update check: on start, CPPSpy compares the hash of its exe with the latest release, and offers the update with its update log. Help > Check for updates runs it on demand. The check can be turned off under Help.
- One file: a release is a single `CppSpy.exe`, with the background video inside it.
