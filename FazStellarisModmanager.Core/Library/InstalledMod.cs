using FazStellarisModmanager.Core.Native;

namespace FazStellarisModmanager.Core.Library;

public enum ModSource { Workshop, Local }

/// <summary>A mod with a descriptor in Documents\...\Stellaris\mod. DescriptorRel is e.g. "mod/ugc_123.mod".</summary>
/// <param name="Picture">descriptor picture=, relative to the content</param>
/// <param name="Native">what the mod's native folder holds (code for the Stellaris Native Loader); null when it has none</param>
public sealed record InstalledMod(
    string Key,
    string Name,
    string DescriptorRel,
    string? RemoteId,
    string? Version,
    string? SupportedVersion,
    string ContentPath,
    ModSource Source,
    IReadOnlyList<string> Tags,
    string? Picture = null,
    NativeInfo? Native = null);
