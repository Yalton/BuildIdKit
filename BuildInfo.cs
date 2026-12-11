using System;
using Godot;

namespace BuildIdKit;

/// <summary>
/// Build identity for a multiplayer compatibility handshake. BuildId is
/// "&lt;project-version&gt;+&lt;full-git-hash&gt;" (e.g.
/// "0.09+707a33263db3da4c381ddf06d54ddf30554a6ebb"): the project version from ProjectSettings
/// (single source of truth for any log-file prefix / on-screen readout a host wires up), plus
/// the git commit hash embedded at compile time by the EmbedGitBuildId MSBuild target in
/// BuildIdKit.targets (GitBuildStamp.Hash). Peers must report the SAME BuildId to play together:
/// Godot 4 dispatches RPCs by the class's [Rpc] method table, so any drift between builds silently
/// misroutes or drops that class's RPCs — the motivating bug (sundering, 2026-07-15 playtest,
/// "grenades never detonate").
///
/// Version / Hash / BuildTime are also exposed individually and via BuildDetail (a human-readable
/// multi-field readout) so a host-side debug overlay, if any, can read everything from here rather
/// than reaching into ProjectSettings/GitBuildStamp directly. This module does not ship such an
/// overlay — see README "Porting caveats".
/// </summary>
public static class BuildInfo
{
    // Runs on the first use of BuildInfo, after the property initializers below.
    static BuildInfo() => GD.Print("[BuildIdKit] live");

    /// <summary>Project version from ProjectSettings (application/config/version), e.g. "0.09".</summary>
    public static string Version { get; } = ResolveVersion();

    /// <summary>Full git commit hash embedded at compile time; suffixed "-dirty" when the build
    /// came from a tree whose tracked files differ from HEAD (see EmbedGitBuildId in
    /// BuildIdKit.targets); "nogit"/"unknown" fallbacks.</summary>
    public static string Hash { get; } = ResolveHash();

    /// <summary>Short (8-char) git commit hash for compact display.</summary>
    public static string ShortHash { get; } = Hash.Length >= 8 ? Hash[..8] : Hash;

    /// <summary>
    /// Build date/time — the ISO-8601 committer date of HEAD, embedded at compile time
    /// (GitBuildStamp.BuildTime). Deliberately the commit date so the generated stamp only changes
    /// when HEAD moves (see EmbedGitBuildId in BuildIdKit.targets). "unknown" if git was unavailable.
    /// </summary>
    public static string BuildTime { get; } = ResolveBuildTime();

    /// <summary>"&lt;version&gt;+&lt;full-hash&gt;" — the build IDENTITY (what peers report and what the
    /// overlay/logs show); may carry the "-dirty" marker. The compatibility COMPARISON runs on
    /// <see cref="CompatKey"/>, not on this directly. Do not reformat.</summary>
    public static string BuildId { get; } = $"{Version}+{Hash}";

    /// <summary>Marker EmbedGitBuildId appends to the hash when the build came from a tree whose
    /// tracked files differ from HEAD (see BuildIdKit.targets).</summary>
    private const string DirtySuffix = "-dirty";

    /// <summary>
    /// The multiplayer compatibility key: a <see cref="BuildId"/> with any "-dirty" marker
    /// stripped (2026-07-27). Two peers are compatible when their CompatKeys match.
    ///
    /// WHY dirt is excluded (user directive 2026-07-27): "-dirty" is set by a whole-tree
    /// `git diff-index HEAD --`, so ANY tracked-file difference trips it — including generated
    /// import artifacts nobody edited (Assets/Localization/*.translation are `dest_files` of
    /// translations.csv.import and get rewritten just by opening the editor). That made every
    /// editor session fail the handshake against a clean build at the SAME commit, which is the
    /// normal dev loop. The commit hash remains the gate.
    ///
    /// KNOWN COST, accepted: an editor build with uncommitted .cs/.tscn edits now joins a clean
    /// build silently. That drift can still misroute RPCs (the 2026-07-15 "grenades never
    /// detonate" ghost) — the identity in the host log still records "-dirty", so check it first
    /// when a same-commit session desyncs.
    /// </summary>
    public static string CompatKey(string buildId)
    {
        if (string.IsNullOrEmpty(buildId)) return buildId;
        return buildId.EndsWith(DirtySuffix, StringComparison.Ordinal)
            ? buildId[..^DirtySuffix.Length]
            : buildId;
    }

    /// <summary>
    /// Human-readable single-line readout — version, short commit, and build date/time — for a
    /// host-side debug overlay or log line to display. This module does not ship such an overlay
    /// (see README "Porting caveats").
    /// </summary>
    public static string BuildDetail { get; } =
        $"{Version}  •  {ShortHash}  •  {BuildTime}";

    private static string ResolveHash()
    {
        // Git commit hash — embedded at compile time (GitBuildStamp.g.cs, regenerated whenever
        // HEAD moves so an editor build can't carry a stale hash). "nogit" when git is unavailable
        // at build time; "unknown" only if the generated stamp somehow went missing.
        string hash = GitBuildStamp.Hash;
        if (string.IsNullOrEmpty(hash)) hash = "unknown";
        return hash;
    }

    private static string ResolveVersion()
    {
        // Project version from ProjectSettings — composed at runtime so a version bump in
        // project.godot needs no csproj edit.
        string version = ProjectSettings.GetSetting("application/config/version", "0.0.0").AsString();
        if (string.IsNullOrEmpty(version)) version = "0.0.0";
        return version;
    }

    private static string ResolveBuildTime()
    {
        // HEAD committer date (ISO-8601) embedded at compile time by EmbedGitBuildId.
        string when = GitBuildStamp.BuildTime;
        if (string.IsNullOrEmpty(when)) when = "unknown";
        return when;
    }

    /// <summary>Compact form for human-facing messages: version + first 12 hash chars
    /// (e.g. "0.09+743f637f8bc9"). The FULL id stays the compatibility contract, the main-menu
    /// readout, and the logs — this only keeps a mismatch dialog from running off the screen.</summary>
    public static string Shorten(string buildId)
    {
        if (string.IsNullOrEmpty(buildId)) return buildId;
        int plus = buildId.IndexOf('+');
        if (plus < 0) return buildId;
        string hash = buildId[(plus + 1)..];
        return hash.Length > 12 ? buildId[..(plus + 1)] + hash[..12] : buildId;
    }
}
