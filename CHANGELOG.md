# Changelog

## 1.0.6 - 2026-12-08

- Simplification removes sign or zero extensions when the surrounding integer operation is already limited to the extension's source width, and removes truncations that do not reduce a variable's known width.


## 1.0.5 - 2026-12-08

- Structured cleanup and C# declaration stripping now recurse through foreach, do-while, and for-loop bodies, including for-loop initializers and steps.
- Exception rethrow recognition now visits nested loop bodies and nested try regions.


## 1.0.4 - 2026-12-08

- C# and C++ expression emission folds redundant width conversions and constant arithmetic before writing expressions, and typed integer literals retain their inferred signedness and width.
- Control-flow cleanup removes fall-through gotos and labels that no longer have incoming branches.


## 1.0.3 - 2026-12-08

- C++ script views apply the same method size and decompilation time limits as C# views.

## 1.0.2 - 2026-12-08

- Script export uses all logical CPU cores and has a two-minute budget per script while keeping full method bodies enabled.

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