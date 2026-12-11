# BuildIdKit (Godot C# addon)

Compile-time build identity for a multiplayer compatibility handshake:
`BuildInfo.BuildId` is `"<project-version>+<full-git-hash>"`, stamped into
the assembly at compile time by an MSBuild target so it cannot drift
between an editor build and an export of the same commit. Dependency-free
— only `using Godot` / `System`.

**The reason this module exists:** Godot 4 dispatches RPCs by a class's
`[Rpc]` method table, so two builds from different commits can silently
misroute or drop that class's RPCs. A hand-incremented `ProtocolVersion
int` relies on remembering to bump it; a git hash cannot be forgotten. It
cost a real playtest ghost — "grenades never detonate" (2026-07-15).

## Files

| File | Role |
|------|------|
| `BuildInfo.cs` | `public static class BuildInfo` — `Version`, `Hash`, `ShortHash`, `BuildTime`, `BuildId`, `BuildDetail`, `CompatKey(string)`, `Shorten(string)`. |
| `BuildIdKit.targets` | MSBuild target `EmbedGitBuildId` — generates `GitBuildStamp.g.cs` (namespace `BuildIdKit`, `internal static class GitBuildStamp { Hash, BuildTime }`) into `$(IntermediateOutputPath)` (`obj/…`) before compile. |

No `Log.cs` shim ships with this module. `BuildInfo.cs` prints only the
one-time `[BuildIdKit] live` marker; otherwise it reads `ProjectSettings`
and the generated `GitBuildStamp` constants.

## Install

```bash
git submodule add git@repo.billbert.co:artifactory/BuildIdKit.git addons/BuildIdKit
```

Submodule only: do not copy or edit the kit's files. If you already committed the
folder inline, `git rm -r --cached addons/BuildIdKit` first; `git submodule add`
refuses a path that is already in the index.

## Wiring

One setup step: import the targets file from your game's `.csproj`, inside
`<Project>`:

```xml
<Import Project="addons/BuildIdKit/BuildIdKit.targets" />
```

Without it `GitBuildStamp` does not exist and the build fails. There is no
autoload. Read the build identity wherever your handshake or log header runs:

```csharp
using Godot;
using BuildIdKit;

public partial class Main : Node
{
    public override void _Ready()
    {
        GD.Print($"build {BuildInfo.BuildId}");   // first use prints "[BuildIdKit] live"
        string peerId = BuildInfo.BuildId;         // in a real game: the id the peer sent you
        bool compatible = BuildInfo.CompatKey(peerId) == BuildInfo.CompatKey(BuildInfo.BuildId);
        GD.Print(compatible ? "peer compatible" : $"peer runs {BuildInfo.Shorten(peerId)}");
    }
}
```

Running the game prints `[BuildIdKit] live` once, on the first use of
`BuildInfo`.

## Setup

This is the only module in the library with a build-system step — dropping
the folder into `addons/` is not enough on its own.

1. Install the submodule (see Install).
2. **Import the targets file from your consuming `.csproj`:**
   ```xml
   <Import Project="addons/BuildIdKit/BuildIdKit.targets" />
   ```
   Without this import, `GitBuildStamp` does not exist and `BuildInfo.cs`
   will not compile.
3. There is no autoload and nothing to register in `project.godot` —
   `BuildInfo` is a static class, not a plugin/singleton.
4. Set a real `application/config/version` in `project.godot` so
   `BuildInfo.Version` (and therefore `BuildId`) is not just `"0.0.0"`.

### What the target does

`EmbedGitBuildId` runs `BeforeTargets="BeforeCompile;CoreCompile"` and
writes a generated source file, `GitBuildStamp.g.cs`, into
`$(IntermediateOutputPath)` (i.e. `obj/`, never the module folder or a
host source tree — a build must not dirty the tree it runs in). It:

- Resolves `git rev-parse HEAD` for the full commit hash.
- Appends `-dirty` when `git diff-index HEAD --` reports the tracked
  working tree differs from HEAD (untracked files do **not** count —
  build output directories created inside the checkout before an export
  must not poison the stamp).
- Resolves HEAD's committer date (`git show -s --format=%cI HEAD`) for
  `BuildTime`, deliberately the commit date rather than `DateTime.Now` so
  the generated file — and therefore the recompile — only changes when
  HEAD actually moves (`WriteOnlyWhenDifferent="true"`).
- **Falls back gracefully outside a git repo.** Every `git` invocation
  runs with `IgnoreExitCode="true"`; a nonzero exit or empty output
  resolves to the placeholder hash `"nogit"` (and `BuildTime` to
  `"unknown"`) rather than failing the build. A consumer building from a
  source tarball or a git-less CI export still gets a working assembly —
  just with an unknown build id instead of a real one.

## API

```csharp
using BuildIdKit;

string id = BuildInfo.BuildId;        // "0.1.0+707a3326...  or  ...-dirty"
string key = BuildInfo.CompatKey(id); // BuildId with any "-dirty" marker stripped
bool compatible = BuildInfo.CompatKey(localId) == BuildInfo.CompatKey(peerId);
string shown = BuildInfo.Shorten(id); // compact form for a mismatch dialog
```

`CompatKey` strips only the `-dirty` marker; it does **not** collapse
across different hashes — two different commits always produce two
different compat keys. The commit hash remains the compatibility gate.
Dirt is excluded deliberately: a whole-tree `git diff-index HEAD --`
trips on any tracked-file difference, including generated import
artifacts nobody edited, which would otherwise fail the handshake between
an editor session and a clean build at the very same commit — the normal
dev loop. Known accepted cost: an editor build with uncommitted edits now
joins a clean build of the same commit silently; the identity still
records `-dirty`, so check it first if a same-commit session desyncs.

## Porting caveats

Requires importing `BuildIdKit.targets` from the consuming `.csproj`; the
git hash is stamped at compile time, so without that import `Hash` falls
back to a placeholder (in fact, without the import `GitBuildStamp` does
not exist at all and the module fails to compile). Falls back gracefully
outside a git repo rather than failing the build. Reads
`application/config/version` from `ProjectSettings`.

sundering's `BuildOverlay` (the F3 on-screen readout) was **deliberately
not ported**. It is game UI with host couplings —
`using Sundering.Autoload`, `using Sundering.Multiplayer`, an F3 toggle,
and registration as a `CanvasLayer` autoload in `project.godot` — not
build identity. If you are porting from sundering and want the overlay,
build your own `CanvasLayer` that reads `BuildInfo.BuildDetail`; this
module deliberately stops at the data.
